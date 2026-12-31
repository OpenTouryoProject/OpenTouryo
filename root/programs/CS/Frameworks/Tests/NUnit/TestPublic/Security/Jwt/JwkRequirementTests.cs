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
//*  2026/12/16  玄人 幸道         JWK Set の重なる keys・JWS_HS* の JWK が JSON であること・EC の変換器が文字列でない分からないメンバを無視することのテストを足した（RFC 7517 4・5。#817）
//*  2026/12/31  玄人 幸道         JWK の use・key_ops が署名の検証を表さなければ、検証器を作らないことのテストを足した（RFC 7517 4.2・4.3。#884）
//*  2026/12/31  玄人 幸道         鍵の組から検証の鍵を kid と alg で選ぶ（JwkSet.SelectJwkForVerify）テストを足した（RFC 7517 4.5。#884）
//*  2027/01/01  玄人 幸道         鍵の組の中の壊れた RSA の JWK が、ほかの鍵の選び方と検証を妨げないことのテストを足した（#878）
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
        /// JWK Set の keys が重なれば、最後の keys だけを使う。前の keys の JWK は引けない（#817）。
        /// ファイルから読む口（LoadJwkSet）と、文字列から読む口（ParseJwkSet。JwkSetStore が jwks_uri の応答を読む）の両方。
        /// </summary>
        [Test]
        [Basis("RFC 7517 5（JWK Set のメンバの名前は一意。重なれば、断るか、字句の上で最後の値だけを返す JSON の読み手を使う）")]
        [Basis("OTR-REQ-RFC7517-5-3")]
        public void JwkSet_DuplicateKeys_UsesLast()
        {
            string json =
                "{\"keys\":[" + Rfc7520EcJwk(",\"kid\":\"first\"").ToString() + "],"
                + "\"keys\":[" + Rfc7520EcJwk(",\"kid\":\"last\"").ToString() + "]}";

            JwkSet parsed = JwkSet.ParseJwkSet(json);
            Assert.That(parsed.keys.Count, Is.EqualTo(1));
            Assert.That(JwkSet.GetJwkObject(parsed, "first"), Is.Null, "前の keys の JWK");
            Assert.That(JwkSet.GetJwkObject(parsed, "last"), Is.Not.Null, "最後の keys の JWK");

            string file = Path.GetTempFileName();
            try
            {
                File.WriteAllText(file, json);
                JwkSet loaded = JwkSet.LoadJwkSet(file);
                Assert.That(loaded.keys.Count, Is.EqualTo(1));
                Assert.That(JwkSet.GetJwkObject(loaded, "first"), Is.Null, "前の keys の JWK（ファイル）");
                Assert.That(JwkSet.GetJwkObject(loaded, "last"), Is.Not.Null, "最後の keys の JWK（ファイル）");
            }
            finally
            {
                File.Delete(file);
            }

            // keys が 1 つなら、すべての JWK を読む（重なりの扱いで、ふつうの JWK Set を読み落とさない）
            JwkSet single = JwkSet.ParseJwkSet(
                "{\"keys\":[" + Rfc7520EcJwk(",\"kid\":\"a\"").ToString() + "," + Rfc7520EcJwk(",\"kid\":\"b\"").ToString() + "]}");
            Assert.That(single.keys.Count, Is.EqualTo(2));
            Assert.That(JwkSet.GetJwkObject(single, "a"), Is.Not.Null);
            Assert.That(JwkSet.GetJwkObject(single, "b"), Is.Not.Null);
        }

        /// <summary>
        /// JWS_HS* が鍵から作る JWK は、JSON のオブジェクト（文字列は二重引用符で囲む）。
        /// 一重引用符も読む Newtonsoft.Json の寛容さに頼らずに確かめるため、文字列そのものを比べる（#817）。
        /// </summary>
        [Test]
        [Basis("RFC 7517 4（JWK は、鍵を表す JSON のオブジェクト）・RFC 8259 7（JSON の文字列は二重引用符で囲む）")]
        [Basis("OTR-REQ-RFC7517-4-3")]
        public void HmacJwk_IsJsonObject()
        {
            byte[] key = new byte[64];
            for (int i = 0; i < key.Length; i++) { key[i] = (byte)i; }
            string k = CustomEncode.ToBase64UrlString(key);

            Assert.That(new JWS_HS256(key).JWK,
                Is.EqualTo("{\"kty\":\"oct\",\"use\":\"sig\",\"alg\":\"HS256\",\"k\":\"" + k + "\"}"));
            Assert.That(new JWS_HS384(key).JWK,
                Is.EqualTo("{\"kty\":\"oct\",\"use\":\"sig\",\"alg\":\"HS384\",\"k\":\"" + k + "\"}"));
            Assert.That(new JWS_HS512(key).JWK,
                Is.EqualTo("{\"kty\":\"oct\",\"use\":\"sig\",\"alg\":\"HS512\",\"k\":\"" + k + "\"}"));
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

        /// <summary>
        /// 文字列の JWK から EC の秘密鍵のパラメタを読む口も、値が配列・オブジェクトの分からないメンバ（key_ops など）を無視する（#817）。
        /// 以前は Dictionary&lt;string, string&gt; で読み、JsonReaderException だった。
        /// </summary>
        [Test]
        [Basis("RFC 7517 4（JWK の分からないメンバは、無視しなければならない）")]
        [Basis("OTR-REQ-RFC7517-4-2")]
        public void UnknownNonStringMember_Ignored_EcPrivate()
        {
            ECParameters param = new JWS_ES256_Param().ECDsaPrivateParameters;
            EccPrivateKeyConverter conv = new EccPrivateKeyConverter();
            JObject jwk = JObject.Parse(conv.ParamToJwk(param));
            jwk["key_ops"] = new JArray("sign");
            jwk["x-nunit"] = JObject.Parse("{\"a\":[1,2]}");

            ECParameters read = conv.JwkToParam(jwk.ToString());
            Assert.That(read.D, Is.EqualTo(param.D));
            Assert.That(read.Q.X, Is.EqualTo(param.Q.X));
            Assert.That(read.Q.Y, Is.EqualTo(param.Q.Y));
        }

        /// <summary>
        /// 文字列の JWK から CngKey を作る口（Windows）も、値が配列・オブジェクトの分からないメンバを無視する（#817）。
        /// </summary>
        [Test]
        [Platform("Win")]
        [Basis("RFC 7517 4（JWK の分からないメンバは、無視しなければならない）")]
        [Basis("OTR-REQ-RFC7517-4-2")]
        public void UnknownNonStringMember_Ignored_EcCng()
        {
#pragma warning disable CA1416 // Platform("Win") で Windows に限っている
            CngKey key = new EccPublicKeyConverter().JwkToCng(
                Rfc7520EcJwk(",\"key_ops\":[\"verify\"],\"x-nunit\":{\"a\":1}").ToString());
            Assert.That(key.KeySize, Is.EqualTo(521));
#pragma warning restore CA1416
        }

        /// <summary>
        /// JSON のオブジェクトでない JWK の文字列は、EC の変換器でも ArgumentException（JwkOperator.ToStringMembers。#817）。
        /// </summary>
        [Test]
        [Basis("設計：JwkOperator.ToStringMembers の remarks（JSON のオブジェクトでなければ ArgumentException）")]
        public void NotJsonObject_EcPrivate_Throws()
        {
            Assert.Throws<ArgumentException>(() => new EccPrivateKeyConverter().JwkToParam("[]"));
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

        #region use・key_ops（RFC 7517 4.2・4.3）

        /// <summary>
        /// use・key_ops が署名の検証を表す JWK（どちらも無い・use が sig・key_ops に verify）からは、検証器を作り、検証できる。
        /// </summary>
        /// <param name="extra">JWK に足すメンバ</param>
        [TestCase("", TestName = "UseKeyOps_Accepted_None")]
        [TestCase(",\"use\":\"sig\"", TestName = "UseKeyOps_Accepted_UseSig")]
        [TestCase(",\"key_ops\":[\"verify\"]", TestName = "UseKeyOps_Accepted_Verify")]
        [TestCase(",\"key_ops\":[\"sign\",\"verify\"]", TestName = "UseKeyOps_Accepted_SignVerify")]
        [TestCase(",\"use\":\"sig\",\"key_ops\":[\"verify\"]", TestName = "UseKeyOps_Accepted_Both")]
        [Basis("RFC 7517 4.2（use の sig は署名。use は任意）・4.3（key_ops の verify は署名・MAC の検証。key_ops は任意。sign と verify は組にしてよい）")]
        [Basis("OTR-REQ-RFC7517-4.2-2")]
        [Basis("OTR-REQ-RFC7517-4.3-1")]
        public void UseKeyOps_Accepted(string extra)
        {
            JObject jwk = Rfc7520EcJwk(extra);
            Assert.That(JwsFactory.IsUsableForVerify(jwk), Is.True);

            JWS verifier = JwsFactory.CreateFromJwk("ES512", jwk);
            Assert.That(verifier, Is.Not.Null);
            Assert.That(verifier.Verify(Rfc7520Es512), Is.True);
        }

        /// <summary>
        /// use・key_ops が署名の検証を表さない JWK からは、検証器を作らない（null）。RSA の JWK も同じ。
        /// JSON の null（UseNull・KeyOpsNull）は、文字列・配列でないので断る（null を無いとは読まない。部品の方針で、仕様は決めていない）。
        /// </summary>
        /// <param name="extra">JWK に足すメンバ</param>
        [TestCase(",\"use\":\"enc\"", TestName = "UseKeyOps_Rejected_UseEnc")]
        [TestCase(",\"use\":\"Sig\"", TestName = "UseKeyOps_Rejected_UseWrongCase")]
        [TestCase(",\"use\":\"x-nunit\"", TestName = "UseKeyOps_Rejected_UseOther")]
        [TestCase(",\"use\":1", TestName = "UseKeyOps_Rejected_UseNotString")]
        [TestCase(",\"use\":null", TestName = "UseKeyOps_Rejected_UseNull")]
        [TestCase(",\"key_ops\":null", TestName = "UseKeyOps_Rejected_KeyOpsNull")]
        [TestCase(",\"key_ops\":[\"encrypt\"]", TestName = "UseKeyOps_Rejected_Encrypt")]
        [TestCase(",\"key_ops\":[\"sign\"]", TestName = "UseKeyOps_Rejected_SignOnly")]
        [TestCase(",\"key_ops\":[]", TestName = "UseKeyOps_Rejected_Empty")]
        [TestCase(",\"key_ops\":\"verify\"", TestName = "UseKeyOps_Rejected_NotArray")]
        [TestCase(",\"key_ops\":[\"verify\",\"verify\"]", TestName = "UseKeyOps_Rejected_Duplicate")]
        [TestCase(",\"key_ops\":[\"Verify\"]", TestName = "UseKeyOps_Rejected_WrongCase")]
        [TestCase(",\"use\":\"sig\",\"key_ops\":[\"verify\",\"encrypt\"]", TestName = "UseKeyOps_Rejected_Inconsistent")]
        [Basis("RFC 7517 4.2（use は大文字小文字を区別する。enc は暗号化）・4.3（key_ops は配列。値を重ねてはならない。use と両方使うなら、意味を合わせなければならない）")]
        [Basis("Project Wycheproof testvectors_v1（rejectWrongUse・rejectWrongKeyOps・rejectsWrongUse）")]
        [Basis("OTR-REQ-RFC7517-4.2-2")]
        [Basis("OTR-REQ-RFC7517-4.3-1")]
        public void UseKeyOps_Rejected(string extra)
        {
            JObject ec = Rfc7520EcJwk(extra);
            Assert.That(JwsFactory.IsUsableForVerify(ec), Is.False);
            Assert.That(JwsFactory.CreateFromJwk("ES512", ec), Is.Null, "EC");

            using (RSA rsa = RSA.Create(2048))
            {
                JObject rsaJwk = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(rsa.ExportParameters(false)));
                Assert.That(JwsFactory.CreateFromJwk("RS256", rsaJwk), Is.Not.Null, "use・key_ops の無い RSA の JWK");

                foreach (JProperty p in ec.Properties())
                {
                    if (p.Name == "use" || p.Name == "key_ops")
                    {
                        rsaJwk[p.Name] = p.Value.DeepClone();
                    }
                }

                Assert.That(JwsFactory.CreateFromJwk("RS256", rsaJwk), Is.Null, "RSA");
            }
        }

        #endregion

        #region 鍵の組から kid と alg で選ぶ（RFC 7517 4.5）

        /// <summary>RSA の公開鍵の JWK（kid とメンバを足す）</summary>
        private static JObject RsaJwk(RSA rsa, string kid, bool withPrivate = false, string extra = null)
        {
            JObject jwk = withPrivate
                ? JObject.Parse(new RsaPrivateKeyConverter().ParamToJwk(rsa.ExportParameters(true)))
                : JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(rsa.ExportParameters(false)));
            jwk["kid"] = kid;

            if (extra != null)
            {
                foreach (JProperty p in JObject.Parse(extra).Properties())
                {
                    jwk[p.Name] = p.Value;
                }
            }

            return jwk;
        }

        /// <summary>
        /// kty の違う鍵が同じ kid を持つ鍵の組では、alg で選べる（RFC 7517 4.5 の例）。
        /// 以前の GetJwkObject(jwkSet, kid) は、最初に合った鍵を返す（従来どおり）。
        /// </summary>
        [Test]
        [Basis("RFC 7517 4.5（鍵の組では鍵ごとに違う kid を使うべきだが、kty の違う鍵が同じ kid を持つ例がある）")]
        [Basis("OTR-REQ-RFC7517-4.5-1")]
        public void SelectJwkForVerify_ByAlg()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                JwkSet set = new JwkSet();
                set.keys.Add(Rfc7520EcJwk(",\"kid\":\"k1\""));
                set.keys.Add(RsaJwk(rsa, "k1"));

                Assert.That((string)JwkSet.GetJwkObject(set, "k1", "ES512")["kty"], Is.EqualTo("EC"));
                Assert.That((string)JwkSet.GetJwkObject(set, "k1", "RS256")["kty"], Is.EqualTo("RSA"));
                Assert.That((string)JwkSet.GetJwkObject(set, "k1", "PS256")["kty"], Is.EqualTo("RSA"));
                Assert.That(JwkSet.GetJwkObject(set, "k1", "ES256"), Is.Null, "crv の合わない alg");
                Assert.That(JwkSet.GetJwkObject(set, "K1", "RS256"), Is.Null, "kid は大文字小文字を区別する");
                Assert.That(JwkSet.GetJwkObject(set, "k1", null), Is.Null);
                Assert.That(JwkSet.GetJwkObject(set, null, "RS256"), Is.Null);
                Assert.That(JwkSet.GetJwkObject(null, "k1", "RS256"), Is.Null);

                Assert.That((string)JwkSet.GetJwkObject(set, "k1")["kty"], Is.EqualTo("EC"), "kid だけで引く口は、最初に合った鍵（従来どおり）");

                JWS verifier = JwsFactory.CreateFromJwk("ES512", JwkSet.GetJwkObject(set, "k1", "ES512"));
                Assert.That(verifier.Verify(Rfc7520Es512), Is.True);
            }
        }

        /// <summary>
        /// 鍵の組に壊れた RSA の JWK（n が base64url でない・e が無い）が在っても、ほかの鍵は選べて検証に使える。
        /// 壊れた鍵を選んでも、検証器を作らず null を返す（例外にしない）。#878
        /// </summary>
        [Test]
        [Basis("設計：JwsFactory.CreateFromJwk の remarks（外から来る値を扱うため、読めなければ例外にせず null）")]
        [Basis("#878（GHSA-w6j9-cwv2-h6wq：壊れた RSA の JWK 1 本で、鍵の組の全体を読めなくなる）")]
        public void SelectJwkForVerify_MalformedNeighbor()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                JObject good = RsaJwk(rsa, "good");
                JObject badN = RsaJwk(rsa, "badN");
                badN["n"] = "!!not base64url!!";
                JObject noE = RsaJwk(rsa, "noE");
                noE.Remove("e");

                JwkSet set = new JwkSet();
                set.keys.Add(badN);
                set.keys.Add(noE);
                set.keys.Add(good);

                JWS_RS256_Param signer = new JWS_RS256_Param(rsa.ExportParameters(true));
                string jws = signer.Create("{\"sub\":\"nunit\"}");

                JWS verifier = JwsFactory.CreateFromJwk("RS256", JwkSet.GetJwkObject(set, "good", "RS256"));
                Assert.That(verifier.Verify(jws), Is.True, "ほかの鍵は使える");
                Assert.That(JwsFactory.CreateFromJwk("RS256", JwkSet.GetJwkObject(set, "badN", "RS256")), Is.Null, "n が壊れた鍵");
                Assert.That(JwsFactory.CreateFromJwk("RS256", JwkSet.GetJwkObject(set, "noE", "RS256")), Is.Null, "e が無い鍵");
            }
        }

        /// <summary>
        /// alg で絞っても 2 本以上が当たれば、曖昧として選ばない。使い方の違う鍵・秘密の値を持つ鍵は、候補にしない。
        /// </summary>
        [Test]
        [Basis("RFC 7517 4.5（鍵の組の中では、鍵ごとに違う kid を使うべき）")]
        [Basis("RFC 7517 4.2（use が sig でない鍵は署名に使わない）")]
        [Basis("Project Wycheproof testvectors_v1（DuplicateKid・MixedKeySet。RFC で決まっていないが、断るのがよい）")]
        [Basis("OTR-REQ-RFC7517-4.5-1")]
        public void SelectJwkForVerify_AmbiguousOrNotUsable()
        {
            using (RSA a = RSA.Create(2048))
            using (RSA b = RSA.Create(2048))
            {
                // 同じ kid の RSA が 2 本：曖昧
                JwkSet duplicate = new JwkSet();
                duplicate.keys.Add(RsaJwk(a, "k1"));
                duplicate.keys.Add(RsaJwk(b, "k1"));
                Assert.That(JwkSet.GetJwkObject(duplicate, "k1", "RS256"), Is.Null, "同じ kid の RSA が 2 本");

                // 暗号化用の鍵は候補にしないので、署名用の 1 本を選ぶ
                JwkSet byUse = new JwkSet();
                byUse.keys.Add(RsaJwk(a, "k1", extra: "{\"use\":\"enc\"}"));
                byUse.keys.Add(RsaJwk(b, "k1", extra: "{\"use\":\"sig\"}"));
                Assert.That((string)JwkSet.GetJwkObject(byUse, "k1", "RS256")["n"], Is.EqualTo((string)byUse.keys[1]["n"]));

                // 秘密の値を持つ鍵は候補にしない（公開鍵だけが残れば、それを選ぶ）
                JwkSet withPrivate = new JwkSet();
                withPrivate.keys.Add(RsaJwk(a, "k1", withPrivate: true));
                Assert.That(JwkSet.GetJwkObject(withPrivate, "k1", "RS256"), Is.Null, "秘密鍵だけ");
                withPrivate.keys.Add(RsaJwk(b, "k1"));
                Assert.That((string)JwkSet.GetJwkObject(withPrivate, "k1", "RS256")["n"], Is.EqualTo((string)withPrivate.keys[1]["n"]));

                // 共通鍵（oct）は、HS* では選ばない（公開の鍵の組の共通鍵は使わない）
                JwkSet oct = new JwkSet();
                oct.keys.Add(JObject.Parse("{\"kty\":\"oct\",\"kid\":\"k1\",\"k\":\"" +
                    CustomEncode.ToBase64UrlString(new byte[32]) + "\"}"));
                Assert.That(JwkSet.GetJwkObject(oct, "k1", "HS256"), Is.Null);
            }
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
