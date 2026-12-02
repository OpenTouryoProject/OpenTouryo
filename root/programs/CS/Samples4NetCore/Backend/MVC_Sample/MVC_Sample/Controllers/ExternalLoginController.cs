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
//*  2026/12/03  玄人 幸道         サイン インの後、リダイレクトではなく中継のページを返すようにした（Strict の Cookie を次の画面で送らせる。#741）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Net;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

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
    /// **画面の基底クラス（MyBaseMVControllerCore）を継がない。** WebForms_Sample の戻りの画面（System.Web.UI.Page の派生）と同じ形である。
    /// 基底クラスのセッション タイムアウトの検出（FxSessionTimeOutCheck）は、
    /// 「新しいセッションに、値の入った検出用の Cookie が届いた」ことをタイムアウトとみなす。
    /// IdP が別のサイトにあると、戻りでセッションの Cookie が届かないので、
    /// 検出用の Cookie だけが届けば、タイムアウトではないのに例外になる。
    /// このサンプルは、Cookie ポリシー（Startup の MinimumSameSitePolicy = Strict）で両方が Strict に揃い、
    /// 戻りではどちらも届かないが、**net48 版（揃っていない）と同じ形にしておく。**
    /// 失うのは、基底クラスのアクセス ログと、例外のときのエラー画面への振り分けだけである。
    ///
    /// **URL は HomeController の頃のまま**（/Home/OAuth2AuthorizationCodeGrantClient・/Home/Saml2AssertionConsumerService）。
    /// 属性ルート（Route）で当てている（設定の SpRp_RedirectUri・SpRp_Saml2AcsUri と、IdP の登録を変えない）。
    ///
    /// **サイン インの後は、リダイレクトではなく、中継のページを返す**（RelayToNextPage。#741）。
    /// 認証・セッションの Cookie は Strict（Startup の Cookie ポリシー）なので、IdP のサイトから始まった移動の続き
    /// （戻りの口からの 302）では送られず、次の画面がログインの前に見え、セッションに入れた表示名も失われていた
    /// （Chrome は IdP のページから始まった移動、Firefox は IdP を通ったリダイレクトで送らない。ブラウザで確かめた）。
    /// 中継のページからの移動は、このアプリのページから始まるので、送られる。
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
        [Route("Home/OAuth2AuthorizationCodeGrantClient")]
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
                            await this.SignInExternalAsync(sub, displayName);

                            return this.RelayToNextPage(Url.Action("Index", "Home"));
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
        [AcceptVerbs("GET", "POST")]
        [Route("Home/Saml2AssertionConsumerService")]
        public async Task<ActionResult> Saml2AssertionConsumerService()
        {
            //  **POST Binding**（要求で求めた形。#737）：署名は XML の中。本文の SAMLResponse・RelayState を使う。
            //  **Redirect Binding**（Redirect で返す IdP のために残す。仕様には反する）：クエリ文字列そのものが署名の対象。受け取ったままの値を使う。
            //  **CSRF のトークンは確かめない**（IdP からの POST には付かない）。自分が送った要求への応答かは、RelayState と要求の ID で確かめる。
            string queryString = "";
            string samlResponse = null;
            string relayState = null;
            if (HttpMethods.IsPost(Request.Method))
            {
                //  **フォームでない POST（JSON など）は読まない**（Request.Form が例外を投げ、500 になるため）。値が無いので、下の検証で断る。
                if (Request.HasFormContentType)
                {
                    samlResponse = Request.Form["SAMLResponse"];
                    relayState = Request.Form["RelayState"];
                }
            }
            else
            {
                queryString = (Request.QueryString.Value ?? "").TrimStart('?');
                relayState = Request.Query["RelayState"];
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
            await this.SignInExternalAsync(result.NameId, string.IsNullOrEmpty(email) ? result.NameId : email);

            return this.RelayToNextPage(Url.Action("Index", "Home"));
        }

        #endregion

        #endregion

        #region 外部ログイン（共通）

        /// <summary>外部ログイン（OIDC・SAML2）の結果で、サイン インする</summary>
        /// <param name="id">利用者の識別子（OIDC は sub、SAML2 は NameID）</param>
        /// <param name="displayName">表示名（email）</param>
        /// <returns>Task</returns>
        /// <remarks>
        /// **識別子は ClaimTypes.Name / NameIdentifier**（UserStore のキーにするなら、これ）。
        /// **表示名は ClaimTypes.Email と MyUserInfo**（変更・再割り当てがありうるので、識別子にしない）。
        /// </remarks>
        private async Task SignInExternalAsync(string id, string displayName)
        {
            // 認証情報を作成する。
            List<Claim> claims = new List<Claim>();
            claims.Add(new Claim(ClaimTypes.Name, id));
            claims.Add(new Claim(ClaimTypes.NameIdentifier, id));
            claims.Add(new Claim(ClaimTypes.Email, displayName));

            // 認証情報を保存する。
            ClaimsIdentity userIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            ClaimsPrincipal userPrincipal = new ClaimsPrincipal(userIdentity);

            // サイン アップする。
            await AuthenticationHttpContextExtensions.SignInAsync(
                this.HttpContext, CookieAuthenticationDefaults.AuthenticationScheme, userPrincipal);

            // 認証情報を保存する（画面・ログに出すユーザ名は、表示名）。
            MyUserInfo ui = new MyUserInfo(displayName, (new GetClientIpAddress()).GetAddress());
            UserInfoHandle.SetUserInformation(ui);
        }

        /// <summary>次の画面へ移るだけのページ（中継のページ）を返す</summary>
        /// <param name="url">次の画面の URL（アプリの中のパス。Url.Action で作る）</param>
        /// <returns>ContentResult</returns>
        /// <remarks>
        /// **302 で次の画面へ送らない。** 戻りの口への要求は、IdP のサイトから始まった移動
        /// （OIDC の認可応答の GET・SAML2 の HTTP-POST Binding の POST）なので、その続きのリダイレクトでは、
        /// **Strict の認証・セッションの Cookie が送られない**（#741）。
        /// このページは、このアプリのページとして開いてから、次の画面へ移る（meta refresh。JavaScript に頼らない）。
        /// その移動はこのアプリから始まるので、Strict の Cookie も送られる。
        /// 応答の Set-Cookie（認証・セッション）は、このページの応答で保存される。
        /// </remarks>
        private ContentResult RelayToNextPage(string url)
        {
            // 属性の値に入れるので、HTML として符号化する（値は Url.Action が作るアプリの中のパス）
            string href = WebUtility.HtmlEncode(url);

            // 戻りの結果を、キャッシュに残さない
            this.Response.Headers["Cache-Control"] = "no-store";

            // **セッション タイムアウトの検出用の Cookie を空にする**（#741）
            //   このコントローラは画面の基底クラスの外なので、ここで作ったセッションには、基底クラスの「続いているセッション」の印が無い。
            //   次の画面（基底クラス）は、新しいセッションに値の入った検出用の Cookie が届いたとみて、タイムアウトの例外にする。
            //   空にすれば、ログアウト・エラーの後と同じく、新規のアクセスとして扱われる（13_CONFIGURATION.md 8 節。#740）。
            FxCmnFunction.DeleteCookieForSessionTimeoutDetection();

            return this.Content(
                "<!DOCTYPE html>"
                + "<html><head><meta charset=\"utf-8\" />"
                + "<meta http-equiv=\"refresh\" content=\"0;url=" + href + "\" />"
                + "<title>ログインしています</title></head>"
                + "<body><p><a href=\"" + href + "\">次へ進む</a></p></body></html>",
                "text/html; charset=utf-8");
        }

        #endregion
    }
}
