//**********************************************************************************
//* サンプル アプリ・コントローラ
//**********************************************************************************

// テスト用クラスなので、必要に応じて流用 or 削除して下さい。

//**********************************************************************************
//* クラス名        ：ExternalLoginController
//* クラス日本語名  ：外部ログイン（OIDC・SAML2）の戻りを受けるコントローラ
//*
//* 作成日時        ：－
//* 作成者          ：－
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/03  玄人 幸道         新規（#738。HomeController から、戻りの口と検証・サイン インを移した）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Threading.Tasks;

using System.Web.Mvc;
using System.Web.Security;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Touryo.Infrastructure.Business.Presentation;
using Touryo.Infrastructure.Business.Util;
using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Framework.Util;
using Touryo.Infrastructure.Public.Security.Jwt;

namespace MVC_Sample.Controllers
{
    /// <summary>外部ログイン（OIDC・SAML2）の戻りを受けるコントローラ</summary>
    /// <remarks>
    /// **IdP からの戻りを受ける口だけを置く。始める側（ボタン）は HomeController にある。**（#738）
    ///
    /// **画面の基底クラス（MyBaseMVController）を継がない。** WebForms_Sample の戻りの画面（System.Web.UI.Page の派生）と同じ形である。
    /// 基底クラスのセッション タイムアウトの検出（FxSessionTimeOutCheck）は、
    /// 「新しいセッションに、値の入った検出用の Cookie が届いた」ことをタイムアウトとみなす。
    /// **IdP が別のサイトにあると、戻りでセッションの Cookie（SameSite=Lax）が届かず、
    /// SameSite の無い検出用の Cookie だけが届くことがある**（SAML2 の HTTP-POST Binding）ので、
    /// タイムアウトではないのに例外になり、ログインできなかった。
    /// 失うのは、基底クラスのアクセス ログと、例外のときのエラー画面への振り分けだけである（例外は FilterConfig の HandleErrorAttribute が受ける）。
    ///
    /// **URL は HomeController の頃のまま**（/Home/OAuth2AuthorizationCodeGrantClient・/Home/Saml2AssertionConsumerService）。
    /// RouteConfig で、既定のルートより前に、この 2 つを当てている（設定の SpRp_RedirectUri・SpRp_Saml2AcsUri と、IdP の登録を変えない）。
    ///
    /// | Region | 内容 |
    /// |---|---|
    /// | 外部ログイン（OIDC） | 応答（リダイレクト先）→ 検証 |
    /// | 外部ログイン（SAML2） | 応答（ACS） |
    /// | 外部ログイン（共通） | サイン イン |
    /// </remarks>
    [AllowAnonymous]
    public class ExternalLoginController : Controller
    {
        #region 外部ログイン（OIDC）

        #region 応答（リダイレクト先）

        /// <summary>OAuth2AuthorizationCodeGrantClient（OIDC の応答を受ける口。SpRp_RedirectUri）</summary>
        /// <param name="code">string</param>
        /// <param name="state">string</param>
        /// <param name="iss">string（認可応答の iss。RFC 9207）</param>
        /// <returns>ActionResultを非同期的に返す</returns>
        [HttpGet]
        public async Task<ActionResult> OAuth2AuthorizationCodeGrantClient(string code, string state, string iss)
        {
            // 控えた state・nonce を読む（**1 度しか使わない。読んだら Cookie を消す**。#738）
            Dictionary<string, string> saved = ExternalLoginStateCookie.Load(this.HttpContext);
            string expectedState, expectedNonce;
            saved.TryGetValue(HomeController.StateKeyState, out expectedState);
            saved.TryGetValue(HomeController.StateKeyNonce, out expectedNonce);

            string response = "";

            if (!string.IsNullOrEmpty(code)
                && !string.IsNullOrEmpty(expectedState) && state == expectedState // CSRF(XSRF)対策のstateの検証は重要（控えが無ければ断る）
                && (string.IsNullOrEmpty(iss) || iss == CmnClientParams.Isser)) // Mix-Up 対策（RFC 9207）
            {
                // **redirect_uri は、認可要求と同じ値を送る**（RFC 6749 4.1.3）
                response = await OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                    new Uri(CmnClientParams.SpRp_TokenRequestUri),
                    OAuth2AndOIDCParams.ClientID, OAuth2AndOIDCParams.ClientSecret,
                    CmnClientParams.SpRp_RedirectUri, code);

                JObject token = JObject.Parse(response);
                string id_token = (string)token[OAuth2AndOIDCConst.IDToken];
                string access_token = (string)token[OAuth2AndOIDCConst.AccessToken];

                // id_tokenの検証コード
                if (!string.IsNullOrEmpty(id_token))
                {
                    string sub = await this.VerifyIdTokenAsync(id_token, access_token, code, expectedNonce);

                    if (!string.IsNullOrEmpty(sub))
                    {
                        // /userinfoエンドポイントにアクセスし、表示名（email）を得る
                        string displayName = ExternalLoginController.GetDisplayName(
                            await OAuth2AndOIDCClient.GetUserInfoAsync(
                                new Uri(CmnClientParams.SpRp_UserInfoUri), access_token), sub);

                        if (displayName != null) // UserInfo の sub が id_token と同じ（OpenID Connect Core 1.0 5.3.2）
                        {
                            // ログインに成功
                            //   **利用者の識別子は sub**（iss と組で一意・不変。OpenID Connect Core 1.0 5.7）。
                            this.SignInExternal(sub, displayName);

                            return new EmptyResult();
                        }
                    }
                    else { }
                }
                else { }
            }
            else { }

            // ログインに失敗
            return RedirectToAction("Login", "Home");
        }

        #endregion

        #region 検証

        /// <summary>相手（OP）の id_token を検証する</summary>
        /// <param name="id_token">id_token</param>
        /// <param name="access_token">access_token（at_hash の検証）</param>
        /// <param name="code">code（c_hash の検証）</param>
        /// <param name="expectedNonce">開始で控えた nonce（無ければ断る）</param>
        /// <returns>sub（検証に失敗したら null）</returns>
        /// <remarks>
        /// **鍵は、ヘッダの kid で jwks_uri から引く**（SpRp_DiscoveryUri の Discovery。issuer は SpRp_Issuer と照合する）。
        /// **alg は非対称のもの（JwsFactory.SupportedAlgs）に限る**（none・HS* を受けない）。
        /// **iss・aud を指定する版の IdToken.Verify を使う**（#601。相手の id_token を、設定の自分の鍵で検証しない）。
        /// </remarks>
        private async Task<string> VerifyIdTokenAsync(string id_token, string access_token, string code, string expectedNonce)
        {
            string alg = JwtReader.TryReadAlg(id_token);
            if (!JwsFactory.IsSupported(alg)) return null;

            JObject jwk = await RemoteJwkSetStore.GetJwkByDiscoveryAsync(JwtReader.TryReadKid(id_token));
            if (jwk == null) return null;

            JWS jws = JwsFactory.CreateFromJwk(alg, jwk);
            if (jws == null) return null;

            string sub, nonce;
            JObject claims;
            if (IdToken.Verify(id_token, access_token, code, "",
                jws, CmnClientParams.Isser, OAuth2AndOIDCParams.ClientID,
                out sub, out nonce, out claims)
                && !string.IsNullOrEmpty(expectedNonce) && nonce == expectedNonce)
            {
                return sub;
            }

            return null;
        }

        /// <summary>UserInfo の応答から、表示名を得る</summary>
        /// <param name="userInfoJson">UserInfo の応答</param>
        /// <param name="sub">id_token の sub</param>
        /// <returns>email（無ければ sub）。UserInfo の sub が id_token と違えば null</returns>
        /// <remarks>
        /// **UserInfo の sub は、id_token の sub と一致しなければならない**（OpenID Connect Core 1.0 5.3.2）。
        /// 一致しない応答は使わない（トークンの差し替え）。
        /// **email は表示にだけ使う。** 利用者の識別子（UserStore のキー）は sub である。
        /// </remarks>
        private static string GetDisplayName(string userInfoJson, string sub)
        {
            JObject userInfo;
            try
            {
                userInfo = JObject.Parse(userInfoJson);
            }
            catch (JsonReaderException)
            {
                return null;
            }

            if ((string)userInfo[OAuth2AndOIDCConst.sub] != sub) return null;

            string email = (string)userInfo["email"]; // email クレーム（OpenID Connect Core 1.0 5.1）
            return string.IsNullOrEmpty(email) ? sub : email;
        }

        #endregion

        #endregion

        #region 外部ログイン（SAML2）

        #region 応答（ACS）

        /// <summary>Saml2AssertionConsumerService（SAML2 の応答を受ける口。SpRp_Saml2AcsUri。HTTP-POST。HTTP-Redirect も受ける）</summary>
        /// <returns>ActionResultを非同期的に返す</returns>
        /// <remarks>
        /// **検証は SAML2Client.VerifyResponseWithReason**（署名・Issuer・Audience・Recipient・InResponseTo・RelayState・期限）。
        /// **使ってよいかの判断は IsValid だけで行う。**
        /// </remarks>
        [AcceptVerbs(HttpVerbs.Get | HttpVerbs.Post)]
        public async Task<ActionResult> Saml2AssertionConsumerService()
        {
            //  **POST Binding**（要求で求めた形。#737）：署名は XML の中。本文の SAMLResponse・RelayState を使う。
            //  **Redirect Binding**（Redirect で返す IdP のために残す。仕様には反する）：クエリ文字列そのものが署名の対象。受け取ったままの値（RawUrl）を使う。
            //  **CSRF のトークンは確かめない**（IdP からの POST には付かない）。自分が送った要求への応答かは、RelayState と要求の ID で確かめる。
            string queryString = "";
            string samlResponse = null;
            string relayState = null;
            if (Request.HttpMethod == "POST")
            {
                samlResponse = Request.Form["SAMLResponse"];
                relayState = Request.Form["RelayState"];
            }
            else
            {
                string rawUrl = Request.RawUrl ?? "";
                int q = rawUrl.IndexOf('?');
                queryString = (q < 0) ? "" : rawUrl.Substring(q + 1);
                relayState = Request.QueryString["RelayState"];
            }

            // 控えた RelayState・要求の ID を読む（**1 度しか使わない。読んだら Cookie を消す**。#738）
            Dictionary<string, string> saved = ExternalLoginStateCookie.Load(this.HttpContext);
            string expectedRelayState, expectedRequestId;
            saved.TryGetValue(HomeController.StateKeySaml2RelayState, out expectedRelayState);
            saved.TryGetValue(HomeController.StateKeySaml2RequestId, out expectedRequestId);

            if (string.IsNullOrEmpty(expectedRelayState) || string.IsNullOrEmpty(expectedRequestId))
            {
                // 自分が送った要求への応答ではない
                return RedirectToAction("Login", "Home");
            }

            // **署名を検証する鍵は、メタデータの署名鍵**（ロールオーバー中は複数。順に試す）
            SAML2Metadata metadata = await SAML2Metadata.GetAsync();
            List<RSA> keys = (metadata == null) ? new List<RSA>() : metadata.GetSigningKeys();

            // **Audience は、自分（SP）の entityID（SpRp_Saml2SpEntityId）と照合する**（SAML Profiles 4.1.4.2。空なら、従来どおり ACS の URL と。#693）
            SAML2VerifyResult result = SAML2Client.VerifyResponseWithReason(
                queryString, samlResponse, keys,
                CmnClientParams.SpRp_Saml2EntityId, CmnClientParams.SpRp_Saml2SpEntityId, CmnClientParams.SpRp_Saml2AcsUri,
                expectedRequestId, relayState, expectedRelayState, null);

            //  **識別子は NameID**（IdP の entityID と組で使う）。**Transient は受けない**（毎回変わる。SAML Core 8.3.8）。
            if (!result.IsValid
                || string.IsNullOrEmpty(result.NameId)
                || result.NameIdFormat == SAML2Enum.NameIDFormat.Transient)
            {
                // ログインに失敗
                return RedirectToAction("Login", "Home");
            }

            // ログインに成功
            //   **表示名は属性の mail**（無ければ NameID）。
            string email = SAML2Attributes.GetEmail(result.Attributes);
            this.SignInExternal(result.NameId, string.IsNullOrEmpty(email) ? result.NameId : email);

            return new EmptyResult();
        }

        #endregion

        #endregion

        #region 外部ログイン（共通）

        /// <summary>外部ログイン（OIDC・SAML2）の結果で、サイン インする</summary>
        /// <param name="id">利用者の識別子（OIDC は sub、SAML2 は NameID）</param>
        /// <param name="displayName">表示名（email）</param>
        /// <remarks>
        /// **識別子は Forms 認証の名前**（UserStore のキーにするなら、これ）。
        /// **表示名は MyUserInfo**（変更・再割り当てがありうるので、識別子にしない）。
        /// Forms 認証の既定の画面（ReturnUrl / defaultUrl）へリダイレクトする（呼び出し側は EmptyResult を返す）。
        /// </remarks>
        private void SignInExternal(string id, string displayName)
        {
            FormsAuthentication.RedirectFromLoginPage(id, false);

            // 認証情報を保存する（画面・ログに出すユーザ名は、表示名）。
            MyUserInfo ui = new MyUserInfo(displayName, Request.UserHostAddress);
            UserInfoHandle.SetUserInformation(ui);
        }

        #endregion
    }
}
