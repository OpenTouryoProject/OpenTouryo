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
//* クラス名        ：JwtBcpBisTests
//* クラス日本語名  ：JWT の BCP の改訂（draft-ietf-oauth-rfc8725bis）で足された脅威の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2027/01/02  玄人 幸道         新規作成（#873）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestPublic.Security.Jwt
{
    /// <summary>JWT の BCP の改訂（draft-ietf-oauth-rfc8725bis）で足された脅威の単体テスト</summary>
    /// <remarks>
    /// 脅威の一覧（Public/Security/ANALYSIS.threat.md の 4 節）の行のうち、既存のテストで測れていなかった型を測る（#873）。
    /// 原典は draft-ietf-oauth-rfc8725bis-10（2026-08-21。RFC になる前の草案なので、節の番号が変わりうる）。
    /// </remarks>
    [TestFixture]
    public class JwtBcpBisTests
    {
        /// <summary>ペイロード</summary>
        private const string Payload = "{\"sub\":\"nunit\"}";

        /// <summary>HMAC の鍵（32 バイト）</summary>
        private static readonly byte[] HmacKey = Encoding.ASCII.GetBytes("0123456789abcdef0123456789abcdef");

        /// <summary>base64url</summary>
        private static string B64(string s)
        {
            return CustomEncode.ToBase64UrlString(Encoding.UTF8.GetBytes(s));
        }

        /// <summary>ヘッダを JSON のまま受け、HmacKey の HMAC-SHA256 で署名した JWS を作る（ヘッダの alg に関わらず）</summary>
        private static string SignHmac(string headerJson)
        {
            string input = B64(headerJson) + "." + B64(JwtBcpBisTests.Payload);
            using (HMACSHA256 hmac = new HMACSHA256(JwtBcpBisTests.HmacKey))
            {
                return input + "." + CustomEncode.ToBase64UrlString(hmac.ComputeHash(Encoding.ASCII.GetBytes(input)));
            }
        }

        /// <summary>例外にせず false を返すか</summary>
        private static bool IsFalseWithoutThrow(Func<bool> verify)
        {
            bool result = true;
            Assert.DoesNotThrow(() => result = verify());
            return !result;
        }

        /// <summary>none の大文字小文字を混ぜた綴り</summary>
        private static readonly string[] NoneVariants = { "none", "noNE", "None", "NONE", "nOnE" };

        /// <summary>
        /// alg を none の大文字小文字を混ぜた綴り（noNE など）にした JWS は、署名の無いものも、
        /// 検証器の鍵で署名したものも、どの検証器でも断る。受ける alg は、検証器ごとの 1 つの alg との完全一致（許可リスト）で決め、
        /// none を断る一覧（拒否リスト）で決めないため。JwsFactory.IsSupported も、どの綴りも扱う alg としない。
        /// </summary>
        [Test]
        [Basis("draft-ietf-oauth-rfc8725bis-10 2.11（alg を大文字小文字を区別せずに読み、noNE で none の拒否リストをすり抜ける）")]
        [Basis("draft-ietf-oauth-rfc8725bis-10 3.1（alg などの重要なパラメタは、拒否リストでなく許可リストで確かめる）")]
        [Basis("RFC 7515 4.1.1（alg は大文字小文字を区別する）")]
        [Basis("OTR-THR-RFC8725BIS-2.11-1")]
        public void AlgNoneCaseVariants_Rejected()
        {
            JWS[] verifiers =
            {
                new JWS_HS256(JwtBcpBisTests.HmacKey),
                new JWS_RS256_Param(),
                new JWS_ES256_Param()
            };

            // 対照：HS256 の綴りなら、同じ作り方の JWS が通る
            Assert.That(verifiers[0].Verify(JwtBcpBisTests.SignHmac("{\"alg\":\"HS256\"}")), Is.True, "対照（HS256）");
            Assert.That(verifiers[0].Verify(JwtBcpBisTests.SignHmac("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"), "JWT"), Is.True, "対照（HS256。typ を照合する版）");

            foreach (string alg in JwtBcpBisTests.NoneVariants)
            {
                string unsigned = B64("{\"alg\":\"" + alg + "\"}") + "." + B64(JwtBcpBisTests.Payload) + ".";
                string signed = JwtBcpBisTests.SignHmac("{\"alg\":\"" + alg + "\"}");
                // typ を照合する版は、typ が合わなければ alg を見る前に断るので、typ を入れて alg の照合まで届かせる
                string unsignedTyp = B64("{\"alg\":\"" + alg + "\",\"typ\":\"JWT\"}") + "." + B64(JwtBcpBisTests.Payload) + ".";
                string signedTyp = JwtBcpBisTests.SignHmac("{\"alg\":\"" + alg + "\",\"typ\":\"JWT\"}");

                Assert.That(JwsFactory.IsSupported(alg), Is.False, alg + "：扱う alg");
                foreach (JWS verifier in verifiers)
                {
                    string name = verifier.GetType().Name + "：" + alg;
                    Assert.That(IsFalseWithoutThrow(() => verifier.Verify(unsigned)), Is.True, name + "（署名なし）");
                    Assert.That(IsFalseWithoutThrow(() => verifier.Verify(signed)), Is.True, name + "（HMAC の署名）");
                    Assert.That(IsFalseWithoutThrow(() => verifier.Verify(unsignedTyp, "JWT")), Is.True, name + "（署名なし。typ を照合する版）");
                    Assert.That(IsFalseWithoutThrow(() => verifier.Verify(signedTyp, "JWT")), Is.True, name + "（HMAC の署名。typ を照合する版）");
                }
            }
        }

        /// <summary>
        /// 正しい JWT を、JSON の形・引用符・波括弧で包んだものを挙げる（Compact Serialization の文字でないものを含む）。
        /// 区切りの数は変えないもの（波括弧・引用符を前後に付けるだけ）を含めて、区切りで分けて読む実装が取り違える形にする。
        /// </summary>
        /// <param name="compact">正しい Compact Serialization</param>
        /// <param name="jsonSerialization">同じ値の、Flattened JSON Serialization</param>
        private static IEnumerable<Tuple<string, string>> Confused(string compact, string jsonSerialization)
        {
            yield return Tuple.Create(jsonSerialization, "Flattened JSON Serialization");
            yield return Tuple.Create("{\"a\":\"" + compact + "\"}", "JSON のオブジェクトの値に入れる（区切りの数は同じ）");
            yield return Tuple.Create("\"" + compact + "\"", "引用符で包む（区切りの数は同じ）");
            yield return Tuple.Create("{" + compact + "}", "波括弧で包む（区切りの数は同じ）");
            yield return Tuple.Create(compact + "\"", "後ろに引用符");
        }

        /// <summary>
        /// JWS：Compact Serialization の文字（英数字・-・_・.）でないもの、特に波括弧と引用符を含む入力は、
        /// 区切りの数が合っていても、Verify・Verify(jwt, typ) とも、例外にせず false。もとの JWS は通る。
        /// 部品は JSON Serialization を受けないので、JSON の形で確かめて区切りで読む、という食い違いが起きない。
        /// </summary>
        [Test]
        [Basis("draft-ietf-oauth-rfc8725bis-10 3.14（読むときに JWT が正しい形であることを確かめる。ほかの文字、特に波括弧と引用符を含むものは JWT でなく、断る）・2.13（形の取り違え）")]
        [Basis("RFC 7515 5.2 の手順 1・2（区切りで分け、各部は base64url）")]
        [Basis("OTR-THR-RFC8725BIS-2.13-1")]
        public void FormatConfusion_Jws_Rejected()
        {
            JWS jws = new JWS_HS256(JwtBcpBisTests.HmacKey);
            string compact = jws.Create(JwtBcpBisTests.Payload);
            string[] p = compact.Split('.');
            string json = "{\"protected\":\"" + p[0] + "\",\"payload\":\"" + p[1] + "\",\"signature\":\"" + p[2] + "\"}";

            Assert.That(jws.Verify(compact), Is.True, "対照（もとの JWS）");

            foreach (Tuple<string, string> c in JwtBcpBisTests.Confused(compact, json))
            {
                Assert.That(IsFalseWithoutThrow(() => jws.Verify(c.Item1)), Is.True, c.Item2);
                Assert.That(IsFalseWithoutThrow(() => jws.Verify(c.Item1, "JWT")), Is.True, c.Item2 + "（typ を照合する版）");
            }
        }

        /// <summary>
        /// JWE：同じく、Compact Serialization の文字でないもの（波括弧と引用符）を含む入力は、Decrypt で、例外にせず false と空の平文。
        /// もとの JWE は復号できる。
        /// </summary>
        [Test]
        [Basis("draft-ietf-oauth-rfc8725bis-10 3.14（読むときに JWT が正しい形であることを確かめる。ほかの文字、特に波括弧と引用符を含むものは JWT でなく、断る）・2.13（形の取り違え）")]
        [Basis("RFC 7516 5.2 の手順 1・2（区切りで分け、各部は base64url）")]
        [Basis("OTR-THR-RFC8725BIS-2.13-1")]
        public void FormatConfusion_Jwe_Rejected()
        {
            JWE jwe = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng);
            string compact = jwe.Create(JwtBcpBisTests.Payload);
            string[] p = compact.Split('.');
            string json = "{\"protected\":\"" + p[0] + "\",\"encrypted_key\":\"" + p[1] + "\",\"iv\":\"" + p[2] +
                "\",\"ciphertext\":\"" + p[3] + "\",\"tag\":\"" + p[4] + "\"}";
            string payload;

            Assert.That(jwe.Decrypt(compact, out payload), Is.True, "対照（もとの JWE）");
            Assert.That(payload, Is.EqualTo(JwtBcpBisTests.Payload));

            foreach (Tuple<string, string> c in JwtBcpBisTests.Confused(compact, json))
            {
                bool result = true;
                payload = "x";
                Assert.DoesNotThrow(() => result = jwe.Decrypt(c.Item1, out payload), c.Item2);
                Assert.That(result, Is.False, c.Item2);
                Assert.That(payload, Is.Empty, c.Item2);
            }
        }
    }
}
