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
//* クラス名        ：StrictJsonTests
//* クラス日本語名  ：JSON の文法（RFC 8259）の確かめと、JWK・JWK Set・ヘッダの typ の読み込みの単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2027/01/02  玄人 幸道         新規作成（#890）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestPublic.Security.Jwt
{
    /// <summary>JSON の文法（RFC 8259）の確かめと、JWK・JWK Set・ヘッダの typ の読み込みの単体テスト</summary>
    /// <remarks>
    /// RFC 7515 10.12：JSON の文法に合わない入力は、丸ごと断らなければならない（MUST。RFC 7516 11・RFC 7519 11 も引く）。
    /// 部品が JSON を読む Newtonsoft.Json は、一重引用符・引用符の無い名前・末尾のカンマ・コメントを受ける（#890）。
    /// JWS の検証・JWE の復号のヘッダは、JwsRequirementTests・JweRequirementTests の HeaderNotJsonGrammar_Rejected が測る。
    /// </remarks>
    [TestFixture]
    public class StrictJsonTests
    {
        #region StrictJson.IsValid

        /// <summary>RFC 8259 の文法に合う JSON は、通る。</summary>
        /// <param name="json">JSON</param>
        [TestCase("{}")]
        [TestCase("[]")]
        [TestCase(" \t\r\n{\"alg\":\"RS256\"} \t\r\n")]
        [TestCase("{\"a\":[1,-0,0.5,-1.25e+10,3E-2,1e5,true,false,null,\"\",{}]}")]
        [TestCase("{\"a\":{\"b\":{\"c\":[[],[{}]]}}}")]
        [TestCase("{\"e\":\"\\\"\\\\\\/\\b\\f\\n\\r\\t\\u00e9\\uD83D\\uDE00\"}")]
        [TestCase("{\"alg\":\"HS256\",\"alg\":\"none\"}")]
        [TestCase("\"RS256\"")]
        [TestCase("123")]
        [TestCase("null")]
        [TestCase("{\"日本語\":\"値\"}")]
        [Basis("RFC 8259 2（JSON-text = ws value ws。空白は空白・タブ・LF・CR）")]
        [Basis("RFC 8259 3〜7（値・オブジェクト・配列・数・文字列の文法。重なる名前は文法に合う：4 は SHOULD）")]
        public void IsValid_Rfc8259Grammar_True(string json)
        {
            Assert.That(StrictJson.IsValid(json), Is.True);
        }

        /// <summary>
        /// RFC 8259 の文法に合わない入力は、通らない。
        /// 先頭の 4 つは Newtonsoft.Json が受ける形（#890 で確かめた）。
        /// </summary>
        /// <param name="json">JSON でない文字列</param>
        [TestCase("{'alg':'RS256'}", Description = "一重引用符")]
        [TestCase("{alg:\"RS256\"}", Description = "引用符の無い名前")]
        [TestCase("{\"alg\":\"RS256\",}", Description = "オブジェクトの末尾のカンマ")]
        [TestCase("{\"alg\":\"RS256\"/*c*/}", Description = "ブロックのコメント")]
        [TestCase("{\"alg\":\"RS256\"}//c", Description = "行のコメント")]
        [TestCase("[1,2,]", Description = "配列の末尾のカンマ")]
        [TestCase("[1,,2]", Description = "配列の空の要素")]
        [TestCase("{\"alg\":\"RS256\"} x", Description = "後ろに余分な文字")]
        [TestCase("{\"a\":1}{\"b\":2}", Description = "値が 2 つ")]
        [TestCase("\uFEFF{\"alg\":\"RS256\"}", Description = "BOM（RFC 8259 8.1）")]
        [TestCase("\u00A0{}", Description = "JSON の空白でない空白")]
        [TestCase("{\"a\":NaN}", Description = "NaN")]
        [TestCase("{\"a\":Infinity}", Description = "Infinity")]
        [TestCase("{\"a\":undefined}", Description = "undefined")]
        [TestCase("{\"a\":True}", Description = "大文字の True")]
        [TestCase("{\"a\":nul}", Description = "途中で切れたリテラル")]
        [TestCase("{\"a\":01}", Description = "先頭の 0")]
        [TestCase("{\"a\":+1}", Description = "正の符号")]
        [TestCase("{\"a\":.5}", Description = "整数の部分が無い")]
        [TestCase("{\"a\":1.}", Description = "小数の部分が無い")]
        [TestCase("{\"a\":1e}", Description = "指数の部分が無い")]
        [TestCase("{\"a\":0x1F}", Description = "16 進")]
        [TestCase("{\"a\":-}", Description = "符号だけ")]
        [TestCase("{\"a\":\"\t\"}", Description = "文字列の中の制御文字")]
        [TestCase("{\"a\":\"\\x41\"}", Description = "知らないエスケープ")]
        [TestCase("{\"a\":\"\\u12\"}", Description = "短い \\u")]
        [TestCase("{\"a\":\"abc}", Description = "閉じていない文字列")]
        [TestCase("{\"a\":1", Description = "閉じていないオブジェクト")]
        [TestCase("{\"a\":[1}", Description = "閉じ方の違い")]
        [TestCase("{\"a\" 1}", Description = "名前の区切りが無い")]
        [TestCase("{\"a\":1 \"b\":2}", Description = "メンバの区切りが無い")]
        [TestCase("{1:2}", Description = "名前が文字列でない")]
        [TestCase("}", Description = "閉じるだけ")]
        [TestCase("", Description = "空")]
        [TestCase(" \r\n", Description = "空白だけ")]
        [Basis("RFC 7515 10.12（JSON の文法に合わない入力は、丸ごと断らなければならない）")]
        [Basis("RFC 8259 2〜8（JSON の文法。8.1：BOM を付けてはならない）")]
        [Basis("OTR-THR-RFC7515-10.12-2")]
        public void IsValid_NotRfc8259Grammar_False(string json)
        {
            Assert.That(StrictJson.IsValid(json), Is.False);
        }

        /// <summary>null は通らない。</summary>
        [Test]
        [Observation("null を false にすることは、StrictJson.IsValid の remarks に書いた約束（仕様は null を決めない）")]
        public void IsValid_Null_False()
        {
            Assert.That(StrictJson.IsValid(null), Is.False);
        }

        /// <summary>深い入れ子でも、スタックをあふれさせずに確かめる（再帰を使わない）。</summary>
        [Test]
        [Observation("入れ子の深さの上限は RFC 8259 9 が実装に任せる。確かめは深さによらず終わる（StrictJson の remarks の約束）")]
        public void IsValid_DeepNesting_NoStackOverflow()
        {
            int depth = 200000;
            string deep = new string('[', depth) + new string(']', depth);
            Assert.That(StrictJson.IsValid(deep), Is.True);
            Assert.That(StrictJson.IsValid(new string('[', depth) + new string(']', depth - 1)), Is.False, "閉じ忘れ");

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < depth; i++)
            {
                sb.Append("{\"a\":");
            }
            sb.Append("1");
            sb.Append('}', depth);
            Assert.That(StrictJson.IsValid(sb.ToString()), Is.True, "オブジェクトの入れ子");
        }

        #endregion

        #region JWK・JWK Set

        /// <summary>正しい JSON の JWK を、Newtonsoft.Json が受ける寛容な形に変える</summary>
        /// <param name="json">正しい JSON のオブジェクト（"kty" を含み、'}' で終わる）</param>
        /// <returns>（形の名前、寛容な形）の並び</returns>
        private static IEnumerable<Tuple<string, string>> LenientForms(string json)
        {
            json = json.Trim();
            Assert.That(json.EndsWith("}"), Is.True);
            Assert.That(json.Contains("\"kty\""), Is.True);

            yield return Tuple.Create("一重引用符", json.Replace("\"kty\"", "'kty'"));
            yield return Tuple.Create("引用符の無い名前", json.Replace("\"kty\"", "kty"));
            yield return Tuple.Create("末尾のカンマ", json.Substring(0, json.Length - 1) + ",}");
            yield return Tuple.Create("コメント", json.Substring(0, json.Length - 1) + "/*c*/}");
        }

        /// <summary>寛容な形の JWK は JsonReaderException で断り、元の JWK は読める</summary>
        /// <param name="jwk">正しい JSON の JWK</param>
        /// <param name="read">JWK を読む口</param>
        private static void AssertLenientJwkRejected(string jwk, Action<string> read)
        {
            Assert.That(StrictJson.IsValid(jwk), Is.True, "元の JWK は JSON");
            Assert.DoesNotThrow(() => read(jwk), "元の JWK は読める");

            foreach (Tuple<string, string> form in LenientForms(jwk))
            {
                Assert.Throws<JsonReaderException>(() => read(form.Item2), form.Item1);
            }
        }

        /// <summary>HMAC の鍵の JWK（JWS_HS256 のコンストラクタ・Init）</summary>
        [Test]
        [Basis("RFC 7515 10.12（JSON の文法に合わない入力は、丸ごと断らなければならない）")]
        [Basis("OTR-THR-RFC7515-10.12-2")]
        public void Jwk_Hmac_LenientRejected()
        {
            string jwk = "{\"kty\":\"oct\",\"k\":\"" + CustomEncode.ToBase64UrlString(new byte[32]) + "\"}";
            AssertLenientJwkRejected(jwk, s => new JWS_HS256(s));
        }

        /// <summary>RSA の公開鍵・秘密鍵の JWK（RsaPublicKeyConverter・RsaPrivateKeyConverter の JwkToParam(string)）</summary>
        [Test]
        [Basis("RFC 7515 10.12（JSON の文法に合わない入力は、丸ごと断らなければならない）")]
        [Basis("OTR-THR-RFC7515-10.12-2")]
        public void Jwk_Rsa_LenientRejected()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                AssertLenientJwkRejected(
                    new RsaPublicKeyConverter().ParamToJwk(rsa.ExportParameters(false)),
                    s => new RsaPublicKeyConverter().JwkToParam(s));
                AssertLenientJwkRejected(
                    new RsaPrivateKeyConverter().ParamToJwk(rsa.ExportParameters(true)),
                    s => new RsaPrivateKeyConverter().JwkToParam(s));
            }
        }

        /// <summary>
        /// EC の公開鍵・秘密鍵の JWK（EccPublicKeyConverter・EccPrivateKeyConverter の JwkToParam(string)。
        /// 秘密鍵の口は JwkOperator.ToStringMembers を通る）
        /// </summary>
        [Test]
        [Basis("RFC 7515 10.12（JSON の文法に合わない入力は、丸ごと断らなければならない）")]
        [Basis("OTR-THR-RFC7515-10.12-2")]
        public void Jwk_Ec_LenientRejected()
        {
            JWS_ES256_Param es = new JWS_ES256_Param();
            AssertLenientJwkRejected(
                new EccPublicKeyConverter().ParamToJwk(es.ECDsaPublicParameters),
                s => new EccPublicKeyConverter().JwkToParam(s));
            AssertLenientJwkRejected(
                new EccPrivateKeyConverter().ParamToJwk(es.ECDsaPrivateParameters),
                s => new EccPrivateKeyConverter().JwkToParam(s));
        }

        /// <summary>JWK Set（JwkSet.ParseJwkSet）</summary>
        [Test]
        [Basis("RFC 7515 10.12（JSON の文法に合わない入力は、丸ごと断らなければならない）")]
        [Basis("OTR-THR-RFC7515-10.12-2")]
        public void JwkSet_LenientRejected()
        {
            string jwk = "{\"kty\":\"oct\",\"k\":\"" + CustomEncode.ToBase64UrlString(new byte[32]) + "\"}";
            string jwkSet = "{\"keys\":[" + jwk + "]}";
            Assert.That(JwkSet.ParseJwkSet(jwkSet).keys.Count, Is.EqualTo(1), "元の JWK Set は読める");

            Assert.Throws<JsonReaderException>(() => JwkSet.ParseJwkSet("{'keys':[" + jwk + "]}"), "一重引用符");
            Assert.Throws<JsonReaderException>(() => JwkSet.ParseJwkSet("{keys:[" + jwk + "]}"), "引用符の無い名前");
            Assert.Throws<JsonReaderException>(() => JwkSet.ParseJwkSet("{\"keys\":[" + jwk + ",]}"), "配列の末尾のカンマ");
            Assert.Throws<JsonReaderException>(() => JwkSet.ParseJwkSet("{\"keys\":[" + jwk + "]/*c*/}"), "コメント");
            Assert.Throws<JsonReaderException>(() => JwkSet.ParseJwkSet("{\"keys\":[" + jwk.Replace("\"kty\"", "'kty'") + "]}"), "中の JWK の一重引用符");
        }

        /// <summary>空の JWK Set の文字列は、以前と同じく Newtonsoft.Json の扱いのまま（確かめずに通す）。</summary>
        [Test]
        [Observation("空の文字列で null を返すのは、Newtonsoft.Json の JsonConvert.DeserializeObject の振る舞い（StrictJson.ThrowIfInvalid の remarks の約束で変えない）")]
        public void JwkSet_Empty_Unchanged()
        {
            Assert.That(JwkSet.ParseJwkSet(""), Is.Null);
        }

        #endregion

        #region JwtReader

        /// <summary>JwtReader は、ヘッダ・ペイロードが JSON の文法に合わなければ null（例外にしない）。正しい JSON なら読む（対照）。</summary>
        /// <param name="json">ヘッダ・ペイロードに入れる JSON の文字列</param>
        /// <param name="readable">読めるなら true</param>
        [TestCase("{\"alg\":\"ES256\",\"kid\":\"k1\"}", true)]
        [TestCase("{'alg':'ES256','kid':'k1'}", false)]
        [TestCase("{alg:\"ES256\",kid:\"k1\"}", false)]
        [TestCase("{\"alg\":\"ES256\",\"kid\":\"k1\",}", false)]
        [TestCase("{\"alg\":\"ES256\",\"kid\":\"k1\"/*c*/}", false)]
        [Basis("RFC 7515 10.12（JSON の文法に合わない入力は、丸ごと断らなければならない）")]
        [Basis("RFC 7519 7.2 の 10（クレームは、完全に有効な JSON のオブジェクトである）")]
        [Basis("OTR-THR-RFC7515-10.12-2")]
        public void JwtReader_NotJsonGrammar_Null(string json, bool readable)
        {
            string segment = CustomEncode.ToBase64UrlString(CustomEncode.StringToByte(json, CustomEncode.UTF_8));
            string valid = CustomEncode.ToBase64UrlString(CustomEncode.StringToByte("{\"alg\":\"ES256\"}", CustomEncode.UTF_8));
            string sig = CustomEncode.ToBase64UrlString(new byte[64]);

            string headerCase = segment + "." + valid + "." + sig;
            Assert.That(JwtReader.TryReadHeader(headerCase) != null, Is.EqualTo(readable), "ヘッダ");
            Assert.That(JwtReader.TryReadAlg(headerCase) != null, Is.EqualTo(readable), "alg");
            Assert.That(JwtReader.TryReadKid(headerCase) != null, Is.EqualTo(readable), "kid");

            string payloadCase = valid + "." + segment + "." + sig;
            Assert.That(JwtReader.TryReadPayload(payloadCase) != null, Is.EqualTo(readable), "ペイロード");
        }

        #endregion

        #region JWS.HasTyp

        /// <summary>ヘッダが JSON の文法に合わなければ、HasTyp は false（例外にしない）。</summary>
        /// <param name="headerJson">ヘッダ（JSON の文字列そのまま）</param>
        /// <param name="expected">期待する結果</param>
        [TestCase("{\"typ\":\"at+jwt\",\"alg\":\"HS256\"}", true)]
        [TestCase("{'typ':'at+jwt','alg':'HS256'}", false)]
        [TestCase("{typ:\"at+jwt\",alg:\"HS256\"}", false)]
        [TestCase("{\"typ\":\"at+jwt\",\"alg\":\"HS256\",}", false)]
        [TestCase("{\"typ\":\"at+jwt\",\"alg\":\"HS256\"/*c*/}", false)]
        [Basis("RFC 7515 10.12（JSON の文法に合わない入力は、丸ごと断らなければならない）")]
        [Basis("OTR-THR-RFC7515-10.12-2")]
        public void HasTyp_LenientHeader_False(string headerJson, bool expected)
        {
            string jws = CustomEncode.ToBase64UrlString(CustomEncode.StringToByte(headerJson, CustomEncode.UTF_8))
                + "." + CustomEncode.ToBase64UrlString(CustomEncode.StringToByte("{}", CustomEncode.UTF_8))
                + "." + CustomEncode.ToBase64UrlString(new byte[32]);
            Assert.That(JWS.HasTyp(jws, "at+jwt"), Is.EqualTo(expected));
        }

        #endregion
    }
}
