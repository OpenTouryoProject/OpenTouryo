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
//* クラス日本語名  ：AccessToken の結果を返す Verify・KindByBooleanClaim・KindByPresenceClaim・KindByRule の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/19  玄人 幸道         新規作成（#825）
//*  2026/12/19  玄人 幸道         従来の Verify でも scope と scopes の両方を読み、配列でない roles・scopes で例外にならないことのテストを足した（#838）
//*  2026/12/21  玄人 幸道         VerifyForResource を Verify に戻したのに追随し、設定を読む Verify・KindByPresenceClaim・KindByRule のテストを足した（#851）
//*  2026/12/29  玄人 幸道         確かめた結果からクレームの一覧を作る ToClaims のテストを足した（#854）
//*  2027/01/01  玄人 幸道         期限の過ぎたトークンでも、署名が合わなければ InvalidSignature になる（署名を期限より先に確かめる）ことのテストを足した（#878）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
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

// bool を返す Verify（Obsolete。#851）の振る舞いも、従来どおり確かめる
#pragma warning disable CS0618

namespace TestFramework.Authentication
{
    /// <summary>AccessToken の結果を返す Verify・KindByBooleanClaim・KindByPresenceClaim・KindByRule の単体テスト（#825・#851）</summary>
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
            return AccessToken.Verify(at, this._asPublic, Iss, new[] { Aud },
                AccessToken.KindByBooleanClaim(MpasClientTokenClaim), null, true);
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
            AccessTokenVerifyResult r = AccessToken.Verify(idTokenLike, this._asPublic, Iss, new[] { Aud }, null, null, false);
            Assert.That(r.IsValid, Is.True, "requireAtJwt が false");
        }

#if NETCOREAPP
        /// <summary>
        /// JWE（Nested JWT）なら、typ は、外側の JWE のヘッダではなく、復号して署名を確かめた中の JWS のヘッダで確かめる。
        /// 外側のヘッダは署名で守られていない（中が typ の JWT でも、外側に at+jwt を書ける）。
        /// 結果を返す Verify と、bool を返す Verify（requireAtJwt が true）の両方（net10.0 だけ。設定の秘密鍵で復号するため、構成を差し替える）。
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
                Assert.That(AccessToken.Verify(innerJwt, this._asPublic, Iss, new[] { Aud }, null, null, false).IsValid,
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
            AccessTokenVerifyResult r = AccessToken.Verify(at, this._otherPublic, Iss, new[] { Aud }, null, null, true);
            Assert.That(r.Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidSignature), "別の鍵");

            string none = Base64Url("{\"alg\":\"none\",\"typ\":\"at+jwt\"}") + "." + Base64Url(Payload().ToString(Formatting.None)) + ".";
            Assert.That(this.Verify(none).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidSignature), "alg が none");

            Assert.That(this.Verify("not a jwt").Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidTyp), "JWT でない（typ を読めない）");
            Assert.That(AccessToken.Verify("not a jwt", this._asPublic, Iss, new[] { Aud }, null, null, false).Reason,
                Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidSignature), "JWT でない（typ を見ない）");
            Assert.That(AccessToken.Verify(null, this._asPublic, Iss, new[] { Aud }, null, null, false).Reason,
                Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidSignature), "null（例外にしない）");
        }

        /// <summary>exp が過ぎ、署名も合わないトークンは、Expired ではなく InvalidSignature（署名を、期限より先に確かめる）。#878</summary>
        [Test]
        [Basis("設計：AccessToken.Verify の remarks（確かめる順の表：2 が署名、5 が exp）")]
        [Basis("#878（GHSA-29wx-vh33-7x7r：期限切れの誤りだけを見て、署名の誤りを見落とす）")]
        public void Reason_InvalidSignatureBeforeExpired()
        {
            JObject p = Payload();
            p[OAuth2AndOIDCConst.exp] = DateTimeOffset.Now.AddHours(-1).ToUnixTimeSeconds();
            string at = this.Sign(p);

            Assert.That(this.Verify(at).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.Expired), "対照：署名が合えば Expired");
            Assert.That(AccessToken.Verify(at, this._otherPublic, Iss, new[] { Aud }, null, null, true).Reason,
                Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidSignature), "署名が合わない");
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
        [Basis("設計：AccessToken.Verify（結果を返す版。isRevoked を受ける版）の param（ほかの確かめがすべて通った後にだけ呼ぶ）")]
        [Basis("#825")]
        public void Reason_Revoked()
        {
            string seenJti = null;
            int calls = 0;
            Func<JObject, bool> revoked = jobj => { calls++; seenJti = (string)jobj[OAuth2AndOIDCConst.jti]; return true; };

            AccessTokenVerifyResult r = AccessToken.Verify(this.Sign(Payload()), this._asPublic, Iss, new[] { Aud }, null, revoked, true);
            Assert.That(r.Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.Revoked));
            Assert.That(seenJti, Is.EqualTo("jti01"));

            Assert.That(AccessToken.Verify(this.Sign(Payload()), this._asPublic, Iss, new[] { Aud }, null, jobj => false, true).IsValid,
                Is.True, "失効していない");

            calls = 0;
            AccessToken.Verify(this.Sign(Payload()), this._otherPublic, Iss, new[] { Aud }, null, revoked, true);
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
        [Basis("設計：AccessToken.Verify（結果を返す版）の remarks（部品は sub から推測しない。classifyKind が無ければ Unknown）")]
        [Basis("#825")]
        public void Kind_WithoutClassifier_IsUnknown()
        {
            JObject p = Payload();
            p[MpasClientTokenClaim] = true;
            string at = this.Sign(p);

            AccessTokenVerifyResult r = AccessToken.Verify(at, this._asPublic, Iss, new[] { Aud }, null, null, true);
            Assert.That(r.IsValid, Is.True);
            Assert.That(r.Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.Unknown));

            // 認可サーバの別の約束（例：client_id と sub が同じならクライアント）も、関数で表せる
            p.Remove(MpasClientTokenClaim);
            p[OAuth2AndOIDCConst.sub] = "client01";
            r = AccessToken.Verify(this.Sign(p), this._asPublic, Iss, new[] { Aud },
                jobj => (string)jobj[OAuth2AndOIDCConst.sub] == (string)jobj[OAuth2AndOIDCConst.client_id]
                    ? AccessTokenVerifyResult.Kinds.Client : AccessTokenVerifyResult.Kinds.User, null, true);
            Assert.That(r.Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.Client));
        }

        /// <summary>クレームが在るかで見分ける：在れば（値によらず）Client、無ければ User（Keycloak の client credentials の client_id）</summary>
        [Test]
        [Basis("設計：AccessToken.KindByPresenceClaim の remarks（クレームが在れば Client、無ければ User）")]
        [Basis("#851")]
        public void Kind_ByPresenceClaim()
        {
            Func<JObject, AccessTokenVerifyResult.Kinds> kind = AccessToken.KindByPresenceClaim(OAuth2AndOIDCConst.client_id);

            JObject p = Payload();
            Assert.That(this.VerifyWith(p, kind).Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.Client), "在る");

            p[OAuth2AndOIDCConst.client_id] = false;
            Assert.That(this.VerifyWith(p, kind).Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.Client), "値によらない");

            p.Remove(OAuth2AndOIDCConst.client_id);
            Assert.That(this.VerifyWith(p, kind).Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.User), "無い");

            Assert.Throws<ArgumentNullException>(() => AccessToken.KindByPresenceClaim(""), "clientTokenClaimName");
        }

        /// <summary>
        /// 規則の文字列から作る：BooleanClaim は KindByBooleanClaim、PresenceClaim は KindByPresenceClaim と同じ。
        /// クレームの名前は最初の ':' の後ろ全部（urn: の ':' を含む）。null・空は null、形が違えば ArgumentException。
        /// </summary>
        [Test]
        [Basis("設計：AccessToken.KindByRule(string) の remarks（規則の形・null と空・形が違うときの例外）")]
        [Basis("#851")]
        public void Kind_ByRule()
        {
            JObject client = Payload();
            client[MpasClientTokenClaim] = true;
            JObject user = Payload();
            user.Remove(OAuth2AndOIDCConst.client_id);

            Func<JObject, AccessTokenVerifyResult.Kinds> boolean = AccessToken.KindByRule("BooleanClaim:" + MpasClientTokenClaim);
            Assert.That(this.VerifyWith(client, boolean).Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.Client), "BooleanClaim（urn: の ':' を含む）");
            Assert.That(this.VerifyWith(user, boolean).Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.User), "BooleanClaim の無い");

            Func<JObject, AccessTokenVerifyResult.Kinds> presence = AccessToken.KindByRule("PresenceClaim:" + OAuth2AndOIDCConst.client_id);
            Assert.That(this.VerifyWith(Payload(), presence).Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.Client), "PresenceClaim");
            Assert.That(this.VerifyWith(user, presence).Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.User), "PresenceClaim の無い");

            Assert.That(AccessToken.KindByRule(null), Is.Null, "null は見分けない");
            Assert.That(AccessToken.KindByRule(""), Is.Null, "空は見分けない");

            foreach (string bad in new[] { "BooleanClaim", "BooleanClaim:", ":client_id", "booleanclaim:x", "Other:x", "x" })
            {
                Assert.Throws<ArgumentException>(() => AccessToken.KindByRule(bad), bad);
            }
        }

        /// <summary>種類を見分ける関数を渡して、引数で受ける版で確かめる</summary>
        private AccessTokenVerifyResult VerifyWith(JObject payload, Func<JObject, AccessTokenVerifyResult.Kinds> classifyKind)
        {
            return AccessToken.Verify(this.Sign(payload), this._asPublic, Iss, new[] { Aud }, classifyKind, null, true);
        }

        #endregion

#if NETCOREAPP
        #region 設定を読む版（#851）

        /// <summary>構成を差し替えて、テストの後で空に戻す</summary>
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

        /// <summary>設定の証明書の鍵（SpRp_RsaCerFilePath と組の秘密鍵）で署名する（kid を書かないので、設定の証明書で確かめる）</summary>
        private static string SignBySettingsKey(JObject payload, string typ)
        {
            JWS_RS256_Param signer = new JWS_RS256_Param(TestCertificates.RsaPrivateKey().ExportParameters(true));
            signer.JWSHeader.typ = typ;
            return signer.Create(payload.ToString(Formatting.None));
        }

        /// <summary>
        /// 設定を読む版は、bool を返す設定の版（Obsolete）と同じ設定で確かめる：鍵は設定から選び（証明書）、iss は SpRp_Issuer、
        /// aud は OAuth2AndOidcClientIDs（無ければ確かめない）、typ は OAuth2AndOidcRequireAtJwt。通る・断るは、bool を返す版と同じ。
        /// </summary>
        [Test]
        [Basis("設計：AccessToken.Verify（設定を読む版）の remarks（読む設定の表。bool を返す設定の版と同じ設定・同じ鍵）")]
        [Basis("#851")]
        public void SettingsVerify_SameAsLegacy()
        {
            Func<string, bool> legacy = at =>
            {
                string sub; List<string> roles; List<string> scopes; JObject jobj;
                return AccessToken.Verify(at, out sub, out roles, out scopes, out jobj);
            };

            string valid = SignBySettingsKey(Payload(), JwtConst.AT_JWT);
            JObject otherAud = Payload();
            otherAud[OAuth2AndOIDCConst.aud] = "https://other.example.com/";
            string otherAudToken = SignBySettingsKey(otherAud, JwtConst.AT_JWT);
            string jwtTyp = SignBySettingsKey(Payload(), JwtConst.JWT);
            string otherKey = this.Sign(Payload());

            Dictionary<string, string> settings = new Dictionary<string, string>
            {
                { "SpRp_Issuer", Iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientIDs:0", Aud },
                { "OAuth2AndOidcRequireAtJwt", "true" },
            };

            WithConfig(settings, () =>
            {
                AccessTokenVerifyResult r = AccessToken.Verify(valid, (Func<JObject, AccessTokenVerifyResult.Kinds>)null);
                Assert.That(r.IsValid, Is.True, "正しい");
                Assert.That(r.Subject, Is.EqualTo("user01"));
                Assert.That(r.Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.Unknown), "見分ける関数が無ければ Unknown");
                Assert.That(legacy(valid), Is.True, "bool を返す版も通す");

                Assert.That(AccessToken.Verify(otherAudToken, null).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidAudience), "aud が一覧に無い");
                Assert.That(legacy(otherAudToken), Is.False);

                Assert.That(AccessToken.Verify(jwtTyp, null).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidTyp), "typ が at+jwt でない");
                Assert.That(legacy(jwtTyp), Is.False);

                Assert.That(AccessToken.Verify(otherKey, null).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidSignature), "設定の鍵と違う");
                Assert.That(legacy(otherKey), Is.False);
            });

            // aud の一覧が無ければ、aud を確かめない（従来どおり。4.0 で断る予定。#656）。typ も、設定が無ければ見ない
            settings.Remove("OAuth2AndOidcClientIDs:0");
            settings.Remove("OAuth2AndOidcRequireAtJwt");
            WithConfig(settings, () =>
            {
                Assert.That(AccessToken.Verify(otherAudToken, null).IsValid, Is.True, "aud の一覧が無い");
                Assert.That(legacy(otherAudToken), Is.True);
                Assert.That(AccessToken.Verify(jwtTyp, null).IsValid, Is.True, "typ の設定が無い");
                Assert.That(legacy(jwtTyp), Is.True);
            });

            // 期待する iss が空なら InvalidIssuer（null どうしを一致させない。#779）
            settings.Remove("SpRp_Issuer");
            JObject noIss = Payload();
            noIss.Remove(OAuth2AndOIDCConst.iss);
            string noIssToken = SignBySettingsKey(noIss, JwtConst.AT_JWT);
            WithConfig(settings, () =>
            {
                Assert.That(AccessToken.Verify(noIssToken, null).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidIssuer), "設定の iss が空");
                Assert.That(legacy(noIssToken), Is.False);
            });
        }

        /// <summary>
        /// 設定を読む版の aud：単数の OAuth2AndOidcClientID だけでも照合する。一覧（OAuth2AndOidcClientIDs）の形が誤っていれば、
        /// すべて InvalidAudience（設定の誤りを「確かめない」側に倒さない）。bool を返す版と同じ。
        /// </summary>
        [Test]
        [Basis("設計：AccessToken.Verify（設定を読む版）の remarks（aud は OAuth2AndOIDCParams.ClientID / ClientIDs。ClientIDs が壊れていれば InvalidAudience）")]
        [Basis("#655")]
        [Basis("#851")]
        public void SettingsVerify_ClientIdSingularAndMalformed()
        {
            Func<string, bool> legacy = at =>
            {
                string sub; List<string> roles; List<string> scopes; JObject jobj;
                return AccessToken.Verify(at, out sub, out roles, out scopes, out jobj);
            };

            string valid = SignBySettingsKey(Payload(), JwtConst.AT_JWT);
            JObject otherAud = Payload();
            otherAud[OAuth2AndOIDCConst.aud] = "https://other.example.com/";
            string otherAudToken = SignBySettingsKey(otherAud, JwtConst.AT_JWT);

            // 単数の OAuth2AndOidcClientID だけ
            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Issuer", Iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientID", Aud },
            }, () =>
            {
                Assert.That(AccessToken.Verify(valid, null).IsValid, Is.True, "単数の設定と一致");
                Assert.That(legacy(valid), Is.True);
                Assert.That(AccessToken.Verify(otherAudToken, null).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidAudience), "単数の設定と違う");
                Assert.That(legacy(otherAudToken), Is.False);
            });

            // 一覧の要素が、文字列でなくオブジェクト（net10.0 のバインドは、例外にせず要素を飛ばす）
            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Issuer", Iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientIDs:0:x", Aud },
            }, () =>
            {
                Assert.That(AccessToken.Verify(valid, null).Reason, Is.EqualTo(AccessTokenVerifyResult.Reasons.InvalidAudience), "一覧の形が誤っている");
                Assert.That(legacy(valid), Is.False);
            });
        }

        /// <summary>
        /// 設定（OAuth2AndOidcTokenKindRule）の規則で見分ける：KindByRule() は、設定が無ければ null、形が違えば FrameworkException。
        /// </summary>
        [Test]
        [Basis("設計：AccessToken.KindByRule()・OAuth2AndOIDCParams.TokenKindRule の remarks（設定が無ければ見分けない。形が違えば FrameworkException）")]
        [Basis("#851")]
        public void SettingsKindByRule()
        {
            JObject client = Payload();
            client[MpasClientTokenClaim] = true;
            string clientToken = SignBySettingsKey(client, JwtConst.AT_JWT);

            Dictionary<string, string> settings = new Dictionary<string, string>
            {
                { "SpRp_Issuer", Iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcTokenKindRule", "BooleanClaim:" + MpasClientTokenClaim },
            };

            WithConfig(settings, () =>
            {
                Assert.That(AccessToken.Verify(clientToken, AccessToken.KindByRule()).Kind,
                    Is.EqualTo(AccessTokenVerifyResult.Kinds.Client), "設定の規則で見分ける");
            });

            // PresenceClaim（Keycloak の約束）：client_id が在れば Client、無ければ User
            JObject user = Payload();
            user.Remove(OAuth2AndOIDCConst.client_id);
            string userToken = SignBySettingsKey(user, JwtConst.AT_JWT);
            string withClientId = SignBySettingsKey(Payload(), JwtConst.AT_JWT);

            settings["OAuth2AndOidcTokenKindRule"] = "PresenceClaim:" + OAuth2AndOIDCConst.client_id;
            WithConfig(settings, () =>
            {
                AccessTokenVerifyResult r = AccessToken.Verify(userToken, AccessToken.KindByRule());
                Assert.That(r.IsValid, Is.True);
                Assert.That(r.Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.User), "client_id が無い");
                Assert.That(AccessToken.Verify(withClientId, AccessToken.KindByRule()).Kind,
                    Is.EqualTo(AccessTokenVerifyResult.Kinds.Client), "client_id が在る");
            });

            settings.Remove("OAuth2AndOidcTokenKindRule");
            WithConfig(settings, () =>
            {
                Assert.That(AccessToken.KindByRule(), Is.Null, "設定が無ければ見分けない");
                Assert.That(OAuth2AndOIDCParams.TokenKindRule, Is.EqualTo(""));
            });

            settings["OAuth2AndOidcTokenKindRule"] = "Other:x";
            WithConfig(settings, () =>
            {
                Assert.Throws<Touryo.Infrastructure.Framework.Exceptions.FrameworkException>(() => AccessToken.KindByRule(), "形が違う");
            });
        }

        #endregion
#endif

        #region クレームの一覧（ToClaims。#854）

        /// <summary>クレームの一覧を、(種類, 値) の並びにする（順も比べるため）</summary>
        private static string[] TypeValues(List<Claim> claims)
        {
            return claims.Select(c => c.Type + "=" + c.Value).ToArray();
        }

        /// <summary>
        /// 利用者のトークン（Kind が User）なら、Name（sub）・Role・scopes・aud・種類・client_id を、この順で作る。
        /// 送信元の IP アドレスは入れない（呼び出し側が足す）。
        /// </summary>
        [Test]
        [Basis("設計：AccessTokenVerifyResult.ToClaims の remarks（基盤の Web API の親クラスが積むクレームと同じものを、同じ順で作る）")]
        [Basis("#854")]
        public void ToClaims_User_AllClaimsInOrder()
        {
            JObject p = Payload();
            p[OAuth2AndOIDCConst.scope] = "openid profile";
            p[OAuth2AndOIDCConst.Scope_Roles] = new JArray("admin", "user");

            List<Claim> claims = this.Verify(this.Sign(p)).ToClaims();

            Assert.That(TypeValues(claims), Is.EqualTo(new[]
            {
                ClaimTypes.Name + "=user01",
                ClaimTypes.Role + "=admin,user",
                OAuth2AndOIDCConst.UrnScopesClaim + "=openid,profile",
                OAuth2AndOIDCConst.UrnAudienceClaim + "=" + Aud,
                OAuth2AndOIDCConst.UrnTokenKindClaim + "=User",
                OAuth2AndOIDCConst.UrnClientIdClaim + "=client01"
            }));
        }

        /// <summary>クライアントだけのトークン（Kind が Client）なら、sub を利用者の名前（ClaimTypes.Name）に入れない。</summary>
        [Test]
        [Basis("RFC 9700 4.15.1（クライアントの sub を、利用者として扱わない）・RFC 9068 2.2（client_credentials の sub はクライアントを表す）")]
        [Basis("#851")]
        [Basis("#854")]
        public void ToClaims_Client_NoName()
        {
            JObject p = Payload();
            p[MpasClientTokenClaim] = true;

            AccessTokenVerifyResult r = this.Verify(this.Sign(p));
            Assert.That(r.Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.Client));

            List<Claim> claims = r.ToClaims();

            Assert.That(claims.Any(c => c.Type == ClaimTypes.Name), Is.False, "利用者の名前を入れない");
            Assert.That(TypeValues(claims), Is.EqualTo(new[]
            {
                ClaimTypes.Role + "=",
                OAuth2AndOIDCConst.UrnScopesClaim + "=",
                OAuth2AndOIDCConst.UrnAudienceClaim + "=" + Aud,
                OAuth2AndOIDCConst.UrnTokenKindClaim + "=Client",
                OAuth2AndOIDCConst.UrnClientIdClaim + "=client01"
            }));
        }

        /// <summary>
        /// 種類を見分けない（Kind が Unknown）なら、従来どおり sub を Name に入れる（後方互換）。
        /// client_id が無ければ、そのクレームを入れない。aud が配列なら、JToken.ToString() の JSON の文字列にする（従来どおり）。
        /// </summary>
        [Test]
        [Basis("設計：AccessTokenVerifyResult.ToClaims の remarks（Unknown は Name を入れる・client_id が無ければ入れない・aud は JToken.ToString()）")]
        [Basis("#854")]
        public void ToClaims_Unknown_NameKept_NoClientId_AudArray()
        {
            JObject p = Payload();
            p.Remove(OAuth2AndOIDCConst.client_id);
            JArray aud = new JArray("https://other.example.com/", Aud);
            p[OAuth2AndOIDCConst.aud] = aud;

            AccessTokenVerifyResult r = AccessToken.Verify(this.Sign(p), this._asPublic, Iss, new[] { Aud }, null, null, true);
            Assert.That(r.Kind, Is.EqualTo(AccessTokenVerifyResult.Kinds.Unknown));

            List<Claim> claims = r.ToClaims();

            Assert.That(TypeValues(claims), Is.EqualTo(new[]
            {
                ClaimTypes.Name + "=user01",
                ClaimTypes.Role + "=",
                OAuth2AndOIDCConst.UrnScopesClaim + "=",
                OAuth2AndOIDCConst.UrnAudienceClaim + "=" + aud.ToString(),
                OAuth2AndOIDCConst.UrnTokenKindClaim + "=Unknown"
            }));
        }

        /// <summary>確かめられなかった結果（IsValid が false）からは、クレームを作らせない。</summary>
        [Test]
        [Basis("設計：AccessTokenVerifyResult の remarks（IsValid が false のときは、ほかの値を利用者の判断に使わせない）・ToClaims の exception")]
        [Basis("#854")]
        public void ToClaims_Invalid_Throws()
        {
            AccessTokenVerifyResult r = AccessToken.Verify(this.Sign(Payload()), this._otherPublic, Iss, new[] { Aud }, null, null, true);
            Assert.That(r.IsValid, Is.False);

            Assert.Throws<InvalidOperationException>(() => r.ToClaims());
        }

        /// <summary>
        /// sub が無いと、Kind が Client でなければ ArgumentNullException（親クラスは、未認証として扱う）。
        /// Kind が Client なら Name を入れないので、sub が無くても作れる。
        /// </summary>
        [Test]
        [Observation("sub の無い利用者のトークンで例外になるのは、取り出す前の親クラスの振る舞いを写した（Claim の値に null を渡せない）")]
        public void ToClaims_NoSub()
        {
            JObject p = Payload();
            p.Remove(OAuth2AndOIDCConst.sub);
            Assert.Throws<ArgumentNullException>(() => this.Verify(this.Sign(p)).ToClaims(), "User");

            p[MpasClientTokenClaim] = true;
            List<Claim> claims = this.Verify(this.Sign(p)).ToClaims();
            Assert.That(claims.Any(c => c.Type == ClaimTypes.Name), Is.False, "Client");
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
            Assert.Throws<ArgumentNullException>(() => AccessToken.Verify(at, null, Iss, new[] { Aud }, null, null, true), "jws");
            Assert.Throws<ArgumentNullException>(() => AccessToken.Verify(at, this._asPublic, "", new[] { Aud }, null, null, true), "iss");
            Assert.Throws<ArgumentNullException>(() => AccessToken.Verify(at, this._asPublic, Iss, new string[0], null, null, true), "auds");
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
        /// 従来の Verify も、範囲を scope（空白区切り）と scopes（配列）の和で返し、重なりを除く。結果を返す Verify の Scopes と同じ。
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
            Assert.That(this.Verify(at).Scopes, Is.EqualTo(expectedList), "結果を返す Verify と同じ");
        }

        /// <summary>
        /// 従来の Verify は、roles・scopes が配列でなければ空にし、例外にしない（ほかの確かめどおり true を返す）。
        /// 配列の、文字列でない要素は読まない。結果を返す Verify と同じ読み方。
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
