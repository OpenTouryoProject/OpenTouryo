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
//* クラス名        ：Program
//* クラス日本語名  ：外部ログインの戻りを、ヘッドレス ブラウザで確かめる E2E の本体
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/03  玄人 幸道         新規作成（#743）
//*  2026/12/03  玄人 幸道         net48 の MVC_Sample・WebForms_Sample を足した（--kind。画面の違いは AppKind。#743）
//*  2026/12/04  玄人 幸道         MPAS のスタブの画面（ログイン・同意）を操作するようにした（#745）
//*  2026/12/09  玄人 幸道         SPA（Open棟梁 の部品を使わない SpRp_React2 など）を確かめる spa のコマンドを足した（SpaRunner。#762）
//*  2026/12/09  玄人 幸道         spa のコマンドに --kind（react2・blazor2）を足した（SpRp_Blazor2。#762）
//*  2026/12/09  玄人 幸道         spa のコマンドに --authorize・--token・--idp-kind を足した（Keycloak。#762）
//*  2026/12/10  玄人 幸道         spa の --kind に react・blazor（Open棟梁 の形の SPA。SpRp_React・SpRp_Blazor）を足した（#752）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using Microsoft.Playwright;

namespace BrowserE2E
{
    /// <summary>
    /// 外部ログイン（OIDC・SAML2）の戻りの直後の画面を、ヘッドレス ブラウザで確かめる（#743）。
    /// </summary>
    /// <remarks>
    /// **HttpClient の E2E（ExternalLoginE2E.ps1）は、Cookie の SameSite を見ない。** どの Cookie を送るかはブラウザが決めるので、ここで見る。
    /// **IdP が別のサイトにある形で回す**（アプリを 127.0.0.1、IdP を localhost で開く。SameSite の「サイト」はポートを含まない）。
    /// IdP は Keycloak か MPAS のスタブ。**どちらの画面かは、画面の要素で見分ける**（--idp は、IdP の画面にいるかの判定にだけ使う。#745）。
    /// 確かめること（1 件あたり。画面の違いは AppKind）：
    ///   1. 対照：ログインの前は、認証が要る画面でログイン済みに見えない
    ///   2. 外部ログインのボタンから IdP を通って戻った**直後の画面で**、ログイン済みに見える（認証の Cookie が届いている。#741）。
    ///      MVC は Sign-out のボタンが出ること、WebForms はログインの画面へ戻されないこと
    ///   3. 次の画面（認証が要る画面）でも同じ
    ///   4. 2・3 の画面の要求で、アクセス ログ（--access-log）の利用者の欄が email である（セッションの表示名が残っている。#741）。
    ///      表示名はセッションの MyUserInfo にあり、画面には出ない（MVC のヘッダは認証の Cookie の Name＝識別子）
    /// アプリの起動・停止と、結果の表は、呼び出し役の BrowserLoginE2E.ps1 が受け持つ。
    /// 標準出力の "RESULT\t..." の行が結果（.ps1 が読む）。終了コード：0 = すべて OK、1 = NG あり、2 = 引数の誤り。
    /// </remarks>
    public static class Program
    {
        private static AppKind Kind;
        private static string App;
        private static string Idp;
        private static string User;
        private static string Password;
        private static string OutputDir;
        private static string AccessLog;

        /// <summary>入口</summary>
        /// <param name="args">
        /// install [--browser chromium|firefox|all]
        /// run --app URL --idp URL --user USER --password PWD [--kind mvc|webforms] [--browser chromium|firefox|all] [--flow OIDC|SAML2|All] [--out DIR] [--access-log FILE] [--headed]
        /// spa --app URL --idp URL --user USER --password PWD [--kind react2|blazor2|react|blazor] [--authorize URL] [--token URL] [--idp-kind stub|kck] [--browser chromium|firefox|all] [--out DIR] [--headed]（#762。SpaRunner）
        /// </param>
        public static async Task<int> Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);

            if (args.Length == 0) { return Usage(); }
            Dictionary<string, string> opt = ParseOptions(args.Skip(1).ToArray());
            string[] browsers = GetBrowsers(Get(opt, "browser", "chromium"));
            if (browsers == null) { return Usage(); }

            if (args[0] == "install")
            {
                // **ブラウザ本体を取得する**（%LOCALAPPDATA%\ms-playwright。在れば何もしない）。playwright.ps1 は使わない（PowerShell 7 が要る）
                return Microsoft.Playwright.Program.Main(new[] { "install" }.Concat(browsers).ToArray());
            }

            if (args[0] == "spa")
            {
                // **SPA（SpRp_React2 など。Open棟梁 の部品を使わない）のサインイン**（#762。SpaRunner。呼び出し役は ..\Spa2E2E.ps1）
                string spaApp = Get(opt, "app", "").TrimEnd('/');
                string spaIdp = Get(opt, "idp", "").TrimEnd('/');
                string spaUser = Get(opt, "user", "");
                string spaPassword = Get(opt, "password", "");
                if (spaApp == "" || spaIdp == "" || spaUser == "" || spaPassword == "") { return Usage(); }
                string spaKind = Get(opt, "kind", "react2");
                if (SpaRunner.GetTransient(spaKind) == null) { return Usage(); }
                string spaOut = Get(opt, "out", Path.GetTempPath());
                Directory.CreateDirectory(spaOut);
                // IdP の認可・トークンの口（既定は MPAS の形。Keycloak は呼び出し役が渡す）
                string spaAuthorize = Get(opt, "authorize", spaIdp + "/authorize");
                string spaToken = Get(opt, "token", spaIdp + "/token");
                bool spaKck = Get(opt, "idp-kind", "stub") == "kck";
                return await SpaRunner.RunAsync(browsers, spaKind, spaApp, spaIdp, spaAuthorize, spaToken, spaKck,
                    spaUser, spaPassword, spaOut, opt.ContainsKey("headed"));
            }

            if (args[0] != "run") { return Usage(); }

            Kind = AppKind.Create(Get(opt, "kind", "mvc"));
            App = Get(opt, "app", "").TrimEnd('/');
            Idp = Get(opt, "idp", "").TrimEnd('/');
            User = Get(opt, "user", "");
            Password = Get(opt, "password", "");
            OutputDir = Get(opt, "out", Path.GetTempPath());
            AccessLog = Get(opt, "access-log", "");
            string flow = Get(opt, "flow", "All");
            bool headed = opt.ContainsKey("headed");

            if (Kind == null || App == "" || Idp == "" || User == "" || Password == "") { return Usage(); }
            if (flow != "OIDC" && flow != "SAML2" && flow != "All") { return Usage(); }
            Directory.CreateDirectory(OutputDir);

            bool allOk = true;
            using (IPlaywright pw = await Playwright.CreateAsync())
            {
                foreach (string name in browsers)
                {
                    IBrowserType type = name == "firefox" ? pw.Firefox : pw.Chromium;
                    await using (IBrowser browser = await type.LaunchAsync(new BrowserTypeLaunchOptions { Headless = !headed }))
                    {
                        if (flow != "SAML2")
                        {
                            // **OIDC は、初回（IdP でパスワードを入れる）と、IdP にログイン済み（素通りして戻る）を、同じブラウザの文脈で続けて回す**
                            await using (IBrowserContext context = await NewContextAsync(browser))
                            {
                                IPage page = await context.NewPageAsync();
                                allOk &= await RunCaseAsync(page, name, "OIDC（初回）", Kind.OidcButton, true);

                                // **アプリの Cookie だけを捨てる**（アプリはログアウトし、IdP はログイン済みのまま）
                                await context.ClearCookiesAsync(new BrowserContextClearCookiesOptions { Domain = new Uri(App).Host });
                                allOk &= await RunCaseAsync(page, name, "OIDC（IdP にログイン済み）", Kind.OidcButton, false);
                            }
                        }

                        if (flow != "OIDC")
                        {
                            await using (IBrowserContext context = await NewContextAsync(browser))
                            {
                                IPage page = await context.NewPageAsync();
                                allOk &= await RunCaseAsync(page, name, "SAML2（HTTP-POST Binding）", Kind.Saml2Button, true);
                            }
                        }
                    }
                }
            }

            return allOk ? 0 : 1;
        }

        /// <summary>ブラウザの文脈（Cookie の入れ物）を作る</summary>
        private static Task<IBrowserContext> NewContextAsync(IBrowser browser)
        {
            // **証明書の誤りは受ける**（開発用の証明書は localhost 用で、127.0.0.1 では名前が合わない。Cookie の扱いには関わらない）
            return browser.NewContextAsync(new BrowserNewContextOptions { IgnoreHTTPSErrors = true });
        }

        /// <summary>1 件を回し、結果の行を出す</summary>
        /// <param name="page">ページ</param>
        /// <param name="browserName">ブラウザの名前</param>
        /// <param name="caseName">ケースの名前</param>
        /// <param name="button">外部ログインのボタン（セレクタ）</param>
        /// <param name="expectIdpLogin">IdP のログイン画面が出るはずか（出なければ、IdP にログイン済み）</param>
        /// <returns>OK なら true</returns>
        private static async Task<bool> RunCaseAsync(IPage page, string browserName, string caseName, string button, bool expectIdpLogin)
        {
            string detail;
            try
            {
                detail = await CheckAsync(page, button, expectIdpLogin);
            }
            catch (Exception ex)
            {
                detail = "例外：" + ex.GetType().Name + "：" + FirstLine(ex.Message);
            }

            bool ok = detail.StartsWith("OK");
            if (!ok)
            {
                // 見返せるように、NG の画面を残す
                string file = Path.Combine(OutputDir, "browser_" + Kind.Name + "_" + browserName + "_" + Safe(caseName) + ".png");
                try { await page.ScreenshotAsync(new PageScreenshotOptions { Path = file, FullPage = true }); detail += "（画面：" + file + "）"; }
                catch (PlaywrightException) { }
            }

            Console.WriteLine("RESULT\t" + browserName + "\t" + caseName + "\t" + (ok ? "OK" : "NG") + "\t" + (ok ? detail.Substring(2).TrimStart('：') : detail));
            return ok;
        }

        /// <summary>1 件を確かめる</summary>
        /// <returns>"OK" か "OK：補足"、NG なら理由</returns>
        private static async Task<string> CheckAsync(IPage page, string button, bool expectIdpLogin)
        {
            // アクセス ログの、このケースで書かれた分だけを読むための位置
            long logStart = LogLength();

            // 0. **対照：ログインの前は、認証が要る画面でログイン済みに見えない**（見えるなら、この E2E は何も確かめていない）
            await page.GotoAsync(App + Kind.ProtectedPath);
            if (await Kind.CheckSignedInAsync(page, PathOf(page.Url)) == null) { return "ログインの前からログイン済みに見える（" + PathOf(page.Url) + "）"; }

            // 1. 外部ログインのボタン → IdP へ
            await page.GotoAsync(App + Kind.LoginPath);
            ILocator btn = page.Locator(button);
            if (await btn.CountAsync() == 0) { return "ログイン画面に外部ログインのボタン（" + button + "）が無い"; }
            await btn.ClickAsync();

            // 2. IdP の画面（ログイン・同意）を通し、アプリへ戻るのを待つ（SAML2 の自動送信のフォームと、#741 の中継のページは、ブラウザが進める）
            bool sawLogin = false;
            for (int i = 0; i < 5; i++)
            {
                if (await WaitLandedAsync(page, 5000)) { break; }

                if (page.Url.StartsWith(Idp))
                {
                    if (await page.Locator("#kc-form-login").CountAsync() > 0)
                    {
                        // Keycloak のログイン画面
                        if (sawLogin) { return "IdP のログイン画面から進まない（パスワードの誤りか）"; }
                        sawLogin = true;
                        await page.FillAsync("#username", User);
                        await page.FillAsync("#password", Password);
                        await page.ClickAsync("#kc-login");
                    }
                    else if (await page.Locator("input[name=\"accept\"]").CountAsync() > 0)
                    {
                        // Keycloak の同意画面
                        await page.ClickAsync("input[name=\"accept\"]");
                    }
                    else if (await page.Locator("#LoginForm").CountAsync() > 0)
                    {
                        // **MPAS のログイン画面**（#745）。**サインインのボタンは type="button" で、押すとスクリプトがフォームを送る**
                        if (sawLogin) { return "IdP のログイン画面から進まない（パスワードの誤りか）"; }
                        sawLogin = true;
                        await page.FillAsync("#Email", User);
                        await page.FillAsync("#Password", Password);
                        await page.ClickAsync("#normal_signin");
                    }
                    else if (await page.Locator("input[name=\"submit.Grant\"]").CountAsync() > 0)
                    {
                        // **MPAS の同意画面**（#745。同意を覚えていれば出ない）
                        await page.ClickAsync("input[name=\"submit.Grant\"]");
                    }
                }
            }

            if (!await WaitLandedAsync(page, 10000))
            {
                return "アプリへ戻らない（" + Host(page.Url) + PathOf(page.Url) + "。" + FirstLine(await page.TitleAsync()) + "）";
            }

            string note = "";
            if (expectIdpLogin && !sawLogin) { note = "IdP のログイン画面が出なかった"; }
            if (!expectIdpLogin && sawLogin) { note = "IdP がログインを求めた（ログイン済みの形になっていない）"; }

            // 3. **戻りの直後の画面で、ログイン済み**（#741：Strict の Cookie が送られないと、ここが未ログインに見える）
            string landed = PathOf(page.Url);
            string problem = await Kind.CheckSignedInAsync(page, landed);
            if (problem != null) { return "戻りの直後（" + landed + "）：" + problem; }

            // 4. **次の画面でも同じ**（アクセス ログは、ここで読む範囲を区切る。WebForms は、戻りの直後も次の画面も menu.aspx）
            long logMid = LogLength();
            await page.GotoAsync(App + Kind.ProtectedPath);
            string next = PathOf(page.Url);
            problem = await Kind.CheckSignedInAsync(page, next);
            if (problem != null) { return "次の画面（" + next + "）：" + problem; }

            // 5. **表示名（email）は、セッションの MyUserInfo にある**ので、アクセス ログの利用者の欄で見る
            //    （#741：戻りの口で作ったセッションが置き換わると、表示名が識別子になる）
            if (AccessLog == "") { return "OK：戻りの直後 " + landed + "。表示名は見ていない（--access-log が無い）" + (note == "" ? "" : "。" + note); }
            problem = CheckAccessLogUser(logStart, logMid, Kind.LogMarker(landed), "戻りの直後（" + landed + "）");
            if (problem == null) { problem = CheckAccessLogUser(logMid, long.MaxValue, Kind.LogMarker(next), "次の画面（" + next + "）"); }
            if (problem != null) { return problem; }

            return "OK：戻りの直後 " + landed + "。表示名 " + User + (note == "" ? "" : "。" + note);
        }

        /// <summary>アプリの画面（戻りの口でない）に着いて、読み込みが済むのを待つ</summary>
        private static async Task<bool> WaitLandedAsync(IPage page, float timeout)
        {
            try
            {
                await page.WaitForURLAsync(u => u.StartsWith(App) && !Kind.IsReturnPath(PathOf(u)),
                    new PageWaitForURLOptions { Timeout = timeout, WaitUntil = WaitUntilState.Load });
                return true;
            }
            catch (TimeoutException)
            {
                return false;
            }
        }

        /// <summary>アクセス ログの今の長さ（無ければ 0）</summary>
        private static long LogLength()
        {
            if (AccessLog == "" || !File.Exists(AccessLog)) { return 0; }
            return new FileInfo(AccessLog).Length;
        }

        /// <summary>
        /// このケースで書かれたアクセス ログのうち、その画面の最後の要求の行の利用者の欄が、利用者（email）か
        /// （問題があれば理由、無ければ null）
        /// </summary>
        /// <param name="start">読み始める位置（ログの長さ）</param>
        /// <param name="end">読み終える位置（ログの長さ。long.MaxValue なら終わりまで）</param>
        /// <param name="marker">利用者の欄より後ろの頭（AppKind.LogMarker）</param>
        /// <param name="where">理由に付ける場所</param>
        private static string CheckAccessLogUser(long start, long end, string marker, string where)
        {
            string text;
            // アプリが書き込み中なので、共有で開く
            using (FileStream fs = new FileStream(AccessLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (fs.Length < start) { start = 0; end = long.MaxValue; }   // 日付で別のファイルに替わった
                long length = Math.Min(end, fs.Length) - start;
                byte[] buf = new byte[Math.Max(0, length)];
                fs.Seek(start, SeekOrigin.Begin);
                int read = 0;
                while (read < buf.Length) { int n = fs.Read(buf, read, buf.Length - read); if (n <= 0) { break; } read += n; }
                text = Encoding.UTF8.GetString(buf, 0, read);
            }

            // [日時],[レベル],[スレッド],<空>,<利用者>,<IP>,<残り（MVC は ----->,<コントローラ>,<アクション>(OnActionExecuting)、WebForms は init,<画面>）>
            string user = null;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text,
                @"^\[[^\]]*\],\[[^\]]*\],\[[^\]]*\],[^,]*,(?<user>[^,]*),[^,]*,(?<rest>.*)$",
                System.Text.RegularExpressions.RegexOptions.Multiline))
            {
                if (m.Groups["rest"].Value.StartsWith(marker, StringComparison.OrdinalIgnoreCase)) { user = m.Groups["user"].Value; }
            }

            if (user == null) { return where + "：アクセス ログに " + marker + " の行が無い（" + AccessLog + "）"; }
            if (user != User) { return where + "：アクセス ログの利用者が " + User + " でない（" + user + "。セッションの表示名が失われた）"; }
            return null;
        }

        #region 小物

        private static string PathOf(string url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out Uri u) ? u.AbsolutePath : url;
        }

        private static string Host(string url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out Uri u) ? u.Authority : "";
        }

        private static string FirstLine(string s)
        {
            if (string.IsNullOrEmpty(s)) { return ""; }
            string line = s.Split('\n')[0].Trim();
            return line.Length > 200 ? line.Substring(0, 200) + "…" : line;
        }

        private static string Safe(string s)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in s) { sb.Append(char.IsLetterOrDigit(c) && c < 128 ? c : '_'); }
            return sb.ToString();
        }

        private static string[] GetBrowsers(string value)
        {
            switch (value)
            {
                case "chromium": return new[] { "chromium" };
                case "firefox": return new[] { "firefox" };
                case "all": return new[] { "chromium", "firefox" };
                default: return null;
            }
        }

        private static Dictionary<string, string> ParseOptions(string[] args)
        {
            Dictionary<string, string> opt = new Dictionary<string, string>();
            for (int i = 0; i < args.Length; i++)
            {
                if (!args[i].StartsWith("--")) { continue; }
                string key = args[i].Substring(2);
                bool hasValue = i + 1 < args.Length && !args[i + 1].StartsWith("--");
                opt[key] = hasValue ? args[++i] : "";
            }
            return opt;
        }

        private static string Get(Dictionary<string, string> opt, string key, string defaultValue)
        {
            return opt.TryGetValue(key, out string v) ? v : defaultValue;
        }

        private static int Usage()
        {
            Console.Error.WriteLine("使い方：");
            Console.Error.WriteLine("  BrowserE2E install [--browser chromium|firefox|all]");
            Console.Error.WriteLine("  BrowserE2E run --app URL --idp URL --user USER --password PWD [--kind mvc|webforms] [--browser chromium|firefox|all] [--flow OIDC|SAML2|All] [--out DIR] [--access-log FILE] [--headed]");
            Console.Error.WriteLine("  BrowserE2E spa --app URL --idp URL --user USER --password PWD [--kind react2|blazor2|react|blazor] [--authorize URL] [--token URL] [--idp-kind stub|kck] [--browser chromium|firefox|all] [--out DIR] [--headed]");
            return 2;
        }

        #endregion
    }
}
