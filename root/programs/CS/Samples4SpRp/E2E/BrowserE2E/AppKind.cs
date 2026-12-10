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
//* クラス名        ：AppKind
//* クラス日本語名  ：サンプルの種類（MVC・WebForms）ごとの、画面の違い
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/03  玄人 幸道         新規作成（#743。net48 の MVC_Sample・WebForms_Sample を足した）
//*  2026/12/07  玄人 幸道         フォルダを Sample4SpRp から Samples4SpRp に改名したのに合わせた（#750）
//**********************************************************************************

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

using Microsoft.Playwright;

namespace BrowserE2E
{
    /// <summary>
    /// サンプルの種類（MVC・WebForms）ごとの、画面の違い（#743）。
    /// </summary>
    /// <remarks>
    /// 画面の URL・ボタン・戻りの口は、ExternalLoginE2E.ps1 と同じ（Samples4SpRp/README.md 2.1）。
    /// </remarks>
    public abstract class AppKind
    {
        /// <summary>種類の名前（--kind の値）</summary>
        public abstract string Name { get; }

        /// <summary>ログインの画面（外部ログインのボタンがある）</summary>
        public abstract string LoginPath { get; }

        /// <summary>認証が要る画面（対照と、戻りの後の「次の画面」）</summary>
        public abstract string ProtectedPath { get; }

        /// <summary>戻りの口（ここに留まっているうちは、まだ戻りの途中）</summary>
        public abstract string[] ReturnPaths { get; }

        /// <summary>外部ログインのボタン（OIDC）</summary>
        public abstract string OidcButton { get; }

        /// <summary>外部ログインのボタン（SAML2）</summary>
        public abstract string Saml2Button { get; }

        /// <summary>ログイン済みに見えるか（問題があれば理由、無ければ null）</summary>
        public abstract Task<string> CheckSignedInAsync(IPage page, string path);

        /// <summary>その画面の要求の、アクセス ログの行の、利用者の欄より後ろの頭（例 "----->,Crud1,Index(OnActionExecuting)"）</summary>
        public abstract string LogMarker(string path);

        /// <summary>戻りの口か</summary>
        public bool IsReturnPath(string path)
        {
            return this.ReturnPaths.Any(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>--kind の値から作る（知らない値なら null）</summary>
        public static AppKind Create(string name)
        {
            switch (name)
            {
                case "mvc": return new MvcKind();
                case "webforms": return new WebFormsKind();
                default: return null;
            }
        }
    }

    /// <summary>MVC_Sample（net48・net10.0）</summary>
    public class MvcKind : AppKind
    {
        public override string Name => "mvc";
        public override string LoginPath => "/Home/Login";
        public override string ProtectedPath => "/Crud1/Index";
        public override string[] ReturnPaths => new[] { "/Home/OAuth2AuthorizationCodeGrantClient", "/Home/Saml2AssertionConsumerService" };
        public override string OidcButton => "input[name=\"external\"]";
        public override string Saml2Button => "input[name=\"saml2\"]";

        public override async Task<string> CheckSignedInAsync(IPage page, string path)
        {
            if (path.StartsWith(this.LoginPath, StringComparison.OrdinalIgnoreCase)) { return "ログイン画面へ戻された（未ログイン）"; }

            // _Layout.cshtml は、認証済みのときだけ Sign-out のボタンを出す
            ILocator signOut = page.Locator("#header-button button", new PageLocatorOptions { HasTextString = "Sign-out" });
            if (await signOut.CountAsync() == 0) { return "Sign-out のボタンが出ない（未ログインに見える）"; }

            // ヘッダは、未認証なら "anonymous"（BaseViewModel.UserName。認証済みなら認証の Cookie の Name＝識別子）
            string header = (await page.Locator("#header-title span").First.InnerTextAsync()).Trim();
            if (header.Contains("\"anonymous\"")) { return "ヘッダが未認証（" + header + "）"; }

            return null;
        }

        public override string LogMarker(string path)
        {
            // 既定のルート：/ は Home,Index
            string[] s = path.Trim('/').Split('/');
            string c = s.Length > 0 && s[0] != "" ? s[0] : "Home";
            string a = s.Length > 1 && s[1] != "" ? s[1] : "Index";
            return "----->," + c + "," + a + "(OnActionExecuting)";
        }
    }

    /// <summary>WebForms_Sample（net48）</summary>
    public class WebFormsKind : AppKind
    {
        public override string Name => "webforms";
        public override string LoginPath => "/Aspx/start/login.aspx";
        public override string ProtectedPath => "/Aspx/start/menu.aspx";
        public override string[] ReturnPaths => new[] { "/Aspx/OAuth2/OAuth2AuthorizationCodeGrantClient.aspx", "/Aspx/Saml2/Saml2AssertionConsumerService.aspx" };

        // マスタ ページ配下のため、name に ctl00$ContentPlaceHolder_A$ が付く
        public override string OidcButton => "input[name$=\"$btnButton2\"]";
        public override string Saml2Button => "input[name$=\"$btnButton3\"]";

        public override Task<string> CheckSignedInAsync(IPage page, string path)
        {
            // **Forms 認証は、未認証ならログインの画面（loginUrl）へ戻す**（Web.config の forms）
            if (path.EndsWith("/login.aspx", StringComparison.OrdinalIgnoreCase)) { return Task.FromResult("ログイン画面へ戻された（未ログイン）"); }
            return Task.FromResult<string>(null);
        }

        public override string LogMarker(string path)
        {
            // 画面の初期表示の行：<利用者>,<IP>,init,<画面のファイル名（拡張子なし）>
            return "init," + Path.GetFileNameWithoutExtension(path);
        }
    }
}
