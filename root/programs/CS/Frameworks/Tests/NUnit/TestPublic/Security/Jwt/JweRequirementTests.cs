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
//* クラス名        ：JweRequirementTests
//* クラス日本語名  ：JWE と JWA の暗号の要求の一覧（Public/Security/ANALYSIS.requirement.md）の隙間を埋める単体テスト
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

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Aead;
using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestPublic.Security.Jwt
{
    /// <summary>JWE と JWA の暗号の要求の一覧（Public/Security/ANALYSIS.requirement.md）の隙間を埋める単体テスト</summary>
    /// <remarks>
    /// **要求の一覧（Public/Security/ANALYSIS.requirement.md の 3 節）で「無い」だった行**を、ここで測る（#756）。
    /// 根拠（[Basis]）には、仕様の節と、一覧の行の ID（OTR-REQ-…）を並べる。
    /// 既に測っている行は、それぞれのテスト（JweTypTests・JweX509Tests・AeadAesCbcTests・JoseCaseSensitiveTests など）が受け持つ。
    /// </remarks>
    [TestFixture]
    public class JweRequirementTests
    {
        /// <summary>RFC 7516 付録 A.1.3（RSA-OAEP の鍵）</summary>
        private const string A1Jwk =
            "{\"kty\": \"RSA\", \"n\": \"oahUIoWw0K0usKNuOR6H4wkf4oBUXHTxRvgb48E-BVvxkeDNjbC4he8rUWcJoZmds2h7M70imEVhRU5djI" +
            "NXtqllXI4DFqcI1DgjT9LewND8MW2Krf3Spsk_ZkoFnilakGygTwpZ3uesH-PFABNIUYpOiN15dsQRkgr0vEhxN92i2asbOenSZeyaxziK72Uw" +
            "xrrKoExv6kc5twXTq4h-QChLOln0_mtUZwfsRaMStPs6mS6XrgxnxbWhojf663tuEQueGC-FCMfra36C9knDFGzKsNa7LZK2djYgyD3JR_MB_4" +
            "NUJW_TqOQtwHYbxevoJArm-L5StowjzGy-_bq6Gw\", \"e\": \"AQAB\", \"d\": \"kLdtIj6GbDks_ApCSTYQtelcNttlKiOyPzMrXHeI" +
            "-yk1F7-kpDxY4-WY5NWV5KntaEeXS1j82E375xxhWMHXyvjYecPT9fpwR_M9gV8n9Hrh2anTpTD93Dt62ypW3yDsJzBnTnrYu1iwWRgBKrEYY4" +
            "6qAZIrA2xAwnm2X7uGR1hghkqDp0Vqj3kbSCz1XyfCs6_LehBwtxHIyh8Ripy40p24moOAbgxVw3rxT_vlt3UVe4WO3JkJOzlpUf-KTVI2Ptgm" +
            "-dARxTEtE-id-4OJr0h-K-VFs3VSndVTIznSxfyrj8ILL6MG_Uv8YAu7VILSB3lOW085-4qE3DzgrTjgyQ\", \"p\": \"1r52Xk46c-LsfB5" +
            "P442p7atdPUrxQSy4mti_tZI3Mgf2EuFVbUoDBvaRQ-SWxkbkmoEzL7JXroSBjSrK3YIQgYdMgyAEPTPjXv_hI2_1eTSPVZfzL0lffNn03IXqW" +
            "F5MDFuoUYE0hzb2vhrlN_rKrbfDIwUbTrjjgieRbwC6Cl0\", \"q\": \"wLb35x7hmQWZsWJmB_vle87ihgZ19S8lBEROLIsZG4ayZVe9Hi9" +
            "gDVCOBmUDdaDYVTSNx_8Fyw1YYa9XGrGnDew00J28cRUoeBB_jKI1oma0Orv1T9aXIWxKwd4gvxFImOWr3QRL9KEBRzk2RatUBnmDZJTIAfwTs" +
            "0g68UZHvtc\", \"dp\": \"ZK-YwE7diUh0qR1tR7w8WHtolDx3MZ_OTowiFvgfeQ3SiresXjm9gZ5KLhMXvo-uz-KUJWDxS5pFQ_M0evdo1d" +
            "KiRTjVw_x4NyqyXPM5nULPkcpU827rnpZzAJKpdhWAgqrXGKAECQH0Xt4taznjnd_zVpAmZZq60WPMBMfKcuE\", \"dq\": \"Dq0gfgJ1DdF" +
            "GXiLvQEZnuKEN0UUmsJBxkjydc3j4ZYdBiMRAy86x0vHCjywcMlYYg4yoC4YZa9hNVcsjqA3FeiL19rk8g6Qn29Tt0cj8qqyFpz9vNDBUfCAiJ" +
            "VeESOjJDZPYHdHY8v1b-o-Z2X5tvLx-TCekf7oxyeKDUqKWjis\", \"qi\": \"VIMpMYbPf47dT1w_zDUXfPimsSegnMOA1zTaX7aGk_8urY" +
            "6R8-ZW1FxU7AlWAyLWybqq6t16VFd7hQd0y6flUK4SlOydB61gwanOsXGOAOv82cHq0E3eL4HrtZkUuKvnPrMnsUUFlfUdybVzxyjz9JF_XyaY" +
            "14ardLSjf4L_FNY\"}";

        /// <summary>RFC 7516 付録 A.1.7（RSA-OAEP・A256GCM の JWE）</summary>
        private const string A1Jwe =
            "eyJhbGciOiJSU0EtT0FFUCIsImVuYyI6IkEyNTZHQ00ifQ.OKOawDo13gRp2ojaHV7LFpZcgV7T6DVZKTyKOMTYUmKoTCVJRgckCL9kiMT03JG" +
            "eipsEdY3mx_etLbbWSrFr05kLzcSr4qKAq7YN7e9jwQRb23nfa6c9d-StnImGyFDbSv04uVuxIp5Zms1gNxKKK2Da14B8S4rzVRltdYwam_lDp" +
            "5XnZAYpQdb76FdIKLaVmqgfwX7XWRxv2322i-vDxRfqNzo_tETKzpVLzfiwQyeyPGLBIO56YJ7eObdv0je81860ppamavo35UgoRdbYaBcoh9Q" +
            "cfylQr66oc6vFWXRcZ_ZT2LawVCWTIy3brGPi6UklfCpIMfIjf7iGdXKHzg.48V1_ALb6US04U3b.5eym8TW_c8SuK0ltJ3rpYIzOeDQz7TALv" +
            "tu6UG9oMo4vpzs9tX_EFShS8iB7j6jiSdiwkIr3ajwQzaBtQD_A.XFBoMYUZodetZdvTiFvSkQ";

        /// <summary>RFC 7516 付録 A.2.3（RSA1_5 の鍵）</summary>
        private const string A2Jwk =
            "{\"kty\": \"RSA\", \"n\": \"sXchDaQebHnPiGvyDOAT4saGEUetSyo9MKLOoWFsueri23bOdgWp4Dy1WlUzewbgBHod5pcM9H95GQRV3J" +
            "DXboIRROSBigeC5yjU1hGzHHyXss8UDprecbAYxknTcQkhslANGRUZmdTOQ5qTRsLAt6BTYuyvVRdhS8exSZEy_c4gs_7svlJJQ4H9_NxsiIoL" +
            "wAEk7-Q3UXERGYw_75IDrGA84-lA_-Ct4eTlXHBIY2EaV7t7LjJaynVJCpkv4LKjTTAumiGUIuQhrNhZLuF_RJLqHpM2kgWFLU7-VTdL1VbC2t" +
            "ejvcI2BlMkEpk1BzBZI0KQB0GaDWFLN-aEAw3vRw\", \"e\": \"AQAB\", \"d\": \"VFCWOqXr8nvZNyaaJLXdnNPXZKRaWCjkU5Q2egQQ" +
            "pTBMwhprMzWzpR8Sxq1OPThh_J6MUD8Z35wky9b8eEO0pwNS8xlh1lOFRRBoNqDIKVOku0aZb-rynq8cxjDTLZQ6Fz7jSjR1Klop-YKaUHc9Gs" +
            "EofQqYruPhzSA-QgajZGPbE_0ZaVDJHfyd7UUBUKunFMScbflYAAOYJqVIVwaYR5zWEEceUjNnTNo_CVSj-VvXLO5VZfCUAVLgW4dpf1SrtZjS" +
            "t34YLsRarSb127reG_DUwg9Ch-KyvjT1SkHgUWRVGcyly7uvVGRSDwsXypdrNinPA4jlhoNdizK2zF2CWQ\", \"p\": \"9gY2w6I6S6L0juE" +
            "KsbeDAwpd9WMfgqFoeA9vEyEUuk4kLwBKcoe1x4HG68ik918hdDSE9vDQSccA3xXHOAFOPJ8R9EeIAbTi1VwBYnbTp87X-xcPWlEPkrdoUKW60" +
            "tgs1aNd_Nnc9LEVVPMS390zbFxt8TN_biaBgelNgbC95sM\", \"q\": \"uKlCKvKv_ZJMVcdIs5vVSU_6cPtYI1ljWytExV_skstvRSNi9r6" +
            "6jdd9-yBhVfuG4shsp2j7rGnIio901RBeHo6TPKWVVykPu1iYhQXw1jIABfw-MVsN-3bQ76WLdt2SDxsHs7q7zPyUyHXmps7ycZ5c72wGkUwNO" +
            "jYelmkiNS0\", \"dp\": \"w0kZbV63cVRvVX6yk3C8cMxo2qCM4Y8nsq1lmMSYhG4EcL6FWbX5h9yuvngs4iLEFk6eALoUS4vIWEwcL4txw9" +
            "LsWH_zKI-hwoReoP77cOdSL4AVcraHawlkpyd2TWjE5evgbhWtOxnZee3cXJBkAi64Ik6jZxbvk-RR3pEhnCs\", \"dq\": \"o_8V14Sezck" +
            "O6CNLKs_btPdFiO9_kC1DsuUTd2LAfIIVeMZ7jn1Gus_Ff7B7IVx3p5KuBGOVF8L-qifLb6nQnLysgHDh132NDioZkhH7mI7hPG-PYE_odApKd" +
            "nqECHWw0J-F0JWnUd6D2B_1TvF9mXA2Qx-iGYn8OVV1Bsmp6qU\", \"qi\": \"eNho5yRBEBxhGBtQRww9QirZsB66TrfFReG_CcteI1aCne" +
            "T0ELGhYlRlCtUkTRclIfuEPmNsNDPbLoLqqCVznFbvdB7x-Tl-m0l_eFTj2KiqwGqE9PZB9nNTwMVvH3VRRSLWACvPnSiwP8N5Usy-WRXS-V7T" +
            "bpxIhvepTfE0NNo\"}";

        /// <summary>RFC 7516 付録 A.2.7（RSA1_5・A128CBC-HS256 の JWE）</summary>
        private const string A2Jwe =
            "eyJhbGciOiJSU0ExXzUiLCJlbmMiOiJBMTI4Q0JDLUhTMjU2In0.UGhIOguC7IuEvf_NPVaXsGMoLOmwvc1GyqlIKOK1nN94nHPoltGRhWhw7Z" +
            "x0-kFm1NJn8LE9XShH59_i8J0PH5ZZyNfGy2xGdULU7sHNF6Gp2vPLgNZ__deLKxGHZ7PcHALUzoOegEI-8E66jX2E4zyJKx-YxzZIItRzC5hl" +
            "Rirb6Y5Cl_p-ko3YvkkysZIFNPccxRU7qve1WYPxqbb2Yw8kZqa2rMWI5ng8OtvzlV7elprCbuPhcCdZ6XDP0_F8rkXds2vE4X-ncOIM8hAYHH" +
            "i29NX0mcKiRaD0-D-ljQTP-cFPgwCp6X-nZZd9OHBv-B3oWh2TbqmScqXMR4gp_A.AxY8DCtDaGlsbGljb3RoZQ.KDlTtXchhZTGufMYmOYGS4" +
            "HffxPSUrfmqCHXaI9wOGY.9hH0vgRfYgPnAHOd8stkvw";

        /// <summary>JWE の各部を base64url にする</summary>
        private static string B64(byte[] bytes)
        {
            return CustomEncode.ToBase64UrlString(bytes);
        }

        /// <summary>RFC 7516 付録 A.1 の鍵</summary>
        private static RSAParameters A1Key()
        {
            return new RsaPrivateKeyConverter().JwkToParam(A1Jwk);
        }

        /// <summary>任意のヘッダ（JSON の文字列そのまま）で、RSA-OAEP・A256GCM の JWE を作る（部品の JWE.Create はヘッダを選べないため）</summary>
        /// <param name="headerJson">ヘッダ</param>
        /// <param name="plain">平文</param>
        /// <returns>JWE</returns>
        private static string MakeA256Gcm(string headerJson, byte[] plain, int ivLength = 12)
        {
            string header = B64(CustomEncode.StringToByte(headerJson, CustomEncode.UTF_8));
            byte[] cek = new byte[32];
            byte[] iv = new byte[ivLength];

            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(cek);
                rng.GetBytes(iv);
            }

            byte[] encryptedKey;
            using (RSA rsa = RSA.Create())
            {
                rsa.ImportParameters(A1Key());
                encryptedKey = rsa.Encrypt(cek, RSAEncryptionPadding.OaepSHA1);
            }

            // 本文の暗号化は部品の AeadA256Gcm を使う（その正しさは Rfc7516_Decrypt が別の実装の例で確かめる）
            AeadA256Gcm aead = new AeadA256Gcm(cek, iv, CustomEncode.StringToByte(header, CustomEncode.us_ascii));
            aead.Encrypt(plain);
            AeadResult result = aead.Result;
            byte[] ciphertext = result.Ciphert;
            byte[] tag = result.Tag;

            return header + "." + B64(encryptedKey) + "." + B64(iv) + "." + B64(ciphertext) + "." + B64(tag);
        }

        #region 別の実装の例（RFC 7516 付録 A）

        /// <summary>
        /// 別の実装が作った JWE（RFC 7516 付録 A.1・A.2 の例）を、例の秘密鍵で復号できる。
        /// </summary>
        [Test]
        [Basis("RFC 7516 付録 A.1（RSA-OAEP と A256GCM の JWE の例）・A.2（RSA1_5 と A128CBC-HS256 の JWE の例）")]
        [Basis("RFC 7518 4.3（RSA-OAEP は SHA-1 と MGF1 の RSAES-OAEP）・4.2（RSA1_5 は RSAES-PKCS1-v1_5）・5.3（AES GCM）・5.2.3（A128CBC-HS256）")]
        [Basis("OTR-REQ-RFC7518-4.3-2")]
        [Basis("OTR-REQ-RFC7518-4.2-2")]
        [Basis("OTR-REQ-RFC7518-5.2.2.2-1")]
        public void Rfc7516_Decrypt()
        {
            string payload;

            Assert.That(new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, A1Key()).Decrypt(A1Jwe, out payload), Is.True);
            Assert.That(payload, Is.EqualTo("The true sign of intelligence is not knowledge but imagination."));

            Assert.That(new JWE_Rsa15A128CbcHS256_Param(EnumASymmetricAlgorithm.RsaCng,
                new RsaPrivateKeyConverter().JwkToParam(A2Jwk)).Decrypt(A2Jwe, out payload), Is.True);
            Assert.That(payload, Is.EqualTo("Live long and prosper."));
        }

        /// <summary>
        /// alg・enc が復号器の方式と違う JWE（RSA-OAEP の JWE を RSA1_5 の復号器へ、など）は、同じ鍵でも断る。
        /// </summary>
        [Test]
        [Basis("RFC 7516 11.4（RSA-OAEP の JWE の alg を RSA1_5 に替える攻撃は、鍵を 1 つの方式に限って防ぐ）")]
        [Basis("RFC 7516 5.2 の手順 5（実装が分かる方式であることを確かめる）")]
        [Basis("OTR-REQ-RFC7516-5.2-5")]
        public void AlgOrEncSwapped_Rejected()
        {
            string payload;
            RSAParameters key = A1Key();

            Assert.That(new JWE_Rsa15A128CbcHS256_Param(EnumASymmetricAlgorithm.RsaCng, key).Decrypt(A1Jwe, out payload), Is.False);
            Assert.That(payload, Is.Empty);

            // alg だけが違う JWE（CEK は RSA-OAEP で正しく暗号化してある。alg を比べなければ復号できる）
            string swappedAlg = MakeA256Gcm("{\"alg\":\"RSA1_5\",\"enc\":\"A256GCM\"}", new byte[] { 0x7b, 0x7d });
            Assert.That(new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, key).Decrypt(swappedAlg, out payload), Is.False);

            string swappedEnc = MakeA256Gcm("{\"alg\":\"RSA-OAEP\",\"enc\":\"A128CBC-HS256\"}", new byte[] { 0x7b, 0x7d });
            Assert.That(new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, key).Decrypt(swappedEnc, out payload), Is.False);
        }

        #endregion

        #region ヘッダ（RFC 7516 4・5.2）

        /// <summary>
        /// ヘッダの名前が重なれば、断るか、後ろの値を使う。前の値（復号器の enc）で通してはならない。
        /// （断るか後ろの値を使うかは、仕様がどちらも許すので、確かめない）
        /// </summary>
        [Test]
        [Basis("RFC 7516 4（ヘッダの名前は重ならない。扱いは RFC 7515 4 と同じ：断るか、字句の上で最後の値を使う）")]
        [Basis("OTR-REQ-RFC7516-4-1")]
        public void DuplicateHeader_DoesNotUseFirst()
        {
            string valid = MakeA256Gcm("{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\"}", new byte[] { 0x7b, 0x7d });
            string decrypted;
            Assert.That(new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, A1Key()).Decrypt(valid, out decrypted), Is.True, "作った JWE は、ヘッダが正しければ復号できる");
            Assert.That(decrypted, Is.EqualTo("{}"));

            string jwe = MakeA256Gcm("{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\",\"enc\":\"A128CBC-HS256\"}", new byte[] { 0x7b, 0x7d });
            string payload;
            Assert.That(new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, A1Key()).Decrypt(jwe, out payload), Is.False);
        }

        /// <summary>ヘッダが JSON のオブジェクトでなければ・JSON の後ろに余分な文字があれば、断る。</summary>
        /// <param name="headerJson">ヘッダ（JSON の文字列そのまま）</param>
        [TestCase("{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\"}ABCD")]
        [TestCase("[\"RSA-OAEP\",\"A256GCM\"]")]
        [Basis("RFC 7516 5.2 の手順 3（ヘッダは、完全に有効な JSON のオブジェクトであることを確かめる）")]
        [Basis("OTR-REQ-RFC7516-5.2-3")]
        public void HeaderNotJsonObject_Rejected(string headerJson)
        {
            string jwe = MakeA256Gcm(headerJson, new byte[] { 0x7b, 0x7d });
            string payload;
            Assert.That(new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, A1Key()).Decrypt(jwe, out payload), Is.False);
            Assert.That(payload, Is.Empty);
        }

        /// <summary>分からないヘッダのパラメタ（crit に挙がっていないもの）は、無視して復号する。</summary>
        [Test]
        [Basis("RFC 7516 4（分からないヘッダのパラメタの扱いは RFC 7515 4 と同じ：crit に挙がったものを除いて、無視する）")]
        [Basis("OTR-REQ-RFC7516-4-2")]
        public void UnknownHeader_Ignored()
        {
            string jwe = MakeA256Gcm("{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\",\"urn:example:unknown\":1}", new byte[] { 0x7b, 0x7d });
            string payload;
            Assert.That(new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, A1Key()).Decrypt(jwe, out payload), Is.True);
            Assert.That(payload, Is.EqualTo("{}"));
        }

        #endregion

        #region 認証タグ（RFC 7516 5.2 の手順 14〜16）

        /// <summary>
        /// ヘッダ（AAD）・IV・認証タグのどれを変えても、復号の結果を出さずに断る（RFC 7516 付録 A.1 の JWE を変える）。
        /// 暗号文を変えたときは JweTypTests.Decrypt_TypMatch_ButCiphertextTampered が確かめる。
        /// </summary>
        /// <param name="part">変える部分（0：ヘッダ、2：IV、4：認証タグ、5：認証タグを 12 オクテットに切る）</param>
        [TestCase(0)]
        [TestCase(2)]
        [TestCase(4)]
        [TestCase(5)]
        [Basis("RFC 7516 5.2 の手順 14・15（AAD は、受けたヘッダの base64url の ASCII）・16（認証タグが正しくなければ、復号の結果を出さずに断る）")]
        [Basis("RFC 7518 5.3（A256GCM の認証タグは 128 ビット）")]
        [Basis("OTR-REQ-RFC7516-5.2-16")]
        public void Tampered_Rejected(int part)
        {
            string[] parts = A1Jwe.Split('.');

            if (part == 0)
            {
                // alg・enc は同じで、AAD だけが変わる
                parts[0] = B64(CustomEncode.StringToByte("{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\",\"x\":1}", CustomEncode.UTF_8));
            }
            else if (part == 5)
            {
                byte[] tag = CustomEncode.FromBase64UrlString(parts[4]);
                Array.Resize(ref tag, 12);
                parts[4] = B64(tag);
            }
            else
            {
                byte[] bytes = CustomEncode.FromBase64UrlString(parts[part]);
                bytes[0] ^= 0x01;
                parts[part] = B64(bytes);
            }

            string payload = "x";
            Assert.That(new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, A1Key()).Decrypt(string.Join(".", parts), out payload), Is.False);
            Assert.That(payload, Is.Empty);
        }

        #endregion

        #region 暗号化した鍵の誤り（RFC 7516 11.5）

        /// <summary>
        /// 暗号化した鍵の形式・詰め物・長さの誤りと、認証タグの誤りは、どれも同じ結果（false と空の平文）で返す。
        /// </summary>
        [Test]
        [Basis("RFC 7516 11.5（受け手は、暗号化した鍵の形式・詰め物・長さの誤りを区別してはならない）・11.4（誤りは 1 つの誤りとして返す）")]
        [Basis("OTR-REQ-RFC7516-11.5-1")]
        public void EncryptedKeyErrors_SameResult()
        {
            RSAParameters key = new RsaPrivateKeyConverter().JwkToParam(A2Jwk);
            JWE decrypter = new JWE_Rsa15A128CbcHS256_Param(EnumASymmetricAlgorithm.RsaCng, key);
            string[] parts = A2Jwe.Split('.');

            byte[] junk = new byte[256];
            junk[0] = 0x7f;
            byte[] wrongLength;
            byte[] wrongCek;
            using (RSA rsa = RSA.Create())
            {
                rsa.ImportParameters(key);
                wrongLength = rsa.Encrypt(new byte[16], RSAEncryptionPadding.Pkcs1); // A128CBC-HS256 の CEK は 32 オクテット
                wrongCek = rsa.Encrypt(new byte[32], RSAEncryptionPadding.Pkcs1);    // 長さは合うが、認証タグが合わない
            }

            foreach (byte[] encryptedKey in new[] { junk, wrongLength, wrongCek })
            {
                string payload = "x";
                string jwe = parts[0] + "." + B64(encryptedKey) + "." + parts[2] + "." + parts[3] + "." + parts[4];
                Assert.That(decrypter.Decrypt(jwe, out payload), Is.False);
                Assert.That(payload, Is.Empty);
            }
        }

        #endregion

        #region IV の長さ（RFC 7518 5.3）

        /// <summary>
        /// A256GCM の IV が 96 ビットでない JWE（64 ビット・128 ビット）も、復号する（断らない）。
        /// RFC 7518 5.3 の「96 ビットの IV」（REQUIRED）は、作る側への要求と読み、受ける側では長さを確かめない（設計。#756 で施主が決めた）。
        /// 作る側が 96 ビットで作ることは、Create_Shape が確かめる。
        /// </summary>
        /// <param name="ivLength">IV の長さ（オクテット）</param>
        [TestCase(8)]
        [TestCase(16)]
        [Observation("A256GCM の IV の長さを、受ける側で確かめない（RFC 7518 5.3 は作る側への要求と読んだ。OTR-REQ-RFC7518-5.3-1・OTR-THR-RND-4。#756）")]
        public void Gcm_NonStandardIvLength_Decrypts(int ivLength)
        {
            string payload;
            JWE decrypter = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, A1Key());

            Assert.That(decrypter.Decrypt(MakeA256Gcm("{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\"}", new byte[] { 0x7b, 0x7d }), out payload), Is.True, "対照（96 ビット）");
            Assert.That(decrypter.Decrypt(MakeA256Gcm("{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\"}", new byte[] { 0x7b, 0x7d }, ivLength), out payload), Is.True);
            Assert.That(payload, Is.EqualTo("{}"));
        }

        #endregion

        #region 作る JWE の形（RFC 7516 7.1・5.1、RFC 7518 5）

        /// <summary>
        /// 作る JWE は、5 つの部分を "." で連ねた base64url（= が無い）。CEK・IV・認証タグの長さは方式どおり。
        /// （CEK の長さは、作った JWE の暗号化した鍵を、.NET の RSA で直接復号して確かめる）
        /// </summary>
        /// <param name="enc">enc</param>
        /// <param name="ivLength">IV の長さ（オクテット）</param>
        [TestCase("A256GCM", 12)]
        [TestCase("A128CBC-HS256", 16)]
        [Basis("RFC 7516 7.1（Compact Serialization は 5 つの部分を \".\" で連ねる）")]
        [Basis("RFC 7516 5.1 の手順 2（CEK は、enc が求める長さ）")]
        [Basis("RFC 7518 5.3（A256GCM の CEK は 256 ビット、IV は 96 ビット、認証タグは 128 ビット）・5.2.2.1 の 1・2（A128CBC-HS256 の CEK は MAC_KEY_LEN と ENC_KEY_LEN の和、IV は 128 ビットの乱数）・5.2.3（A128CBC-HS256 の鍵は 32 オクテット、認証タグは 16 オクテット）")]
        [Basis("OTR-REQ-RFC7516-7.1-1")]
        [Basis("OTR-REQ-RFC7518-5.3-2")]
        [Basis("OTR-REQ-RFC7518-5.2.2.1-1")]
        public void Create_Shape(string enc, int ivLength)
        {
            RSAParameters key = A1Key();
            JWE jwe = enc == "A256GCM"
                ? (JWE)new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, key)
                : new JWE_Rsa15A128CbcHS256_Param(EnumASymmetricAlgorithm.RsaCng, key);

            string created = jwe.Create("{\"sub\":\"nunit\"}");
            Assert.That(created.Split('.'), Has.Length.EqualTo(5));
            Assert.That(created, Does.Match("^[A-Za-z0-9_\\-]+(\\.[A-Za-z0-9_\\-]+){4}$"));

            string[] parts = created.Split('.');
            byte[] cek;
            using (RSA rsa = RSA.Create())
            {
                rsa.ImportParameters(key);
                cek = rsa.Decrypt(CustomEncode.FromBase64UrlString(parts[1]),
                    enc == "A256GCM" ? RSAEncryptionPadding.OaepSHA1 : RSAEncryptionPadding.Pkcs1);
            }

            Assert.That(cek, Has.Length.EqualTo(32), "CEK");
            Assert.That(CustomEncode.FromBase64UrlString(parts[2]), Has.Length.EqualTo(ivLength), "IV");
            Assert.That(CustomEncode.FromBase64UrlString(parts[4]), Has.Length.EqualTo(16), "認証タグ");
        }

        /// <summary>CEK と IV は、JWE を作るたびに新しく作る（同じ鍵と IV を使い回さない）。</summary>
        /// <param name="enc">enc</param>
        [TestCase("A256GCM")]
        [TestCase("A128CBC-HS256")]
        [Basis("RFC 7516 11.1（CEK と IV は乱数で作る。RFC 7515 10.1）")]
        [Basis("NIST SP 800-38D 8（GCM の IV は、同じ鍵で重ねない）")]
        [Basis("OTR-REQ-RFC7516-11.1-1")]
        public void Create_FreshCekAndIv(string enc)
        {
            RSAParameters key = A1Key();
            JWE jwe = enc == "A256GCM"
                ? (JWE)new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, key)
                : new JWE_Rsa15A128CbcHS256_Param(EnumASymmetricAlgorithm.RsaCng, key);

            string[] first = jwe.Create("{}").Split('.');
            string[] second = jwe.Create("{}").Split('.');

            byte[] cek1;
            byte[] cek2;
            using (RSA rsa = RSA.Create())
            {
                rsa.ImportParameters(key);
                RSAEncryptionPadding padding = enc == "A256GCM" ? RSAEncryptionPadding.OaepSHA1 : RSAEncryptionPadding.Pkcs1;
                cek1 = rsa.Decrypt(CustomEncode.FromBase64UrlString(first[1]), padding);
                cek2 = rsa.Decrypt(CustomEncode.FromBase64UrlString(second[1]), padding);
            }

            Assert.That(cek2, Is.Not.EqualTo(cek1), "CEK");
            Assert.That(second[2], Is.Not.EqualTo(first[2]), "IV");
        }

        #endregion
    }
}
