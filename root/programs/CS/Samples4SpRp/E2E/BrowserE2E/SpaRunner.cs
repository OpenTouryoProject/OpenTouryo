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
//* クラス名        ：SpaRunner
//* クラス日本語名  ：Open棟梁 の部品を使わない SPA（SpRp_React2 など）のサインインを、ブラウザで確かめる
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/09  玄人 幸道         新規作成（#762）
//**********************************************************************************

using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;

using Microsoft.Playwright;

namespace BrowserE2E
{
    /// <summary>
    /// SPA（SpRp_React2 など）のサインインを、ブラウザで確かめる（#762。spa のコマンド）。
    /// </summary>
    /// <remarks>
    /// 画面は data-testid の要素で読む（state・signin・renew・signout・claim-sub・claim-email・has-access-token・has-refresh-token・result・error・message）。
    /// 確かめること（ブラウザごと。1 つの文脈で順に）：
    ///   1. 対照：サインインの前は SIGNED_OUT
    ///   2. 正常：サインイン（IdP の画面を通る）→ 戻り先で SIGNED_IN、id_token・UserInfo のクレーム（sub・email）、access_token
    ///   3. 正常：再読み込みしても SIGNED_IN（利用者を sessionStorage に持つ）
    ///   4. 既知の不適合：トークンの更新（refresh_token）を MPAS が断る（公開クライアントにクライアント認証を求める）
    ///   5. 正常：ログアウト（RP-Initiated Logout）→ SIGNED_OUT。もう一度サインインすると、IdP がログインを求める
    ///   6. 対照：認可要求の state を書き換えると（IdP はそのまま返す）、ライブラリが断る
    ///   7. 対照：認可要求の code_challenge を書き換えると、トークン要求が断られる
    /// 標準出力の "RESULT\t..." の行が結果（呼び出し役の Spa2E2E.ps1 が読む）。
    /// </remarks>
    public static class SpaRunner
    {
        private static string App;
        private static string Idp;
        private static string User;
        private static string Password;
        private static string OutputDir;

        /// <summary>spa のコマンド</summary>
        /// <returns>0 = すべて OK、1 = NG あり</returns>
        public static async Task<int> RunAsync(string[] browsers, string app, string idp, string user, string password, string outputDir, bool headed)
        {
            App = app;
            Idp = idp;
            User = user;
            Password = password;
            OutputDir = outputDir;

            bool allOk = true;
            using (IPlaywright pw = await Playwright.CreateAsync())
            {
                foreach (string name in browsers)
                {
                    IBrowserType type = name == "firefox" ? pw.Firefox : pw.Chromium;
                    await using (IBrowser browser = await type.LaunchAsync(new BrowserTypeLaunchOptions { Headless = !headed }))
                    {
                        // ---- 正常の流れ（1〜5）を、1 つの文脈で続けて回す
                        await using (IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions { IgnoreHTTPSErrors = true }))
                        {
                            IPage page = await context.NewPageAsync();
                            allOk &= await CaseAsync(page, name, "対照：サインインの前", () => SignedOutAsync(page));
                            bool signedIn = await CaseAsync(page, name, "サインイン（認可コード ＋ PKCE）", () => SignInAsync(page, true));
                            allOk &= signedIn;
                            if (signedIn)
                            {
                                allOk &= await CaseAsync(page, name, "再読み込み", () => ReloadAsync(page));
                                allOk &= await CaseAsync(page, name, "トークンの更新（refresh_token。既知の不適合）", () => RenewAsync(page));
                                allOk &= await CaseAsync(page, name, "ログアウト（RP-Initiated Logout）", () => SignOutAsync(page));
                            }
                        }

                        // ---- 対照（6・7）は、それぞれ新しい文脈で
                        allOk &= await ControlAsync(browser, name, "対照：認可要求の state を書き換える", "state");
                        allOk &= await ControlAsync(browser, name, "対照：認可要求の code_challenge を書き換える", "code_challenge");
                    }
                }
            }
            return allOk ? 0 : 1;
        }

        #region ケース

        private static async Task<string> SignedOutAsync(IPage page)
        {
            await page.GotoAsync(App + "/");
            string state = await TextAsync(page, "state");
            return state == "SIGNED_OUT" ? "OK" : "サインインの前から " + state;
        }

        private static async Task<string> SignInAsync(IPage page, bool expectIdpLogin)
        {
            await page.GotoAsync(App + "/");
            string problem = await ClickSignInAsync(page);
            if (problem != null) { return problem; }

            problem = await PassIdpAsync(page, expectIdpLogin);
            if (problem != null) { return problem; }

            string state = await TextAsync(page, "state");
            if (state != "SIGNED_IN") { return "戻った後が " + state + "（" + await ErrorAsync(page) + "）"; }

            string sub = await TextAsync(page, "claim-sub");
            string email = await TextAsync(page, "claim-email");
            if (string.IsNullOrEmpty(sub)) { return "クレームに sub が無い"; }
            if (string.IsNullOrEmpty(email)) { return "クレームに email が無い（UserInfo を得ていない）"; }
            if (await TextAsync(page, "has-access-token") != "あり") { return "access_token が無い"; }
            return "OK：sub・email を得た、refresh_token " + await TextAsync(page, "has-refresh-token") + "、scope " + await TextAsync(page, "scope");
        }

        private static async Task<string> ReloadAsync(IPage page)
        {
            await page.ReloadAsync();
            string state = await TextAsync(page, "state");
            return state == "SIGNED_IN" ? "OK：利用者を sessionStorage から読んだ" : "再読み込みの後が " + state;
        }

        private static async Task<string> RenewAsync(IPage page)
        {
            if (await TextAsync(page, "has-refresh-token") != "あり") { return "OK：refresh_token が無いので、更新は確かめていない"; }
            await page.GetByTestId("renew").ClickAsync();
            await page.WaitForSelectorAsync("[data-testid=message], [data-testid=error]", new PageWaitForSelectorOptions { Timeout = 30000 });
            string error = await ErrorAsync(page);
            // **既知の不適合**：MPAS は refresh_token のグラントにクライアント認証を求めるので、秘密を持たない SPA は更新できない
            //   （RFC 6749 6 は、公開クライアントの認証を求めない。MultiPurposeAuthSite#506）。MPAS が受けるようになれば、ここが NG になって気付ける
            if (error == "Invalid credential.") { return "OK：既知の不適合：MPAS が公開クライアントの更新を断る（" + error + "）"; }
            if (error != "") { return "更新できない：" + error; }
            string message = await TextAsync(page, "message");
            return message.Contains("更新しました")
                ? "MPAS が公開クライアントの更新を受けた（既知の不適合が直った。ケースを正常に戻す）"
                : "更新の結果が違う：" + message;
        }

        private static async Task<string> SignOutAsync(IPage page)
        {
            await page.GetByTestId("signout").ClickAsync();
            try
            {
                // IdP の end_session を通って、アプリへ戻る
                await page.WaitForURLAsync(u => u.StartsWith(App) && !u.Contains("/callback"),
                    new PageWaitForURLOptions { Timeout = 30000, WaitUntil = WaitUntilState.Load });
            }
            catch (TimeoutException)
            {
                return "ログアウトの後、アプリへ戻らない（" + page.Url + "）";
            }

            string state = await TextAsync(page, "state");
            if (state != "SIGNED_OUT") { return "ログアウトの後が " + state; }

            // **IdP のセッションも消えたこと**：もう一度サインインすると、IdP がログインを求める
            string again = await SignInAsync(page, true);
            if (!again.StartsWith("OK")) { return "ログアウトの後のサインイン：" + again; }
            return "OK：end_session から戻り SIGNED_OUT。もう一度サインインすると、IdP がログインを求めた";
        }

        /// <summary>対照（書き換えると NG になること）</summary>
        private static Task<bool> ControlAsync(IBrowser browser, string browserName, string caseName, string param)
        {
            return CaseAsync(null, browserName, caseName, async () =>
            {
                await using (IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions { IgnoreHTTPSErrors = true }))
                {
                    IPage page = await context.NewPageAsync();

                    // **IdP へ行く認可要求の値を書き換える**（Playwright のグロブでは ? が 1 文字に当たるので、述語で選ぶ）。
                    //   state：IdP がそのまま返すので、アプリが保存した state と合わない（戻り先は IdP の 302 で着くので、そこでは横取りできない。
                    //          ルートが掛かるのは、リダイレクトの最初の URL だけ）
                    //   code_challenge：code が別の code_challenge に結び付き、トークン要求の code_verifier と合わない
                    await page.RouteAsync(u => u.StartsWith(Idp + "/authorize?"), async route =>
                    {
                        await route.ContinueAsync(new RouteContinueOptions { Url = Tamper(route.Request.Url, param) });
                    });

                    await page.GotoAsync(App + "/");
                    string problem = await ClickSignInAsync(page);
                    if (problem != null) { return problem; }
                    problem = await PassIdpAsync(page, true);
                    if (problem != null) { return problem; }

                    string state = await TextAsync(page, "state");
                    if (state == "SIGNED_IN") { return param + " を書き換えたのに SIGNED_IN になった"; }
                    string error = await ErrorAsync(page);
                    // MPAS は code_verifier の誤りを error_description（Invalid code_verifier.）で返し、ライブラリはそれを理由にする
                    string expect = param == "state" ? "state" : "code_verifier";
                    if (!error.Contains(expect)) { return "NG だが、理由が違う（期待 : " + expect + "。実際 : " + error + "）"; }
                    return "OK：" + param + " を書き換えると NG（" + FirstLine(error) + "）";
                }
            });
        }

        #endregion

        #region 部品

        /// <summary>1 件を回し、結果の行を出す</summary>
        private static async Task<bool> CaseAsync(IPage page, string browserName, string caseName, Func<Task<string>> check)
        {
            string detail;
            try
            {
                detail = await check();
            }
            catch (Exception ex)
            {
                detail = "例外：" + ex.GetType().Name + "：" + FirstLine(ex.Message);
            }

            bool ok = detail.StartsWith("OK");
            if (!ok && page != null)
            {
                string file = Path.Combine(OutputDir, "spa_" + browserName + "_" + Safe(caseName) + ".png");
                try { await page.ScreenshotAsync(new PageScreenshotOptions { Path = file, FullPage = true }); detail += "（画面：" + file + "）"; }
                catch (PlaywrightException) { }
            }

            Console.WriteLine("RESULT\t" + browserName + "\t" + caseName + "\t" + (ok ? "OK" : "NG") + "\t" + (ok ? detail.Substring(2).TrimStart('：') : detail));
            return ok;
        }

        /// <summary>
        /// サインインのボタンを押し、IdP へ移るのを待つ（問題があれば理由、無ければ null）。
        /// **押した直後は、まだアプリの画面にいる**（ライブラリが Discovery を読んでから、認可エンドポイントへ移す）。
        /// </summary>
        private static async Task<string> ClickSignInAsync(IPage page)
        {
            await page.GetByTestId("signin").ClickAsync();
            try
            {
                await page.WaitForURLAsync(u => u.StartsWith(Idp), new PageWaitForURLOptions { Timeout = 15000, WaitUntil = WaitUntilState.Commit });
                return null;
            }
            catch (TimeoutException)
            {
                return "IdP へ移らない（" + await ErrorAsync(page) + "）";
            }
        }

        /// <summary>IdP の画面（ログイン・同意）を通し、アプリへ戻るのを待つ（問題があれば理由、無ければ null）</summary>
        private static async Task<string> PassIdpAsync(IPage page, bool expectIdpLogin)
        {
            bool sawLogin = false;
            for (int i = 0; i < 6; i++)
            {
                if (await LandedAsync(page, 5000)) { break; }
                if (!page.Url.StartsWith(Idp)) { continue; }

                if (await page.Locator("#kc-form-login").CountAsync() > 0)
                {
                    if (sawLogin) { return "IdP のログイン画面から進まない（パスワードの誤りか）"; }
                    sawLogin = true;
                    await page.FillAsync("#username", User);
                    await page.FillAsync("#password", Password);
                    await page.ClickAsync("#kc-login");
                }
                else if (await page.Locator("input[name=\"accept\"]").CountAsync() > 0)
                {
                    await page.ClickAsync("input[name=\"accept\"]");
                }
                else if (await page.Locator("#LoginForm").CountAsync() > 0)
                {
                    // MPAS のログイン画面（サインインのボタンは type="button" で、押すとスクリプトがフォームを送る。#745）
                    if (sawLogin) { return "IdP のログイン画面から進まない（パスワードの誤りか）"; }
                    sawLogin = true;
                    await page.FillAsync("#Email", User);
                    await page.FillAsync("#Password", Password);
                    await page.ClickAsync("#normal_signin");
                }
                else if (await page.Locator("input[name=\"submit.Grant\"]").CountAsync() > 0)
                {
                    await page.ClickAsync("input[name=\"submit.Grant\"]");
                }
            }

            if (!await LandedAsync(page, 15000))
            {
                return "アプリへ戻らない（" + page.Url.Split('?')[0] + "。" + FirstLine(await page.TitleAsync()) + "）";
            }
            if (expectIdpLogin && !sawLogin) { return "IdP のログイン画面が出なかった"; }
            return null;
        }

        /// <summary>アプリの画面に戻り、結果（state か error）が出るのを待つ</summary>
        private static async Task<bool> LandedAsync(IPage page, float timeout)
        {
            try
            {
                await page.WaitForURLAsync(u => u.StartsWith(App), new PageWaitForURLOptions { Timeout = timeout, WaitUntil = WaitUntilState.Load });
                await page.WaitForSelectorAsync("[data-testid=state], [data-testid=error]", new PageWaitForSelectorOptions { Timeout = timeout });
                // 戻り先の処理（signinRedirectCallback）が終わり、/ に移るまで待つ
                //   失敗したときは /callback に留まり、理由（error）を出す
                if (page.Url.Contains("/callback") && await page.GetByTestId("error").CountAsync() == 0)
                {
                    await page.WaitForURLAsync(u => !u.Contains("/callback"), new PageWaitForURLOptions { Timeout = timeout });
                }
                return true;
            }
            catch (TimeoutException)
            {
                return false;
            }
        }

        private static async Task<string> TextAsync(IPage page, string testId)
        {
            ILocator l = page.GetByTestId(testId);
            if (await l.CountAsync() == 0) { return ""; }
            return (await l.First.InnerTextAsync()).Trim();
        }

        private static async Task<string> ErrorAsync(IPage page)
        {
            return await TextAsync(page, "error");
        }

        /// <summary>URL のクエリの値の、1 文字目を変える（長さと文字種は変えない）</summary>
        private static string Tamper(string url, string name)
        {
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(url, "([?&]" + name + "=)([^&#])");
            if (!m.Success) { return url; }
            string c = m.Groups[2].Value == "A" ? "B" : "A";
            return url.Substring(0, m.Groups[2].Index) + c + url.Substring(m.Groups[2].Index + 1);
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

        #endregion
    }
}
