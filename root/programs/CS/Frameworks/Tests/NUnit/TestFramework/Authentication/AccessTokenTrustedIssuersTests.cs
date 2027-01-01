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
//* クラス名        ：AccessTokenTrustedIssuersTests
//* クラス日本語名  ：AccessToken の、信頼する認可サーバの組の一覧を受ける Verify・TrustedIssuer の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/29  玄人 幸道         新規作成（#855）
//*  2026/12/29  玄人 幸道         設定 OAuth2AndOidcTrustedIssuers を読む、設定の版と、JSON の文字列を読む口のテストを足した（#855）
//*  2027/01/01  玄人 幸道         署名を確かめる前に iss を読むペイロードが、入れ子のとても深い JSON でも、例外にせず InvalidIssuer で断り、鍵を取りに行かないことのテストを足した（#878）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Net;
#if NETCOREAPP
using System.Security.Cryptography;
#endif

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

#if NETCOREAPP
using Microsoft.Extensions.Configuration;
using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Util;
#endif
using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security.Jwt;

namespace TestFramework.Authentication
{
    /// <summary>AccessToken の、信頼する認可サーバの組の一覧を受ける Verify（4 引数）・TrustedIssuer の単体テスト（#855）</summary>
    /// <remarks>
    /// 2 つの認可サーバ（A・B）の鍵をテストの中で生成し、それぞれの jwks_uri を StubHttp で返す（ネットワークに出ない）。
    /// A は typ（at+jwt）を求め、B は求めない（Keycloak の既定のような相手）。
    /// </remarks>
    [TestFixture]
    public class AccessTokenTrustedIssuersTests
    {
        private const string IssA = "https://as-a.example.com/";
        private const string IssB = "https://as-b.example.com/";
        private const string JwksA = "https://as-a.example.com/jwks";
        private const string JwksB = "https://as-b.example.com/jwks";
        private const string AudA = "https://rs.example.com/for-a";
        private const string AudB = "https://rs.example.com/for-b";

        /// <summary>認可サーバ A・B の署名鍵（ヘッダに kid を書く）と、その公開鍵の JWK</summary>
        private JWS_RS256_Param _a;
        private JWS_RS256_Param _b;
        private JObject _jwkA;
        private JObject _jwkB;

        /// <summary>前処理（キャッシュを空にし、鍵を作る）</summary>
        [SetUp]
        public void SetUp()
        {
            RemoteJwkSetStore.Clear();
            RemoteJwkSetStore.MinRefetchInterval = TimeSpan.FromMinutes(1);
            RemoteJwkSetStore.HttpClient = null;

            this._a = NewSigner(out this._jwkA);
            this._b = NewSigner(out this._jwkB);
        }

        /// <summary>後処理</summary>
        [TearDown]
        public void TearDown()
        {
            RemoteJwkSetStore.Clear();
            RemoteJwkSetStore.MinRefetchInterval = TimeSpan.FromMinutes(1);
            RemoteJwkSetStore.HttpClient = null;
        }

        /// <summary>kid（JWK Thumbprint）を書く RS256 の署名鍵と、その公開鍵の JWK を作る</summary>
        private static JWS_RS256_Param NewSigner(out JObject jwk)
        {
            JWS_RS256_Param signer = new JWS_RS256_Param();
            jwk = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(signer.RsaPublicParameters));
            signer.JWSHeader.kid = (string)jwk[JwtConst.kid];
            signer.JWSHeader.typ = JwtConst.AT_JWT;
            return signer;
        }

        /// <summary>A・B の jwks_uri に答える</summary>
        private StubHttp Server()
        {
            return new StubHttp((req, body) =>
            {
                if (req.RequestUri.AbsoluteUri == JwksA)
                {
                    return StubHttp.Json(HttpStatusCode.OK, new JObject(new JProperty("keys", new JArray(this._jwkA))).ToString());
                }

                if (req.RequestUri.AbsoluteUri == JwksB)
                {
                    return StubHttp.Json(HttpStatusCode.OK, new JObject(new JProperty("keys", new JArray(this._jwkB))).ToString());
                }

                return StubHttp.Json(HttpStatusCode.NotFound, "");
            });
        }

        /// <summary>A は at+jwt を求め、B は求めない</summary>
        private static List<TrustedIssuer> Issuers()
        {
            return new List<TrustedIssuer>
            {
                new TrustedIssuer(IssA, JwksA, new[] { AudA }, true),
                new TrustedIssuer(IssB, JwksB, new[] { AudB }, false)
            };
        }

        /// <summary>正しいアクセス トークンのペイロード</summary>
        private static JObject Payload(string iss, string aud)
        {
            long now = DateTimeOffset.Now.ToUnixTimeSeconds();
            return new JObject
            {
                [OAuth2AndOIDCConst.iss] = iss,
                [OAuth2AndOIDCConst.aud] = aud,
                [OAuth2AndOIDCConst.sub] = "user01",
                [OAuth2AndOIDCConst.client_id] = "client01",
                [OAuth2AndOIDCConst.iat] = now,
                [OAuth2AndOIDCConst.exp] = now + 3600
            };
        }

        /// <summary>署名する</summary>
        private static string Sign(JWS_RS256_Param signer, JObject payload)
        {
            return signer.Create(payload.ToString(Formatting.None));
        }

        /// <summary>組の一覧で確かめる（種類は見分けない・失効は見ない）</summary>
        private static AccessTokenVerifyResult Verify(string at)
        {
            return AccessToken.Verify(at, Issuers(), null, null);
        }

        /// <summary>A・B のどちらのトークンも、それぞれの組の鍵・aud で通る。鍵は、選んだ組の jwks_uri から引く。</summary>
        [Test]
        [Basis("#855（トークンの iss で組を選び、その組の鍵・aud で確かめる）")]
        [Basis("RFC 9068 4（iss・aud・署名・exp を確かめる）")]
        public void BothIssuers_Valid()
        {
            using (StubHttp http = this.Server())
            {
                AccessTokenVerifyResult a = Verify(Sign(this._a, Payload(IssA, AudA)));
                Assert.That(a.IsValid, Is.True, "A");
                Assert.That(a.Issuer, Is.EqualTo(IssA));

                AccessTokenVerifyResult b = Verify(Sign(this._b, Payload(IssB, AudB)));
                Assert.That(b.IsValid, Is.True, "B");
                Assert.That(b.Issuer, Is.EqualTo(IssB));

                Assert.That(http.Requests.ConvertAll(x => x.Item1.RequestUri.AbsoluteUri), Is.EqualTo(new[] { JwksA, JwksB }),
                    "それぞれの jwks_uri から 1 回ずつ引いた");
            }
        }

        /// <summary>
        /// 署名を確かめる前に iss を読むペイロードが、入れ子のとても深い JSON（10000 段の配列）でも、例外にせず InvalidIssuer で断る。
        /// 組を選べないので、鍵も取りに行かない。#878
        /// </summary>
        [Test]
        [Observation("深さの上限は Newtonsoft.Json の既定（JsonReader.MaxDepth。13.0.1 から 64）が決める。部品の約束ではない")]
        [Basis("#878（GHSA-42vr-xj54-vc7v：署名を確かめる前に読むペイロードの、深い入れ子の JSON で、読み手が落ちる）")]
        public void DeeplyNestedPayload_InvalidIssuer()
        {
            string deep = new string('[', 10000) + new string(']', 10000);
            string payload = Payload(IssA, AudA).ToString(Formatting.None).TrimEnd('}') + ",\"x\":" + deep + "}";

            using (StubHttp http = this.Server())
            {
                AccessTokenVerifyResult r = Verify(this._a.Create(payload));
                Assert.That(r.IsValid, Is.False);
                Assert.That(r.Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidIssuer));
                Assert.That(http.Requests, Is.Empty, "鍵を取りに行かない");
            }
        }

        /// <summary>B のトークンが、A の組の aud を名乗っても通らない（aud は、選んだ組の値だけで照合する）。</summary>
        [Test]
        [Basis("RFC 7519 4.1.3（aud の値の照合は、受ける側の約束による。aud は iss の名前空間の中の値）")]
        [Basis("#855（aud を iss ごとに分けないと、A のクライアントの値を B のトークンが名乗っても通る）")]
        public void OtherIssuersAudience_InvalidAudience()
        {
            using (this.Server())
            {
                AccessTokenVerifyResult r = Verify(Sign(this._b, Payload(IssB, AudA)));
                Assert.That(r.IsValid, Is.False);
                Assert.That(r.Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidAudience));
            }
        }

        /// <summary>A の iss を名乗り、B の鍵で署名したトークンは通らない（A の jwks_uri には B の鍵が無い）。</summary>
        [Test]
        [Basis("#855（鍵は、選んだ組の jwks_uri からだけ引く）")]
        [Basis("RFC 9068 4（署名は、iss の認可サーバの鍵で確かめる）")]
        public void SignedWithOtherIssuersKey_InvalidSignature()
        {
            using (StubHttp http = this.Server())
            {
                AccessTokenVerifyResult r = Verify(Sign(this._b, Payload(IssA, AudA)));
                Assert.That(r.Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidSignature));
                Assert.That(http.Requests.ConvertAll(x => x.Item1.RequestUri.AbsoluteUri), Is.EqualTo(new[] { JwksA }),
                    "B の jwks_uri には取りに行かない");
            }
        }

        /// <summary>一覧に無い iss・iss の無いトークンは InvalidIssuer で、鍵を取りに行かない。</summary>
        [Test]
        [Basis("#855（組に無い iss は InvalidIssuer）")]
        [Basis("RFC 9068 4（iss は、期待する認可サーバの Issuer と完全に一致する）")]
        public void UnknownIssuer_InvalidIssuer()
        {
            using (StubHttp http = this.Server())
            {
                Assert.That(Verify(Sign(this._a, Payload("https://evil.example.com/", AudA))).Reason,
                    Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidIssuer), "一覧に無い");
                Assert.That(Verify(Sign(this._a, Payload(IssA.TrimEnd('/'), AudA))).Reason,
                    Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidIssuer), "完全に一致しない（末尾の /）");

                JObject noIss = Payload(IssA, AudA);
                noIss.Remove(OAuth2AndOIDCConst.iss);
                Assert.That(Verify(Sign(this._a, noIss)).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidIssuer), "iss が無い");

                Assert.That(http.Requests.Count, Is.EqualTo(0));
            }
        }

        /// <summary>typ（at+jwt）は、選んだ組の RequireAtJwt で確かめる（A は求め、B は求めない）。</summary>
        [Test]
        [Basis("RFC 9068 4（資源サーバは typ が at+jwt であることを確かめる）")]
        [Basis("設計：TrustedIssuer の requireAtJwt の param（at+jwt を付けない認可サーバだけ false にする）")]
        public void RequireAtJwt_PerIssuer()
        {
            this._a.JWSHeader.typ = JwtConst.JWT;
            this._b.JWSHeader.typ = JwtConst.JWT;

            using (this.Server())
            {
                Assert.That(Verify(Sign(this._a, Payload(IssA, AudA))).Reason,
                    Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidTyp), "A は at+jwt を求める");
                Assert.That(Verify(Sign(this._b, Payload(IssB, AudB))).IsValid, Is.True, "B は求めない");
            }
        }

        /// <summary>kid の無いトークン・https でない jwks_uri は、鍵を引けないので InvalidSignature（設定の鍵・証明書に倒さない）。</summary>
        [Test]
        [Basis("設計：AccessToken.Verify（組の一覧を受ける版）の remarks（鍵は選んだ組の jwks_uri からだけ引く。kid が無い・https でなければ InvalidSignature）")]
        public void NoKidOrPlainHttp_InvalidSignature()
        {
            using (StubHttp http = this.Server())
            {
                this._a.JWSHeader.kid = null;
                Assert.That(Verify(Sign(this._a, Payload(IssA, AudA))).Reason,
                    Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidSignature), "kid が無い");

                List<TrustedIssuer> plain = new List<TrustedIssuer>
                {
                    new TrustedIssuer(IssB, "http://as-b.example.com/jwks", new[] { AudB }, false)
                };
                Assert.That(AccessToken.Verify(Sign(this._b, Payload(IssB, AudB)), plain, null, null).Reason,
                    Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidSignature), "http の jwks_uri");

                Assert.That(http.Requests.Count, Is.EqualTo(0));
            }
        }

        /// <summary>署名・iss・aud の後の確かめ（exp）も、7 引数の版と同じく行う。</summary>
        [Test]
        [Basis("RFC 9068 4（exp を確かめる）")]
        public void Expired_Expired()
        {
            JObject p = Payload(IssA, AudA);
            p[OAuth2AndOIDCConst.exp] = DateTimeOffset.Now.ToUnixTimeSeconds() - 60;

            using (this.Server())
            {
                Assert.That(Verify(Sign(this._a, p)).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.Expired));
            }
        }

        /// <summary>引数の誤り（一覧が null・空・null の要素・iss の重なり、TrustedIssuer の空の値）は例外。Audiences は写しを返す。</summary>
        [Test]
        [Basis("設計：AccessToken.Verify（組の一覧を受ける版）・TrustedIssuer のコンストラクタの exception")]
        public void InvalidArguments()
        {
            string at = Sign(this._a, Payload(IssA, AudA));
            TrustedIssuer a = new TrustedIssuer(IssA, JwksA, new[] { AudA }, true);

            Assert.That(() => AccessToken.Verify(at, (IEnumerable<TrustedIssuer>)null, null, null), Throws.TypeOf<ArgumentNullException>());
            Assert.That(() => AccessToken.Verify(at, new TrustedIssuer[0], null, null), Throws.TypeOf<ArgumentException>());
            Assert.That(() => AccessToken.Verify(at, new TrustedIssuer[] { a, null }, null, null), Throws.TypeOf<ArgumentException>());
            Assert.That(() => AccessToken.Verify(at, new[] { a, new TrustedIssuer(IssA, JwksB, new[] { AudB }, false) }, null, null),
                Throws.TypeOf<ArgumentException>(), "iss が重なる");

            Assert.That(() => new TrustedIssuer("", JwksA, new[] { AudA }, true), Throws.TypeOf<ArgumentNullException>());
            Assert.That(() => new TrustedIssuer(IssA, "", new[] { AudA }, true), Throws.TypeOf<ArgumentNullException>());
            Assert.That(() => new TrustedIssuer(IssA, JwksA, null, true), Throws.TypeOf<ArgumentNullException>());
            Assert.That(() => new TrustedIssuer(IssA, JwksA, new string[0], true), Throws.TypeOf<ArgumentNullException>());
            Assert.That(() => new TrustedIssuer(IssA, JwksA, new[] { AudA, "" }, true), Throws.TypeOf<ArgumentException>());

            a.Audiences[0] = "changed";
            Assert.That(a.Audiences, Is.EqualTo(new[] { AudA }), "写しを返す（作った後は変えられない）");
        }

#if NETCOREAPP
        /// <summary>
        /// JWE（Nested JWT）なら、復号した中の JWS の iss で組を選ぶ。中の iss が一覧に無ければ InvalidIssuer。
        /// （net10.0 だけ。設定の秘密鍵で復号するため、構成を差し替える）
        /// </summary>
        [Test]
        [Basis("設計：AccessToken.Verify（組の一覧を受ける版）の remarks（JWE なら、復号した中の JWS の iss で選ぶ）")]
        [Basis("RFC 7519 7.2 の 8（Nested JWT は、中の JWT を確かめる）")]
        public void NestedJwe_SelectsByInnerIss()
        {
            RSAParameters pub;
            using (RSA rsa = TestCertificates.RsaPublicKey())
            {
                pub = rsa.ExportParameters(false);
            }

            Func<string, string> wrap = jws => new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, pub).Create(jws);

            Dictionary<string, string> values = new Dictionary<string, string>
            {
                { "appSettings:SpRp_RsaPfxFilePath", TestCertificates.RsaPfx },
                { "appSettings:SpRp_RsaPfxPassword", TestCertificates.Password }
            };

            try
            {
                GetConfigParameter.InitConfiguration(new ConfigurationBuilder().AddInMemoryCollection(values).Build());

                using (this.Server())
                {
                    Assert.That(Verify(wrap(Sign(this._b, Payload(IssB, AudB)))).IsValid, Is.True, "中が B");
                    Assert.That(Verify(wrap(Sign(this._b, Payload(IssB, AudA)))).Reason,
                        Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidAudience), "中が B で、A の aud");
                    Assert.That(Verify(wrap(Sign(this._a, Payload("https://evil.example.com/", AudA)))).Reason,
                        Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidIssuer), "中の iss が一覧に無い");

                    this._a.JWSHeader.typ = JwtConst.JWT;
                    Assert.That(Verify(wrap(Sign(this._a, Payload(IssA, AudA)))).Reason,
                        Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidTyp), "中が A で、typ が at+jwt でない");
                }
            }
            finally
            {
                GetConfigParameter.InitConfiguration(
                    new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>()).Build());
            }
        }

        #region 設定を読む版（OAuth2AndOidcTrustedIssuers。net10.0 だけ）

        /// <summary>構成（appSettings の下）を差し替えて、テストの後で空に戻す</summary>
        private static void WithConfig(Dictionary<string, string> appSettings, Action action)
        {
            Dictionary<string, string> values = new Dictionary<string, string>();
            foreach (KeyValuePair<string, string> kv in appSettings)
            {
                values.Add("appSettings:" + kv.Key, kv.Value);
            }

            try
            {
                GetConfigParameter.InitConfiguration(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
                action();
            }
            finally
            {
                GetConfigParameter.InitConfiguration(
                    new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>()).Build());
            }
        }

        /// <summary>A（require_at_jwt を書かない）・B（false）の組を書いた設定</summary>
        private static Dictionary<string, string> TrustedIssuersConfig()
        {
            return new Dictionary<string, string>
            {
                { "OAuth2AndOidcTrustedIssuers:0:issuer", IssA },
                { "OAuth2AndOidcTrustedIssuers:0:jwks_uri", JwksA },
                { "OAuth2AndOidcTrustedIssuers:0:audiences:0", AudA },
                { "OAuth2AndOidcTrustedIssuers:1:issuer", IssB },
                { "OAuth2AndOidcTrustedIssuers:1:jwks_uri", JwksB },
                { "OAuth2AndOidcTrustedIssuers:1:audiences:0", AudB },
                { "OAuth2AndOidcTrustedIssuers:1:require_at_jwt", "false" }
            };
        }

        /// <summary>
        /// 設定を読む版は、OAuth2AndOidcTrustedIssuers が在れば、その組の一覧で確かめる（A・B の両方を受け、B のトークンが A の aud を名乗れば断る）。
        /// 一緒に置いた SpRp_Issuer・OAuth2AndOidcClientIDs は、アクセス トークンの確かめに使わない。
        /// </summary>
        [Test]
        [Basis("設計：AccessToken.Verify（設定を読む版）の remarks（OAuth2AndOidcTrustedIssuers が在れば、それだけで確かめる）")]
        [Basis("#855（人の判断で、新しい設定が在ればそれだけを使う。今の設定の経路は 4.0 で外す）")]
        public void Settings_TrustedIssuers_UsedExclusively()
        {
            Dictionary<string, string> config = TrustedIssuersConfig();
            config.Add("SpRp_Issuer", "https://legacy.example.com/");
            config.Add("OAuth2AndOidcClientIDs:0", "legacy-client");

            using (this.Server())
            {
                WithConfig(config, () =>
                {
                    Assert.That(AccessToken.Verify(Sign(this._a, Payload(IssA, AudA)), null).IsValid, Is.True, "A");
                    Assert.That(AccessToken.Verify(Sign(this._b, Payload(IssB, AudB)), null).IsValid, Is.True, "B");
                    Assert.That(AccessToken.Verify(Sign(this._b, Payload(IssB, AudA)), null).Reason,
                        Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidAudience), "B のトークンが A の aud を名乗る");
                    Assert.That(AccessToken.Verify(Sign(this._a, Payload("https://legacy.example.com/", "legacy-client")), null).Reason,
                        Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidIssuer), "SpRp_Issuer の iss は、一覧に無ければ受けない");
                });
            }
        }

        /// <summary>組に require_at_jwt が無ければ、設定 OAuth2AndOidcRequireAtJwt の値を使う。</summary>
        [Test]
        [Basis("設計：AccessToken.TryReadConfiguredTrustedIssuers の remarks（require_at_jwt が無ければ、OAuth2AndOidcRequireAtJwt の値）")]
        public void Settings_RequireAtJwt_DefaultsToGlobalSetting()
        {
            this._a.JWSHeader.typ = JwtConst.JWT;
            string at = Sign(this._a, Payload(IssA, AudA));

            using (this.Server())
            {
                WithConfig(TrustedIssuersConfig(), () =>
                    Assert.That(AccessToken.Verify(at, null).IsValid, Is.True, "OAuth2AndOidcRequireAtJwt が無い（false）"));

                Dictionary<string, string> config = TrustedIssuersConfig();
                config.Add("OAuth2AndOidcRequireAtJwt", "true");
                WithConfig(config, () =>
                    Assert.That(AccessToken.Verify(at, null).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidTyp), "true"));
            }
        }

        /// <summary>
        /// OAuth2AndOidcTrustedIssuers の形が誤っていれば、どのトークンも InvalidIssuer（確かめない側に倒さない）。鍵も取りに行かない。
        /// </summary>
        [Test]
        [Basis("設計：AccessToken.TryReadConfiguredTrustedIssuers の remarks（形が誤っていれば false。呼び出し側は断る）")]
        [TestCase("1 つの値", "OAuth2AndOidcTrustedIssuers", "x")]
        [TestCase("audiences が無い", "OAuth2AndOidcTrustedIssuers:0:audiences:0", null)]
        [TestCase("知らない名前（綴りの誤り）", "OAuth2AndOidcTrustedIssuers:0:audience", "x")]
        [TestCase("require_at_jwt が真偽でない", "OAuth2AndOidcTrustedIssuers:0:require_at_jwt", "yes")]
        [TestCase("issuer が重なる", "OAuth2AndOidcTrustedIssuers:1:issuer", IssA)]
        [TestCase("issuer が空", "OAuth2AndOidcTrustedIssuers:0:issuer", "")]
        [TestCase("audiences が配列でない", "OAuth2AndOidcTrustedIssuers:1:audiences", "x")]
        public void Settings_Malformed_InvalidIssuer(string caseName, string key, string value)
        {
            Dictionary<string, string> config = TrustedIssuersConfig();
            if (key == "OAuth2AndOidcTrustedIssuers")
            {
                config.Clear();
                config.Add(key, value);
            }
            else if (value == null)
            {
                config.Remove(key);
            }
            else if (key.EndsWith(":audiences"))
            {
                config.Remove(key + ":0");
                config.Add(key, value);
            }
            else
            {
                config[key] = value;
            }

            using (StubHttp http = this.Server())
            {
                WithConfig(config, () =>
                    Assert.That(AccessToken.Verify(Sign(this._a, Payload(IssA, AudA)), null).Reason,
                        Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidIssuer), caseName));
                Assert.That(http.Requests.Count, Is.EqualTo(0), caseName);
            }
        }

        #endregion
#endif

        #region 設定の値（JSON の文字列。net48 の書き方）を読む口（net48・net10.0）

        /// <summary>AccessToken.TryParseTrustedIssuers（private）を呼ぶ</summary>
        private static bool TryParse(string json, out List<TrustedIssuer> issuers)
        {
            System.Reflection.MethodInfo method = typeof(AccessToken).GetMethod(
                "TryParseTrustedIssuers", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            Assert.That(method, Is.Not.Null);
            object[] args = new object[] { json, null };
            bool ok = (bool)method.Invoke(null, args);
            issuers = (List<TrustedIssuer>)args[1];
            return ok;
        }

        /// <summary>net48 の書き方（JSON の文字列）の組を読む。require_at_jwt が無ければ、OAuth2AndOidcRequireAtJwt の値（無ければ false）。</summary>
        [Test]
        [Basis("設計：AccessToken.TryReadConfiguredTrustedIssuers の remarks（net48 は appSettings の値に JSON の文字列で書く。require_at_jwt が無ければ OAuth2AndOidcRequireAtJwt）")]
        public void ParseJson_Valid()
        {
            string json = "[{\"issuer\":\"" + IssA + "\",\"jwks_uri\":\"" + JwksA + "\",\"audiences\":[\"" + AudA + "\",\"a2\"],\"require_at_jwt\":true}," +
                "{\"issuer\":\"" + IssB + "\",\"jwks_uri\":\"" + JwksB + "\",\"audiences\":[\"" + AudB + "\"]}]";

            List<TrustedIssuer> issuers;
            Assert.That(TryParse(json, out issuers), Is.True);
            Assert.That(issuers.Count, Is.EqualTo(2));
            Assert.That(issuers[0].Issuer, Is.EqualTo(IssA));
            Assert.That(issuers[0].JwkSetUri, Is.EqualTo(JwksA));
            Assert.That(issuers[0].Audiences, Is.EqualTo(new[] { AudA, "a2" }));
            Assert.That(issuers[0].RequireAtJwt, Is.True);
            Assert.That(issuers[1].Issuer, Is.EqualTo(IssB));
            Assert.That(issuers[1].RequireAtJwt, Is.False, "require_at_jwt が無い（OAuth2AndOidcRequireAtJwt も無い）");
        }

        /// <summary>壊れた JSON・配列でない値・形の誤りは false（例外にしない）。</summary>
        [Test]
        [Basis("設計：AccessToken.TryReadConfiguredTrustedIssuers の remarks（形が誤っていれば false。呼び出し側は断る）")]
        [TestCase("壊れた JSON", "[{\"issuer\":")]
        [TestCase("配列でない", "{\"issuer\":\"https://a/\"}")]
        [TestCase("文字列", "\"x\"")]
        [TestCase("空の配列", "[]")]
        [TestCase("要素がオブジェクトでない", "[\"x\"]")]
        [TestCase("audiences が無い", "[{\"issuer\":\"https://a/\",\"jwks_uri\":\"https://a/jwks\"}]")]
        [TestCase("audiences が空", "[{\"issuer\":\"https://a/\",\"jwks_uri\":\"https://a/jwks\",\"audiences\":[]}]")]
        [TestCase("audiences に数", "[{\"issuer\":\"https://a/\",\"jwks_uri\":\"https://a/jwks\",\"audiences\":[1]}]")]
        [TestCase("issuer が数", "[{\"issuer\":1,\"jwks_uri\":\"https://a/jwks\",\"audiences\":[\"c\"]}]")]
        [TestCase("require_at_jwt が文字列", "[{\"issuer\":\"https://a/\",\"jwks_uri\":\"https://a/jwks\",\"audiences\":[\"c\"],\"require_at_jwt\":\"true\"}]")]
        [TestCase("知らない名前", "[{\"issuer\":\"https://a/\",\"jwks_uri\":\"https://a/jwks\",\"audience\":[\"c\"]}]")]
        [TestCase("同じ要素の中で名前が重なる", "[{\"issuer\":\"https://a/\",\"issuer\":\"https://b/\",\"jwks_uri\":\"https://a/jwks\",\"audiences\":[\"c\"]}]")]
        [TestCase("値の後ろに JSON が続く", "[{\"issuer\":\"https://a/\",\"jwks_uri\":\"https://a/jwks\",\"audiences\":[\"c\"]}] []")]
        [TestCase("issuer が重なる", "[{\"issuer\":\"https://a/\",\"jwks_uri\":\"https://a/jwks\",\"audiences\":[\"c\"]},{\"issuer\":\"https://a/\",\"jwks_uri\":\"https://b/jwks\",\"audiences\":[\"d\"]}]")]
        public void ParseJson_Malformed_False(string caseName, string json)
        {
            List<TrustedIssuer> issuers;
            Assert.That(TryParse(json, out issuers), Is.False, caseName);
            Assert.That(issuers, Is.Null, caseName);
        }

        #endregion
    }
}
