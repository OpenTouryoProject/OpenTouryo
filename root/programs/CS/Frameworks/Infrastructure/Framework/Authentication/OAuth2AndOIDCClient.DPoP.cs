#region Apache License
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License. 
// You may obtain a copy of the License at
//
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.
//
#endregion

//**********************************************************************************
//* クラス名        ：OAuth2AndOIDCClient（DPoP）
//* クラス日本語名  ：OAuth2AndOIDCClient（ライブラリ）の送信者制約トークン（DPoP）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（OAuth2AndOIDCClient.cs から処理区分ごとに分割した）
//*  2026/11/09  玄人 幸道         TokenRequestWithDPoPAsync（クライアント認証あり）の remarks に、空の値で ArgumentNullException になることを書いた（#678 の追補。#680 のレビューの指摘）
//*  2026/11/20  玄人 幸道         SendWithDPoPAsync・TokenRequestWithDPoPAsync（2 形）・GetUserInfoAsync（DPoP）に、使う HttpClient を指定できる版を追加した（#719）
//*  2026/12/17  玄人 幸道         リソースの 401 のチャレンジを認証パラメタとして読み、DPoP の方式で error が use_dpop_nonce のときだけ送り直すようにした（RFC 9449 7.1・RFC 9110 11.2。#808）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

using Newtonsoft.Json.Linq;

using Touryo.Infrastructure.Public.Security.Jwt;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>OAuth2AndOIDCClient（ライブラリ）の送信者制約トークン（DPoP）</summary>
    public partial class OAuth2AndOIDCClient
    {
        #region DPoP（RFC 9449）

        /// <summary>サーバから受け取った DPoP-Nonce（鍵はオリジン）</summary>
        private static readonly Dictionary<string, string> _dpopNonces = new Dictionary<string, string>();

        /// <summary>_dpopNonces の排他</summary>
        private static readonly object _dpopNoncesLock = new object();

        /// <summary>DPoP の証明を添えて送る</summary>
        /// <param name="createRequest">Func（要求を作る。nonce を求められたら作り直して送り直すため、毎回新しく作ること）</param>
        /// <param name="signer">JWS（クライアントの秘密鍵。JwsFactory.CreateFromPrivateJwk など）</param>
        /// <param name="publicJwk">JObject（その鍵の公開鍵）</param>
        /// <param name="accessToken">string（リソースへの要求なら access_token。Authorization: DPoP と ath を付ける。null なら付けない）</param>
        /// <returns>HttpResponseMessage</returns>
        /// <remarks>
        /// 自由に利用できる（#634 の A-2）。
        /// - 要求ごとに証明を作り、DPoP ヘッダに添える（htm / htu は要求から取る）
        /// - 応答の DPoP-Nonce をオリジンごとに覚え、次の要求の証明に入れる（RFC 9449 8 / 9）
        /// - use_dpop_nonce で断られたら、受け取った nonce を入れて 1 回だけ送り直す
        ///   （リソースの 401 は、WWW-Authenticate の DPoP の方式のチャレンジの error が use_dpop_nonce のとき。
        ///   ほかのパラメタは無視し、読めないチャレンジでは送り直さない。RFC 9449 7.1・9。#808）
        /// 縛られたトークンを Bearer で送ると断られるので、リソースへの要求では accessToken を渡すこと。
        /// </remarks>
        public static Task<HttpResponseMessage> SendWithDPoPAsync(
            Func<HttpRequestMessage> createRequest, JWS signer, JObject publicJwk, string accessToken)
        {
            return OAuth2AndOIDCClient.SendWithDPoPAsync(createRequest, signer, publicJwk, accessToken, null);
        }

        /// <summary>DPoP の証明を添えて送る（使う HttpClient を指定する版。#719）</summary>
        /// <param name="createRequest">Func（要求を作る。nonce を求められたら作り直して送り直すため、毎回新しく作ること）</param>
        /// <param name="signer">JWS（クライアントの秘密鍵。JwsFactory.CreateFromPrivateJwk など）</param>
        /// <param name="publicJwk">JObject（その鍵の公開鍵）</param>
        /// <param name="accessToken">string（リソースへの要求なら access_token。Authorization: DPoP と ath を付ける。null なら付けない）</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの。nonce の送り直しも、同じ HttpClient で行う）</param>
        /// <returns>HttpResponseMessage</returns>
        /// <remarks>
        /// 自由に利用できる。動作は SendWithDPoPAsync(createRequest, signer, publicJwk, accessToken) と同じ。
        /// 応答の DPoP-Nonce は、HttpClient を問わず、オリジンごとに覚える（nonce はサーバが発行する値で、送る HttpClient に依らない）。
        /// </remarks>
        public static async Task<HttpResponseMessage> SendWithDPoPAsync(
            Func<HttpRequestMessage> createRequest, JWS signer, JObject publicJwk, string accessToken,
            HttpClient httpClient)
        {
            if (createRequest == null)
            {
                throw new ArgumentNullException(nameof(createRequest));
            }

            HttpResponseMessage httpResponseMessage = null;
            string usedNonce = null;

            for (int i = 0; i < 2; i++)
            {
                HttpRequestMessage httpRequestMessage = createRequest();
                string origin = httpRequestMessage.RequestUri.GetLeftPart(UriPartial.Authority);

                lock (OAuth2AndOIDCClient._dpopNoncesLock)
                {
                    OAuth2AndOIDCClient._dpopNonces.TryGetValue(origin, out usedNonce);
                }

                httpRequestMessage.Headers.Add(OAuth2AndOIDCConst.HttpHeader_DPoP,
                    DPoPProof.Create(signer, publicJwk,
                        httpRequestMessage.Method.Method, httpRequestMessage.RequestUri.AbsoluteUri,
                        accessToken, usedNonce));

                if (!string.IsNullOrEmpty(accessToken))
                {
                    httpRequestMessage.Headers.Authorization =
                        AuthenticationHeader.CreateDPoPAuthenticationHeaderValue(accessToken);
                }

                httpResponseMessage = await OAuth2AndOIDCClient.SendCoreAsync(httpRequestMessage, httpClient).ConfigureAwait(false);

                // 応答の DPoP-Nonce を覚える（成功の応答にも付くことがある）。
                string nonce = OAuth2AndOIDCClient.GetDPoPNonce(httpResponseMessage);

                if (string.IsNullOrEmpty(nonce))
                {
                    break;
                }

                lock (OAuth2AndOIDCClient._dpopNoncesLock)
                {
                    OAuth2AndOIDCClient._dpopNonces[origin] = nonce;
                }

                if (nonce == usedNonce
                    || !await OAuth2AndOIDCClient.IsUseDPoPNonceAsync(httpResponseMessage).ConfigureAwait(false))
                {
                    break;
                }

                // use_dpop_nonce : 新しい nonce を入れて、1 回だけ送り直す。
            }

            return httpResponseMessage;
        }

        /// <summary>DPoP の証明を添えて、Token エンドポイントへ要求する（パブリック クライアント）</summary>
        /// <param name="tokenEndpointUri">Uri</param>
        /// <param name="body">Dictionary（grant_type などの本文。client_id も入れること）</param>
        /// <param name="signer">JWS（クライアントの秘密鍵）</param>
        /// <param name="publicJwk">JObject（その鍵の公開鍵）</param>
        /// <returns>結果のJSON文字列（token_type は DPoP になる）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// 認可コード（PKCE）・refresh_token など、grant_type を問わない。引数の Dictionary は変えない。
        /// 返る access_token は鍵に縛られる（cnf.jkt）ので、使うときも同じ鍵の証明が要る。
        /// </remarks>
        public static Task<string> TokenRequestWithDPoPAsync(
            Uri tokenEndpointUri, Dictionary<string, string> body, JWS signer, JObject publicJwk)
        {
            return OAuth2AndOIDCClient.TokenRequestWithDPoPAsync(tokenEndpointUri, body, signer, publicJwk, null);
        }

        /// <summary>DPoP の証明を添えて、Token エンドポイントへ要求する（パブリック クライアント。使う HttpClient を指定する版。#719）</summary>
        /// <param name="tokenEndpointUri">Uri</param>
        /// <param name="body">Dictionary（grant_type などの本文。client_id も入れること）</param>
        /// <param name="signer">JWS（クライアントの秘密鍵）</param>
        /// <param name="publicJwk">JObject（その鍵の公開鍵）</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列（token_type は DPoP になる）</returns>
        /// <remarks>自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ。</remarks>
        public static async Task<string> TokenRequestWithDPoPAsync(
            Uri tokenEndpointUri, Dictionary<string, string> body, JWS signer, JObject publicJwk,
            HttpClient httpClient)
        {
            HttpResponseMessage httpResponseMessage = await OAuth2AndOIDCClient.SendWithDPoPAsync(
                () => new HttpRequestMessage(HttpMethod.Post, tokenEndpointUri)
                {
                    Content = new FormUrlEncodedContent(new Dictionary<string, string>(body))
                },
                signer, publicJwk, null, httpClient).ConfigureAwait(false);

            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        /// <summary>DPoP の証明を添えて、Token エンドポイントへ要求する（クライアント認証あり）</summary>
        /// <param name="tokenEndpointUri">Uri</param>
        /// <param name="body">Dictionary（grant_type などの本文）</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（client_secret_basic / client_secret_postで使用）</param>
        /// <param name="client_assertion">client_assertion（private_key_jwt / client_secret_jwtで使用）</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <param name="signer">JWS（クライアントの DPoP の秘密鍵）</param>
        /// <param name="publicJwk">JObject（その鍵の公開鍵）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 自由に利用できる。引数の Dictionary は変えない。
        /// 方式に必要な値が空なら、送らずに ArgumentNullException（jwt 系は client_assertion、client_secret_* と tls_client_auth は client_id。client_secret は検査しない。#678）。
        /// </remarks>
        public static Task<string> TokenRequestWithDPoPAsync(
            Uri tokenEndpointUri, Dictionary<string, string> body,
            string client_id, string client_secret, string client_assertion,
            OAuth2AndOIDCEnum.AuthMethods authMethod, JWS signer, JObject publicJwk)
        {
            return OAuth2AndOIDCClient.TokenRequestWithDPoPAsync(
                tokenEndpointUri, body, client_id, client_secret, client_assertion, authMethod, signer, publicJwk, null);
        }

        /// <summary>DPoP の証明を添えて、Token エンドポイントへ要求する（クライアント認証あり。使う HttpClient を指定する版。#719）</summary>
        /// <param name="tokenEndpointUri">Uri</param>
        /// <param name="body">Dictionary（grant_type などの本文）</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（client_secret_basic / client_secret_postで使用）</param>
        /// <param name="client_assertion">client_assertion（private_key_jwt / client_secret_jwtで使用）</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <param name="signer">JWS（クライアントの DPoP の秘密鍵）</param>
        /// <param name="publicJwk">JObject（その鍵の公開鍵）</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>
        /// 自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ。
        /// tls_client_auth では、クライアント証明書を載せた HttpClient を、この引数か HttpClient プロパティに渡す。
        /// </remarks>
        public static async Task<string> TokenRequestWithDPoPAsync(
            Uri tokenEndpointUri, Dictionary<string, string> body,
            string client_id, string client_secret, string client_assertion,
            OAuth2AndOIDCEnum.AuthMethods authMethod, JWS signer, JObject publicJwk, HttpClient httpClient)
        {
            HttpResponseMessage httpResponseMessage = await OAuth2AndOIDCClient.SendWithDPoPAsync(
                () =>
                {
                    HttpRequestMessage httpRequestMessage = new HttpRequestMessage(HttpMethod.Post, tokenEndpointUri);
                    Dictionary<string, string> b = new Dictionary<string, string>(body);

                    OAuth2AndOIDCClient.SetClientAuthentication(
                        httpRequestMessage, b, client_id, client_secret, client_assertion, authMethod, false);

                    httpRequestMessage.Content = new FormUrlEncodedContent(b);
                    return httpRequestMessage;
                },
                signer, publicJwk, null, httpClient).ConfigureAwait(false);

            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        /// <summary>DPoP で縛られた access_token で、UserInfo を呼び出す</summary>
        /// <param name="userInfoEndpointUri">Uri</param>
        /// <param name="accessToken">string</param>
        /// <param name="signer">JWS（トークンを縛った鍵の秘密鍵）</param>
        /// <param name="publicJwk">JObject（その鍵の公開鍵）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>自由に利用できる。Authorization: DPoP と、ath を入れた証明を添える（RFC 9449 7.1）。</remarks>
        public static Task<string> GetUserInfoAsync(
            Uri userInfoEndpointUri, string accessToken, JWS signer, JObject publicJwk)
        {
            return OAuth2AndOIDCClient.GetUserInfoAsync(userInfoEndpointUri, accessToken, signer, publicJwk, null);
        }

        /// <summary>DPoP で縛られた access_token で、UserInfo を呼び出す（使う HttpClient を指定する版。#719）</summary>
        /// <param name="userInfoEndpointUri">Uri</param>
        /// <param name="accessToken">string</param>
        /// <param name="signer">JWS（トークンを縛った鍵の秘密鍵）</param>
        /// <param name="publicJwk">JObject（その鍵の公開鍵）</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列</returns>
        /// <remarks>自由に利用できる。動作は、HttpClient を受けない同じ引数の版と同じ。</remarks>
        public static async Task<string> GetUserInfoAsync(
            Uri userInfoEndpointUri, string accessToken, JWS signer, JObject publicJwk, HttpClient httpClient)
        {
            HttpResponseMessage httpResponseMessage = await OAuth2AndOIDCClient.SendWithDPoPAsync(
                () => new HttpRequestMessage(HttpMethod.Get, userInfoEndpointUri),
                signer, publicJwk, accessToken, httpClient).ConfigureAwait(false);

            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        /// <summary>応答の DPoP-Nonce を読む</summary>
        /// <param name="httpResponseMessage">HttpResponseMessage</param>
        /// <returns>nonce（無ければ null）</returns>
        private static string GetDPoPNonce(HttpResponseMessage httpResponseMessage)
        {
            IEnumerable<string> values = null;

            if (httpResponseMessage.Headers.TryGetValues(OAuth2AndOIDCConst.HttpHeader_DPoPNonce, out values))
            {
                foreach (string value in values)
                {
                    return value;
                }
            }

            return null;
        }

        /// <summary>use_dpop_nonce で断られたか</summary>
        /// <param name="httpResponseMessage">HttpResponseMessage</param>
        /// <returns>断られたなら true</returns>
        /// <remarks>
        /// Token エンドポイントは本文（400）で、リソースは WWW-Authenticate（401）で返す（RFC 9449 8 / 9）。
        /// - **WWW-Authenticate は、認証パラメタとして読む**（RFC 9110 11.2 の auth-param）。
        ///   方式が DPoP（大文字・小文字を区別しない。RFC 9110 11.1）のチャレンジで、error の値が use_dpop_nonce のときだけ true。
        ///   ほかのパラメタ（realm・algs・error_description・知らないもの）は無視する（RFC 9449 7.1 : unknown parameters MUST be ignored）。
        ///   2026/12/17 までは、パラメタを読まずに use_dpop_nonce の文字を探していたので、
        ///   error 以外のパラメタの値に在っても、ほかの方式（Bearer など）のチャレンジでも送り直していた（#808）
        /// - 読めないチャレンジ（引用符が閉じていない・token68 の形など）は、use_dpop_nonce と見なさない。
        ///   同じ名前のパラメタが 2 つ在れば、その名前だけを無いものとする（error が 2 つなら、use_dpop_nonce と見なさない）
        /// - 本文の JSON の error を見るのは、従来どおり（400・401）
        /// </remarks>
        private static async Task<bool> IsUseDPoPNonceAsync(HttpResponseMessage httpResponseMessage)
        {
            if (httpResponseMessage.StatusCode == HttpStatusCode.Unauthorized)
            {
                foreach (AuthenticationHeaderValue value in httpResponseMessage.Headers.WwwAuthenticate)
                {
                    Dictionary<string, string> authParams = null;
                    string error = null;

                    if (string.Equals(value.Scheme, OAuth2AndOIDCConst.DPoP, StringComparison.OrdinalIgnoreCase)
                        && OAuth2AndOIDCClient.TryParseAuthParams(value.Parameter, out authParams)
                        && authParams.TryGetValue(OAuth2AndOIDCConst.error, out error)
                        && error == OAuth2AndOIDCConst.use_dpop_nonce)
                    {
                        return true;
                    }
                }
            }

            if (httpResponseMessage.StatusCode == HttpStatusCode.BadRequest
                || httpResponseMessage.StatusCode == HttpStatusCode.Unauthorized)
            {
                try
                {
                    // 本文はバッファされるので、呼び出し側でも読める。
                    string json = await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
                    JObject obj = JToken.Parse(json) as JObject;

                    return obj != null
                        && (string)obj[OAuth2AndOIDCConst.error] == OAuth2AndOIDCConst.use_dpop_nonce;
                }
                catch (Exception)
                {
                    // JSON でない。
                }
            }

            return false;
        }

        /// <summary>チャレンジの認証パラメタ（auth-param の並び）を読む</summary>
        /// <param name="parameter">AuthenticationHeaderValue.Parameter（方式の後ろ。null・空なら、パラメタは無い）</param>
        /// <param name="authParams">名前（大文字・小文字を区別しない）と値（quoted-string は、引用符と quoted-pair の \ を外したもの）</param>
        /// <returns>読めたら true。auth-param の並びとして読めないなら false</returns>
        /// <remarks>
        /// RFC 9110 11.2：auth-param = token BWS "=" BWS ( token / quoted-string )。並びは「,」区切り（5.6.1 の空の要素は飛ばす）。
        /// パラメタの名前は大文字・小文字を区別しない。1 つのチャレンジに同じ名前は 1 度だけ（11.2。送る側の MUST）なので、
        /// 2 度現れた名前は、どちらの値か決められないものとして authParams から外す（ほかのパラメタは読む。RFC 9449 7.1。#808）。
        /// token68 の形（11.2）は、パラメタとして読めないので false（#808）。
        /// </remarks>
        private static bool TryParseAuthParams(string parameter, out Dictionary<string, string> authParams)
        {
            authParams = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> duplicates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string text = parameter ?? "";
            int i = 0;

            while (true)
            {
                // OWS と、空の要素（「,」の連続）を飛ばす
                while (i < text.Length && (text[i] == ' ' || text[i] == '\t' || text[i] == ','))
                {
                    i++;
                }

                if (text.Length <= i)
                {
                    // 2 度現れた名前は、どちらの値か決められないので外す
                    foreach (string duplicate in duplicates)
                    {
                        authParams.Remove(duplicate);
                    }

                    return true;
                }

                // 名前（token）
                int start = i;
                while (i < text.Length && OAuth2AndOIDCClient.IsTChar(text[i]))
                {
                    i++;
                }

                if (i == start)
                {
                    return false;
                }

                string name = text.Substring(start, i - start);

                // BWS "=" BWS
                while (i < text.Length && (text[i] == ' ' || text[i] == '\t'))
                {
                    i++;
                }

                if (text.Length <= i || text[i] != '=')
                {
                    return false;
                }

                i++;

                while (i < text.Length && (text[i] == ' ' || text[i] == '\t'))
                {
                    i++;
                }

                // 値（token / quoted-string）
                string value = null;

                if (i < text.Length && text[i] == '"')
                {
                    StringBuilder sb = new StringBuilder();
                    i++;

                    while (true)
                    {
                        if (text.Length <= i)
                        {
                            return false; // 引用符が閉じていない
                        }

                        char c = text[i];

                        if (c == '"')
                        {
                            i++;
                            break;
                        }

                        if (c == '\\')
                        {
                            // quoted-pair（RFC 9110 5.6.4）
                            if (text.Length <= i + 1)
                            {
                                return false;
                            }

                            sb.Append(text[i + 1]);
                            i += 2;
                        }
                        else
                        {
                            sb.Append(c);
                            i++;
                        }
                    }

                    value = sb.ToString();
                }
                else
                {
                    start = i;
                    while (i < text.Length && OAuth2AndOIDCClient.IsTChar(text[i]))
                    {
                        i++;
                    }

                    if (i == start)
                    {
                        return false;
                    }

                    value = text.Substring(start, i - start);
                }

                if (authParams.ContainsKey(name))
                {
                    duplicates.Add(name); // 同じ名前は 1 度だけ（RFC 9110 11.2）。最後に外す
                }
                else
                {
                    authParams.Add(name, value);
                }

                // OWS の後は、「,」か終わり
                while (i < text.Length && (text[i] == ' ' || text[i] == '\t'))
                {
                    i++;
                }

                if (i < text.Length && text[i] != ',')
                {
                    return false;
                }
            }
        }

        /// <summary>tchar か（RFC 9110 5.6.2）</summary>
        /// <param name="c">char</param>
        /// <returns>tchar なら true</returns>
        private static bool IsTChar(char c)
        {
            return ('0' <= c && c <= '9') || ('A' <= c && c <= 'Z') || ('a' <= c && c <= 'z')
                || 0 <= "!#$%&'*+-.^_`|~".IndexOf(c);
        }

        #endregion
    }
}
