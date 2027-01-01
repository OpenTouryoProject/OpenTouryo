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
//* クラス名        ：SendRedirectTests
//* クラス日本語名  ：資格情報・トークンを送る口が、HttpClient の辿ったリダイレクトの応答を使わないことの単体テスト（本物の 3xx）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2027/01/01  玄人 幸道         新規作成（#889）
//**********************************************************************************

using System;
using System.Net.Http;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;

namespace TestFramework.Authentication
{
    /// <summary>資格情報・トークンを送る口が、HttpClient の辿ったリダイレクトの応答を使わないこと（#889）</summary>
    /// <remarks>
    /// ループバックの小さなサーバ（LoopbackHttpServer）が返す本物の 3xx を、本物の HttpClientHandler に辿らせる。
    /// 口は、トークン要求（GetAccessTokenByCodeAsync。client_secret_post）を代表に使う（送る口は、どれも SendCoreAsync を通る。
    /// 口ごとの確かめは OAuth2AndOIDCClientHttpClientTests.RejectsRedirected）。
    /// </remarks>
    [TestFixture]
    public class SendRedirectTests
    {
        private const OAuth2AndOIDCEnum.AuthMethods Post = OAuth2AndOIDCEnum.AuthMethods.client_secret_post;

        private const string TokenBody = "{\"access_token\":\"at\",\"token_type\":\"Bearer\"}";

        /// <summary>トークン要求を送る（認可コード・client_secret_post）</summary>
        private static string SendToken(string url, HttpClient client)
        {
            return OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                new Uri(url), "cid", "sec", "https://rp.example.com/cb", "code", Post, client).GetAwaiter().GetResult();
        }

        /// <summary>
        /// 既定の HttpClient（AllowAutoRedirect = true）が 3xx を辿ったら、InvalidOperationException にする（辿った先のトークンの応答を使わない）。
        /// HttpClientHandler が辿らなかった 3xx（net48 の 308）は、従来どおり、3xx の応答（空の本文）を返す。
        /// </summary>
        [TestCase(301)]
        [TestCase(302)]
        [TestCase(307)]
        [TestCase(308)]
        [Basis("設計：OAuth2AndOIDCClient の SendCoreAsync（private）の remarks（HttpClient がリダイレクトを辿った応答を受けたら、InvalidOperationException にする）")]
        [Basis("#889")]
        [Observation("どの 3xx を辿るかは .NET が決める（net48（4.8.1）は 301・302・307、net10.0 は 301・302・307・308。#889 で確かめた）")]
        public void Followed_Throws(int status)
        {
            using (LoopbackHttpServer target = new LoopbackHttpServer(req => LoopbackHttpServer.Ok(TokenBody)))
            using (LoopbackHttpServer origin = new LoopbackHttpServer(req => LoopbackHttpServer.Status(status, target.BaseUrl + "/token")))
            using (HttpClient client = new HttpClient())
            {
                Exception ex = null;
                string result = null;
                try
                {
                    result = SendToken(origin.BaseUrl + "/token", client);
                }
                catch (Exception e)
                {
                    ex = e;
                }

                Assert.That(origin.Received("/token"), Is.True, "送り先に送った");

                if (target.Received("/token"))
                {
                    Assert.That(ex, Is.InstanceOf<InvalidOperationException>(), "辿ったら例外");
                }
                else
                {
                    Assert.That(status, Is.EqualTo(308), "辿らないのは 308 だけ（net48）");
                    Assert.That(ex, Is.Null, "辿っていなければ、従来どおり");
                    Assert.That(result, Is.Empty, "3xx の空の本文");
                }
            }
        }

        /// <summary>
        /// 既定の HttpClient が 307・308 を辿ると、要求の本文（client_secret・認可コード）を辿った先へ送り直す。
        /// 部品の例外は、送られた後なので、これを防げない（HttpClient を AllowAutoRedirect = false で作る理由。HttpClient プロパティの remarks）。
        /// </summary>
        [TestCase(307)]
        [TestCase(308)]
        [Observation("307・308 で本文を送り直すのは .NET の HttpClientHandler の振る舞い（net48 は 308 を辿らない。#889 で確かめた）")]
        public void Followed_BodyResent(int status)
        {
            using (LoopbackHttpServer target = new LoopbackHttpServer(req => LoopbackHttpServer.Ok(TokenBody)))
            using (LoopbackHttpServer origin = new LoopbackHttpServer(req => LoopbackHttpServer.Status(status, target.BaseUrl + "/token")))
            using (HttpClient client = new HttpClient())
            {
                try
                {
                    SendToken(origin.BaseUrl + "/token", client);
                }
                catch (InvalidOperationException)
                {
                    // 辿った（Followed_Throws で確かめる）
                }

                // 辿らないのは net48 の 308 だけ（そのときは、送り直しが起きないことを見る）。
                Assert.That(target.Received("/token") || status == 308, Is.True, "307 は、net48・net10.0 とも辿る");

                foreach (LoopbackHttpServer.Request req in target.Requests)
                {
                    Assert.That(req.Method, Is.EqualTo("POST"));
                    Assert.That(req.Body, Does.Contain("client_secret=sec"), "本文を送り直した");
                    Assert.That(req.Body, Does.Contain("code=code"));
                }
            }
        }

        /// <summary>
        /// AllowAutoRedirect = false の HttpClient は、3xx を辿らない（辿った先には何も届かない）。
        /// 部品は、3xx の応答をそのまま返す（例外にしない。トークンの応答としては空の本文）。
        /// </summary>
        [TestCase(301)]
        [TestCase(302)]
        [TestCase(307)]
        [TestCase(308)]
        [Basis("設計：OAuth2AndOIDCClient.HttpClient の remarks（HttpClient は AllowAutoRedirect を false にして作る）")]
        [Basis("#889")]
        public void NoAutoRedirect_NotFollowed(int status)
        {
            using (LoopbackHttpServer target = new LoopbackHttpServer(req => LoopbackHttpServer.Ok(TokenBody)))
            using (LoopbackHttpServer origin = new LoopbackHttpServer(req => LoopbackHttpServer.Status(status, target.BaseUrl + "/token")))
            using (HttpClient client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }))
            {
                string result = SendToken(origin.BaseUrl + "/token", client);

                Assert.That(result, Is.Empty, "3xx の空の本文");
                Assert.That(origin.Received("/token"), Is.True, "送り先に送った");
                Assert.That(target.Requests, Is.Empty, "辿った先には何も届かない");
            }
        }

        /// <summary>転送しない送り先からは、トークンの応答をそのまま受ける（#889 の前と同じ）。</summary>
        [Test]
        [Basis("#889（辿っていない応答は、従来どおり返す）")]
        public void NotRedirected_Body()
        {
            using (LoopbackHttpServer origin = new LoopbackHttpServer(req => LoopbackHttpServer.Ok(TokenBody)))
            using (HttpClient client = new HttpClient())
            {
                Assert.That(SendToken(origin.BaseUrl + "/token", client), Is.EqualTo(TokenBody));
            }
        }
    }
}
