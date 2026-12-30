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
//* クラス名        ：Fapi1Controller
//* クラス日本語名  ：FAPI 1.0 の登録（client_mode = fapi1）で、認可コード フローを通す
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/11/07  玄人 幸道         新規作成（#668。汎用認証サイトの自己テストの FAPI1 を移した）
//*  2026/11/07  玄人 幸道         oauth2・oidc は private_key_jwt に PKCE を併せた（GetAccessTokenByCodeWithPkceAsync。#670）
//*  2026/11/07  玄人 幸道         Start は、照合した後に入力の文字列ではなく定数を使う（code scanning #59。振る舞いは変えない）
//*  2026/11/09  玄人 幸道         補助（client_assertion・JSON・クエリ）を Fapi2Controller と共有する（internal に。振る舞いは変えない。#668 の追加）
//*  2026/11/19  玄人 幸道         client_assertion・Request Object の署名を PS256 にした（MPAS の FAPI の登録は PS256・ES256 に限る。#709）
//*  2026/11/19  玄人 幸道         トークン要求の client_assertion の aud を issuer にした（RFC 10070。MPAS#398 から、トークン エンドポイントの URL は受けない。#710）
//*  2026/12/10  玄人 幸道         oauth2・oidc は、署名した Request Object を PAR に預けて送り、トークン要求と UserInfo に DPoP の証明を付けるようにした（MPAS#498・#499。#767）
//*  2026/12/20  玄人 幸道         DPoP の署名器を静的な 1 つにして共有するのをやめ、秘密鍵の JWK だけを持ち、署名器は要求ごとに作る（JWS はスレッドセーフでない。#839）
//*  2026/12/30  玄人 幸道         oauth2・oidc の送信者の拘束を、DPoP から mTLS（クライアント証明書。RFC 8705 §3）にし、
//*                                アクセス トークンの cnf.x5t#S256 が自分の証明書の指紋でなければ断るようにした（FAPI 1.0 Advanced §5.2.2 の 5。#859）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Security.Pwd;
using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Util;

using SpRp_MVC.Auth;
using SpRp_MVC.Models;

namespace SpRp_MVC.Controllers
{
    /// <summary>FAPI 1.0 の登録で、認可コード フローを通す</summary>
    /// <remarks>
    /// **汎用認証サイト（MPAS）の自己テストの FAPI1 を、別の配備で動く本物のクライアントに移したもの**（#668）。
    /// 自己テストは 1 つの環境でサーバとクライアントを兼ねるので、**クライアント役の設定（`SpRp_*`）だけで通ることは、ここで確かめる。**
    ///
    /// | flow | client_id | scope | 認可要求 | トークン要求 |
    /// |---|---|---|---|---|
    /// | `oauth2` | `OAuth2AndOidcClientID` | `SpRp_Fapi1OAuth2Scope`（openid なし） | **署名した Request Object を PAR に預ける**（`private_key_jwt`） | **`private_key_jwt`（RFC 7523 §2.2）＋ PKCE S256**。トークンはクライアント証明書に縛られる（mTLS。RFC 8705 §3） |
    /// | `oidc` | 同上 | `SpRp_Scope`（openid あり。nonce を送る） | 同上 | 同上 |
    /// | `pkce` | **`SpRp_Fapi1PkceClientID`** | `SpRp_Scope`（同上） | **平文のクエリ** | **クライアント認証なし**（PKCE S256 の code_verifier だけ。RFC 7636） |
    ///
    /// **MPAS は fapi1 の登録に、FAPI 1.0 Advanced §5.2.2 の次を強制する**（MultiPurposeAuthSite#512 から。#767）。
    /// - **署名した Request Object**（1。MPAS#498）：`oauth2`・`oidc` は、Request Object を PAR（RFC 9126）に預け、
    ///   `client_id` ＋ `request_uri` だけでリダイレクトする（PAR は fapi1 では任意（11）だが、MPAS 独自の `/ros` と違い Keycloak にもある）
    /// - **送信者に縛ったアクセス トークン**（5。MPAS#499）：`oauth2`・`oidc` は、トークン要求と UserInfo を、クライアント証明書の mTLS で送り（RFC 8705 §3）、
    ///   アクセス トークンの `cnf.x5t#S256` が自分の証明書の指紋でなければ断る（#859。それまでは DPoP。#767）。
    ///   **FAPI 1.0 Advanced が定める拘束は mTLS**（DPoP は FAPI 2.0 で入った。FAPI2 の `par`・`ros` は DPoP のまま）。
    ///   **IdP がクライアント証明書を受けるときだけ通る**（スタブは `StubCompose.ps1 -Mtls`。Keycloak は常に受ける）。
    ///   証明書は、起動のときに部品の HttpClient に載せる（`Program.CreateHttpClient`。`SpRp_ClientCertPfxFilePath`）
    /// - **クライアント認証**（14・16。MPAS#500）：`private_key_jwt`（か mTLS）。**PKCE だけの引き換えは通らない**
    ///
    /// **`pkce` は、FAPI 1.0 Advanced が認めない公開クライアント**（16）で、Request Object に署名する鍵も持たない。
    /// **MPAS では認可要求の段で断られる**（E2E は、スタブでは断られることを見る対照、Keycloak では正常として回す）。
    /// FAPI を強制しない IdP（Keycloak の既定）での、PKCE だけのクライアントの例として残す。
    /// **どの flow も code_challenge（S256）を送り、トークン要求で code_verifier を送る**
    /// （IdP が code_verifier を検証すれば、コンフィデンシャル クライアントでも code の差し替えを防げる）。
    ///
    /// **response_mode は `query`（既定）か `query.jwt`（JARM）。** JARM を求めたのに素の応答が来たら、断る（素の応答へ落とさせない）。
    /// </remarks>
    public class Fapi1Controller : Controller
    {
        #region 定数

        /// <summary>flow : openid なし ＋ private_key_jwt ＋ PKCE</summary>
        public const string FlowOAuth2 = "oauth2";

        /// <summary>flow : openid ＋ private_key_jwt ＋ PKCE</summary>
        public const string FlowOidc = "oidc";

        /// <summary>flow : openid ＋ PKCE S256（クライアント認証なし）</summary>
        public const string FlowPkce = "pkce";

        /// <summary>response_mode : JARM（JARM §2.3.1）</summary>
        public const string ResponseModeQueryJwt = "query.jwt";

        /// <summary>セッションのキー（認可要求から戻りまでの間だけ置く）</summary>
        private const string SessionKey = "SpRp_MVC.Fapi1";

        /// <summary>Request Object の有効期間（FAPI 2.0 Message Signing §5.3.1 は、exp - nbf を 60 分以下に求める。FAPI1 も同じ値を使う）</summary>
        internal static readonly TimeSpan RequestObjectLifetime = TimeSpan.FromMinutes(5);

        /// <summary>DPoP の鍵（秘密鍵の JWK。プロセスごとに 1 つ。EC の P-256。FAPI2 の par・ros で使う。#725。FAPI1 は #859 で mTLS にした）</summary>
        /// <remarks>
        /// **DPoP の鍵は、登録が要らない**（その場で作り、トークンはその鍵の指紋（`cnf.jkt`）に縛られる。RFC 9449 §1・§6）。
        /// **トークン要求と UserInfo は、同じ鍵で証明する**（1 回の戻りの中で使い終わるので、プロセスごとの鍵で足りる）。
        /// **共有するのは JWK だけで、署名器（JWS）は要求ごとに CreateDPoPSigner で作る**（JWS はスレッドセーフでない。鍵のオブジェクトを使い回すので、
        /// 要求の間で共有して並行に使わない。#839）。
        /// </remarks>
        internal static readonly Lazy<JObject> DPoPKey =
            new Lazy<JObject>(Fapi1Controller.CreateDPoPKey);

        #endregion

        #region 認可要求

        /// <summary>認可要求を組み立てて、IdP へリダイレクトする</summary>
        /// <param name="flow">oauth2 / oidc / pkce</param>
        /// <param name="responseMode">空（query）/ query.jwt</param>
        /// <returns>IActionResult</returns>
        [HttpGet]
        public async Task<IActionResult> Start(string flow = FlowOidc, string responseMode = "")
        {
            if (flow != FlowOAuth2 && flow != FlowOidc && flow != FlowPkce)
            {
                return this.BadRequest("flow は oauth2 / oidc / pkce のどれかです。");
            }

            responseMode = responseMode ?? "";
            if (responseMode != "" && responseMode != ResponseModeQueryJwt)
            {
                return this.BadRequest("responseMode は 空 / query.jwt のどちらかです。");
            }

            // **照合した後は、入力の文字列ではなく、定数を使う**（リダイレクト先の URL・セッションに、利用者の値を流さない）。
            //   許可リストで照合済みなので値は同じだが、入力の変数をそのまま連結すると、
            //   照合を経ていない値と区別が付かない（CodeQL の cs/web/unvalidated-url-redirection もそう読む）。
            string checkedFlow = (flow == FlowOAuth2) ? FlowOAuth2 : (flow == FlowPkce) ? FlowPkce : FlowOidc;
            string checkedMode = (responseMode == ResponseModeQueryJwt) ? ResponseModeQueryJwt : "";

            Discovery discovery = await Discovery.LoadAsync(
                CmnClientParams.SpRp_DiscoveryUri, CmnClientParams.Isser);

            // **state・nonce・code_verifier は、推測できない乱数**（RFC 6749 §10.12、RFC 7636 §7.1）
            Fapi1Session s = new Fapi1Session
            {
                Flow = checkedFlow,
                ClientId = Fapi1Controller.ClientIdOf(checkedFlow),
                ResponseMode = checkedMode,
                State = GetPassword.Base64UrlSecret(32),
                Nonce = checkedFlow == FlowOAuth2 ? null : GetPassword.Base64UrlSecret(32),
                // **どの flow も PKCE を付ける**（private_key_jwt の flow も併せる。#670）
                CodeVerifier = GetPassword.Base64UrlSecret(50),
            };

            string scope = checkedFlow == FlowOAuth2
                ? GetConfigParameter.GetConfigValue("SpRp_Fapi1OAuth2Scope")
                : GetConfigParameter.GetConfigValue("SpRp_Scope");
            string codeChallenge = OAuth2AndOIDCClient.PKCE_S256_CodeChallengeMethod(s.CodeVerifier);

            if (checkedFlow == FlowPkce)
            {
                // **pkce は、平文のクエリ**（公開クライアントは、Request Object に署名する鍵を持たない。
                //   MPAS の fapi1 の登録は、署名した Request Object を伴わない認可要求を断る。MPAS#498。#767）
                Dictionary<string, string> query = new Dictionary<string, string>
                {
                    { OAuth2AndOIDCConst.client_id, s.ClientId },
                    { OAuth2AndOIDCConst.response_type, OAuth2AndOIDCConst.AuthorizationCodeResponseType },
                    { OAuth2AndOIDCConst.scope, scope },
                    { OAuth2AndOIDCConst.redirect_uri, CmnClientParams.SpRp_RedirectUri },
                    { OAuth2AndOIDCConst.state, s.State },
                    { OAuth2AndOIDCConst.nonce, s.Nonce },
                    { OAuth2AndOIDCConst.code_challenge, codeChallenge },
                    { OAuth2AndOIDCConst.code_challenge_method, OAuth2AndOIDCConst.PKCE_S256 },
                };

                if (checkedMode != "")
                {
                    query.Add(OAuth2AndOIDCConst.response_mode, checkedMode);
                }

                this.HttpContext.Session.SetString(SessionKey, JsonConvert.SerializeObject(s));

                return this.Redirect(discovery.AuthorizationEndpoint.AbsoluteUri
                    + "?" + Fapi1Controller.BuildQuery(query));
            }

            #region oauth2・oidc：署名した Request Object（JAR）を PAR に預ける（FAPI 1.0 Advanced §5.2.2 の 1。MPAS#498。#767）

            Fapi1Result failed = new Fapi1Result
            {
                Flow = checkedFlow,
                PushedTo = Fapi1Controller.PushedToOf(checkedFlow),
                ResponseMode = checkedMode == "" ? "query" : checkedMode,
            };

            if (discovery.PushedAuthorizationRequestEndpoint == null)
            {
                failed.Error = "Discovery に pushed_authorization_request_endpoint がありません。";
                return this.View("Result", failed);
            }

            // **Request Object には、認可要求のパラメタをすべて入れる**（FAPI 1.0 Advanced §5.2.2 の 10 は、Request Object の中の値だけを使うことを求める）。
            //   **aud は issuer**（RFC 9101 §4）。**署名は PS256**（FAPI 1.0 Advanced §8.6）。nonce は、oauth2 では null（RequestObject.Create は空なら入れない）。
            //   **code_challenge_method は空で渡す**（RequestObject.Create が S256 を明示して入れる。Fapi2Controller と同じ）
            string requestObject = RequestObject.Create(
                s.ClientId, CmnClientParams.Isser,
                OAuth2AndOIDCConst.AuthorizationCodeResponseType, checkedMode,
                CmnClientParams.SpRp_RedirectUri, scope, s.State, s.Nonce,
                "", "", "", new ClaimsInRO(null, null, null),
                codeChallenge, "",
                Fapi1Controller.RequestObjectLifetime, Fapi1Controller.ClientRsaPrivateKey(), JwtConst.PS256);

            // **PAR は、トークン エンドポイントと同じクライアント認証を付ける**（RFC 9126 §2。private_key_jwt の aud は issuer）
            JObject pushed = Fapi1Controller.ParseJson(await OAuth2AndOIDCClient.PushAuthorizationRequestAsync(
                discovery.PushedAuthorizationRequestEndpoint, requestObject,
                s.ClientId, null, Fapi1Controller.CreateClientAssertion(s.ClientId, CmnClientParams.Isser),
                OAuth2AndOIDCEnum.AuthMethods.private_key_jwt));

            string requestUri = pushed == null ? null : (string)pushed[OAuth2AndOIDCConst.request_uri];
            if (string.IsNullOrEmpty(requestUri))
            {
                // **預けられなければ、リダイレクトしない**（IdP の応答をそのまま見せる）
                failed.Error = "Request Object を預けられませんでした : "
                    + (pushed == null ? "（JSON でない応答）" : (string)pushed[OAuth2AndOIDCConst.error] + " " + (string)pushed[OAuth2AndOIDCConst.error_description]);
                return this.View("Result", failed);
            }

            #endregion

            this.HttpContext.Session.SetString(SessionKey, JsonConvert.SerializeObject(s));

            // **認可要求は client_id と request_uri だけ**（RFC 9126 §4、RFC 9101 §5.2。値は預けた Request Object の中にある）
            return this.Redirect(discovery.AuthorizationEndpoint.AbsoluteUri + "?" + Fapi1Controller.BuildQuery(
                new Dictionary<string, string>
                {
                    { OAuth2AndOIDCConst.client_id, s.ClientId },
                    { OAuth2AndOIDCConst.request_uri, requestUri },
                }));
        }

        #endregion

        #region 戻り（SpRp_RedirectUri）

        /// <summary>認可応答を受け、トークンを引き換えて確かめる</summary>
        /// <param name="code">code（素の応答）</param>
        /// <param name="state">state（素の応答）</param>
        /// <param name="error">error（素の応答）</param>
        /// <param name="iss">iss（素の応答。RFC 9207）</param>
        /// <param name="response">response（JARM の応答）</param>
        /// <returns>IActionResult</returns>
        [HttpGet]
        public async Task<IActionResult> Callback(
            string code, string state, string error, string iss, string response)
        {
            Fapi1Result result = new Fapi1Result();

            try
            {
                result.Error = await this.HandleCallbackAsync(result, code, state, error, iss, response);
            }
            catch (Exception ex)
            {
                // **読めない値（JWT の形でない、など）は、例外になることがある**（CmnJwtToken.Verify）。失敗として見せる。
                result.Error = "例外 : " + ex.GetType().Name + " : " + ex.Message;
            }

            result.Ok = result.Error == null;
            return this.View("Result", result);
        }

        /// <summary>戻りの処理の本体</summary>
        /// <returns>失敗の理由（成功なら null）</returns>
        private async Task<string> HandleCallbackAsync(Fapi1Result result,
            string code, string state, string error, string iss, string response)
        {
            #region 認可要求のときの値（1 回だけ使う）

            string saved = this.HttpContext.Session.GetString(SessionKey);
            this.HttpContext.Session.Remove(SessionKey);

            if (string.IsNullOrEmpty(saved))
            {
                return "認可要求の記録がありません（セッションが切れたか、このサンプルから始めていない）。";
            }

            Fapi1Session s = JsonConvert.DeserializeObject<Fapi1Session>(saved);
            result.Flow = s.Flow;
            result.PushedTo = Fapi1Controller.PushedToOf(s.Flow);
            result.ResponseMode = s.ResponseMode == "" ? "query" : s.ResponseMode;

            string issuer = CmnClientParams.Isser;
            string clientId = s.ClientId;

            #endregion

            #region 応答を読む（JARM なら検証してから）

            if (s.ResponseMode == ResponseModeQueryJwt)
            {
                // **JARM を求めたのに素の応答なら、断る**（署名の無い応答に落とさせない）
                if (string.IsNullOrEmpty(response))
                {
                    return "JARM（query.jwt）を求めたのに、response がありません（素の応答は受けない）。";
                }

                (string jarmError, JObject payload) = await OpJwt.VerifyResponseObjectAsync(response, issuer, clientId);
                if (jarmError != null)
                {
                    return jarmError;
                }

                // **検証した応答の中の値だけを使う**（クエリの code・state は見ない）
                code = (string)payload[OAuth2AndOIDCConst.code];
                state = (string)payload[OAuth2AndOIDCConst.state];
                error = (string)payload[OAuth2AndOIDCConst.error];
                iss = null; // JARM の iss は、ResponseObject.Verify が確かめた
            }
            else if (!string.IsNullOrEmpty(response))
            {
                return "JARM を求めていないのに、response が来ました。";
            }

            #endregion

            #region state・iss・error

            // **state は、送った値と一致するか**（RFC 6749 §10.12。CSRF）
            if (!string.Equals(state, s.State, StringComparison.Ordinal))
            {
                return "state が、認可要求で送った値と違います。";
            }

            // **応答の iss は、在れば確かめる**（RFC 9207 §2.4。IdP の取り違え）
            if (!string.IsNullOrEmpty(iss) && !string.Equals(iss, issuer, StringComparison.Ordinal))
            {
                return "応答の iss（" + iss + "）が、期待する値と違います。";
            }

            if (!string.IsNullOrEmpty(error))
            {
                return "IdP がエラーを返しました : " + error;
            }

            if (string.IsNullOrEmpty(code))
            {
                return "code がありません。";
            }

            #endregion

            #region トークン要求

            Discovery discovery = await Discovery.LoadAsync(CmnClientParams.SpRp_DiscoveryUri, issuer);
            string tokenResponse;

            if (s.Flow == FlowPkce)
            {
                // **PKCE の code_verifier だけで引き換える**（秘密は送らない。fapi1 の登録は client_secret を通さない）
                result.AuthMethod = "PKCE（S256）";
                tokenResponse = await OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                    discovery.TokenEndpoint, clientId, null, CmnClientParams.SpRp_RedirectUri,
                    code, s.CodeVerifier);
            }
            else
            {
                // **private_key_jwt**（RFC 7523 §2.2）**＋ PKCE の code_verifier**（RFC 7636 §4.5。#670）。
                //   **aud は issuer**（RFC 10070 §4・§5。MPAS#398 から、トークン エンドポイントの URL は受けない。Keycloak も issuer を受ける）。
                //   **トークンは、TLS で提示したクライアント証明書に縛られる**（RFC 8705 §3。クライアント認証の方法とは独立。#859）。
                //   証明書は部品の HttpClient が載せるので、要求の形は変わらない
                result.AuthMethod = "private_key_jwt ＋ PKCE（S256）＋ mTLS の拘束";
                tokenResponse = await OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                    discovery.TokenEndpoint,
                    client_id: clientId, client_secret: null,
                    client_assertion: Fapi1Controller.CreateClientAssertion(clientId, issuer),
                    redirect_uri: CmnClientParams.SpRp_RedirectUri, code: code, code_verifier: s.CodeVerifier,
                    authMethod: OAuth2AndOIDCEnum.AuthMethods.private_key_jwt);
            }

            JObject token = Fapi1Controller.ParseJson(tokenResponse);
            if (token == null)
            {
                return "トークン応答を JSON として読めません。";
            }

            if (token.ContainsKey(OAuth2AndOIDCConst.error))
            {
                return "トークン要求が断られました : " + (string)token[OAuth2AndOIDCConst.error]
                    + " " + (string)token[OAuth2AndOIDCConst.error_description];
            }

            string accessToken = (string)token[OAuth2AndOIDCConst.AccessToken];
            if (string.IsNullOrEmpty(accessToken))
            {
                return "access_token がありません。";
            }

            result.TokenType = (string)token[OAuth2AndOIDCConst.token_type];

            // **oauth2・oidc は、証明書に縛られていないトークンなら断る**（FAPI 1.0 Advanced §5.2.2 の 5。#859）
            if (s.Flow != FlowPkce)
            {
                string bindingError = Fapi1Controller.VerifyCertificateBinding(accessToken, out string x5t);
                result.CnfX5tS256 = x5t;
                if (bindingError != null)
                {
                    return bindingError;
                }
            }

            #endregion

            if (s.Flow == FlowOAuth2)
            {
                // **openid を求めていないので、id_token も UserInfo も無い**（access_token を得たところまで）
                return null;
            }

            #region id_token・UserInfo

            string idToken = (string)token[OAuth2AndOIDCConst.IDToken];
            if (string.IsNullOrEmpty(idToken))
            {
                return "openid を求めたのに、id_token がありません。";
            }

            (string idError, JObject claims) = await OpJwt.VerifyIdTokenAsync(
                idToken, accessToken, code, issuer, clientId, s.Nonce);
            if (idError != null)
            {
                return idError;
            }

            result.IdTokenClaims = claims.ToString(Formatting.Indented);

            // **証明書に縛られたトークンは、同じ証明書の mTLS の接続で、Bearer として送る**（RFC 8705 §3。資源の側が、提示された証明書と cnf.x5t#S256 を照合する）。
            //   証明書は部品の HttpClient が載せるので、要求の形は Bearer と同じ
            JObject userInfo = Fapi1Controller.ParseJson(
                await OAuth2AndOIDCClient.GetUserInfoAsync(discovery.UserInfoEndpoint, accessToken));
            if (userInfo == null)
            {
                return "UserInfo の応答を JSON として読めません。";
            }

            // **エラーも JSON で返る**（RFC 6750 §3.1）ので、表示するだけでは成功と区別できない
            if (userInfo.ContainsKey(OAuth2AndOIDCConst.error))
            {
                return "UserInfo が断られました : " + (string)userInfo[OAuth2AndOIDCConst.error];
            }

            // **UserInfo の sub は、id_token の sub と一致しなければならない**（OpenID Connect Core 1.0 §5.3.2）
            if ((string)userInfo[OAuth2AndOIDCConst.sub] != (string)claims[OAuth2AndOIDCConst.sub])
            {
                return "UserInfo の sub が、id_token の sub と違います。";
            }

            result.UserInfo = userInfo.ToString(Formatting.Indented);

            #endregion

            return null;
        }

        #endregion

        #region 補助

        /// <summary>flow で使う client_id</summary>
        /// <param name="flow">flow</param>
        /// <returns>client_id</returns>
        private static string ClientIdOf(string flow)
        {
            return flow == FlowPkce
                ? GetConfigParameter.GetConfigValue("SpRp_Fapi1PkceClientID")
                : OAuth2AndOIDCParams.ClientID;
        }

        /// <summary>flow の預け先（画面の表示）</summary>
        /// <param name="flow">flow</param>
        /// <returns>PAR / 無し</returns>
        private static string PushedToOf(string flow)
        {
            return flow == FlowPkce ? "無し（平文のクエリ）" : "PAR（private_key_jwt）";
        }

        /// <summary>クライアントの秘密鍵（SpRp_RsaPfxFilePath。client_assertion・Request Object の署名に使う）</summary>
        /// <returns>RSAParameters（秘密鍵を含む）</returns>
        internal static RSAParameters ClientRsaPrivateKey()
        {
            DigitalSignX509 dsX509 = new DigitalSignX509(
                CmnClientParams.RsaPfxFilePath, CmnClientParams.RsaPfxPassword, HashAlgorithmName.SHA256);

            return ((RSA)dsX509.AsymmetricAlgorithm).ExportParameters(true);
        }

        /// <summary>DPoP の鍵を作る（EC の P-256。ES256 で署名する）</summary>
        /// <returns>秘密鍵の JWK</returns>
        private static JObject CreateDPoPKey()
        {
            using (ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                return JObject.Parse(new EccPrivateKeyConverter().ParamToJwk(ecdsa.ExportParameters(true)));
            }
        }

        /// <summary>DPoP の署名器を、その要求のために作る（鍵は DPoPKey。#839）</summary>
        /// <returns>署名する JWS と、公開鍵の JWK（DPoP の証明のヘッダに入れる。秘密の d は含まない）</returns>
        /// <remarks>要求の中では、トークン要求と UserInfo で、この署名器を順に使う（並行には使わない）。</remarks>
        internal static Tuple<JWS, JObject> CreateDPoPSigner()
        {
            JObject privateJwk = Fapi1Controller.DPoPKey.Value;
            return Tuple.Create(JwsFactory.CreateFromPrivateJwk(JwtConst.ES256, privateJwk), JwkOperator.ToPublic(privateJwk));
        }

        /// <summary>アクセス トークンが、自分のクライアント証明書に縛られているかを確かめる（FAPI1 の oauth2・oidc。#859。FAPI2 の par_mtls も使う。#867）</summary>
        /// <param name="accessToken">アクセス トークン（JWT）</param>
        /// <param name="x5t">トークンの cnf.x5t#S256（無ければ null。結果の画面に出す）</param>
        /// <returns>縛られていれば null、そうでなければ理由</returns>
        /// <remarks>
        /// **mTLS で縛っても token_type は Bearer のまま**（RFC 8705 §3）なので、トークン応答だけでは縛られたかが分からない。
        /// そこで、アクセス トークン（JWT）の **cnf.x5t#S256** を、自分の証明書（DER）の SHA-256 を BASE64URL した値（RFC 8705 §3.1）と比べる。
        ///
        /// **これは、IdP が縛ったかを見る、サンプルの自己診断である**（使ってよいかの判断は、資源の側が、提示された証明書と照合して行う）。
        /// - **署名は確かめない。** トークンは、サンプルがトークン エンドポイントから https で直に受け取ったもので、
        ///   相手と中身は TLS のサーバ検証が守っている。署名と縛りを照合するのは、トークンを受ける資源の側の役目である（RFC 8705 §3）
        /// - **アクセス トークンの中身は、ふつうクライアントからは見えないものとして扱う**（RFC 6749 §1.4）。
        ///   ここで読むのは確かめのためだけで、**トークンが JWT である IdP（MPAS・Keycloak）でだけ成り立つ**
        /// </remarks>
        internal static string VerifyCertificateBinding(string accessToken, out string x5t)
        {
            x5t = null;

            X509Certificate2 cert = Program.ClientCertificate;
            if (cert == null)
            {
                return "クライアント証明書（SpRp_ClientCertPfxFilePath）が設定されていません。トークンを証明書に縛れません。";
            }

            string[] parts = (accessToken ?? "").Split('.');
            if (parts.Length != 3)
            {
                return "access_token が JWT（JWS）ではありません。証明書に縛られたかを確かめられません。";
            }

            JObject payload;
            try
            {
                payload = Fapi1Controller.ParseJson(
                    new UTF8Encoding(false, true).GetString(CustomEncode.FromBase64UrlString(parts[1])));
            }
            catch (Exception)
            {
                payload = null;
            }

            if (payload == null)
            {
                return "access_token のペイロードを JSON として読めません。";
            }

            JToken x5tToken = (payload[OAuth2AndOIDCConst.cnf] as JObject)?[OAuth2AndOIDCConst.x5t_S256];
            x5t = x5tToken?.Type == JTokenType.String ? (string)x5tToken : null;
            if (string.IsNullOrEmpty(x5t))
            {
                return "access_token に cnf.x5t#S256 がありません。証明書に縛られていないトークンは受けない。";
            }

            string expected = CustomEncode.ToBase64UrlString(SHA256.HashData(cert.RawData));
            if (!string.Equals(x5t, expected, StringComparison.Ordinal))
            {
                return "access_token の cnf.x5t#S256 が、自分のクライアント証明書の指紋（" + expected + "）と違います。";
            }

            return null;
        }

        /// <summary>client_assertion（private_key_jwt）を作る</summary>
        /// <param name="clientId">client_id（iss・sub に入る）</param>
        /// <param name="aud">aud（トークン エンドポイント）</param>
        /// <returns>署名付き JWT</returns>
        /// <remarks>
        /// **鍵は SpRp_RsaPfxFilePath（クライアントの秘密鍵）。** IdP には、その公開鍵（JWK）を登録してある。
        /// **署名の alg は PS256**（RSASSA-PSS。FAPI の登録は、client_assertion の署名を PS256 か ES256 に限る。FAPI 2.0 Security Profile §5.4.1。#709）。
        /// 同じ RSA の鍵で、PS256 の署名ができる。
        /// **有効期間は短くする**（使い回されても、すぐ使えなくなるように）。
        /// </remarks>
        internal static string CreateClientAssertion(string clientId, string aud)
        {
            return JwtAssertion.CreateByRsa(
                clientId, aud, TimeSpan.FromMinutes(1), "", Fapi1Controller.ClientRsaPrivateKey(), JwtConst.PS256);
        }

        /// <summary>JSON を読む（読めなければ null）</summary>
        /// <param name="json">JSON</param>
        /// <returns>JObject</returns>
        internal static JObject ParseJson(string json)
        {
            try
            {
                return JObject.Parse(json ?? "");
            }
            catch (JsonReaderException)
            {
                return null;
            }
        }

        /// <summary>クエリ文字列を組み立てる（値は URL 符号化する）</summary>
        /// <param name="query">パラメタ</param>
        /// <returns>a=1&amp;b=2</returns>
        internal static string BuildQuery(Dictionary<string, string> query)
        {
            List<string> pairs = new List<string>();
            foreach (KeyValuePair<string, string> kv in query)
            {
                pairs.Add(Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value ?? ""));
            }
            return string.Join("&", pairs);
        }

        #endregion
    }
}
