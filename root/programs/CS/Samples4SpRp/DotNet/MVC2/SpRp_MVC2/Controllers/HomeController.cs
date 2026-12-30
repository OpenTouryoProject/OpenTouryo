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
//*  2026/12/20  玄人 幸道         refresh_token での更新（Refresh。秘密を持つクライアントは更新でも認証する）を足した（#845）
//*  2026/12/30  玄人 幸道         refresh_token の取り消し（Revoke。秘密を持つクライアントは取り消しでも認証する。RFC 7009）を足した（#847）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace SpRp_MVC2.Controllers
{
    /// <summary>画面</summary>
    public class HomeController : Controller
    {
        /// <summary>スキームごとの OIDC の設定（更新で、トークン エンドポイント・client_id・秘密を引く）</summary>
        private readonly IOptionsMonitor<OpenIdConnectOptions> oidcOptions;

        /// <summary>設定（private_key_jwt の鍵の場所）</summary>
        private readonly IConfiguration config;

        /// <summary>コンストラクタ</summary>
        /// <param name="oidcOptions">スキームごとの OIDC の設定</param>
        /// <param name="config">設定</param>
        public HomeController(IOptionsMonitor<OpenIdConnectOptions> oidcOptions, IConfiguration config)
        {
            this.oidcOptions = oidcOptions;
            this.config = config;
        }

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
            this.ViewData["Refreshed"] = auth.Properties.Items.ContainsKey("sprp.refreshed");
            this.ViewData["Revoked"] = auth.Properties.Items.ContainsKey("sprp.revoked");
            this.ViewData["Claims"] = this.User.Claims.Select(c => new KeyValuePair<string, string>(c.Type, c.Value)).ToList();
            this.ViewData["Tokens"] = auth.Properties.GetTokens()
                .Select(t => new KeyValuePair<string, string>(t.Name, t.Value)).ToList();
            return this.View();
        }

        /// <summary>refresh_token で access_token を更新する（RFC 6749 §6）</summary>
        /// <returns>IActionResult（結果の画面へ。失敗は Error）</returns>
        /// <remarks>
        /// **ASP.NET Core の OIDC は、更新の口を持たない**ので、トークン要求を自分で送る（#845）。
        /// **秘密を持つクライアントは、更新でもクライアント認証をする**（RFC 6749 §6。サインインと同じ方法：
        /// `oidc`・`oidc-nopar` は client_secret_post、`oidc-pkjwt` は private_key_jwt）。
        /// 応答の refresh_token が在れば入れ替える（RFC 9700 §4.14.2）。**新しい access_token で UserInfo を呼び、`sub` がサインインのときと同じかを見る**。
        /// 更新の応答の id_token は使わない（ログアウトの id_token_hint は、サインインのときのものを使う）。
        /// </remarks>
        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Refresh()
        {
            AuthenticateResult auth = await this.HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            string scheme = auth.Properties.Items.TryGetValue(Program.SchemeItemKey, out string s) ? s : "";
            string refreshToken = auth.Properties.GetTokenValue("refresh_token");
            if (scheme == Saml2Controller.Saml2Scheme || string.IsNullOrEmpty(refreshToken))
            {
                return this.Redirect("/Home/Error?message=" + Uri.EscapeDataString("refresh_token がありません（" + scheme + "）。"));
            }

            OpenIdConnectOptions options = this.oidcOptions.Get(scheme);
            OpenIdConnectConfiguration discovery = await options.ConfigurationManager.GetConfigurationAsync(this.HttpContext.RequestAborted);

            Dictionary<string, string> form = new Dictionary<string, string>
            {
                { "grant_type", "refresh_token" },
                { "refresh_token", refreshToken },
            };
            this.AddClientAuthentication(form, scheme, options);

            JsonElement token;
            using (HttpResponseMessage res = await options.Backchannel.PostAsync(discovery.TokenEndpoint, new FormUrlEncodedContent(form)))
            {
                token = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement.Clone();
            }
            if (token.TryGetProperty("error", out JsonElement error))
            {
                return this.Redirect("/Home/Error?message=" + Uri.EscapeDataString("更新が断られました : " + error.GetString()));
            }

            string accessToken = token.TryGetProperty("access_token", out JsonElement at) ? at.GetString() : null;
            if (string.IsNullOrEmpty(accessToken))
            {
                return this.Redirect("/Home/Error?message=" + Uri.EscapeDataString("更新の応答に access_token がありません。"));
            }

            // **新しい access_token で UserInfo を呼び、sub がサインインのときと同じか**（OpenID Connect Core 1.0 §5.3.2）
            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, discovery.UserInfoEndpoint))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                using (HttpResponseMessage res = await options.Backchannel.SendAsync(req))
                {
                    if (!res.IsSuccessStatusCode)
                    {
                        return this.Redirect("/Home/Error?message=" + Uri.EscapeDataString("更新した access_token で、UserInfo が断られました（" + (int)res.StatusCode + "）。"));
                    }
                    JsonElement userInfo = JsonDocument.Parse(await res.Content.ReadAsStringAsync()).RootElement;
                    string sub = userInfo.TryGetProperty("sub", out JsonElement su) ? su.GetString() : null;
                    string signedIn = this.User.FindFirst("sub")?.Value ?? this.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                    if (string.IsNullOrEmpty(sub) || sub != signedIn)
                    {
                        return this.Redirect("/Home/Error?message=" + Uri.EscapeDataString("更新した access_token の UserInfo の sub が、サインインのときと違います。"));
                    }
                }
            }

            // トークンを入れ替えて、Cookie を書き直す（refresh_token は、返れば入れ替える）
            auth.Properties.UpdateTokenValue("access_token", accessToken);
            if (token.TryGetProperty("refresh_token", out JsonElement rt) && !string.IsNullOrEmpty(rt.GetString()))
            {
                auth.Properties.UpdateTokenValue("refresh_token", rt.GetString());
            }
            if (token.TryGetProperty("expires_in", out JsonElement ei) && ei.TryGetInt32(out int seconds))
            {
                auth.Properties.UpdateTokenValue("expires_at", DateTimeOffset.UtcNow.AddSeconds(seconds).ToString("o", System.Globalization.CultureInfo.InvariantCulture));
            }
            auth.Properties.Items["sprp.refreshed"] = "true";
            await this.HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, auth.Principal, auth.Properties);

            return this.Redirect("/Home/Result");
        }

        /// <summary>refresh_token を取り消す（RFC 7009）</summary>
        /// <returns>IActionResult（結果の画面へ。失敗は Error）</returns>
        /// <remarks>
        /// **ASP.NET Core の OIDC は、取り消しの口を持たない**ので、取り消しの要求を自分で送る（#847。`Refresh` と同じ）。
        /// **秘密を持つクライアントは、取り消しでもクライアント認証をする**（RFC 7009 §2.1。サインインと同じ方法：
        /// `oidc`・`oidc-nopar` は client_secret_post、`oidc-pkjwt` は private_key_jwt）。`token_type_hint` は `refresh_token`。
        ///
        /// **取り消しの応答だけでは、取り消せたかが分からない**（RFC 7009 §2.2：無効なトークンでも 200 を返す）。
        /// そこで、**取り消した refresh_token を、Cookie にわざと残す**。結果の画面の「更新」で、IdP が断ることを見られる（E2E が見る）。
        /// 断られるのは、取り消しが効いたとき（RFC 7009 §2.1：取り消した後は使えない）。SpRp_MVC の `OidcController.Revoke` と同じ作り。
        /// </remarks>
        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Revoke()
        {
            AuthenticateResult auth = await this.HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            string scheme = auth.Properties.Items.TryGetValue(Program.SchemeItemKey, out string s) ? s : "";
            string refreshToken = auth.Properties.GetTokenValue("refresh_token");
            if (scheme == Saml2Controller.Saml2Scheme || string.IsNullOrEmpty(refreshToken))
            {
                return this.Redirect("/Home/Error?message=" + Uri.EscapeDataString("refresh_token がありません（" + scheme + "）。"));
            }

            OpenIdConnectOptions options = this.oidcOptions.Get(scheme);
            OpenIdConnectConfiguration discovery = await options.ConfigurationManager.GetConfigurationAsync(this.HttpContext.RequestAborted);
            if (string.IsNullOrEmpty(discovery.RevocationEndpoint))
            {
                // **取り消しの口は任意**（RFC 8414 §2 の revocation_endpoint は OPTIONAL）
                return this.Redirect("/Home/Error?message=" + Uri.EscapeDataString("Discovery に revocation_endpoint がありません。"));
            }

            Dictionary<string, string> form = new Dictionary<string, string>
            {
                { "token", refreshToken },
                { "token_type_hint", "refresh_token" },
            };
            this.AddClientAuthentication(form, scheme, options);

            using (HttpResponseMessage res = await options.Backchannel.PostAsync(discovery.RevocationEndpoint, new FormUrlEncodedContent(form)))
            {
                // **成功は 200 で、本文は空でよい**（RFC 7009 §2.2）。エラーなら JSON の error がある（§2.2.1）
                string body = await res.Content.ReadAsStringAsync();
                if (!res.IsSuccessStatusCode)
                {
                    string error = "";
                    try
                    {
                        JsonElement json = JsonDocument.Parse(body).RootElement;
                        error = json.TryGetProperty("error", out JsonElement e) ? e.GetString() : "";
                    }
                    catch (JsonException)
                    {
                        // JSON でなければ、状態コードだけを出す
                    }
                    return this.Redirect("/Home/Error?message=" + Uri.EscapeDataString("取り消しが断られました（" + (int)res.StatusCode + "）: " + error));
                }
            }

            // 取り消した refresh_token は、わざと残す（remarks）
            auth.Properties.Items.Remove("sprp.refreshed");
            auth.Properties.Items["sprp.revoked"] = "true";
            await this.HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, auth.Principal, auth.Properties);

            return this.Redirect("/Home/Result");
        }

        /// <summary>クライアント認証を、本文に足す（更新・取り消しで共通。サインインと同じ方法）</summary>
        /// <param name="form">本文</param>
        /// <param name="scheme">スキーム</param>
        /// <param name="options">そのスキームの OIDC の設定</param>
        /// <remarks>`oidc-pkjwt` は private_key_jwt（RFC 7523）、ほかは client_secret_post（RFC 6749 §2.3.1）</remarks>
        private void AddClientAuthentication(Dictionary<string, string> form, string scheme, OpenIdConnectOptions options)
        {
            form["client_id"] = options.ClientId;
            if (scheme == Program.OidcPrivateKeyJwtScheme)
            {
                IConfigurationSection section = this.config.GetSection("SpRp:OidcPrivateKeyJwt");
                using (X509Certificate2 cert = X509CertificateLoader.LoadPkcs12FromFile(
                    section["RsaPfxFilePath"], section["RsaPfxPassword"], X509KeyStorageFlags.EphemeralKeySet))
                {
                    form["client_assertion_type"] = OidcConstants.ClientAssertionTypeJwtBearer;
                    form["client_assertion"] = Program.CreateClientAssertion(options.ClientId, options.Authority.TrimEnd('/'), cert);
                }
            }
            else
            {
                form["client_secret"] = options.ClientSecret;
            }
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
