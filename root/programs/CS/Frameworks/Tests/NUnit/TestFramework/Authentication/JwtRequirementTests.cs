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
//*  2026/12/15  玄人 幸道         nbf を確かめるテスト（ID トークン・アクセス トークン・JARM の応答）を足した（#803）
//*  2026/12/21  玄人 幸道         bool を返す AccessToken.Verify を Obsolete にしたので、警告（CS0618）を抑えた（振る舞いは従来どおり確かめる。#851）
//*  2027/01/01  玄人 幸道         iss・aud の部分一致（前方・後方・部分の文字列）を断ることのテストを足した（#878）
//*  2027/01/01  玄人 幸道         入れ子のとても深い JSON のヘッダを例外にせず断ること・ペイロードを結果を返す AccessToken.Verify が Malformed で断ることのテストを足した（#878）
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

// bool を返す AccessToken.Verify（Obsolete。#851）の振る舞いも、従来どおり確かめる
#pragma warning disable CS0618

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

        /// <summary>
        /// iss・aud は完全に一致するときだけ受ける。期待する値の前の部分・後ろに足した値・一部分・空文字・空の配列（aud）は断る（ID トークン・アクセス トークン・JARM の応答）。#878
        /// </summary>
        [Test]
        [Basis("RFC 7519 7.3（文字列の比べ方は、符号位置で比べる）")]
        [Basis("OpenID Connect Core 1.0 3.1.3.7 の 2（Issuer Identifier は iss と完全に一致しなければならない）")]
        [Basis("OTR-REQ-OIDC-CORE-3.1.3.7-2")]
        [Basis("#878（GHSA-75c5-xw7c-p5pm：iss の部分一致を受ける。GHSA-w73w-5m7g-f7qc：空の配列の aud を受ける）")]
        public void IssAud_PartialMatch_Rejected()
        {
            foreach (string claim in new[] { OAuth2AndOIDCConst.iss, OAuth2AndOIDCConst.aud })
            {
                string expected = claim == OAuth2AndOIDCConst.iss ? Iss : Aud;
                List<JToken> values = new List<JToken>
                {
                    expected.Substring(0, expected.Length - 1), expected + "x", expected.Substring(1, expected.Length - 2), ""
                };
                if (claim == OAuth2AndOIDCConst.aud)
                {
                    // 空の配列（GHSA-w73w-5m7g-f7qc：空の配列の aud を、空文字として扱う）
                    values.Add(new JArray());
                }

                foreach (JToken value in values)
                {
                    JObject p = JwtRequirementTests.Payload();
                    p[claim] = value;
                    string jwt = this._op.Create(p.ToString(Formatting.None));

                    Assert.That(JwtRequirementTests.VerifyIdToken(jwt, this._opPublic), Is.False, "IdToken：" + claim + "=" + value.ToString(Formatting.None));
                    Assert.That(JwtRequirementTests.VerifyAccessToken(jwt, this._opPublic), Is.False, "AccessToken：" + claim + "=" + value.ToString(Formatting.None));
                    Assert.That(JwtRequirementTests.VerifyResponseObject(jwt, this._opPublic), Is.False, "ResponseObject：" + claim + "=" + value.ToString(Formatting.None));
                }
            }
        }

        /// <summary>
        /// 入れ子のとても深い JSON（10000 段の配列）をヘッダに持つ JWT は、署名を確かめる前に、例外にせず false で断る（ID トークン・アクセス トークン・JARM の応答・CmnJwtToken）。
        /// 正しく署名したペイロードに持つものは、結果を返す AccessToken.Verify が Malformed で断る。
        /// JSON の読み手（Newtonsoft.Json）が、既定の深さの上限（64）で読むのをやめる。#878
        /// </summary>
        [Test]
        [Observation("深さの上限は Newtonsoft.Json の既定（JsonReader.MaxDepth。13.0.1 から 64）が決める。部品の約束ではない")]
        [Basis("#878（GHSA-xwmg-2g98-w7v9・GHSA-vvm8-gf78-28g4・GHSA-8wjv-2p76-3863・GHSA-42vr-xj54-vc7v：深い入れ子の JSON で、読み手が落ちる）")]
        public void DeeplyNestedJson_Rejected()
        {
            string deep = new string('[', 10000) + new string(']', 10000);

            // ペイロード：正しく署名する
            JObject p = JwtRequirementTests.Payload();
            string payloadJson = p.ToString(Formatting.None).TrimEnd('}') + ",\"x\":" + deep + "}";
            string deepPayload = this._op.Create(payloadJson);

            // ヘッダ：署名の前に断る（署名は、もとの JWT のものを付ける）
            string[] parts = this._op.Create(p.ToString(Formatting.None)).Split('.');
            string deepHeader = CustomEncode.ToBase64UrlString(CustomEncode.StringToByte(
                "{\"alg\":\"RS256\",\"x\":" + deep + "}", CustomEncode.UTF_8)) + "." + parts[1] + "." + parts[2];

            // 署名を確かめる前に読むヘッダ：どの口も false（JSON の読み手が深さの上限で読むのをやめ、口がそれを false にする）
            Assert.That(JwtRequirementTests.VerifyIdToken(deepHeader, this._opPublic), Is.False, "IdToken");
            Assert.That(JwtRequirementTests.VerifyAccessToken(deepHeader, this._opPublic), Is.False, "AccessToken");
            Assert.That(JwtRequirementTests.VerifyResponseObject(deepHeader, this._opPublic), Is.False, "ResponseObject");
            string payload;
            Assert.That(CmnJwtToken.Verify(deepHeader, this._opPublic, null, out payload), Is.False, "CmnJwtToken");

            // 署名を確かめた後に読むペイロード：結果を返す AccessToken.Verify は Malformed
            Assert.That(AccessToken.Verify(deepPayload, this._opPublic, Iss, new[] { Aud }, null, null, false).Reason,
                Is.EqualTo(AccessTokenVerifyResult.Reasons.Malformed), "AccessToken（結果を返す版）");
        }

        /// <summary>
        /// nbf が在れば確かめる。ID トークン・アクセス トークン・JARM の応答の、それぞれで確かめる。
        /// 先の時刻（1 時間後）・読めない値（文字列・JSON の null）は断る。過去・いま・許容幅（CmnJwtToken.ClockSkewSeconds。既定 10 秒）の中は通す。
        /// 無ければ従来どおり通す（nbf は任意のクレーム）。許容幅を 0 にすると、3 秒後の nbf も断る。
        /// </summary>
        [Test]
        [Basis("RFC 7519 4.1.5（nbf より前の JWT は、受けてはならない。いまが nbf 以後であることを確かめる。時計のずれに小さな余裕を見てよい）")]
        [Basis("OTR-REQ-RFC7519-4.1.5-1")]
        [Basis("#803")]
        public void Nbf_Verified()
        {
            int original = CmnJwtToken.ClockSkewSeconds;
            try
            {
                CmnJwtToken.ClockSkewSeconds = CmnJwtToken.DefaultClockSkewSeconds;
                this.AssertNbfCases();

                // 許容幅を 0 にすると、3 秒後の nbf も断る（許容幅を、この 3 つの Verify も見ている。境界の値は JwtTokenTests.ClockSkew_NbfAndIat）
                CmnJwtToken.ClockSkewSeconds = 0;
                JObject p = JwtRequirementTests.Payload();
                p[OAuth2AndOIDCConst.nbf] = DateTimeOffset.Now.ToUnixTimeSeconds() + 3;
                string jwt = this._op.Create(p.ToString(Formatting.None));
                Assert.That(JwtRequirementTests.VerifyIdToken(jwt, this._opPublic), Is.False, "IdToken：許容幅 0 で 3 秒後");
                Assert.That(JwtRequirementTests.VerifyAccessToken(jwt, this._opPublic), Is.False, "AccessToken：許容幅 0 で 3 秒後");
                Assert.That(JwtRequirementTests.VerifyResponseObject(jwt, this._opPublic), Is.False, "ResponseObject：許容幅 0 で 3 秒後");
            }
            finally
            {
                CmnJwtToken.ClockSkewSeconds = original;
            }
        }

        /// <summary>Nbf_Verified の、許容幅が既定（10 秒）のときの場合分け</summary>
        private void AssertNbfCases()
        {
            long now = DateTimeOffset.Now.ToUnixTimeSeconds();

            Tuple<string, JToken, bool>[] cases = new[]
            {
                Tuple.Create("無い", (JToken)null, true),
                Tuple.Create("過去", (JToken)(now - 3600), true),
                Tuple.Create("いま", (JToken)now, true),
                Tuple.Create("許容幅の中（3 秒後）", (JToken)(now + 3), true),
                Tuple.Create("先の時刻（1 時間後）", (JToken)(now + 3600), false),
                Tuple.Create("読めない（文字列）", (JToken)"soon", false),
                Tuple.Create("読めない（JSON の null）", (JToken)JValue.CreateNull(), false),
            };

            foreach (Tuple<string, JToken, bool> c in cases)
            {
                JObject p = JwtRequirementTests.Payload();
                if (c.Item2 != null)
                {
                    p[OAuth2AndOIDCConst.nbf] = c.Item2;
                }
                string jwt = this._op.Create(p.ToString(Formatting.None));

                Assert.That(JwtRequirementTests.VerifyIdToken(jwt, this._opPublic), Is.EqualTo(c.Item3), "IdToken：" + c.Item1);
                Assert.That(JwtRequirementTests.VerifyAccessToken(jwt, this._opPublic), Is.EqualTo(c.Item3), "AccessToken：" + c.Item1);
                Assert.That(JwtRequirementTests.VerifyResponseObject(jwt, this._opPublic), Is.EqualTo(c.Item3), "ResponseObject：" + c.Item1);
            }
        }

        /// <summary>JARM の error の応答も、先の時刻の nbf なら断る（成功の応答と同じ経路。#644）。</summary>
        [Test]
        [Basis("RFC 7519 4.1.5（nbf より前の JWT は、受けてはならない）")]
        [Basis("#644（error の応答も、iss・aud・exp を確かめる経路を通る）")]
        [Basis("#803")]
        public void Nbf_JarmError_Rejected()
        {
            JObject p = JwtRequirementTests.Payload();
            p.Remove(OAuth2AndOIDCConst.sub);
            p["error"] = "access_denied";
            Assert.That(JwtRequirementTests.VerifyResponseObject(this._op.Create(p.ToString(Formatting.None)), this._opPublic), Is.True, "対照");

            p[OAuth2AndOIDCConst.nbf] = DateTimeOffset.Now.AddHours(1).ToUnixTimeSeconds();
            Assert.That(JwtRequirementTests.VerifyResponseObject(this._op.Create(p.ToString(Formatting.None)), this._opPublic), Is.False);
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
