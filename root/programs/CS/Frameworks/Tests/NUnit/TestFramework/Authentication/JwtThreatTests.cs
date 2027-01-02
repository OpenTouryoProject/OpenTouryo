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
//* クラス名        ：JwtThreatTests
//* クラス日本語名  ：JWT の脅威の一覧（Public/Security/ANALYSIS.threat.md）のうち、Framework.Authentication が受け持つ行の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/14  玄人 幸道         新規作成（#756）
//*  2026/12/15  玄人 幸道         ペイロードが UTF-8 として正しくない JWT・アサーションを断ることのテストを足した（#820）
//*  2027/01/02  玄人 幸道         JSON の形・引用符・波括弧で包んだ JWT を断ることのテストを足した（#873）
//*  2027/01/02  玄人 幸道         クレームが JSON の文法に合わない JWT を断ることのテスト（CmnJwtToken_Verify_ClaimsNotJsonGrammar_Rejected）を足した（#890）
//**********************************************************************************

using System;
using System.Security.Cryptography;
using System.Text;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestFramework.Authentication
{
    /// <summary>JWT の脅威の一覧（Public/Security/ANALYSIS.threat.md）のうち、Framework.Authentication が受け持つ行の単体テスト</summary>
    /// <remarks>
    /// **脅威の一覧（Public/Security/ANALYSIS.threat.md の 1 節）で「無い」だった行**を、ここで測る（#756）。
    /// 根拠（[Basis]）には、原典の節と、一覧の行の ID（OTR-THR-…）を並べる。
    /// </remarks>
    [TestFixture]
    public class JwtThreatTests
    {
        /// <summary>
        /// Nested JWT（JWS を入れた JWE）は、復号できても、中の JWS の署名が正しくなければ断る。
        /// 同じ JWS を崩さなければ通る（対照）。
        /// </summary>
        [Test]
        [Basis("RFC 8725 3.3（Nested JWT は、外と中の両方の暗号の処理を確かめ、どれかが通らなければ JWT 全体を断る）・2.3（JWE を復号した後、中の署名を確かめない）")]
        [Basis("OTR-THR-RFC8725-2.3-1")]
        public void NestedJwt_InnerSignatureTampered_Rejected()
        {
            JWS signer = new JWS_ES256_Param();
            JWE jwe = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng);
            string jws = signer.Create("{\"sub\":\"user01\"}");
            string payload;

            Assert.That(CmnJwtToken.Verify(jwe.Create(jws), signer, jwe, out payload), Is.True, "崩さなければ通る");

            string[] parts = jws.Split('.');
            byte[] signature = CustomEncode.FromBase64UrlString(parts[2]);
            signature[0] ^= 0x01;
            string tampered = parts[0] + "." + parts[1] + "." + CustomEncode.ToBase64UrlString(signature);

            Assert.That(CmnJwtToken.Verify(jwe.Create(tampered), signer, jwe, out payload), Is.False);
            Assert.That(payload, Is.Empty);
        }

        /// <summary>
        /// CmnJwtToken.Verify は、正しい JWS・Nested JWT（JWE）を、JSON の形・引用符・波括弧で包んだものを、
        /// 例外にせず false と空のペイロードで断る（区切りの数が同じでも）。包まなければ通る（対照）。
        /// 受ける形は区切りの数（3 は JWS、5 は JWE）で見分け、どちらも Compact Serialization の形を確かめて検証し、
        /// ペイロードは確かめた文字列から読むので、形の違う文字列からクレームを読むことは無い。
        /// </summary>
        [Test]
        [Basis("draft-ietf-oauth-rfc8725bis-10 3.14（読むときに JWT が正しい形であることを確かめる。ほかの文字、特に波括弧と引用符を含むものは JWT でなく、断る）・2.13（形の取り違え）")]
        [Basis("OTR-THR-RFC8725BIS-2.13-1")]
        public void CmnJwtToken_Verify_FormatConfusion_Rejected()
        {
            JWS signer = new JWS_ES256_Param();
            JWE jwe = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng);
            string jws = signer.Create("{\"sub\":\"user01\"}");
            string nested = jwe.Create(jws);
            string payload;

            Assert.That(CmnJwtToken.Verify(jws, signer, null, out payload), Is.True, "対照（JWS）");
            Assert.That(CmnJwtToken.Verify(nested, signer, jwe, out payload), Is.True, "対照（Nested JWT）");

            string[] p = jws.Split('.');
            string[][] confusedJws =
            {
                new[] { "{\"protected\":\"" + p[0] + "\",\"payload\":\"" + p[1] + "\",\"signature\":\"" + p[2] + "\"}", "Flattened JSON Serialization" },
                new[] { "{\"a\":\"" + jws + "\"}", "JSON のオブジェクトの値に入れる（区切りの数は同じ）" },
                new[] { "\"" + jws + "\"", "引用符で包む（区切りの数は同じ）" },
                new[] { "{" + jws + "}", "波括弧で包む（区切りの数は同じ）" }
            };
            string[][] confusedJwe =
            {
                new[] { "{\"a\":\"" + nested + "\"}", "JWE を JSON のオブジェクトの値に入れる（区切りの数は同じ）" },
                new[] { "\"" + nested + "\"", "JWE を引用符で包む（区切りの数は同じ）" },
                new[] { jwe.Create("\"" + jws + "\""), "JWE の中の JWS を引用符で包む" }
            };

            foreach (string[] c in confusedJws)
            {
                bool result = true;
                payload = "x";
                Assert.DoesNotThrow(() => result = CmnJwtToken.Verify(c[0], signer, null, out payload), c[1]);
                Assert.That(result, Is.False, c[1]);
                Assert.That(payload, Is.Empty, c[1]);
            }

            foreach (string[] c in confusedJwe)
            {
                bool result = true;
                payload = "x";
                Assert.DoesNotThrow(() => result = CmnJwtToken.Verify(c[0], signer, jwe, out payload), c[1]);
                Assert.That(result, Is.False, c[1]);
                Assert.That(payload, Is.Empty, c[1]);
            }
        }

        /// <summary>
        /// CmnJwtToken.Verify は、クレーム（ペイロード）が JSON の文法に合わない JWS・Nested JWT（JWE）を、
        /// 署名が正しくても、例外にせず false と空のペイロードで断る（Newtonsoft.Json が受ける寛容な形でも）。正しい JSON なら通る（対照）。
        /// </summary>
        [Test]
        [Basis("RFC 7519 7.2 の 10（クレームは、UTF-8 の、完全に有効な JSON のオブジェクトである。手順のどれかに失敗した JWT は断る）")]
        [Basis("RFC 7515 10.12（JSON の文法に合わない入力は、丸ごと断らなければならない）")]
        [Basis("OTR-REQ-RFC7519-7.2-1")]
        public void CmnJwtToken_Verify_ClaimsNotJsonGrammar_Rejected()
        {
            JWS signer = new JWS_ES256_Param();
            JWE jwe = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng);
            string payload;

            Assert.That(CmnJwtToken.Verify(signer.Create("{\"sub\":\"user01\"}"), signer, null, out payload), Is.True, "対照（JWS）");
            Assert.That(CmnJwtToken.Verify(jwe.Create(signer.Create("{\"sub\":\"user01\"}")), signer, jwe, out payload), Is.True, "対照（Nested JWT）");

            string[][] lenient =
            {
                new[] { "{'sub':'user01'}", "一重引用符" },
                new[] { "{sub:\"user01\"}", "引用符の無い名前" },
                new[] { "{\"sub\":\"user01\",}", "末尾のカンマ" },
                new[] { "{\"sub\":\"user01\"/*c*/}", "コメント" },
                new[] { "\uFEFF{\"sub\":\"user01\"}", "BOM" }
            };

            foreach (string[] c in lenient)
            {
                string jws = signer.Create(c[0]);
                bool result = true;
                payload = "x";
                Assert.DoesNotThrow(() => result = CmnJwtToken.Verify(jws, signer, null, out payload), c[1]);
                Assert.That(result, Is.False, c[1]);
                Assert.That(payload, Is.Empty, c[1]);

                string nested = jwe.Create(jws);
                result = true;
                payload = "x";
                Assert.DoesNotThrow(() => result = CmnJwtToken.Verify(nested, signer, jwe, out payload), "Nested JWT：" + c[1]);
                Assert.That(result, Is.False, "Nested JWT：" + c[1]);
                Assert.That(payload, Is.Empty, "Nested JWT：" + c[1]);
            }
        }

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

        /// <summary>ペイロードのバイト列を、RS256 で署名する（ヘッダは {"alg":"RS256","typ":"JWT"}）</summary>
        private static string SignRs256(RSA rsa, byte[] payloadBytes)
        {
            string signingInput = CustomEncode.ToBase64UrlString(Encoding.UTF8.GetBytes("{\"alg\":\"RS256\",\"typ\":\"JWT\"}")) +
                "." + CustomEncode.ToBase64UrlString(payloadBytes);
            byte[] signature = rsa.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return signingInput + "." + CustomEncode.ToBase64UrlString(signature);
        }

        /// <summary>ペイロードのバイト列を、ES256 で署名する（ヘッダは {"alg":"ES256","typ":"JWT"}。署名は IEEE P1363 の形。RFC 7518 3.4）</summary>
        private static string SignEs256(ECDsa ecdsa, byte[] payloadBytes)
        {
            string signingInput = CustomEncode.ToBase64UrlString(Encoding.UTF8.GetBytes("{\"alg\":\"ES256\",\"typ\":\"JWT\"}")) +
                "." + CustomEncode.ToBase64UrlString(payloadBytes);
            byte[] signature = ecdsa.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256);
            return signingInput + "." + CustomEncode.ToBase64UrlString(signature);
        }

        /// <summary>JwtAssertion のペイロード（name の値の真ん中に、é か、UTF-8 として正しくないバイト列を入れる）</summary>
        private static byte[] AssertionPayload(bool valid)
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            return Concat(
                "{\"iss\":\"client01\",\"sub\":\"client01\",\"aud\":\"https://as.example.com/token\",\"scope\":\"openid\"," +
                "\"iat\":" + now + ",\"exp\":" + (now + 300) + ",\"name\":\"a",
                Accent(valid), "\"}");
        }

        /// <summary>
        /// CmnJwtToken.Verify は、署名が正しくても、ペイロードが UTF-8 として正しくない JWT を、例外にせず false と空のペイロードで断る
        /// （置き換え文字にして読まない）。正しい UTF-8（é）なら通り、そのまま返す（対照）。
        /// </summary>
        [Test]
        [Basis("RFC 7519 7.2 の 10（JWT のクレームは、UTF-8 で表した JSON のオブジェクトとして読む）")]
        [Basis("RFC 8725 3.7（JWT のクレームは UTF-8 で読み、ほかの符号化を認めない）")]
        [Basis("OTR-REQ-RFC7519-7.2-1")]
        [Basis("OTR-THR-RFC8725-2.6-1")]
        [Basis("#820")]
        public void CmnJwtToken_Verify_InvalidUtf8Payload_Rejected()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                JWS verifier = new JWS_RS256_Param(rsa.ExportParameters(false));
                string payload;

                Assert.That(CmnJwtToken.Verify(SignRs256(rsa, Concat("{\"sub\":\"a", Accent(true), "\"}")), verifier, null, out payload), Is.True, "対照（正しい UTF-8 の é）");
                Assert.That(payload, Is.EqualTo("{\"sub\":\"a\u00e9\"}"));

                string jwt = SignRs256(rsa, Concat("{\"sub\":\"a", Accent(false), "\"}"));
                bool result = true;
                payload = "x";
                Assert.DoesNotThrow(() => result = CmnJwtToken.Verify(jwt, verifier, null, out payload));
                Assert.That(result, Is.False);
                Assert.That(payload, Is.Empty);
            }
        }

        /// <summary>
        /// JwtAssertion の VerifyByRsa（iss・aud を受ける版と、受けない版）は、署名が正しくても、
        /// ペイロードが UTF-8 として正しくないアサーションを、例外にせず false で断る。正しい UTF-8（é）なら通る（対照）。
        /// </summary>
        [Test]
        [Basis("RFC 7519 7.2 の 10（JWT のクレームは、UTF-8 で表した JSON のオブジェクトとして読む）")]
        [Basis("RFC 8725 3.7（JWT のクレームは UTF-8 で読み、ほかの符号化を認めない）")]
        [Basis("OTR-THR-RFC8725-2.6-1")]
        [Basis("#820")]
        public void JwtAssertion_InvalidUtf8Payload_Rejected()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                RSAParameters pub = rsa.ExportParameters(false);
                string[] auds = new string[] { "https://as.example.com/token" };
                string sub, scopes, iss, aud;
                JObject jobj;

                string valid = SignRs256(rsa, AssertionPayload(true));
                Assert.That(JwtAssertion.VerifyByRsa(valid, "client01", auds, out sub, out scopes, out jobj, pub), Is.True, "対照（iss・aud を受ける版）");
                Assert.That((string)jobj["name"], Is.EqualTo("a\u00e9"));
#pragma warning disable CS0618 // iss・aud を受けない版（Obsolete。#654）も、利用者が使い続けるので確かめる
                Assert.That(JwtAssertion.VerifyByRsa(valid, out iss, out aud, out scopes, out jobj, pub), Is.True, "対照（iss・aud を受けない版）");
#pragma warning restore CS0618

                string jwt = SignRs256(rsa, AssertionPayload(false));
                bool result = true;
                Assert.DoesNotThrow(() => result = JwtAssertion.VerifyByRsa(jwt, "client01", auds, out sub, out scopes, out jobj, pub));
                Assert.That(result, Is.False, "iss・aud を受ける版");

                result = true;
#pragma warning disable CS0618
                Assert.DoesNotThrow(() => result = JwtAssertion.VerifyByRsa(jwt, out iss, out aud, out scopes, out jobj, pub));
#pragma warning restore CS0618
                Assert.That(result, Is.False, "iss・aud を受けない版");
            }
        }

        /// <summary>JwtAssertion_InvalidUtf8Payload_Rejected の VerifyByECDsa 版（iss・aud を受ける版と、受けない版）</summary>
        [Test]
        [Basis("RFC 7519 7.2 の 10（JWT のクレームは、UTF-8 で表した JSON のオブジェクトとして読む）")]
        [Basis("RFC 8725 3.7（JWT のクレームは UTF-8 で読み、ほかの符号化を認めない）")]
        [Basis("OTR-THR-RFC8725-2.6-1")]
        [Basis("#820")]
        public void JwtAssertion_Es256_InvalidUtf8Payload_Rejected()
        {
            using (ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                ECParameters pub = ecdsa.ExportParameters(false);
                string[] auds = new string[] { "https://as.example.com/token" };
                string sub, scopes, iss, aud;
                JObject jobj;

                string valid = SignEs256(ecdsa, AssertionPayload(true));
                Assert.That(JwtAssertion.VerifyByECDsa(valid, "client01", auds, out sub, out scopes, out jobj, pub), Is.True, "対照（iss・aud を受ける版）");
#pragma warning disable CS0618 // iss・aud を受けない版（Obsolete。#654）も、利用者が使い続けるので確かめる
                Assert.That(JwtAssertion.VerifyByECDsa(valid, out iss, out aud, out scopes, out jobj, pub), Is.True, "対照（iss・aud を受けない版）");
#pragma warning restore CS0618
                Assert.That((string)jobj["name"], Is.EqualTo("a\u00e9"));

                string jwt = SignEs256(ecdsa, AssertionPayload(false));
                bool result = true;
                Assert.DoesNotThrow(() => result = JwtAssertion.VerifyByECDsa(jwt, "client01", auds, out sub, out scopes, out jobj, pub));
                Assert.That(result, Is.False, "iss・aud を受ける版");

                result = true;
#pragma warning disable CS0618
                Assert.DoesNotThrow(() => result = JwtAssertion.VerifyByECDsa(jwt, out iss, out aud, out scopes, out jobj, pub));
#pragma warning restore CS0618
                Assert.That(result, Is.False, "iss・aud を受けない版");
            }
        }
    }
}
