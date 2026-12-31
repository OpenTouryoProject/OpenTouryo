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
//* クラス名        ：JwsCompactSerializationTests
//* クラス日本語名  ：JWS の検証が、Compact Serialization の形でない JWS を断ることの単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/15  玄人 幸道         新規作成（#814）
//*  2026/12/31  玄人 幸道         base64url の非正規な書き方（使われないビットが 0 でない）を断るテスト（Jws_NonCanonicalBase64Url_False）を追加（#886）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestPublic.Security.Jwt
{
    /// <summary>JWS の検証が、Compact Serialization の形でない JWS を断ることの単体テスト（#814）</summary>
    /// <remarks>
    /// 形の壊れた JWS は、例外でなく false で断る（施主の判断。#814）。
    /// ヘッダ・本文の部分は署名の入力なので、正しい署名を付け直さないと形の確かめに届かない。
    /// そのため、署名の部分と、区切り・足した部分を中心に崩す。
    /// </remarks>
    [TestFixture]
    public class JwsCompactSerializationTests
    {
        /// <summary>ペイロード</summary>
        private const string Payload = "{\"sub\":\"nunit\"}";

        /// <summary>HMAC の鍵（32 バイト）</summary>
        private static readonly byte[] HmacKey = CustomEncode.StringToByte("0123456789abcdef0123456789abcdef", CustomEncode.UTF_8);

        /// <summary>base64url（UTF-8）</summary>
        private static string B64(string s)
        {
            return CustomEncode.ToBase64UrlString(CustomEncode.StringToByte(s, CustomEncode.UTF_8));
        }

        /// <summary>方式</summary>
        public static IEnumerable<TestCaseData> Algs()
        {
            yield return new TestCaseData("HS256").SetName("Jws_Malformed_HS256");
            yield return new TestCaseData("RS256").SetName("Jws_Malformed_RS256");
            yield return new TestCaseData("PS256").SetName("Jws_Malformed_PS256");
            yield return new TestCaseData("ES256").SetName("Jws_Malformed_ES256");
        }

        /// <summary>任意のヘッダ（JSON の文字列そのまま）で JWS を作る関数と、その検証器</summary>
        /// <param name="alg">HS256・RS256・PS256・ES256</param>
        private static Tuple<Func<string, string>, JWS> SignerAndVerifier(string alg)
        {
            Func<string, byte[]> input = h => CustomEncode.StringToByte(B64(h) + "." + B64(Payload), CustomEncode.UTF_8);
            Func<string, byte[], string> jws = (h, sig) => B64(h) + "." + B64(Payload) + "." + CustomEncode.ToBase64UrlString(sig);

            switch (alg)
            {
                case "HS256":
                    return Tuple.Create<Func<string, string>, JWS>(
                        h => { using (HMACSHA256 mac = new HMACSHA256(HmacKey)) { return jws(h, mac.ComputeHash(input(h))); } },
                        new JWS_HS256(HmacKey));

                case "RS256":
                case "PS256":
                    RSA rsa = RSA.Create(2048);
                    RSASignaturePadding padding = alg == "RS256" ? RSASignaturePadding.Pkcs1 : RSASignaturePadding.Pss;
                    JWS verifier = alg == "RS256"
                        ? (JWS)new JWS_RS256_Param(rsa.ExportParameters(false))
                        : new JWS_PS256_Param(rsa.ExportParameters(false));
                    return Tuple.Create<Func<string, string>, JWS>(
                        h => jws(h, rsa.SignData(input(h), HashAlgorithmName.SHA256, padding)), verifier);

                default:
                    JWS_ES256_Param es = new JWS_ES256_Param();
                    ECDsa ecdsa = ECDsa.Create(es.ECDsaPrivateParameters);
                    return Tuple.Create<Func<string, string>, JWS>(
                        h => jws(h, ecdsa.SignData(input(h), HashAlgorithmName.SHA256)),
                        new JWS_ES256_Param(es.ECDsaPublicParameters, false));
            }
        }

        /// <summary>正しい JWS から、形を崩した JWS を作る（説明と組）</summary>
        /// <param name="jws">正しい JWS</param>
        private static IEnumerable<Tuple<string, string>> Malformed(string jws)
        {
            string[] p = jws.Split('.');
            string sig = p[2];
            // 署名の部分の長さは、方式によって 4 で割った余りが違う（HS256・ES256 は 43・86 文字、RS256・PS256 は 342 文字）
            string b64Sig = sig.Replace('-', '+').Replace('_', '/');

            yield return Tuple.Create(jws + ".extra", "区切りが 3 つ（4 つ目の部分を足した）");
            yield return Tuple.Create(jws + ".", "区切りが 3 つ（空の 4 つ目）");
            yield return Tuple.Create(p[0] + "." + p[1], "区切りが 1 つ（署名の部分が無い）");
            yield return Tuple.Create(p[0], "区切りが無い");
            yield return Tuple.Create(jws + "=", "署名の後ろに =");
            yield return Tuple.Create(jws + "==", "署名の後ろに ==");
            if (b64Sig != sig)
            {
                yield return Tuple.Create(p[0] + "." + p[1] + "." + b64Sig, "署名の -・_ を +・/ に");
            }
            for (int n = 1; n <= 4; n++)
            {
                string sp = new string(' ', n);
                yield return Tuple.Create(jws + sp, "署名の後ろに空白 " + n + " つ");
                yield return Tuple.Create(p[0] + "." + p[1] + "." + sig.Substring(0, 8) + sp + sig.Substring(8), "署名の途中に空白 " + n + " つ");
            }
            yield return Tuple.Create(p[0] + "." + p[1] + "." + sig.Substring(0, 8) + "\r\n" + sig.Substring(8), "署名の途中に改行");
            yield return Tuple.Create(" " + jws, "先頭に空白");
            yield return Tuple.Create("." + p[1] + "." + p[2], "ヘッダの部分が空");
            yield return Tuple.Create(p[0] + "." + p[1] + ".A", "署名の部分の長さを 4 で割って 1 余る");
            yield return Tuple.Create(jws + "\n", "後ろに改行");
            yield return Tuple.Create(p[0] + "." + p[1] + ".+" + sig.Substring(1), "署名の先頭を +（base64 の文字）に");
            yield return Tuple.Create(p[0] + "." + p[1] + "./" + sig.Substring(1), "署名の先頭を /（base64 の文字）に");
            yield return Tuple.Create(p[0] + "=." + p[1] + "." + sig, "ヘッダの後ろに =");
            yield return Tuple.Create(p[0] + "." + p[1].Substring(0, 4) + " " + p[1].Substring(4) + "." + sig, "本文の途中に空白");
            yield return Tuple.Create(p[0] + "." + p[1] + "A" + new string('A', (4 - p[1].Length % 4) % 4) + "." + sig, "本文の部分の長さを 4 で割って 1 余る");
            yield return Tuple.Create(p[0] + ".." + sig, "本文の部分が空（形は正しく、署名が合わないので断る）");
        }

        /// <summary>
        /// Compact Serialization の形でない JWS は、Verify・Verify(jwt, typ) とも、例外でなく false。正しい JWS は通る。
        /// </summary>
        /// <param name="alg">alg</param>
        [TestCaseSource(nameof(Algs))]
        [Basis("RFC 7515 5.2（手順 1：ちょうど 2 つの区切り。手順 2・6・7：base64url は改行・空白・ほかの文字を含まない）")]
        [Basis("RFC 7515 2（base64url は末尾の = を除く）")]
        [Basis("OTR-REQ-RFC7515-5.2-1")]
        [Basis("OTR-REQ-RFC7515-5.2-2")]
        [Basis("#814")]
        public void Jws_Malformed_False(string alg)
        {
            Tuple<Func<string, string>, JWS> sv = SignerAndVerifier(alg);
            string jws = sv.Item1("{\"alg\":\"" + alg + "\",\"typ\":\"JWT\"}");

            Assert.That(sv.Item2.Verify(jws), Is.True, "正しい JWS");
            Assert.That(sv.Item2.Verify(jws, "JWT"), Is.True, "正しい JWS（typ を照合する版）");

            foreach (Tuple<string, string> m in Malformed(jws))
            {
                bool result = true, typResult = true;
                Assert.DoesNotThrow(() => result = sv.Item2.Verify(m.Item1), m.Item2);
                Assert.DoesNotThrow(() => typResult = sv.Item2.Verify(m.Item1, "JWT"), m.Item2 + "（typ を照合する版）");
                Assert.That(result, Is.False, m.Item2);
                Assert.That(typResult, Is.False, m.Item2 + "（typ を照合する版）");
            }
        }

        /// <summary>本文が空の JWS（空のオクテット列の base64url は空文字列）は、形として受け、署名が正しければ通る。</summary>
        [Test]
        [Basis("RFC 7515 2（空のオクテット列の base64url は空文字列）・5.2（手順 1）")]
        [Basis("#814")]
        public void Jws_EmptyPayload_True()
        {
            string input = B64("{\"alg\":\"HS256\"}") + ".";
            string jws;
            using (HMACSHA256 mac = new HMACSHA256(HmacKey))
            {
                jws = input + "." + CustomEncode.ToBase64UrlString(mac.ComputeHash(CustomEncode.StringToByte(input, CustomEncode.UTF_8)));
            }

            Assert.That(new JWS_HS256(HmacKey).Verify(jws), Is.True);
        }

        /// <summary>null・空の文字列は、例外でなく false。</summary>
        [Test]
        [Basis("RFC 7515 5.2（手順 1）")]
        [Basis("#814")]
        public void Jws_NullOrEmpty_False()
        {
            JWS verifier = new JWS_HS256(HmacKey);
            Assert.That(verifier.Verify(null), Is.False);
            Assert.That(verifier.Verify(""), Is.False);
            Assert.That(verifier.Verify(null, "JWT"), Is.False);
            Assert.That(verifier.Verify("", "JWT"), Is.False);
        }

        /// <summary>
        /// 部分の最後の文字の、使われないビットが 0 でない JWS（非正規な書き方。同じバイト列に読める）は、Verify・Verify(jwt, typ) とも false。
        /// ヘッダ・本文・署名のうち、長さを 4 で割って割り切れない部分ごとに作る。#886
        /// </summary>
        /// <param name="alg">alg</param>
        [TestCase("HS256")]
        [TestCase("RS256")]
        [TestCase("PS256")]
        [TestCase("ES256")]
        [Basis("RFC 4648 3.5（使われないビットが 0 でない符号化を、デコーダは断ってよい）")]
        [Basis("RFC 7515 2（base64url は RFC 4648 5）")]
        [Basis("Wycheproof：json_web_signature_test の tcId 367・370・375（invalidBase64Padding など。invalid）")]
        [Basis("#886")]
        public void Jws_NonCanonicalBase64Url_False(string alg)
        {
            Tuple<Func<string, string>, JWS> sv = SignerAndVerifier(alg);
            // 本文の長さを、4 で割って割り切れないようにする
            string jws = sv.Item1("{\"alg\":\"" + alg + "\",\"typ\":\"JWT\",\"x\":\"a\"}");
            Assert.That(sv.Item2.Verify(jws), Is.True, "正しい JWS");

            string[] p = jws.Split('.');
            int tested = 0;
            for (int i = 0; i < p.Length; i++)
            {
                string nc = NonCanonicalBase64Url.Of(p[i]);
                if (nc == null)
                {
                    continue;
                }

                Assert.That(CustomEncode.FromBase64UrlString(nc), Is.EqualTo(CustomEncode.FromBase64UrlString(p[i])), "同じバイト列に読める（" + i + "）");

                string[] q = (string[])p.Clone();
                q[i] = nc;
                string m = string.Join(".", q);
                Assert.That(sv.Item2.Verify(m), Is.False, "部分 " + i);
                Assert.That(sv.Item2.Verify(m, "JWT"), Is.False, "部分 " + i + "（typ を照合する版）");
                tested++;
            }

            Assert.That(tested, Is.GreaterThan(0), "非正規な書き方を作れる部分が在る");
        }
    }

    /// <summary>base64url の非正規な書き方を作る（#886）</summary>
    internal static class NonCanonicalBase64Url
    {
        /// <summary>base64url の文字</summary>
        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

        /// <summary>最後の文字の、使われないビットの最下位を 1 にした書き方（同じバイト列に読める）</summary>
        /// <param name="part">正規な base64url の部分</param>
        /// <returns>非正規な書き方。長さを 4 で割って割り切れる（使われないビットが無い）・空なら null</returns>
        public static string Of(string part)
        {
            if (string.IsNullOrEmpty(part) || part.Length % 4 == 0)
            {
                return null;
            }

            int value = Alphabet.IndexOf(part[part.Length - 1]);
            return part.Substring(0, part.Length - 1) + Alphabet[value | 1];
        }
    }
}
