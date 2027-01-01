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
//* クラス名        ：OAuth2AndOIDCClientHttpClientTests
//* クラス日本語名  ：OAuth2AndOIDCClient・SAML2Metadata の、呼び出しごとの HttpClient（引数）の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/11/20  玄人 幸道         新規作成（#719。ph1：OpenIDConnect の 4 口・SendAsync・SAML2Metadata.GetAsync）
//*  2026/11/20  玄人 幸道         ph2 の口（ClientRegistration・Grants・TokenManagement）を Cases に追加（#719）
//*  2026/11/20  玄人 幸道         ph3 の口（AuthZRequest・DPoP・ExtensionGrants）を Cases に追加（#719）
//*  2026/11/20  玄人 幸道         DPoP の nonce の送り直し・Device AuthZ の scope が null のテストを追加（#719 のレビュー）
//*  2026/12/02  玄人 幸道         続きを実行しない同期コンテキストの上で同期で待っても、各口が終わることのテストを追加（#727）
//*  2026/12/13  玄人 幸道         アサーションを受ける GetAccessTokenByCodeAsync の、authMethod を受けない版を Cases に足し、CIBA の request_uri の版を外した（#788）
//*  2026/12/17  玄人 幸道         デバイス フローの、クライアント認証の方式を受ける版を Cases に足した（#810）
//*  2026/12/17  玄人 幸道         Cases を、呼ぶ URL を渡せる Calls から作るようにし、送り先の URL が https かを確かめるテストを足した（#806）
//*  2026/12/17  玄人 幸道         鍵・メタデータを取る口が、http の URL からは取らないことのテストを足し、DoesNotCheckHttps を SendAsync だけにした（#811）
//*  2026/12/17  玄人 幸道         [Obsolete] にした GetRegistrationEndpointAsync の呼び出しで、警告を抑えた（#812）
//*  2027/01/01  玄人 幸道         資格情報・トークンを送る口が、リダイレクトを辿った応答を例外にすることのテストを足した（#889）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security.Jwt;

namespace TestFramework.Authentication
{
    /// <summary>OAuth2AndOIDCClient（各口）と SAML2Metadata.GetAsync の、httpClient 引数の単体テスト</summary>
    /// <remarks>
    /// HttpClient を受ける口ごとに、同じ 3 つを確かめる。
    /// ・引数の HttpClient で送る（共有の HttpClient は使わない）
    /// ・引数が null なら、共有の HttpClient（OAuth2AndOIDCClient.HttpClient）で送る
    /// ・引数の HttpClient が失敗しても、共有には倒さない
    /// 口は <see cref="Cases"/> に足す（足した口が、3 つの確認に自動で入る）。
    /// </remarks>
    [TestFixture]
    public class OAuth2AndOIDCClientHttpClientTests
    {
        private static readonly Uri Endpoint = new Uri("https://op.example.com/endpoint");

        /// <summary>要求を数えて答える HttpMessageHandler（throwOnSend なら、通信の失敗を起こす）</summary>
        private sealed class CountingHandler : HttpMessageHandler
        {
            private readonly bool _throwOnSend;

            /// <summary>受けた要求の数</summary>
            private int _count = 0;

            public int Count { get { return Volatile.Read(ref this._count); } }

            public CountingHandler(bool throwOnSend)
            {
                this._throwOnSend = throwOnSend;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref this._count);

                if (this._throwOnSend)
                {
                    throw new HttpRequestException("rejected");
                }

                return Task.FromResult(StubHttp.Json(HttpStatusCode.OK, "{}"));
            }
        }

        /// <summary>HttpClient を受ける口（名前と、その口を、渡した URL と引数の HttpClient で呼ぶ処理）</summary>
        private static IEnumerable<KeyValuePair<string, Func<Uri, HttpClient, Task>>> Calls()
        {
            yield return Call("SendAsync", (u, c) => OAuth2AndOIDCClient.SendAsync(
                new HttpRequestMessage(HttpMethod.Get, u), c));
            yield return Call("GetUserInfoAsync", (u, c) => OAuth2AndOIDCClient.GetUserInfoAsync(u, "token", c));
            yield return Call("GetJwkSetAsync", (u, c) => OAuth2AndOIDCClient.GetJwkSetAsync(u, c));
            yield return Call("GetDiscoveryDocumentAsync", (u, c) => OAuth2AndOIDCClient.GetDiscoveryDocumentAsync(u, c));
#pragma warning disable CS0618 // [Obsolete] にした版の、振る舞いを変えていないことを確かめる（#812）
            yield return Call("GetRegistrationEndpointAsync", (u, c) => OAuth2AndOIDCClient.GetRegistrationEndpointAsync(u, c));
#pragma warning restore CS0618
            yield return Call("SAML2Metadata.GetAsync", (u, c) => SAML2Metadata.GetAsync(u.AbsoluteUri, "https://op.example.com", c));

            // ph2：ClientRegistration（DCR）
            yield return Call("RegisterClientAsync", (u, c) => OAuth2AndOIDCClient.RegisterClientAsync(u, "{}", "iat", c));
            yield return Call("ReadClientRegistrationAsync", (u, c) => OAuth2AndOIDCClient.ReadClientRegistrationAsync(u, "rat", c));
            yield return Call("UpdateClientRegistrationAsync", (u, c) => OAuth2AndOIDCClient.UpdateClientRegistrationAsync(u, "rat", "{}", c));
            yield return Call("DeleteClientRegistrationAsync", (u, c) => OAuth2AndOIDCClient.DeleteClientRegistrationAsync(u, "rat", c));

            // ph2：Grants
            yield return Call("GetAccessTokenByCodeAsync(secret)", (u, c) => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                u, "cid", "sec", "https://rp/cb", "code", Basic, c));
            yield return Call("GetAccessTokenByCodeAsync(PKCE)", (u, c) => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                u, "cid", "sec", "https://rp/cb", "code", "verifier", Post, c));
            yield return Call("GetAccessTokenByCodeAsync(assertion)", (u, c) => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                u, "https://rp/cb", "code", "assertion", c));
#pragma warning disable CS0618 // authMethod を受ける古い版（Obsolete。#788）
            yield return Call("GetAccessTokenByCodeAsync(assertion, authMethod)", (u, c) => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                u, "https://rp/cb", "code", "assertion", PrivateKeyJwt, c));
#pragma warning restore CS0618
            yield return Call("GetAccessTokenByCodeWithPkceAsync", (u, c) => OAuth2AndOIDCClient.GetAccessTokenByCodeWithPkceAsync(
                u, "https://rp/cb", "code", "verifier", "assertion", c));
            yield return Call("GetAccessTokenByCodeAsync(any method)", (u, c) => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                u, "cid", "sec", "assertion", "https://rp/cb", "code", "verifier", Post, c));
            yield return Call("ClientCredentialsGrantAsync", (u, c) => OAuth2AndOIDCClient.ClientCredentialsGrantAsync(
                u, "cid", "sec", "scope", c));
            yield return Call("ResourceOwnerPasswordCredentialsGrantAsync", (u, c) => OAuth2AndOIDCClient.ResourceOwnerPasswordCredentialsGrantAsync(
                u, "cid", "sec", "user", "pass", "scope", c));

            // ph2：TokenManagement
            yield return Call("UpdateAccessTokenByRefreshTokenAsync(secret)", (u, c) => OAuth2AndOIDCClient.UpdateAccessTokenByRefreshTokenAsync(
                u, "cid", "sec", "rt", c));
            yield return Call("UpdateAccessTokenByRefreshTokenAsync(any method)", (u, c) => OAuth2AndOIDCClient.UpdateAccessTokenByRefreshTokenAsync(
                u, "cid", "sec", "assertion", "rt", Post, c));
            yield return Call("RevokeTokenAsync(secret)", (u, c) => OAuth2AndOIDCClient.RevokeTokenAsync(
                u, "cid", "sec", "tok", "access_token", Basic, c));
            yield return Call("RevokeTokenAsync(any method)", (u, c) => OAuth2AndOIDCClient.RevokeTokenAsync(
                u, "cid", "sec", "assertion", "tok", "access_token", Post, c));
            yield return Call("IntrospectTokenAsync(secret)", (u, c) => OAuth2AndOIDCClient.IntrospectTokenAsync(
                u, "cid", "sec", "tok", "access_token", Basic, c));
            yield return Call("IntrospectTokenAsync(any method)", (u, c) => OAuth2AndOIDCClient.IntrospectTokenAsync(
                u, "cid", "sec", "assertion", "tok", "access_token", Post, c));

            // ph3：AuthZRequest（Request Object の預け先・PAR）
            yield return Call("RegisterRequestObjectAsync", (u, c) => OAuth2AndOIDCClient.RegisterRequestObjectAsync(u, "jwt", c));
            yield return Call("PushAuthorizationRequestAsync(string, secret)", (u, c) => OAuth2AndOIDCClient.PushAuthorizationRequestAsync(
                u, "jwt", "cid", "sec", Basic, c));
            yield return Call("PushAuthorizationRequestAsync(string, assertion)", (u, c) => OAuth2AndOIDCClient.PushAuthorizationRequestAsync(
                u, "jwt", "cid", "sec", "assertion", Post, c));
            yield return Call("PushAuthorizationRequestAsync(Dictionary, secret)", (u, c) => OAuth2AndOIDCClient.PushAuthorizationRequestAsync(
                u, new Dictionary<string, string> { { "scope", "openid" } }, "cid", "sec", Basic, c));
            yield return Call("PushAuthorizationRequestAsync(Dictionary, assertion)", (u, c) => OAuth2AndOIDCClient.PushAuthorizationRequestAsync(
                u, new Dictionary<string, string> { { "scope", "openid" } }, "cid", "sec", "assertion", Post, c));

            // ph3：DPoP
            yield return Call("SendWithDPoPAsync", (u, c) => OAuth2AndOIDCClient.SendWithDPoPAsync(
                () => new HttpRequestMessage(HttpMethod.Get, u), DPoPKey.Signer, DPoPKey.Public, null, c));
            yield return Call("TokenRequestWithDPoPAsync(public client)", (u, c) => OAuth2AndOIDCClient.TokenRequestWithDPoPAsync(
                u, new Dictionary<string, string> { { "grant_type", "authorization_code" } }, DPoPKey.Signer, DPoPKey.Public, c));
            yield return Call("TokenRequestWithDPoPAsync(client authentication)", (u, c) => OAuth2AndOIDCClient.TokenRequestWithDPoPAsync(
                u, new Dictionary<string, string> { { "grant_type", "authorization_code" } },
                "cid", "sec", "assertion", Post, DPoPKey.Signer, DPoPKey.Public, c));
            yield return Call("GetUserInfoAsync(DPoP)", (u, c) => OAuth2AndOIDCClient.GetUserInfoAsync(
                u, "tok", DPoPKey.Signer, DPoPKey.Public, c));

            // ph3：ExtensionGrants（JWT Bearer・Device AuthZ・CIBA）
            yield return Call("JwtBearerTokenFlowAsync", (u, c) => OAuth2AndOIDCClient.JwtBearerTokenFlowAsync(u, "assertion", c));
            yield return Call("DeviceAuthZRequestAsync(scope)", (u, c) => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(
                u, "cid", "scope", c));
            yield return Call("GetAccessTokenByDeviceAuthZAsync", (u, c) => OAuth2AndOIDCClient.GetAccessTokenByDeviceAuthZAsync(
                u, "cid", "device_code", c));
            yield return Call("DeviceAuthZRequestAsync(any method)", (u, c) => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(
                u, "cid", "sec", "assertion", "scope", Post, c));
            yield return Call("GetAccessTokenByDeviceAuthZAsync(any method)", (u, c) => OAuth2AndOIDCClient.GetAccessTokenByDeviceAuthZAsync(
                u, "cid", "sec", "assertion", "device_code", Post, c));
            yield return Call("CibaAuthZRequestAsync(secret)", (u, c) => OAuth2AndOIDCClient.CibaAuthZRequestAsync(
                u, "jwt", "cid", "sec", Basic, c));
            yield return Call("CibaAuthZRequestAsync(any method)", (u, c) => OAuth2AndOIDCClient.CibaAuthZRequestAsync(
                u, "jwt", "cid", "sec", "assertion", Post, c));
            yield return Call("GetAccessTokenByCibaAsync(secret)", (u, c) => OAuth2AndOIDCClient.GetAccessTokenByCibaAsync(
                u, "cid", "sec", "auth_req_id", Basic, c));
            yield return Call("GetAccessTokenByCibaAsync(any method)", (u, c) => OAuth2AndOIDCClient.GetAccessTokenByCibaAsync(
                u, "cid", "sec", "assertion", "auth_req_id", Post, c));
        }

        /// <summary>DPoP の鍵（ES256。署名器と公開鍵。1 回だけ作る）</summary>
        private static class DPoPKey
        {
            public static readonly JWS Signer;
            public static readonly JObject Public;

            static DPoPKey()
            {
                JObject priv;

                using (ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256))
                {
                    priv = JObject.Parse(new EccPrivateKeyConverter().ParamToJwk(ecdsa.ExportParameters(true)));
                }

                Public = JwkOperator.ToPublic(priv);
                Signer = JwsFactory.CreateFromPrivateJwk("ES256", priv);
            }
        }

        private const OAuth2AndOIDCEnum.AuthMethods Basic = OAuth2AndOIDCEnum.AuthMethods.client_secret_basic;
        private const OAuth2AndOIDCEnum.AuthMethods Post = OAuth2AndOIDCEnum.AuthMethods.client_secret_post;
        private const OAuth2AndOIDCEnum.AuthMethods PrivateKeyJwt = OAuth2AndOIDCEnum.AuthMethods.private_key_jwt;

        private static KeyValuePair<string, Func<Uri, HttpClient, Task>> Call(string name, Func<Uri, HttpClient, Task> call)
        {
            return new KeyValuePair<string, Func<Uri, HttpClient, Task>>(name, call);
        }

        /// <summary>HttpClient を受ける口（Endpoint で呼ぶ）</summary>
        private static IEnumerable<TestCaseData> Cases()
        {
            foreach (KeyValuePair<string, Func<Uri, HttpClient, Task>> kv in Calls())
            {
                Func<Uri, HttpClient, Task> call = kv.Value;
                yield return new TestCaseData((Func<HttpClient, Task>)(c => call(Endpoint, c))).SetName("HttpClientArgument_" + kv.Key);
            }
        }

        /// <summary>送り先の URL が https かを確かめない口（汎用の SendAsync。利用者が組み立てた要求を送る。#806）</summary>
        private static readonly HashSet<string> NotCheckingHttps = new HashSet<string> { "SendAsync" };

        /// <summary>
        /// 鍵・メタデータを取る口（GetStringAsync）。取得元の URL が https でなければ、例外にせず、取りに行かずに空を返す（#811）。
        /// </summary>
        private static readonly HashSet<string> FetchingPorts = new HashSet<string>
        {
            "GetJwkSetAsync", "GetDiscoveryDocumentAsync", "GetRegistrationEndpointAsync", "SAML2Metadata.GetAsync",
        };

        /// <summary>口の一覧から、条件に合う口を選ぶ</summary>
        private static IEnumerable<TestCaseData> HttpsCases(Func<string, bool> filter, string prefix)
        {
            foreach (KeyValuePair<string, Func<Uri, HttpClient, Task>> kv in Calls())
            {
                if (filter(kv.Key))
                {
                    yield return new TestCaseData(kv.Value).SetName(prefix + kv.Key);
                }
            }
        }

        /// <summary>送る口（資格情報・トークンを送る。http なら ArgumentException。#806）か</summary>
        private static bool IsSendingPort(string name)
        {
            return !NotCheckingHttps.Contains(name) && !FetchingPorts.Contains(name);
        }

        private static IEnumerable<TestCaseData> CheckingHttpsCases() { return HttpsCases(IsSendingPort, "RequiresHttps_"); }

        private static IEnumerable<TestCaseData> FetchingHttpsCases() { return HttpsCases(FetchingPorts.Contains, "FetchRequiresHttps_"); }

        private static IEnumerable<TestCaseData> AllowingHttpsCases()
        {
            return HttpsCases(name => !NotCheckingHttps.Contains(name), "AllowsHttpsAndLoopback_");
        }

        private static IEnumerable<TestCaseData> SharedHttpClientCases() { return HttpsCases(IsSendingPort, "RequiresHttps_SharedHttpClient_"); }

        private static IEnumerable<TestCaseData> NotCheckingHttpsCases() { return HttpsCases(NotCheckingHttps.Contains, "DoesNotCheckHttps_"); }

        private static IEnumerable<TestCaseData> SendingRedirectedCases() { return HttpsCases(IsSendingPort, "RejectsRedirected_"); }

        /// <summary>口を呼んで待つ。投げた例外（同期でも、Task の失敗でも）を返す。投げなければ null</summary>
        private static Exception Run(Func<Uri, HttpClient, Task> call, Uri uri, HttpClient client)
        {
            try
            {
                call(uri, client).Wait();
                return null;
            }
            catch (AggregateException ex)
            {
                return ex.InnerException;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }

        [SetUp]
        public void SetUp()
        {
            SAML2Metadata.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            SAML2Metadata.Clear();
        }

        /// <summary>引数の HttpClient で送り、共有の HttpClient は使わない。</summary>
        [Test, TestCaseSource(nameof(Cases))]
        [Basis("#719（取りに行く・送る HttpClient は、引数 → 共有の OAuth2AndOIDCClient.HttpClient の順に決める）")]
        public void UsesArgument(Func<HttpClient, Task> call)
        {
            CountingHandler arg = new CountingHandler(false);

            using (StubHttp shared = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                call(new HttpClient(arg, false)).Wait();

                Assert.That(arg.Count, Is.EqualTo(1), "引数の HttpClient で送る");
                Assert.That(shared.Requests.Count, Is.EqualTo(0), "共有の HttpClient は使わない");
            }
        }

        /// <summary>引数が null なら、共有の HttpClient（従来どおり）。</summary>
        [Test, TestCaseSource(nameof(Cases))]
        [Basis("#719（引数が null なら、今どおり共有の OAuth2AndOIDCClient.HttpClient）")]
        public void NullUsesShared(Func<HttpClient, Task> call)
        {
            using (StubHttp shared = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                call(null).Wait();

                Assert.That(shared.Requests.Count, Is.EqualTo(1), "null なら共有で送る");
            }
        }

        /// <summary>引数の HttpClient が失敗しても、共有には倒さない（絞った行き先を、共有で迂回しない）。</summary>
        [Test, TestCaseSource(nameof(Cases))]
        [Basis("設計：RemoteJwkSetStore.HttpClient の remarks（設定した HttpClient が失敗しても、共有には倒さない。#707・#718）を、各口の引数にも適用（#719）")]
        public void FailureDoesNotFallBack(Func<HttpClient, Task> call)
        {
            CountingHandler arg = new CountingHandler(true);

            using (StubHttp shared = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                try
                {
                    // 失敗の扱いは口ごとに違う（取得の口は空文字、送信の口は例外）。ここでは、どちらでもよい。
                    call(new HttpClient(arg, false)).Wait();
                }
                catch (AggregateException)
                {
                }

                Assert.That(arg.Count, Is.EqualTo(1), "引数の HttpClient で送ろうとした");
                Assert.That(shared.Requests.Count, Is.EqualTo(0), "共有には倒さない");
            }
        }

        /// <summary>
        /// 資格情報・トークンを送る口は、送り先の URL が https でなければ、送らずに ArgumentException（#806）。
        /// 大文字の HTTP・ループバックに見えるだけの名前（localhost.example.com）・ポートを付けた http も断る。
        /// </summary>
        [Test, TestCaseSource(nameof(CheckingHttpsCases))]
        [Basis("RFC 6749 10.3・10.4・10.8（アクセス トークン・リフレッシュ トークン・資格情報は、TLS で送る）")]
        [Basis("RFC 6750 5.3（Bearer トークンを送る要求は、常に TLS を使う）")]
        [Basis("RFC 7009 2（取り消しのエンドポイントの URL が HTTPS であることを、クライアントが確かめる）")]
        [Basis("#806")]
        public void RequiresHttps(Func<Uri, HttpClient, Task> call)
        {
            foreach (string url in new string[]
            {
                "http://op.example.com/endpoint", "HTTP://op.example.com/endpoint", "http://op.example.com:443/endpoint",
                "http://localhost.example.com/endpoint", "http://10.0.0.1/endpoint",
            })
            {
                CountingHandler arg = new CountingHandler(false);
                Exception ex = Run(call, new Uri(url), new HttpClient(arg, false));

                Assert.That(ex, Is.InstanceOf<ArgumentException>(), url);
                Assert.That(arg.Count, Is.EqualTo(0), "送らない：" + url);
            }
        }

        /// <summary>
        /// 確かめる口も、https と、ループバックの http（localhost・127.0.0.0/8・[::1]）には送る（開発と試験のため。#806）。
        /// 鍵・メタデータを取る口も、同じ URL からは取る（#811）。
        /// </summary>
        [Test, TestCaseSource(nameof(AllowingHttpsCases))]
        [Basis("設計：OAuth2AndOIDCParams.RequireHttps の remarks（ループバックの http は通す。UriOperator.IsHttpsOrLoopback）")]
        [Basis("#806")]
        public void AllowsHttpsAndLoopback(Func<Uri, HttpClient, Task> call)
        {
            foreach (string url in new string[]
            {
                "https://op.example.com/endpoint", "HTTPS://op.example.com:8443/endpoint",
                "http://localhost/endpoint", "http://LOCALHOST:5000/endpoint", "http://127.0.0.1:5000/endpoint",
                "http://127.0.0.2/endpoint", "http://[::1]:5000/endpoint",
            })
            {
                CountingHandler arg = new CountingHandler(false);
                Exception ex = Run(call, new Uri(url), new HttpClient(arg, false));

                Assert.That(ex, Is.Not.InstanceOf<ArgumentException>(), url);
                Assert.That(arg.Count, Is.EqualTo(1), "送る：" + url);
            }
        }

        /// <summary>
        /// 鍵・メタデータを取る口は、取得元の URL が https でなければ、取りに行かない（#811）。
        /// 例外にはしない（取得の口は、取れなくても例外にしない約束。取れなかったときと同じ、空・null を返す）。
        /// 引数の HttpClient でも、共有の HttpClient（引数が null）でも同じ。
        /// 2026/12/17（#806）までは、http の URL からも取っていた（DoesNotCheckHttps に入れていた）。
        /// </summary>
        [Test, TestCaseSource(nameof(FetchingHttpsCases))]
        [Basis("OIDC Discovery 7.1（メタデータの取得は TLS で守る MUST）・3（jwks_uri は https の MUST）")]
        [Basis("RFC 8414 2（jwks_uri は https の MUST）・6.1（7.1 と同じ）")]
        [Basis("SAML Metadata 2.0 4（メタデータの取得は、サーバ認証と完全性を守る仕組み（TLS）で守る SHOULD）")]
        [Basis("#811")]
        public void FetchRequiresHttps(Func<Uri, HttpClient, Task> call)
        {
            foreach (string url in new string[]
            {
                "http://op.example.com/endpoint", "HTTP://op.example.com/endpoint", "http://localhost.example.com/endpoint",
            })
            {
                CountingHandler arg = new CountingHandler(false);
                Exception ex = Run(call, new Uri(url), new HttpClient(arg, false));

                Assert.That(ex, Is.Null, "例外にしない：" + url);
                Assert.That(arg.Count, Is.EqualTo(0), "取りに行かない：" + url);
            }

            using (StubHttp shared = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                Assert.That(Run(call, new Uri("http://op.example.com/endpoint"), null), Is.Null, "共有：例外にしない");
                Assert.That(shared.Requests.Count, Is.EqualTo(0), "共有：取りに行かない");
            }
        }

        /// <summary>
        /// 鍵・メタデータを取る口は、http の URL では、空の本文・null を返す（取れなかったときと同じ。#811）。
        /// </summary>
        [Test]
        [Basis("設計：OAuth2AndOIDCClient.GetStringAsync の remarks（取得元が https でなければ、取りに行かずに空文字を返す。#811）")]
        public void FetchRequiresHttps_ReturnsEmpty()
        {
            Uri plain = new Uri("http://op.example.com/endpoint");
            CountingHandler arg = new CountingHandler(false);
            HttpClient client = new HttpClient(arg, false);

            Assert.That(OAuth2AndOIDCClient.GetJwkSetAsync(plain, client).Result, Is.Empty);
            Assert.That(OAuth2AndOIDCClient.GetDiscoveryDocumentAsync(plain, client).Result, Is.Empty);
#pragma warning disable CS0618 // [Obsolete] にした版の、振る舞いを変えていないことを確かめる（#812）
            Assert.That(OAuth2AndOIDCClient.GetRegistrationEndpointAsync(plain, client).Result, Is.Empty);
#pragma warning restore CS0618
            Assert.That(SAML2Metadata.GetAsync(plain.AbsoluteUri, "https://op.example.com", client).Result, Is.Null);
            Assert.That(arg.Count, Is.EqualTo(0));
        }

        /// <summary>
        /// 汎用の SendAsync は、http の URL でも送る（#806 では確かめない）。
        /// </summary>
        [Test, TestCaseSource(nameof(NotCheckingHttpsCases))]
        [Basis("設計：OAuth2AndOIDCClient.SendAsync(HttpRequestMessage, HttpClient) の remarks（送り先の URL が https かは確かめない。#806）")]
        public void DoesNotCheckHttps(Func<Uri, HttpClient, Task> call)
        {
            CountingHandler arg = new CountingHandler(false);
            Exception ex = Run(call, new Uri("http://op.example.com/endpoint"), new HttpClient(arg, false));

            Assert.That(ex, Is.Null);
            Assert.That(arg.Count, Is.EqualTo(1), "送る");
        }

        /// <summary>
        /// 資格情報・トークンを送る口は、HttpClient がリダイレクトを辿った応答（応答の RequestMessage.RequestUri が、送った URL と違う）を受けたら、
        /// InvalidOperationException にする（辿った先が作った応答を、送り先の応答として使わない。#889）。
        /// 別のホスト・同じホストの別のパス・http への降格のどれも。辿っていない応答（同じ URL）は、AllowsHttpsAndLoopback が確かめる。
        /// </summary>
        [Test, TestCaseSource(nameof(SendingRedirectedCases))]
        [Basis("設計：OAuth2AndOIDCClient の SendCoreAsync（private）の remarks（HttpClient がリダイレクトを辿った応答を受けたら、InvalidOperationException にする）")]
        [Basis("#889")]
        public void RejectsRedirected(Func<Uri, HttpClient, Task> call)
        {
            foreach (string landed in new string[]
            {
                "https://evil.example.com/endpoint", "https://op.example.com/other", "http://op.example.com/endpoint",
            })
            {
                RedirectedHandler handler = new RedirectedHandler(new Uri(landed));
                Exception ex = Run(call, Endpoint, new HttpClient(handler, false));

                Assert.That(ex, Is.InstanceOf<InvalidOperationException>(), landed);
                Assert.That(handler.Count, Is.EqualTo(1), "送った（辿ったのは HttpClient）：" + landed);
            }

            using (StubHttp shared = new StubHttp((req, body) =>
            {
                HttpResponseMessage res = StubHttp.Json(HttpStatusCode.OK, "{}");
                res.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://evil.example.com/endpoint");
                return res;
            }))
            {
                Assert.That(Run(call, Endpoint, null), Is.InstanceOf<InvalidOperationException>(), "共有の HttpClient でも");
            }
        }

        /// <summary>辿った先の URL を、応答の RequestMessage に書いて答える HttpMessageHandler（HttpClientHandler が辿ったときの形）</summary>
        private sealed class RedirectedHandler : HttpMessageHandler
        {
            private readonly Uri _landed;
            private int _count = 0;

            public int Count { get { return Volatile.Read(ref this._count); } }

            public RedirectedHandler(Uri landed)
            {
                this._landed = landed;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Interlocked.Increment(ref this._count);
                HttpResponseMessage res = StubHttp.Json(HttpStatusCode.OK, "{}");
                res.RequestMessage = new HttpRequestMessage(request.Method, this._landed);
                return Task.FromResult(res);
            }
        }

        /// <summary>
        /// 要求の URL が相対なら、HttpClient の BaseAddress と合わせた URL で確かめる（#806）。
        /// BaseAddress が http なら断り、https なら送る。
        /// </summary>
        [Test]
        [Basis("設計：OAuth2AndOIDCClient の RequireHttps（private）の remarks（相対なら、HttpClient の BaseAddress と合わせて見る）")]
        [Basis("#806")]
        public void RequiresHttps_RelativeUri()
        {
            Func<Uri, HttpClient, Task> call = (u, c) => OAuth2AndOIDCClient.GetUserInfoAsync(u, "token", c);
            Uri relative = new Uri("userinfo", UriKind.Relative);

            CountingHandler plain = new CountingHandler(false);
            Exception ex = Run(call, relative, new HttpClient(plain, false) { BaseAddress = new Uri("http://op.example.com/") });
            Assert.That(ex, Is.InstanceOf<ArgumentException>(), "BaseAddress が http");
            Assert.That(plain.Count, Is.EqualTo(0));

            CountingHandler tls = new CountingHandler(false);
            ex = Run(call, relative, new HttpClient(tls, false) { BaseAddress = new Uri("https://op.example.com/") });
            Assert.That(ex, Is.Null, "BaseAddress が https");
            Assert.That(tls.Count, Is.EqualTo(1));
        }

        /// <summary>
        /// 要求の URL が無い（null）なら、HttpClient の BaseAddress で確かめる（#806）。
        /// </summary>
        [Test]
        [Basis("設計：OAuth2AndOIDCClient の RequireHttps（private）の remarks（相対なら、HttpClient の BaseAddress と合わせて見る）")]
        [Basis("#806")]
        public void RequiresHttps_NullUriUsesBaseAddress()
        {
            Func<Uri, HttpClient, Task> call = (u, c) => OAuth2AndOIDCClient.GetUserInfoAsync(u, "token", c);

            CountingHandler plain = new CountingHandler(false);
            Exception ex = Run(call, null, new HttpClient(plain, false) { BaseAddress = new Uri("http://op.example.com/userinfo") });
            Assert.That(ex, Is.InstanceOf<ArgumentException>(), "BaseAddress が http");
            Assert.That(plain.Count, Is.EqualTo(0));

            CountingHandler tls = new CountingHandler(false);
            ex = Run(call, null, new HttpClient(tls, false) { BaseAddress = new Uri("https://op.example.com/userinfo") });
            Assert.That(ex, Is.Null, "BaseAddress が https");
            Assert.That(tls.Count, Is.EqualTo(1));
        }

        /// <summary>
        /// 引数の HttpClient が null なら、共有の HttpClient（OAuth2AndOIDCClient.HttpClient）で送るときも、同じく確かめる（#806）。
        /// http なら送らず、相対の URL は共有の HttpClient の BaseAddress と合わせて見る。https には送る。
        /// 相対の URL では、DPoP の口は証明の htu を作れずに、送る前に InvalidOperationException になる（#806 の前から）。
        /// どちらの例外でも、送らないことを見る。
        /// </summary>
        [Test, TestCaseSource(nameof(SharedHttpClientCases))]
        [Basis("RFC 6750 5.3（Bearer トークンを送る要求は、常に TLS を使う）")]
        [Basis("#806")]
        public void RequiresHttps_SharedHttpClient(Func<Uri, HttpClient, Task> call)
        {
            using (StubHttp shared = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                Assert.That(Run(call, new Uri("http://op.example.com/endpoint"), null), Is.InstanceOf<ArgumentException>(), "http");
                Assert.That(shared.Requests.Count, Is.EqualTo(0), "http には送らない");

                Assert.That(Run(call, Endpoint, null), Is.Null, "https");
                Assert.That(shared.Requests.Count, Is.EqualTo(1), "https には送る");
            }

            using (StubHttp shared = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                OAuth2AndOIDCClient.HttpClient.BaseAddress = new Uri("http://op.example.com/");
                Assert.That(Run(call, new Uri("endpoint", UriKind.Relative), null),
                    Is.InstanceOf<ArgumentException>().Or.InstanceOf<InvalidOperationException>(), "相対：BaseAddress が http");
                Assert.That(shared.Requests.Count, Is.EqualTo(0), "相対：http には送らない");
            }
        }

        /// <summary>
        /// 続きを実行しない同期コンテキスト（要求のスレッドを .Result・.Wait() で塞いだ、net48 の ASP.NET の見立て）。
        /// 投げられた続きは捨てる（塞がれたスレッドでは、どのみち実行されない）。
        /// </summary>
        private sealed class BlockedContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback d, object state)
            {
            }

            public override void Send(SendOrPostCallback d, object state)
            {
            }
        }

        /// <summary>応答を、呼び出し元のコンテキストに戻らずに、非同期に返す HttpMessageHandler</summary>
        private sealed class AsyncHandler : HttpMessageHandler
        {
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                // 非同期に終わらせる（同期で終わると、await が続きを投げないので、確かめたいことが起きない）
                await Task.Delay(10, cancellationToken).ConfigureAwait(false);
                return StubHttp.Json(HttpStatusCode.OK, "{}");
            }
        }

        /// <summary>
        /// 続きを実行しない同期コンテキストの上で、口を呼んで同期で待っても、終わる（#727）。
        /// ライブラリの中の await が ConfigureAwait(false) を付けていないと、続きが呼び出し元のコンテキストに戻ろうとして、
        /// 同期で待つ呼び出し元（net48 の Web Forms・MVC から .Result で待つなど）と待ち合い、終わらない（デッドロック）。
        /// 2026/12/02 まで、GetAccessTokenByCodeAsync（HttpClient を受ける 3 つ）・GetAccessTokenByCodeWithPkceAsync が当たっていた。
        /// 応答の中身は口ごとに違い、失敗（例外）で終わる口もある。ここでは、終わることだけを見る。
        /// </summary>
        [Test, TestCaseSource(nameof(Cases))]
        [Basis("#727（ライブラリの中の await は ConfigureAwait(false) を付け、同期で待つ呼び出し元と待ち合わない）")]
        public void DoesNotDeadlockOnBlockedContext(Func<HttpClient, Task> call)
        {
            HttpClient client = new HttpClient(new AsyncHandler(), true);

            Thread caller = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(new BlockedContext());

                try
                {
                    call(client).Wait();
                }
                catch (Exception)
                {
                    // 失敗で終わる口もある（終わることだけを見る）。
                    // AggregateException に限らない：Task を返す前に同期で投げる口が足されても、このスレッドで未処理にしない（テスト ホストを落とさない）
                }
            });

            // 終わらなければ、このスレッドは残る（テストの実行を止めないよう、背景のスレッドにする）
            caller.IsBackground = true;
            caller.Start();

            Assert.That(caller.Join(TimeSpan.FromSeconds(10)), Is.True,
                "同期で待つ呼び出し元と待ち合って、終わらない（ConfigureAwait(false) の付け忘れ）");
        }

        /// <summary>要求の本文を控え、順に決めた応答を返す HttpMessageHandler</summary>
        private sealed class ScriptedHandler : HttpMessageHandler
        {
            private readonly Func<int, HttpResponseMessage> _respond;

            /// <summary>受けた要求の本文</summary>
            public List<string> Bodies = new List<string>();

            public ScriptedHandler(Func<int, HttpResponseMessage> respond)
            {
                this._respond = respond;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                this.Bodies.Add(request.Content == null ? null : await request.Content.ReadAsStringAsync());
                return this._respond(this.Bodies.Count);
            }
        }

        /// <summary>
        /// SendWithDPoPAsync：use_dpop_nonce で断られたときの送り直しも、引数の HttpClient で行う（共有には倒さない）。
        /// 送り直しが共有に倒れる退行を捕まえる。#719 のレビュー
        /// </summary>
        [Test]
        [Basis("RFC 9449 8（use_dpop_nonce で断られたら、受け取った nonce を入れて送り直す）")]
        [Basis("設計：OAuth2AndOIDCClient.SendWithDPoPAsync（HttpClient 引数）の remarks（nonce の送り直しも、同じ HttpClient で行う）")]
        public void SendWithDPoPAsync_NonceRetry_UsesArgument()
        {
            // nonce は、オリジンごとに static に覚えられる。ほかのテストと干渉しないよう、このテストだけのオリジンを使う。
            Uri uri = new Uri("https://dpop-" + Guid.NewGuid().ToString("N") + ".example.com/token");

            ScriptedHandler arg = new ScriptedHandler(n =>
            {
                if (n == 1)
                {
                    HttpResponseMessage first = StubHttp.Json(HttpStatusCode.BadRequest, "{\"error\":\"use_dpop_nonce\"}");
                    first.Headers.TryAddWithoutValidation("DPoP-Nonce", "n1");
                    return first;
                }

                return StubHttp.Json(HttpStatusCode.OK, "{}");
            });

            using (StubHttp shared = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                HttpResponseMessage res = OAuth2AndOIDCClient.SendWithDPoPAsync(
                    () => new HttpRequestMessage(HttpMethod.Post, uri), DPoPKey.Signer, DPoPKey.Public, null,
                    new HttpClient(arg, false)).Result;

                Assert.That(res.StatusCode, Is.EqualTo(HttpStatusCode.OK), "送り直した 2 回目の応答");
                Assert.That(arg.Bodies.Count, Is.EqualTo(2), "引数の HttpClient で、断られた分と送り直した分");
                Assert.That(shared.Requests.Count, Is.EqualTo(0), "送り直しも、共有には倒さない");
            }
        }

        /// <summary>
        /// DeviceAuthZRequestAsync（HttpClient 引数）：scope に null を渡すと、scope を受けない版と同じ本文（client_id だけ）になる。
        /// scope を受けない版に HttpClient 版を足していない代わりの確認。#719 のレビュー
        /// </summary>
        [Test]
        [Basis("RFC 8628 3.1（scope は任意）")]
        [Basis("設計：OAuth2AndOIDCClient.DeviceAuthZRequestAsync（HttpClient 引数）の remarks（scope に null を渡せば、scope を送らない）")]
        public void DeviceAuthZRequestAsync_NullScope_SendsClientIdOnly()
        {
            ScriptedHandler arg = new ScriptedHandler(n => StubHttp.Json(HttpStatusCode.OK, "{}"));

            OAuth2AndOIDCClient.DeviceAuthZRequestAsync(Endpoint, "cid", null, new HttpClient(arg, false)).Wait();

            Assert.That(arg.Bodies, Is.EqualTo(new List<string> { "client_id=cid" }));
        }

        /// <summary>SendAsync(HttpRequestMessage, HttpClient)：request が null なら ArgumentNullException（従来の版と同じ）。</summary>
        [Test]
        [Basis("設計：OAuth2AndOIDCClient.SendAsync（request が null なら ArgumentNullException。従来の版と同じ）")]
        public void SendAsync_NullRequest()
        {
            Assert.That(() => OAuth2AndOIDCClient.SendAsync(null, new HttpClient(new CountingHandler(false), false)).GetAwaiter().GetResult(),
                Throws.TypeOf<ArgumentNullException>());
        }
    }
}
