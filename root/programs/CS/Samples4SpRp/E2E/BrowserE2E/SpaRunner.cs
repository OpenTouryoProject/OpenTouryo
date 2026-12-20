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
//*  2026/12/09  玄人 幸道         SpRp_Blazor2 を足した（--kind。途中の口を種類ごとに持つ。#762）
//*  2026/12/09  玄人 幸道         ログアウトの待ちを、IdP へ出てから戻りを待つ形にした（押した直後のアプリの URL を戻りと取り違えない。#762）
//*  2026/12/09  玄人 幸道         Keycloak を IdP にできるようにした（--authorize・--token・--idp-kind。#762）
//*  2026/12/10  玄人 幸道         トークンの更新を、スタブでも更新できて正常にした（MultiPurposeAuthSite#506 が直った。#762）
//*  2026/12/10  玄人 幸道         Open棟梁 の形の SPA（SpRp_React・SpRp_Blazor。--kind react・blazor）を足した。
//*                                Hybrid のサインイン、リソース サーバを Bearer で呼ぶ、アプリだけのサインアウトを見る（#752）
//*  2026/12/10  玄人 幸道         Open棟梁 の形の SPA の、トークンの更新と、更新した access_token での呼び出しを足した。
//*                                リソース サーバの応答は、画面ではなくブラウザが受けた応答で読む（#752）
//*  2026/12/10  玄人 幸道         Bearer の結果に access_token の kid を出す（鍵の入れ替えの E2E。#752）
//*  2026/12/20  玄人 幸道         Open棟梁 の部品を使わない SPA にも、リソース サーバの呼び出し（トークン無しの対照・Bearer・更新の後）を足した。
//*                                更新のボタンが無い SPA（SpRp_Blazor2）は、更新のケースを回さない（OK と数えない。#843）
//*  2026/12/20  玄人 幸道         Open棟梁 の形の SPA に、ログアウト（RP-Initiated Logout）のケースを足した（#843）
//**********************************************************************************

using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;

using Microsoft.Playwright;

namespace BrowserE2E
{
    /// <summary>
    /// SPA（SpRp_React2・SpRp_Blazor2）のサインインを、ブラウザで確かめる（#762。spa のコマンド。種類の違いは途中の口だけ）。
    /// </summary>
    /// <remarks>
    /// 画面は data-testid の要素で読む（state・signin・renew・signout・claim-sub・claim-email・has-access-token・has-refresh-token・result・error・message）。
    /// 確かめること（ブラウザごと。1 つの文脈で順に）：
    ///   1. 対照：サインインの前は SIGNED_OUT。トークン無しでリソース サーバを呼ぶと「未認証」（#843）
    ///   2. 正常：サインイン（IdP の画面を通る）→ 戻り先で SIGNED_IN、id_token・UserInfo のクレーム（sub・email）、access_token
    ///   3. 正常：再読み込みしても SIGNED_IN（利用者を sessionStorage に持つ）
    ///   3'. 正常：リソース サーバを Bearer で呼ぶと、UserName が sub（下の Open棟梁 の形の 4 と同じ。#843）
    ///   4. 正常：トークンの更新（refresh_token。公開クライアントの更新は認証を求めない。RFC 6749 6）→ access_token が入れ替わる。更新した access_token で 3' と同じ。
    ///      **更新のボタンが無い SPA（SpRp_Blazor2）は、このケースを回さない**（確かめていないものを OK と数えない。#843）
    ///   5. 正常：ログアウト（RP-Initiated Logout）→ SIGNED_OUT。もう一度サインインすると、IdP がログインを求める
    ///   6. 対照：認可要求の state を書き換えると（IdP はそのまま返す）、ライブラリが断る
    ///   7. 対照：認可要求の code_challenge を書き換えると、トークン要求が断られる
    /// 標準出力の "RESULT\t..." の行が結果（呼び出し役の Spa2E2E.ps1 が読む）。
    ///
    /// **Open棟梁 の形の SPA（SpRp_React・SpRp_Blazor。サンプルの中の部品 src/touryo・Touryo/。#752）は、確かめることが違う**（RunTouryoAsync）：
    ///   1. 対照：サインインの前は SIGNED_OUT。トークン無しでリソース サーバを呼ぶと「未認証」
    ///   2. 正常：サインイン（認可コード ＋ PKCE）→ SIGNED_IN、sub・email、access_token
    ///   3. 正常：再読み込みしても SIGNED_IN
    ///   4. 正常：リソース サーバ（ASPNETWebService の api/json/claims）を Bearer で呼ぶと、UserName が sub
    ///      （送った Bearer の指紋（SHA-256 の先頭 8 桁）が、画面の access_token の指紋と同じこと）
    ///   4'. 正常：トークンの更新（refresh_token。秘密を持たないクライアント）→ access_token が入れ替わる。更新した access_token で 4 と同じ
    ///   5. 正常：サインアウト（**アプリの状態を消すだけ**。IdP のセッションは残る）→ SIGNED_OUT。再読み込みしても SIGNED_OUT
    ///   6. 正常：サインイン（Hybrid : code id_token）→ SIGNED_IN（IdP のセッションが残るので、ログインは求められない）。Bearer で呼べる。
    ///      更新（client_id は SPA_Hybrid）し、更新した access_token で呼べる
    ///   6'. 正常：ログアウト（RP-Initiated Logout。部品の createLogoutRequestUrl。#843）→ SIGNED_OUT。もう一度サインインすると、IdP がログインを求める
    ///      （部品を使わない SPA の 5 と同じ確かめ方。client_id は SPA_Hybrid、id_token_hint は更新で受けた id_token）
    ///   7・8. 対照：上の 6・7 と同じ（認可コード ＋ PKCE のボタンで）
    /// </remarks>
    public static class SpaRunner
    {
        private static string App;
        private static string Idp;
        /// <summary>IdP の認可エンドポイント・トークン エンドポイント（IdP ごとに違う。--authorize・--token）</summary>
        private static string AuthorizeUrl;
        private static string TokenUrl;
        /// <summary>IdP が Keycloak か（--idp-kind kck。更新・対照の期待が、MPAS と違う）</summary>
        private static bool IsKck;
        private static string User;
        private static string Password;
        private static string OutputDir;

        /// <summary>途中の口（SPA の種類ごと。--kind）</summary>
        private static string[] Transient;

        /// <summary>Open棟梁 の形の SPA（SpRp_React・SpRp_Blazor。#752）か</summary>
        private static bool IsTouryo(string kind) => kind == "react" || kind == "blazor";

        /// <summary>
        /// SPA の種類（--kind の値）ごとの、途中の口（ライブラリが IdP とのやり取りを進める口。知らない値なら null）
        /// </summary>
        public static string[] GetTransient(string kind)
        {
            switch (kind)
            {
                // SpRp_React2（oidc-client-ts）：戻り先
                case "react2": return new[] { "/callback" };
                // SpRp_Blazor2（Blazor 標準の認証）：ライブラリの既定の口（ログアウトの後の logged-out は、画面を出すので含めない）
                case "blazor2": return new[] { "/authentication/login", "/authentication/login-callback", "/authentication/logout", "/authentication/logout-callback" };
                // SpRp_React・SpRp_Blazor（Open棟梁 の形。#752）：戻り先（応答を処理して、トップへ移る。失敗なら理由を出して留まる）
                case "react":
                case "blazor": return new[] { "/RedirectEndpoint" };
                default: return null;
            }
        }

        /// <summary>spa のコマンド</summary>
        /// <returns>0 = すべて OK、1 = NG あり</returns>
        public static async Task<int> RunAsync(string[] browsers, string kind, string app, string idp, string authorizeUrl, string tokenUrl, bool isKck,
            string user, string password, string outputDir, bool headed)
        {
            Transient = GetTransient(kind);
            App = app;
            Idp = idp;
            AuthorizeUrl = authorizeUrl;
            TokenUrl = tokenUrl;
            IsKck = isKck;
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
                        if (IsTouryo(kind))
                        {
                            allOk &= await RunTouryoAsync(browser, name);
                            continue;
                        }

                        // ---- 正常の流れ（1〜5）を、1 つの文脈で続けて回す
                        await using (IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions { IgnoreHTTPSErrors = true }))
                        {
                            IPage page = await context.NewPageAsync();
                            allOk &= await CaseAsync(page, name, "対照：サインインの前", () => SignedOutAsync(page));
                            allOk &= await CaseAsync(page, name, "対照：トークン無しで API を呼ぶ", () => CallApiAsync(page, null));
                            bool signedIn = await CaseAsync(page, name, "サインイン（認可コード ＋ PKCE）", () => SignInAsync(page, true));
                            allOk &= signedIn;
                            if (signedIn)
                            {
                                allOk &= await CaseAsync(page, name, "再読み込み", () => ReloadAsync(page));
                                allOk &= await CaseAsync(page, name, "API を Bearer で呼ぶ", async () => await CallApiAsync(page, await TextAsync(page, "claim-sub")));
                                // **更新のボタンが無い SPA（SpRp_Blazor2）は、回さない**（Blazor 標準の認証は、更新をアプリから明示する口を持たない。#843）
                                if (await page.GetByTestId("renew").CountAsync() > 0)
                                {
                                    bool renewed = await CaseAsync(page, name, "トークンの更新（refresh_token）", () => RenewAsync(page));
                                    allOk &= renewed;
                                    if (renewed)
                                    {
                                        allOk &= await CaseAsync(page, name, "API を Bearer で呼ぶ（更新した access_token）", async () => await CallApiAsync(page, await TextAsync(page, "claim-sub")));
                                    }
                                }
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

        /// <summary>Open棟梁 の形の SPA（SpRp_React・SpRp_Blazor）の流れ（#752。クラスの remarks の 1〜8）</summary>
        private static async Task<bool> RunTouryoAsync(IBrowser browser, string name)
        {
            bool allOk = true;
            await using (IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions { IgnoreHTTPSErrors = true }))
            {
                IPage page = await context.NewPageAsync();
                allOk &= await CaseAsync(page, name, "対照：サインインの前", () => SignedOutAsync(page));
                allOk &= await CaseAsync(page, name, "対照：トークン無しで API を呼ぶ", () => CallApiAsync(page, null));
                bool signedIn = await CaseAsync(page, name, "サインイン（認可コード ＋ PKCE）", () => SignInAsync(page, true));
                allOk &= signedIn;
                if (signedIn)
                {
                    allOk &= await CaseAsync(page, name, "再読み込み", () => ReloadAsync(page));
                    allOk &= await CaseAsync(page, name, "API を Bearer で呼ぶ", async () => await CallApiAsync(page, await TextAsync(page, "claim-sub")));
                    bool renewed = await CaseAsync(page, name, "トークンの更新（refresh_token）", () => TouryoRenewAsync(page));
                    allOk &= renewed;
                    if (renewed)
                    {
                        allOk &= await CaseAsync(page, name, "API を Bearer で呼ぶ（更新した access_token）", async () => await CallApiAsync(page, await TextAsync(page, "claim-sub")));
                    }
                    bool signedOut = await CaseAsync(page, name, "サインアウト（アプリだけ）", () => LocalSignOutAsync(page));
                    allOk &= signedOut;
                    if (signedOut)
                    {
                        // **IdP のセッションは残っている**（アプリだけのサインアウト）ので、ログインの画面は出ない
                        bool hybrid = await CaseAsync(page, name, "サインイン（Hybrid : code id_token）", () => SignInAsync(page, false, "signin-hybrid"));
                        allOk &= hybrid;
                        if (hybrid)
                        {
                            allOk &= await CaseAsync(page, name, "API を Bearer で呼ぶ（Hybrid）", async () => await CallApiAsync(page, await TextAsync(page, "claim-sub")));
                            // **更新は、サインインに使った client_id（SPA_Hybrid）で行う**（#752）
                            bool hybridRenewed = await CaseAsync(page, name, "トークンの更新（Hybrid）", () => TouryoRenewAsync(page));
                            allOk &= hybridRenewed;
                            if (hybridRenewed)
                            {
                                allOk &= await CaseAsync(page, name, "API を Bearer で呼ぶ（Hybrid。更新した access_token）", async () => await CallApiAsync(page, await TextAsync(page, "claim-sub")));
                            }
                            // **IdP のセッションも消す**（部品を使わない SPA と同じケース。#843）
                            allOk &= await CaseAsync(page, name, "ログアウト（RP-Initiated Logout）", () => SignOutAsync(page, "logout"));
                        }
                    }
                }
            }

            allOk &= await ControlAsync(browser, name, "対照：認可要求の state を書き換える", "state");
            allOk &= await ControlAsync(browser, name, "対照：認可要求の code_challenge を書き換える", "code_challenge");
            return allOk;
        }

        /// <summary>
        /// リソース サーバを呼ぶボタンを押し、結果の UserName を見る（#752）。
        /// sub が null なら、トークン無しで「未認証」になること（対照）。
        /// </summary>
        /// <remarks>
        /// **結果は、画面ではなく、ブラウザが受けた応答で読む**（前の結果が画面に残っていると、描き直しの前に読んで取り違える）。
        /// **送った Bearer の指紋（SHA-256 の先頭 8 桁）が、画面の access_token の指紋と同じか**も見る（更新した access_token を使ったか）。
        /// </remarks>
        private static async Task<string> CallApiAsync(IPage page, string sub)
        {
            // GET だけを待つ（Authorization を付けると、先に CORS のプリフライト（OPTIONS）が飛ぶ）
            IResponse res = await page.RunAndWaitForResponseAsync(
                async () => await page.GetByTestId("callapi").ClickAsync(),
                r => r.Url.Contains("/api/json/claims") && r.Request.Method == "GET",
                new PageRunAndWaitForResponseOptions { Timeout = 30000 });
            string body;
            try { body = await res.TextAsync(); } catch (PlaywrightException) { body = ""; }
            if (res.Status != 200) { return "リソース サーバを呼べない（" + res.Status + " " + FirstLine(body) + "）"; }

            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(body,
                "\"UserName\"\\s*:\\s*\"([^\"]*)\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) { return "応答に UserName が無い（" + FirstLine(body) + "）"; }
            string userName = m.Groups[1].Value;

            System.Collections.Generic.Dictionary<string, string> headers = await res.Request.AllHeadersAsync();
            headers.TryGetValue("authorization", out string auth);

            if (sub == null)
            {
                if (!string.IsNullOrEmpty(auth)) { return "トークン無しのはずが、Authorization を送った"; }
                return userName == "未認証" ? "OK：UserName は「未認証」" : "トークン無しなのに UserName が " + userName;
            }
            if (string.IsNullOrEmpty(auth) || !auth.StartsWith("Bearer ")) { return "Bearer を送っていない"; }
            string sent = Fingerprint(auth.Substring("Bearer ".Length));
            string shown = await TextAsync(page, "access-token-hash");
            if (sent != shown) { return "送った Bearer（指紋 " + sent + "）が、画面の access_token（指紋 " + shown + "）と違う"; }
            if (userName != sub) { return "UserName（" + userName + "）が sub（" + sub + "）と違う（Bearer が受け付けられていない）"; }
            // **kid も出す**（鍵の入れ替えの E2E が、新しい鍵で署名された access_token かを見る。Spa2E2E.ps1 -KeyRotation。#752）
            return "OK：Bearer（指紋 " + sent + "・kid " + JwtKid(auth.Substring("Bearer ".Length)) + "）が受け付けられ、UserName が sub と同じ";
        }

        /// <summary>
        /// トークンの更新（#752。Open棟梁 の形の SPA。秘密を持たないので、クライアント認証をせずに更新する。RFC 6749 §6）。
        /// **refresh_token が無ければ NG**（スタブ・Keycloak とも、SPA_Application・SPA_Hybrid に出す）。
        /// </summary>
        private static async Task<string> TouryoRenewAsync(IPage page)
        {
            if (await TextAsync(page, "has-refresh-token") != "あり") { return "refresh_token が無い（サインインの応答に無かった）"; }
            string before = await TextAsync(page, "access-token-hash");
            await page.GetByTestId("renew").ClickAsync();
            await page.WaitForSelectorAsync("[data-testid=message], [data-testid=error]", new PageWaitForSelectorOptions { Timeout = 30000 });
            string error = await ErrorAsync(page);
            if (error != "") { return "更新できない：" + error; }

            // 指紋が描き直されるのを待つ
            string after = before;
            DateTime until = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < until && after == before) { after = await TextAsync(page, "access-token-hash"); if (after == before) { await Task.Delay(200); } }
            if (after == before || after == "") { return "access_token が入れ替わっていない（指紋 " + before + "）"; }
            return "OK：" + await TextAsync(page, "message") + "。access_token の指紋 " + before + " → " + after;
        }

        /// <summary>JWT のヘッダの kid（読めなければ "-"。#752）</summary>
        private static string JwtKid(string jwt)
        {
            try
            {
                string h = jwt.Split('.')[0].Replace('-', '+').Replace('_', '/');
                h = h.PadRight(h.Length + (4 - h.Length % 4) % 4, '=');
                System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(
                    Encoding.UTF8.GetString(Convert.FromBase64String(h)), "\"kid\"\\s*:\\s*\"([^\"]*)\"");
                return m.Success ? m.Groups[1].Value : "-";
            }
            catch (FormatException) { return "-"; }
        }

        /// <summary>トークンの指紋（SHA-256 の先頭 4 バイトの 16 進。SPA の画面の access-token-hash と同じ作り）</summary>
        private static string Fingerprint(string token)
        {
            byte[] digest = System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(token));
            return Convert.ToHexString(digest, 0, 4).ToLowerInvariant();
        }

        /// <summary>アプリだけのサインアウト（#752。サンプルの部品は、サインインの状態を sessionStorage から消すだけ）</summary>
        private static async Task<string> LocalSignOutAsync(IPage page)
        {
            await page.GetByTestId("signout").ClickAsync();
            DateTime until = DateTime.UtcNow.AddSeconds(15);
            while (DateTime.UtcNow < until && await TextAsync(page, "state") != "SIGNED_OUT") { await Task.Delay(200); }
            string state = await TextAsync(page, "state");
            if (state != "SIGNED_OUT") { return "サインアウトの後が " + state; }

            // **保存した状態が消えたこと**：読み込み直しても SIGNED_OUT
            await page.ReloadAsync();
            await page.WaitForSelectorAsync("[data-testid=state], [data-testid=error]", new PageWaitForSelectorOptions { Timeout = 30000 });
            state = await TextAsync(page, "state");
            return state == "SIGNED_OUT" ? "OK：SIGNED_OUT。再読み込みしても SIGNED_OUT" : "再読み込みの後が " + state;
        }

        private static async Task<string> SignedOutAsync(IPage page)
        {
            await OpenAsync(page, "/");
            string state = await TextAsync(page, "state");
            return state == "SIGNED_OUT" ? "OK" : "サインインの前から " + state;
        }

        private static async Task<string> SignInAsync(IPage page, bool expectIdpLogin, string button = "signin")
        {
            await OpenAsync(page, "/");
            string problem = await ClickSignInAsync(page, button, !expectIdpLogin);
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
            // Open棟梁 の形の SPA は、scope を出さない（#752）
            if (await page.GetByTestId("scope").CountAsync() == 0) { return "OK：sub・email・access_token を得た、refresh_token " + await TextAsync(page, "has-refresh-token"); }
            return "OK：sub・email を得た、refresh_token " + await TextAsync(page, "has-refresh-token") + "、scope " + await TextAsync(page, "scope");
        }

        private static async Task<string> ReloadAsync(IPage page)
        {
            await page.ReloadAsync();
            await page.WaitForSelectorAsync("[data-testid=state], [data-testid=error]", new PageWaitForSelectorOptions { Timeout = 30000 });
            string state = await TextAsync(page, "state");
            return state == "SIGNED_IN" ? "OK：利用者を sessionStorage から読んだ" : "再読み込みの後が " + state;
        }

        private static async Task<string> RenewAsync(IPage page)
        {
            // **更新のボタンが無い SPA（SpRp_Blazor2）では呼ばない**（呼び出し側で回さない。#843）
            if (await TextAsync(page, "has-refresh-token") != "あり") { return "refresh_token が無い（サインインの応答に無かった）"; }
            string before = await TextAsync(page, "access-token-hash");
            await page.GetByTestId("renew").ClickAsync();
            await page.WaitForSelectorAsync("[data-testid=message], [data-testid=error]", new PageWaitForSelectorOptions { Timeout = 30000 });
            string error = await ErrorAsync(page);
            // 秘密を持たない SPA の更新は、クライアント認証を求めない（RFC 6749 6）。
            //   MPAS は MultiPurposeAuthSite#506 で受けるようになった（以前は Invalid credential. で断った）。Keycloak は受ける
            if (error != "") { return "更新できない：" + error; }
            string message = await TextAsync(page, "message");
            if (!message.Contains("更新しました")) { return "更新の結果が違う：" + message; }

            // 指紋が描き直されるのを待つ（次の「更新した access_token」で、送った Bearer と画面の指紋を比べる。#843）
            string after = before;
            DateTime until = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < until && after == before) { after = await TextAsync(page, "access-token-hash"); if (after == before) { await Task.Delay(200); } }
            if (after == before || after == "") { return "access_token が入れ替わっていない（指紋 " + before + "）"; }
            return "OK：公開クライアントの更新を受けた。access_token の指紋 " + before + " → " + after;
        }

        /// <summary>ログアウト（RP-Initiated Logout）。button は押すボタン（部品を使わない SPA は signout、Open棟梁 の形の SPA は logout。#843）</summary>
        private static async Task<string> SignOutAsync(IPage page, string button = "signout")
        {
            await page.GetByTestId(button).ClickAsync();

            // **押した直後は、まだアプリの URL のまま。** それを「戻った」と取り違えると、待ちがずれる
            //   （#762 の ph6 で、ログアウトは済んで SIGNED_OUT の画面なのに、待ちが切れて NG になったことが 1 回あった）。
            //   先に IdP（end_session）へ出るのを待ち、それから戻りを待つ。出たのを見逃した（もう戻った）ときは、下の状態で見る
            try
            {
                await page.WaitForURLAsync(u => !u.StartsWith(App),
                    new PageWaitForURLOptions { Timeout = 15000, WaitUntil = WaitUntilState.Commit });
            }
            catch (TimeoutException)
            {
            }

            // IdP の end_session を通ってアプリへ戻り、SIGNED_OUT（かエラー）になるまで待つ
            string state = "";
            DateTime until = DateTime.UtcNow.AddSeconds(30);
            while (DateTime.UtcNow < until)
            {
                try
                {
                    if (page.Url.StartsWith(App) && !IsTransient(page.Url))
                    {
                        if (await page.GetByTestId("error").CountAsync() > 0) { state = "ERROR（" + await ErrorAsync(page) + "）"; break; }
                        if (await page.GetByTestId("state").CountAsync() > 0)
                        {
                            state = await TextAsync(page, "state");
                            if (state == "SIGNED_OUT") { break; }
                        }
                    }
                }
                catch (PlaywrightException)
                {
                    // 画面の移り変わりの最中（文脈が壊れた）。次で見直す
                }
                await Task.Delay(200);
            }

            if (state == "") { return "ログアウトの後、アプリへ戻らない（" + page.Url + "）"; }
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
                    await page.RouteAsync(u => u.StartsWith(AuthorizeUrl + "?"), async route =>
                    {
                        await route.ContinueAsync(new RouteContinueOptions { Url = Tamper(route.Request.Url, param) });
                    });

                    // **ブラウザが IdP のトークン要求へ送ったものを控える**（どこで断られたかを、画面の文言に頼らずに見る。
                    //   Blazor 標準の認証は、失敗の理由を「There was an error signing in.」とぼかす）
                    int tokenRequests = 0;
                    string tokenResponse = null;
                    page.Response += async (_, res) =>
                    {
                        if (!res.Url.StartsWith(TokenUrl) || res.Request.Method != "POST") { return; }
                        tokenRequests++;
                        try { tokenResponse = res.Status + " " + await res.TextAsync(); } catch (PlaywrightException) { tokenResponse = res.Status + " （本文を読めない）"; }
                    };

                    await OpenAsync(page, "/");
                    string problem = await ClickSignInAsync(page);
                    if (problem != null) { return problem; }
                    problem = await PassIdpAsync(page, true);
                    // **Blazor 標準の認証は、保存した state に無い戻りを、別の操作の残りとみなして何もしない**（completeSignIn の operationCompleted）。
                    //   戻り先に留まり（Completing login...）、結果も理由も出さない。state の対照では、アプリに戻っていれば受ける（下で、トークン要求を送らないことを見る）
                    bool stuck = problem != null && param == "state" && page.Url.StartsWith(App) && IsTransient(page.Url);
                    if (problem != null && !stuck) { return problem; }

                    string state = await TextAsync(page, "state");
                    if (state == "SIGNED_IN") { return param + " を書き換えたのに SIGNED_IN になった"; }
                    string error = stuck ? "戻り先に留まり、何もしない" : await ErrorAsync(page);

                    if (param == "state")
                    {
                        // **state が合わなければ、ライブラリは code を引き換えない**（トークン要求を送らない）
                        if (tokenRequests > 0) { return "state が合わないのに、トークン要求を送った（" + tokenResponse + "）"; }
                        return "OK：state を書き換えると NG、トークン要求を送らない（" + FirstLine(error) + "）";
                    }

                    // **code_challenge が合わなければ、IdP がトークン要求を断る**（400 の invalid_grant。RFC 7636 4.6。
                    //   error_description は、MPAS が Invalid code_verifier.、Keycloak が PKCE verification failed: …）
                    if (tokenResponse == null) { return "トークン要求を送っていない（" + FirstLine(error) + "）"; }
                    string expect = IsKck ? "invalid_grant" : "code_verifier";
                    if (!tokenResponse.StartsWith("400") || !tokenResponse.Contains(expect)) { return "トークン要求の断り方が違う（" + FirstLine(tokenResponse) + "）"; }
                    return "OK：code_challenge を書き換えると、トークン要求を IdP が断る（" + FirstLine(tokenResponse) + "。画面 : " + FirstLine(error) + "）";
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
        /// <param name="allowDirect">
        /// IdP の画面を経ずに戻ってよいか（#752。IdP のセッションが残っていれば、認可エンドポイントは 302 ですぐ戻し、
        /// ブラウザは IdP の URL を開かない（リダイレクトの途中は、ページの移動として残らない）。そのときは戻り先（途中の口）を開いたことで見る）
        /// </param>
        private static async Task<string> ClickSignInAsync(IPage page, string button = "signin", bool allowDirect = false)
        {
            // **押す前に待ち始める**（押した後では、すぐ戻る移動を見逃すことがある）
            Task wait = page.WaitForURLAsync(u => u.StartsWith(Idp) || (allowDirect && IsTransient(u)),
                new PageWaitForURLOptions { Timeout = 15000, WaitUntil = WaitUntilState.Commit });
            await page.GetByTestId(button).ClickAsync();
            try
            {
                await wait;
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
                string body = "";
                try { body = FirstLine((await page.InnerTextAsync("body")).Replace("\r", " ").Replace("\n", " ")); } catch (PlaywrightException) { }
                return "アプリへ戻らない（" + page.Url.Split('?')[0] + "。" + FirstLine(await page.TitleAsync()) + "。画面 : " + body + "）";
            }
            if (expectIdpLogin && !sawLogin) { return "IdP のログイン画面が出なかった"; }
            return null;
        }

        /// <summary>
        /// アプリの画面に戻り、結果（state か error）が出るのを待つ。
        /// **途中の口（Transient。戻り先など）に留まっているうちは、まだ戻りの途中**（ライブラリが処理を終えて、画面へ移るのを待つ）。
        /// 失敗したときは途中の口に留まって理由（error）を出す SPA もあるので、error が出ていれば待ち終える。
        /// </summary>
        private static async Task<bool> LandedAsync(IPage page, float timeout)
        {
            DateTime until = DateTime.UtcNow.AddMilliseconds(timeout);
            while (DateTime.UtcNow < until)
            {
                try
                {
                    string url = page.Url;
                    if (url.StartsWith(App))
                    {
                        if (await page.GetByTestId("error").CountAsync() > 0) { return true; }
                        if (!IsTransient(url) && await page.GetByTestId("state").CountAsync() > 0) { return true; }
                    }
                }
                catch (PlaywrightException)
                {
                    // 画面の移り変わりの最中（文脈が壊れた）。次で見直す
                }
                await Task.Delay(200);
            }
            return false;
        }

        /// <summary>途中の口（ライブラリが IdP とのやり取りを進める口）か</summary>
        private static bool IsTransient(string url)
        {
            string path = Uri.TryCreate(url, UriKind.Absolute, out Uri u) ? u.AbsolutePath : url;
            foreach (string p in Transient) { if (string.Equals(path, p, StringComparison.OrdinalIgnoreCase)) { return true; } }
            return false;
        }

        /// <summary>画面を開き、SPA が描き終える（state か error が出る）のを待つ（Blazor は、WebAssembly を読み込むまで何も出ない）</summary>
        private static async Task OpenAsync(IPage page, string path)
        {
            await page.GotoAsync(App + path);
            await page.WaitForSelectorAsync("[data-testid=state], [data-testid=error]", new PageWaitForSelectorOptions { Timeout = 30000 });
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
