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
//* クラス名        ：JoseKeyLengthTests
//* クラス日本語名  ：JWS・JWE が、仕様より短い鍵を、作るときに断ることの単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/15  玄人 幸道         新規作成（#816）
//*  2026/12/31  玄人 幸道         ROCA（CVE-2017-15361）の弱い RSA 鍵を断るテストを追加（#885）
//*  2027/01/01  玄人 幸道         空の HMAC 鍵と、公開鍵の JWK を HMAC の鍵にするのを断るテストを追加（#878）
//*  2027/01/01  玄人 幸道         16384 ビットより長い RSA の JWK から検証器を作らないこと・BOM の付いた公開鍵の JWK を HMAC の鍵にしないことのテストを足した（#878）
//**********************************************************************************

using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestPublic.Security.Jwt
{
    /// <summary>JWS・JWE が、仕様より短い鍵を、作るときに断ることの単体テスト（#816）</summary>
    /// <remarks>
    /// HMAC の鍵はハッシュの出力以上（RFC 7518 3.2）、RSA の鍵は 2048 ビット以上（3.3・3.5・4.2・4.3）。
    /// 短ければ、署名器・検証器・JWE のコンストラクタが ArgumentException を投げる。ちょうどの長さは通る。
    /// </remarks>
    [TestFixture]
    public class JoseKeyLengthTests
    {
        #region HMAC

        /// <summary>HMAC の鍵が、ハッシュの出力より 1 バイト短ければ断り、ちょうどなら通る（鍵から作る版・JWK から作る版）。</summary>
        [TestCase("HS256", 32)]
        [TestCase("HS384", 48)]
        [TestCase("HS512", 64)]
        [Basis("RFC 7518 3.2（ハッシュの出力と同じ長さ以上の鍵を使わなければならない。HS256 なら 256 ビット）")]
        [Basis("OTR-REQ-RFC7518-3.2-2")]
        [Basis("#816")]
        public void Hmac_ShortKey_Throws(string alg, int min)
        {
            Assert.That(JwsFactory.GetMinHmacKeyBytes(alg), Is.EqualTo(min));

            Func<byte[], JWS_HMACSHA> fromKey = k =>
                alg == "HS256" ? (JWS_HMACSHA)new JWS_HS256(k) : alg == "HS384" ? (JWS_HMACSHA)new JWS_HS384(k) : new JWS_HS512(k);
            Func<string, JWS_HMACSHA> fromJwk = j =>
                alg == "HS256" ? (JWS_HMACSHA)new JWS_HS256(j) : alg == "HS384" ? (JWS_HMACSHA)new JWS_HS384(j) : new JWS_HS512(j);
            Func<int, string> jwk = n =>
                "{\"kty\":\"oct\",\"use\":\"sig\",\"alg\":\"" + alg + "\",\"k\":\"" + CustomEncode.ToBase64UrlString(new byte[n]) + "\"}";

            ArgumentException e = Assert.Throws<ArgumentException>(() => fromKey(new byte[min - 1]), "鍵：1 バイト短い");
            Assert.That(e.ParamName, Is.EqualTo("key"));
            Assert.Throws<ArgumentException>(() => fromKey(null), "鍵：null");
            e = Assert.Throws<ArgumentException>(() => fromJwk(jwk(min - 1)), "JWK：1 バイト短い");
            Assert.That(e.ParamName, Is.EqualTo("jwkString"));

            JWS_HMACSHA ok = fromKey(new byte[min]);
            Assert.That(ok.Verify(ok.Create("{\"sub\":\"nunit\"}")), Is.True, "鍵：ちょうど");
            Assert.That(fromJwk(jwk(min)).Verify(ok.Create("{\"sub\":\"nunit\"}")), Is.True, "JWK：ちょうど");
        }

        /// <summary>
        /// HMAC の鍵が空なら断る（鍵から作る版・JWK の k が空の文字列）。
        /// 公開鍵の JWK（RSA・EC）・JWK Set を HMAC の鍵として渡しても断る（kty が oct でない）。
        /// </summary>
        [TestCase("HS256")]
        [TestCase("HS384")]
        [TestCase("HS512")]
        [Basis("RFC 7518 3.2（ハッシュの出力と同じ長さ以上の鍵を使わなければならない）")]
        [Basis("RFC 7517 4.1（kty は鍵の型。HMAC の鍵は oct。RFC 7518 6.4）")]
        [Basis("OTR-REQ-RFC7518-3.2-2")]
        [Basis("#878（空の HMAC 鍵：GHSA-8m4g-j4wp-wgcg・GHSA-9j54-fg26-wv3r・GHSA-pxh4-856f-4h89・GHSA-c32j-vqhx-rx3x。公開鍵を HMAC の鍵に：GHSA-xgmm-8j9v-c9wx・GHSA-w2cx-738m-mc7w・GHSA-r6x4-923q-g947）")]
        public void Hmac_EmptyKeyOrPublicKeyJwk_Throws(string alg)
        {
            Func<byte[], JWS_HMACSHA> fromKey = k =>
                alg == "HS256" ? (JWS_HMACSHA)new JWS_HS256(k) : alg == "HS384" ? (JWS_HMACSHA)new JWS_HS384(k) : new JWS_HS512(k);
            Func<string, JWS_HMACSHA> fromJwk = j =>
                alg == "HS256" ? (JWS_HMACSHA)new JWS_HS256(j) : alg == "HS384" ? (JWS_HMACSHA)new JWS_HS384(j) : new JWS_HS512(j);

            Assert.Throws<ArgumentException>(() => fromKey(new byte[0]), "鍵：空");
            Assert.Throws<ArgumentException>(() => fromJwk("{\"kty\":\"oct\",\"k\":\"\"}"), "JWK：k が空");

            using (RSA rsa = RSA.Create(2048))
            using (ECDsa ec = ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                string rsaJwk = new RsaPublicKeyConverter().ParamToJwk(rsa.ExportParameters(false));
                string ecJwk = new EccPublicKeyConverter().ParamToJwk(ec.ExportParameters(false));

                Assert.Throws<ArgumentException>(() => fromJwk(rsaJwk), "公開鍵の JWK：RSA");
                Assert.Throws<ArgumentException>(() => fromJwk(ecJwk), "公開鍵の JWK：EC");
                Assert.Throws<ArgumentException>(() => fromJwk("{\"keys\":[" + rsaJwk + "]}"), "JWK Set");
                // BOM で始まる JWK は、JSON として読めず、例外になる（例外の型は JSON の読み手のもの。HMAC の鍵として受けないことだけを見る）
                Assert.That(() => fromJwk("\uFEFF" + rsaJwk), Throws.Exception, "公開鍵の JWK の前に BOM（GHSA-r6x4-923q-g947）");
            }
        }

        #endregion

        #region RSA

        /// <summary>
        /// 16384 ビットより長い RSA の法の JWK からは、検証器を作らない（null。.NET の RSA が読み込みで断る）。
        /// 相手が選ぶ鍵（DPoP の証明のヘッダの jwk など）で、検証に時間をかけさせないため。#878
        /// </summary>
        [Test]
        [Observation("上限は .NET の RSA（Windows の CNG・Linux の OpenSSL）が決める。部品の約束ではない（#878 で、Windows で確かめた）")]
        [Basis("#878（GHSA-mgcc-cww5-fp2q：大きな RSA の鍵の JWK で、CPU を使わせる）")]
        public void Rsa_HugeModulusJwk_NotUsable()
        {
            byte[] n = new byte[16392 / 8];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(n);
            }
            n[0] |= 0x80;
            n[n.Length - 1] |= 0x01;

            JObject jwk = new JObject
            {
                ["kty"] = "RSA",
                ["n"] = CustomEncode.ToBase64UrlString(n),
                ["e"] = "AQAB"
            };

            Assert.That(JwsFactory.CreateFromJwk("RS256", jwk), Is.Null);
        }

        /// <summary>RSAParameters から作る JWS（RS*・PS*）と JWE（RSA1_5・RSA-OAEP）は、1024 ビットの鍵を断り、2048 ビットなら通る。</summary>
        [Test]
        [Basis("RFC 7518 3.3（RS256・RS384・RS512 は 2048 ビット以上の鍵を使わなければならない）")]
        [Basis("RFC 7518 3.5（PS256・PS384・PS512 も同じ）")]
        [Basis("RFC 7518 4.2（RSA1_5 も同じ）・4.3（RSA-OAEP も同じ）")]
        [Basis("OTR-REQ-RFC7518-3.3-2")]
        [Basis("OTR-REQ-RFC7518-4.2-1")]
        [Basis("#816")]
        public void Rsa_Param_ShortKey_Throws()
        {
            Func<RSAParameters, object>[] ctors = new Func<RSAParameters, object>[]
            {
                p => new JWS_RS256_Param(p), p => new JWS_RS384_Param(p), p => new JWS_RS512_Param(p),
                p => new JWS_PS256_Param(p), p => new JWS_PS384_Param(p), p => new JWS_PS512_Param(p),
                p => new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, p),
                p => new JWE_Rsa15A128CbcHS256_Param(EnumASymmetricAlgorithm.RsaCng, p),
            };

            using (RSA shortKey = RSA.Create(1024))
            using (RSA okKey = RSA.Create(2048))
            {
                RSAParameters shortParam = shortKey.ExportParameters(true);
                RSAParameters okParam = okKey.ExportParameters(true);

                for (int i = 0; i < ctors.Length; i++)
                {
                    ArgumentException e = Assert.Throws<ArgumentException>(() => ctors[i](shortParam), "1024 ビット：" + i);
                    Assert.That(e.ParamName, Is.EqualTo("param"));
                    Assert.DoesNotThrow(() => ctors[i](okParam), "2048 ビット：" + i);
                }
            }
        }

        /// <summary>XML の鍵から作る JWS（RS*）は、1024 ビットの鍵を断り、2048 ビットなら通る。</summary>
        [Test]
        [Basis("RFC 7518 3.3（RS256・RS384・RS512 は 2048 ビット以上の鍵を使わなければならない）")]
        [Basis("OTR-REQ-RFC7518-3.3-2")]
        [Basis("#816")]
        public void Rsa_Xml_ShortKey_Throws()
        {
            Func<string, object>[] ctors = new Func<string, object>[]
            {
                x => new JWS_RS256_XML(x), x => new JWS_RS384_XML(x), x => new JWS_RS512_XML(x),
            };

            using (RSA shortKey = RSA.Create(1024))
            using (RSA okKey = RSA.Create(2048))
            {
                foreach (Func<string, object> ctor in ctors)
                {
                    ArgumentException e = Assert.Throws<ArgumentException>(() => ctor(shortKey.ToXmlString(false)), "1024 ビット");
                    Assert.That(e.ParamName, Is.EqualTo("xmlKey"));
                    Assert.DoesNotThrow(() => ctor(okKey.ToXmlString(false)), "2048 ビット");
                }
            }
        }

        /// <summary>証明書から作る JWS（RS*・PS*）と JWE は、1024 ビットの鍵の証明書を断り、2048 ビットなら通る。</summary>
        [Test]
        [Basis("RFC 7518 3.3・3.5（RS*・PS* は 2048 ビット以上の鍵を使わなければならない）")]
        [Basis("RFC 7518 4.2・4.3（RSA1_5・RSA-OAEP も同じ）")]
        [Basis("OTR-REQ-RFC7518-3.3-2")]
        [Basis("OTR-REQ-RFC7518-4.2-1")]
        [Basis("#816")]
        public void Rsa_X509_ShortKey_Throws()
        {
            Func<string, object>[] ctors = new Func<string, object>[]
            {
                f => new JWS_RS256_X509(f, ""), f => new JWS_RS384_X509(f, ""), f => new JWS_RS512_X509(f, ""),
                f => new JWS_PS256_X509(f, ""), f => new JWS_PS384_X509(f, ""), f => new JWS_PS512_X509(f, ""),
                f => new JWE_RsaOaepAesGcm_X509(f, ""), f => new JWE_Rsa15A128CbcHS256_X509(f, ""),
            };

            string shortCer = JoseKeyLengthTests.WriteSelfSignedCer(1024);
            string okCer = JoseKeyLengthTests.WriteSelfSignedCer(2048);

            try
            {
                for (int i = 0; i < ctors.Length; i++)
                {
                    ArgumentException e = Assert.Throws<ArgumentException>(() => ctors[i](shortCer), "1024 ビット：" + i);
                    Assert.That(e.ParamName, Is.EqualTo("certificateFilePath"));
                    Assert.DoesNotThrow(() => ctors[i](okCer), "2048 ビット：" + i);
                }
            }
            finally
            {
                File.Delete(shortCer);
                File.Delete(okCer);
            }
        }

        /// <summary>
        /// JwsFactory の、自分の鍵から作る口（CreateFromRsaParameters・CreateFromPrivateJwk・CreateFromCertificate）は、
        /// 1024 ビットの鍵を例外で断る。外から来る JWK を読む口（CreateFromJwk）は、例外にせず null を返す。
        /// </summary>
        /// <param name="alg">alg</param>
        [TestCase("RS256")]
        [TestCase("PS512")]
        [Basis("RFC 7518 3.3・3.5（RS*・PS* は 2048 ビット以上の鍵を使わなければならない）")]
        [Basis("OTR-REQ-RFC7518-3.3-2")]
        [Basis("#816")]
        public void JwsFactory_ShortRsaKey(string alg)
        {
            using (RSA shortKey = RSA.Create(1024))
            using (RSA okKey = RSA.Create(2048))
            {
                RsaPrivateKeyConverter conv = new RsaPrivateKeyConverter();
                JObject shortJwk = JObject.Parse(conv.ParamToJwk(shortKey.ExportParameters(true)));
                JObject okJwk = JObject.Parse(conv.ParamToJwk(okKey.ExportParameters(true)));

                Assert.Throws<ArgumentException>(() => JwsFactory.CreateFromRsaParameters(alg, shortKey.ExportParameters(true)), "CreateFromRsaParameters");
                Assert.Throws<ArgumentException>(() => JwsFactory.CreateFromPrivateJwk(alg, shortJwk), "CreateFromPrivateJwk");
                Assert.That(JwsFactory.CreateFromJwk(alg, JwkOperator.ToPublic(shortJwk)), Is.Null, "CreateFromJwk");

                Assert.That(JwsFactory.CreateFromRsaParameters(alg, okKey.ExportParameters(true)), Is.Not.Null);
                Assert.That(JwsFactory.CreateFromPrivateJwk(alg, okJwk), Is.Not.Null);
                Assert.That(JwsFactory.CreateFromJwk(alg, JwkOperator.ToPublic(okJwk)), Is.Not.Null);
            }

            string shortCer = JoseKeyLengthTests.WriteSelfSignedCer(1024);
            try
            {
                Assert.Throws<ArgumentException>(() => JwsFactory.CreateFromCertificate(alg, shortCer), "CreateFromCertificate");
            }
            finally
            {
                File.Delete(shortCer);
            }
        }

        /// <summary>自己署名の証明書（公開鍵だけの .cer）を、一時ファイルに書き出す</summary>
        /// <param name="bits">RSA の鍵のビット数</param>
        /// <returns>ファイルのパス</returns>
        private static string WriteSelfSignedCer(int bits)
        {
            string path = Path.Combine(Path.GetTempPath(), "jose_keylength_" + bits + "_" + Guid.NewGuid().ToString("N") + ".cer");

            using (RSA rsa = RSA.Create(bits))
            {
                CertificateRequest req = new CertificateRequest(
                    "CN=JoseKeyLengthTests", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

                using (X509Certificate2 cert = req.CreateSelfSigned(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(1)))
                {
                    File.WriteAllBytes(path, cert.Export(X509ContentType.Cert));
                }
            }

            return path;
        }

        #endregion

        #region ROCA（#885）

        /// <summary>Wycheproof の ROCA の鍵（json_web_key_test の jws_rsa_roca_key）の、秘密鍵の JWK を読む</summary>
        /// <returns>秘密鍵の JWK</returns>
        private static JObject ReadRocaPrivateJwk()
        {
            string path = Path.Combine(
                Path.GetDirectoryName(typeof(JoseKeyLengthTests).Assembly.Location), "Security", "Jwt", "Wycheproof", "json_web_key_test.json");

            foreach (JObject group in JObject.Parse(File.ReadAllText(path))["testGroups"])
            {
                if ((string)group["comment"] == "jws_rsa_roca_key")
                {
                    return (JObject)group["private"]["keys"][0];
                }
            }

            throw new InvalidOperationException("jws_rsa_roca_key が見つからない");
        }

        /// <summary>
        /// ROCA の弱い RSA 鍵（2049 ビット。長さは足りる）を、見分けて断る：
        /// IsRocaVulnerable が true、HasAcceptableKeyLength（JWK・RSAParameters）が false、
        /// 検証器を作る口は null、署名器を作る口は ArgumentException。
        /// </summary>
        [Test]
        [Basis("CVE-2017-15361（ROCA。Infineon の RSALib が作った RSA 鍵は、公開鍵から秘密鍵を求められる）")]
        [Basis("Wycheproof：json_web_key_test の tcId 7・json_web_crypto_test の tcId 46（rejectsKeyWithRocaVulnerability。invalid）")]
        [Basis("設計：JwsFactory.IsRocaVulnerable・HasAcceptableKeyLength・RequireAcceptableKeyLength の remarks")]
        public void Roca_WycheproofKey_Rejected()
        {
            JObject priv = JoseKeyLengthTests.ReadRocaPrivateJwk();
            JObject pub = JwkOperator.ToPublic(priv);
            byte[] n = CustomEncode.FromBase64UrlString((string)pub["n"]);
            RSAParameters param = new RsaPrivateKeyConverter().JwkToParam(priv.ToString());

            Assert.That(n.Length * 8, Is.GreaterThanOrEqualTo(JwsFactory.MinRsaKeyBits), "長さは足りる");
            Assert.That(JwsFactory.IsRocaVulnerable(n), Is.True, "IsRocaVulnerable");
            Assert.That(JwsFactory.HasAcceptableKeyLength(pub), Is.False, "HasAcceptableKeyLength(JObject)");
            Assert.That(JwsFactory.HasAcceptableKeyLength(param), Is.False, "HasAcceptableKeyLength(RSAParameters)");
            Assert.That(JwsFactory.CreateFromJwk("RS256", pub), Is.Null, "CreateFromJwk");

            // この秘密鍵のパラメタは、.NET の RSA（Windows の CSP・CNG）が読めない（CryptographicException。法が 2049 ビットで、ほかの値の長さが合わない）。
            // 部品の確かめ（RequireAcceptableKeyLength）を通すため、公開鍵のパラメタで作る（読み込みは通り、確かめで断る）
            RSAParameters pubParam = new RSAParameters() { Modulus = param.Modulus, Exponent = param.Exponent };
            Assert.Throws<ArgumentException>(() => JwsFactory.CreateFromRsaParameters("RS256", pubParam), "CreateFromRsaParameters");
            Assert.Throws<ArgumentException>(() => new JWS_RS256_Param(pubParam), "JWS_RS256_Param");
            Assert.Throws<ArgumentException>(() => new JWS_PS256_Param(pubParam), "JWS_PS256_Param");
            Assert.Throws<ArgumentException>(() => new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, pubParam), "JWE_RsaOaepAesGcm_Param");
        }

        /// <summary>正しく作った RSA 鍵（2048・3072 ビット）は、ROCA の鍵と見分けない。null・空も false。</summary>
        [Test]
        [Observation("正しく作った鍵が当たる確率がきわめて小さいことは、乱数の鍵で数本を確かめた（証明ではない）")]
        public void Roca_GeneratedKeys_NotRejected()
        {
            for (int i = 0; i < 10; i++)
            {
                using (RSA rsa = RSA.Create(i % 2 == 0 ? 2048 : 3072))
                {
                    RSAParameters param = rsa.ExportParameters(false);
                    Assert.That(JwsFactory.IsRocaVulnerable(param.Modulus), Is.False);
                    Assert.That(JwsFactory.HasAcceptableKeyLength(param), Is.True);
                }
            }

            Assert.That(JwsFactory.IsRocaVulnerable(null), Is.False);
            Assert.That(JwsFactory.IsRocaVulnerable(new byte[0]), Is.False);
        }

        #endregion
    }
}
