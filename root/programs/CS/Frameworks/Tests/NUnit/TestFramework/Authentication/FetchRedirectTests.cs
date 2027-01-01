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
//* クラス名        ：FetchRedirectTests
//* クラス日本語名  ：鍵・メタデータの取得（GetStringAsync）が、リダイレクトを辿った応答と 2xx でない応答を使わないことの単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2027/01/01  玄人 幸道         新規作成（#888）
//**********************************************************************************

using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security.Jwt;

namespace TestFramework.Authentication
{
    /// <summary>
    /// 鍵・メタデータの取得（OAuth2AndOIDCClient.GetStringAsync）が、リダイレクトを辿った応答と 2xx でない応答を使わないことの単体テスト（#888）
    /// </summary>
    /// <remarks>
    /// 取得の口（GetJwkSetAsync・GetDiscoveryDocumentAsync）と、それを使う RemoteJwkSetStore・SAML2Metadata で確かめる。
    /// スタブの応答（辿った先の URL を応答の RequestMessage に書いたもの）と、ループバックの小さなサーバが返す本物の 3xx の両方を使う
    /// （後者で、net48・net10.0 の HttpClientHandler が、辿った先の URL を応答の RequestMessage.RequestUri に書き戻すことも確かめる）。
    /// </remarks>
    [TestFixture]
    public class FetchRedirectTests
    {
        private const string JwksUri = "https://op.example.com/jwks";
        private const string Body = "{\"keys\":[]}";

        /// <summary>取得の口（JWK Set・discovery）</summary>
        private static readonly Func<Uri, HttpClient, Task<string>>[] Fetchers = new Func<Uri, HttpClient, Task<string>>[]
        {
            (u, c) => OAuth2AndOIDCClient.GetJwkSetAsync(u, c),
            (u, c) => OAuth2AndOIDCClient.GetDiscoveryDocumentAsync(u, c),
        };

        #region スタブの応答

        /// <summary>応答を作る HttpMessageHandler（要求を渡して、応答を作らせる）</summary>
        private sealed class FuncHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _respond;

            public FuncHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
            {
                this._respond = respond;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                return Task.FromResult(this._respond(request));
            }
        }

        /// <summary>本文が JSON の応答</summary>
        private static HttpResponseMessage Json(HttpStatusCode status, string json, HttpRequestMessage requestMessage)
        {
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
                RequestMessage = requestMessage,
            };
        }

        /// <summary>辿った先の URL が、送った URL と違う応答（別のホスト・同じホストの別のパス）は、空文字</summary>
        [TestCase("https://evil.example.com/jwks")]
        [TestCase("https://op.example.com/other-jwks")]
        [TestCase("https://op.example.com/jwks?x=1")]
        [TestCase("http://op.example.com/jwks")]
        [Basis("#888")]
        [Basis("設計：OAuth2AndOIDCClient.GetStringAsync の remarks（HttpClient がリダイレクトを辿った応答は、本文を読まずに空文字。同じホストの中の転送も断る）")]
        public void Redirected_Empty(string landedUri)
        {
            using (HttpClient client = new HttpClient(new FuncHandler(
                req => Json(HttpStatusCode.OK, Body, new HttpRequestMessage(HttpMethod.Get, landedUri)))))
            {
                foreach (Func<Uri, HttpClient, Task<string>> fetch in Fetchers)
                {
                    Assert.That(fetch(new Uri(JwksUri), client).Result, Is.Empty);
                }
            }
        }

        /// <summary>辿っていない応答（送った URL のまま・RequestMessage が無い・ホスト名の大文字）は、本文を返す（従来どおり）</summary>
        [Test]
        [Basis("設計：OAuth2AndOIDCClient.GetStringAsync の remarks（応答の RequestMessage・RequestUri が無いときは、辿っていないとみなす）")]
        public void NotRedirected_Body()
        {
            Func<HttpRequestMessage, HttpRequestMessage>[] requestMessages = new Func<HttpRequestMessage, HttpRequestMessage>[]
            {
                req => req,
                req => null,
                req => new HttpRequestMessage(HttpMethod.Get, "https://OP.example.com/jwks"),
            };

            foreach (Func<HttpRequestMessage, HttpRequestMessage> requestMessage in requestMessages)
            {
                using (HttpClient client = new HttpClient(new FuncHandler(
                    req => Json(HttpStatusCode.OK, Body, requestMessage(req)))))
                {
                    foreach (Func<Uri, HttpClient, Task<string>> fetch in Fetchers)
                    {
                        Assert.That(fetch(new Uri(JwksUri), client).Result, Is.EqualTo(Body));
                    }
                }
            }
        }

        /// <summary>相対の URL（BaseAddress と合わせた URL）で取っても、辿ったとはみなさない</summary>
        [Test]
        [Basis("設計：OAuth2AndOIDCClient.IsAllowedEndpoint の remarks（相対の URL は、HttpClient の BaseAddress と合わせて見る）")]
        public void RelativeUri_WithBaseAddress_Body()
        {
            using (HttpClient client = new HttpClient(new FuncHandler(req => Json(HttpStatusCode.OK, Body, req))))
            {
                client.BaseAddress = new Uri("https://op.example.com/");
                Assert.That(OAuth2AndOIDCClient.GetJwkSetAsync(new Uri("jwks", UriKind.Relative), client).Result, Is.EqualTo(Body));
            }
        }

        /// <summary>成功（2xx）でない応答は、本文が JSON でも、空文字</summary>
        [TestCase(HttpStatusCode.NotFound)]
        [TestCase(HttpStatusCode.InternalServerError)]
        [TestCase(HttpStatusCode.BadRequest)]
        [TestCase(HttpStatusCode.Unauthorized)]
        [TestCase(HttpStatusCode.Found)]
        [TestCase(HttpStatusCode.NotModified)]
        [Basis("#888")]
        [Basis("設計：OAuth2AndOIDCClient.GetStringAsync の remarks（成功（2xx）でない応答は、本文を読まずに空文字）")]
        public void NonSuccess_Empty(HttpStatusCode status)
        {
            using (HttpClient client = new HttpClient(new FuncHandler(req => Json(status, Body, req))))
            {
                foreach (Func<Uri, HttpClient, Task<string>> fetch in Fetchers)
                {
                    Assert.That(fetch(new Uri(JwksUri), client).Result, Is.Empty);
                }
            }
        }

        #endregion

        #region ループバックの本物の 3xx

        /// <summary>
        /// ループバックで HTTP を待ち、パスごとに決めた応答を返す小さなサーバ（受けたパスを数える）
        /// </summary>
        /// <remarks>HttpListener は Windows で URL の予約が要ることがあるので、TcpListener にした（TestCommon.LoopbackListener と同じ）。</remarks>
        private sealed class RedirectServer : IDisposable
        {
            private readonly TcpListener _listener;
            private readonly Func<string, string> _respond;

            /// <summary>受けたパス（と回数）</summary>
            public readonly ConcurrentDictionary<string, int> Hits = new ConcurrentDictionary<string, int>();

            /// <summary>待ち始める</summary>
            /// <param name="respond">パスから、応答（状態行からの HTTP の応答の全体）を作る</param>
            public RedirectServer(Func<string, string> respond)
            {
                this._respond = respond;
                this._listener = new TcpListener(IPAddress.Loopback, 0);
                this._listener.Start();
                this.BaseUrl = "http://127.0.0.1:" + ((IPEndPoint)this._listener.LocalEndpoint).Port;

                Thread t = new Thread(this.Accept);
                t.IsBackground = true;
                t.Start();
            }

            /// <summary>このサーバの URL（末尾の / は無い）</summary>
            public string BaseUrl { get; private set; }

            private void Accept()
            {
                while (true)
                {
                    TcpClient client;
                    try
                    {
                        client = this._listener.AcceptTcpClient();
                    }
                    catch (Exception)
                    {
                        return; // 止めた
                    }

                    try
                    {
                        using (client)
                        {
                            NetworkStream stream = client.GetStream();
                            StreamReader reader = new StreamReader(stream, Encoding.ASCII);

                            // 要求行（GET /path HTTP/1.1）と、空行までのヘッダを読む
                            string requestLine = reader.ReadLine() ?? "";
                            string line;
                            while (!string.IsNullOrEmpty(line = reader.ReadLine())) { }

                            string[] parts = requestLine.Split(' ');
                            string path = (parts.Length >= 2) ? parts[1] : "";
                            this.Hits.AddOrUpdate(path, 1, (k, v) => v + 1);

                            byte[] res = Encoding.ASCII.GetBytes(this._respond(path));
                            stream.Write(res, 0, res.Length);
                        }
                    }
                    catch (Exception)
                    {
                        // 相手が切った
                    }
                }
            }

            /// <summary>止める</summary>
            public void Dispose()
            {
                this._listener.Stop();
            }
        }

        /// <summary>200 の応答（本文は JSON）</summary>
        private static string Ok(string json)
        {
            return "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + Encoding.ASCII.GetByteCount(json)
                + "\r\nConnection: close\r\n\r\n" + json;
        }

        /// <summary>3xx の応答（Location へ転送する）</summary>
        private static string Redirect(int status, string location)
        {
            return "HTTP/1.1 " + status + " Redirect\r\nLocation: " + location + "\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
        }

        /// <summary>
        /// HttpClient（AllowAutoRedirect の既定は true）が、本物の 3xx を辿ったら、辿った先の本文を使わない（別のポート・同じホストの別のパス）
        /// </summary>
        /// <remarks>
        /// 辿った先のサーバが要求を受けたこと（HttpClient が実際に辿ったこと）も確かめる。
        /// 受けたのに空文字なら、HttpClientHandler が辿った先の URL を応答の RequestMessage.RequestUri に書き戻している（net48・net10.0）。
        /// </remarks>
        [TestCase(302, true)]
        [TestCase(301, true)]
        [TestCase(307, true)]
        [TestCase(302, false)]
        [Basis("#888")]
        [Basis("設計：OAuth2AndOIDCClient.GetStringAsync の remarks（HttpClient がリダイレクトを辿った応答は、本文を読まずに空文字）")]
        public void Loopback_Redirected_Empty(int status, bool otherServer)
        {
            using (RedirectServer target = new RedirectServer(path => path == "/jwks" ? Ok(Body) : Redirect(404, "/")))
            using (RedirectServer origin = new RedirectServer(path => path == "/jwks" ? Ok(Body)
                : Redirect(status, (otherServer ? target.BaseUrl : "") + "/jwks")))
            using (HttpClient client = new HttpClient())
            {
                foreach (Func<Uri, HttpClient, Task<string>> fetch in Fetchers)
                {
                    Assert.That(fetch(new Uri(origin.BaseUrl + "/moved"), client).Result, Is.Empty);
                }

                // HttpClient は実際に辿った（辿った先が要求を受けた）
                RedirectServer landed = otherServer ? target : origin;
                Assert.That(landed.Hits.ContainsKey("/jwks"), Is.True, "HttpClient が 3xx を辿っていない");
            }
        }

        /// <summary>同じサーバから、転送されずに取れば、本文を返す（本物の HttpClientHandler で、辿ったと誤らない）</summary>
        [Test]
        [Basis("設計：OAuth2AndOIDCClient.GetStringAsync の remarks（取得元の URL が https かループバックの http で、辿っていない 2xx なら本文を返す）")]
        public void Loopback_NotRedirected_Body()
        {
            using (RedirectServer origin = new RedirectServer(path => path == "/jwks" ? Ok(Body) : Redirect(404, "/")))
            using (HttpClient client = new HttpClient())
            {
                foreach (Func<Uri, HttpClient, Task<string>> fetch in Fetchers)
                {
                    Assert.That(fetch(new Uri(origin.BaseUrl + "/jwks"), client).Result, Is.EqualTo(Body));
                }
            }
        }

        #endregion

        #region 取得を使う部品（RemoteJwkSetStore・SAML2Metadata）

        /// <summary>RemoteJwkSetStore：jwks_uri が転送すると、転送の先の鍵を使わない（転送しなければ引ける）</summary>
        [Test]
        [Basis("#888")]
        [Basis("設計：RemoteJwkSetStore.GetJwkAsync(jwkSetUrl, kid, httpClient) の remarks（引けなければ null）")]
        public void RemoteJwkSetStore_Redirected_Null()
        {
            JObject jwk;
            using (RSA rsa = RSA.Create(2048))
            {
                jwk = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(rsa.ExportParameters(false)));
            }
            string kid = (string)jwk["kid"];
            string jwks = new JObject(new JProperty("keys", new JArray(jwk))).ToString();

            RemoteJwkSetStore.Clear();
            try
            {
                using (HttpClient redirected = new HttpClient(new FuncHandler(
                    req => Json(HttpStatusCode.OK, jwks, new HttpRequestMessage(HttpMethod.Get, "https://evil.example.com/jwks")))))
                {
                    Assert.That(RemoteJwkSetStore.GetJwkAsync(JwksUri, kid, redirected).Result, Is.Null);
                }

                RemoteJwkSetStore.Clear();
                using (HttpClient direct = new HttpClient(new FuncHandler(req => Json(HttpStatusCode.OK, jwks, req))))
                {
                    Assert.That(RemoteJwkSetStore.GetJwkAsync(JwksUri, kid, direct).Result, Is.Not.Null);
                }
            }
            finally
            {
                RemoteJwkSetStore.Clear();
            }
        }

        /// <summary>SAML2Metadata：メタデータの URL が転送すると、転送の先のメタデータを使わない（転送しなければ引ける）</summary>
        [Test]
        [Basis("#888")]
        [Basis("設計：SAML2Metadata.GetAsync(metadataUrl, expectedEntityId, httpClient) の remarks（引けなければ null）")]
        public void SAML2Metadata_Redirected_Null()
        {
            const string metadataUrl = "https://idp.example.com/samlmetadata";
#if NETCOREAPP
            string cert = Convert.ToBase64String(X509CertificateLoader.LoadCertificateFromFile(TestCertificates.RsaCer).RawData);
#else
            string cert = Convert.ToBase64String(new X509Certificate2(TestCertificates.RsaCer).RawData);
#endif
            string xml = SAML2Bindings.CreateMetadata(SAML2BindingsTests.Issuer, cert,
                new SAML2Enum.NameIDFormat[] { SAML2Enum.NameIDFormat.Unspecified },
                "https://idp.example.com/sso-redirect", "https://idp.example.com/sso-post").OuterXml;

            SAML2Metadata.Clear();
            try
            {
                using (HttpClient redirected = new HttpClient(new FuncHandler(
                    req => Json(HttpStatusCode.OK, xml, new HttpRequestMessage(HttpMethod.Get, "https://evil.example.com/samlmetadata")))))
                {
                    Assert.That(SAML2Metadata.GetAsync(metadataUrl, SAML2BindingsTests.Issuer, redirected).Result, Is.Null);
                }

                SAML2Metadata.Clear();
                using (HttpClient direct = new HttpClient(new FuncHandler(req => Json(HttpStatusCode.OK, xml, req))))
                {
                    Assert.That(SAML2Metadata.GetAsync(metadataUrl, SAML2BindingsTests.Issuer, direct).Result, Is.Not.Null);
                }
            }
            finally
            {
                SAML2Metadata.Clear();
            }
        }

        #endregion
    }
}
