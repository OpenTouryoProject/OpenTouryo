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
//* クラス名        ：JoseCritTests
//* クラス日本語名  ：JWS・JWE の検証が、ヘッダの crit を処理できなければ断ることの単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/15  玄人 幸道         新規作成（#813）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Aead;
using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestPublic.Security.Jwt
{
    /// <summary>JWS・JWE の検証が、ヘッダの crit を処理できなければ断ることの単体テスト（#813）</summary>
    /// <remarks>
    /// 部品が理解する拡張は無いので、crit が在れば、値の形に関わらず検証は false になる。
    /// crit の無いヘッダは、従来どおり通る（仕様に無いヘッダの無視は JwsRequirementTests・JweRequirementTests）。
    /// </remarks>
    [TestFixture]
    public class JoseCritTests
    {
        /// <summary>ペイロード</summary>
        private const string Payload = "{\"sub\":\"nunit\"}";

        /// <summary>HMAC の鍵（32 バイト）</summary>
        private static readonly byte[] HmacKey = CustomEncode.StringToByte("0123456789abcdef0123456789abcdef", CustomEncode.UTF_8);

        /// <summary>crit の形（ヘッダの alg の後ろに足す JSON の断片）</summary>
        /// <remarks>
        /// Issue の表の 3 例（知らない名前・b64・配列でない値）と、空の配列・定義済みの名前・ヘッダに無い名前・null。
        /// 理解する拡張は無いので、名前を挙げた形はどれも「理解しない名前」で断る（定義済みの名前・ヘッダに無い名前を
        /// 見分ける分岐は、JWS.HasUnderstoodCritOrNone に理解する名前を足したときに初めて通る。そのときテストを分ける）。
        /// </remarks>
        private static readonly string[] CritFragments = new string[]
        {
            ",\"crit\":[\"zzz\"],\"zzz\":1",
            ",\"b64\":false,\"crit\":[\"b64\"]",
            ",\"crit\":\"zzz\",\"zzz\":1",
            ",\"crit\":[]",
            ",\"crit\":[\"alg\"]",
            ",\"crit\":[\"zzz\"]",
            ",\"crit\":null",
        };

        /// <summary>base64url（UTF-8）</summary>
        private static string B64(string s)
        {
            return CustomEncode.ToBase64UrlString(CustomEncode.StringToByte(s, CustomEncode.UTF_8));
        }

        /// <summary>方式ごとに、任意のヘッダで署名する関数と、その検証器</summary>
        public static IEnumerable<TestCaseData> Signers()
        {
            yield return new TestCaseData("HS256").SetName("Jws_Crit_HS256");
            yield return new TestCaseData("RS256").SetName("Jws_Crit_RS256");
            yield return new TestCaseData("PS256").SetName("Jws_Crit_PS256");
            yield return new TestCaseData("ES256").SetName("Jws_Crit_ES256");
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

        /// <summary>
        /// JWS：正しく署名しても、ヘッダに crit が在れば Verify は false（Verify(jwt, typ) も）。crit が無ければ通る。
        /// </summary>
        /// <param name="alg">alg</param>
        [TestCaseSource(nameof(Signers))]
        [Basis("RFC 7515 4.1.11（crit に挙がった拡張を理解して処理できなければ、JWS は無効。crit は空でない配列で、この仕様の名前を挙げない）")]
        [Basis("RFC 7515 5.2（検証の手順 5：crit を含め、ヘッダのパラメタをすべて理解して処理できること）")]
        [Basis("OTR-REQ-RFC7515-4.1.11-1")]
        [Basis("#813")]
        public void Jws_Crit_Rejected(string alg)
        {
            Tuple<Func<string, string>, JWS> sv = SignerAndVerifier(alg);
            string head = "{\"alg\":\"" + alg + "\",\"typ\":\"JWT\"";

            Assert.That(sv.Item2.Verify(sv.Item1(head + "}")), Is.True, "crit が無ければ通る");

            foreach (string crit in CritFragments)
            {
                string jwt = sv.Item1(head + crit + "}");
                Assert.That(sv.Item2.Verify(jwt), Is.False, crit);
                Assert.That(sv.Item2.Verify(jwt, "JWT"), Is.False, crit + "（typ を照合する版）");
            }
        }

        /// <summary>JWE：正しく暗号化しても、ヘッダに crit が在れば Decrypt は false で、平文を返さない。crit が無ければ復号する。</summary>
        /// <param name="enc">enc</param>
        [TestCase("A256GCM")]
        [TestCase("A128CBC-HS256")]
        [Basis("RFC 7516 4.1.13（crit の扱いは RFC 7515 4.1.11 と同じ：理解して処理できなければ、JWE は無効）")]
        [Basis("OTR-REQ-RFC7516-4.1.13-1")]
        [Basis("#813")]
        public void Jwe_Crit_Rejected(string enc)
        {
            using (RSA rsa = RSA.Create(2048))
            {
                RSAParameters key = rsa.ExportParameters(true);
                bool gcm = enc == "A256GCM";
                JWE decrypter = gcm
                    ? (JWE)new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, key)
                    : new JWE_Rsa15A128CbcHS256_Param(EnumASymmetricAlgorithm.RsaCng, key);
                string head = "{\"alg\":\"" + (gcm ? "RSA-OAEP" : "RSA1_5") + "\",\"enc\":\"" + enc + "\"";

                string payload;
                Assert.That(decrypter.Decrypt(JoseCritTests.MakeJwe(rsa, gcm, head + "}"), out payload), Is.True, "crit が無ければ復号する");
                Assert.That(payload, Is.EqualTo(Payload));

                foreach (string crit in CritFragments)
                {
                    string jwe = JoseCritTests.MakeJwe(rsa, gcm, head + ",\"typ\":\"JWT\"" + crit + "}");
                    Assert.That(decrypter.Decrypt(jwe, out payload), Is.False, crit);
                    Assert.That(payload, Is.Empty, crit + "：平文を返さない");
                    Assert.That(decrypter.Decrypt(jwe, "JWT", out payload), Is.False, crit + "（typ を照合する版）");
                }
            }
        }

        /// <summary>任意のヘッダ（JSON の文字列そのまま）で JWE を作る（部品の JWE.Create はヘッダを選べないため）</summary>
        /// <param name="rsa">受け手の RSA の鍵</param>
        /// <param name="gcm">true なら RSA-OAEP・A256GCM、false なら RSA1_5・A128CBC-HS256</param>
        /// <param name="headerJson">ヘッダ</param>
        /// <returns>JWE</returns>
        private static string MakeJwe(RSA rsa, bool gcm, string headerJson)
        {
            string header = B64(headerJson);
            byte[] cek = new byte[32];
            byte[] iv = new byte[gcm ? 12 : 16];

            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(cek);
                rng.GetBytes(iv);
            }

            byte[] encryptedKey = rsa.Encrypt(cek, gcm ? RSAEncryptionPadding.OaepSHA1 : RSAEncryptionPadding.Pkcs1);
            byte[] aad = CustomEncode.StringToByte(header, CustomEncode.us_ascii);
            byte[] plain = CustomEncode.StringToByte(Payload, CustomEncode.UTF_8);

            AeadResult result;
            if (gcm)
            {
                AeadA256Gcm aead = new AeadA256Gcm(cek, iv, aad);
                aead.Encrypt(plain);
                result = aead.Result;
            }
            else
            {
                AeadA128CbcHS256 aead = new AeadA128CbcHS256(cek, iv, aad);
                aead.Encrypt(plain);
                result = aead.Result;
            }

            return header + "." + CustomEncode.ToBase64UrlString(encryptedKey) + "." + CustomEncode.ToBase64UrlString(iv) + "." +
                CustomEncode.ToBase64UrlString(result.Ciphert) + "." + CustomEncode.ToBase64UrlString(result.Tag);
        }
    }
}
