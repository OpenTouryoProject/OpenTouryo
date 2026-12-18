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
//* クラス名        ：MetadataAndRegistrationRequirementTests
//* クラス日本語名  ：動的登録・メタデータ・RemoteJwkSetStore の要求の一覧（ANALYSIS.requirement.md）の隙間を埋める単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/14  玄人 幸道         新規作成（#756）
//*  2026/12/17  玄人 幸道         discovery の URL と Issuer の組の確かめ・Issuer だけを受ける口のテストを追加。Issuer_ComparedCodePointByCodePoint の discovery の URL を、期待する Issuer から作るようにした。[Obsolete] の版の警告を抑えた（#812）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security.Jwt;

namespace TestFramework.Authentication
{
    /// <summary>動的登録・メタデータ・RemoteJwkSetStore の要求の一覧（ANALYSIS.requirement.md）の隙間を埋める単体テスト</summary>
    /// <remarks>
    /// **要求の一覧（Framework/Authentication/ANALYSIS.requirement.md の 5 節）で「無い」だった行**を、ここで測る（#756）。
    /// 根拠（[Basis]）には、仕様の節と、一覧の行の ID（OTR-REQ-…）を並べる。
    /// 既に測っている行は、それぞれのテスト（RemoteJwkSetStoreTests・OAuth2AndOIDCClientTests など）が受け持つ。
    /// HTTP は StubHttp で差し替える（ネットワークに出ない）。
    /// </remarks>
    [TestFixture]
    public class MetadataAndRegistrationRequirementTests
    {
        private const string Issuer = "https://op.example.com";
        private const string Discovery = "https://op.example.com/.well-known/openid-configuration";
        private const string JwksUri = "https://op.example.com/jwks";

        /// <summary>前処理（キャッシュを空にする）</summary>
        [SetUp]
        public void SetUp()
        {
            RemoteJwkSetStore.Clear();
            RemoteJwkSetStore.MinRefetchInterval = TimeSpan.FromMinutes(1);
            RemoteJwkSetStore.HttpClient = null;
        }

        /// <summary>後処理</summary>
        [TearDown]
        public void TearDown()
        {
            RemoteJwkSetStore.Clear();
            RemoteJwkSetStore.MinRefetchInterval = TimeSpan.FromMinutes(1);
            RemoteJwkSetStore.HttpClient = null;
        }

        /// <summary>公開鍵（kid 付き）を作る</summary>
        private static JObject CreateJwk()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                return JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(rsa.ExportParameters(false)));
            }
        }

        /// <summary>discovery（issuer を指定）と jwks_uri に答える</summary>
        private static StubHttp Server(string issuer, JObject jwk)
        {
            string jwks = new JObject(new JProperty("keys", new JArray(jwk))).ToString();

            return new StubHttp((req, body) =>
            {
                if (req.RequestUri.AbsolutePath.EndsWith(OAuth2AndOIDCConst.WellKnownOpenIdConfiguration, StringComparison.Ordinal))
                {
                    return StubHttp.Json(HttpStatusCode.OK,
                        new JObject(new JProperty("issuer", issuer), new JProperty("jwks_uri", JwksUri),
                        new JProperty("registration_endpoint", "https://op.example.com/register")).ToString());
                }

                if (req.RequestUri.AbsoluteUri == JwksUri)
                {
                    return StubHttp.Json(HttpStatusCode.OK, jwks);
                }

                return StubHttp.Json(HttpStatusCode.OK, "{}");
            });
        }

        #region 動的登録（RFC 7591・RFC 7592）

        /// <summary>
        /// 登録の設定の口への要求（読む・直す・消す）は、どれも registration access token を Bearer で付ける。
        /// 登録の要求も、initial access token を Bearer で付ける。
        /// </summary>
        [Test]
        [Basis("RFC 7592 2（クライアントは、設定の口へのすべての呼び出しで、registration access token を RFC 6750 の Bearer トークンとして使わなければならない）")]
        [Basis("RFC 7591 3（登録の口は、initial access token を OAuth 2.0 のアクセス トークンの形で受けてよい）・RFC 6750 2.1（アクセス トークンは Authorization: Bearer で送る）")]
        [Basis("OTR-REQ-RFC7592-2-1")]
        public void Registration_BearerOnEveryCall()
        {
            Uri clientUri = new Uri("https://op.example.com/register/c1");

            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                OAuth2AndOIDCClient.RegisterClientAsync(new Uri("https://op.example.com/register"), "{}", "iat01").Wait();
                OAuth2AndOIDCClient.ReadClientRegistrationAsync(clientUri, "rat01").Wait();
                OAuth2AndOIDCClient.UpdateClientRegistrationAsync(clientUri, "rat01", "{\"client_id\":\"c1\"}").Wait();
                OAuth2AndOIDCClient.DeleteClientRegistrationAsync(clientUri, "rat01").Wait();

                Assert.That(http.Requests.Count, Is.EqualTo(4));
                Assert.That(http.Requests[0].Item1.Headers.Authorization.ToString(), Is.EqualTo("Bearer iat01"), "登録");

                string[] names = { "", "読む（GET）", "直す（PUT）", "消す（DELETE）" };
                for (int i = 1; i < 4; i++)
                {
                    Assert.That(http.Requests[i].Item1.Headers.Authorization.ToString(), Is.EqualTo("Bearer rat01"), names[i]);
                }
            }
        }

        /// <summary>
        /// 登録の設定の口（registration_client_uri）へは、受けた URL をそのまま使う（クエリも含めて、組み立て直さない）。
        /// </summary>
        [Test]
        [Basis("RFC 7592 付録 B（クライアントは、サーバが与えた URL をそのまま使い、部品から組み立ててはならない）")]
        [Basis("OTR-REQ-RFC7592-B-1")]
        public void Registration_ClientUriUsedAsGiven()
        {
            const string given = "https://op.example.com/reg/c1?tenant=t1&x=%2Fa";
            Uri clientUri = new Uri(given);

            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                OAuth2AndOIDCClient.ReadClientRegistrationAsync(clientUri, "rat01").Wait();
                OAuth2AndOIDCClient.UpdateClientRegistrationAsync(clientUri, "rat01", "{}").Wait();
                OAuth2AndOIDCClient.DeleteClientRegistrationAsync(clientUri, "rat01").Wait();

                foreach (Tuple<HttpRequestMessage, string> r in http.Requests)
                {
                    Assert.That(r.Item1.RequestUri.OriginalString, Is.EqualTo(given), r.Item1.Method.Method);
                }
            }
        }

        #endregion

        #region メタデータ（RFC 8414・OIDC Discovery）と RemoteJwkSetStore

        /// <summary>
        /// メタデータ（discovery）は GET で取る（GetDiscoveryDocumentAsync・GetRegistrationEndpointAsync・RemoteJwkSetStore）。
        /// </summary>
        [Test]
        [Basis("OIDC Discovery 4.1（OP の設定は、HTTP の GET で取らなければならない）")]
        [Basis("RFC 8414 3.1（認可サーバのメタデータは、HTTP の GET で問い合わせなければならない）")]
        [Basis("OTR-REQ-OIDCDISC-4.1-1")]
        public void Metadata_FetchedWithGet()
        {
            JObject jwk = MetadataAndRegistrationRequirementTests.CreateJwk();

            using (StubHttp http = MetadataAndRegistrationRequirementTests.Server(Issuer, jwk))
            {
                OAuth2AndOIDCClient.GetDiscoveryDocumentAsync(new Uri(Discovery)).Wait();
#pragma warning disable CS0618 // [Obsolete] にした版の、振る舞いを変えていないことを確かめる（#812）
                OAuth2AndOIDCClient.GetRegistrationEndpointAsync(new Uri(Discovery)).Wait();
#pragma warning restore CS0618
                Assert.That(RemoteJwkSetStore.GetJwkByDiscoveryAsync(Discovery, Issuer, (string)jwk["kid"]).Result, Is.Not.Null);

                Assert.That(http.Requests.Count, Is.EqualTo(4), "discovery 3 回と jwks_uri 1 回");

                foreach (Tuple<HttpRequestMessage, string> r in http.Requests)
                {
                    Assert.That(r.Item1.Method, Is.EqualTo(HttpMethod.Get), r.Item1.RequestUri.AbsoluteUri);
                }
            }
        }

        /// <summary>
        /// discovery の issuer と期待する Issuer は、符号位置ごとの一致で比べる。
        /// 大文字小文字の違い・Unicode の正規化（NFC と NFD）の違い・末尾の "/" の違いは、別の値として鍵を使わない。
        /// </summary>
        /// <param name="documentIssuer">discovery の issuer</param>
        /// <param name="expectedIssuer">期待する Issuer</param>
        [TestCase("https://OP.example.com", "https://op.example.com")]
        [TestCase("https://op.example.com/café", "https://op.example.com/café")]
        [TestCase("https://op.example.com/café", "https://op.example.com/café")]
        [TestCase("https://op.example.com/", "https://op.example.com")]
        [Basis("OIDC Discovery 5（JSON の文字列との比較は、Unicode の正規化をせず、符号位置ごとの一致で行う）")]
        [Basis("RFC 8414 4（同じ）")]
        [Basis("OIDC Discovery 4.3（返った issuer は、取得に使った Issuer と同じでなければならない）")]
        [Basis("OTR-REQ-OIDCDISC-5-1")]
        public void Issuer_ComparedCodePointByCodePoint(string documentIssuer, string expectedIssuer)
        {
            JObject jwk = MetadataAndRegistrationRequirementTests.CreateJwk();

            // discovery の URL は、期待する Issuer から作る（パスを持つ Issuer の URL は、ホストから作ったものと違う。#812）
            string discovery = RemoteJwkSetStore.DiscoveryUrlOfIssuer(expectedIssuer);

            using (StubHttp http = MetadataAndRegistrationRequirementTests.Server(documentIssuer, jwk))
            {
                Assert.That(RemoteJwkSetStore.GetJwkByDiscoveryAsync(discovery, expectedIssuer, (string)jwk["kid"]).Result, Is.Null);
            }

            RemoteJwkSetStore.Clear();

            using (StubHttp http = MetadataAndRegistrationRequirementTests.Server(expectedIssuer, jwk))
            {
                Assert.That(RemoteJwkSetStore.GetJwkByDiscoveryAsync(discovery, expectedIssuer, (string)jwk["kid"]).Result,
                    Is.Not.Null, "同じなら引ける");
            }
        }

        #endregion

        #region discovery の URL と Issuer の組（#812）

        /// <summary>どの well-known のパスにも、指定の issuer で答える（jwks_uri・registration_endpoint も返す）</summary>
        /// <param name="issuer">discovery が返す issuer</param>
        /// <param name="jwk">JWK Set に載せる鍵</param>
        private static StubHttp AnyDiscovery(string issuer, JObject jwk)
        {
            string jwks = new JObject(new JProperty("keys", new JArray(jwk))).ToString();

            return new StubHttp((req, body) =>
            {
                if (req.RequestUri.AbsolutePath.Contains("/.well-known/"))
                {
                    return StubHttp.Json(HttpStatusCode.OK,
                        new JObject(new JProperty("issuer", issuer), new JProperty("jwks_uri", JwksUri),
                        new JProperty("registration_endpoint", "https://op.example.com/register")).ToString());
                }

                if (req.RequestUri.AbsoluteUri == JwksUri)
                {
                    return StubHttp.Json(HttpStatusCode.OK, jwks);
                }

                return StubHttp.Json(HttpStatusCode.NotFound, "");
            });
        }

        /// <summary>
        /// 本文の再現：discovery の URL が、期待する Issuer から作った形でなければ、
        /// 返った issuer が期待する Issuer と同じでも、取りに行かずに鍵を使わない。
        /// 2026/12/17 まで、別のホストの discovery が期待する Issuer を名乗れば、そのホストの鍵を返していた。
        /// </summary>
        [Test]
        [Basis("OIDC Discovery 4.3（issuer は、取得に使った Issuer と同じでなければならない。違えば使わない）")]
        [Basis("RFC 8414 3.3・6.2（取得の URL の元にした Issuer と、返った issuer が同じであること）")]
        [Basis("OTR-REQ-OIDCDISC-4.3-1")]
        [Basis("#812")]
        public void Discovery_UrlNotFormedFromIssuer_NotUsed()
        {
            JObject jwk = MetadataAndRegistrationRequirementTests.CreateJwk();
            const string other = "https://other-host.example.com/.well-known/openid-configuration";

            using (StubHttp http = MetadataAndRegistrationRequirementTests.AnyDiscovery(Issuer, jwk))
            {
                Assert.That(RemoteJwkSetStore.GetJwkByDiscoveryAsync(other, Issuer, (string)jwk["kid"]).Result, Is.Null);
                Assert.That(RemoteJwkSetStore.ResolveJwksUriAsync(other, Issuer).Result, Is.Empty);
                Assert.That(http.Requests.Count, Is.EqualTo(0), "取りに行かない");
            }
        }

        /// <summary>
        /// 受ける形：OIDC Discovery 4.1（後ろに付ける）、RFC 8414 3.1・5（ホストとパスの間に挟む）。末尾の "/" は除いて作る。
        /// 非 ASCII を含む Issuer は、符号化した URL・していない URL のどちらも受ける（RFC 3987 3.1）。
        /// </summary>
        /// <param name="issuer">期待する Issuer</param>
        /// <param name="discoveryUrl">discovery の URL</param>
        [TestCase("https://op.example.com", "https://op.example.com/.well-known/openid-configuration")]
        [TestCase("https://op.example.com/", "https://op.example.com/.well-known/openid-configuration")]
        [TestCase("https://op.example.com", "https://op.example.com/.well-known/oauth-authorization-server")]
        [TestCase("https://op.example.com/realms/x", "https://op.example.com/realms/x/.well-known/openid-configuration")]
        [TestCase("https://op.example.com/realms/x/", "https://op.example.com/realms/x/.well-known/openid-configuration")]
        [TestCase("https://op.example.com/realms/x", "https://op.example.com/.well-known/oauth-authorization-server/realms/x")]
        [TestCase("https://op.example.com/realms/x", "https://op.example.com/.well-known/openid-configuration/realms/x")]
        [TestCase("https://op.example.com", "https://OP.example.com:443/.well-known/openid-configuration")]
        [TestCase("http://localhost:5000/op", "http://localhost:5000/op/.well-known/openid-configuration")]
        [TestCase("https://op.example.com/caf\u00e9", "https://op.example.com/caf\u00e9/.well-known/openid-configuration")]
        [TestCase("https://op.example.com/caf\u00e9", "https://op.example.com/caf%C3%A9/.well-known/openid-configuration")]
        [Basis("OIDC Discovery 4.1（Issuer の末尾の / を除き、/.well-known/openid-configuration を付ける）")]
        [Basis("RFC 8414 3.1（ホストとパスの間に /.well-known/ と接尾辞を挟む。末尾の / は除く）")]
        [Basis("RFC 8414 5（この仕様の変換では、openid-configuration もホストとパスの間に挟む。例：https://example.com/.well-known/openid-configuration/issuer1）")]
        [Basis("#812")]
        public void Discovery_UrlFormedFromIssuer_Used(string issuer, string discoveryUrl)
        {
            JObject jwk = MetadataAndRegistrationRequirementTests.CreateJwk();

            using (StubHttp http = MetadataAndRegistrationRequirementTests.AnyDiscovery(issuer, jwk))
            {
                Assert.That(RemoteJwkSetStore.ResolveJwksUriAsync(discoveryUrl, issuer).Result, Is.EqualTo(JwksUri));
                Assert.That(RemoteJwkSetStore.GetJwkByDiscoveryAsync(discoveryUrl, issuer, (string)jwk["kid"]).Result, Is.Not.Null);
            }
        }

        /// <summary>
        /// Issuer から作った形でない discovery の URL は、取りに行かない（scheme・ポート・パスの大文字小文字・クエリの違いも外れる）。
        /// Unicode の正規化（NFC と NFD）の違いも、別の Issuer として外れる。
        /// </summary>
        /// <param name="issuer">期待する Issuer</param>
        /// <param name="discoveryUrl">discovery の URL</param>
        [TestCase("https://op.example.com/realms/x", "https://op.example.com/.well-known/openid-configuration")]
        [TestCase("https://op.example.com", "https://op.example.com/realms/x/.well-known/openid-configuration")]
        [TestCase("https://op.example.com", "http://op.example.com/.well-known/openid-configuration")]
        [TestCase("https://op.example.com", "https://op.example.com:8443/.well-known/openid-configuration")]
        [TestCase("https://op.example.com", "https://op.example.com/.well-known/openid-configuration?x=1")]
        [TestCase("https://op.example.com/realms/X", "https://op.example.com/realms/x/.well-known/openid-configuration")]
        [TestCase("https://op.example.com?x=1", "https://op.example.com/.well-known/openid-configuration")]
        [TestCase("https://op.example.com#f", "https://op.example.com/.well-known/openid-configuration")]
        [TestCase("not a url", "https://op.example.com/.well-known/openid-configuration")]
        [TestCase("https://op.example.com/caf\u00e9", "https://op.example.com/cafe\u0301/.well-known/openid-configuration")]
        [Basis("OIDC Discovery 4.3（issuer は、取得に使った Issuer と同じでなければならない）")]
        [Basis("RFC 8414 3.3")]
        [Basis("OIDC Core 1.0 2（Issuer Identifier は、クエリ・フラグメントを持たない）")]
        [Basis("#812")]
        public void Discovery_UrlNotFormedFromIssuer_Rejected(string issuer, string discoveryUrl)
        {
            JObject jwk = MetadataAndRegistrationRequirementTests.CreateJwk();

            using (StubHttp http = MetadataAndRegistrationRequirementTests.AnyDiscovery(issuer, jwk))
            {
                Assert.That(RemoteJwkSetStore.ResolveJwksUriAsync(discoveryUrl, issuer).Result, Is.Empty);
                Assert.That(RemoteJwkSetStore.GetJwkByDiscoveryAsync(discoveryUrl, issuer, (string)jwk["kid"]).Result, Is.Null);
                Assert.That(http.Requests.Count, Is.EqualTo(0), "取りに行かない");
            }
        }

        /// <summary>
        /// DiscoveryUrlOfIssuer：Issuer の末尾の "/" を除き、後ろに /.well-known/openid-configuration を付ける。作れなければ空文字。
        /// 非 ASCII の文字は UTF-8 で % 符号化する（対になっていないサロゲートは作れない）。ASCII の制御文字（DEL）は符号化せず、作れない。
        /// </summary>
        /// <param name="issuer">Issuer</param>
        /// <returns>discovery の URL</returns>
        [TestCase("https://op.example.com", ExpectedResult = "https://op.example.com/.well-known/openid-configuration")]
        [TestCase("https://op.example.com/", ExpectedResult = "https://op.example.com/.well-known/openid-configuration")]
        [TestCase("https://op.example.com/realms/x", ExpectedResult = "https://op.example.com/realms/x/.well-known/openid-configuration")]
        [TestCase("https://op.example.com:8443/realms/x/", ExpectedResult = "https://op.example.com:8443/realms/x/.well-known/openid-configuration")]
        [TestCase("https://op.example.com/caf\u00e9", ExpectedResult = "https://op.example.com/caf%C3%A9/.well-known/openid-configuration")]
        [TestCase("https://op.example.com/x\u007f", ExpectedResult = "")]
        [TestCase(null, ExpectedResult = "")]
        [TestCase("", ExpectedResult = "")]
        [TestCase("/realms/x", ExpectedResult = "")]
        [TestCase("ftp://op.example.com", ExpectedResult = "")]
        [TestCase("https://op.example.com?x=1", ExpectedResult = "")]
        [TestCase("https://op.example.com#f", ExpectedResult = "")]
        [Basis("OIDC Discovery 4.1（Issuer の末尾の / を除き、/.well-known/openid-configuration を付ける）")]
        [Basis("OIDC Core 1.0 2（Issuer Identifier は https の URL で、クエリ・フラグメントを持たない）")]
        [Basis("#812")]
        public string DiscoveryUrlOfIssuer(string issuer)
        {
            return RemoteJwkSetStore.DiscoveryUrlOfIssuer(issuer);
        }

        /// <summary>
        /// DiscoveryUrlOfIssuer：UTF-8 にできない Issuer（対になっていないサロゲート）からは作らない。
        /// TestCase の文字列に書くと、コンパイラが置き換え文字（U+FFFD）にするので、ここで組み立てる。
        /// </summary>
        [Test]
        [Basis("RFC 3987 3.1（IRI は UTF-8 で符号化して URI にする。UTF-8 にできない文字は写せない）")]
        [Basis("#812")]
        public void DiscoveryUrlOfIssuer_LoneSurrogate()
        {
            Assert.That(RemoteJwkSetStore.DiscoveryUrlOfIssuer("https://op.example.com/x" + (char)0xD800), Is.Empty);
        }

        /// <summary>
        /// GetJwkByIssuerAsync・ResolveJwksUriByIssuerAsync：Issuer から作った discovery の URL を取り、鍵・jwks_uri を返す。
        /// パスを持つ Issuer にも使える。HttpClient を受ける版は、その HttpClient で取る。
        /// </summary>
        [Test]
        [Basis("OIDC Discovery 4.1・4.3")]
        [Basis("#812")]
        public void ByIssuer_FetchesDiscoveryFormedFromIssuer()
        {
            JObject jwk = MetadataAndRegistrationRequirementTests.CreateJwk();
            const string issuer = "https://op.example.com/realms/x";

            using (StubHttp http = MetadataAndRegistrationRequirementTests.AnyDiscovery(issuer, jwk))
            {
                Assert.That(RemoteJwkSetStore.ResolveJwksUriByIssuerAsync(issuer).Result, Is.EqualTo(JwksUri));
                Assert.That(http.Requests[0].Item1.RequestUri.AbsoluteUri,
                    Is.EqualTo("https://op.example.com/realms/x/.well-known/openid-configuration"));

                Assert.That(RemoteJwkSetStore.GetJwkByIssuerAsync(issuer, (string)jwk["kid"]).Result, Is.Not.Null);
                Assert.That(http.Requests.Count, Is.EqualTo(3), "discovery 2 回と jwks_uri 1 回");
            }

            // HttpClient を受ける版：共有の HttpClient（何も返さない）ではなく、渡した HttpClient で取る
            RemoteJwkSetStore.Clear();
            using (StubHttp mine = MetadataAndRegistrationRequirementTests.AnyDiscovery(issuer, jwk))
            using (StubHttp shared = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.NotFound, "")))
            using (HttpClient client = new HttpClient(mine, false))
            {
                Assert.That(RemoteJwkSetStore.ResolveJwksUriByIssuerAsync(issuer, client).Result, Is.EqualTo(JwksUri));
                Assert.That(RemoteJwkSetStore.GetJwkByIssuerAsync(issuer, (string)jwk["kid"], client).Result, Is.Not.Null);
                Assert.That(mine.Requests.Count, Is.EqualTo(3), "渡した HttpClient で取る");
                Assert.That(shared.Requests.Count, Is.EqualTo(0), "共有の HttpClient では取らない");
            }

            using (StubHttp http = MetadataAndRegistrationRequirementTests.AnyDiscovery("https://other.example.com", jwk))
            {
                RemoteJwkSetStore.Clear();
                Assert.That(RemoteJwkSetStore.ResolveJwksUriByIssuerAsync(issuer).Result, Is.Empty, "返った issuer が違う");
                Assert.That(RemoteJwkSetStore.GetJwkByIssuerAsync(issuer, (string)jwk["kid"]).Result, Is.Null, "返った issuer が違う");
                Assert.That(RemoteJwkSetStore.GetJwkByIssuerAsync("https://op.example.com?x=1", (string)jwk["kid"]).Result, Is.Null, "URL を作れない");
                Assert.That(http.Requests.Count, Is.EqualTo(2), "URL を作れない Issuer では取りに行かない");
            }
        }

        /// <summary>
        /// GetRegistrationEndpointByIssuerAsync：返った issuer が Issuer と同じときだけ、registration_endpoint を返す。
        /// 本文の再現（discovery の issuer が別の値）では空文字。Issuer から URL を作れなければ、取りに行かずに空文字。
        /// </summary>
        [Test]
        [Basis("OIDC Discovery 4.3（issuer が違えば、その情報を使わない）")]
        [Basis("RFC 8414 3.3")]
        [Basis("OTR-REQ-OIDCDISC-4.3-2")]
        [Basis("#812")]
        public void RegistrationEndpointByIssuer_ChecksIssuer()
        {
            JObject jwk = MetadataAndRegistrationRequirementTests.CreateJwk();
            const string issuer = "https://op2.example.com/tenant";

            using (StubHttp http = MetadataAndRegistrationRequirementTests.AnyDiscovery(issuer, jwk))
            {
                Assert.That(OAuth2AndOIDCClient.GetRegistrationEndpointByIssuerAsync(issuer).Result,
                    Is.EqualTo("https://op.example.com/register"));
                Assert.That(http.Requests[0].Item1.RequestUri.AbsoluteUri,
                    Is.EqualTo("https://op2.example.com/tenant/.well-known/openid-configuration"));

                using (HttpClient client = new HttpClient(http, false))
                {
                    Assert.That(OAuth2AndOIDCClient.GetRegistrationEndpointByIssuerAsync(issuer, client).Result,
                        Is.EqualTo("https://op.example.com/register"), "HttpClient を受ける版");
                }

                Assert.That(OAuth2AndOIDCClient.GetRegistrationEndpointByIssuerAsync(issuer + "/").Result, Is.Empty,
                    "返った issuer（末尾の / なし）と、Issuer（末尾の / あり）は別の値");
            }

            using (StubHttp http = MetadataAndRegistrationRequirementTests.AnyDiscovery("https://other.example.com", jwk))
            {
                Assert.That(OAuth2AndOIDCClient.GetRegistrationEndpointByIssuerAsync(issuer).Result, Is.Empty, "返った issuer が違う");
                Assert.That(OAuth2AndOIDCClient.GetRegistrationEndpointByIssuerAsync(null).Result, Is.Empty);
                Assert.That(OAuth2AndOIDCClient.GetRegistrationEndpointByIssuerAsync("https://op2.example.com?x=1").Result, Is.Empty);
                Assert.That(OAuth2AndOIDCClient.GetRegistrationEndpointByIssuerAsync("http://op2.example.com/tenant").Result, Is.Empty,
                    "http の Issuer（ループバックでない）からは取らない（#811）");
                Assert.That(http.Requests.Count, Is.EqualTo(1), "URL を作れない・http の Issuer では取りに行かない");
            }

            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK,
                "{\"registration_endpoint\":\"https://op.example.com/register\"}")))
            {
                Assert.That(OAuth2AndOIDCClient.GetRegistrationEndpointByIssuerAsync(issuer).Result, Is.Empty, "issuer が無い");
            }
        }

        /// <summary>
        /// [Obsolete] にした GetRegistrationEndpointAsync(discoveryUri) は、振る舞いを変えていない（issuer を照合しない）。
        /// </summary>
        [Test]
        [Basis("設計：OAuth2AndOIDCClient.GetRegistrationEndpointAsync の remarks（issuer を照合しない。#812 で [Obsolete] にし、振る舞いは変えない）")]
        public void RegistrationEndpoint_Obsolete_DoesNotCheckIssuer()
        {
            JObject jwk = MetadataAndRegistrationRequirementTests.CreateJwk();

            using (StubHttp http = MetadataAndRegistrationRequirementTests.AnyDiscovery("https://other.example.com", jwk))
            {
#pragma warning disable CS0618 // 振る舞いを変えていないことを確かめる
                Assert.That(OAuth2AndOIDCClient.GetRegistrationEndpointAsync(new Uri(Discovery)).Result,
                    Is.EqualTo("https://op.example.com/register"));
#pragma warning restore CS0618
            }
        }

        #endregion
    }
}
