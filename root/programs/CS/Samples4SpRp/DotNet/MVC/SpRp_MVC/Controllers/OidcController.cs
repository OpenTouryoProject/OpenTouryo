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
//* クラス名        ：OidcController
//* クラス日本語名  ：FAPI でない一般の OIDC（コンフィデンシャル クライアント ＋ PKCE ＋ PAR）で、認可コード フローを通す
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/20  玄人 幸道         新規作成（SpRp_MVC2 と同じフローを、Open棟梁 の部品で行う。#772）
//*  2026/12/20  玄人 幸道         refresh_token での更新（Refresh。秘密を持つクライアントは更新でも認証する）を足した（#845）
//*  2026/12/30  玄人 幸道         refresh_token の取り消し（Revoke。秘密を持つクライアントは取り消しでも認証する。RFC 7009）を足した（#847）
//*  2026/12/30  玄人 幸道         ログアウト（Logout・SignedOut。RP-Initiated Logout）を足した。id_token を、refresh_token の有無によらずセッションに置く（#849）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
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
using Touryo.Infrastructure.Public.Util;

using SpRp_MVC.Auth;
using SpRp_MVC.Models;

namespace SpRp_MVC.Controllers
{
    /// <summary>FAPI でない一般の OIDC で、認可コード フローを通す</summary>
    /// <remarks>
    /// **コンフィデンシャル クライアントの認可コード ＋ PKCE（S256）＋ PAR**（#772）。
    /// Open棟梁 の部品を使わない `SpRp_MVC2`（ASP.NET Core の OpenIdConnect）と、同じフローを比べられるようにする。
    /// **コンフィデンシャル クライアントにも PKCE を使う**（RFC 9700 §2.1.1 は RECOMMENDED。`nonce` も送って照合する）。
    ///
    /// **flow は、`SpRp_MVC2` のスキームと対にする**（E2E のケースを、ライブラリと IdP の 2 × 2 で対称にする。`E2E/MvcOidcE2E.ps1`）。
    ///
    /// | flow | 認可要求 | クライアント認証（PAR とトークン要求） | `SpRp_MVC2` のスキーム |
    /// |---|---|---|---|
    /// | `secret` | **PAR** | **`client_secret_post`**（`SpRp_MVC2` のライブラリと同じ送り方） | `oidc` |
    /// | `pkjwt` | **PAR** | **`private_key_jwt`**（RFC 7523。`aud` は issuer。署名は `Fapi1Controller` と同じ鍵・PS256） | `oidc-pkjwt` |
    /// | `secret_nopar` | **クエリ**（PAR なし。`code_challenge` がクエリに載る） | `client_secret_post`（トークン要求だけ） | `oidc-nopar` |
    ///
    /// - **PAR では、認可要求のパラメタをそのまま預ける**（RFC 9126 §2.1。FAPI の Request Object（JAR）は使わない）。
    ///   リダイレクトには `client_id` と `request_uri` だけを載せる（§4）。`secret_nopar` は、同じパラメタをクエリに載せる
    ///   （E2E が `code_challenge` を書き換えられるように。PAR では裏の通信に載るので書き換えられない）
    /// - **トークンは送信者に縛らない**（DPoP・MTLS は使わない。`token_type` は `Bearer`）。JARM・暗号化した id_token も使わない
    /// - 戻りの確かめ（`state`・`iss`・id_token・UserInfo の `sub`）は、`Fapi2Controller` と同じ
    /// - **refresh_token が返れば、結果の画面から更新できる**（`Refresh`。#845）。**秘密を持つクライアントは、更新でもサインインと同じ方法で認証する**（RFC 6749 §6）
    /// - **refresh_token は、結果の画面から取り消せる**（`Revoke`。RFC 7009。#847）。取り消しでも、サインインと同じ方法で認証する（RFC 7009 §2.1）
    /// - **結果の画面から、ログアウトできる**（`Logout`・`SignedOut`。OpenID Connect RP-Initiated Logout 1.0。#849。`SpRp_MVC2` と対）
    /// </remarks>
    public class OidcController : Controller
    {
        #region 定数

        /// <summary>flow : client_secret（client_secret_post）</summary>
        public const string FlowSecret = "secret";

        /// <summary>flow : private_key_jwt</summary>
        public const string FlowPkjwt = "pkjwt";

        /// <summary>flow : client_secret（client_secret_post）で、PAR を使わない</summary>
        public const string FlowSecretNoPar = "secret_nopar";

        /// <summary>結果の画面の見出し</summary>
        private const string Profile = "OIDC（PAR ＋ PKCE）";

        /// <summary>セッションのキー（認可要求から戻りまでの間だけ置く）</summary>
        private const string SessionKey = "SpRp_MVC.Oidc";

        /// <summary>セッションのキー（更新に使う refresh_token、ログアウトに使う id_token など。サインインの後に置く。#845・#849）</summary>
        private const string TokenSessionKey = "SpRp_MVC.Oidc.Token";

        /// <summary>セッションのキー（ログアウトの state。end_session へ送ってから戻りまでの間だけ置く。#849）</summary>
        private const string LogoutSessionKey = "SpRp_MVC.Oidc.Logout";

        #endregion

        #region 認可要求

        /// <summary>認可要求を PAR に預けて、IdP へリダイレクトする</summary>
        /// <param name="flow">secret / pkjwt / secret_nopar</param>
        /// <returns>IActionResult</returns>
        [HttpGet]
        public async Task<IActionResult> Start(string flow = FlowSecret)
        {
            if (flow != FlowSecret && flow != FlowPkjwt && flow != FlowSecretNoPar)
            {
                return this.BadRequest("flow は secret / pkjwt / secret_nopar のどれかです。");
            }

            // **照合した後は、入力の文字列ではなく、定数を使う**（Fapi1Controller.Start と同じ。code scanning #59）
            string checkedFlow = (flow == FlowPkjwt) ? FlowPkjwt : (flow == FlowSecretNoPar) ? FlowSecretNoPar : FlowSecret;

            string issuer = CmnClientParams.Isser;
            Discovery discovery = await Discovery.LoadAsync(CmnClientParams.SpRp_DiscoveryUri, issuer);

            // **state・nonce・code_verifier は、推測できない乱数**（RFC 6749 §10.12、RFC 7636 §7.1）
            Fapi1Session s = new Fapi1Session
            {
                Flow = checkedFlow,
                ClientId = OidcController.ClientIdOf(checkedFlow),
                ResponseMode = "",
                State = GetPassword.Base64UrlSecret(32),
                Nonce = GetPassword.Base64UrlSecret(32),
                CodeVerifier = GetPassword.Base64UrlSecret(50),
            };

            Fapi1Result failed = new Fapi1Result
            {
                Profile = Profile,
                Flow = checkedFlow,
                PushedTo = OidcController.PushedToOf(checkedFlow),
                ResponseMode = "query",
            };

            if (checkedFlow != FlowSecretNoPar && discovery.PushedAuthorizationRequestEndpoint == null)
            {
                failed.Error = "Discovery に pushed_authorization_request_endpoint がありません。";
                return this.View("Result", failed);
            }

            // **認可要求のパラメタ**（OpenID Connect Core 1.0 §3.1.2.1、RFC 7636 §4.3）。
            //   **code_challenge_method は S256 を明示する**（省くと plain。RFC 7636 §4.3）
            Dictionary<string, string> authZRequest = new Dictionary<string, string>
            {
                { OAuth2AndOIDCConst.response_type, OAuth2AndOIDCConst.AuthorizationCodeResponseType },
                { OAuth2AndOIDCConst.client_id, s.ClientId },
                { OAuth2AndOIDCConst.redirect_uri, OidcController.RedirectUri },
                { OAuth2AndOIDCConst.scope, GetConfigParameter.GetConfigValue("SpRp_OidcScope") },
                { OAuth2AndOIDCConst.state, s.State },
                { OAuth2AndOIDCConst.nonce, s.Nonce },
                { OAuth2AndOIDCConst.code_challenge, OAuth2AndOIDCClient.PKCE_S256_CodeChallengeMethod(s.CodeVerifier) },
                { OAuth2AndOIDCConst.code_challenge_method, OAuth2AndOIDCConst.PKCE_S256 },
            };

            if (checkedFlow == FlowSecretNoPar)
            {
                // **PAR を使わない版は、パラメタをそのままクエリに載せる**（OpenID Connect Core 1.0 §3.1.2.1）
                this.HttpContext.Session.SetString(SessionKey, JsonConvert.SerializeObject(s));
                return this.Redirect(discovery.AuthorizationEndpoint.AbsoluteUri + "?" + Fapi1Controller.BuildQuery(authZRequest));
            }

            // **PAR は、トークン エンドポイントと同じクライアント認証を付ける**（RFC 9126 §2）
            string response = checkedFlow == FlowPkjwt
                ? await OAuth2AndOIDCClient.PushAuthorizationRequestAsync(
                    discovery.PushedAuthorizationRequestEndpoint, authZRequest,
                    s.ClientId, null, Fapi1Controller.CreateClientAssertion(s.ClientId, issuer),
                    OAuth2AndOIDCEnum.AuthMethods.private_key_jwt)
                : await OAuth2AndOIDCClient.PushAuthorizationRequestAsync(
                    discovery.PushedAuthorizationRequestEndpoint, authZRequest,
                    s.ClientId, OidcController.ClientSecret, null,
                    OAuth2AndOIDCEnum.AuthMethods.client_secret_post);

            JObject pushed = Fapi1Controller.ParseJson(response);
            string requestUri = pushed == null ? null : (string)pushed[OAuth2AndOIDCConst.request_uri];
            if (string.IsNullOrEmpty(requestUri))
            {
                // **預けられなければ、リダイレクトしない**（IdP の応答をそのまま見せる）
                failed.Error = "認可要求を PAR に預けられませんでした : "
                    + (pushed == null ? "（JSON でない応答）" : (string)pushed[OAuth2AndOIDCConst.error] + " " + (string)pushed[OAuth2AndOIDCConst.error_description]);
                return this.View("Result", failed);
            }

            this.HttpContext.Session.SetString(SessionKey, JsonConvert.SerializeObject(s));

            // **認可要求は client_id と request_uri だけ**（RFC 9126 §4）
            return this.Redirect(discovery.AuthorizationEndpoint.AbsoluteUri + "?" + Fapi1Controller.BuildQuery(
                new Dictionary<string, string>
                {
                    { OAuth2AndOIDCConst.client_id, s.ClientId },
                    { OAuth2AndOIDCConst.request_uri, requestUri },
                }));
        }

        #endregion

        #region 戻り（SpRp_OidcRedirectUri）

        /// <summary>認可応答を受け、トークンを引き換えて確かめる</summary>
        /// <param name="code">code</param>
        /// <param name="state">state</param>
        /// <param name="error">error</param>
        /// <param name="iss">iss（RFC 9207）</param>
        /// <returns>IActionResult</returns>
        [HttpGet]
        public async Task<IActionResult> Callback(string code, string state, string error, string iss)
        {
            Fapi1Result result = new Fapi1Result { Profile = Profile, ResponseMode = "query" };

            try
            {
                result.Error = await this.HandleCallbackAsync(result, code, state, error, iss);
            }
            catch (Exception ex)
            {
                // **読めない値（JWT の形でない、など）は、例外になることがある**（CmnJwtToken.Verify）。失敗として見せる。
                result.Error = "例外 : " + ex.GetType().Name + " : " + ex.Message;
            }

            result.Ok = result.Error == null;
            return this.View("Result", result);
        }

        /// <summary>戻りの処理の本体（Fapi2Controller と同じ確かめ方。DPoP・JARM・暗号化した id_token は無い）</summary>
        /// <returns>失敗の理由（成功なら null）</returns>
        private async Task<string> HandleCallbackAsync(Fapi1Result result,
            string code, string state, string error, string iss)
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
            result.PushedTo = OidcController.PushedToOf(s.Flow);

            string issuer = CmnClientParams.Isser;
            string clientId = s.ClientId;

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

            // **クライアント認証 ＋ PKCE の code_verifier**（RFC 6749 §4.1.3、RFC 7636 §4.5。秘密を持つクライアントも PKCE を併せる：RFC 6749 §3.2.1）
            string tokenResponse;
            if (s.Flow == FlowPkjwt)
            {
                result.AuthMethod = "private_key_jwt ＋ PKCE（S256）";
                tokenResponse = await OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                    discovery.TokenEndpoint,
                    client_id: clientId, client_secret: null,
                    client_assertion: Fapi1Controller.CreateClientAssertion(clientId, issuer),
                    redirect_uri: OidcController.RedirectUri, code: code, code_verifier: s.CodeVerifier,
                    authMethod: OAuth2AndOIDCEnum.AuthMethods.private_key_jwt);
            }
            else
            {
                result.AuthMethod = "client_secret_post ＋ PKCE（S256）";
                tokenResponse = await OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                    discovery.TokenEndpoint,
                    client_id: clientId, client_secret: OidcController.ClientSecret, client_assertion: null,
                    redirect_uri: OidcController.RedirectUri, code: code, code_verifier: s.CodeVerifier,
                    authMethod: OAuth2AndOIDCEnum.AuthMethods.client_secret_post);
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

            #endregion

            #region id_token・UserInfo

            string idToken = (string)token[OAuth2AndOIDCConst.IDToken];
            if (string.IsNullOrEmpty(idToken))
            {
                return "openid を求めたのに、id_token がありません。";
            }

            result.IdTokenForm = "JWS（" + JwtReader.TryReadAlg(idToken) + "）";

            // **id_token の確かめ**（署名・iss・aud・exp・nonce・at_hash・c_hash。OpenID Connect Core 1.0 §3.1.3.7。OpJwt は Fapi1Controller・Fapi2Controller と共有）
            (string idError, JObject claims) = await OpJwt.VerifyIdTokenAsync(
                idToken, accessToken, code, issuer, clientId, s.Nonce, null);
            if (idError != null)
            {
                return idError;
            }

            result.IdTokenClaims = claims.ToString(Formatting.Indented);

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

            #region 更新・ログアウトの準備（#845・#849）

            // **refresh_token・id_token は、サーバのセッションに置く**（画面には出さない）。更新でも同じ方法で認証するので、flow を一緒に置く。
            // **id_token は、refresh_token の有無によらず置く**（ログアウトの id_token_hint。OpenID Connect RP-Initiated Logout 1.0 §2）
            string refreshToken = (string)token[OAuth2AndOIDCConst.RefreshToken];
            result.AccessTokenHash = OidcController.Fingerprint(accessToken);
            result.CanRefresh = !string.IsNullOrEmpty(refreshToken);
            result.CanLogout = true;
            this.HttpContext.Session.SetString(TokenSessionKey, JsonConvert.SerializeObject(new JObject
            {
                { "flow", s.Flow },
                { "client_id", clientId },
                { "refresh_token", refreshToken },
                { "id_token", idToken },
                { "sub", (string)claims[OAuth2AndOIDCConst.sub] },
            }));

            #endregion

            return null;
        }

        #endregion

        #region 更新（#845）

        /// <summary>refresh_token で access_token を更新する（RFC 6749 §6）</summary>
        /// <returns>IActionResult（結果の画面）</returns>
        /// <remarks>
        /// **秘密を持つクライアントは、更新でもクライアント認証をする**（RFC 6749 §6。サインインと同じ方法：
        /// `secret`・`secret_nopar` は client_secret_post、`pkjwt` は private_key_jwt）。
        /// 応答の refresh_token が在れば入れ替える（RFC 9700 §4.14.2）。**新しい access_token で UserInfo を呼び、`sub` がサインインのときと同じかを見る**。
        /// 更新の応答の id_token は使わない（`SpRp_MVC2` と同じ）。
        /// </remarks>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Refresh()
        {
            Fapi1Result result = new Fapi1Result { Profile = Profile, ResponseMode = "（更新）", Refreshed = true };

            try
            {
                result.Error = await this.HandleRefreshAsync(result);
            }
            catch (Exception ex)
            {
                result.Error = "例外 : " + ex.GetType().Name + " : " + ex.Message;
            }

            result.Ok = result.Error == null;
            result.Refreshed = result.Ok;
            return this.View("Result", result);
        }

        private async Task<string> HandleRefreshAsync(Fapi1Result result)
        {
            string saved = this.HttpContext.Session.GetString(TokenSessionKey);
            if (string.IsNullOrEmpty(saved))
            {
                return "refresh_token がありません（サインインしていないか、セッションが切れた）。";
            }

            JObject t = JObject.Parse(saved);
            if (string.IsNullOrEmpty((string)t["refresh_token"]))
            {
                // **id_token だけを置いたセッション**（IdP が refresh_token を返さなかった。#849）
                return "refresh_token がありません（IdP が返さなかった）。";
            }
            string flow = (string)t["flow"];
            string clientId = (string)t["client_id"];
            string issuer = CmnClientParams.Isser;
            result.Flow = flow;
            result.PushedTo = OidcController.PushedToOf(flow);

            Discovery discovery = await Discovery.LoadAsync(CmnClientParams.SpRp_DiscoveryUri, issuer);

            string tokenResponse;
            if (flow == FlowPkjwt)
            {
                result.AuthMethod = "private_key_jwt";
                tokenResponse = await OAuth2AndOIDCClient.UpdateAccessTokenByRefreshTokenAsync(
                    discovery.TokenEndpoint, clientId, null, Fapi1Controller.CreateClientAssertion(clientId, issuer),
                    (string)t["refresh_token"], OAuth2AndOIDCEnum.AuthMethods.private_key_jwt, null);
            }
            else
            {
                result.AuthMethod = "client_secret_post";
                tokenResponse = await OAuth2AndOIDCClient.UpdateAccessTokenByRefreshTokenAsync(
                    discovery.TokenEndpoint, clientId, OidcController.ClientSecret, null,
                    (string)t["refresh_token"], OAuth2AndOIDCEnum.AuthMethods.client_secret_post, null);
            }

            JObject token = Fapi1Controller.ParseJson(tokenResponse);
            if (token == null)
            {
                return "更新の応答を JSON として読めません。";
            }

            if (token.ContainsKey(OAuth2AndOIDCConst.error))
            {
                return "更新が断られました : " + (string)token[OAuth2AndOIDCConst.error]
                    + " " + (string)token[OAuth2AndOIDCConst.error_description];
            }

            string accessToken = (string)token[OAuth2AndOIDCConst.AccessToken];
            if (string.IsNullOrEmpty(accessToken))
            {
                return "更新の応答に access_token がありません。";
            }

            result.TokenType = (string)token[OAuth2AndOIDCConst.token_type];
            result.AccessTokenHash = OidcController.Fingerprint(accessToken);

            // **新しい access_token で UserInfo を呼び、sub がサインインのときと同じか**（OpenID Connect Core 1.0 §5.3.2）
            JObject userInfo = Fapi1Controller.ParseJson(
                await OAuth2AndOIDCClient.GetUserInfoAsync(discovery.UserInfoEndpoint, accessToken));
            if (userInfo == null || userInfo.ContainsKey(OAuth2AndOIDCConst.error))
            {
                return "更新した access_token で、UserInfo が断られました。";
            }

            if ((string)userInfo[OAuth2AndOIDCConst.sub] != (string)t["sub"])
            {
                return "更新した access_token の UserInfo の sub が、サインインのときと違います。";
            }

            result.UserInfo = userInfo.ToString(Formatting.Indented);

            // **応答の refresh_token が在れば入れ替える**（RFC 9700 §4.14.2）
            string refreshToken = (string)token[OAuth2AndOIDCConst.RefreshToken];
            if (!string.IsNullOrEmpty(refreshToken))
            {
                t["refresh_token"] = refreshToken;
            }
            this.HttpContext.Session.SetString(TokenSessionKey, t.ToString(Formatting.None));
            result.CanRefresh = true;
            result.CanLogout = true;

            return null;
        }

        #endregion

        #region 取り消し（#847）

        /// <summary>refresh_token を取り消す（RFC 7009）</summary>
        /// <returns>IActionResult（結果の画面）</returns>
        /// <remarks>
        /// **秘密を持つクライアントは、取り消しでもクライアント認証をする**（RFC 7009 §2.1。サインインと同じ方法：
        /// `secret`・`secret_nopar` は client_secret_post、`pkjwt` は private_key_jwt）。`token_type_hint` は `refresh_token`。
        ///
        /// **取り消しの応答だけでは、取り消せたかが分からない**（RFC 7009 §2.2：無効なトークンでも 200 を返す）。
        /// そこで、**取り消した refresh_token を、セッションにわざと残す**。結果の画面の「更新」で、IdP が断ることを見られる（E2E が見る）。
        /// 断られるのは、取り消しが効いたとき（RFC 7009 §2.1：取り消した後は使えない）。
        /// </remarks>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Revoke()
        {
            Fapi1Result result = new Fapi1Result { Profile = Profile, ResponseMode = "（取り消し）" };

            try
            {
                result.Error = await this.HandleRevokeAsync(result);
            }
            catch (Exception ex)
            {
                result.Error = "例外 : " + ex.GetType().Name + " : " + ex.Message;
            }

            result.Ok = result.Error == null;
            result.Revoked = result.Ok;
            return this.View("Result", result);
        }

        private async Task<string> HandleRevokeAsync(Fapi1Result result)
        {
            string saved = this.HttpContext.Session.GetString(TokenSessionKey);
            if (string.IsNullOrEmpty(saved))
            {
                return "refresh_token がありません（サインインしていないか、セッションが切れた）。";
            }

            JObject t = JObject.Parse(saved);
            if (string.IsNullOrEmpty((string)t["refresh_token"]))
            {
                // **id_token だけを置いたセッション**（IdP が refresh_token を返さなかった。#849）
                return "refresh_token がありません（IdP が返さなかった）。";
            }
            string flow = (string)t["flow"];
            string clientId = (string)t["client_id"];
            string issuer = CmnClientParams.Isser;
            result.Flow = flow;
            result.PushedTo = OidcController.PushedToOf(flow);

            Discovery discovery = await Discovery.LoadAsync(CmnClientParams.SpRp_DiscoveryUri, issuer);
            if (discovery.RevocationEndpoint == null)
            {
                // **取り消しの口は任意**（RFC 8414 §2 の revocation_endpoint は OPTIONAL）
                return "Discovery に revocation_endpoint がありません。";
            }

            string response;
            if (flow == FlowPkjwt)
            {
                result.AuthMethod = "private_key_jwt";
                response = await OAuth2AndOIDCClient.RevokeTokenAsync(
                    discovery.RevocationEndpoint, clientId, null, Fapi1Controller.CreateClientAssertion(clientId, issuer),
                    (string)t["refresh_token"], OAuth2AndOIDCConst.RefreshToken, OAuth2AndOIDCEnum.AuthMethods.private_key_jwt);
            }
            else
            {
                result.AuthMethod = "client_secret_post";
                response = await OAuth2AndOIDCClient.RevokeTokenAsync(
                    discovery.RevocationEndpoint, clientId, OidcController.ClientSecret, null,
                    (string)t["refresh_token"], OAuth2AndOIDCConst.RefreshToken, OAuth2AndOIDCEnum.AuthMethods.client_secret_post);
            }

            // **成功の応答の本文は空でよい**（RFC 7009 §2.2）。エラーなら JSON の error がある（§2.2.1）
            if (!string.IsNullOrWhiteSpace(response))
            {
                JObject error = Fapi1Controller.ParseJson(response);
                if (error != null && error.ContainsKey(OAuth2AndOIDCConst.error))
                {
                    return "取り消しが断られました : " + (string)error[OAuth2AndOIDCConst.error]
                        + " " + (string)error[OAuth2AndOIDCConst.error_description];
                }
            }

            // 取り消した refresh_token は、わざと残す（remarks）
            result.CanRefresh = true;
            result.CanLogout = true;
            return null;
        }

        #endregion

        #region ログアウト（#849）

        /// <summary>ログアウトする（OpenID Connect RP-Initiated Logout 1.0。IdP の end_session へリダイレクトする）</summary>
        /// <returns>IActionResult（IdP の end_session へのリダイレクト。失敗は結果の画面）</returns>
        /// <remarks>
        /// - **end_session に、`id_token_hint`・`post_logout_redirect_uri`・`state`・`client_id` を付ける**（§2。`post_logout_redirect_uri` は IdP に登録した値。§3）。
        ///   `id_token_hint` は、サインインのときの id_token（更新の応答の id_token は使わない。`SpRp_MVC2` と同じ）
        /// - **アプリのセッション（refresh_token・id_token）は、リダイレクトの前に消す**（IdP から戻らなくても、アプリはログアウトした状態になる。
        ///   ASP.NET Core の OIDC の SignOut と同じ順）。戻りで確かめる `state` だけを、別のキーに置く
        /// - **状態を変える要求なので、POST にし、CSRF の対策（`ValidateAntiForgeryToken`）を付ける**（`SpRp_MVC2` はライブラリに合わせて GET のリンク）
        /// </remarks>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            Fapi1Result failed = new Fapi1Result { Profile = Profile, ResponseMode = "（ログアウト）" };

            try
            {
                string saved = this.HttpContext.Session.GetString(TokenSessionKey);
                if (string.IsNullOrEmpty(saved))
                {
                    failed.Error = "サインインしていません（セッションが切れたか、このサンプルでサインインしていない）。";
                    return this.View("Result", failed);
                }

                JObject t = JObject.Parse(saved);
                failed.Flow = (string)t["flow"];

                Discovery discovery = await Discovery.LoadAsync(CmnClientParams.SpRp_DiscoveryUri, CmnClientParams.Isser);
                if (discovery.EndSessionEndpoint == null)
                {
                    // **end_session_endpoint は任意**（OpenID Connect RP-Initiated Logout 1.0 §2.1）
                    failed.Error = "Discovery に end_session_endpoint がありません。";
                    return this.View("Result", failed);
                }

                // **state は、推測できない乱数**（§2。戻りで、送った値と同じかを見る）
                string state = GetPassword.Base64UrlSecret(32);
                this.HttpContext.Session.Remove(TokenSessionKey);
                this.HttpContext.Session.SetString(LogoutSessionKey, state);

                string query = string.Join("&", new[]
                {
                    "id_token_hint=" + Uri.EscapeDataString((string)t["id_token"]),
                    "post_logout_redirect_uri=" + Uri.EscapeDataString(OidcController.PostLogoutRedirectUri),
                    "state=" + Uri.EscapeDataString(state),
                    "client_id=" + Uri.EscapeDataString((string)t["client_id"]),
                });
                string endSession = discovery.EndSessionEndpoint.ToString();
                return this.Redirect(endSession + (endSession.Contains("?") ? "&" : "?") + query);
            }
            catch (Exception ex)
            {
                failed.Error = "例外 : " + ex.GetType().Name + " : " + ex.Message;
                return this.View("Result", failed);
            }
        }

        /// <summary>ログアウトの戻り（post_logout_redirect_uri。SpRp_OidcPostLogoutRedirectUri）</summary>
        /// <param name="state">state</param>
        /// <returns>IActionResult（結果の画面）</returns>
        /// <remarks>
        /// **戻りの `state` が、送った値と同じかを確かめる**（OpenID Connect RP-Initiated Logout 1.0 §3。違えば NG）。
        /// アプリのセッションは、`Logout` で既に消してある。
        /// </remarks>
        [HttpGet]
        public IActionResult SignedOut(string state)
        {
            Fapi1Result result = new Fapi1Result { Profile = Profile, ResponseMode = "（ログアウト）" };

            string saved = this.HttpContext.Session.GetString(LogoutSessionKey);
            this.HttpContext.Session.Remove(LogoutSessionKey);

            if (string.IsNullOrEmpty(saved))
            {
                result.Error = "ログアウトの記録がありません（セッションが切れたか、このサンプルからログアウトしていない）。";
            }
            else if (!string.Equals(state, saved, StringComparison.Ordinal))
            {
                result.Error = "state が、ログアウトで送った値と違います。";
            }

            result.Ok = result.Error == null;
            result.SignedOut = result.Ok;
            return this.View("Result", result);
        }

        #endregion

        #region 補助

        /// <summary>flow で使う client_id（client_mode が normal の登録。サンプル独自のキー）</summary>
        /// <param name="flow">flow</param>
        /// <returns>client_id</returns>
        /// <remarks>**private_key_jwt は別のクライアント**（登録した方法でしか通らない。MPAS#307）</remarks>
        private static string ClientIdOf(string flow)
        {
            return flow == FlowPkjwt
                ? GetConfigParameter.GetConfigValue("SpRp_OidcPkjwtClientID")
                : GetConfigParameter.GetConfigValue("SpRp_OidcClientID");
        }

        /// <summary>access_token の指紋（SHA-256 の先頭 16 文字。トークンそのものは画面に出さない。#845）</summary>
        /// <param name="accessToken">access_token</param>
        /// <returns>指紋</returns>
        private static string Fingerprint(string accessToken)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(accessToken))).Substring(0, 16);
            }
        }

        /// <summary>flow の預け先（画面の表示）</summary>
        /// <param name="flow">flow</param>
        /// <returns>PAR（client_secret_post）/ PAR（private_key_jwt）/ クエリ（PAR なし）</returns>
        private static string PushedToOf(string flow)
        {
            return flow == FlowPkjwt ? "PAR（private_key_jwt）" : flow == FlowSecretNoPar ? "クエリ（PAR なし）" : "PAR（client_secret_post）";
        }

        /// <summary>client_secret（secret の flow。**テスト用の値**。IdP の登録と同じ）</summary>
        private static string ClientSecret
        {
            get { return GetConfigParameter.GetConfigValue("SpRp_OidcClientSecret"); }
        }

        /// <summary>戻り先（サンプル独自のキー。FAPI1・FAPI2 とは別）</summary>
        private static string RedirectUri
        {
            get { return GetConfigParameter.GetConfigValue("SpRp_OidcRedirectUri"); }
        }

        /// <summary>ログアウトの後の戻り先（サンプル独自のキー。#849）</summary>
        private static string PostLogoutRedirectUri
        {
            get { return GetConfigParameter.GetConfigValue("SpRp_OidcPostLogoutRedirectUri"); }
        }

        #endregion
    }
}
