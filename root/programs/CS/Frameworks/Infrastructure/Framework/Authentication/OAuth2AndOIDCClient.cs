//**********************************************************************************
//* Copyright (C) 2017 Hitachi Solutions,Ltd.
//**********************************************************************************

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
//* クラス名        ：OAuth2AndOIDCClient
//* クラス日本語名  ：OAuth2AndOIDCClient（ライブラリ）
//*
//* 作成日時        ：－
//* 作成者          ：－
//* 更新履歴        ：－
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2017/04/24  西野 大介         新規
//*  2018/08/10  西野 大介         汎用認証サイトからのコード移行
//*  2019/08/01  西野 大介         client_secret_postのサポートを追加
//*  2020/03/04  西野 大介         FAPI CIBAの認可リクエスト（WebAPI）を追加
//*  2020/12/18  西野 大介         Device AuthZの認可リクエスト（WebAPI）を追加
//*  2026/09/25  玄人 幸道         PAR（RFC 9126）とCIBAのRequest Object直接送信を追加
//*  2026/09/25  玄人 幸道         FAPI 2.0向けにprivate_key_jwt / tls_client_authを追加
//*  2026/09/26  玄人 幸道         private_key_jwtのトークン要求で、client_assertionも併せて送る
//*  2026/10/22  玄人 幸道         HttpClientのget・SendAsync、DPoP（RFC 9449）で送る口、
//*                                DCR（RFC 7591 / 7592）のクライアント側を追加（#634）
//*  2026/10/22  玄人 幸道         処理区分ごとに partial クラスへ分割した（OAuth2AndOIDCClient.*.cs）
//*  2026/10/22  玄人 幸道         公開情報を取りに行く GET を GetStringAsync（internal）に切り出した
//*  2026/11/08  玄人 幸道         SetClientAuthentication で、空では認証として成り立たない値を送る前に ArgumentNullException にした（#678）
//*  2026/11/09  玄人 幸道         SetClientAuthentication の remarks の根拠に、RFC 6749 §2.3.1 を足した（#678 の追補。#680 のレビューの指摘）
//*  2026/11/20  玄人 幸道         GetStringAsync（internal）に、使う HttpClient を指定できる版を追加（RemoteJwkSetStore.HttpClient のため。#707）
//*  2026/11/20  玄人 幸道         SendAsync に使う HttpClient を指定できる版を追加。送信を SendCoreAsync に寄せた（#719）
//*  2026/12/12  玄人 幸道         client_id が空なら送る前に ArgumentNullException にする RequireClientId（private）を追加（#784）
//*  2026/12/17  玄人 幸道         各口の送信（SendCoreAsync）で、送り先の URL が https（かループバックの http）でなければ、送らずに ArgumentException にした
//*                                （RFC 6749 10.3・10.4・10.8、RFC 6750 5.3、RFC 7009 2。設定 OAuth2AndOidcRequireHttps で外せる。汎用の SendAsync は確かめない。#806）
//*  2026/12/17  玄人 幸道         鍵・メタデータの取得（GetStringAsync）も、取得元の URL が https（かループバックの http）でなければ、取りに行かずに空文字を返すようにした
//*                                （OIDC Discovery 7.1・RFC 8414 6.1・SAML Metadata 4。設定 OAuth2AndOidcRequireHttps を共有する。#811）
//*  2027/01/01  玄人 幸道         鍵・メタデータの取得（GetStringAsync）で、リダイレクトを辿った応答と、成功（2xx）でない応答を、空文字にした（#888）
//*  2027/01/01  玄人 幸道         各口の送信（SendCoreAsync）で、HttpClient がリダイレクトを辿った応答を受けたら、InvalidOperationException にした。
//*                                HttpClient プロパティの remarks に、AllowAutoRedirect を false にして作ることを書いた（#889）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Diagnostics;

using System.Net.Http;

using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Util;

namespace Touryo.Infrastructure.Framework.Authentication
{
    // ライブラリ内でawaitする場合は、ConfigureAwait(false)を使う。

    /// <summary>OAuth2AndOIDCClient（ライブラリ）</summary>
    /// <remarks>
    /// 処理区分ごとに partial クラスのファイルへ分けている（公開 API は 1 つの型のまま）。
    ///
    /// | ファイル | 区分 |
    /// |---|---|
    /// | OAuth2AndOIDCClient.cs | 共有基盤（HttpClient・送信・クライアント認証） |
    /// | OAuth2AndOIDCClient.Grants.cs | 基本フロー（認可コード・PKCE・Client Credentials・ROPC） |
    /// | OAuth2AndOIDCClient.TokenManagement.cs | トークン運用・管理（Refresh・Revoke・Introspect） |
    /// | OAuth2AndOIDCClient.OpenIDConnect.cs | OpenID Connect・メタデータ・鍵（UserInfo・JWK Set・Discovery） |
    /// | OAuth2AndOIDCClient.ExtensionGrants.cs | 拡張グラント・分離フロー（JWT Bearer・Device AuthZ・CIBA） |
    /// | OAuth2AndOIDCClient.AuthZRequest.cs | 認可要求の保護（JAR の預け先・PAR） |
    /// | OAuth2AndOIDCClient.DPoP.cs | 送信者制約トークン（DPoP） |
    /// | OAuth2AndOIDCClient.ClientRegistration.cs | 動的クライアント登録（DCR） |
    ///
    /// **各エンドポイントの口は、送り先の URL が https でなければ、送らずに ArgumentException にする**（2026/12/17 から。#806）。
    /// 資格情報・トークン・認可グラントを送るので TLS が要る（RFC 6749 10.3・10.4・10.8、RFC 6750 5.3、RFC 7009 2 など）。
    /// ループバックの http（localhost・127.0.0.0/8・[::1]）は通す。設定 OAuth2AndOidcRequireHttps を false にすると確かめない
    /// （OAuth2AndOIDCParams.RequireHttps）。汎用の SendAsync は確かめない。
    /// **鍵・メタデータの取得（GetJwkSetAsync・GetDiscoveryDocumentAsync・GetRegistrationEndpointAsync、RemoteJwkSetStore・JwkSetStore・
    /// SAML2Metadata.GetAsync）も、取得元の URL が https でなければ取りに行かず、空（取れなかったとき）を返す**（2026/12/17 から。#811）。
    /// 例外にしないのは、取得の口の従来の約束（失敗しても例外にしない）に合わせたもの。判定と設定は、上と同じ。
    /// **HttpClient がリダイレクトを辿った応答は、各エンドポイントの口では InvalidOperationException にし（#889）、鍵・メタデータの取得では空にする（#888）**。
    /// 辿った時点で要求は辿った先へ送られているので、HttpClient は AllowAutoRedirect を false にして作ること（HttpClient プロパティの remarks）。
    /// </remarks>
    public partial class OAuth2AndOIDCClient
    {
        #region HttpClient

        /// <summary>HttpClient</summary>
        private static HttpClient _HttpClient = null;

        /// <summary>HttpClient</summary>
        /// <remarks>
        /// get は #634（H-1）で足した。利用側が、自分の渡した共有の HttpClient
        /// （TLS・プロキシ・クライアント証明書の扱いを揃えたもの）を、他のサーバ間通信にも使えるように。
        /// **HttpClient は、HttpClientHandler の AllowAutoRedirect を false にして作ること**（#889）。
        /// 既定（true）の HttpClient は 307・308 の転送を辿り、要求の本文（client_secret・認可コード・リフレッシュ トークンなど）を、
        /// 辿った先へ送り直す（net48 は 307、net10.0 は 307・308）。部品は、辿った応答を受けたら例外にし（送る口。#889）・空にする（鍵・メタデータの取得。#888）が、
        /// 送られた本文は取り戻せない。各口の引数で渡す HttpClient（#719）・RemoteJwkSetStore.HttpClient も同じ。
        /// 辿る HttpClient のままなら、これまで動いていた転送（同じホストの中の 301・302 も）は、送る口では InvalidOperationException になる（#889。送り先の URL を転送の後のものに直す）。
        /// AllowAutoRedirect = false なら、送る口は、受けた 3xx の応答（多くは空の本文）を、例外にせずに返す。
        /// <code>
        /// OAuth2AndOIDCClient.HttpClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        /// </code>
        /// </remarks>
        public static HttpClient HttpClient
        {
            get
            {
                return OAuth2AndOIDCClient._HttpClient;
            }
            set
            {
                OAuth2AndOIDCClient._HttpClient = value;
            }
        }

        /// <summary>この HttpClient で送る</summary>
        /// <param name="httpRequestMessage">HttpRequestMessage</param>
        /// <returns>HttpResponseMessage</returns>
        /// <remarks>
        /// 自由に利用できる（#634 の H-1）。
        /// ライブラリが口を持たない要求（ヘッダを足したい・状態コードを見たいなど）を、
        /// 同じ HttpClient で送るために使う。
        /// </remarks>
        public static Task<HttpResponseMessage> SendAsync(HttpRequestMessage httpRequestMessage)
        {
            return OAuth2AndOIDCClient.SendAsync(httpRequestMessage, null);
        }

        /// <summary>この HttpClient で送る（使う HttpClient を指定する版。#719）</summary>
        /// <param name="httpRequestMessage">HttpRequestMessage</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>HttpResponseMessage</returns>
        /// <remarks>
        /// 自由に利用できる。動作は SendAsync(httpRequestMessage) と同じで、送る HttpClient だけを呼び出しごとに選べる。
        /// 行き先の種類ごとに HttpClient を使い分けたいとき（登録できる相手が与えた URL は絞った HttpClient、
        /// 上流の IdP は共有の HttpClient、など）に使う。引数の HttpClient が失敗しても、共有には倒さない。
        /// **送り先の URL が https かは確かめない**（各口と違う。#806）。中身（資格情報・トークンを載せるか）を部品が知らないので、
        /// 利用者が組み立てた要求を、そのまま送る。資格情報・トークンを載せるなら、https の URL で送ること（RFC 6750 5.3 など）。
        /// </remarks>
        public static async Task<HttpResponseMessage> SendAsync(HttpRequestMessage httpRequestMessage, HttpClient httpClient)
        {
            if (httpRequestMessage == null)
            {
                throw new ArgumentNullException(nameof(httpRequestMessage));
            }

            return await OAuth2AndOIDCClient.SendRawAsync(httpRequestMessage, httpClient).ConfigureAwait(false);
        }

        /// <summary>送る（引数の HttpClient、無ければ HttpClient プロパティの共有のもの）</summary>
        /// <param name="httpRequestMessage">HttpRequestMessage</param>
        /// <param name="httpClient">HttpClient（null なら、共有のもの）</param>
        /// <returns>HttpResponseMessage</returns>
        /// <remarks>
        /// 各口の送信は、ここを通す（#719）。どちらも null なら、従来どおり NullReferenceException になる（挙動は変えない）。
        /// 引数の HttpClient が失敗しても、共有には倒さない（絞った行き先を、共有で迂回しない。#707・#718 と同じ）。
        /// 送る前に、送り先の URL が https（かループバックの http）かを確かめ、違えば送らずに ArgumentException にする（#806）。
        /// 各口は、クライアントの資格情報・トークン・認可グラントを送るので、TLS が要る
        /// （RFC 6749 10.3・10.4・10.8、RFC 6750 5.3、RFC 7009 2、RFC 8628 3.1、CIBA Core 7、RFC 7591 3、RFC 9449 2）。
        /// 設定 OAuth2AndOidcRequireHttps が false なら確かめない（OAuth2AndOIDCParams.RequireHttps）。
        /// 鍵・メタデータの取得（GetStringAsync）は、ここを通らず、同じ判定（IsAllowedEndpoint）で、例外にせずに空文字を返す（#811）。
        /// **HttpClient がリダイレクトを辿った応答（応答の RequestMessage.RequestUri が、送った URL と違う）を受けたら、InvalidOperationException にする**（#889。判定は IsRedirected。#888 と同じ）。
        /// 辿った先が作った応答（トークンの応答など）を、送り先の応答として使わないため。
        /// ただし、HttpClient が 307・308 を辿った時点で、要求の本文（client_secret・認可コードなど）は辿った先へ送られている（net48 は 307、net10.0 は 307・308。Authorization ヘッダは外される）。
        /// **送る前に防げるのは、HttpClient を作る利用者だけ**なので、HttpClient は HttpClientHandler の AllowAutoRedirect を false にして作ること（HttpClient プロパティの remarks）。
        /// **利用者への影響**：辿る HttpClient（既定）で、これまで動いていた転送（同じホストの中の 301・302 も）は、例外になる。送り先の URL を、転送の後のものに直す。
        /// AllowAutoRedirect = false の HttpClient が受けた 3xx は、辿っていないので例外にせず、従来どおり、その応答を返す（各口は、その本文（多くは空）を返す）。
        /// 2026-12-31 までは、辿った応答もそのまま返していた。
        /// </remarks>
        private static Task<HttpResponseMessage> SendCoreAsync(HttpRequestMessage httpRequestMessage, HttpClient httpClient)
        {
            HttpClient client = httpClient ?? OAuth2AndOIDCClient._HttpClient;
            Uri requestUri = httpRequestMessage.RequestUri;
            OAuth2AndOIDCClient.RequireHttps(requestUri, client);

            // 送るまでの例外（ArgumentException・NullReferenceException）は、従来どおり同期で投げる。
            Task<HttpResponseMessage> sending = OAuth2AndOIDCClient.SendRawAsync(httpRequestMessage, client);
            return OAuth2AndOIDCClient.RejectRedirectedAsync(sending, requestUri, client);
        }

        /// <summary>HttpClient がリダイレクトを辿った応答なら、InvalidOperationException（#889）</summary>
        /// <param name="sending">送っている Task</param>
        /// <param name="requestUri">送った URL</param>
        /// <param name="client">HttpClient</param>
        /// <returns>HttpResponseMessage（辿っていない応答）</returns>
        private static async Task<HttpResponseMessage> RejectRedirectedAsync(Task<HttpResponseMessage> sending, Uri requestUri, HttpClient client)
        {
            HttpResponseMessage response = await sending.ConfigureAwait(false);

            if (OAuth2AndOIDCClient.IsRedirected(requestUri, client, response))
            {
                response.Dispose();
                throw new InvalidOperationException(
                    "The HttpClient followed a redirect from the endpoint URL. "
                    + "The response of the redirected location is not used because the request carries credentials or tokens. "
                    + "Create the HttpClient with HttpClientHandler.AllowAutoRedirect = false, and set the endpoint URL to the final location.");
            }

            return response;
        }

        /// <summary>送る（送り先の URL を確かめない）</summary>
        /// <param name="httpRequestMessage">HttpRequestMessage</param>
        /// <param name="httpClient">HttpClient（null なら、共有のもの）</param>
        /// <returns>HttpResponseMessage</returns>
        /// <remarks>汎用の SendAsync が使う（#806）。各口は SendCoreAsync を通す。</remarks>
        private static Task<HttpResponseMessage> SendRawAsync(HttpRequestMessage httpRequestMessage, HttpClient httpClient)
        {
            return (httpClient ?? OAuth2AndOIDCClient._HttpClient).SendAsync(httpRequestMessage);
        }

        /// <summary>送り先の URL が https（かループバックの http）でなければ、ArgumentException</summary>
        /// <param name="requestUri">Uri（要求の URL。相対なら、HttpClient の BaseAddress と合わせて見る）</param>
        /// <param name="client">HttpClient（null でもよい）</param>
        /// <remarks>判定は IsAllowedEndpoint（#806）。</remarks>
        private static void RequireHttps(Uri requestUri, HttpClient client)
        {
            if (!OAuth2AndOIDCClient.IsAllowedEndpoint(requestUri, client))
            {
                throw new ArgumentException(
                    "The endpoint URL must use the https scheme (except for the loopback interface) "
                    + "because the request carries credentials or tokens. "
                    + "Set OAuth2AndOidcRequireHttps to false to send to a plain http endpoint.");
            }
        }

        /// <summary>送り先・取得元の URL が https（かループバックの http）か</summary>
        /// <param name="requestUri">Uri（要求の URL。相対なら、HttpClient の BaseAddress と合わせて見る）</param>
        /// <param name="client">HttpClient（null でもよい）</param>
        /// <returns>送ってよい・取りに行ってよいなら true</returns>
        /// <remarks>
        /// 判定は UriOperator.IsHttpsOrLoopback（鍵の出どころの判定 RemoteJwkSetStore.IsUsableKeySource と同じ。#806・#811）。
        /// 設定 OAuth2AndOidcRequireHttps が false なら、常に true（OAuth2AndOIDCParams.RequireHttps）。
        /// 相対の URL で BaseAddress も無いとき・URL が無いときは true（ここでは断らない。HttpClient が、送る前に InvalidOperationException にする。従来どおり）。
        /// </remarks>
        private static bool IsAllowedEndpoint(Uri requestUri, HttpClient client)
        {
            if (!OAuth2AndOIDCParams.RequireHttps)
            {
                return true;
            }

            Uri uri = requestUri;

            if (uri != null && !uri.IsAbsoluteUri)
            {
                uri = (client != null && client.BaseAddress != null) ? new Uri(client.BaseAddress, uri) : null;
            }
            else if (uri == null && client != null)
            {
                uri = client.BaseAddress;
            }

            if (uri == null)
            {
                return true;
            }

            return UriOperator.IsHttpsOrLoopback(uri.AbsoluteUri);
        }

        /// <summary>URL を GET して、本文を返す（失敗しても例外にしない）</summary>
        /// <param name="uri">Uri</param>
        /// <returns>本文（HttpClient が無い・通信に失敗したときは空文字）</returns>
        /// <remarks>
        /// 相手の公開情報（JWK Set・Discovery・SAML2 メタデータ）を取りに行く口が共有する。
        /// 以前は GetJwkSetAsync の中身で、名前が JwkSet のまま他の取得にも使われていた。
        /// 取れなくても例外にしない（呼び出し側が、設定の値など別の手段に倒せるように）。
        /// **取得元の URL が https（かループバックの http）でなければ、取りに行かずに空文字を返す**（#811。IsAllowedEndpoint）。
        /// **HttpClient がリダイレクトを辿った応答（応答の RequestMessage.RequestUri が、送った URL と違う）は、本文を読まずに空文字を返す**（#888）。
        /// 信頼した jwks_uri などが別の場所へ転送すると、その場所の鍵・メタデータを使うことになるため（同じホストの中の転送も断る）。
        /// 利用者の HttpClient の設定（AllowAutoRedirect）は変えない。URL を移したときは、設定の URL を転送の後のものに直す。
        /// 応答の RequestMessage・RequestUri が無い（独自の HttpMessageHandler など）ときは、辿っていないとみなす。
        /// **成功（2xx）でない応答も、本文を読まずに空文字を返す**（#888。2026-12-31 までは状態コードを見ず、エラーの本文もそのまま返していた）。
        /// ただし、設定 OAuth2AndOidcRequireHttps の値が true / false 以外なら FrameworkException（設定の誤りは、通信の失敗と違い、例外で知らせる）。
        /// </remarks>
        internal static Task<string> GetStringAsync(Uri uri)
        {
            return OAuth2AndOIDCClient.GetStringAsync(uri, null);
        }

        /// <summary>URL を GET して、本文を返す（失敗しても例外にしない。使う HttpClient を指定できる版）</summary>
        /// <param name="uri">Uri</param>
        /// <param name="httpClient">HttpClient（null なら、HttpClient プロパティの共有のもの。#707）</param>
        /// <returns>本文（HttpClient が無い・通信に失敗したときは空文字）</returns>
        /// <remarks>
        /// RemoteJwkSetStore.HttpClient（jwks_uri などを取りに行く専用の HttpClient）を使うための口。
        /// 取れなくても例外にしない・リダイレクトを辿った応答と 2xx でない応答を空文字にすることは、上の版と同じ（#888）。
        /// </remarks>
        internal static async Task<string> GetStringAsync(Uri uri, HttpClient httpClient)
        {
            HttpClient client = httpClient ?? OAuth2AndOIDCClient._HttpClient;

            // 通信用の変数
            HttpRequestMessage httpRequestMessage = null;
            HttpResponseMessage httpResponseMessage = null;

            // HttpRequestMessage (Method & RequestUri)
            httpRequestMessage = new HttpRequestMessage
            {
                Method = HttpMethod.Get,
                RequestUri = uri,
            };

            // HttpResponseMessage

            // ピーキーな jwks_uri 実装に例外処理を追加
            if (client == null)
            {
                // HttpClientが無い。
                Debug.WriteLine("HttpClient is not set in OAuth2AndOIDCClient.GetStringAsync method.");
            }
            else if (!OAuth2AndOIDCClient.IsAllowedEndpoint(uri, client))
            {
                // 取得元が https（かループバックの http）でない（OIDC Discovery 7.1・RFC 8414 6.1・SAML Metadata 4。#811）。
                Debug.WriteLine("The URL is not https in OAuth2AndOIDCClient.GetStringAsync method.");
            }
            else
            {
                try
                {
                    httpResponseMessage = await client.SendAsync(httpRequestMessage).ConfigureAwait(false);

                    if (OAuth2AndOIDCClient.IsRedirected(uri, client, httpResponseMessage))
                    {
                        // リダイレクトを辿った（辿った先の鍵・メタデータを使わない。#888）。
                        Debug.WriteLine("The response was redirected in OAuth2AndOIDCClient.GetStringAsync method.");
                    }
                    else if (!httpResponseMessage.IsSuccessStatusCode)
                    {
                        // 成功（2xx）でない（エラーの本文を、鍵・メタデータとして返さない。#888）。
                        Debug.WriteLine("The response status is not success in OAuth2AndOIDCClient.GetStringAsync method.");
                    }
                    else
                    {
                        return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                {
                    // HttpClientで失敗。
                    Debug.WriteLine("Exception was catched in OAuth2AndOIDCClient.GetStringAsync method: " + ex.ToString());
                }
            }

            return ""; // 空
        }

        /// <summary>HttpClient が、リダイレクトを辿った応答か</summary>
        /// <param name="requestUri">送った URL（相対なら、HttpClient の BaseAddress と合わせて見る）</param>
        /// <param name="client">HttpClient</param>
        /// <param name="response">HttpResponseMessage</param>
        /// <returns>辿ったなら true</returns>
        /// <remarks>
        /// HttpClientHandler は、辿った先の URL を、応答の RequestMessage.RequestUri に書き戻す（net48・net10.0。#888 のテストで確かめた）。
        /// 比べるのは scheme・ホスト・ポート・パス・クエリ（フラグメントは送らないので比べない）。
        /// 応答の RequestMessage・RequestUri が無いとき・送った URL が絶対にならないときは、false（辿ったとは言えない）。
        /// </remarks>
        private static bool IsRedirected(Uri requestUri, HttpClient client, HttpResponseMessage response)
        {
            if (response == null || response.RequestMessage == null || response.RequestMessage.RequestUri == null)
            {
                return false;
            }

            Uri sent = requestUri;
            if (sent != null && !sent.IsAbsoluteUri)
            {
                sent = (client != null && client.BaseAddress != null) ? new Uri(client.BaseAddress, sent) : null;
            }
            else if (sent == null && client != null)
            {
                sent = client.BaseAddress;
            }

            Uri received = response.RequestMessage.RequestUri;
            if (sent == null || !received.IsAbsoluteUri)
            {
                return false;
            }

            return Uri.Compare(sent, received, UriComponents.HttpRequestUrl,
                UriFormat.UriEscaped, StringComparison.Ordinal) != 0;
        }

        #endregion

        #region クライアント認証（RFC 6749 2.3 / RFC 7523 2.2 / RFC 8705）

        /// <summary>クライアント認証を付加する</summary>
        /// <param name="httpRequestMessage">HttpRequestMessage</param>
        /// <param name="body">Dictionary（本文。client_idと資格情報を追加する）</param>
        /// <param name="client_id">client_id</param>
        /// <param name="client_secret">client_secret（client_secret_basic / client_secret_postで使用）</param>
        /// <param name="client_assertion">client_assertion（private_key_jwt / client_secret_jwtで使用）</param>
        /// <param name="authMethod">OAuth2AndOIDCEnum.AuthMethods</param>
        /// <param name="alwaysSetClientId">bool（認証方式に依らずclient_idを本文に載せるか）</param>
        /// <remarks>
        /// FAPI 2.0 は、秘密ベースの方式（client_secret_basic / client_secret_post）をprofileから外し、
        /// private_key_jwt と MTLS（tls_client_auth）だけを認めている。
        /// 
        /// client_idを本文に載せるかは、エンドポイントによって違う。
        /// PARは認可リクエストのパラメタを送る口なので、client_idが必須（RFC 9126 §2.1）だが、
        /// CIBAのバックチャネル認証は「認証方式が要求するパラメタ以外をJWTの外に置いてはならない」
        /// （CIBA Core 1.0 §7.1.1）ため、client_secret_postとtls_client_authのときだけになる。
        /// そこで、常に載せるかどうかをalwaysSetClientIdで受け取る。
        /// 
        /// tls_client_authは、クライアント証明書がTLSの層で示されている必要があるため、
        /// HttpClientプロパティに、証明書を載せたHttpClientHandlerのHttpClientを設定しておく
        /// （証明書は、CmnClientParams.ClientCertPfxFilePath / ClientCertPfxPasswordで取得できる）。
        /// HttpClientプロパティはstaticなので、差し替えはプロセス全体に効く。
        /// 1つのプロセスが複数のクライアントとして振る舞い、一部だけmTLSという構成では、
        /// 差し替えの順序に注意する。
        ///
        /// **空では認証として成り立たない値は、送る前に ArgumentNullException にする**（#676・#678）。
        /// 空のまま送ると、認可サーバに断られるまで気付けないため。
        /// 例外にするのは、本当にあり得ない組合せに絞る（組めるはずのプロファイルを塞がない）。
        /// - private_key_jwt / client_secret_jwt：client_assertion（アサーションが資格情報そのもの。RFC 7523 §2.2）
        /// - client_secret_basic / client_secret_post：client_id（RFC 6749 §2.3.1）
        /// - tls_client_auth：client_id（RFC 8705 §2）
        /// - alwaysSetClientId（PAR）：方式によらず client_id（RFC 9126 §2.1）
        /// client_secret は検査しない（秘密を持たない公開クライアントが client_id だけを送る使い方がある。RFC 6749 §4.1.3。
        /// 秘密が空文字列なら client_secret を省いてよい：§2.3.1）。
        /// 知らない方式は、値を見る前に ArgumentException にする。
        /// </remarks>
        private static void SetClientAuthentication(
            HttpRequestMessage httpRequestMessage, Dictionary<string, string> body,
            string client_id, string client_secret, string client_assertion,
            OAuth2AndOIDCEnum.AuthMethods authMethod, bool alwaysSetClientId)
        {
            // 方式と、空では成り立たない値を先に確かめる（本文・ヘッダに手を付ける前に）
            if (authMethod == OAuth2AndOIDCEnum.AuthMethods.client_secret_basic
                || authMethod == OAuth2AndOIDCEnum.AuthMethods.client_secret_post
                || authMethod == OAuth2AndOIDCEnum.AuthMethods.tls_client_auth)
            {
                if (string.IsNullOrEmpty(client_id)) throw new ArgumentNullException(nameof(client_id));
            }
            else if (authMethod == OAuth2AndOIDCEnum.AuthMethods.private_key_jwt
                || authMethod == OAuth2AndOIDCEnum.AuthMethods.client_secret_jwt)
            {
                if (string.IsNullOrEmpty(client_assertion)) throw new ArgumentNullException(nameof(client_assertion));
            }
            else
            {
                throw new ArgumentException(
                    PublicExceptionMessage.ARGUMENT_INCORRECT, nameof(authMethod));
            }

            if (alwaysSetClientId)
            {
                // PAR（RFC 9126 §2.1）。basic・post・tls は上で確かめ済みなので、実際に効くのは jwt 系のとき
                if (string.IsNullOrEmpty(client_id)) throw new ArgumentNullException(nameof(client_id));
                body[OAuth2AndOIDCConst.client_id] = client_id;
            }

            if (authMethod == OAuth2AndOIDCEnum.AuthMethods.client_secret_basic)
            {
                // RFC 6749 §2.3.1
                httpRequestMessage.Headers.Authorization
                    = AuthenticationHeader.CreateBasicAuthenticationHeaderValue(client_id, client_secret);
            }
            else if (authMethod == OAuth2AndOIDCEnum.AuthMethods.client_secret_post)
            {
                // RFC 6749 §2.3.1（この方式はclient_idも本文で送る）
                body[OAuth2AndOIDCConst.client_id] = client_id;
                body[OAuth2AndOIDCConst.client_secret] = client_secret;
            }
            else if (authMethod == OAuth2AndOIDCEnum.AuthMethods.private_key_jwt
                || authMethod == OAuth2AndOIDCEnum.AuthMethods.client_secret_jwt)
            {
                // RFC 7523 §2.2（署名の鍵が違うだけで、送り方は同じ）
                body[OAuth2AndOIDCConst.client_assertion_type] = OAuth2AndOIDCConst.JwtBearerClientAssertionType;
                body[OAuth2AndOIDCConst.client_assertion] = client_assertion;
            }
            else if (authMethod == OAuth2AndOIDCEnum.AuthMethods.tls_client_auth)
            {
                // RFC 8705 §2.1（本文はclient_idだけで、証明書はTLSの層で示す）
                body[OAuth2AndOIDCConst.client_id] = client_id;
            }
            else
            {
                // 知らない方式は上で弾くので、ここには来ない（上の分岐と、方式を足すときの漏れの備え）
                throw new ArgumentException(
                    PublicExceptionMessage.ARGUMENT_INCORRECT, nameof(authMethod));
            }
        }

        /// <summary>client_id が空（null も）なら、ArgumentNullException にする（送る前に呼ぶ。#784）</summary>
        /// <param name="client_id">client_id</param>
        /// <remarks>
        /// SetClientAuthentication を通らない版（クライアント認証を自分で組み立てる版）と、デバイス フローが呼ぶ。
        /// 2026/12/12 まで、これらは client_id が空でも要求を送っていた。Basic の版は Authorization ヘッダを付けず
        /// （AuthenticationHeader.CreateBasicAuthenticationHeaderValue が null を返すため）、本文で送る版は空の client_id を送っていた。
        /// 認可サーバに断られ（invalid_client など）、設定の誤りが呼び出し側の例外にならなかった。
        /// client_secret は検査しない（SetClientAuthentication と同じ）。
        /// </remarks>
        private static void RequireClientId(string client_id)
        {
            if (string.IsNullOrEmpty(client_id)) throw new ArgumentNullException(nameof(client_id));
        }

        #endregion
    }
}
