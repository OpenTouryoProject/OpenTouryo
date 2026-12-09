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
//* クラス名        ：HomeController
//* クラス日本語名  ：SpRp サンプル（MVC2）の画面（サインイン・結果・ログアウト）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/09  玄人 幸道         新規作成（#762）
//**********************************************************************************

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SpRp_MVC2.Controllers
{
    /// <summary>画面</summary>
    public class HomeController : Controller
    {
        /// <summary>サインインの方式を選ぶ</summary>
        /// <returns>IActionResult</returns>
        public IActionResult Index()
        {
            return this.View();
        }

        /// <summary>サインインを始める（IdP の認可エンドポイントへ）</summary>
        /// <param name="scheme">oidc / oidc-pkjwt / oidc-nopar</param>
        /// <returns>IActionResult</returns>
        public IActionResult Login(string scheme)
        {
            if (scheme != Program.OidcScheme && scheme != Program.OidcPrivateKeyJwtScheme && scheme != Program.OidcNoParScheme)
            {
                return this.BadRequest("unknown scheme");
            }

            return this.Challenge(new AuthenticationProperties { RedirectUri = "/Home/Result" }, scheme);
        }

        /// <summary>サインインの結果（クレーム・トークン）</summary>
        /// <returns>IActionResult</returns>
        [Authorize]
        public async Task<IActionResult> Result()
        {
            AuthenticateResult auth = await this.HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);

            this.ViewData["Scheme"] = auth.Properties.Items.TryGetValue(Program.SchemeItemKey, out string s) ? s : "";
            this.ViewData["Claims"] = this.User.Claims.Select(c => new KeyValuePair<string, string>(c.Type, c.Value)).ToList();
            this.ViewData["Tokens"] = auth.Properties.GetTokens()
                .Select(t => new KeyValuePair<string, string>(t.Name, t.Value)).ToList();
            return this.View();
        }

        /// <summary>ログアウト（RP-Initiated Logout。IdP の end_session へ）</summary>
        /// <returns>IActionResult</returns>
        [Authorize]
        public async Task<IActionResult> Logout()
        {
            AuthenticateResult auth = await this.HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            string scheme = auth.Properties.Items.TryGetValue(Program.SchemeItemKey, out string s) ? s : Program.OidcScheme;

            // **SAML2 は、アプリの Cookie だけを消す**（SLO は扱っていない。README の 4.3 節）
            if (scheme == Saml2Controller.Saml2Scheme)
            {
                await this.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return this.Redirect("/Home/SignedOut");
            }

            // Cookie を消し、サインインしたスキームの end_session へ（id_token_hint・post_logout_redirect_uri はライブラリが付ける）
            return this.SignOut(new AuthenticationProperties { RedirectUri = "/Home/SignedOut" },
                CookieAuthenticationDefaults.AuthenticationScheme, scheme);
        }

        /// <summary>ログアウトの後</summary>
        /// <returns>IActionResult</returns>
        public IActionResult SignedOut()
        {
            return this.View();
        }

        /// <summary>失敗（IdP のエラー・検証の失敗）</summary>
        /// <param name="message">理由</param>
        /// <returns>IActionResult</returns>
        public IActionResult Error(string message)
        {
            this.ViewData["Message"] = message;
            return this.View();
        }
    }
}
