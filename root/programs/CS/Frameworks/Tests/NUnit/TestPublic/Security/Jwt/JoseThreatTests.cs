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
//* クラス名        ：JoseThreatTests
//* クラス日本語名  ：JOSE の脅威の一覧（Public/Security/ANALYSIS.threat.md）の隙間を埋める単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/14  玄人 幸道         新規作成（#756）
//*  2026/12/15  玄人 幸道         ヘッダ・ペイロードが UTF-8 として正しくない JWS・JwtReader のテストを足した（#820）
//**********************************************************************************

using System;
using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestPublic.Security.Jwt
{
    /// <summary>JOSE の脅威の一覧（Public/Security/ANALYSIS.threat.md）の隙間を埋める単体テスト</summary>
    /// <remarks>
    /// **脅威の一覧（Public/Security/ANALYSIS.threat.md の 1 節）で「無い」だった行**を、ここで測る（#756）。
    /// 根拠（[Basis]）には、原典の節と、一覧の行の ID（OTR-THR-…）を並べる。
    /// </remarks>
    [TestFixture]
    public class JoseThreatTests
    {
        /// <summary>
        /// 作る JWE は、平文を圧縮しない（ヘッダに zip が無い）。
        /// </summary>
        /// <param name="enc">enc</param>
        [TestCase("A256GCM")]
        [TestCase("A128CBC-HS256")]
        [Basis("RFC 8725 3.6（暗号化の前に圧縮しない）・2.4（圧縮した平文の長さから、中身が漏れる）")]
        [Basis("OTR-THR-RFC8725-2.4-1")]
        public void Jwe_Create_NoCompression(string enc)
        {
            JWE jwe = enc == "A256GCM"
                ? (JWE)new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng)
                : new JWE_Rsa15A128CbcHS256_Param(EnumASymmetricAlgorithm.RsaCng);

            JObject header = JObject.Parse(CustomEncode.ByteToString(
                CustomEncode.FromBase64UrlString(jwe.Create("{\"sub\":\"nunit\"}").Split('.')[0]), CustomEncode.UTF_8));

            Assert.That((string)header["enc"], Is.EqualTo(enc));
            Assert.That(header.ContainsKey("zip"), Is.False);
        }

        /// <summary>
        /// UTF-8 でない Unicode の符号化（UTF-16・UTF-32）で書いたヘッダの JWS は、署名が正しくても断る（false か例外）。
        /// 同じヘッダを UTF-8 で書けば通る（対照）。
        /// </summary>
        /// <param name="codePage">ヘッダの符号化（1200：UTF-16LE、1201：UTF-16BE、12000：UTF-32LE）</param>
        [TestCase(1200)]
        [TestCase(1201)]
        [TestCase(12000)]
        [Basis("RFC 8725 3.7（ヘッダと JWT のクレームは UTF-8 で読み、ほかの Unicode の符号化を認めない）・2.6（符号化の違いで、受け手の確かめをすり抜ける）")]
        [Basis("OTR-THR-RFC8725-2.6-1")]
        public void Jws_NonUtf8Header_Rejected(int codePage)
        {
            byte[] key = new byte[32];
            JWS verifier = new JWS_HS256(key);
            string headerJson = "{\"alg\":\"HS256\"}";

            Assert.That(verifier.Verify(SignHs256(Encoding.UTF8.GetBytes(headerJson), key)), Is.True, "UTF-8 のヘッダは通る");
            Assert.That(IsRejected(() => verifier.Verify(SignHs256(Encoding.GetEncoding(codePage).GetBytes(headerJson), key))), Is.True);
        }

        /// <summary>UTF-8 の é（0xC3 0xA9）と、その先頭のバイトを 0xC0 に替えた、UTF-8 として正しくないバイト列</summary>
        /// <param name="valid">正しい UTF-8 なら true</param>
        private static byte[] Accent(bool valid)
        {
            return valid ? new byte[] { 0xC3, 0xA9 } : new byte[] { 0xC0, 0xA9 };
        }

        /// <summary>前・真ん中のバイト列・後ろを連ねる</summary>
        private static byte[] Concat(string before, byte[] middle, string after)
        {
            byte[] b = Encoding.UTF8.GetBytes(before);
            byte[] a = Encoding.UTF8.GetBytes(after);
            byte[] all = new byte[b.Length + middle.Length + a.Length];
            Buffer.BlockCopy(b, 0, all, 0, b.Length);
            Buffer.BlockCopy(middle, 0, all, b.Length, middle.Length);
            Buffer.BlockCopy(a, 0, all, b.Length + middle.Length, a.Length);
            return all;
        }

        /// <summary>ヘッダ・本文のバイト列を、alg（HS256・RS256・ES256）で署名した JWS と、その検証器を作る</summary>
        /// <param name="alg">alg</param>
        /// <param name="headerBytes">ヘッダのバイト列</param>
        /// <param name="payloadBytes">本文のバイト列</param>
        /// <param name="verifier">検証器</param>
        /// <returns>JWS</returns>
        private static string SignBytes(string alg, byte[] headerBytes, byte[] payloadBytes, out JWS verifier)
        {
            string signingInput = CustomEncode.ToBase64UrlString(headerBytes) + "." + CustomEncode.ToBase64UrlString(payloadBytes);
            byte[] data = Encoding.ASCII.GetBytes(signingInput);
            byte[] signature;

            switch (alg)
            {
                case "HS256":
                    byte[] key = new byte[32];
                    using (HMACSHA256 hmac = new HMACSHA256(key))
                    {
                        signature = hmac.ComputeHash(data);
                    }
                    verifier = new JWS_HS256(key);
                    break;

                case "RS256":
                    using (RSA rsa = RSA.Create(2048))
                    {
                        signature = rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                        verifier = new JWS_RS256_Param(rsa.ExportParameters(false));
                    }
                    break;

                default: // ES256（IEEE P1363 の形の署名。RFC 7518 3.4）
                    using (ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256))
                    {
                        signature = ecdsa.SignData(data, HashAlgorithmName.SHA256);
                        verifier = new JWS_ES256_Param(ecdsa.ExportParameters(false), false);
                    }
                    break;
            }

            return signingInput + "." + CustomEncode.ToBase64UrlString(signature);
        }

        /// <summary>
        /// ヘッダが UTF-8 として正しくない（kid の値の é の先頭のバイトを 0xC0 に替えた）JWS は、署名が正しくても、
        /// 例外にせず false で断る（置き換え文字にして読まない）。typ を照合する口も同じ。
        /// 同じヘッダを正しい UTF-8 で書けば通る（対照）。
        /// </summary>
        /// <param name="alg">alg（JWS_HMACSHA・JWS_RSA の Verify）</param>
        [TestCase("HS256")]
        [TestCase("RS256")]
        [Basis("RFC 7515 5.2 の手順 3（ヘッダは、UTF-8 で表した、完全に有効な JSON のオブジェクトであることを確かめる）")]
        [Basis("RFC 8725 3.7（ヘッダは UTF-8 で読み、ほかの符号化を認めない）")]
        [Basis("OTR-REQ-RFC7515-5.2-3")]
        [Basis("OTR-THR-RFC8725-2.6-1")]
        [Basis("#820")]
        public void Jws_InvalidUtf8Header_Rejected(string alg)
        {
            JwsInvalidUtf8Header(alg);
        }

        /// <summary>Jws_InvalidUtf8Header_Rejected の ES256 版（JWS_ECDSA の Verify。ECDSA の部品は Windows で回す）</summary>
        [Test]
        [Platform("Win")]
        [Basis("RFC 7515 5.2 の手順 3（ヘッダは、UTF-8 で表した、完全に有効な JSON のオブジェクトであることを確かめる）")]
        [Basis("RFC 8725 3.7（ヘッダは UTF-8 で読み、ほかの符号化を認めない）")]
        [Basis("OTR-REQ-RFC7515-5.2-3")]
        [Basis("#820")]
        public void Jws_InvalidUtf8Header_Rejected_Es256()
        {
            JwsInvalidUtf8Header("ES256");
        }

        /// <summary>Jws_InvalidUtf8Header_Rejected の本体</summary>
        private static void JwsInvalidUtf8Header(string alg)
        {
            string before = "{\"alg\":\"" + alg + "\",\"typ\":\"JWT\",\"kid\":\"a";
            byte[] payload = Encoding.UTF8.GetBytes("{\"a\":1}");
            JWS verifier;

            string valid = SignBytes(alg, Concat(before, Accent(true), "\"}"), payload, out verifier);
            Assert.That(verifier.Verify(valid), Is.True, "対照（正しい UTF-8 の é）");
            Assert.That(verifier.Verify(valid, "JWT"), Is.True, "対照（typ を照合する口）");

            string jws = SignBytes(alg, Concat(before, Accent(false), "\"}"), payload, out verifier);
            bool result = true;
            Assert.DoesNotThrow(() => result = verifier.Verify(jws));
            Assert.That(result, Is.False);

            result = true;
            Assert.DoesNotThrow(() => result = verifier.Verify(jws, "JWT"), "typ を照合する口");
            Assert.That(result, Is.False, "typ を照合する口");
        }

        /// <summary>
        /// JwtReader は、UTF-8 として正しくないヘッダ・ペイロードを、読めないもの（null）として返す（例外にしない）。
        /// 正しい UTF-8（é）なら読める（対照）。
        /// </summary>
        [Test]
        [Basis("RFC 8725 3.7（ヘッダと JWT のクレームは UTF-8 で読み、ほかの符号化を認めない）")]
        [Basis("OTR-THR-RFC8725-2.6-1")]
        [Basis("#820")]
        public void JwtReader_InvalidUtf8_Null()
        {
            byte[] validHeader = Concat("{\"alg\":\"HS256\",\"kid\":\"a", Accent(true), "\"}");
            byte[] invalidHeader = Concat("{\"alg\":\"HS256\",\"kid\":\"a", Accent(false), "\"}");
            byte[] validPayload = Concat("{\"sub\":\"a", Accent(true), "\"}");
            byte[] invalidPayload = Concat("{\"sub\":\"a", Accent(false), "\"}");
            JWS verifier;

            string valid = SignBytes("HS256", validHeader, validPayload, out verifier);
            Assert.That(JwtReader.TryReadKid(valid), Is.EqualTo("a\u00e9"), "対照（ヘッダ）");
            Assert.That((string)JwtReader.TryReadPayload(valid)["sub"], Is.EqualTo("a\u00e9"), "対照（ペイロード）");

            string badHeader = SignBytes("HS256", invalidHeader, validPayload, out verifier);
            Assert.That(JwtReader.TryReadHeader(badHeader), Is.Null, "ヘッダ");
            Assert.That(JwtReader.TryReadKid(badHeader), Is.Null, "ヘッダの kid");
            Assert.That(JwtReader.TryReadAlg(badHeader), Is.Null, "ヘッダの alg");

            string badPayload = SignBytes("HS256", validHeader, invalidPayload, out verifier);
            Assert.That(JwtReader.TryReadPayload(badPayload), Is.Null, "ペイロード");
            Assert.That(JwtReader.TryReadKid(badPayload), Is.EqualTo("a\u00e9"), "ヘッダは読める");
        }

        /// <summary>ヘッダのバイト列と本文（{"a":1}）を、HS256 で署名する</summary>
        private static string SignHs256(byte[] headerBytes, byte[] key)
        {
            string signingInput = CustomEncode.ToBase64UrlString(headerBytes) + "." +
                CustomEncode.ToBase64UrlString(Encoding.UTF8.GetBytes("{\"a\":1}"));

            using (HMACSHA256 hmac = new HMACSHA256(key))
            {
                return signingInput + "." + CustomEncode.ToBase64UrlString(hmac.ComputeHash(Encoding.ASCII.GetBytes(signingInput)));
            }
        }

        /// <summary>断ったか（false か例外なら true）</summary>
        private static bool IsRejected(Func<bool> verify)
        {
            try
            {
                return !verify();
            }
            catch (Exception)
            {
                return true;
            }
        }
    }
}
