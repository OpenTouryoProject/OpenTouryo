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
//* クラス名        ：Saml2Controller
//* クラス日本語名  ：SpRp サンプル（MVC2）の SAML2 の SP（ITfoxtec.Identity.Saml2）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/09  玄人 幸道         新規作成（#762）
//**********************************************************************************

using System;
using System.Security.Claims;
using System.Threading.Tasks;

using ITfoxtec.Identity.Saml2;
using ITfoxtec.Identity.Saml2.MvcCore;
using ITfoxtec.Identity.Saml2.Schemas;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

using SpRp_MVC2.Saml2;

namespace SpRp_MVC2.Controllers
{
    /// <summary>SAML2 の SP</summary>
    /// <remarks>
    /// **SP 起点**：AuthnRequest を HTTP-Redirect Binding で送り（署名は SigAlg・Signature のクエリ）、応答を HTTP-POST Binding で受ける。
    /// **応答の検証（署名・Issuer・Audience・有効期限・Destination）は、ライブラリ（Saml2PostBinding.Unbind）が行う。**
    /// **InResponseTo（どの要求への応答か）は、ここで確かめる**：要求の ID を Cookie に控え、応答の InResponseTo と照合する（SAML Profiles 4.1.4.3）。
    /// </remarks>
    public class Saml2Controller : Controller
    {
        /// <summary>要求の ID を控える Cookie の名前</summary>
        private const string RequestIdCookie = "SpRp_MVC2.Saml2RequestId";

        /// <summary>SAML2 でサインインしたことを示すスキーム名（Cookie に控える）</summary>
        public const string Saml2Scheme = "saml2";

        private readonly Saml2Settings _settings;

        /// <summary>コンストラクタ</summary>
        /// <param name="settings">SAML2 の構成</param>
        public Saml2Controller(Saml2Settings settings)
        {
            this._settings = settings;
        }

        /// <summary>サインインを始める（AuthnRequest を IdP へ）</summary>
        /// <param name="signed">AuthnRequest に署名するか（既定は true）</param>
        /// <param name="nameIdPolicy">AuthnRequest に NameIDPolicy を付けるか（既定は true。下記の回避）</param>
        /// <returns>IActionResult</returns>
        /// <remarks>
        /// **NameIDPolicy を付けるのは、MPAS（Open棟梁 の部品）の不適合の回避である**（#762 で見つけた）。
        ///   SAML 2.0 Core 3.4.1 では NameIDPolicy は任意（[Optional]）で、ITfoxtec の既定の要求には無い。
        ///   Open棟梁 の SAML2Bindings.VerifyByXPath が NameIDPolicy を必須として扱うので、無い要求は署名が正しくても断られる。
        ///   **nameIdPolicy=false で、付けない要求も送れる**（不適合を再現する。README の 4.3 節）。
        /// </remarks>
        public async Task<IActionResult> Login(bool signed = true, bool nameIdPolicy = true)
        {
            Saml2Configuration config = await this._settings.CreateAsync(signed);
            Saml2AuthnRequest request = new Saml2AuthnRequest(config)
            {
                AssertionConsumerServiceUrl = new Uri(this.Request.Scheme + "://" + this.Request.Host + "/Saml2/Acs"),
            };
            if (nameIdPolicy)
            {
                request.NameIdPolicy = new NameIdPolicy { AllowCreate = true, Format = NameIdentifierFormats.Unspecified.OriginalString };
            }

            // 要求の ID を控える（応答の InResponseTo と照合する）。**IdP からの POST で戻るので、SameSite=None**
            this.Response.Cookies.Append(RequestIdCookie, request.IdAsString, new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.None,
                Path = "/Saml2",
                MaxAge = TimeSpan.FromMinutes(10),
            });

            return new Saml2RedirectBinding().Bind(request).ToActionResult();
        }

        /// <summary>応答を受ける（Assertion Consumer Service。HTTP-POST Binding）</summary>
        /// <returns>IActionResult</returns>
        [HttpPost]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> Acs()
        {
            try
            {
                Saml2Configuration config = await this._settings.CreateAsync(false);
                Saml2PostBinding binding = new Saml2PostBinding();
                Saml2AuthnResponse response = new Saml2AuthnResponse(config);

                // 状態（Status）を先に読む。成功でなければ、署名の検証まで進まない
                binding.ReadSamlResponse(this.Request.ToGenericHttpRequest(), response);
                if (response.Status != Saml2StatusCodes.Success)
                {
                    return this.Fail("IdP が成功以外を返しました : " + response.Status);
                }

                // 署名・Issuer・Audience・有効期限・Destination の検証（ライブラリ）
                binding.Unbind(this.Request.ToGenericHttpRequest(), response);

                // InResponseTo の照合（ここ）
                string expected = this.Request.Cookies[RequestIdCookie];
                this.Response.Cookies.Delete(RequestIdCookie, new CookieOptions { Path = "/Saml2", Secure = true, SameSite = SameSiteMode.None });
                string actual = response.InResponseToAsString;
                if (string.IsNullOrEmpty(expected) || expected != actual)
                {
                    return this.Fail("InResponseTo が要求の ID と一致しません（要求 : " + (expected ?? "(none)") + "、応答 : " + (actual ?? "(none)") + "）");
                }

                AuthenticationProperties props = new AuthenticationProperties();
                props.Items[Program.SchemeItemKey] = Saml2Scheme;
                await this.HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
                    new ClaimsPrincipal(response.ClaimsIdentity), props);

                return this.Redirect("/Home/Result");
            }
            catch (Exception ex)
            {
                return this.Fail(ex.GetBaseException().Message);
            }
        }

        /// <summary>失敗の画面へ</summary>
        private IActionResult Fail(string message)
        {
            return this.Redirect("/Home/Error?message=" + Uri.EscapeDataString(message));
        }
    }
}
