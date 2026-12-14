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
