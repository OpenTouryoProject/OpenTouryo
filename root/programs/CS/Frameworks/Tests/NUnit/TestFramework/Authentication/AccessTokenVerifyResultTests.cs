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
//* クラス名        ：AccessTokenVerifyResultTests
//* クラス日本語名  ：AccessToken.VerifyForResource・KindByBooleanClaim の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/19  玄人 幸道         新規作成（#825）
//*  2026/12/19  玄人 幸道         従来の Verify でも scope と scopes の両方を読み、配列でない roles・scopes で例外にならないことのテストを足した（#838）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

#if NETCOREAPP
using Microsoft.Extensions.Configuration;
using Touryo.Infrastructure.Public.Util;
#endif
using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Jwt;

namespace TestFramework.Authentication
{
    /// <summary>AccessToken.VerifyForResource・KindByBooleanClaim の単体テスト（#825）</summary>
    /// <remarks>
    /// 資源サーバの側の確かめ（RFC 9068 4）と、トークンの種類の見分け（RFC 9700 4.15.1）を測る。
    /// 相手（認可サーバ）の鍵は、テストの中で生成する RS256 の鍵。
    /// </remarks>
    [TestFixture]
    public class AccessTokenVerifyResultTests
    {
        private const string Iss = "https://as.example.com/";
        private const string Aud = "https://rs.example.com/";

        /// <summary>汎用認証サイトが、クライアントだけのトークンに書く印（MultiPurposeAuthSite#544）</summary>
        private const string MpasClientTokenClaim = "urn:mpas:client_token";

        /// <summary>認可サーバの署名鍵と、その公開鍵だけの JWS、別の鍵</summary>
        private JWS_RS256_Param _as;
        private JWS _asPublic;
        private JWS _otherPublic;

        [SetUp]
        public void SetUp()
        {
            this._as = new JWS_RS256_Param();
            this._as.JWSHeader.typ = JwtConst.AT_JWT;
            this._asPublic = new JWS_RS256_Param(this._as.RsaPublicParameters);
            this._otherPublic = new JWS_RS256_Param(new JWS_RS256_Param().RsaPublicParameters);
        }

        /// <summary>正しいアクセス トークンのペイロード（RFC 9068 2.2 の必須のクレーム）</summary>
        private static JObject Payload()
        {
            long now = DateTimeOffset.Now.ToUnixTimeSeconds();
            return new JObject
            {
                [OAuth2AndOIDCConst.iss] = Iss,
                [OAuth2AndOIDCConst.aud] = Aud,
                [OAuth2AndOIDCConst.sub] = "user01",
                [OAuth2AndOIDCConst.client_id] = "client01",
                [OAuth2AndOIDCConst.jti] = "jti01",
                [OAuth2AndOIDCConst.iat] = now,
                [OAuth2AndOIDCConst.exp] = now + 3600
            };
        }

        /// <summary>認可サーバの鍵で署名する</summary>
        private string Sign(JObject payload)
        {
            return this._as.Create(payload.ToString(Formatting.None));
        }

        /// <summary>既定の確かめ（typ を確かめ、失効は見ない）で、種類は汎用認証サイトの印で見分ける</summary>
        private AccessTokenVerifyResult Verify(string at)
        {
            return AccessToken.VerifyForResource(at, this._asPublic, Iss, new[] { Aud },
                AccessToken.KindByBooleanClaim(MpasClientTokenClaim));
        }

        #region 使ってよいとき

        /// <summary>
        /// すべて確かめられたら IsValid が true で、sub・client_id・iss・aud・scope・roles・jti・時刻・cnf を返す。
        /// scope（空白区切り）と scopes（配列）の両方を読み、重なりを除く。
        /// </summary>
        [Test]
        [Basis("RFC 9068 4（typ・iss・aud・署名・exp を確かめる）")]
        [Basis("RFC 9068 2.2（iss・exp・aud・sub・client_id・iat・jti）・2.2.3（scope は RFC 8693 4.2 の空白区切り）")]
        [Basis("RFC 8705 3.1（cnf の x5t#S256）・RFC 9449 6.1（cnf の jkt）")]
        [Basis("#825")]
        public void Valid_ReturnsVerifiedContents()
        {
            JObject p = Payload();
            p[OAuth2AndOIDCConst.scope] = "openid profile";
            p[OAuth2AndOIDCConst.scopes] = new JArray("profile", "email", 1);
            p[OAuth2AndOIDCConst.Scope_Roles] = new JArray("admin", true);
            p[OAuth2AndOIDCConst.nbf] = (long)p[OAuth2AndOIDCConst.iat];
            p[OAuth2AndOIDCConst.cnf] = new JObject
            {
                [OAuth2AndOIDCConst.x5t_S256] = "bwcK0esc3ACC3DB2Y5_lESsXE8o9ltc05O89jdN-dg2",
                [OAuth2AndOIDCConst.jkt] = "0ZcOCORZNYy-DWpqq30jZyJGHTN0d2HglBV3uiguA4I"
            };

            AccessTokenVerifyResult r = this.Verify(this.Sign(p));

            Assert.That(r.IsValid, Is.True);
            Assert.That(r.Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.Valid));
            Assert.That(r.Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.User));
            Assert.That(r.Subject, Is.EqualTo("user01"));
            Assert.That(r.ClientId, Is.EqualTo("client01"));
            Assert.That(r.Issuer, Is.EqualTo(Iss));
            Assert.That(r.Audiences, Is.EqualTo(new[] { Aud }));
            Assert.That(r.Scopes, Is.EqualTo(new[] { "openid", "profile", "email" }), "scope と scopes の和。文字列でない要素は読まない");
            Assert.That(r.Roles, Is.EqualTo(new[] { "admin" }), "文字列でない要素は読まない");
            Assert.That(r.Jti, Is.EqualTo("jti01"));
            Assert.That(r.IssuedAt, Is.EqualTo((long)p[OAuth2AndOIDCConst.iat]));
            Assert.That(r.ExpiresAt, Is.EqualTo((long)p[OAuth2AndOIDCConst.exp]));
            Assert.That(r.NotBefore, Is.EqualTo((long)p[OAuth2AndOIDCConst.nbf]));
            Assert.That(r.CnfX5tS256, Is.EqualTo("bwcK0esc3ACC3DB2Y5_lESsXE8o9ltc05O89jdN-dg2"));
            Assert.That(r.CnfJkt, Is.EqualTo("0ZcOCORZNYy-DWpqq30jZyJGHTN0d2HglBV3uiguA4I"));
            Assert.That((string)r.Payload[OAuth2AndOIDCConst.sub], Is.EqualTo("user01"));
        }

        /// <summary>aud が配列なら、期待する値のいずれかを含めばよい。無いクレーム（client_id・jti・nbf・cnf）は null で返す。</summary>
        [Test]
        [Basis("RFC 9068 4（aud が、資源サーバを表す値を含む）・RFC 7519 4.1.3（aud は配列でもよい）")]
        [Basis("#825")]
        public void Valid_AudArray_AndMissingOptionalClaims()
        {
            JObject p = Payload();
            p[OAuth2AndOIDCConst.aud] = new JArray("https://other.example.com/", Aud);
            p.Remove(OAuth2AndOIDCConst.client_id);
            p.Remove(OAuth2AndOIDCConst.jti);

            AccessTokenVerifyResult r = this.Verify(this.Sign(p));

            Assert.That(r.IsValid, Is.True);
            Assert.That(r.Audiences, Is.EqualTo(new[] { "https://other.example.com/", Aud }));
            Assert.That(r.ClientId, Is.Null);
            Assert.That(r.Jti, Is.Null);
            Assert.That(r.NotBefore, Is.Null);
            Assert.That(r.CnfX5tS256, Is.Null);
            Assert.That(r.CnfJkt, Is.Null);
            Assert.That(r.Scopes, Is.Empty);
        }

        #endregion

        #region 断るとき（理由）

        /// <summary>typ が at+jwt でなければ InvalidTyp（既定の版）。requireAtJwt が false なら typ を見ない。</summary>
        [Test]
        [Basis("RFC 9068 4（資源サーバは typ が at+jwt か application/at+jwt であることを確かめ、ほかは断る）")]
        [Basis("OTR-REQ-RFC9068-4-1")]
        [Basis("#825")]
        public void Reason_InvalidTyp()
        {
            this._as.JWSHeader.typ = "application/AT+JWT";
            Assert.That(this.Verify(this.Sign(Payload())).IsValid, Is.True, "application/ 付きの大文字も受ける");

            this._as.JWSHeader.typ = JwtConst.JWT;
            string idTokenLike = this.Sign(Payload());
            this._as.JWSHeader.typ = null;
            string noTyp = this.Sign(Payload());

            Assert.That(this.Verify(idTokenLike).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidTyp), "typ が JWT（ID トークンなど）");
            Assert.That(this.Verify(noTyp).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidTyp), "typ が無い");

            // requireAtJwt が false なら typ を見ない（at+jwt を付けない認可サーバのため）
            AccessTokenVerifyResult r = AccessToken.VerifyForResource(idTokenLike, this._asPublic, Iss, new[] { Aud }, null, null, false);
            Assert.That(r.IsValid, Is.True, "requireAtJwt が false");
        }

#if NETCOREAPP
        /// <summary>
        /// JWE（Nested JWT）なら、typ は、外側の JWE のヘッダではなく、復号して署名を確かめた中の JWS のヘッダで確かめる。
        /// 外側のヘッダは署名で守られていない（中が typ の JWT でも、外側に at+jwt を書ける）。
        /// VerifyForResource と、bool を返す Verify（requireAtJwt が true）の両方（net10.0 だけ。設定の秘密鍵で復号するため、構成を差し替える）。
        /// </summary>
        [Test]
        [Basis("RFC 9068 4（資源サーバは typ が at+jwt であることを確かめる。暗号化されていれば、復号してから確かめる）")]
        [Basis("RFC 8725 3.11（明示した型で、ほかの種類の JWT との取り違えを防ぐ）・3.3（Nested JWT は、外と中の両方を確かめる）")]
        [Basis("#825")]
        public void NestedJwe_TypOfInnerJws()
        {
            RSAParameters pub;
            using (RSA rsa = TestCertificates.RsaPublicKey())
            {
                pub = rsa.ExportParameters(false);
            }

            // 中が at+jwt でない（ID トークンなど）JWS を、外側に at+jwt を書いた JWE で包む
            this._as.JWSHeader.typ = JwtConst.JWT;
            JWE outerAtJwt = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, pub);
            outerAtJwt.JWEHeader.typ = JwtConst.AT_JWT;
            string innerJwt = outerAtJwt.Create(this.Sign(Payload()));

            // 中が at+jwt の JWS を、外側に typ を書かない JWE で包む
            this._as.JWSHeader.typ = JwtConst.AT_JWT;
            JWE outerNoTyp = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, pub);
            outerNoTyp.JWEHeader.typ = null;
            string innerAtJwt = outerNoTyp.Create(this.Sign(Payload()));

            Dictionary<string, string> values = new Dictionary<string, string>
            {
                { "appSettings:SpRp_RsaPfxFilePath", TestCertificates.RsaPfx },
                { "appSettings:SpRp_RsaPfxPassword", TestCertificates.Password }
            };

            try
            {
                GetConfigParameter.InitConfiguration(new ConfigurationBuilder().AddInMemoryCollection(values).Build());

                Assert.That(this.Verify(innerJwt).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidTyp), "中が JWT（外側は at+jwt）");
                Assert.That(this.Verify(innerAtJwt).IsValid, Is.True, "中が at+jwt（外側に typ が無い）");
                Assert.That(AccessToken.VerifyForResource(innerJwt, this._asPublic, Iss, new[] { Aud }, null, null, false).IsValid,
                    Is.True, "requireAtJwt が false なら typ を見ない（復号と署名は確かめた）");

                string sub;
                List<string> roles;
                List<string> scopes;
                JObject jobj;
                Assert.That(AccessToken.Verify(innerJwt, this._asPublic, Iss, new[] { Aud }, true, out sub, out roles, out scopes, out jobj),
                    Is.False, "bool を返す版も、中が JWT なら断る");
                Assert.That(AccessToken.Verify(innerAtJwt, this._asPublic, Iss, new[] { Aud }, true, out sub, out roles, out scopes, out jobj),
                    Is.True, "bool を返す版も、中が at+jwt なら通す");
                Assert.That(AccessToken.Verify(innerJwt, this._asPublic, Iss, new[] { Aud }, false, out sub, out roles, out scopes, out jobj),
                    Is.True, "bool を返す版で requireAtJwt が false なら、従来どおり typ を見ない");
            }
            finally
            {
                GetConfigParameter.InitConfiguration(
                    new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>()).Build());
            }
        }
#endif
        /// <summary>署名を確かめられなければ InvalidSignature（別の鍵・alg が none・JWT でない）。</summary>
        [Test]
        [Basis("RFC 9068 4（署名を確かめる。alg が none なら断る）")]
        [Basis("RFC 8725 3.1（使う alg は、その鍵で決めた alg に限る）")]
        [Basis("#825")]
        public void Reason_InvalidSignature()
        {
            string at = this.Sign(Payload());
            AccessTokenVerifyResult r = AccessToken.VerifyForResource(at, this._otherPublic, Iss, new[] { Aud }, null);
            Assert.That(r.Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidSignature), "別の鍵");

            string none = Base64Url("{\"alg\":\"none\",\"typ\":\"at+jwt\"}") + "." + Base64Url(Payload().ToString(Formatting.None)) + ".";
            Assert.That(this.Verify(none).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidSignature), "alg が none");

            Assert.That(this.Verify("not a jwt").Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidTyp), "JWT でない（typ を読めない）");
            Assert.That(AccessToken.VerifyForResource("not a jwt", this._asPublic, Iss, new[] { Aud }, null, null, false).Reason,
                Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidSignature), "JWT でない（typ を見ない）");
            Assert.That(AccessToken.VerifyForResource(null, this._asPublic, Iss, new[] { Aud }, null, null, false).Reason,
                Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidSignature), "null（例外にしない）");
        }

        /// <summary>ペイロードが JSON のオブジェクトでなければ Malformed。</summary>
        [Test]
        [Basis("RFC 7519 7.2 の 10（メッセージは JSON のオブジェクトとして読む）")]
        [Basis("#825")]
        public void Reason_Malformed()
        {
            Assert.That(this.Verify(this._as.Create("[1,2]")).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.Malformed), "配列");
            Assert.That(this.Verify(this._as.Create("\"text\"")).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.Malformed), "文字列");
        }

        /// <summary>iss が、期待する値と完全に一致する文字列でなければ InvalidIssuer。</summary>
        [Test]
        [Basis("RFC 9068 4（iss は、認可サーバの issuer と完全に一致する）")]
        [Basis("#825")]
        public void Reason_InvalidIssuer()
        {
            JObject p = Payload();
            p[OAuth2AndOIDCConst.iss] = "https://other.example.com/";
            Assert.That(this.Verify(this.Sign(p)).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidIssuer), "別の発行者");

            p[OAuth2AndOIDCConst.iss] = Iss.ToUpperInvariant();
            Assert.That(this.Verify(this.Sign(p)).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidIssuer), "大文字・小文字の違い");

            p[OAuth2AndOIDCConst.iss] = 1;
            Assert.That(this.Verify(this.Sign(p)).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidIssuer), "文字列でない");

            p.Remove(OAuth2AndOIDCConst.iss);
            Assert.That(this.Verify(this.Sign(p)).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidIssuer), "無い");
        }

        /// <summary>exp が無い・過ぎていれば Expired、nbf が未来なら NotYetValid。</summary>
        [Test]
        [Basis("RFC 9068 4（いまの時刻が exp より前）・RFC 7519 4.1.4（exp）・4.1.5（nbf より前は受けない）")]
        [Basis("#825")]
        public void Reason_Expired_NotYetValid()
        {
            JObject p = Payload();
            p[OAuth2AndOIDCConst.exp] = DateTimeOffset.Now.AddHours(-1).ToUnixTimeSeconds();
            Assert.That(this.Verify(this.Sign(p)).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.Expired), "過ぎた");

            p.Remove(OAuth2AndOIDCConst.exp);
            Assert.That(this.Verify(this.Sign(p)).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.Expired), "無い");

            p = Payload();
            p[OAuth2AndOIDCConst.nbf] = DateTimeOffset.Now.AddHours(1).ToUnixTimeSeconds();
            Assert.That(this.Verify(this.Sign(p)).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.NotYetValid), "nbf が未来");

            p[OAuth2AndOIDCConst.nbf] = "not a date";
            Assert.That(this.Verify(this.Sign(p)).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.NotYetValid), "nbf が読めない");
        }

        /// <summary>aud が期待する値を含まなければ InvalidAudience（違う・無い・オブジェクト）。</summary>
        [Test]
        [Basis("RFC 9068 4（aud が資源サーバを表す値を含まなければ断る）・RFC 7519 4.1.3（aud は文字列か文字列の配列）")]
        [Basis("#825")]
        public void Reason_InvalidAudience()
        {
            JObject p = Payload();
            p[OAuth2AndOIDCConst.aud] = "https://other.example.com/";
            Assert.That(this.Verify(this.Sign(p)).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidAudience), "違う");

            p[OAuth2AndOIDCConst.aud] = new JObject { ["x"] = Aud };
            Assert.That(this.Verify(this.Sign(p)).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidAudience), "オブジェクト");

            p.Remove(OAuth2AndOIDCConst.aud);
            Assert.That(this.Verify(this.Sign(p)).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidAudience), "無い");
        }

        /// <summary>
        /// isRevoked が true を返せば Revoked。isRevoked はほかの確かめがすべて通った後にだけ呼ばれ、確かめたペイロードを受ける。
        /// </summary>
        [Test]
        [Basis("設計：AccessToken.VerifyForResource（isRevoked を受ける版）の param（ほかの確かめがすべて通った後にだけ呼ぶ）")]
        [Basis("#825")]
        public void Reason_Revoked()
        {
            string seenJti = null;
            int calls = 0;
            Func<JObject, bool> revoked = jobj => { calls++; seenJti = (string)jobj[OAuth2AndOIDCConst.jti]; return true; };

            AccessTokenVerifyResult r = AccessToken.VerifyForResource(this.Sign(Payload()), this._asPublic, Iss, new[] { Aud }, null, revoked, true);
            Assert.That(r.Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.Revoked));
            Assert.That(seenJti, Is.EqualTo("jti01"));

            Assert.That(AccessToken.VerifyForResource(this.Sign(Payload()), this._asPublic, Iss, new[] { Aud }, null, jobj => false, true).IsValid,
                Is.True, "失効していない");

            calls = 0;
            AccessToken.VerifyForResource(this.Sign(Payload()), this._otherPublic, Iss, new[] { Aud }, null, revoked, true);
            Assert.That(calls, Is.EqualTo(0), "署名が通らなければ呼ばない");
        }

        /// <summary>断ったときは、理由のほかの値（sub など）を入れず、種類は Unknown。</summary>
        [Test]
        [Basis("設計：AccessTokenVerifyResult の remarks（IsValid が false のときは、Reason のほかの値を入れない）")]
        [Basis("#825")]
        public void Failed_HasNoContents()
        {
            JObject p = Payload();
            p[OAuth2AndOIDCConst.aud] = "https://other.example.com/";
            p[MpasClientTokenClaim] = true;

            AccessTokenVerifyResult r = this.Verify(this.Sign(p));

            Assert.That(r.IsValid, Is.False);
            Assert.That(r.Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.Unknown));
            Assert.That(r.Subject, Is.Null);
            Assert.That(r.ClientId, Is.Null);
            Assert.That(r.Issuer, Is.Null);
            Assert.That(r.Payload, Is.Null);
            Assert.That(r.Scopes, Is.Empty);
            Assert.That(r.Audiences, Is.Empty);
        }

        #endregion

        #region 種類の見分け

        /// <summary>
        /// KindByBooleanClaim：印が JSON の true なら Client、false か無ければ User、ほかの型なら Unknown。
        /// sub が利用者の ID と同じ文字列でも、印があれば Client（sub から推測しない）。
        /// </summary>
        [Test]
        [Basis("RFC 9700 4.15.1（資源サーバが、利用者のトークンとクライアントのトークンを見分けられる手段を、認可サーバが用意する）")]
        [Basis("RFC 9068 2.2（クライアントだけのトークンの sub は、クライアントを表す）")]
        [Basis("#825")]
        public void Kind_ByBooleanClaim()
        {
            JObject p = Payload();

            p[MpasClientTokenClaim] = true;
            AccessTokenVerifyResult r = this.Verify(this.Sign(p));
            Assert.That(r.Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.Client), "true");
            Assert.That(r.Subject, Is.EqualTo("user01"), "sub が利用者の ID と同じ文字列でも、種類は印で決まる");

            p[MpasClientTokenClaim] = false;
            Assert.That(this.Verify(this.Sign(p)).Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.User), "false");

            p[MpasClientTokenClaim] = "true";
            r = this.Verify(this.Sign(p));
            Assert.That(r.Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.Unknown), "文字列の true は見分けられない");
            Assert.That(r.IsValid, Is.True, "種類を見分けられなくても、使ってよいかとは別");

            p.Remove(MpasClientTokenClaim);
            Assert.That(this.Verify(this.Sign(p)).Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.User), "無い（認可サーバの約束）");
        }

        /// <summary>種類を見分ける関数を渡さなければ Unknown（印があっても、部品は推測しない）。渡した関数の値をそのまま返す。</summary>
        [Test]
        [Basis("設計：AccessToken.VerifyForResourceの remarks（部品は sub から推測しない。classifyKind が無ければ Unknown）")]
        [Basis("#825")]
        public void Kind_WithoutClassifier_IsUnknown()
        {
            JObject p = Payload();
            p[MpasClientTokenClaim] = true;
            string at = this.Sign(p);

            AccessTokenVerifyResult r = AccessToken.VerifyForResource(at, this._asPublic, Iss, new[] { Aud }, null);
            Assert.That(r.IsValid, Is.True);
            Assert.That(r.Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.Unknown));

            // 認可サーバの別の約束（例：client_id と sub が同じならクライアント）も、関数で表せる
            p.Remove(MpasClientTokenClaim);
            p[OAuth2AndOIDCConst.sub] = "client01";
            r = AccessToken.VerifyForResource(this.Sign(p), this._asPublic, Iss, new[] { Aud },
                jobj => (string)jobj[OAuth2AndOIDCConst.sub] == (string)jobj[OAuth2AndOIDCConst.client_id]
                    ? AccessTokenVerifyResult.Kinds.Client : AccessTokenVerifyResult.Kinds.User);
            Assert.That(r.Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.Client));
        }

        #endregion

        #region 引数の誤り

        /// <summary>鍵・iss・auds・印の名前を渡さないのは誤用（設定に倒さず、ArgumentNullException）。</summary>
        [Test]
        [Basis("設計：Framework の ANALYSIS.md 11 節の 6（引数で受ける版は、null・空で設定へ倒さない）")]
        [Basis("#825")]
        public void Arguments_Null_Throw()
        {
            string at = this.Sign(Payload());
            Assert.Throws<ArgumentNullException>(() => AccessToken.VerifyForResource(at, null, Iss, new[] { Aud }, null), "jws");
            Assert.Throws<ArgumentNullException>(() => AccessToken.VerifyForResource(at, this._asPublic, "", new[] { Aud }, null), "iss");
            Assert.Throws<ArgumentNullException>(() => AccessToken.VerifyForResource(at, this._asPublic, Iss, new string[0], null), "auds");
            Assert.Throws<ArgumentNullException>(() => AccessToken.KindByBooleanClaim(""), "clientTokenClaimName");
        }

        #endregion

        #region 従来の Verify の範囲（#838）

        /// <summary>従来の Verify（jws・iss・auds を受ける版）で、検証して範囲と roles を読む</summary>
        private bool LegacyVerify(string at, out List<string> roles, out List<string> scopes)
        {
            string sub;
            JObject jobj;
            return AccessToken.Verify(at, this._asPublic, Iss, new[] { Aud }, false, out sub, out roles, out scopes, out jobj);
        }

        /// <summary>
        /// 従来の Verify も、範囲を scope（空白区切り）と scopes（配列）の和で返し、重なりを除く。VerifyForResource の Scopes と同じ。
        /// scopes だけのトークン（今の汎用認証サイト）は、2026/12/19 より前と同じ値。
        /// </summary>
        /// <param name="scope">scope の値（null なら入れない）</param>
        /// <param name="scopes">scopes の値（空白区切りで渡し、配列にする。null なら入れない）</param>
        /// <param name="expected">期待する範囲（空白区切り）</param>
        [TestCase("openid profile", null, "openid profile")]
        [TestCase(null, "openid profile", "openid profile")]
        [TestCase("openid  profile", "profile email", "openid profile email")]
        [TestCase(null, null, "")]
        [Basis("RFC 9068 2.2.3（scope は RFC 8693 4.2 の空白区切りの文字列）")]
        [Basis("#838")]
        public void LegacyVerify_ScopeAndScopes(string scope, string scopes, string expected)
        {
            JObject p = Payload();
            if (scope != null)
            {
                p[OAuth2AndOIDCConst.scope] = scope;
            }
            if (scopes != null)
            {
                p[OAuth2AndOIDCConst.scopes] = new JArray(scopes.Split(' '));
            }
            string at = this.Sign(p);

            List<string> roles, actual;
            Assert.That(this.LegacyVerify(at, out roles, out actual), Is.True);

            string[] expectedList = expected.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            Assert.That(actual, Is.EqualTo(expectedList));
            Assert.That(this.Verify(at).Scopes, Is.EqualTo(expectedList), "VerifyForResource と同じ");
        }

        /// <summary>
        /// 従来の Verify は、roles・scopes が配列でなければ空にし、例外にしない（ほかの確かめどおり true を返す）。
        /// 配列の、文字列でない要素は読まない。VerifyForResource と同じ読み方。
        /// </summary>
        [Test]
        [Basis("設計：AccessToken.Verify の remarks（roles・scopes は文字列の配列のときだけ読む。配列でない値は空）")]
        [Basis("#838")]
        public void LegacyVerify_NonArrayRolesAndScopes_NotThrow()
        {
            List<string> roles, scopes;

            foreach (JToken bad in new JToken[] { "admin", 1, new JObject { ["a"] = "b" } })
            {
                JObject p = Payload();
                p[OAuth2AndOIDCConst.Scope_Roles] = bad.DeepClone();
                p[OAuth2AndOIDCConst.scopes] = bad.DeepClone();
                string at = this.Sign(p);

                Assert.That(this.LegacyVerify(at, out roles, out scopes), Is.True, bad.ToString(Formatting.None));
                Assert.That(roles, Is.Empty, bad.ToString(Formatting.None));
                Assert.That(scopes, Is.Empty, bad.ToString(Formatting.None));
            }

            JObject q = Payload();
            q[OAuth2AndOIDCConst.Scope_Roles] = new JArray("admin", true);
            q[OAuth2AndOIDCConst.scopes] = new JArray("profile", 1);
            Assert.That(this.LegacyVerify(this.Sign(q), out roles, out scopes), Is.True);
            Assert.That(roles, Is.EqualTo(new[] { "admin" }), "文字列でない要素は読まない");
            Assert.That(scopes, Is.EqualTo(new[] { "profile" }), "文字列でない要素は読まない");
        }

        #endregion

        /// <summary>base64url（none の JWT を作るため）</summary>
        private static string Base64Url(string s)
        {
            return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }
    }
}
