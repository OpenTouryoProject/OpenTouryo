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
//* クラス名        ：JwsFactoryTests
//* クラス日本語名  ：JwsFactory（alg から JWS を作る）と JwtReader の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（#634）
//*  2026/10/22  玄人 幸道         種類の合わない alg・読めない JWT の境界のテストを足した（カバレッジの拡充）
//*  2026/10/30  玄人 幸道         期待値の根拠（Basis）を付けた（#640）
//*  2026/12/07  玄人 幸道         HasAcceptableKeyLength（RSA の鍵は 2048 ビット以上）のテストを足した（#749）
//*  2026/12/07  玄人 幸道         HasAcceptableKeyLength（RSAParameters の版）のテストを足した（#754）
//*  2026/12/15  玄人 幸道         HasMatchingJwkAlg と、CreateFromJwk の MatchJwkAlg のテストを足した（#819）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestPublic.Security.Jwt
{
    /// <summary>JwsFactory（alg から JWS を作る）と JwtReader（検証せずに読む）の単体テスト</summary>
    [TestFixture]
    public class JwsFactoryTests
    {
        private const string Payload = "{\"sub\":\"nunit\"}";

        /// <summary>alg ごとの、秘密鍵の JWK</summary>
        public static IEnumerable<TestCaseData> Algorithms()
        {
            foreach (string alg in new string[] { "RS256", "RS384", "RS512", "PS256", "PS384", "PS512" })
            {
                yield return new TestCaseData(alg).SetName("Rsa_" + alg);
            }

            yield return new TestCaseData("ES256").SetName("Ec_ES256");
            yield return new TestCaseData("ES384").SetName("Ec_ES384");
            yield return new TestCaseData("ES512").SetName("Ec_ES512");
        }

        /// <summary>alg に合う秘密鍵の JWK を作る</summary>
        internal static JObject PrivateJwk(string alg)
        {
            if (alg.StartsWith("ES", StringComparison.Ordinal))
            {
                ECCurve curve = (alg == "ES384") ? ECCurve.NamedCurves.nistP384
                    : (alg == "ES512") ? ECCurve.NamedCurves.nistP521 : ECCurve.NamedCurves.nistP256;

                using (ECDsa ecdsa = ECDsa.Create(curve))
                {
                    return JObject.Parse(new EccPrivateKeyConverter().ParamToJwk(ecdsa.ExportParameters(true)));
                }
            }

            using (RSA rsa = RSA.Create(2048))
            {
                return JObject.Parse(new RsaPrivateKeyConverter().ParamToJwk(rsa.ExportParameters(true)));
            }
        }

        /// <summary>秘密鍵の JWK で署名し、公開鍵の JWK で検証できる（alg ごと）。</summary>
        [TestCaseSource(nameof(Algorithms))]
        [Basis("設計：JwsFactory の remarks（扱うのは RS* / PS* / ES* だけ。HS* と none は扱わない。alg と kty・crv の表）")]
        public void SignWithPrivateJwk_VerifyWithPublicJwk(string alg)
        {
            JObject priv = PrivateJwk(alg);
            JWS signer = JwsFactory.CreateFromPrivateJwk(alg, priv);
            string jwt = signer.Create(Payload);

            Assert.That(JwtReader.TryReadAlg(jwt), Is.EqualTo(alg));

            JWS verifier = JwsFactory.CreateFromJwk(alg, JwkOperator.ToPublic(priv));
            Assert.That(verifier, Is.Not.Null);
            Assert.That(verifier.Verify(jwt), Is.True);
        }

        /// <summary>表：扱うのは RS* / PS* / ES* の 9 つ。HS* と none は扱わない。配列は複製を返す。</summary>
        [Test]
        [Basis("設計：JwsFactory の remarks（扱うのは RS* / PS* / ES* だけ。HS* と none は扱わない。alg と kty・crv の表）")]
        [Basis("設計：JwsFactory.SupportedAlgs の remarks（毎回、新しい配列を返す）")]
        [Basis("RFC 7515 4.1.1（alg は大文字小文字を区別する）")]
        [Basis("RFC 7518 3.4（ES512 は P-521）")]
        public void SupportedAlgs()
        {
            Assert.That(JwsFactory.SupportedAlgs.Length, Is.EqualTo(9));
            Assert.That(JwsFactory.IsSupported("ES256"), Is.True);
            Assert.That(JwsFactory.IsSupported("HS256"), Is.False);
            Assert.That(JwsFactory.IsSupported("none"), Is.False);
            Assert.That(JwsFactory.IsSupported("rs256"), Is.False, "大文字小文字を区別する");
            Assert.That(JwsFactory.IsSupported(null), Is.False);

            JwsFactory.SupportedAlgs[0] = "none";
            Assert.That(JwsFactory.SupportedAlgs[0], Is.EqualTo("RS256"));

            Assert.That(JwsFactory.GetKty("PS384"), Is.EqualTo("RSA"));
            Assert.That(JwsFactory.GetCrv("ES512"), Is.EqualTo("P-521"));
            Assert.That(JwsFactory.GetCrv("RS256"), Is.Null);
        }

        /// <summary>
        /// IsSameKeyType：alg と鍵の取り違えを断る（P-256 の鍵で ES512 を名乗らせない。RSA の鍵で ES256 を名乗らせない）。
        /// 合わなければ CreateFromJwk も null。
        /// </summary>
        [Test]
        [Basis("設計：JwsFactory.IsSameKeyType の remarks（EC は crv まで見る。JWK の alg とは照合しない）・CreateFromJwk の remarks（合わなければ・読めなければ null）")]
        [Basis("RFC 7518 3.4（ES256 は P-256、ES384 は P-384、ES512 は P-521）")]
        public void IsSameKeyType_RejectsAlgorithmConfusion()
        {
            JObject p256 = JwkOperator.ToPublic(PrivateJwk("ES256"));
            JObject rsa = JwkOperator.ToPublic(PrivateJwk("RS256"));

            Assert.That(JwsFactory.IsSameKeyType(p256, "ES256"), Is.True);
            Assert.That(JwsFactory.IsSameKeyType(p256, "ES512"), Is.False);
            Assert.That(JwsFactory.IsSameKeyType(rsa, "ES256"), Is.False);
            Assert.That(JwsFactory.IsSameKeyType(rsa, "PS512"), Is.True, "RSA の 1 本の鍵で RS* / PS*");
            Assert.That(JwsFactory.IsSameKeyType(rsa, "HS256"), Is.False);
            Assert.That(JwsFactory.IsSameKeyType(null, "RS256"), Is.False);

            Assert.That(JwsFactory.CreateFromJwk("ES512", p256), Is.Null);
            Assert.That(JwsFactory.CreateFromJwk("RS256", JObject.Parse("{\"kty\":\"RSA\",\"n\":\"!!\"}")), Is.Null, "読めない鍵は null");
        }

        /// <summary>
        /// HasAcceptableKeyLength：RSA の鍵は、法（n）が 2048 ビット以上なら true。
        /// 先頭の 0 のバイトは数えない。RSA 以外の鍵は true、RSA で n が読めなければ false。
        /// </summary>
        [Test]
        [Basis("RFC 7518 3.3（RS256 などは 2048 ビット以上の鍵でなければならない）・3.5（PS256 なども同じ）")]
        [Basis("設計：JwsFactory.HasAcceptableKeyLength の remarks（EC は見ない。読めなければ false）")]
        [Basis("#749")]
        public void HasAcceptableKeyLength()
        {
            Assert.That(JwsFactory.MinRsaKeyBits, Is.EqualTo(2048));

            // 実際の鍵
            using (RSA rsa1024 = RSA.Create(1024))
            using (RSA rsa2048 = RSA.Create(2048))
            {
                JObject short1024 = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(rsa1024.ExportParameters(false)));
                JObject ok2048 = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(rsa2048.ExportParameters(false)));
                Assert.That(JwsFactory.HasAcceptableKeyLength(short1024), Is.False, "1024 ビット");
                Assert.That(JwsFactory.HasAcceptableKeyLength(ok2048), Is.True, "2048 ビット");
            }

            // 境界（法の最上位のビットで、2047 と 2048 を分ける）
            Func<byte[], JObject> rsaJwk = (n) => new JObject { { "kty", "RSA" }, { "n", CustomEncode.ToBase64UrlString(n) }, { "e", "AQAB" } };
            byte[] bits2047 = new byte[256];
            bits2047[0] = 0x7F;
            byte[] bits2048 = new byte[256];
            bits2048[0] = 0x80;
            byte[] bits2048WithZero = new byte[257];
            bits2048WithZero[1] = 0x80;

            Assert.That(JwsFactory.HasAcceptableKeyLength(rsaJwk(bits2047)), Is.False, "2047 ビット");
            Assert.That(JwsFactory.HasAcceptableKeyLength(rsaJwk(bits2048)), Is.True, "2048 ビット");
            Assert.That(JwsFactory.HasAcceptableKeyLength(rsaJwk(bits2048WithZero)), Is.True, "先頭の 0 のバイトは数えない");
            Assert.That(JwsFactory.HasAcceptableKeyLength(rsaJwk(new byte[300])), Is.False, "すべて 0");

            // RSA 以外・読めない
            Assert.That(JwsFactory.HasAcceptableKeyLength(JwkOperator.ToPublic(PrivateJwk("ES256"))), Is.True, "EC は見ない");
            Assert.That(JwsFactory.HasAcceptableKeyLength(JObject.Parse("{\"kty\":\"RSA\"}")), Is.False, "n が無い");
            Assert.That(JwsFactory.HasAcceptableKeyLength(JObject.Parse("{\"kty\":\"RSA\",\"n\":\"!\"}")), Is.False, "n が BASE64URL でない");
            Assert.That(JwsFactory.HasAcceptableKeyLength(JObject.Parse("{\"kty\":\"RSA\",\"n\":1}")), Is.False, "n が文字列でない");
            Assert.That(JwsFactory.HasAcceptableKeyLength(null), Is.False);
        }

        /// <summary>HasAcceptableKeyLength（RSAParameters）：JWK の版と同じ数え方で、Modulus が 2048 ビット以上なら true。</summary>
        [Test]
        [Basis("RFC 7518 3.3（RS256 などは 2048 ビット以上の鍵でなければならない）・3.5（PS256 なども同じ）")]
        [Basis("設計：JwsFactory.HasAcceptableKeyLength(RSAParameters) の remarks（JWK を受ける版と同じ数え方。Modulus が無ければ false）")]
        [Basis("#754")]
        public void HasAcceptableKeyLength_RsaParameters()
        {
            using (RSA rsa1024 = RSA.Create(1024))
            using (RSA rsa2048 = RSA.Create(2048))
            {
                Assert.That(JwsFactory.HasAcceptableKeyLength(rsa1024.ExportParameters(false)), Is.False, "1024 ビット");
                Assert.That(JwsFactory.HasAcceptableKeyLength(rsa2048.ExportParameters(false)), Is.True, "2048 ビット");
                Assert.That(JwsFactory.HasAcceptableKeyLength(rsa2048.ExportParameters(true)), Is.True, "秘密鍵を含んでもよい");
            }

            byte[] bits2047 = new byte[256];
            bits2047[0] = 0x7F;
            byte[] bits2048WithZero = new byte[257];
            bits2048WithZero[1] = 0x80;

            Assert.That(JwsFactory.HasAcceptableKeyLength(new RSAParameters { Modulus = bits2047 }), Is.False, "2047 ビット");
            Assert.That(JwsFactory.HasAcceptableKeyLength(new RSAParameters { Modulus = bits2048WithZero }), Is.True, "先頭の 0 のバイトは数えない");
            Assert.That(JwsFactory.HasAcceptableKeyLength(new RSAParameters()), Is.False, "Modulus が無い");
        }

        /// <summary>公開鍵だけの JWK では、秘密鍵の版は作れない。</summary>
        [Test]
        [Basis("設計：JwsFactory.CreateFromPrivateJwk の remarks（自分の鍵なので、読めなければ例外にする）")]
        public void CreateFromPrivateJwk_RequiresPrivateKey()
        {
            JObject pub = JwkOperator.ToPublic(PrivateJwk("RS256"));
            Assert.Throws<ArgumentException>(() => JwsFactory.CreateFromPrivateJwk("RS256", pub));
        }

        /// <summary>
        /// 証明書（*.cer）から検証器を作れる。扱わない alg は null。
        /// 署名側は、管理者でなくても読めるフラグで直に作る（CreateFromPfx の既定は MachineKeySet を含む）。
        /// </summary>
        [Test]
        [Basis("設計：JwsFactory の remarks（扱うのは RS* / PS* / ES* だけ。HS* と none は扱わない。alg と kty・crv の表）")]
        public void CreateFromCertificate()
        {
            JWS signer = new JWS_RS256_X509(TestCertificates.RsaPfx, TestCertificates.Password, TestCertificates.Flags);
            string jwt = signer.Create(Payload);

            Assert.That(JwsFactory.CreateFromCertificate("RS256", TestCertificates.RsaCer).Verify(jwt), Is.True);
            Assert.That(JwsFactory.CreateFromCertificate("HS256", TestCertificates.RsaCer), Is.Null);
        }

        /// <summary>
        /// JwtReader：ヘッダ・ペイロード・alg / kid / typ を検証せずに読む。
        /// 読めない値は null（例外にしない）。JWE（5 区切り）はヘッダだけ読める。
        /// </summary>
        [Test]
        [Basis("設計：JwtReader の remarks（読めなければ null を返し、例外にしない。JWE のペイロードは読めない）")]
        [Basis("RFC 7515 4.1.4（kid は任意）")]
        public void JwtReader_TryRead()
        {
            JWS signer = JwsFactory.CreateFromPrivateJwk("ES256", PrivateJwk("ES256"));
            signer.JWSHeader.kid = "k1";
            string jwt = signer.Create(Payload);

            Assert.That((string)JwtReader.TryReadPayload(jwt)["sub"], Is.EqualTo("nunit"));
            Assert.That(JwtReader.TryReadKid(jwt), Is.EqualTo("k1"));
            Assert.That(JwtReader.TryReadTyp(jwt), Is.EqualTo("JWT"));
            Assert.That(JwtReader.TryReadHeader(jwt)["alg"].ToString(), Is.EqualTo("ES256"));

            string header = jwt.Split('.')[0];
            Assert.That(JwtReader.TryReadHeader(header + ".a.b.c.d"), Is.Not.Null, "JWE のヘッダ");
            Assert.That(JwtReader.TryReadPayload(header + ".a.b.c.d"), Is.Null, "JWE のペイロードは読めない");

            Assert.That(JwtReader.TryReadHeader(null), Is.Null);
            Assert.That(JwtReader.TryReadHeader("abc"), Is.Null, "区切りが無い");
            Assert.That(JwtReader.TryReadHeader("!!.!!.!!"), Is.Null, "BASE64URL でない");
            Assert.That(JwtReader.TryReadPayload(CustomEncode.ToBase64UrlString(new byte[] { 0x5b, 0x5d }) + "." +
                CustomEncode.ToBase64UrlString(new byte[] { 0x5b, 0x5d }) + ".x"), Is.Null, "オブジェクトでない");
            Assert.That(JwtReader.TryReadKid(header.Replace(header, "e30") + ".e30.x"), Is.Null, "kid が無い");
            Assert.That(JwtReader.TryReadHeader(".e30.x"), Is.Null, "ヘッダが空");
            Assert.That(JwtReader.TryReadKid(null), Is.Null, "読めなければ null");
            Assert.That(JwtReader.TryReadAlg("abc"), Is.Null);
        }

        /// <summary>
        /// HasMatchingJwkAlg：JWK の alg が無ければ true、在れば渡された alg と同じ（大文字小文字を区別）ときだけ true。
        /// alg が文字列でない JWK・null は false。
        /// </summary>
        [Test]
        [Basis("RFC 8725 3.1（1 つの鍵は、ちょうど 1 つの alg で使う）・RFC 7517 4.4（JWK の alg は任意。鍵を使うアルゴリズム）")]
        [Basis("RFC 7515 4.1.1（alg は大文字小文字を区別する）")]
        [Basis("#819")]
        public void HasMatchingJwkAlg()
        {
            JObject noAlg = JObject.Parse("{\"kty\":\"RSA\"}");
            JObject rs256 = JObject.Parse("{\"kty\":\"RSA\",\"alg\":\"RS256\"}");
            JObject notString = JObject.Parse("{\"kty\":\"RSA\",\"alg\":256}");
            JObject nullAlg = JObject.Parse("{\"kty\":\"RSA\",\"alg\":null}");

            Assert.That(JwsFactory.HasMatchingJwkAlg(noAlg, "PS256"), Is.True, "alg の無い JWK");
            Assert.That(JwsFactory.HasMatchingJwkAlg(rs256, "RS256"), Is.True);
            Assert.That(JwsFactory.HasMatchingJwkAlg(rs256, "PS256"), Is.False);
            Assert.That(JwsFactory.HasMatchingJwkAlg(rs256, "rs256"), Is.False, "大文字小文字");
            Assert.That(JwsFactory.HasMatchingJwkAlg(notString, "RS256"), Is.False, "文字列でない alg");
            Assert.That(JwsFactory.HasMatchingJwkAlg(nullAlg, "RS256"), Is.False, "JSON の null の alg");
            Assert.That(JwsFactory.HasMatchingJwkAlg(null, "RS256"), Is.False);
        }

        /// <summary>
        /// CreateFromJwk：MatchJwkAlg が true なら、JWK の alg（RS256）と違う alg（PS256）では null。同じ alg・alg の無い JWK は作る。
        /// </summary>
        [Test]
        [Basis("RFC 8725 3.1（1 つの鍵は、ちょうど 1 つの alg で使い、暗号の処理のときにそれを確かめる）")]
        [Basis("#819")]
        public void CreateFromJwk_MatchJwkAlg()
        {
            bool original = JwsFactory.MatchJwkAlg;
            try
            {
                using (RSA rsa = RSA.Create(2048))
                {
                    JObject withAlg = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(rsa.ExportParameters(false)));
                    JObject withoutAlg = (JObject)withAlg.DeepClone();
                    withoutAlg.Remove("alg");
                    Assert.That((string)withAlg["alg"], Is.EqualTo("RS256"), "前提（変換器は alg に RS256 を書く）");

                    JwsFactory.MatchJwkAlg = true;
                    Assert.That(JwsFactory.CreateFromJwk("PS256", withAlg), Is.Null);
                    Assert.That(JwsFactory.CreateFromJwk("RS384", withAlg), Is.Null);
                    Assert.That(JwsFactory.CreateFromJwk("RS256", withAlg), Is.Not.Null);
                    Assert.That(JwsFactory.CreateFromJwk("PS256", withoutAlg), Is.Not.Null, "alg の無い JWK");
                }
            }
            finally
            {
                JwsFactory.MatchJwkAlg = original;
            }
        }

        /// <summary>
        /// CreateFromJwk：MatchJwkAlg の既定は false で、JWK の alg（RS256）と違う alg（PS256）でも作る（従来どおり）。
        /// </summary>
        [Test]
        [Basis("設計：JwsFactory.MatchJwkAlg の remarks（既定 false。1 本の RSA の鍵を RS256〜PS512 で使い、JWK Set に 1 つの alg で載せる発行者との相互運用のため）")]
        [Basis("#819")]
        public void CreateFromJwk_MatchJwkAlg_DefaultFalse()
        {
            Assert.That(JwsFactory.MatchJwkAlg, Is.False);

            using (RSA rsa = RSA.Create(2048))
            {
                JObject withAlg = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(rsa.ExportParameters(false)));
                Assert.That(JwsFactory.CreateFromJwk("PS256", withAlg), Is.Not.Null);
            }
        }

        /// <summary>鍵の種類と alg が合わなければ null（RSA の鍵で ES*、EC の鍵で RS* を作らない）。</summary>
        [Test]
        [Basis("設計：JwsFactory の remarks（扱うのは RS* / PS* / ES* だけ。HS* と none は扱わない。alg と kty・crv の表）")]
        public void CreateFromParameters_WrongAlg()
        {
            using (RSA rsa = RSA.Create(2048))
            using (ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                Assert.That(JwsFactory.CreateFromRsaParameters("ES256", rsa.ExportParameters(false)), Is.Null);
                Assert.That(JwsFactory.CreateFromRsaParameters("HS256", rsa.ExportParameters(false)), Is.Null);
                Assert.That(JwsFactory.CreateFromEcParameters("RS256", ecdsa.ExportParameters(false)), Is.Null);
                Assert.That(JwsFactory.CreateFromRsaParameters("PS512", rsa.ExportParameters(false)), Is.Not.Null);
                Assert.That(JwsFactory.CreateFromEcParameters("ES256", ecdsa.ExportParameters(false)), Is.Not.Null);
            }
        }
    }
}
