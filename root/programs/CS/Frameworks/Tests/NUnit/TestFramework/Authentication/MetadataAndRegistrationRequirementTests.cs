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
                if (req.RequestUri.AbsoluteUri == Discovery)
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
                OAuth2AndOIDCClient.GetRegistrationEndpointAsync(new Uri(Discovery)).Wait();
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

            using (StubHttp http = MetadataAndRegistrationRequirementTests.Server(documentIssuer, jwk))
            {
                Assert.That(RemoteJwkSetStore.GetJwkByDiscoveryAsync(Discovery, expectedIssuer, (string)jwk["kid"]).Result, Is.Null);
            }

            RemoteJwkSetStore.Clear();

            using (StubHttp http = MetadataAndRegistrationRequirementTests.Server(expectedIssuer, jwk))
            {
                Assert.That(RemoteJwkSetStore.GetJwkByDiscoveryAsync(Discovery, expectedIssuer, (string)jwk["kid"]).Result,
                    Is.Not.Null, "同じなら引ける");
            }
        }

        #endregion
    }
}
