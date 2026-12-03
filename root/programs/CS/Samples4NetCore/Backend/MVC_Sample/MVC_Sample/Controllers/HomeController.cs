//**********************************************************************************
//* サンプル アプリ・コントローラ
//**********************************************************************************

// テスト用クラスなので、必要に応じて流用 or 削除して下さい。

//**********************************************************************************
//* クラス名        ：HomeController
//* クラス日本語名  ：認証用サンプル アプリ・コントローラ
//*
//* 作成日時        ：－
//* 作成者          ：生技
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  20xx/xx/xx  ＸＸ ＸＸ         ＸＸＸＸ
//*  2026/11/04  玄人 幸道         外部ログインを、今のライブラリと MPAS のスタブに合わせた（#649）
//*                                （prompt=none を外す・トークン要求に redirect_uri・id_token を jwks_uri の鍵と iss / aud で検証）
//*  2026/11/04  玄人 幸道         表示名を UserInfo の email にした（識別子は sub のまま。UserInfo の sub を id_token と照合。#649）
//*  2026/11/04  玄人 幸道         SAML2 の外部ログインを追加した（Redirect Binding。NameID は Persistent、表示名は mail 属性。#649）
//*  2026/11/04  玄人 幸道         並びを統一し、Region でまとめた（定数・プロパティ・画面・OIDC・SAML2・共通。net48 版と同じ。#649）
//*  2026/11/06  玄人 幸道         コメントの設定キーを、改名後の SpRp_Issuer にした（#666）
//*  2026/11/14  玄人 幸道         SAML2 の要求に送り先（Destination）を入れる版と、Audience を SP の entityID（SpRp_Saml2SpEntityId）と照合する版に替えた（#693）
//*  2026/12/02  玄人 幸道         SAML2 の応答を HTTP-POST で求め、ACS で POST と GET の両方を受けるようにした（SAML Profiles §4.1.2 の手順 5。MultiPurposeAuthSite#445 への追随。#737）
//*  2026/12/02  玄人 幸道         外部ログインの途中の状態（state・nonce・RelayState・要求の ID）を、セッションから SameSite=None の Cookie に移した（IdP が別のサイトでも戻りで読める。#738）
//*  2026/12/03  玄人 幸道         外部ログインの戻りの口（OIDC・SAML2）と、検証・サイン インを、画面の基底クラスを継がない ExternalLoginController に移した
//*                                （戻りで、セッション タイムアウトの検出が誤って働くため。URL は変えない。#738）
//**********************************************************************************

using MVC_Sample.Models.ViewModels;

using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Security.Claims;

using System.Web;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using Touryo.Infrastructure.Business.Presentation;
using Touryo.Infrastructure.Business.Util;
using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Framework.Util;
using Touryo.Infrastructure.Public.Security.Pwd;

namespace MVC_Sample.Controllers
{
    /// <summary>HomeController</summary>
    /// <remarks>
    /// 並び順（net48 版の HomeController と同じ）
    /// | Region | 内容 |
    /// |---|---|
    /// | 定数 | 外部ログインの状態のキー（ExternalLoginStateCookie） |
    /// | 画面 | Index・Login（GET / POST）・Scroll・Logout |
    /// | 外部ログイン（OIDC） | 要求（応答・検証は ExternalLoginController） |
    /// | 外部ログイン（SAML2） | 要求（応答（ACS）は ExternalLoginController） |
    ///
    /// **外部ログインの戻りの口は、ExternalLoginController に置く**（画面の基底クラスを継がない。URL は /Home/... のまま。#738）。
    /// </remarks>
    [Authorize(AuthenticationSchemes = CookieAuthenticationDefaults.AuthenticationScheme)]
    public class HomeController : MyBaseMVControllerCore
    {
        #region 定数（外部ログインの状態のキー）

        //  **外部ログインの途中の状態は、セッションではなく ExternalLoginStateCookie に入れる**（#738）。
        //  IdP が別のサイトにあると、戻りでセッションの Cookie（SameSite=Strict）が送られないため。
        //  戻りを受ける ExternalLoginController も、この鍵で読む。

        /// <summary>OIDC の nonce</summary>
        internal const string StateKeyNonce = "nonce";

        /// <summary>OIDC の state</summary>
        internal const string StateKeyState = "state";

        /// <summary>SAML2 の RelayState</summary>
        internal const string StateKeySaml2RelayState = "saml2_relay_state";

        /// <summary>SAML2 の AuthnRequest の ID（応答の InResponseTo と照合する）</summary>
        internal const string StateKeySaml2RequestId = "saml2_request_id";

        #endregion

        #region 画面（Index・Login・Scroll・Logout）

        /// <summary>
        /// GET: Home
        /// </summary>
        /// <returns>IActionResult</returns>
        [HttpGet]
        [AllowAnonymous]
        public IActionResult Index()
        {
            return View();
        }

        /// <summary>
        /// GET: /Home/Login
        /// </summary>
        /// <returns>IActionResult</returns>
        [HttpGet]
        [AllowAnonymous]
        public IActionResult Login()
        {
            // Session消去
            //this.FxSessionAbandon();

            return this.View();
        }

        /// <summary>
        /// POST: /Home/Login
        /// </summary>
        /// <param name="model">LoginViewModel</param>
        /// <returns>IActionResultを非同期的に返す。</returns>
        /// <remarks>
        /// 押されたボタンで分ける（saml2 → SAML2、external → OIDC、それ以外 → 通常ログイン）。
        /// </remarks>
        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (Request.Form.Keys.Any(x => x == "saml2"))
            {
                // 外部ログイン（SAML2）
                return await this.StartSaml2LoginAsync();
            }

            if (Request.Form.Keys.Any(x => x == "external"))
            {
                // 外部ログイン（OIDC）
                return this.StartOidcLogin();
            }

            // 通常ログイン
            if (ModelState.IsValid)
            {
                if (!string.IsNullOrEmpty(model.UserName))
                {
                    // 認証情報を作成する。
                    List<Claim> claims = new List<Claim>();
                    claims.Add(new Claim(ClaimTypes.Name, model.UserName));

                    // 認証情報を保存する。
                    ClaimsIdentity userIdentity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
                    ClaimsPrincipal userPrincipal = new ClaimsPrincipal(userIdentity);

                    // サイン アップする。
                    await AuthenticationHttpContextExtensions.SignInAsync(
                        this.HttpContext, CookieAuthenticationDefaults.AuthenticationScheme, userPrincipal);

                    // 認証情報を保存する。
                    MyUserInfo ui = new MyUserInfo(model.UserName, (new GetClientIpAddress()).GetAddress());
                    UserInfoHandle.SetUserInformation(ui);

                    //基盤に任せるのでリダイレクトしない。
                    return View(model);

                }
                else
                {
                    // ユーザー認証 失敗
                    this.ModelState.AddModelError(string.Empty, "指定されたユーザー名またはパスワードが正しくありません。");
                }
            }
            else
            {
                // LoginViewModelの検証に失敗
            }

            // Session消去
            //this.FxSessionAbandon();

            // ポストバック的な
            return this.View(model);
        }

        /// <summary>
        /// Get: /Home/Scroll
        /// </summary>
        /// <returns>IActionResult</returns>
        [HttpGet]
        [AllowAnonymous]
        public IActionResult Scroll()
        {
            return View();
        }

        /// <summary>
        /// Get: /Home/Logout
        /// </summary>
        /// <returns>IActionResult</returns>
        [HttpGet]
        public async Task<IActionResult> Logout()
        {
            //FormsAuthentication.SignOut();
            await AuthenticationHttpContextExtensions.SignOutAsync(
                this.HttpContext, CookieAuthenticationDefaults.AuthenticationScheme);

            return this.Redirect(Url.Action("Index", "Home"));
        }

        #endregion

        #region 外部ログイン（OIDC）

        #region 要求

        /// <summary>OIDC の外部ログインを始める（認可要求へリダイレクトする）</summary>
        /// <returns>IActionResult</returns>
        /// <remarks>
        /// 認可コード フロー。応答は ExternalLoginController.OAuth2AuthorizationCodeGrantClient が受ける（#738）。
        /// **prompt=none は付けない。** IdP にまだセッションが無いと、
        /// ログイン画面を出さずに login_required で戻ってしまう（OpenID Connect Core 1.0 3.1.2.1）。
        /// </remarks>
        private IActionResult StartOidcLogin()
        {
            // **state・nonce を控え、応答と照合する**（CSRF・リプレイ。IdP が別のサイトでも読めるよう、Cookie に入れる。#738）
            string state = GetPassword.Base64UrlSecret(32);
            string nonce = GetPassword.Base64UrlSecret(32);
            ExternalLoginStateCookie.Save(this.HttpContext, new Dictionary<string, string>()
            {
                { HomeController.StateKeyState, state },
                { HomeController.StateKeyNonce, nonce }
            });

            return Redirect(CmnClientParams.SpRp_AuthRequestUri
                + "?client_id=" + Uri.EscapeDataString(OAuth2AndOIDCParams.ClientID)
                + "&response_type=code"
                + "&scope=" + Uri.EscapeDataString("openid profile email phone address")
                + "&state=" + Uri.EscapeDataString(state)
                + "&nonce=" + Uri.EscapeDataString(nonce)
                + "&redirect_uri=" + Uri.EscapeDataString(CmnClientParams.SpRp_RedirectUri));
        }

        #endregion

        #endregion

        #region 外部ログイン（SAML2）

        #region 要求

        /// <summary>SAML2 の外部ログインを始める（AuthnRequest を IdP へ送る）</summary>
        /// <returns>IActionResultを非同期的に返す</returns>
        /// <remarks>
        /// 応答は ExternalLoginController.Saml2AssertionConsumerService が受ける（#738）。
        /// **IdP の SSO の口と署名鍵は、メタデータ（SpRp_Saml2MetadataUri）から引く**（entityID は SpRp_Saml2EntityId と照合する）。
        /// **要求は HTTP-Redirect で送り、応答は HTTP-POST で求める**（要求の ProtocolBinding。#737）。
        /// SAML Profiles §4.1.2 の手順 5 は、応答を HTTP-Redirect で返すことを禁じている（汎用認証サイトも、MultiPurposeAuthSite#445 から POST だけで返す）。
        /// **NameID は Persistent を求める**（SP ごとに固定の値。識別子にする。SAML Core 8.3.7）。
        /// 要求には SpRp_RsaPfxFilePath の鍵で署名する（IdP が WantAuthnRequestsSigned）。
        /// **Issuer は "http://" ＋ client_id**（汎用認証サイトは、Issuer から client_id を引く）。
        /// </remarks>
        private async Task<IActionResult> StartSaml2LoginAsync()
        {
            SAML2Metadata metadata = await SAML2Metadata.GetAsync();
            if (metadata == null || string.IsNullOrEmpty(metadata.SsoRedirectLocation))
            {
                // メタデータが引けない（IdP が動いていない、entityID が違う）
                return RedirectToAction("Login");
            }

            // **RelayState と要求の ID を控え、応答と照合する**（CSRF・応答の差し替え。IdP が別のサイトでも読めるよう、Cookie に入れる。#738）
            string relayState = GetPassword.Base64UrlSecret(32);
            string id = "";
            // **送り先（Destination）は、メタデータの SSO の口**（署名した要求には要る。SAML Bindings 3.4.5.2。#693）
            // **応答の Binding（ProtocolBinding）は HTTP-POST を求める**（要求そのものは Redirect で送る。#737）
            string queryString = SAML2Client.CreateRedirectRequest(
                SAML2Enum.RequestOrResponse.Request,
                SAML2Enum.ProtocolBinding.HttpPost,
                SAML2Enum.NameIDFormat.Persistent,
                "http://" + OAuth2AndOIDCParams.ClientID,
                CmnClientParams.SpRp_Saml2AcsUri, metadata.SsoRedirectLocation, relayState, out id);

            ExternalLoginStateCookie.Save(this.HttpContext, new Dictionary<string, string>()
            {
                { HomeController.StateKeySaml2RelayState, relayState },
                { HomeController.StateKeySaml2RequestId, id }
            });

            return Redirect(metadata.SsoRedirectLocation + "?" + queryString);
        }

        #endregion

        #endregion
    }
}
