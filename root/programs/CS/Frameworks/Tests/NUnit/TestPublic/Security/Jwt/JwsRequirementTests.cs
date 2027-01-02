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
//* クラス名        ：JwsRequirementTests
//* クラス日本語名  ：JWS・JWA の署名の要求の一覧（Public/Security/ANALYSIS.requirement.md）の隙間を埋める単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/14  玄人 幸道         新規作成（#756）
//*  2026/12/19  玄人 幸道         ペイロードをバイト列で扱う口（Create(byte[])・Verify(…, out byte[])）と、ヘッダの cty のテストを足した（#826）
//*  2026/12/31  玄人 幸道         RFC 7520 の 4.4（HS256）と 6（入れ子の中の JWS。PS256）の例を足した（#880）
//*  2027/01/02  玄人 幸道         ヘッダが JSON の文法に合わない JWS を断るテスト（HeaderNotJsonGrammar_Rejected）を足した（RFC 7515 10.12。#890）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestPublic.Security.Jwt
{
    /// <summary>JWS・JWA の署名の要求の一覧（Public/Security/ANALYSIS.requirement.md）の隙間を埋める単体テスト</summary>
    /// <remarks>
    /// **要求の一覧（Public/Security/ANALYSIS.requirement.md の 1 節）で「無い」だった行**を、ここで測る（#756）。
    /// 根拠（[Basis]）には、仕様の節と、一覧の行の ID（OTR-REQ-…）を並べる。
    /// 既に測っている行は、それぞれのテスト（JwsRsaTests・JwsEcdsaParamTests・JwsHmacTests・JoseCaseSensitiveTests など）が受け持つ。
    /// </remarks>
    [TestFixture]
    public class JwsRequirementTests
    {
        /// <summary>RFC 7520 3.3（RSA 2048 ビットの公開鍵。図 3）</summary>
        private const string Rfc7520RsaPublicJwk =
            "{\"kty\":\"RSA\",\"kid\":\"bilbo.baggins@hobbiton.example\",\"use\":\"sig\"," +
            "\"n\":\"n4EPtAOCc9AlkeQHPzHStgAbgs7bTZLwUBZdR8_KuKPEHLd4rHVTeT-O-XV2jRojdNhxJWTDvNd7nqQ0VEiZQHz_AJmSCpMaJMRBSFKrKb2wqV" +
            "wGU_NsYOYL-QtiWN2lbzcEe6XC0dApr5ydQLrHqkHHig3RBordaZ6Aj-oBHqFEHYpPe7Tpe-OfVfHd1E6cS6M1FZcD1NNLYD5lFHpPI9bTwJlsde" +
            "3uhGqC0ZCuEHg8lhzwOHrtIQbS0FVbb9k3-tVTU4fg_3L_vniUFAKwuCLqKnS2BYwdq_mzSnbLY7h_qixoR7jig3__kRhuaxwUkRz5iaiQkqgc5g" +
            "HdrNP5zw\",\"e\":\"AQAB\"}";

        /// <summary>RFC 7520 3.1（P-521 の公開鍵。図 1）</summary>
        private const string Rfc7520EcPublicJwk =
            "{\"kty\":\"EC\",\"kid\":\"bilbo.baggins@hobbiton.example\",\"use\":\"sig\",\"crv\":\"P-521\"," +
            "\"x\":\"AHKZLLOsCOzz5cY97ewNUajB957y-C-U88c3v13nmGZx6sYl_oJXu9A5RkTKqjqvjyekWF-7ytDyRXYgCF5cj0Kt\"," +
            "\"y\":\"AdymlHvOiLxXkEhayXQnNCvDX4h9htZaCJN34kfmC6pV5OhQHiraVySsUdaQkAgDPrwQrJmbnX9cwlGfP-HqHZR1\"}";

        /// <summary>RFC 7520 6.1（入れ子の例の署名に使う RSA 2048 ビットの鍵の公開鍵。図 224 の n・e）</summary>
        private const string Rfc7520NestedRsaPublicJwk =
            "{\"kty\":\"RSA\",\"kid\":\"hobbiton.example\",\"use\":\"sig\"," +
            "\"n\":\"kNrPIBDXMU6fcyv5i-QHQAQ-K8gsC3HJb7FYhYaw8hXbNJa-t8q0lDKwLZgQXYV-ffWxXJv5GGrlZE4GU52lfMEegTDzYTrRQ3tepgKFjMGg6Iy6f" +
            "kl1ZNsx2gEonsnlShfzA9GJwRTmtKPbk1s-hwx1IU5AT-AIelNqBgcF2vE5W25_SGGBoaROVdUYxqETDggM1z5cKV4ZjDZ8-lh4oVB07bkac6LQdHpJUUyS" +
            "H_Er20DXx30Kyi97PciXKTS-QKXnmm8ivyRCmux22ZoPUind2BKC5OiG4MwALhaL2Z2k8CsRdfy-7dg7z41Rp6D0ZeEvtaUp4bX4aKraL4rTfw\"," +
            "\"e\":\"AQAB\"}";

        /// <summary>RFC 7520 3.5（HMAC SHA-256 の対称鍵。図 5）</summary>
        private const string Rfc7520HmacJwk =
            "{\"kty\":\"oct\",\"kid\":\"018c0ae5-4d9b-471b-bfd6-eef314bc7037\",\"use\":\"sig\",\"alg\":\"HS256\"," +
            "\"k\":\"hJtXIZ2uSN5kbQfbtTNWbpdmhkV8FJG-Onbc6mxCcYg\"}";

        /// <summary>RFC 7520 4 の署名の例の、ヘッダと本文の後ろ（共通の本文）</summary>
        private const string Rfc7520Payload =
            "SXTigJlzIGEgZGFuZ2Vyb3VzIGJ1c2luZXNzLCBGcm9kbywgZ29pbmcgb3V0IHlvdXIgZG9vci4gWW91IHN0ZXAgb250byB0aGUgcm9hZCwgYW5kIGlm" +
            "IHlvdSBkb24ndCBrZWVwIHlvdXIgZmVldCwgdGhlcmXigJlzIG5vIGtub3dpbmcgd2hlcmUgeW91IG1pZ2h0IGJlIHN3ZXB0IG9mZiB0by4";

        /// <summary>HMAC の鍵（32 オクテット）</summary>
        private static readonly byte[] HmacKey = CustomEncode.StringToByte("0123456789abcdef0123456789abcdef", CustomEncode.UTF_8);

        /// <summary>JWS の各部を base64url にする</summary>
        private static string B64(string s)
        {
            return CustomEncode.ToBase64UrlString(CustomEncode.StringToByte(s, CustomEncode.UTF_8));
        }

        /// <summary>任意のヘッダ（JSON の文字列そのまま）で、HS256 の JWS を作る</summary>
        private static string SignHs256(string headerJson, string payloadJson)
        {
            string input = B64(headerJson) + "." + B64(payloadJson);

            using (HMACSHA256 mac = new HMACSHA256(HmacKey))
            {
                return input + "." + CustomEncode.ToBase64UrlString(
                    mac.ComputeHash(CustomEncode.StringToByte(input, CustomEncode.UTF_8)));
            }
        }

        /// <summary>任意のヘッダ（JSON の文字列そのまま）で、指定の方式の JWS を作り、その検証器と組にする</summary>
        /// <param name="alg">HS256・RS256・ES256</param>
        /// <returns>署名する関数（ヘッダ・本文 → JWS）と、検証器</returns>
        private static Tuple<Func<string, string, string>, JWS> SignerAndVerifier(string alg)
        {
            switch (alg)
            {
                case "HS256":
                    return Tuple.Create<Func<string, string, string>, JWS>(SignHs256, new JWS_HS256(HmacKey));

                case "RS256":
                    RSA rsa = RSA.Create(2048);
                    return Tuple.Create<Func<string, string, string>, JWS>((h, p) =>
                    {
                        string input = B64(h) + "." + B64(p);
                        return input + "." + CustomEncode.ToBase64UrlString(rsa.SignData(
                            CustomEncode.StringToByte(input, CustomEncode.UTF_8), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
                    }, new JWS_RS256_Param(rsa.ExportParameters(false)));

                default:
                    JWS_ES256_Param es = new JWS_ES256_Param();
                    ECDsa ecdsa = ECDsa.Create(es.ECDsaPrivateParameters);
                    return Tuple.Create<Func<string, string, string>, JWS>((h, p) =>
                    {
                        string input = B64(h) + "." + B64(p);
                        return input + "." + CustomEncode.ToBase64UrlString(ecdsa.SignData(
                            CustomEncode.StringToByte(input, CustomEncode.UTF_8), HashAlgorithmName.SHA256));
                    }, new JWS_ES256_Param(es.ECDsaPublicParameters, false));
            }
        }

        /// <summary>検証が通らない（false を返すか、例外で断る）</summary>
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

        #region 別の実装の例（RFC 7520）

        /// <summary>RFC 7520 4.1〜4.3 の JWS（RS256・PS384・ES512）</summary>
        public static IEnumerable<TestCaseData> Rfc7520Signatures()
        {
            yield return new TestCaseData("RS256", Rfc7520RsaPublicJwk,
                "eyJhbGciOiJSUzI1NiIsImtpZCI6ImJpbGJvLmJhZ2dpbnNAaG9iYml0b24uZXhhbXBsZSJ9." + Rfc7520Payload + "." +
                "MRjdkly7_-oTPTS3AXP41iQIGKa80A0ZmTuV5MEaHoxnW2e5CZ5NlKtainoFmKZopdHM1O2U4mwzJdQx996ivp83xuglII7PNDi84wnB-BDkoBwA78185hX-Es4J" +
                "IwmDLJK3lfWRa-XtL0RnltuYv746iYTh_qHRD68BNt1uSNCrUCTJDt5aAE6x8wW1Kt9eRo4QPocSadnHXFxnt8Is9UzpERV0ePPQdLuW3IS_de3xyIrDaLGdjluP" +
                "xUAhb6L2aXic1U12podGU0KLUQSE_oI-ZnmKJ3F4uOZDnd6QZWJushZ41Axf_fcIe8u9ipH84ogoree7vjbU5y18kDquDg")
                .SetName("Rfc7520_4_1_RS256");

            yield return new TestCaseData("PS384", Rfc7520RsaPublicJwk,
                "eyJhbGciOiJQUzM4NCIsImtpZCI6ImJpbGJvLmJhZ2dpbnNAaG9iYml0b24uZXhhbXBsZSJ9." + Rfc7520Payload + "." +
                "cu22eBqkYDKgIlTpzDXGvaFfz6WGoz7fUDcfT0kkOy42miAh2qyBzk1xEsnk2IpN6-tPid6VrklHkqsGqDqHCdP6O8TTB5dDDItllVo6_1OLPpcbUrhiUSMxbbXU" +
                "vdvWXzg-UD8biiReQFlfz28zGWVsdiNAUf8ZnyPEgVFn442ZdNqiVJRmBqrYRXe8P_ijQ7p8Vdz0TTrxUeT3lm8d9shnr2lfJT8ImUjvAA2Xez2Mlp8cBE5awDzT" +
                "0qI0n6uiP1aCN_2_jLAeQTlqRHtfa64QQSUmFAAjVKPbByi7xho0uTOcbH510a6GYmJUAfmWjwZ6oD4ifKo8DYM-X72Eaw")
                .SetName("Rfc7520_4_2_PS384");

            yield return new TestCaseData("ES512", Rfc7520EcPublicJwk,
                "eyJhbGciOiJFUzUxMiIsImtpZCI6ImJpbGJvLmJhZ2dpbnNAaG9iYml0b24uZXhhbXBsZSJ9." + Rfc7520Payload + "." +
                "AE_R_YZCChjn4791jSQCrdPZCNYqHXCTZH0-JZGYNlaAjP2kqaluUIIUnC9qvbu9Plon7KRTzoNEuT4Va2cmL1eJAQy3mtPBu_u_sDDyYjnAMDxXPn7XrT0lw-kv" +
                "AD890jl8e2puQens_IEKBpHABlsbEPX6sFY8OcGDqoRuBomu9xQ2")
                .SetName("Rfc7520_4_3_ES512");

            yield return new TestCaseData("PS256", Rfc7520NestedRsaPublicJwk,
                "eyJhbGciOiJQUzI1NiIsInR5cCI6IkpXVCJ9." +
                "eyJpc3MiOiJob2JiaXRvbi5leGFtcGxlIiwiZXhwIjoxMzAwODE5MzgwLCJodHRwOi8vZXhhbXBsZS5jb20vaXNfcm9vdCI6dHJ1ZX0." +
                "dPpMqwRZxFYi1UfcDAaf8M99o7kwUWtiXZ-ByvVuJih4MhJ_aZqciprz0OWaIAkIvn1qskChirjKvY9ESZNUCP4JjvfyPS-nqjJxYoA5ztWOyFk2cZNIPXjc" +
                "JXSQwXPO9tEe-v4VSqgD0aKHqPxYog4N6Cz1lKph1U1sYDSI67_bLL7elg_vkjfMp5_W5l5LuUYGMeh6hxQIaIUXf9EwV2JmvTMuZ-vBOWy0Sniy1EFo72CR" +
                "TvmtrIf5AROo5MNliY3KtUxeP-SOmD-LEYwW9SlkohYzMVAZDDOrVbv7KVRHpeYNaK75KEQqdCEEkS_rskZS-Qtt_nlegTWh1mEYaA")
                .SetName("Rfc7520_6_PS256");
        }

        /// <summary>
        /// 別の実装が作った JWS（RFC 7520 の例）を、公開鍵の JWK から作った検証器で検証できる。1 文字変えれば通らない。
        /// </summary>
        /// <param name="alg">alg</param>
        /// <param name="jwk">公開鍵の JWK</param>
        /// <param name="jws">JWS（Compact Serialization）</param>
        [TestCaseSource(nameof(Rfc7520Signatures))]
        [Basis("RFC 7520 4.1（RS256）・4.2（PS384）・4.3（ES512）の JWS の例")]
        [Basis("RFC 7520 6.3（入れ子の例の、中の JWS。PS256。図 228。外側の JWE は A128GCM で、部品が持たないので確かめない）")]
        [Basis("RFC 7518 3.3（RSASSA-PKCS1-v1_5）・3.5（RSASSA-PSS。MGF1 は同じハッシュ、ソルトはハッシュの出力と同じ長さ）・3.4（ECDSA。R と S を連ねる）")]
        [Basis("RFC 7515 5.2 の手順 8・10（署名を検証し、通らなければ無効）")]
        [Basis("OTR-REQ-RFC7518-3.3-1")]
        [Basis("OTR-REQ-RFC7518-3.4-1")]
        [Basis("OTR-REQ-RFC7518-3.5-1")]
        public void Rfc7520_Verify(string alg, string jwk, string jws)
        {
            JWS verifier = JwsFactory.CreateFromJwk(alg, JObject.Parse(jwk));
            Assert.That(verifier, Is.Not.Null);
            Assert.That(verifier.Verify(jws), Is.True);

            string[] parts = jws.Split('.');
            string tampered = parts[0] + "." + B64("{\"x\":1}") + "." + parts[2];
            Assert.That(verifier.Verify(tampered), Is.False, "本文を変えれば通らない");
        }

        /// <summary>
        /// 別の実装が作った HS256 の JWS（RFC 7520 4.4 の例）を、対称鍵の JWK から作った検証器で検証できる。1 文字変えれば通らない。
        /// </summary>
        [Test]
        [Basis("RFC 7520 4.4（HS256。鍵は 3.5 の図 5、JWS は図 34）")]
        [Basis("RFC 7518 3.2（HMAC SHA-2）")]
        [Basis("RFC 7515 5.2 の手順 8・10（署名を検証し、通らなければ無効）")]
        public void Rfc7520_4_4_HS256()
        {
            string jws =
                "eyJhbGciOiJIUzI1NiIsImtpZCI6IjAxOGMwYWU1LTRkOWItNDcxYi1iZmQ2LWVlZjMxNGJjNzAzNyJ9." + Rfc7520Payload + "." +
                "s0h6KThzkfBBBkLspW1h84VsJZFTsPPqMDA7g1Md7p0";

            JWS verifier = new JWS_HS256(Rfc7520HmacJwk);
            Assert.That(verifier.Verify(jws), Is.True);

            string[] parts = jws.Split('.');
            string tampered = parts[0] + "." + B64("{\"x\":1}") + "." + parts[2];
            Assert.That(verifier.Verify(tampered), Is.False, "本文を変えれば通らない");
        }

        #endregion

        #region ヘッダ（RFC 7515 4・5.2・10）

        /// <summary>
        /// 署名の無い JWS（alg が none）と、alg の無い JWS は、どの検証器でも通らない。
        /// </summary>
        [Test]
        [Basis("RFC 7518 3.6（実装は、既定で、署名の無い JWS を受けてはならない）")]
        [Basis("RFC 7515 4.1.1（alg は必須）・5.2 の手順 8（検証は alg が表す方式で行い、alg は在らなければならない）")]
        [Basis("OTR-REQ-RFC7518-3.6-1")]
        [Basis("OTR-REQ-RFC7515-5.2-8")]
        public void AlgNoneOrMissing_Rejected()
        {
            string payload = B64("{\"sub\":\"nunit\"}");
            string none = B64("{\"alg\":\"none\"}") + "." + payload + ".";
            string missing = SignHs256("{\"typ\":\"JWT\"}", "{\"sub\":\"nunit\"}");

            JWS[] verifiers =
            {
                new JWS_HS256(HmacKey),
                JwsFactory.CreateFromJwk("RS256", JObject.Parse(Rfc7520RsaPublicJwk)),
                JwsFactory.CreateFromJwk("ES512", JObject.Parse(Rfc7520EcPublicJwk))
            };

            foreach (JWS verifier in verifiers)
            {
                Assert.That(IsRejected(() => verifier.Verify(none)), Is.True, verifier.GetType().Name + "：alg が none");
            }

            Assert.That(IsRejected(() => verifiers[0].Verify(missing)), Is.True, "alg が無い");
        }

        /// <summary>
        /// ヘッダの名前が重なれば、断るか、後ろの値を使う。前の値（検証器の alg）で通してはならない。
        /// （断るか後ろの値を使うかは、仕様がどちらも許すので、確かめない）
        /// </summary>
        [Test]
        [Basis("RFC 7515 4（ヘッダの名前が重なる JWS は、断るか、字句の上で最後の値だけを返す JSON の読み手を使う）")]
        [Basis("OTR-REQ-RFC7515-4-1")]
        [TestCase("HS256")]
        [TestCase("RS256")]
        [TestCase("ES256")]
        public void DuplicateHeader_DoesNotUseFirst(string alg)
        {
            Tuple<Func<string, string, string>, JWS> sv = SignerAndVerifier(alg);
            string jws = sv.Item1("{\"alg\":\"" + alg + "\",\"alg\":\"none\"}", "{\"sub\":\"nunit\"}");
            Assert.That(IsRejected(() => sv.Item2.Verify(jws)), Is.True);
        }

        /// <summary>
        /// ヘッダが JSON のオブジェクトでなければ・JSON の後ろに余分な文字があれば、通らない。
        /// </summary>
        /// <param name="headerJson">ヘッダ（JSON の文字列そのまま）</param>
        [TestCase("{\"alg\":\"HS256\"}ABCD")]
        [TestCase("[\"HS256\"]")]
        [TestCase("\"HS256\"")]
        [Basis("RFC 7515 10.12（有効な JSON の後ろに余分な文字が続く JWS は、無効としなければならない）")]
        [Basis("RFC 7515 5.2 の手順 3（ヘッダは、完全に有効な JSON のオブジェクトであることを確かめる）")]
        [Basis("OTR-REQ-RFC7515-5.2-3")]
        public void HeaderNotJsonObject_Rejected(string headerJson)
        {
            foreach (string alg in new[] { "HS256", "RS256", "ES256" })
            {
                Tuple<Func<string, string, string>, JWS> sv = SignerAndVerifier(alg);
                string jws = sv.Item1(headerJson.Replace("HS256", alg), "{\"sub\":\"nunit\"}");
                Assert.That(IsRejected(() => sv.Item2.Verify(jws)), Is.True, alg);
            }
        }

        /// <summary>
        /// ヘッダが JSON の文法に合わなければ（Newtonsoft.Json が受ける寛容な形でも）、通らない。同じヘッダを正しい JSON にすれば通る。
        /// </summary>
        /// <param name="headerJson">ヘッダ（JSON の文字列そのまま。HS256 は alg に置き換える）</param>
        [TestCase("{'alg':'HS256'}", Description = "一重引用符")]
        [TestCase("{alg:\"HS256\"}", Description = "引用符の無い名前")]
        [TestCase("{\"alg\":\"HS256\",}", Description = "末尾のカンマ")]
        [TestCase("{\"alg\":\"HS256\"/*c*/}", Description = "コメント")]
        [TestCase("\uFEFF{\"alg\":\"HS256\"}", Description = "BOM")]
        [Basis("RFC 7515 10.12（JSON の文法に合わない入力は、丸ごと断らなければならない）")]
        [Basis("RFC 7515 5.2 の手順 3（ヘッダは、完全に有効な JSON のオブジェクトであることを確かめる）")]
        [Basis("OTR-REQ-RFC7515-5.2-3")]
        [Basis("OTR-THR-RFC7515-10.12-2")]
        public void HeaderNotJsonGrammar_Rejected(string headerJson)
        {
            foreach (string alg in new[] { "HS256", "RS256", "ES256" })
            {
                Tuple<Func<string, string, string>, JWS> sv = SignerAndVerifier(alg);
                Assert.That(sv.Item2.Verify(sv.Item1("{\"alg\":\"" + alg + "\"}", "{\"sub\":\"nunit\"}")), Is.True, alg + "：正しい JSON のヘッダ");

                string jws = sv.Item1(headerJson.Replace("HS256", alg), "{\"sub\":\"nunit\"}");
                Assert.That(IsRejected(() => sv.Item2.Verify(jws)), Is.True, alg);
            }
        }

        /// <summary>
        /// alg は、エスケープを解いてから、そのままの文字で比べる（"HS256" は "HS256" と同じ）。
        /// </summary>
        [Test]
        [Basis("RFC 7515 10.13（名前と alg は、エスケープを解いた後、そのままの文字で比べる）")]
        [Basis("OTR-REQ-RFC7515-10.13-1")]
        public void EscapedAlg_ComparedAfterUnescape()
        {
            foreach (string alg in new[] { "HS256", "RS256", "ES256" })
            {
                Tuple<Func<string, string, string>, JWS> sv = SignerAndVerifier(alg);
                string jws = sv.Item1("{\"alg\":\"" + alg.Substring(0, 2) + "\\u0032\\u00356\"}", "{\"sub\":\"nunit\"}");
                Assert.That(sv.Item2.Verify(jws), Is.True, alg);
            }
        }

        /// <summary>
        /// 仕様に無いヘッダ（crit に挙げていないもの）は、分からなくても無視する（検証は通る）。
        /// </summary>
        [Test]
        [Basis("RFC 7515 4（この仕様に無いヘッダは、crit に挙げていなければ、分からないときは無視しなければならない）")]
        [Basis("OTR-REQ-RFC7515-4-2")]
        public void UnknownHeader_Ignored()
        {
            string jws = SignHs256("{\"alg\":\"HS256\",\"x-nunit\":{\"a\":[1,2]}}", "{\"sub\":\"nunit\"}");
            Assert.That(new JWS_HS256(HmacKey).Verify(jws), Is.True);
        }

        /// <summary>
        /// RSASSA-PKCS1-v1_5 の署名に埋まったハッシュが alg と違えば（RS256 の JWS を SHA-512 で署名）、通らない。
        /// </summary>
        [Test]
        [Basis("RFC 7515 10.6（署名の値に埋まったアルゴリズムの情報が、alg と合うことを確かめなければならない）")]
        [Basis("OTR-REQ-RFC7515-10.6-1")]
        public void Rsa_HashInSignatureMustMatchAlg()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                string input = B64("{\"alg\":\"RS256\"}") + "." + B64("{\"sub\":\"nunit\"}");
                byte[] data = CustomEncode.StringToByte(input, CustomEncode.UTF_8);
                JWS verifier = new JWS_RS256_Param(rsa.ExportParameters(false));

                byte[] sha256 = rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                Assert.That(verifier.Verify(input + "." + CustomEncode.ToBase64UrlString(sha256)), Is.True, "SHA-256 なら通る");

                byte[] sha512 = rsa.SignData(data, HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1);
                Assert.That(IsRejected(() => verifier.Verify(input + "." + CustomEncode.ToBase64UrlString(sha512))), Is.True);
            }
        }

        #endregion

        #region 署名の値（RFC 7518 3.4）

        /// <summary>
        /// ES256 の署名の値は 64 オクテットの R || S。長さが違えば、通らない（DER の形も受けない）。
        /// </summary>
        [Test]
        [Basis("RFC 7518 3.4（ES256 の JWS の署名は 64 オクテットでなければならず、違えば検証は失敗する）")]
        [Basis("OTR-REQ-RFC7518-3.4-2")]
        public void Es256_SignatureNot64Octets_Rejected()
        {
            JWS_ES256_Param signer = new JWS_ES256_Param();
            string jws = signer.Create("{\"sub\":\"nunit\"}");
            JWS_ES256_Param verifier = new JWS_ES256_Param(signer.ECDsaPublicParameters, false);
            Assert.That(verifier.Verify(jws), Is.True);

            string[] parts = jws.Split('.');
            byte[] sign = CustomEncode.FromBase64UrlString(parts[2]);
            Assert.That(sign.Length, Is.EqualTo(64));

            byte[] longer = new byte[65];
            Array.Copy(sign, 0, longer, 1, 64);
            byte[] shorter = new byte[63];
            Array.Copy(sign, 1, shorter, 0, 63);

            byte[] der = ToDer(sign);

            foreach (byte[] wrong in new[] { longer, shorter, der })
            {
                Assert.That(IsRejected(() => verifier.Verify(parts[0] + "." + parts[1] + "." + CustomEncode.ToBase64UrlString(wrong))),
                    Is.True, wrong.Length + " オクテット");
            }
        }

        /// <summary>R || S（各 32 オクテット）を、DER の SEQUENCE { INTEGER r, INTEGER s } にする</summary>
        private static byte[] ToDer(byte[] rs)
        {
            List<byte> body = new List<byte>();

            for (int i = 0; i < 2; i++)
            {
                List<byte> n = new List<byte>(new ArraySegment<byte>(rs, i * 32, 32));
                while (n.Count > 1 && n[0] == 0 && (n[1] & 0x80) == 0) { n.RemoveAt(0); }
                if ((n[0] & 0x80) != 0) { n.Insert(0, 0); }
                body.Add(0x02);
                body.Add((byte)n.Count);
                body.AddRange(n);
            }

            body.Insert(0, (byte)body.Count);
            body.Insert(0, 0x30);
            return body.ToArray();
        }

        #endregion

        #region 作る JWS の形（RFC 7515 2・7.1）

        /// <summary>
        /// 作る JWS は、3 つの部分を 2 つの "." で連ね、各部分は詰め物（=）の無い base64url。
        /// </summary>
        [Test]
        [Basis("RFC 7515 7.1（Compact Serialization は、ヘッダ・本文・署名の base64url を \".\" で連ねる）")]
        [Basis("RFC 7515 2（Base64url Encoding は、URL と ファイル名に安全な文字で、末尾の = をすべて除く）")]
        [Basis("OTR-REQ-RFC7515-7.1-1")]
        public void Create_CompactSerialization()
        {
            JWS[] signers = { new JWS_HS256(HmacKey), new JWS_RS256_Param(), new JWS_ES256_Param() };

            foreach (JWS signer in signers)
            {
                // 長さを変えて、詰め物が要る長さも通す
                foreach (string payload in new[] { "{}", "{\"a\":1}", "{\"ab\":12}" })
                {
                    string jws = signer.Create(payload);
                    Assert.That(jws.Split('.'), Has.Length.EqualTo(3), signer.GetType().Name);
                    Assert.That(jws, Does.Match("^[A-Za-z0-9_\\-]+\\.[A-Za-z0-9_\\-]+\\.[A-Za-z0-9_\\-]+$"), signer.GetType().Name);
                }
            }
        }

        #endregion

        #region kid（RFC 7515 4.1.4・RFC 7517 4.5）

        /// <summary>kid は大文字小文字を区別して引く。</summary>
        [Test]
        [Basis("RFC 7515 4.1.4（kid の値は、大文字小文字を区別する文字列）")]
        [Basis("RFC 7517 4.5（同じ）")]
        [Basis("OTR-REQ-RFC7515-4.1.4-1")]
        public void Kid_CaseSensitive()
        {
            JwkSet set = new JwkSet();
            JwkSet.AddJwkToJwkSet(set, JObject.Parse(Rfc7520RsaPublicJwk));

            Assert.That(JwkSet.GetJwkObject(set, "bilbo.baggins@hobbiton.example"), Is.Not.Null);
            Assert.That(JwkSet.GetJwkObject(set, "Bilbo.Baggins@hobbiton.example"), Is.Null);
        }

        #endregion

        #region ペイロードをバイト列で扱う口（RFC 7515 2。#826）

        /// <summary>UTF-8 として正しくないバイト列</summary>
        private static readonly byte[] NotUtf8 = new byte[] { 0xFF, 0x00, 0xC3, 0x28, 0x80, 0x41, 0xFE };

        /// <summary>方式ごとの、署名器と検証器（同じ鍵の組）</summary>
        private static Tuple<JWS, JWS> SignerAndVerifierOfComponent(string alg)
        {
            switch (alg)
            {
                case "HS256":
                    return Tuple.Create<JWS, JWS>(new JWS_HS256(HmacKey), new JWS_HS256(HmacKey));

                case "RS256":
                    JWS_RS256_Param rs = new JWS_RS256_Param();
                    return Tuple.Create<JWS, JWS>(rs, new JWS_RS256_Param(rs.RsaPublicParameters));

                default:
                    JWS_ES256_Param es = new JWS_ES256_Param();
                    return Tuple.Create<JWS, JWS>(es, new JWS_ES256_Param(es.ECDsaPublicParameters, false));
            }
        }

        /// <summary>
        /// 別の実装が作った JWS（RFC 7520 4.1）を、ペイロードを返す口で検証すると、RFC 7520 の平文のオクテット列（UTF-8）が返る。
        /// 1 文字変えれば通らず、ペイロードは返さない。
        /// </summary>
        [Test]
        [Basis("RFC 7520 4（署名の例の平文：図 7）・4.1（RS256 の JWS）")]
        [Basis("RFC 7515 5.2 の手順 8・10（署名を検証し、通らなければ無効）")]
        public void Rfc7520_VerifyBytes()
        {
            string jws = null;
            foreach (TestCaseData data in Rfc7520Signatures())
            {
                if ((string)data.Arguments[0] == "RS256")
                {
                    jws = (string)data.Arguments[2];
                }
            }

            JWS verifier = JwsFactory.CreateFromJwk("RS256", JObject.Parse(Rfc7520RsaPublicJwk));
            byte[] payload;
            Assert.That(verifier.Verify(jws, out payload), Is.True);
            Assert.That(payload, Is.EqualTo(Encoding.UTF8.GetBytes(
                "It\u2019s a dangerous business, Frodo, going out your door. You step onto the road, and if you don't keep your feet, " +
                "there\u2019s no knowing where you might be swept off to.")));

            string[] parts = jws.Split('.');
            Assert.That(verifier.Verify(parts[0] + "." + B64("{\"x\":1}") + "." + parts[2], out payload), Is.False);
            Assert.That(payload, Is.Empty);
        }

        /// <summary>
        /// 任意のバイト列（UTF-8 として正しくないもの・空）を、Create(byte[]) で署名し、Verify(…, out byte[]) で戻すと、元と一致する。
        /// </summary>
        /// <param name="alg">alg</param>
        [TestCase("HS256")]
        [TestCase("RS256")]
        [TestCase("ES256")]
        [Basis("RFC 7515 2（JWS Payload は任意のオクテット列）・5.1（作る）・5.2（検証する）")]
        public void Bytes_RoundTrip(string alg)
        {
            Tuple<JWS, JWS> pair = SignerAndVerifierOfComponent(alg);

            foreach (byte[] plain in new[] { NotUtf8, new byte[0] })
            {
                string jws = pair.Item1.Create(plain);

                byte[] payload;
                Assert.That(pair.Item2.Verify(jws, out payload), Is.True);
                Assert.That(payload, Is.EqualTo(plain));
                Assert.That(pair.Item2.Verify(jws), Is.True, "既存の検証の口も通る");
            }
        }

        /// <summary>
        /// 文字列の口（Create(string)）の出力は、文字列を UTF-8 にしたバイト列を Create(byte[]) に渡したものと同じ（HS256 は決定的）。
        /// 既存の口の出力（ヘッダ・ペイロード・署名）が変わっていないことも、手で組み立てた JWS と比べて確かめる。
        /// </summary>
        [Test]
        [Basis("RFC 7515 5.1（JWS の作り方）・RFC 7518 3.2（HS256）、設計（JWS_HMACSHA.Create(string) の remarks）")]
        public void StringAndBytes_SameJws()
        {
            const string json = "{\"sub\":\"日本語\"}";
            JWS jws = new JWS_HS256(HmacKey);

            string byString = jws.Create(json);
            Assert.That(jws.Create(Encoding.UTF8.GetBytes(json)), Is.EqualTo(byString));
            Assert.That(byString, Is.EqualTo(SignHs256("{\"alg\":\"HS256\",\"typ\":\"JWT\"}", json)));
        }

        /// <summary>ペイロードを返す口でも、typ を照合する版は Verify(jwtString, typ) と同じ規則で照合する。</summary>
        [Test]
        [Basis("RFC 7515 4.1.9（typ）、設計（JWS.Verify(jwtString, typ, out payload) の remarks）")]
        public void Bytes_Typ()
        {
            JWS jws = new JWS_HS256(HmacKey);
            string token = jws.Create(NotUtf8); // typ は初期値の JWT

            byte[] payload;
            Assert.That(jws.Verify(token, "jwt", out payload), Is.True);
            Assert.That(payload, Is.EqualTo(NotUtf8));

            Assert.That(jws.Verify(token, JwtConst.AT_JWT, out payload), Is.False);
            Assert.That(payload, Is.Empty);
        }

        /// <summary>
        /// ヘッダの cty は、既定では出さない（作る JWS の形は変わらない）。設定すれば出し、typ を null にすれば typ を出さない。
        /// 検証の口は cty を見ないので、文字列でない cty も、従来どおり無視して検証する。
        /// </summary>
        [Test]
        [Basis("RFC 7515 4.1.9（typ）・4.1.10（cty。どちらも任意）・4（使わないヘッダは無視する）")]
        [Basis("設計（JWS_Header.cty・typ の remarks：既定の cty は null で出さない、typ を null にすれば出さない）")]
        public void Header_Cty()
        {
            JWS jws = new JWS_HS256(HmacKey);
            jws.JWSHeader.typ = null;
            jws.JWSHeader.cty = "example";
            string token = jws.Create(NotUtf8);

            Assert.That(Encoding.UTF8.GetString(CustomEncode.FromBase64UrlString(token.Split('.')[0])),
                Is.EqualTo("{\"alg\":\"HS256\",\"cty\":\"example\"}"));

            byte[] payload;
            Assert.That(jws.Verify(token, out payload), Is.True);
            Assert.That(payload, Is.EqualTo(NotUtf8));

            Assert.That(jws.Verify(SignHs256("{\"alg\":\"HS256\",\"cty\":{\"x\":1}}", "{}")), Is.True,
                "文字列でない cty でも、読み込みで例外にしない");
        }

        /// <summary>利用者が JWS を直に派生したクラス（Create(byte[]) を実装しない）</summary>
        private class StringOnlyJws : JWS
        {
            public override string Create(string payloadJson) { return payloadJson; }

            public override bool Verify(string jwtString) { return false; }
        }

        /// <summary>
        /// Create(byte[]) を実装しない派生は NotSupportedException（抽象にしないので、既存の派生はビルドできる）。
        /// 部品の派生は、null を ArgumentNullException で断る。
        /// </summary>
        [Test]
        [Basis("設計（JWS.Create(byte[]) の remarks：実装しない派生は NotSupportedException。null は受けない）")]
        public void Create_Bytes_NotImplementedOrNull()
        {
            Assert.That(() => new StringOnlyJws().Create(NotUtf8), Throws.TypeOf<NotSupportedException>());

            foreach (string alg in new[] { "HS256", "RS256", "ES256" })
            {
                JWS signer = SignerAndVerifierOfComponent(alg).Item1;
                Assert.That(() => signer.Create((byte[])null), Throws.TypeOf<ArgumentNullException>(), alg);
            }
        }

        /// <summary>形を確かめずに true を返す派生（利用者が JWS を直に派生したもの）</summary>
        private class AlwaysTrueJws : JWS
        {
            public override string Create(string payloadJson) { return payloadJson; }

            public override bool Verify(string jwtString) { return true; }
        }

        /// <summary>
        /// Verify(jwtString) が true でも、Compact Serialization の形でなければ、バイト列を返す版は
        /// 例外でなく false と空の配列を返す。形が合えば、ペイロードを戻す。
        /// </summary>
        [Test]
        [Basis("設計（JWS.Verify(jwtString, out byte[]) の remarks：形でなければ false と空の配列）")]
        public void Bytes_DerivedWithoutShapeCheck_NotThrow()
        {
            byte[] payload;
            foreach (string jws in new[] { "abc", "a.b", "a.b.c.d", "e30.***.c" })
            {
                Assert.That(new AlwaysTrueJws().Verify(jws, out payload), Is.False, jws);
                Assert.That(payload, Is.Empty, jws);
                Assert.That(new AlwaysTrueJws().Verify(jws, null, out payload), Is.False, jws);
                Assert.That(payload, Is.Empty, jws);
            }

            Assert.That(new AlwaysTrueJws().Verify("e30.AAEC.sig", out payload), Is.True);
            Assert.That(payload, Is.EqualTo(new byte[] { 0, 1, 2 }));
        }

        #endregion
    }
}
