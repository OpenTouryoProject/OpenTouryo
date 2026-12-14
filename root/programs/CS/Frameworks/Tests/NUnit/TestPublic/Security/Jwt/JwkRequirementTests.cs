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
//* クラス名        ：JwkRequirementTests
//* クラス日本語名  ：JWK・JWK Thumbprint の要求の一覧（Public/Security/ANALYSIS.requirement.md）の隙間を埋める単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/14  玄人 幸道         新規作成（#756）
//**********************************************************************************

using System;
using System.IO;
using System.Security.Cryptography;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestPublic.Security.Jwt
{
    /// <summary>JWK・JWK Thumbprint の要求の一覧（Public/Security/ANALYSIS.requirement.md）の隙間を埋める単体テスト</summary>
    /// <remarks>
    /// **要求の一覧（Public/Security/ANALYSIS.requirement.md の 2 節）で「無い」だった行**を、ここで測る（#756）。
    /// 根拠（[Basis]）には、仕様の節と、一覧の行の ID（OTR-REQ-…）を並べる。
    /// 既に測っている行は、それぞれのテスト（JwkOperatorTests・EccKeyConverterTests・RsaKeyConverterTests・JwkSetTests・JoseCaseSensitiveTests など）が受け持つ。
    /// </remarks>
    [TestFixture]
    public class JwkRequirementTests
    {
        /// <summary>RFC 7520 3.1（P-521 の公開鍵。x の先頭のオクテットは 0）</summary>
        private const string Rfc7520EcX = "AHKZLLOsCOzz5cY97ewNUajB957y-C-U88c3v13nmGZx6sYl_oJXu9A5RkTKqjqvjyekWF-7ytDyRXYgCF5cj0Kt";

        /// <summary>RFC 7520 3.1（y）</summary>
        private const string Rfc7520EcY = "AdymlHvOiLxXkEhayXQnNCvDX4h9htZaCJN34kfmC6pV5OhQHiraVySsUdaQkAgDPrwQrJmbnX9cwlGfP-HqHZR1";

        /// <summary>RFC 7520 4.3（ES512 の JWS）</summary>
        private const string Rfc7520Es512 =
            "eyJhbGciOiJFUzUxMiIsImtpZCI6ImJpbGJvLmJhZ2dpbnNAaG9iYml0b24uZXhhbXBsZSJ9." +
            "SXTigJlzIGEgZGFuZ2Vyb3VzIGJ1c2luZXNzLCBGcm9kbywgZ29pbmcgb3V0IHlvdXIgZG9vci4gWW91IHN0ZXAgb250byB0aGUgcm9hZCwgYW5kIGlm" +
            "IHlvdSBkb24ndCBrZWVwIHlvdXIgZmVldCwgdGhlcmXigJlzIG5vIGtub3dpbmcgd2hlcmUgeW91IG1pZ2h0IGJlIHN3ZXB0IG9mZiB0by4." +
            "AE_R_YZCChjn4791jSQCrdPZCNYqHXCTZH0-JZGYNlaAjP2kqaluUIIUnC9qvbu9Plon7KRTzoNEuT4Va2cmL1eJAQy3mtPBu_u_sDDyYjnAMDxXPn7XrT0lw-kv" +
            "AD890jl8e2puQens_IEKBpHABlsbEPX6sFY8OcGDqoRuBomu9xQ2";

        /// <summary>RFC 7520 3.1 の公開鍵の JWK（メンバを足せる）</summary>
        private static JObject Rfc7520EcJwk(string extra = "")
        {
            return JObject.Parse("{\"kty\":\"EC\",\"crv\":\"P-521\",\"x\":\"" + Rfc7520EcX + "\",\"y\":\"" + Rfc7520EcY + "\"" + extra + "}");
        }

        /// <summary>RSA の秘密鍵の項目（RFC 7518 6.3.2）</summary>
        private static readonly string[] RsaPrivateMembers = { "d", "p", "q", "dp", "dq", "qi" };

        #region JWK の読み方（RFC 7517 4・5）

        /// <summary>
        /// JWK のメンバの名前が重なれば、断るか、後ろの値を使う。前の値（鍵に合う P-521）で通してはならない。
        /// （断るか後ろの値を使うかは、仕様がどちらも許すので、確かめない）
        /// </summary>
        [Test]
        [Basis("RFC 7517 4（JWK のメンバの名前が重なれば、断るか、字句の上で最後の値だけを返す JSON の読み手を使う）")]
        [Basis("OTR-REQ-RFC7517-4-1")]
        public void DuplicateMember_DoesNotUseFirst()
        {
            string jwk = "{\"kty\":\"EC\",\"crv\":\"P-521\",\"x\":\"" + Rfc7520EcX + "\",\"y\":\"" + Rfc7520EcY + "\",\"crv\":\"P-256\"}";
            bool usedFirst;
            try
            {
                ECParameters param = new EccPublicKeyConverter(JWS_ECDSA.ES._512).JwkToParam(jwk);
                usedFirst = param.Curve.Oid.FriendlyName == ECCurve.NamedCurves.nistP521.Oid.FriendlyName;
            }
            catch (Exception)
            {
                usedFirst = false; // 断った
            }
            Assert.That(usedFirst, Is.False);

        }

        /// <summary>
        /// 分からないメンバは無視する（JWK の中も、JWK Set の中も）。
        /// </summary>
        [Test]
        [Basis("RFC 7517 4（JWK の分からないメンバは、無視しなければならない）・5（JWK Set も同じ）")]
        [Basis("OTR-REQ-RFC7517-4-2")]
        public void UnknownMember_Ignored()
        {
            JWS verifier = JwsFactory.CreateFromJwk("ES512", Rfc7520EcJwk(",\"x-nunit\":{\"a\":[1,2]},\"use\":\"sig\""));
            Assert.That(verifier, Is.Not.Null);
            Assert.That(verifier.Verify(Rfc7520Es512), Is.True);

            string file = Path.GetTempFileName();
            try
            {
                File.WriteAllText(file, "{\"keys\":[" + Rfc7520EcJwk(",\"kid\":\"k1\"").ToString() + "],\"x-nunit\":1}");
                Assert.That(JwkSet.GetJwkObject(JwkSet.LoadJwkSet(file), "k1"), Is.Not.Null, "JWK Set の分からないメンバ");
            }
            finally
            {
                File.Delete(file);
            }
        }

        #endregion

        #region 鍵の項目（RFC 7518 6）

        /// <summary>
        /// EC の x・y は、曲線の座標の大きさそのもの（先頭の 0 のオクテットを省かない）。
        /// 読み戻して作った JWK も同じ値。
        /// </summary>
        [Test]
        [Basis("RFC 7518 6.2.1.2（x の長さは、crv の曲線の座標の大きさそのもの。P-521 なら 66 オクテット）・6.2.1.3（y も同じ）")]
        [Basis("RFC 7520 3.1（P-521 の公開鍵。x の先頭は 0 のオクテット）")]
        [Basis("OTR-REQ-RFC7518-6.2.1.2-1")]
        public void Ec_CoordinatesFullLength()
        {
            byte[] x = CustomEncode.FromBase64UrlString(Rfc7520EcX);
            Assert.That(x.Length, Is.EqualTo(66));
            Assert.That(x[0], Is.EqualTo(0), "例の前提");

            EccPublicKeyConverter es512 = new EccPublicKeyConverter(JWS_ECDSA.ES._512);
            JObject made = JObject.Parse(es512.ParamToJwk(es512.JwkToParam(Rfc7520EcJwk())));
            Assert.That((string)made["x"], Is.EqualTo(Rfc7520EcX), "作る JWK も 66 オクテット");
            Assert.That((string)made["y"], Is.EqualTo(Rfc7520EcY));
        }

        /// <summary>先頭の 0 を省いた EC の x（65 オクテット）からは、検証器を作らない。</summary>
        [Test]
        [Observation("RFC 7518 6.2.1.2 は作る側に長さを求めるだけで、受ける側の扱いを決めていない。JwsFactory.CreateFromJwk が null を返すのは、.NET が長さの違う座標を受けないため（今の振る舞いを写した）")]
        public void Ec_ShortCoordinate_NotAccepted()
        {
            byte[] x = CustomEncode.FromBase64UrlString(Rfc7520EcX);
            byte[] shortX = new byte[65];
            Array.Copy(x, 1, shortX, 0, 65);
            JObject shortened = Rfc7520EcJwk();
            shortened["x"] = CustomEncode.ToBase64UrlString(shortX);
            Assert.That(JwsFactory.CreateFromJwk("ES512", shortened), Is.Null);
        }

        /// <summary>
        /// 作る RSA の公開鍵の JWK：n・e は最小のオクテット（先頭が 0 でない。e は "AQAB"）。
        /// 公開鍵の変換器は、秘密鍵のパラメタを渡されても、秘密の項目を出さない（EC も同じ）。
        /// </summary>
        [Test]
        [Basis("RFC 7518 6.3.1.1（n は Base64urlUInt）・6.3.1.2（e も同じ）・2（Base64urlUInt は、値を表す最小のオクテット）")]
        [Basis("RFC 7517 9.2（秘密鍵・共通鍵は、意図しない相手に出さない）")]
        [Basis("OTR-REQ-RFC7518-6.3.1-1")]
        [Basis("OTR-REQ-RFC7517-9.2-1")]
        public void PublicJwk_MinimalAndWithoutPrivate()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                JObject pub = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(rsa.ExportParameters(true)));
                Assert.That(CustomEncode.FromBase64UrlString((string)pub["n"])[0], Is.Not.EqualTo(0));
                Assert.That(CustomEncode.FromBase64UrlString((string)pub["n"]), Has.Length.EqualTo(256));
                Assert.That((string)pub["e"], Is.EqualTo("AQAB"));

                foreach (string member in RsaPrivateMembers)
                {
                    Assert.That(pub[member], Is.Null, member);
                }
            }

            JWS_ES256_Param es = new JWS_ES256_Param();
            JObject ecPub = JObject.Parse(new EccPublicKeyConverter().ParamToJwk(es.ECDsaPrivateParameters));
            Assert.That(ecPub["d"], Is.Null, "EC の d");
        }

        /// <summary>
        /// 作る RSA の秘密鍵の JWK は、d と、p・q・dp・dq・qi のすべてを持つ。作る EC の秘密鍵の d は、曲線の大きさそのもの。
        /// </summary>
        [Test]
        [Basis("RFC 7518 6.3.2（d は必須。ほかの秘密の項目を 1 つでも入れるなら、oth を除くすべてを入れる）")]
        [Basis("RFC 7518 6.2.2.1（EC の d の長さは、曲線の位数の大きさそのもの。P-256 なら 32 オクテット）")]
        [Basis("OTR-REQ-RFC7518-6.3.2-1")]
        [Basis("OTR-REQ-RFC7518-6.2.2.1-1")]
        public void PrivateJwk_Members()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                JObject priv = JObject.Parse(new RsaPrivateKeyConverter().ParamToJwk(rsa.ExportParameters(true)));

                foreach (string member in RsaPrivateMembers)
                {
                    Assert.That((string)priv[member], Is.Not.Null.And.Not.Empty, member);
                }
            }

            // 先頭が 0 の d（値が 2^248 未満）でも、32 オクテットのまま出す
            JWS_ES256_Param es = new JWS_ES256_Param();
            ECParameters ecParam = es.ECDsaPrivateParameters;
            ecParam.D = (byte[])ecParam.D.Clone();
            ecParam.D[0] = 0;
            JObject ecPriv = JObject.Parse(new EccPrivateKeyConverter().ParamToJwk(ecParam));
            byte[] d = CustomEncode.FromBase64UrlString((string)ecPriv["d"]);
            Assert.That(d, Has.Length.EqualTo(32));
            Assert.That(d[0], Is.EqualTo(0));
        }

        #endregion

        #region JWK Thumbprint（RFC 7638）

        /// <summary>
        /// oct の指紋は、k と kty だけを辞書順・空白なしで並べた JSON の SHA-256。
        /// 期待値は、部品を使わずに .NET の SHA256 で計算する。
        /// </summary>
        [Test]
        [Basis("RFC 7638 3.2（oct で使うメンバは k・kty）・3.3（メンバ名の順に並べ、エスケープしない）・3（空白も改行も入れない UTF-8）")]
        [Basis("別実装：.NET の SHA256 で、正規化した JSON から直接計算した値")]
        [Basis("OTR-REQ-RFC7638-3.2-2")]
        public void Thumbprint_Oct()
        {
            const string k = "AyM1SysPpbyDfgZld3umj1qzKObwVMkoqQ-EstJQLr_T-1qS0gZH75aKtMN3Yj0iPS4hcgUuTwjAzZr1Z9CAow";
            string expected;

            using (SHA256 sha = SHA256.Create())
            {
                expected = CustomEncode.ToBase64UrlString(sha.ComputeHash(
                    CustomEncode.StringToByte("{\"k\":\"" + k + "\",\"kty\":\"oct\"}", CustomEncode.UTF_8)));
            }

            Assert.That(JwkOperator.Thumbprint(JObject.Parse("{\"kty\":\"oct\",\"kid\":\"x\",\"alg\":\"HS256\",\"k\":\"" + k + "\"}")),
                Is.EqualTo(expected));
        }

        #endregion
    }
}
