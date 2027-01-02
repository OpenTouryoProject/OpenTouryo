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
//*  2026/12/15  玄人 幸道         Compact Serialization の形・zip・CEK の長さのテストを足した（#818）
//*  2026/12/15  玄人 幸道         ヘッダ・平文が UTF-8 として正しくない JWE を断ることのテストを足した（#820）
//*  2026/12/15  玄人 幸道         鍵の復号が例外を投げても、乱数の CEK で本文の復号まで進むことのテストを足した（#819）
//*  2026/12/19  玄人 幸道         平文をバイト列のまま暗号化・復号する口（Create(byte[])・Decrypt(…, out byte[])）と、ヘッダの cty のテストを足した（#826）
//*  2026/12/31  玄人 幸道         base64url の非正規な書き方（使われないビットが 0 でない）を断るテスト（NonCanonicalBase64Url_Rejected）を追加（#886）
//*  2027/01/01  玄人 幸道         CBC-HMAC の暗号文を変えて詰め物を崩したもの・暗号化した鍵・IV・暗号文・認証タグの部分が空のものを断るテストを足した（#878）
//*  2027/01/02  玄人 幸道         ヘッダが JSON の文法に合わない JWE を断るテスト（HeaderNotJsonGrammar_Rejected）を足した（RFC 7516 11・RFC 7515 10.12。#890）
//**********************************************************************************

using System;
using System.Security.Cryptography;
using System.Text;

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
        /// <param name="ivLength">IV の長さ（オクテット）</param>
        /// <param name="cekLength">
        /// 暗号化して入れる CEK の長さ（オクテット。A256GCM が求めるのは 32）。
        /// 32 より長ければ、本文は先頭の 32 オクテットで暗号化する（2026/12/15 までの部品は、そうして復号できた。#818）。
        /// 32 より短ければ、本文は別の 32 オクテットの鍵で暗号化する
        /// </param>
        /// <returns>JWE</returns>
        private static string MakeA256Gcm(string headerJson, byte[] plain, int ivLength = 12, int cekLength = 32)
        {
            return MakeA256Gcm(CustomEncode.StringToByte(headerJson, CustomEncode.UTF_8), plain, ivLength, cekLength);
        }

        /// <summary>MakeA256Gcm の、ヘッダをバイト列で渡す版（UTF-8 として正しくないヘッダを作るため。#820）</summary>
        /// <param name="headerBytes">ヘッダのバイト列</param>
        /// <param name="plain">平文</param>
        /// <param name="ivLength">IV の長さ（オクテット）</param>
        /// <param name="cekLength">暗号化して入れる CEK の長さ（オクテット）</param>
        /// <returns>JWE</returns>
        private static string MakeA256Gcm(byte[] headerBytes, byte[] plain, int ivLength, int cekLength)
        {
            string header = B64(headerBytes);
            byte[] cek = new byte[Math.Max(32, cekLength)];
            byte[] iv = new byte[ivLength];

            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(cek);
                rng.GetBytes(iv);
            }

            byte[] wrapped = new byte[cekLength];
            Array.Copy(cek, wrapped, cekLength);

            byte[] encryptedKey;
            using (RSA rsa = RSA.Create())
            {
                rsa.ImportParameters(A1Key());
                encryptedKey = rsa.Encrypt(wrapped, RSAEncryptionPadding.OaepSHA1);
            }

            // 本文の暗号化は部品の AeadA256Gcm を使う（その正しさは Rfc7516_Decrypt が別の実装の例で確かめる）。
            // AeadA256Gcm は、32 オクテットより長い鍵の先頭を使う
            AeadA256Gcm aead = new AeadA256Gcm(cek, iv, CustomEncode.StringToByte(header, CustomEncode.us_ascii));
            aead.Encrypt(plain);
            AeadResult result = aead.Result;
            byte[] ciphertext = result.Ciphert;
            byte[] tag = result.Tag;

            return header + "." + B64(encryptedKey) + "." + B64(iv) + "." + B64(ciphertext) + "." + B64(tag);
        }

        /// <summary>任意のヘッダで、RSA1_5・A128CBC-HS256 の JWE を作る（MakeA256Gcm と同じ。鍵は RFC 7516 付録 A.2）</summary>
        /// <param name="headerJson">ヘッダ</param>
        /// <param name="plain">平文</param>
        /// <param name="cekLength">
        /// 暗号化して入れる CEK の長さ（オクテット。A128CBC-HS256 が求めるのは 32）。
        /// 32 より長ければ、本文は先頭の 32 オクテットで暗号化する（AeadAesCbc は長い鍵の先頭を使う）。
        /// 32 より短ければ、本文は別の 32 オクテットの鍵で暗号化する
        /// </param>
        /// <returns>JWE</returns>
        private static string MakeA128CbcHs256(string headerJson, byte[] plain, int cekLength = 32)
        {
            return MakeA128CbcHs256(CustomEncode.StringToByte(headerJson, CustomEncode.UTF_8), plain, cekLength);
        }

        /// <summary>MakeA128CbcHs256 の、ヘッダをバイト列で渡す版（UTF-8 として正しくないヘッダを作るため。#820）</summary>
        /// <param name="headerBytes">ヘッダのバイト列</param>
        /// <param name="plain">平文</param>
        /// <param name="cekLength">暗号化して入れる CEK の長さ（オクテット）</param>
        /// <returns>JWE</returns>
        private static string MakeA128CbcHs256(byte[] headerBytes, byte[] plain, int cekLength)
        {
            string header = B64(headerBytes);
            byte[] cek = new byte[Math.Max(32, cekLength)];
            byte[] iv = new byte[16];

            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(cek);
                rng.GetBytes(iv);
            }

            byte[] wrapped = new byte[cekLength];
            Array.Copy(cek, wrapped, cekLength);

            byte[] encryptedKey;
            using (RSA rsa = RSA.Create())
            {
                rsa.ImportParameters(new RsaPrivateKeyConverter().JwkToParam(A2Jwk));
                encryptedKey = rsa.Encrypt(wrapped, RSAEncryptionPadding.Pkcs1);
            }

            AeadA128CbcHS256 aead = new AeadA128CbcHS256(cek, iv, CustomEncode.StringToByte(header, CustomEncode.us_ascii));
            aead.Encrypt(plain);
            AeadResult result = aead.Result;

            return header + "." + B64(encryptedKey) + "." + B64(iv) + "." + B64(result.Ciphert) + "." + B64(result.Tag);
        }

        /// <summary>方式ごとに、任意のヘッダ・CEK の長さの JWE を作る</summary>
        private static string MakeJwe(string name, string zip, int cekLength)
        {
            bool gcm = name == "RSA-OAEP_A256GCM";
            string header = gcm
                ? "{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\""
                : "{\"alg\":\"RSA1_5\",\"enc\":\"A128CBC-HS256\"";
            // zip は JSON の値として書く（"\"DEF\""・"null" など）。null なら zip を置かない
            header += (zip == null ? "" : ",\"zip\":" + zip) + "}";

            return gcm
                ? MakeA256Gcm(header, new byte[] { 0x7b, 0x7d }, cekLength: cekLength)
                : MakeA128CbcHs256(header, new byte[] { 0x7b, 0x7d }, cekLength);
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

        /// <summary>ヘッダが JSON の文法に合わなければ（Newtonsoft.Json が受ける寛容な形でも）、断る。</summary>
        /// <param name="headerJson">ヘッダ（JSON の文字列そのまま）</param>
        [TestCase("{'alg':'RSA-OAEP','enc':'A256GCM'}", Description = "一重引用符")]
        [TestCase("{alg:\"RSA-OAEP\",enc:\"A256GCM\"}", Description = "引用符の無い名前")]
        [TestCase("{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\",}", Description = "末尾のカンマ")]
        [TestCase("{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\"/*c*/}", Description = "コメント")]
        [TestCase("\uFEFF{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\"}", Description = "BOM")]
        [Basis("RFC 7516 11（RFC 7515 10.12 を引く：JSON の文法に合わない入力は、丸ごと断らなければならない）")]
        [Basis("RFC 7516 5.2 の手順 3（ヘッダは、完全に有効な JSON のオブジェクトであることを確かめる）")]
        [Basis("OTR-REQ-RFC7516-5.2-3")]
        [Basis("OTR-THR-RFC7515-10.12-2")]
        public void HeaderNotJsonGrammar_Rejected(string headerJson)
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

        #region Compact Serialization の形（RFC 7516 5.2 の手順 1・2、7.1。#818）

        /// <summary>
        /// 部分の最後の文字の、使われないビットが 0 でない JWE（非正規な書き方。同じバイト列に読める）は、例外にせず false と空の平文で断る。
        /// 長さを 4 で割って割り切れない部分ごとに作る。#886
        /// </summary>
        /// <param name="name">方式</param>
        [TestCase("RSA-OAEP_A256GCM")]
        [TestCase("RSA1_5_A128CBC-HS256")]
        [Basis("RFC 4648 3.5（使われないビットが 0 でない符号化を、デコーダは断ってよい）")]
        [Basis("RFC 7516 2（base64url は RFC 7515 2・RFC 4648 5）")]
        [Basis("#886")]
        public void NonCanonicalBase64Url_Rejected(string name)
        {
            Tuple<string, JWE> v = ValidAndDecrypter(name);
            string payload;
            Assert.That(v.Item2.Decrypt(v.Item1, out payload), Is.True, "対照（もとの JWE）");

            string[] p = v.Item1.Split('.');
            int tested = 0;
            for (int i = 0; i < p.Length; i++)
            {
                string nc = NonCanonicalBase64Url.Of(p[i]);
                if (nc == null)
                {
                    continue;
                }

                string[] q = (string[])p.Clone();
                q[i] = nc;
                bool result = true;
                payload = "x";
                Assert.DoesNotThrow(() => result = v.Item2.Decrypt(string.Join(".", q), out payload), "部分 " + i);
                Assert.That(result, Is.False, "部分 " + i);
                Assert.That(payload, Is.Empty, "部分 " + i);
                tested++;
            }

            Assert.That(tested, Is.GreaterThan(0), "非正規な書き方を作れる部分が在る");
        }

        /// <summary>形の壊れた JWE を作る（もとの JWE の部分を変える）</summary>
        /// <param name="jwe">正しい JWE</param>
        /// <returns>形の壊れた JWE と、その説明</returns>
        private static Tuple<string, string>[] Malformed(string jwe)
        {
            string[] p = jwe.Split('.');
            Func<int, string, string> with = (i, v) =>
            {
                string[] q = (string[])p.Clone();
                q[i] = v;
                return string.Join(".", q);
            };

            // 部分の長さを 4 で割って 1 余るようにする（base64url として在りえない長さ）
            Func<string, string> mod1 = (v) => v + new string('A', (5 - v.Length % 4) % 4);

            return new[]
            {
                Tuple.Create(jwe + ".x", "区切りが 5 つ（6 つ目の部分）"),
                Tuple.Create(jwe + ".", "末尾に区切り"),
                Tuple.Create(string.Join(".", p, 0, 4), "区切りが 3 つ（認証タグが無い）"),
                Tuple.Create(p[0], "区切りが無い"),
                Tuple.Create(with(4, p[4] + "=="), "認証タグの末尾に =="),
                Tuple.Create(with(4, p[4] + "="), "認証タグの末尾に ="),
                Tuple.Create(with(3, "+" + p[3].Substring(1)), "暗号文の先頭を +"),
                Tuple.Create(with(3, "/" + p[3].Substring(1)), "暗号文の先頭を /"),
                Tuple.Create(with(1, p[1].Substring(0, 8) + " " + p[1].Substring(8)), "暗号化した CEK の中に空白"),
                Tuple.Create(with(2, p[2] + "\r\n"), "IV の末尾に改行"),
                Tuple.Create(with(0, " " + p[0]), "ヘッダの先頭に空白"),
                Tuple.Create(with(0, ""), "ヘッダが空"),
                Tuple.Create(with(0, p[0] + "="), "ヘッダの末尾に ="),
                Tuple.Create(with(3, mod1(p[3])), "暗号文の長さを 4 で割って 1 余る"),
                Tuple.Create(jwe + "\n", "末尾に改行"),
            };
        }

        /// <summary>方式ごとの、正しい JWE（RFC 7516 付録 A）と復号器</summary>
        private static System.Collections.Generic.IEnumerable<TestCaseData> MalformedCases()
        {
            yield return new TestCaseData("RSA-OAEP_A256GCM").SetName("Malformed_Rejected_RSA-OAEP_A256GCM");
            yield return new TestCaseData("RSA1_5_A128CBC-HS256").SetName("Malformed_Rejected_RSA1_5_A128CBC-HS256");
        }

        /// <summary>方式の名前から、正しい JWE と復号器を得る</summary>
        private static Tuple<string, JWE> ValidAndDecrypter(string name)
        {
            return name == "RSA-OAEP_A256GCM"
                ? Tuple.Create(A1Jwe, (JWE)new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, A1Key()))
                : Tuple.Create(A2Jwe, (JWE)new JWE_Rsa15A128CbcHS256_Param(EnumASymmetricAlgorithm.RsaCng,
                    new RsaPrivateKeyConverter().JwkToParam(A2Jwk)));
        }

        /// <summary>
        /// Compact Serialization の形でない JWE（区切りがちょうど 4 つでない、部分に base64url でない文字がある、
        /// 部分の長さが在りえない、ヘッダが空）は、例外にせず false と空の平文で断る。typ の照合付きの口も同じ（typ が null でも JWT でも）。
        /// もとの正しい JWE は復号できる（断りすぎない）。
        /// </summary>
        /// <param name="name">方式</param>
        [TestCaseSource(nameof(MalformedCases))]
        [Basis("RFC 7516 5.2 の手順 1（区切りで部分に分ける。Compact Serialization は 5 つの部分）・手順 2（各部は、改行・空白・ほかの文字を含まない base64url）")]
        [Basis("RFC 7516 7.1（Compact Serialization は 5 つの部分を \".\" で連ねる）")]
        [Basis("RFC 7515 2（base64url は末尾の = を除く）")]
        [Basis("OTR-REQ-RFC7516-5.2-1")]
        [Basis("#818")]
        public void Malformed_Rejected(string name)
        {
            Tuple<string, JWE> v = ValidAndDecrypter(name);
            string payload;

            Assert.That(v.Item2.Decrypt(v.Item1, out payload), Is.True, "対照（もとの JWE）");

            foreach (Tuple<string, string> m in Malformed(v.Item1))
            {
                bool result = true;
                payload = "x";
                Assert.DoesNotThrow(() => result = v.Item2.Decrypt(m.Item1, out payload), m.Item2);
                Assert.That(result, Is.False, m.Item2);
                Assert.That(payload, Is.Empty, m.Item2);

                result = true;
                Assert.DoesNotThrow(() => result = v.Item2.Decrypt(m.Item1, null, out payload), m.Item2 + "（typ の照合付きの口。typ は null）");
                Assert.That(result, Is.False, m.Item2 + "（typ の照合付きの口。typ は null）");

                result = true;
                Assert.DoesNotThrow(() => result = v.Item2.Decrypt(m.Item1, "JWT", out payload), m.Item2 + "（typ の照合付きの口。typ は JWT）");
                Assert.That(result, Is.False, m.Item2 + "（typ の照合付きの口。typ は JWT）");
            }
        }

        /// <summary>null・空の JWE は、例外にせず false と空の平文で断る。</summary>
        [Test]
        [Basis("RFC 7516 5.2 の手順 1（Compact Serialization は 5 つの部分）")]
        [Basis("OTR-REQ-RFC7516-5.2-1")]
        [Basis("#818")]
        public void NullOrEmpty_Rejected()
        {
            JWE decrypter = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, A1Key());

            foreach (string jwe in new string[] { null, "" })
            {
                bool result = true;
                string payload = "x";
                Assert.DoesNotThrow(() => result = decrypter.Decrypt(jwe, out payload));
                Assert.That(result, Is.False);
                Assert.That(payload, Is.Empty);
            }
        }

        #endregion

        #region zip（RFC 7516 4.1.3。#818）

        /// <summary>
        /// ヘッダに zip のある JWE は、値に関わらず断る（部品は圧縮を戻さない）。
        /// zip の無い同じ形の JWE は復号できる（UnknownHeader_Ignored・DuplicateHeader_DoesNotUseFirst の対照と同じ）。
        /// </summary>
        /// <param name="zip">zip の値（JSON の値として書く。空文字・null も、在れば断る）</param>
        /// <param name="name">方式</param>
        [TestCase("RSA-OAEP_A256GCM", "\"DEF\"")]
        [TestCase("RSA-OAEP_A256GCM", "\"XYZ\"")]
        [TestCase("RSA-OAEP_A256GCM", "\"\"")]
        [TestCase("RSA-OAEP_A256GCM", "null")]
        [TestCase("RSA1_5_A128CBC-HS256", "\"DEF\"")]
        [TestCase("RSA1_5_A128CBC-HS256", "\"XYZ\"")]
        [TestCase("RSA1_5_A128CBC-HS256", "\"\"")]
        [TestCase("RSA1_5_A128CBC-HS256", "null")]
        [Basis("RFC 7516 4.1.3（zip は、理解して処理する。DEF なら、復号の後に DEFLATE を戻す）")]
        [Basis("RFC 7516 5.2 の手順 17（zip があれば、復号した平文の圧縮を戻す）")]
        [Basis("OTR-REQ-RFC7516-4.1.3-1")]
        [Basis("#818")]
        public void Zip_Rejected(string name, string zip)
        {
            JWE decrypter = ValidAndDecrypter(name).Item2;
            string payload;

            Assert.That(decrypter.Decrypt(MakeJwe(name, null, 32), out payload), Is.True, "対照（zip が無い）");
            Assert.That(payload, Is.EqualTo("{}"));

            // 本文は圧縮していない（どの値でも、在れば断ることを確かめる）
            string jwe = MakeJwe(name, zip, 32);
            payload = "x";
            Assert.That(decrypter.Decrypt(jwe, out payload), Is.False);
            Assert.That(payload, Is.Empty);
        }

        #endregion

        #region UTF-8（RFC 7516 5.2 の手順 3・RFC 8725 3.7。#820）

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

        /// <summary>方式ごとに、ヘッダ・平文をバイト列で渡して JWE を作る</summary>
        private static string MakeJweBytes(string name, byte[] headerBytes, byte[] plain)
        {
            return name == "RSA-OAEP_A256GCM"
                ? MakeA256Gcm(headerBytes, plain, 12, 32)
                : MakeA128CbcHs256(headerBytes, plain, 32);
        }

        /// <summary>方式ごとのヘッダの前半（kid の値の前まで）</summary>
        private static string HeaderPrefix(string name)
        {
            return name == "RSA-OAEP_A256GCM"
                ? "{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\",\"kid\":\"a"
                : "{\"alg\":\"RSA1_5\",\"enc\":\"A128CBC-HS256\",\"kid\":\"a";
        }

        /// <summary>
        /// ヘッダが UTF-8 として正しくない JWE は、例外にせず false と空の平文で断る（置き換え文字にして読まない）。
        /// typ の照合付きの口も同じ。同じヘッダを正しい UTF-8（é）で書けば復号できる（対照）。
        /// </summary>
        /// <param name="name">方式</param>
        [TestCase("RSA-OAEP_A256GCM")]
        [TestCase("RSA1_5_A128CBC-HS256")]
        [Basis("RFC 7516 5.2 の手順 3（ヘッダは、UTF-8 で表した、完全に有効な JSON のオブジェクトであることを確かめる）")]
        [Basis("RFC 8725 3.7（ヘッダは UTF-8 で読み、ほかの符号化を認めない）")]
        [Basis("OTR-REQ-RFC7516-5.2-3")]
        [Basis("#820")]
        public void InvalidUtf8Header_Rejected(string name)
        {
            JWE decrypter = ValidAndDecrypter(name).Item2;
            byte[] plain = new byte[] { 0x7b, 0x7d };
            string payload;

            Assert.That(decrypter.Decrypt(MakeJweBytes(name, Concat(HeaderPrefix(name), Accent(true), "\"}"), plain), out payload), Is.True, "対照（正しい UTF-8 の é）");
            Assert.That(payload, Is.EqualTo("{}"));

            string jwe = MakeJweBytes(name, Concat(HeaderPrefix(name), Accent(false), "\"}"), plain);
            bool result = true;
            payload = "x";
            Assert.DoesNotThrow(() => result = decrypter.Decrypt(jwe, out payload));
            Assert.That(result, Is.False);
            Assert.That(payload, Is.Empty);

            result = true;
            Assert.DoesNotThrow(() => result = decrypter.Decrypt(jwe, "JWT", out payload), "typ の照合付きの口");
            Assert.That(result, Is.False, "typ の照合付きの口");
        }

        /// <summary>
        /// 復号した平文が UTF-8 として正しくなければ、false と空の平文で断る（置き換え文字にして true で返さない）。
        /// 正しい UTF-8（é）の平文は、そのまま返す（対照）。
        /// </summary>
        /// <param name="name">方式</param>
        [TestCase("RSA-OAEP_A256GCM")]
        [TestCase("RSA1_5_A128CBC-HS256")]
        [Basis("RFC 8725 3.7（JWT のクレームは UTF-8 で読み、ほかの符号化を認めない）")]
        [Basis("OTR-THR-RFC8725-2.6-1")]
        [Basis("#820")]
        public void InvalidUtf8Plaintext_Rejected(string name)
        {
            JWE decrypter = ValidAndDecrypter(name).Item2;
            string header = HeaderPrefix(name) + "\"}";
            string payload;

            Assert.That(decrypter.Decrypt(MakeJweBytes(name, Encoding.UTF8.GetBytes(header), Concat("{\"a\":\"", Accent(true), "\"}")), out payload), Is.True, "対照（正しい UTF-8 の é）");
            Assert.That(payload, Is.EqualTo("{\"a\":\"\u00e9\"}"));

            string jwe = MakeJweBytes(name, Encoding.UTF8.GetBytes(header), Concat("{\"a\":\"", Accent(false), "\"}"));
            bool result = true;
            payload = "x";
            Assert.DoesNotThrow(() => result = decrypter.Decrypt(jwe, out payload));
            Assert.That(result, Is.False);
            Assert.That(payload, Is.Empty);
        }

        #endregion

        #region CEK の長さ（RFC 7516 5.2 の手順 9。#818）

        /// <summary>
        /// 復号した CEK の長さが enc（A256GCM・A128CBC-HS256）の求める 32 オクテットでなければ、断る（false と空の平文）。
        /// 長い CEK（48 オクテット）は、2026/12/15 までは先頭の 32 オクテットで復号できた。
        /// 断り方（乱数の CEK に差し替えて認証タグで失敗させる。RFC 7516 11.5）は、結果からは見分けられないので、結果だけを確かめる。
        /// </summary>
        /// <param name="cekLength">暗号化して入れる CEK の長さ（オクテット）</param>
        /// <param name="name">方式</param>
        [TestCase("RSA-OAEP_A256GCM", 48)]
        [TestCase("RSA-OAEP_A256GCM", 33)]
        [TestCase("RSA-OAEP_A256GCM", 16)]
        [TestCase("RSA1_5_A128CBC-HS256", 48)]
        [TestCase("RSA1_5_A128CBC-HS256", 33)]
        [TestCase("RSA1_5_A128CBC-HS256", 16)]
        [Basis("RFC 7516 5.2 の手順 9（CEK は、enc が求める長さと等しい）")]
        [Basis("RFC 7518 5.3（A256GCM の CEK は 256 ビット）・5.2.3（A128CBC-HS256 の CEK は 32 オクテット）")]
        [Basis("OTR-REQ-RFC7516-5.2-9")]
        [Basis("#818")]
        public void CekLength_Rejected(string name, int cekLength)
        {
            JWE decrypter = ValidAndDecrypter(name).Item2;
            string payload;

            Assert.That(decrypter.Decrypt(MakeJwe(name, null, 32), out payload), Is.True, "対照（32 オクテット）");
            Assert.That(payload, Is.EqualTo("{}"));

            payload = "x";
            string jwe = MakeJwe(name, null, cekLength);
            Assert.That(decrypter.Decrypt(jwe, out payload), Is.False);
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


        /// <summary>
        /// 暗号化した鍵の部分が空の JWE は、例外にせず false と空の平文で断る（鍵の復号の誤りとして、乱数の CEK で進めて認証タグで断る）。#878
        /// </summary>
        /// <param name="name">方式</param>
        [TestCase("RSA-OAEP_A256GCM")]
        [TestCase("RSA1_5_A128CBC-HS256")]
        [Basis("RFC 7516 11.5（暗号化した鍵の形式・長さの誤りを区別しない）")]
        [Basis("OTR-REQ-RFC7516-11.5-1")]
        [Basis("#878（GHSA-78h2-9frx-2jm8：暗号化した鍵の部分が空で、復号が落ちる）")]
        public void EmptyEncryptedKey_Rejected(string name)
        {
            Tuple<string, JWE> v = ValidAndDecrypter(name);
            string[] parts = v.Item1.Split('.');
            string payload = "x";

            Assert.That(v.Item2.Decrypt(parts[0] + "." + "." + parts[2] + "." + parts[3] + "." + parts[4], out payload), Is.False);
            Assert.That(payload, Is.Empty);
        }

        /// <summary>
        /// IV・暗号文・認証タグのどれかが空の JWE は、例外にせず false と空の平文で断る。#878
        /// </summary>
        /// <param name="name">方式</param>
        [TestCase("RSA-OAEP_A256GCM")]
        [TestCase("RSA1_5_A128CBC-HS256")]
        [Basis("RFC 7516 5.2 の手順 16（認証タグが正しくなければ、復号の結果を出さずに断る）")]
        [Basis("OTR-REQ-RFC7516-5.2-16")]
        [Basis("#878（GHSA-4w3g-jfj2-cw2q：CBC-HMAC の復号で、空のバッファを読もうとして落ちる）")]
        public void EmptyIvCiphertextOrTag_Rejected(string name)
        {
            Tuple<string, JWE> v = ValidAndDecrypter(name);

            foreach (int part in new[] { 2, 3, 4 })
            {
                string[] parts = v.Item1.Split('.');
                parts[part] = "";
                string payload = "x";

                Assert.That(v.Item2.Decrypt(string.Join(".", parts), out payload), Is.False, "空の部分：" + part);
                Assert.That(payload, Is.Empty);
            }
        }

        /// <summary>
        /// A128CBC-HS256：暗号文の最後のブロックを変えて詰め物（PKCS#7）を崩した JWE も、認証タグで断る（false と空の平文。例外にしない）。
        /// 認証タグを先に確かめ、合わなければ復号しないので、詰め物の誤りは外から見えない。#878
        /// </summary>
        [Test]
        [Basis("RFC 7518 5.2.2.2（認証タグを確かめ、合わなければ復号せずに断る）")]
        [Basis("OTR-REQ-RFC7516-5.2-16")]
        [Basis("#878（GHSA-jfmq-4g4m-99rh・GHSA-58f5-hfqc-jgch：詰め物の誤りが外から見え、暗号文を解かれる）")]
        public void CbcHmac_PaddingBroken_Rejected()
        {
            Tuple<string, JWE> v = ValidAndDecrypter("RSA1_5_A128CBC-HS256");
            string[] parts = v.Item1.Split('.');
            byte[] ciphertext = CustomEncode.FromBase64UrlString(parts[3]);
            ciphertext[ciphertext.Length - 1] ^= 0x01;
            parts[3] = B64(ciphertext);
            string payload = "x";

            Assert.That(v.Item2.Decrypt(string.Join(".", parts), out payload), Is.False);
            Assert.That(payload, Is.Empty);
        }

        /// <summary>
        /// 鍵の復号（DecryptKey）が例外を投げても、その場で断らず、enc の求める長さの乱数の CEK で本文の復号まで進め、
        /// 認証タグで断る（false と空の平文）。2026/12/15 までは、その場で false にしていた（#819）。
        /// 例外は、RSA1_5 の詰め物の誤りなどに当たる。どの入力で例外になるかは暗号の実装（OS）で違うので、派生で投げさせる。
        /// </summary>
        /// <param name="name">方式</param>
        [TestCase("RSA-OAEP_A256GCM")]
        [TestCase("RSA1_5_A128CBC-HS256")]
        [Basis("RFC 7516 11.5（暗号化した鍵の詰め物の誤りを区別しないよう、乱数の CEK を生成して進めることを勧める）")]
        [Basis("OTR-REQ-RFC7516-11.5-1")]
        [Basis("#819")]
        public void DecryptKeyError_ProceedsWithRandomCek(string name)
        {
            string valid = ValidAndDecrypter(name).Item1;
            RSAParameters key = name == "RSA-OAEP_A256GCM" ? A1Key() : new RsaPrivateKeyConverter().JwkToParam(A2Jwk);
            ISpyJwe spy = name == "RSA-OAEP_A256GCM"
                ? (ISpyJwe)new SpyRsaOaep(key)
                : new SpyRsa15(key);
            string payload;

            Assert.That(((JWE)spy).Decrypt(valid, out payload), Is.True, "対照（鍵の復号が通る）");
            Assert.That(spy.BodyCekLength, Is.EqualTo(32), "対照");

            spy.ThrowOnDecryptKey = true;
            spy.BodyCekLength = -1;
            payload = "x";
            Assert.That(((JWE)spy).Decrypt(valid, out payload), Is.False);
            Assert.That(payload, Is.Empty);
            Assert.That(spy.BodyCekLength, Is.EqualTo(32), "本文の復号まで、enc の長さの CEK で進んだ");
        }

        /// <summary>鍵の復号で例外を投げさせ、本文の復号に渡った CEK の長さを記録する JWE</summary>
        private interface ISpyJwe
        {
            /// <summary>true なら、鍵の復号で例外を投げる</summary>
            bool ThrowOnDecryptKey { get; set; }

            /// <summary>本文の復号に渡った CEK の長さ（呼ばれていなければ -1）</summary>
            int BodyCekLength { get; set; }
        }

        /// <summary>RSA-OAEP・A256GCM の ISpyJwe</summary>
        private sealed class SpyRsaOaep : JWE_RsaOaepAesGcm_Param, ISpyJwe
        {
            public SpyRsaOaep(RSAParameters key) : base(EnumASymmetricAlgorithm.RsaCng, key) { }

            public bool ThrowOnDecryptKey { get; set; }

            public int BodyCekLength { get; set; } = -1;

            protected override byte[] DecryptKey(byte[] data)
            {
                if (this.ThrowOnDecryptKey) { throw new CryptographicException("test"); }
                return base.DecryptKey(data);
            }

            protected override byte[] DecryptBody(byte[] cekBytes, byte[] ivBytes, byte[] aadBytes, AeadResult aeadResult)
            {
                this.BodyCekLength = cekBytes.Length;
                return base.DecryptBody(cekBytes, ivBytes, aadBytes, aeadResult);
            }
        }

        /// <summary>RSA1_5・A128CBC-HS256 の ISpyJwe</summary>
        private sealed class SpyRsa15 : JWE_Rsa15A128CbcHS256_Param, ISpyJwe
        {
            public SpyRsa15(RSAParameters key) : base(EnumASymmetricAlgorithm.RsaCng, key) { }

            public bool ThrowOnDecryptKey { get; set; }

            public int BodyCekLength { get; set; } = -1;

            protected override byte[] DecryptKey(byte[] data)
            {
                if (this.ThrowOnDecryptKey) { throw new CryptographicException("test"); }
                return base.DecryptKey(data);
            }

            protected override byte[] DecryptBody(byte[] cekBytes, byte[] ivBytes, byte[] aadBytes, AeadResult aeadResult)
            {
                this.BodyCekLength = cekBytes.Length;
                return base.DecryptBody(cekBytes, ivBytes, aadBytes, aeadResult);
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

        #region 平文をバイト列で扱う口（RFC 7516 1・5.1。#826）

        /// <summary>UTF-8 として正しくないバイト列（0xFF・0xC3 0x28・NUL・孤立した続きのバイト）</summary>
        private static readonly byte[] NotUtf8 = new byte[] { 0xFF, 0x00, 0xC3, 0x28, 0x80, 0x41, 0xFE };

        /// <summary>方式ごとの、暗号化と復号の組（RFC 7516 付録 A.1・A.2 の鍵）</summary>
        private static JWE MakeCodec(string name)
        {
            return name == "RSA-OAEP_A256GCM"
                ? (JWE)new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, A1Key())
                : new JWE_Rsa15A128CbcHS256_Param(EnumASymmetricAlgorithm.RsaCng, new RsaPrivateKeyConverter().JwkToParam(A2Jwk));
        }

        /// <summary>
        /// 任意のバイト列（UTF-8 として正しくないもの・空・長いもの）を、Create(byte[]) で作り Decrypt(…, out byte[]) で戻すと、元と一致する。
        /// 文字列の口は、UTF-8 として正しくない平文を、従来どおり断る（#820）。
        /// </summary>
        /// <param name="name">方式</param>
        [TestCase("RSA-OAEP_A256GCM")]
        [TestCase("RSA1_5_A128CBC-HS256")]
        [Basis("RFC 7516 1（任意のオクテット列を暗号化する）・5.1 の手順 11（平文はオクテット列 M）・5.2（復号）")]
        [Basis("RFC 7516 5.2 の手順 3・RFC 8725 3.7（文字列の口は UTF-8 として正しくない平文を断る。#820）")]
        public void Bytes_RoundTrip(string name)
        {
            JWE jwe = MakeCodec(name);
            byte[] large = new byte[4099];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(large);
            }

            foreach (byte[] plain in new[] { NotUtf8, new byte[0], large })
            {
                string token = jwe.Create(plain);

                byte[] decrypted;
                Assert.That(jwe.Decrypt(token, out decrypted), Is.True);
                Assert.That(decrypted, Is.EqualTo(plain));

                Assert.That(jwe.Decrypt(token, (string)null, out decrypted), Is.True, "typ を照合しない版");
                Assert.That(decrypted, Is.EqualTo(plain));
            }

            string notUtf8Token = jwe.Create(NotUtf8);
            string payloadJson;
            Assert.That(jwe.Decrypt(notUtf8Token, out payloadJson), Is.False, "文字列の口は、UTF-8 として正しくない平文を断る（#820）");
            Assert.That(payloadJson, Is.Empty);
        }

        /// <summary>文字列の口で作った JWE は、バイト列の口で UTF-8 のバイト列として戻り、その逆も同じ。</summary>
        /// <param name="name">方式</param>
        [TestCase("RSA-OAEP_A256GCM")]
        [TestCase("RSA1_5_A128CBC-HS256")]
        [Basis("RFC 7516 5.1 の手順 11（平文はオクテット列）、設計（JWE.Create(string) の remarks：文字列を UTF-8 にしたバイト列を、Create(byte[]) と同じ道で暗号化する）")]
        public void StringAndBytes_SamePlaintext(string name)
        {
            JWE jwe = MakeCodec(name);
            const string json = "{\"sub\":\"日本語\"}";
            byte[] utf8 = Encoding.UTF8.GetBytes(json);

            byte[] decrypted;
            Assert.That(jwe.Decrypt(jwe.Create(json), out decrypted), Is.True);
            Assert.That(decrypted, Is.EqualTo(utf8));

            string payloadJson;
            Assert.That(jwe.Decrypt(jwe.Create(utf8), out payloadJson), Is.True);
            Assert.That(payloadJson, Is.EqualTo(json));
        }

        /// <summary>別の実装が作った JWE（RFC 7516 付録 A.1・A.2）を、バイト列の口で復号すると、付録の平文のオクテット列になる。</summary>
        [Test]
        [Basis("RFC 7516 付録 A.1.7・A.2.7（JWE）と A.1・A.2 の冒頭（平文のオクテット列）")]
        public void Rfc7516_DecryptBytes()
        {
            byte[] plain;

            Assert.That(MakeCodec("RSA-OAEP_A256GCM").Decrypt(A1Jwe, out plain), Is.True);
            Assert.That(plain, Is.EqualTo(Encoding.ASCII.GetBytes("The true sign of intelligence is not knowledge but imagination.")));

            Assert.That(MakeCodec("RSA1_5_A128CBC-HS256").Decrypt(A2Jwe, out plain), Is.True);
            Assert.That(plain, Is.EqualTo(Encoding.ASCII.GetBytes("Live long and prosper.")));

            // 付録の JWE には typ が無い。期待する typ を渡せば、ヘッダに typ が無いので断る（文字列の口と同じ。#615）
            Assert.That(MakeCodec("RSA-OAEP_A256GCM").Decrypt(A1Jwe, JwtConst.JWT, out plain), Is.False);
            Assert.That(plain, Is.Empty);
        }

        /// <summary>
        /// バイト列の口も、文字列の口と同じく、形の崩れ・crit・zip・CEK の長さ・認証タグの誤りを断る（同じ確かめの道を通る）。
        /// </summary>
        /// <param name="name">方式</param>
        [TestCase("RSA-OAEP_A256GCM")]
        [TestCase("RSA1_5_A128CBC-HS256")]
        [Basis("RFC 7516 5.2 の手順 1・2（Compact Serialization の形）・4.1.13（crit）・4.1.3（zip）・5.2 の手順 9（CEK の長さ）・5.2 の手順 14・16（認証タグ）")]
        [Basis("OTR-REQ-RFC7516-5.2-1")]
        [Basis("OTR-REQ-RFC7516-4.1.13-1")]
        [Basis("OTR-REQ-RFC7516-4.1.3-1")]
        [Basis("OTR-REQ-RFC7516-5.2-9")]
        public void Bytes_RejectedLikeString(string name)
        {
            JWE jwe = MakeCodec(name);
            bool gcm = name == "RSA-OAEP_A256GCM";
            string valid = jwe.Create(NotUtf8);
            string[] parts = valid.Split('.');

            string critHeader = gcm
                ? "{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\",\"crit\":[\"urn:example:x\"],\"urn:example:x\":1}"
                : "{\"alg\":\"RSA1_5\",\"enc\":\"A128CBC-HS256\",\"crit\":[\"urn:example:x\"],\"urn:example:x\":1}";
            string crit = gcm ? MakeA256Gcm(critHeader, NotUtf8) : MakeA128CbcHs256(critHeader, NotUtf8);

            byte[] tagBytes = CustomEncode.FromBase64UrlString(parts[4]);
            tagBytes[0] ^= 0x01;

            string[] rejected =
            {
                valid + ".AAAA",                                      // 6 つの部分
                crit,                                                 // 理解できない crit
                MakeJwe(name, "\"DEF\"", 32),                         // zip
                MakeJwe(name, null, 48),                              // CEK が長い
                parts[0] + "." + parts[1] + "." + parts[2] + "." + parts[3] + "." + B64(tagBytes), // 認証タグの誤り
            };

            foreach (string token in rejected)
            {
                byte[] plain;
                Assert.That(jwe.Decrypt(token, out plain), Is.False, token);
                Assert.That(plain, Is.Empty);

                string payloadJson;
                Assert.That(jwe.Decrypt(token, out payloadJson), Is.False, "文字列の口も断る");
            }
        }

        /// <summary>バイト列の口でも、typ を照合する版は、文字列の口と同じ規則で照合する。</summary>
        [Test]
        [Basis("RFC 7516 4.1.11・RFC 7515 4.1.9（typ の比べ方）、設計（JWE.Decrypt(jwtString, typ, out payload) の remarks）")]
        public void Bytes_Typ()
        {
            JWE jwe = MakeCodec("RSA-OAEP_A256GCM");
            string token = jwe.Create(NotUtf8); // typ は初期値の JWT

            byte[] plain;
            Assert.That(jwe.Decrypt(token, "jwt", out plain), Is.True, "大文字・小文字を区別しない");
            Assert.That(plain, Is.EqualTo(NotUtf8));

            Assert.That(jwe.Decrypt(token, JwtConst.AT_JWT, out plain), Is.False);
            Assert.That(plain, Is.Empty);
        }

        /// <summary>
        /// ヘッダの cty は、既定では出さない（作る JWE の形は変わらない）。設定すれば出し、typ を null にすれば typ を出さない。
        /// 復号の口は cty を見ないので、文字列でない cty も、従来どおり無視して復号する。
        /// </summary>
        [Test]
        [Basis("RFC 7516 4.1.11（typ）・4.1.12（cty。どちらも任意）、RFC 7516 4（分からない・使わないヘッダは無視する）")]
        [Basis("設計（JWE_Header.cty・typ の remarks：既定の cty は null で出さない、typ を null にすれば出さない）")]
        public void Header_Cty()
        {
            JWE jwe = MakeCodec("RSA-OAEP_A256GCM");
            string headerJson = Encoding.UTF8.GetString(CustomEncode.FromBase64UrlString(jwe.Create(NotUtf8).Split('.')[0]));
            Assert.That(headerJson, Is.EqualTo("{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\",\"typ\":\"JWT\"}"));

            jwe.JWEHeader.typ = null;
            jwe.JWEHeader.cty = "example";
            string token = jwe.Create(NotUtf8);
            headerJson = Encoding.UTF8.GetString(CustomEncode.FromBase64UrlString(token.Split('.')[0]));
            Assert.That(headerJson, Is.EqualTo("{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\",\"cty\":\"example\"}"));

            byte[] plain;
            Assert.That(jwe.Decrypt(token, out plain), Is.True);
            Assert.That(plain, Is.EqualTo(NotUtf8));

            string objectCty = MakeA256Gcm("{\"alg\":\"RSA-OAEP\",\"enc\":\"A256GCM\",\"cty\":{\"x\":1}}", NotUtf8);
            Assert.That(jwe.Decrypt(objectCty, out plain), Is.True, "文字列でない cty でも、読み込みで例外にしない");
            Assert.That(plain, Is.EqualTo(NotUtf8));
        }

        /// <summary>バイト列の口に null を渡せば ArgumentNullException。</summary>
        [Test]
        [Basis("設計（JWE.Create(byte[]) は null を受けない）")]
        public void Create_NullBytes_Throws()
        {
            Assert.That(() => MakeCodec("RSA-OAEP_A256GCM").Create((byte[])null), Throws.TypeOf<ArgumentNullException>());
        }

        #endregion
    }
}
