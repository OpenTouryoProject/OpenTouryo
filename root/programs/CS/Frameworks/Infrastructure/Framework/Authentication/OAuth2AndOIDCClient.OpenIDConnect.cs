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
//* クラス名        ：OAuth2AndOIDCClient（OpenIDConnect）
//* クラス日本語名  ：OAuth2AndOIDCClient（ライブラリ）のOpenID Connect・メタデータ・鍵（UserInfo・JWK Set・Discovery）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（OAuth2AndOIDCClient.cs から処理区分ごとに分割した）
//*  2026/10/22  玄人 幸道         GetJwkSetAsyncの取得をGetStringAsyncへ寄せ、GetDiscoveryDocumentAsyncを追加
//*  2026/11/20  玄人 幸道         GetUserInfoAsync・GetJwkSetAsync・GetDiscoveryDocumentAsync・GetRegistrationEndpointAsyncに、使う HttpClient を指定できる版を追加（#719）
//*  2026/12/17  玄人 幸道         GetJwkSetAsync・GetDiscoveryDocumentAsync・GetRegistrationEndpointAsync が、https でない URL からは取らないことを remarks に書いた（#811）
//*  2026/12/17  玄人 幸道         GetRegistrationEndpointByIssuerAsync を追加し、issuer を照合しない GetRegistrationEndpointAsync を [Obsolete] にした（OIDC Discovery 4.3。#812）
//*  2027/01/01  玄人 幸道         GetJwkSetAsync・GetDiscoveryDocumentAsync が、リダイレクトを辿った応答と 2xx でない応答で空文字を返すことを remarks に書いた（#888）
//**********************************************************************************

using System;
using System.Diagnostics;
using System.Threading.Tasks;

using System.Net.Http;

using Newtonsoft.Json.Linq;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>OAuth2AndOIDCClient（ライブラリ）のOpenID Connect・メタデータ・鍵（UserInfo・JWK Set・Discovery）</summary>
    public partial class OAuth2AndOIDCClient
    {
        #region UserInfo（OIDC Core 5.3）

        /// <summary>認可したユーザのClaim情報を取得するWebAPIを呼び出す</summary>
        /// <param name="userInfoEndpointUri">Uri</param>
        /// <param name="accessToken">accessToken</param>
        /// <returns>結果のJSON文字列（認可したユーザのClaim情報）</returns>
        public static Task<string> GetUserInfoAsync(Uri userInfoEndpointUri, string accessToken)
        {
            return OAuth2AndOIDCClient.GetUserInfoAsync(userInfoEndpointUri, accessToken, (HttpClient)null);
        }

        /// <summary>認可したユーザのClaim情報を取得するWebAPIを呼び出す（使う HttpClient を指定する版。#719）</summary>
        /// <param name="userInfoEndpointUri">Uri</param>
        /// <param name="accessToken">accessToken</param>
        /// <param name="httpClient">HttpClient（この呼び出しで送るもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>結果のJSON文字列（認可したユーザのClaim情報）</returns>
        /// <remarks>自由に利用できる。動作は GetUserInfoAsync(userInfoEndpointUri, accessToken) と同じ。</remarks>
        public static async Task<string> GetUserInfoAsync(Uri userInfoEndpointUri, string accessToken, HttpClient httpClient)
        {
            // 通信用の変数
            HttpRequestMessage httpRequestMessage = null;
            HttpResponseMessage httpResponseMessage = null;

            // HttpRequestMessage (Method & RequestUri)
            httpRequestMessage = new HttpRequestMessage
            {
                Method = HttpMethod.Get,
                RequestUri = userInfoEndpointUri,
            };

            // HttpRequestMessage (Headers)
            httpRequestMessage.Headers.Authorization = AuthenticationHeader.CreateBearerAuthenticationHeaderValue(accessToken);

            // HttpResponseMessage
            httpResponseMessage = await OAuth2AndOIDCClient.SendCoreAsync(httpRequestMessage, httpClient).ConfigureAwait(false);
            return await httpResponseMessage.Content.ReadAsStringAsync().ConfigureAwait(false);
        }

        #endregion

        #region JWK Set（RFC 7517）

        /// <summary>JwkSetのWebAPIを呼び出す</summary>
        /// <param name="jwkSetEndpointUri">Uri</param>
        /// <returns>JwkSetのJSON文字列</returns>
        /// <remarks>
        /// 取得は GetStringAsync（共有基盤）に委ねる。失敗しても例外にせず、空文字を返す（従来どおり）。
        /// **2026/12/17 から、URL が https（かループバックの http）でなければ、取りに行かずに空文字を返す**
        /// （OIDC Discovery 7.1・3、RFC 8414 2・6.1。#811）。設定 OAuth2AndOidcRequireHttps を false にすると取る。
        /// その設定の値が true / false 以外なら FrameworkException（通信の失敗と違い、設定の誤りは例外で知らせる）。
        /// **2027/01/01 から、HttpClient がリダイレクトを辿った応答と、成功（2xx）でない応答も、空文字を返す**（#888。URL を移したときは、転送の後の URL を渡す）。
        /// </remarks>
        public static Task<string> GetJwkSetAsync(Uri jwkSetEndpointUri)
        {
            return OAuth2AndOIDCClient.GetJwkSetAsync(jwkSetEndpointUri, null);
        }

        /// <summary>JwkSetのWebAPIを呼び出す（使う HttpClient を指定する版。#719）</summary>
        /// <param name="jwkSetEndpointUri">Uri</param>
        /// <param name="httpClient">HttpClient（この呼び出しで取りに行くもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>JwkSetのJSON文字列（失敗しても例外にせず、空文字）</returns>
        /// <remarks>自由に利用できる。動作は GetJwkSetAsync(jwkSetEndpointUri) と同じ。</remarks>
        public static async Task<string> GetJwkSetAsync(Uri jwkSetEndpointUri, HttpClient httpClient)
        {
            return await OAuth2AndOIDCClient.GetStringAsync(jwkSetEndpointUri, httpClient).ConfigureAwait(false);
        }

        #endregion

        #region Discovery（OIDC Discovery 4 / RFC 8414）

        /// <summary>Discovery のメタデータを取得する</summary>
        /// <param name="discoveryUri">Uri（/.well-known/openid-configuration など）</param>
        /// <returns>メタデータのJSON文字列（取得できなければ空文字）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// 以前は口が無く、GetJwkSetAsync を「URL を GET する」代わりに使っていた。
        /// 失敗しても例外にせず、空文字を返す（GetJwkSetAsync と同じ）。
        /// issuer が期待値と一致するかは、呼び出し側で照合すること（OIDC Discovery 4.3）。
        /// **2026/12/17 から、URL が https（かループバックの http）でなければ、取りに行かずに空文字を返す**
        /// （OIDC Discovery 7.1・3、RFC 8414 2・6.1。#811）。設定 OAuth2AndOidcRequireHttps を false にすると取る。
        /// その設定の値が true / false 以外なら FrameworkException（通信の失敗と違い、設定の誤りは例外で知らせる）。
        /// **2027/01/01 から、HttpClient がリダイレクトを辿った応答と、成功（2xx）でない応答も、空文字を返す**（#888。URL を移したときは、転送の後の URL を渡す）。
        /// </remarks>
        public static Task<string> GetDiscoveryDocumentAsync(Uri discoveryUri)
        {
            return OAuth2AndOIDCClient.GetDiscoveryDocumentAsync(discoveryUri, null);
        }

        /// <summary>Discovery のメタデータを取得する（使う HttpClient を指定する版。#719）</summary>
        /// <param name="discoveryUri">Uri（/.well-known/openid-configuration など）</param>
        /// <param name="httpClient">HttpClient（この呼び出しで取りに行くもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>メタデータのJSON文字列（取得できなければ空文字）</returns>
        /// <remarks>自由に利用できる。動作は GetDiscoveryDocumentAsync(discoveryUri) と同じ。</remarks>
        public static async Task<string> GetDiscoveryDocumentAsync(Uri discoveryUri, HttpClient httpClient)
        {
            return await OAuth2AndOIDCClient.GetStringAsync(discoveryUri, httpClient).ConfigureAwait(false);
        }

        /// <summary>Discovery から registration_endpoint を引く</summary>
        /// <param name="discoveryUri">Uri（/.well-known/openid-configuration）</param>
        /// <returns>registration_endpoint（広告が無い・読めなければ空文字）</returns>
        /// <remarks>
        /// 自由に利用できる（#634 の F-1）。
        /// RegisterRequestObjectAsync は /ros（RFC 9101 の Request Object）で、DCR ではない。
        /// **2026/12/17 から、discoveryUri が https（かループバックの http）でなければ、取りに行かずに空文字を返す**
        /// （OIDC Discovery 7.1、RFC 8414 6.1。#811）。設定 OAuth2AndOidcRequireHttps を false にすると取る。
        /// **discovery の issuer を照合しない**（OIDC Discovery 4.3 に届かない）。
        /// 2026/12/17 から [Obsolete]。GetRegistrationEndpointByIssuerAsync(issuer) を使うこと（#812。振る舞いは変えていない）。
        /// </remarks>
        [Obsolete("This method does not verify the issuer of the discovery document, please use GetRegistrationEndpointByIssuerAsync instead.")]
        public static Task<string> GetRegistrationEndpointAsync(Uri discoveryUri)
        {
            return OAuth2AndOIDCClient.GetRegistrationEndpointAsync(discoveryUri, null);
        }

        /// <summary>Discovery から registration_endpoint を引く（使う HttpClient を指定する版。#719）</summary>
        /// <param name="discoveryUri">Uri（/.well-known/openid-configuration）</param>
        /// <param name="httpClient">HttpClient（この呼び出しで取りに行くもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>registration_endpoint（広告が無い・読めなければ空文字）</returns>
        /// <remarks>
        /// 自由に利用できる。動作は GetRegistrationEndpointAsync(discoveryUri) と同じ。
        /// 2026/12/17 から [Obsolete]。GetRegistrationEndpointByIssuerAsync(issuer, httpClient) を使うこと（#812）。
        /// </remarks>
        [Obsolete("This method does not verify the issuer of the discovery document, please use GetRegistrationEndpointByIssuerAsync instead.")]
        public static async Task<string> GetRegistrationEndpointAsync(Uri discoveryUri, HttpClient httpClient)
        {
            try
            {
                JObject discovery = JToken.Parse(
                    await OAuth2AndOIDCClient.GetDiscoveryDocumentAsync(discoveryUri, httpClient).ConfigureAwait(false)) as JObject;

                JToken endpoint = (discovery == null) ? null : discovery[OAuth2AndOIDCConst.registration_endpoint];
                return (endpoint != null && endpoint.Type == JTokenType.String) ? (string)endpoint : "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        /// <summary>Issuer から discovery の URL を作り、registration_endpoint を引く（#812）</summary>
        /// <param name="issuer">string（Issuer。discovery の issuer と違えば空文字）</param>
        /// <returns>registration_endpoint（広告が無い・読めない・issuer が違う・Issuer から URL を作れなければ空文字）</returns>
        /// <remarks>
        /// 自由に利用できる（#634 の F-1）。
        /// discovery の URL は、Issuer から作る（OIDC Discovery 4.1。RemoteJwkSetStore.DiscoveryUrlOfIssuer）。
        /// **返った issuer が、Issuer と同じでなければ、使わずに空文字を返す**（OIDC Discovery 4.3、RFC 8414 3.3）。
        /// 取得元が https（かループバックの http）でなければ、取りに行かずに空文字を返す（#811。設定 OAuth2AndOidcRequireHttps）。
        /// </remarks>
        public static Task<string> GetRegistrationEndpointByIssuerAsync(string issuer)
        {
            return OAuth2AndOIDCClient.GetRegistrationEndpointByIssuerAsync(issuer, null);
        }

        /// <summary>Issuer から discovery の URL を作り、registration_endpoint を引く（使う HttpClient を指定する版。#812）</summary>
        /// <param name="issuer">string（Issuer。discovery の issuer と違えば空文字）</param>
        /// <param name="httpClient">HttpClient（この呼び出しで取りに行くもの。null なら HttpClient プロパティの共有のもの）</param>
        /// <returns>registration_endpoint（広告が無い・読めない・issuer が違う・Issuer から URL を作れなければ空文字）</returns>
        /// <remarks>自由に利用できる。動作は GetRegistrationEndpointByIssuerAsync(issuer) と同じ。</remarks>
        public static async Task<string> GetRegistrationEndpointByIssuerAsync(string issuer, HttpClient httpClient)
        {
            string discoveryUrl = RemoteJwkSetStore.DiscoveryUrlOfIssuer(issuer);

            if (string.IsNullOrEmpty(discoveryUrl))
            {
                return "";
            }

            try
            {
                JObject discovery = JToken.Parse(
                    await OAuth2AndOIDCClient.GetDiscoveryDocumentAsync(new Uri(discoveryUrl), httpClient).ConfigureAwait(false)) as JObject;

                JToken iss = (discovery == null) ? null : discovery[OAuth2AndOIDCConst.issuer];
                if (iss == null || iss.Type != JTokenType.String || (string)iss != issuer)
                {
                    // 返った issuer が、Issuer と同じでない（OIDC Discovery 4.3・RFC 8414 3.3。#812）
                    Debug.WriteLine("The discovery issuer did not match in OAuth2AndOIDCClient.GetRegistrationEndpointByIssuerAsync method.");
                    return "";
                }

                JToken endpoint = discovery[OAuth2AndOIDCConst.registration_endpoint];
                return (endpoint != null && endpoint.Type == JTokenType.String) ? (string)endpoint : "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        #endregion
    }
}
