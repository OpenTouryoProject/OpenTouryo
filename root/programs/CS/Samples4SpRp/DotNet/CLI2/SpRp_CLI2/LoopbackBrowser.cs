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
//* クラス名        ：LoopbackBrowser
//* クラス日本語名  ：ループバックの待ち受け（認可応答を受ける）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/09  玄人 幸道         新規作成（#762）
//**********************************************************************************

using System;
using System.Diagnostics;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Duende.IdentityModel.OidcClient.Browser;

namespace SpRp_CLI2
{
    /// <summary>
    /// 認可要求の URL をブラウザで開き、戻り（http://localhost:&lt;port&gt;/?code=…）をループバックで受ける（RFC 8252 7.3。#762）。
    /// </summary>
    /// <remarks>
    /// **OidcClient はブラウザを持たない**（IBrowser を利用者が渡す）。
    /// --no-browser では、URL を表示するだけにする（E2E が、ブラウザの代わりに開く）。**待ち受けを始めてから表示する。**
    /// </remarks>
    public sealed class LoopbackBrowser : IBrowser
    {
        private readonly bool openBrowser;

        /// <summary>constructor</summary>
        /// <param name="openBrowser">既定のブラウザで開くか（false なら、表示するだけ）</param>
        public LoopbackBrowser(bool openBrowser)
        {
            this.openBrowser = openBrowser;
        }

        /// <inheritdoc />
        public async Task<BrowserResult> InvokeAsync(BrowserOptions options, CancellationToken cancellationToken = default)
        {
            using HttpListener listener = new HttpListener();
            listener.Prefixes.Add(options.EndUrl);
            listener.Start();

            Console.WriteLine("認可要求の URL : " + options.StartUrl);
            if (this.openBrowser)
            {
                Process.Start(new ProcessStartInfo(options.StartUrl) { UseShellExecute = true });
            }

            Task<HttpListenerContext> get = listener.GetContextAsync();
            if (await Task.WhenAny(get, Task.Delay(options.Timeout, cancellationToken)) != get)
            {
                return new BrowserResult { ResultType = BrowserResultType.Timeout, Error = "timeout" };
            }

            HttpListenerContext ctx = await get;
            byte[] body = Encoding.UTF8.GetBytes("<html><body>SpRp_CLI2 : 戻りを受けました。この画面は閉じてかまいません。</body></html>");
            ctx.Response.ContentType = "text/html; charset=utf-8";
            ctx.Response.ContentLength64 = body.Length;
            await ctx.Response.OutputStream.WriteAsync(body, cancellationToken);
            ctx.Response.Close();

            // **戻りの URL をそのまま返す**（code・state の確認は、ライブラリが行う）
            return new BrowserResult { ResultType = BrowserResultType.Success, Response = ctx.Request.Url.AbsoluteUri };
        }
    }
}
