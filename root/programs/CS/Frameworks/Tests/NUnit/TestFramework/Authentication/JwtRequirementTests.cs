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
//* クラス名        ：JwtRequirementTests
//* クラス日本語名  ：JWT の検証の要求の一覧（ANALYSIS.requirement.md）の隙間を埋める単体テスト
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
using System.Text;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestFramework.Authentication
{
    /// <summary>JWT の検証の要求の一覧（ANALYSIS.requirement.md）の隙間を埋める単体テスト</summary>
    /// <remarks>
    /// **要求の一覧（Framework/Authentication/ANALYSIS.requirement.md の 2 節）で「無い」だった行**を、ここで測る（#756）。
    /// 根拠（[Basis]）には、仕様の節と、一覧の行の ID（OTR-REQ-…）を並べる。
    /// 既に測っている行は、それぞれのテスト（JwtTokenTests・JwtAssertionTests・RequestObjectTests など）が受け持つ。
    ///
    /// 止まるテストは、正しい形（対照）が通ることを確かめてから、1 つだけ崩した入力を渡し、断ることを確かめる。
    /// </remarks>
    [TestFixture]
    public class JwtRequirementTests
    {
        private const string Iss = "https://op.example.com/";
        private const string Aud = "client01";

        /// <summary>相手（OP）の署名鍵と、その公開鍵だけの JWS</summary>
        private JWS_RS256_Param _op;
        private JWS _opPublic;

        [SetUp]
        public void SetUp()
        {
            this._op = new JWS_RS256_Param();
            this._opPublic = new JWS_RS256_Param(this._op.RsaPublicParameters);
        }

        #region 道具

        /// <summary>1 時間後の exp（NumericDate）</summary>
        private static long Exp()
        {
            return DateTimeOffset.Now.AddHours(1).ToUnixTimeSeconds();
        }

        /// <summary>正しいペイロード（iss・aud・sub・exp）</summary>
        private static JObject Payload()
        {
            return new JObject
            {
                { OAuth2AndOIDCConst.iss, Iss },
                { OAuth2AndOIDCConst.aud, Aud },
                { OAuth2AndOIDCConst.sub, "user01" },
                { OAuth2AndOIDCConst.exp, JwtRequirementTests.Exp() },
            };
        }

        /// <summary>ID トークンの検証（jws・iss・aud を受ける版）</summary>
        private static bool VerifyIdToken(string jwt, JWS jws)
        {
            string sub, nonce;
            JObject jobj;
            return IdToken.Verify(jwt, null, null, null, jws, Iss, Aud, out sub, out nonce, out jobj);
        }

        /// <summary>アクセス トークンの検証（jws・iss・auds を受ける版）</summary>
        private static bool VerifyAccessToken(string jwt, JWS jws)
        {
            string sub;
            List<string> roles, scopes;
            JObject jobj;
            return AccessToken.Verify(jwt, jws, Iss, new[] { Aud }, out sub, out roles, out scopes, out jobj);
        }

        /// <summary>JARM の応答の検証（jws・iss・aud を受ける版）</summary>
        private static bool VerifyResponseObject(string jwt, JWS jws)
        {
            JObject jobj;
            return ResponseObject.Verify(jwt, jws, Iss, Aud, out jobj);
        }

        /// <summary>署名の無い JWT（alg が none。RFC 7519 6.1 の Unsecured JWT）</summary>
        private static string Unsecured(JObject payload)
        {
            return CustomEncode.ToBase64UrlString(Encoding.UTF8.GetBytes("{\"alg\":\"none\"}")) + "."
                + CustomEncode.ToBase64UrlString(Encoding.UTF8.GetBytes(payload.ToString(Formatting.None))) + ".";
        }

        #endregion

        #region RFC 7519（JWT）

        /// <summary>
        /// 同じ名前のクレームが 2 つあり、後ろが偽の iss なら断る。
        /// 仕様は「断る」か「字面で最後の値で読む」のどちらかを求め、どちらでも、この JWT は通らない。ID トークン・アクセス トークンの両方で確かめる。
        /// </summary>
        [Test]
        [Basis("RFC 7519 4（クレームの名前が重なる JWT は、断るか、字面で最後の値を返す JSON の構文解析を使わなければならない）")]
        [Basis("OTR-REQ-RFC7519-4-1")]
        public void DuplicateClaim_LastBadRejected()
        {
            string lastBad = JwtRequirementTests.DuplicateIss("https://evil.example.com/", false);

            Assert.That(JwtRequirementTests.VerifyIdToken(this._op.Create(lastBad), this._opPublic), Is.False, "IdToken");
            Assert.That(JwtRequirementTests.VerifyAccessToken(this._op.Create(lastBad), this._opPublic), Is.False, "AccessToken");
        }

        /// <summary>
        /// 同じ名前のクレームが 2 つあり、後ろが正しい iss なら通る（Newtonsoft.Json の既定の読み方で、後ろの値で読む）。
        /// </summary>
        [Test]
        [Observation("重なるクレームを断るか、後ろの値で読むかは仕様（RFC 7519 4）が選ばせる。今は後ろの値で読む（Newtonsoft.Json の既定）。断るように変わっても仕様には合う")]
        public void DuplicateClaim_LastWins()
        {
            string lastGood = JwtRequirementTests.DuplicateIss("https://evil.example.com/", true);

            Assert.That(JwtRequirementTests.VerifyIdToken(this._op.Create(lastGood), this._opPublic), Is.True, "IdToken");
            Assert.That(JwtRequirementTests.VerifyAccessToken(this._op.Create(lastGood), this._opPublic), Is.True, "AccessToken");
        }

        /// <summary>iss を 2 つ持つペイロード（lastGood なら、前が偽で後ろが正しい。そうでなければ逆）</summary>
        private static string DuplicateIss(string evil, bool lastGood)
        {
            string first = lastGood ? evil : Iss;
            string last = lastGood ? Iss : evil;
            return "{\"iss\":\"" + first + "\",\"iss\":\"" + last + "\",\"aud\":\"" + Aud + "\",\"sub\":\"user01\",\"exp\":" + JwtRequirementTests.Exp() + "}";
        }

        /// <summary>知らないクレーム（名前の衝突しない私的なクレーム）は、無視する（検証の結果を変えない）。</summary>
        [Test]
        [Basis("RFC 7519 4（アプリケーションが決めていなければ、理解できないクレームは無視しなければならない）")]
        [Basis("OTR-REQ-RFC7519-4-2")]
        public void UnknownClaims_Ignored()
        {
            JObject p = JwtRequirementTests.Payload();
            p["x-unknown"] = "value";
            p["x-object"] = new JObject { { "a", 1 } };

            Assert.That(JwtRequirementTests.VerifyIdToken(this._op.Create(p.ToString(Formatting.None)), this._opPublic), Is.True, "IdToken");
            Assert.That(JwtRequirementTests.VerifyAccessToken(this._op.Create(p.ToString(Formatting.None)), this._opPublic), Is.True, "AccessToken");
            Assert.That(JwtRequirementTests.VerifyResponseObject(this._op.Create(p.ToString(Formatting.None)), this._opPublic), Is.True, "ResponseObject");
        }

        /// <summary>
        /// iss・aud は、大文字・小文字を区別して比べる（正規化しない）。
        /// ID トークン・アクセス トークン・JARM の応答の、それぞれで、大文字にした iss・aud を断る。
        /// </summary>
        [Test]
        [Basis("RFC 7519 7.3（文字列の比べ方は、Unicode の正規化をせず、符号位置で比べる）")]
        [Basis("OpenID Connect Core 1.0 3.1.3.7 の 2（Issuer Identifier は iss と完全に一致しなければならない）")]
        [Basis("OTR-REQ-RFC7519-7.3-1")]
        [Basis("OTR-REQ-OIDC-CORE-3.1.3.7-2")]
        public void IssAud_CaseSensitive()
        {
            foreach (string claim in new[] { OAuth2AndOIDCConst.iss, OAuth2AndOIDCConst.aud })
            {
                JObject p = JwtRequirementTests.Payload();
                string good = this._op.Create(p.ToString(Formatting.None));
                p[claim] = ((string)p[claim]).ToUpperInvariant();
                string upper = this._op.Create(p.ToString(Formatting.None));

                Assert.That(JwtRequirementTests.VerifyIdToken(good, this._opPublic), Is.True, "対照");
                Assert.That(JwtRequirementTests.VerifyIdToken(upper, this._opPublic), Is.False, "IdToken：" + claim);
                Assert.That(JwtRequirementTests.VerifyAccessToken(upper, this._opPublic), Is.False, "AccessToken：" + claim);
                Assert.That(JwtRequirementTests.VerifyResponseObject(upper, this._opPublic), Is.False, "ResponseObject：" + claim);
            }
        }

        #endregion

        #region alg の none

        /// <summary>
        /// 署名の無い JWT（alg が none）は、検証鍵を渡しても、渡さなくても断る。
        /// アクセス トークン（RFC 9068）・JARM の応答・ID トークン・要求オブジェクト（RFC 9101）の、それぞれで確かめる。
        /// </summary>
        [Test]
        [Basis("RFC 9068 4（リソース サーバは、alg が none の JWT を断らなければならない）")]
        [Basis("JARM 2.4 の 5（署名を確かめ、alg が none の応答を受けてはならない）")]
        [Basis("RFC 9101 10.5（alg が none の要求オブジェクトを断る）")]
        [Basis("OpenID Connect Core 1.0 3.1.3.7 の 6（ID トークンの署名を、ヘッダの alg で確かめなければならない）")]
        [Basis("OTR-REQ-RFC9068-4-4")]
        [Basis("OTR-REQ-JARM-2.4-5")]
        [Basis("OTR-REQ-RFC9101-10.5-1")]
        [Basis("OTR-REQ-OIDC-CORE-3.1.3.7-6")]
        public void AlgNone_Rejected()
        {
            JObject p = JwtRequirementTests.Payload();
            string none = JwtRequirementTests.Unsecured(p);
            Assert.That(JwtRequirementTests.VerifyAccessToken(this._op.Create(p.ToString(Formatting.None)), this._opPublic), Is.True, "対照");

            foreach (JWS jws in new JWS[] { this._opPublic, null })
            {
                string label = jws == null ? "（鍵を渡さない）" : "（鍵を渡す）";
                Assert.That(JwtRequirementTests.VerifyAccessToken(none, jws), Is.False, "AccessToken" + label);
                Assert.That(JwtRequirementTests.VerifyResponseObject(none, jws), Is.False, "ResponseObject" + label);
                Assert.That(JwtRequirementTests.VerifyIdToken(none, jws), Is.False, "IdToken" + label);
            }

            JObject ro = new JObject
            {
                { OAuth2AndOIDCConst.iss, Aud },
                { OAuth2AndOIDCConst.aud, Iss },
                { OAuth2AndOIDCConst.response_type, "code" },
                { OAuth2AndOIDCConst.client_id, Aud },
                { OAuth2AndOIDCConst.scope, "openid" },
            };
            string iss;
            Assert.That(RequestObject.Verify(this._op.Create(ro.ToString(Formatting.None)), Iss, out iss, this._opPublic), Is.True, "対照：要求オブジェクト");
            Assert.That(RequestObject.Verify(JwtRequirementTests.Unsecured(ro), Iss, out iss, this._opPublic), Is.False, "RequestObject");
        }

        #endregion
    }
}
