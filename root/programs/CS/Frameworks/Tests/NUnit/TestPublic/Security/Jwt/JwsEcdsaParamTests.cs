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
//* クラス名        ：JwsEcdsaParamTests
//* クラス日本語名  ：JWS_ES256 / ES384 / ES512 の _Param / _X509 の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/18  玄人 幸道         新規作成（カバレッジの拡充）
//*  2026/10/18  玄人 幸道         生成した秘密鍵を取り出すケースを追加（#627）
//*  2026/10/30  玄人 幸道         期待値の根拠（Basis）を付けた（#640）
//*  2026/12/02  玄人 幸道         OS の扱い（Windows は CNG、Linux は OpenSSL、それ以外は例外）を、3 つの alg で揃えたことのテストを足した（#729。Linux でも回る）
//**********************************************************************************

using System;
using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestPublic.Security.Jwt
{
    /// <summary>JWS_ES256 / ES384 / ES512 の _Param / _X509 の単体テスト</summary>
    /// <remarks>
    /// _Param は Windows では CNG、Linux では OpenSSL（net10.0 のみ）で署名する（Public/Security/ANALYSIS.md 3.1 節）。
    /// ここは Windows で回す。署名は乱数を含むので、「作って検証できる」「改ざんすると失敗する」を確かめる。
    /// </remarks>
    [TestFixture]
    [Platform("Win")]
    public class JwsEcdsaParamTests
    {
        /// <summary>ペイロード</summary>
        private const string Payload = "{\"sub\":\"nunit\"}";

        /// <summary>JWT のペイロード部を書き換える。</summary>
        private static string Tamper(string jwt)
        {
            string[] parts = jwt.Split('.');
            parts[1] = CustomEncode.ToBase64UrlString(Encoding.UTF8.GetBytes("{\"sub\":\"evil\"}"));
            return string.Join(".", parts);
        }

        /// <summary>ヘッダの alg</summary>
        private static string AlgOf(string jwt)
        {
            return (string)JObject.Parse(Encoding.UTF8.GetString(CustomEncode.FromBase64UrlString(jwt.Split('.')[0])))["alg"];
        }

        /// <summary>
        /// 鍵を生成した側で作り、**公開鍵の ECParameters だけを渡した側**で検証できる。alg は方式どおり。
        /// </summary>
        [Test]
        [Basis("RFC 7518 3.1・3.4（ES256 は P-256 と SHA-256 の ECDSA）")]
        [Basis("RFC 7515 5.2 の手順 8・10（署名を検証し、通らなければ無効）")]
        public void Es256_Param()
        {
            JWS_ES256_Param signer = new JWS_ES256_Param();
            string jwt = signer.Create(Payload);

            JWS_ES256_Param verifier = new JWS_ES256_Param(signer.ECDsaPublicParameters, false);
            Assert.That(AlgOf(jwt), Is.EqualTo("ES256"));
            Assert.That(verifier.Verify(jwt), Is.True);
            Assert.That(verifier.Verify(Tamper(jwt)), Is.False);
        }

        /// <summary>ES384（#595 で、SHA-384 が効くよう直した）</summary>
        [Test]
        [Basis("RFC 7518 3.1・3.4（ES384 は P-384 と SHA-384 の ECDSA）")]
        [Basis("RFC 7515 5.2 の手順 8・10（署名を検証し、通らなければ無効）")]
        [Basis("#595")]
        public void Es384_Param()
        {
            JWS_ES384_Param signer = new JWS_ES384_Param();
            string jwt = signer.Create(Payload);

            JWS_ES384_Param verifier = new JWS_ES384_Param(signer.ECDsaPublicParameters, false);
            Assert.That(AlgOf(jwt), Is.EqualTo("ES384"));
            Assert.That(verifier.Verify(jwt), Is.True);
            Assert.That(verifier.Verify(Tamper(jwt)), Is.False);
        }

        /// <summary>ES512（#595 で、SHA-512 が効くよう直した）</summary>
        [Test]
        [Basis("RFC 7518 3.1・3.4（ES512 は P-521 と SHA-512 の ECDSA）")]
        [Basis("RFC 7515 5.2 の手順 8・10（署名を検証し、通らなければ無効）")]
        [Basis("#595")]
        public void Es512_Param()
        {
            JWS_ES512_Param signer = new JWS_ES512_Param();
            string jwt = signer.Create(Payload);

            JWS_ES512_Param verifier = new JWS_ES512_Param(signer.ECDsaPublicParameters, false);
            Assert.That(AlgOf(jwt), Is.EqualTo("ES512"));
            Assert.That(verifier.Verify(jwt), Is.True);
            Assert.That(verifier.Verify(Tamper(jwt)), Is.False);
        }

        /// <summary>
        /// 外で作った秘密鍵の ECParameters を渡して署名し、公開鍵だけの側で検証できる（ES384 / ES512）。
        /// </summary>
        [Test]
        public void ImportedPrivateKey()
        {
            ECParameters p384, p521;
            using (ECDsa e = ECDsa.Create(ECCurve.NamedCurves.nistP384)) { p384 = e.ExportParameters(true); }
            using (ECDsa e = ECDsa.Create(ECCurve.NamedCurves.nistP521)) { p521 = e.ExportParameters(true); }

            string jwt384 = new JWS_ES384_Param(p384, true).Create(Payload);
            ECParameters pub384 = p384; pub384.D = null;
            Assert.That(new JWS_ES384_Param(pub384, false).Verify(jwt384), Is.True);

            string jwt512 = new JWS_ES512_Param(p521, true).Create(Payload);
            ECParameters pub521 = p521; pub521.D = null;
            Assert.That(new JWS_ES512_Param(pub521, false).Verify(jwt512), Is.True);
        }

        /// <summary>
        /// **生成した鍵の秘密鍵（ECDsaPrivateParameters）を取り出せる。** 取り出した秘密鍵で作った JWT は、元の側で検証できる。
        /// 2026/10/18 まで、Windows（CNG）では例外になった（#627。鍵が平文でのエクスポートを許していなかった）。
        /// </summary>
        [Test]
        [Basis("#627")]
        public void PrivateParameters_Exportable()
        {
            JWS_ES256_Param es256 = new JWS_ES256_Param();
            ECParameters priv256 = es256.ECDsaPrivateParameters;
            Assert.That(priv256.D, Is.Not.Null);
            Assert.That(es256.Verify(new JWS_ES256_Param(priv256, true).Create(Payload)), Is.True);

            JWS_ES384_Param es384 = new JWS_ES384_Param();
            Assert.That(es384.Verify(new JWS_ES384_Param(es384.ECDsaPrivateParameters, true).Create(Payload)), Is.True);

            JWS_ES512_Param es512 = new JWS_ES512_Param();
            Assert.That(es512.Verify(new JWS_ES512_Param(es512.ECDsaPrivateParameters, true).Create(Payload)), Is.True);
        }

        /// <summary>証明書（_X509）：*.pfx で作り、*.cer で検証できる（ES256 / ES384 / ES512）。</summary>
        [Test]
        public void X509()
        {
            string jwt256 = new JWS_ES256_X509(TestCertificates.EcdsaPfx256, TestCertificates.Password).Create(Payload);
            Assert.That(new JWS_ES256_X509(TestCertificates.EcdsaCer256, "").Verify(jwt256), Is.True);

            string jwt384 = new JWS_ES384_X509(TestCertificates.EcdsaPfx384, TestCertificates.Password).Create(Payload);
            Assert.That(new JWS_ES384_X509(TestCertificates.EcdsaCer384, "").Verify(jwt384), Is.True);

            string jwt512 = new JWS_ES512_X509(TestCertificates.EcdsaPfx521, TestCertificates.Password).Create(Payload);
            Assert.That(new JWS_ES512_X509(TestCertificates.EcdsaCer521, "").Verify(jwt512), Is.True);
            Assert.That(new JWS_ES512_X509(TestCertificates.EcdsaCer521, "").Verify(Tamper(jwt512)), Is.False);
        }

        /// <summary>方式の違う JWT は、署名を確かめる前に false（alg の照合）。</summary>
        [Test]
        public void DifferentAlg_False()
        {
            string jwt256 = new JWS_ES256_Param().Create(Payload);

            Assert.That(new JWS_ES384_Param().Verify(jwt256), Is.False);
        }
    }

    /// <summary>
    /// JWS_ES256 / ES384 / ES512 の _Param の、OS の扱い（#729）。
    /// Windows・Linux では、3 つの alg とも、どちらの構築子でも作れて、署名・検証・秘密鍵の取り出しができる。
    /// それ以外の OS（macOS など）では、3 つの alg とも、どちらの構築子も NotImplementedException。
    /// 上の JwsEcdsaParamTests は Windows に限っているので、こちらは OS を限らない（Linux でも回る）。
    /// </summary>
    [TestFixture]
    public class JwsEcdsaParamOsTests
    {
        /// <summary>ペイロード</summary>
        private const string Payload = "{\"sub\":\"nunit\"}";

        /// <summary>_Param が実装を持つ OS か（Windows・Linux。net48 は Windows だけ）</summary>
        private static bool IsSupportedOS()
        {
#if NETCOREAPP
            return OperatingSystem.IsWindows() || OperatingSystem.IsLinux();
#else
            return Environment.OSVersion.Platform == PlatformID.Win32NT;
#endif
        }

        /// <summary>鍵を生成する構築子</summary>
        private static JWS NewGenerated(string alg, out ECParameters privateParameters, out ECParameters publicParameters)
        {
            switch (alg)
            {
                case "ES256":
                    JWS_ES256_Param es256 = new JWS_ES256_Param();
                    privateParameters = es256.ECDsaPrivateParameters;
                    publicParameters = es256.ECDsaPublicParameters;
                    return es256;
                case "ES384":
                    JWS_ES384_Param es384 = new JWS_ES384_Param();
                    privateParameters = es384.ECDsaPrivateParameters;
                    publicParameters = es384.ECDsaPublicParameters;
                    return es384;
                default:
                    JWS_ES512_Param es512 = new JWS_ES512_Param();
                    privateParameters = es512.ECDsaPrivateParameters;
                    publicParameters = es512.ECDsaPublicParameters;
                    return es512;
            }
        }

        /// <summary>鍵を受ける構築子</summary>
        private static JWS NewImported(string alg, ECParameters param, bool isPrivate)
        {
            switch (alg)
            {
                case "ES256": return new JWS_ES256_Param(param, isPrivate);
                case "ES384": return new JWS_ES384_Param(param, isPrivate);
                default: return new JWS_ES512_Param(param, isPrivate);
            }
        }

        /// <summary>alg の曲線</summary>
        private static ECCurve CurveOf(string alg)
        {
            switch (alg)
            {
                case "ES256": return ECCurve.NamedCurves.nistP256;
                case "ES384": return ECCurve.NamedCurves.nistP384;
                default: return ECCurve.NamedCurves.nistP521;
            }
        }

        /// <summary>
        /// Windows・Linux：生成した鍵で作り、公開鍵だけの側で検証できる。取り出した秘密鍵を渡した側でも作れる。改ざんは false。
        /// それ以外の OS：どちらの構築子も NotImplementedException（2026/12/02 まで、alg と口ごとに扱いが違った）。
        /// </summary>
        [Basis("RFC 7518 3.4（ES256 / ES384 / ES512 は P-256・P-384・P-521 と SHA-256・384・512 の ECDSA）")]
        [Basis("設計：Public/Security/ANALYSIS.md 3.1（JWS_ES*_Param は、Windows は CNG、Linux は OpenSSL、それ以外は NotImplementedException）")]
        [Basis("#729")]
        [TestCase("ES256")]
        [TestCase("ES384")]
        [TestCase("ES512")]
        public void SameOnEveryAlg(string alg)
        {
            if (!IsSupportedOS())
            {
                ECParameters external;
                using (ECDsa e = ECDsa.Create(CurveOf(alg))) { external = e.ExportParameters(true); }

                Assert.Throws<NotImplementedException>(() => NewGenerated(alg, out _, out _), "鍵を生成する構築子");
                Assert.Throws<NotImplementedException>(() => NewImported(alg, external, true), "鍵を受ける構築子");
                return;
            }

            JWS generated = NewGenerated(alg, out ECParameters priv, out ECParameters pub);
            Assert.That(priv.D, Is.Not.Null, "秘密鍵を取り出せる");

            string jwt = generated.Create(Payload);
            JWS verifier = NewImported(alg, pub, false);
            Assert.That(verifier.Verify(jwt), Is.True, "公開鍵だけの側で検証");

            string[] parts = jwt.Split('.');
            parts[1] = CustomEncode.ToBase64UrlString(Encoding.UTF8.GetBytes("{\"sub\":\"evil\"}"));
            Assert.That(verifier.Verify(string.Join(".", parts)), Is.False, "改ざん");

            string jwt2 = NewImported(alg, priv, true).Create(Payload);
            Assert.That(generated.Verify(jwt2), Is.True, "取り出した秘密鍵を渡した側で作る");
        }
    }
}
