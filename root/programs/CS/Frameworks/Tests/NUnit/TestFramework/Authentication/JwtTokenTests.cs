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
//* クラス名        ：JwtTokenTests
//* クラス日本語名  ：CmnJwtToken / AccessToken / IdToken / ResponseObject の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/19  玄人 幸道         新規作成
//*  2026/10/29  玄人 幸道         期待値の根拠（Basis）を付けた（#640）
//*  2026/10/30  玄人 幸道         期待値の根拠（Basis）を広げた（#640）
//*  2026/10/30  玄人 幸道         ResponseObject_Verify：error の応答も iss・aud・exp を照合することにした（#644）
//*  2026/11/05  玄人 幸道         小数の NumericDate（exp・nbf）のテストを足した（#647）
//*  2026/11/05  玄人 幸道         レビューの指摘で、指数表記・負の値・long を超える値・15 桁の丸めのテストを足し、
//*                                exp の Basis の括弧を振る舞いに合わせた（同じ秒は通す。#647）
//*  2026/11/06  玄人 幸道         公開した TryReadNumericDate・VerifyExpClaim・VerifyNbfClaim のテストを足した（#661）
//*  2026/11/06  玄人 幸道         仕様の外の振る舞い（exp と同じ秒・文字列）を、Observation のテストに分けた（#661 のレビューの指摘 1・2）
//*  2026/11/06  玄人 幸道         CheckClaims（Obsolete）の警告を抑え、文字列でない値と TryGetStringClaim のテストを足した（#662）
//*  2026/11/06  玄人 幸道         従来の振る舞い（数値・真偽値の字面・null）を Observation に分け、日付の形の文字列のテストを足した（#662 のレビューの指摘 3・4）
//*  2026/11/10  玄人 幸道         CmnJwtToken.Verify：扱わない alg は例外ではなく false にした（UnexpectedAlg の期待値を変えた）。
//*                                素の JWS・JWE の中の、扱う非対称の alg が通ること、alg と鍵の不一致、壊れた入力のテストを足した（#683）
//*  2026/11/14  玄人 幸道         AccessToken.Verify・IdToken.Verify（鍵を受ける版）で、暗号化しない ES・PS・RS384 が通ることの回帰テストを足した（#695）
//*  2026/11/20  玄人 幸道         時計のずれの許容幅（ClockSkewSeconds・VerifyNbfClaimWithClockSkew・VerifyIatClaim）のテストを追加（#689）
//*  2026/12/01  玄人 幸道         CmnJwtToken.Verify が、ASCII 以外の文字を含むペイロードを UTF-8 で読むことのテストを足した（#732）
//*  2026/12/01  玄人 幸道         IdToken.Verify の、必須のハッシュ・クレーム（HashClaimType）を受ける版のテストを足した（#734）
//*  2026/12/01  玄人 幸道         IdToken の at_hash・c_hash・s_hash を、ID トークンの alg のハッシュで求めることのテストを足した（#730）
//*  2026/12/13  玄人 幸道         CreateJtiClaim のテストを足し、aud が文字列でない（オブジェクト・数値）ときに、IdToken・ResponseObject・AccessToken の Verify が
//*                                例外ではなく false になることのテストを足した（#786）
//*  2026/12/15  玄人 幸道         Verify（jwe を渡さない）が、DecryptionAlg の 1 つの JWE の alg だけを受けることのテストを足した（#819）
//*  2026/12/17  玄人 幸道         IdToken.Verify が、aud に信頼しない相手が並んだ ID トークンを断ることにしたので、期待値を変え、テストを足した（#804）
//*  2026/12/17  玄人 幸道         AccessToken.Verify（requireAtJwt を受ける版）が、typ が at+jwt でないものを断るテストを足した（#805）
//*  2026/12/21  玄人 幸道         CS0618 を抑える理由に、bool を返す AccessToken.Verify（Obsolete。#851）を足した
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

#if NETCOREAPP
using Microsoft.Extensions.Configuration;

using Touryo.Infrastructure.Public.Util;
#endif

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Jwt;

// CheckClaims（#662）・bool を返す AccessToken.Verify（#851）は Obsolete だが、利用者が使い続ける版なので、振る舞いを確かめ続ける。
#pragma warning disable CS0618

namespace TestFramework.Authentication
{
    /// <summary>CmnJwtToken / AccessToken / IdToken / ResponseObject の単体テスト</summary>
    /// <remarks>
    /// **検証鍵・iss・aud を引数で受ける版だけを使う**（#601 / #603）。
    /// 設定（JwkSetFilePath・ClientID 等）で判定する版は、配備の設定に依るので対象外（Golden の TestCode が見ている）。
    /// 相手（OP）の鍵は、テストの中で生成する RS256 の鍵。
    /// </remarks>
    [TestFixture]
    public class JwtTokenTests
    {
        private const string Iss = "https://op.example.com/";
        private const string Aud = "client01";

        /// <summary>相手（OP）の署名鍵と、その公開鍵だけの JWS</summary>
        private JWS_RS256_Param _op;
        private JWS _opPublic;
        private JWS _otherPublic;

        [SetUp]
        public void SetUp()
        {
            this._op = new JWS_RS256_Param();
            this._opPublic = new JWS_RS256_Param(this._op.RsaPublicParameters);
            this._otherPublic = new JWS_RS256_Param(new JWS_RS256_Param().RsaPublicParameters);
        }

        /// <summary>ペイロードを作って署名する（exp は 1 時間後、expired なら 1 時間前）</summary>
        private string Sign(JObject payload, bool expired = false)
        {
            payload[OAuth2AndOIDCConst.exp] = DateTimeOffset.Now.AddHours(expired ? -1 : 1).ToUnixTimeSeconds().ToString();
            return this._op.Create(payload.ToString(Formatting.None));
        }

        #region CmnJwtToken

        /// <summary>クレームの値を作る（jti は GUID、iat・exp は UNIX 秒）。exp・nbf の判定。</summary>
        [Test]
        [Basis("RFC 7519 4.1.4（exp を過ぎたら受けない）・4.1.5（nbf より前は受けない）・4.1.6（iat は NumericDate）")]
        public void CmnJwtToken_Claims()
        {
            Assert.That(CmnJwtToken.CreateJtiClaim(), Has.Length.EqualTo(32));
            Assert.That(CmnJwtToken.CreateJtiClaim(), Is.Not.EqualTo(CmnJwtToken.CreateJtiClaim()));
            // 綴りの違う古い版（Obsolete。#786）も、同じ形の値を返す
            Assert.That(CmnJwtToken.CreateJitClaim(), Has.Length.EqualTo(32));
            Assert.That(CmnJwtToken.CreateJitClaim(), Is.Not.EqualTo(CmnJwtToken.CreateJitClaim()));

            long now = DateTimeOffset.Now.ToUnixTimeSeconds();
            Assert.That(long.Parse(CmnJwtToken.CreateIatClaim()), Is.InRange(now - 5, now + 5));
            Assert.That(long.Parse(CmnJwtToken.CreateExpClaim(TimeSpan.FromHours(1))), Is.InRange(now + 3600 - 5, now + 3600 + 5));

            Assert.That(CmnJwtToken.VerifyExp(CmnJwtToken.CreateExpClaim(TimeSpan.FromMinutes(1))), Is.True);
            Assert.That(CmnJwtToken.VerifyExp(CmnJwtToken.CreateExpClaim(TimeSpan.FromMinutes(-1))), Is.False);
            Assert.That(CmnJwtToken.VerifyNbf(CmnJwtToken.CreateExpClaim(TimeSpan.FromMinutes(-1))), Is.True);
            Assert.That(CmnJwtToken.VerifyNbf(CmnJwtToken.CreateExpClaim(TimeSpan.FromMinutes(1))), Is.False);
        }

        /// <summary>CheckClaims：キーがあれば値を返す。無ければ、nullable なら true、そうでなければ false と server_error。</summary>
        [Test]
        public void CmnJwtToken_CheckClaims()
        {
            JObject json = JObject.Parse("{\"iss\":\"x\"}");
            string value, err, desc;

            Assert.That(CmnJwtToken.CheckClaims(json, "iss", out value, out err, out desc), Is.True);
            Assert.That(value, Is.EqualTo("x"));

            Assert.That(CmnJwtToken.CheckClaims(json, "aud", out value, out err, out desc, true), Is.True);
            Assert.That(err, Is.Empty);

            Assert.That(CmnJwtToken.CheckClaims(json, "aud", out value, out err, out desc), Is.False);
            Assert.That(err, Is.EqualTo("server_error"));
            Assert.That(desc, Does.Contain("aud"));
        }

        /// <summary>
        /// CheckClaims：値がオブジェクト・配列なら、例外にせず false（err は server_error のまま）。
        /// </summary>
        [Test]
        [Basis("#662")]
        public void CmnJwtToken_CheckClaims_NotString()
        {
            JObject json = JObject.Parse("{\"obj\":{\"a\":\"b\"},\"arr\":[\"a\"]}");
            string value = null, err = null, desc = null;

            foreach (string key in new string[] { "obj", "arr" })
            {
                bool result = true;
                Assert.DoesNotThrow(() => result = CmnJwtToken.CheckClaims(json, key, out value, out err, out desc), key);
                Assert.That(result, Is.False, key);
                Assert.That(err, Is.EqualTo("server_error"), key);
                Assert.That(desc, Does.Contain(key));
            }
        }

        /// <summary>CheckClaims：数値・真偽値は文字列にして返し、明示的な null は value を null にして true を返す。</summary>
        [Test]
        [Observation("数値・真偽値を文字列にすること（真偽値は .NET の \"True\"）、明示的な null を通すことは、仕様ではなく CheckClaims の従来の振る舞い（#662 で変えていない）")]
        public void CmnJwtToken_CheckClaims_Scalars()
        {
            JObject json = JObject.Parse("{\"num\":120,\"flag\":true,\"nul\":null}");
            string value, err, desc;

            Assert.That(CmnJwtToken.CheckClaims(json, "num", out value, out err, out desc), Is.True);
            Assert.That(value, Is.EqualTo("120"));
            Assert.That(CmnJwtToken.CheckClaims(json, "flag", out value, out err, out desc), Is.True);
            Assert.That(value, Is.EqualTo("True"));
            Assert.That(CmnJwtToken.CheckClaims(json, "nul", out value, out err, out desc), Is.True, "明示的な null（従来どおり）");
            Assert.That(value, Is.Null);
        }

        /// <summary>
        /// TryGetStringClaim：文字列・数値・真偽値を文字列で返す。無い・null・読めない型は false と invalid_request。
        /// 必須でなければ、無い・null は true（value は null）。例外にしない。
        /// </summary>
        [Test]
        [Basis("CIBA Core 13（invalid_request：必須のパラメタが無い、値が不正）")]
        [Basis("CIBA Core 7.1.1（requested_expiry は JSON の文字列でも数値でもよく、OP は両方を受ける）")]
        [Basis("#662")]
        public void CmnJwtToken_TryGetStringClaim()
        {
            JObject json = JObject.Parse(
                "{\"s\":\"x\",\"empty\":\"\",\"num\":120,\"dec\":1.5,\"flag\":true,\"nul\":null,\"obj\":{\"a\":\"b\"},\"arr\":[\"a\"]}");
            string value, err, desc;

            Assert.That(CmnJwtToken.TryGetStringClaim(json, "s", true, out value, out err, out desc), Is.True);
            Assert.That(value, Is.EqualTo("x"));
            Assert.That(err, Is.Empty);
            Assert.That(desc, Is.Empty);
            Assert.That(CmnJwtToken.TryGetStringClaim(json, "empty", true, out value, out err, out desc), Is.True, "空文字は在るもの");
            Assert.That(value, Is.Empty);
            Assert.That(CmnJwtToken.TryGetStringClaim(json, "num", true, out value, out err, out desc), Is.True, "数値");
            Assert.That(value, Is.EqualTo("120"));

            // 無い・null
            foreach (string key in new string[] { "none", "nul" })
            {
                Assert.That(CmnJwtToken.TryGetStringClaim(json, key, true, out value, out err, out desc), Is.False, key + "（必須）");
                Assert.That(err, Is.EqualTo(OAuth2AndOIDCConst.invalid_request), key);
                Assert.That(desc, Does.Contain(key));
                Assert.That(value, Is.Null);

                Assert.That(CmnJwtToken.TryGetStringClaim(json, key, false, out value, out err, out desc), Is.True, key + "（任意）");
                Assert.That(value, Is.Null);
                Assert.That(err, Is.Empty);
            }

            // 読めない型
            foreach (string key in new string[] { "obj", "arr" })
            {
                bool result = true;
                Assert.DoesNotThrow(() => result = CmnJwtToken.TryGetStringClaim(json, key, false, out value, out err, out desc), key);
                Assert.That(result, Is.False, key + "（任意でも、在って読めなければ false）");
                Assert.That(err, Is.EqualTo(OAuth2AndOIDCConst.invalid_request), key);
                Assert.That(value, Is.Null);
            }

            // 小数は、カルチャに依らない字面
            System.Globalization.CultureInfo saved = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                Assert.That(CmnJwtToken.TryGetStringClaim(json, "dec", true, out value, out err, out desc), Is.True);
                Assert.That(value, Is.EqualTo("1.5"), "de-DE でも小数点は「.」");
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = saved;
            }

            // 呼び出し側の誤り
            Assert.That(() => CmnJwtToken.TryGetStringClaim(null, "s", true, out value, out err, out desc),
                Throws.TypeOf<ArgumentNullException>().With.Property("ParamName").EqualTo("json"));
            Assert.That(() => CmnJwtToken.TryGetStringClaim(json, null, true, out value, out err, out desc),
                Throws.TypeOf<ArgumentNullException>().With.Property("ParamName").EqualTo("key"));
        }

        /// <summary>TryGetStringClaim：真偽値は、.NET の字面（"True"・"False"）の文字列で返す。</summary>
        [Test]
        [Observation("真偽値を .NET の字面（\"True\"）にするのは仕様由来ではなく、CheckClaims の従来の振る舞いに揃えたもの（#662）")]
        public void CmnJwtToken_TryGetStringClaim_Boolean()
        {
            JObject json = JObject.Parse("{\"t\":true,\"f\":false}");
            string value, err, desc;

            Assert.That(CmnJwtToken.TryGetStringClaim(json, "t", true, out value, out err, out desc), Is.True);
            Assert.That(value, Is.EqualTo("True"));
            Assert.That(CmnJwtToken.TryGetStringClaim(json, "f", true, out value, out err, out desc), Is.True);
            Assert.That(value, Is.EqualTo("False"));
        }

        /// <summary>
        /// TryGetStringClaim：既定の JObject.Parse で読んだ日付の形の文字列は、日付に変わって元の字面を戻せないので、読めないもの（invalid_request）。
        /// DateParseHandling.None で読めば、文字列のまま返す。
        /// </summary>
        [Test]
        [Basis("設計：CmnJwtToken.TryGetStringClaim の remarks（日付などは読めないもの。ペイロードは DateParseHandling.None で読んでおく）")]
        [Basis("#662")]
        public void CmnJwtToken_TryGetStringClaim_DateLikeString()
        {
            const string payload = "{\"binding_message\":\"2026-01-01T00:00:00Z\"}";
            string value, err, desc;

            JObject byDefault = JObject.Parse(payload);
            Assert.That(byDefault["binding_message"].Type, Is.EqualTo(JTokenType.Date), "既定の JObject.Parse は日付に変える");
            Assert.That(CmnJwtToken.TryGetStringClaim(byDefault, "binding_message", true, out value, out err, out desc), Is.False);
            Assert.That(err, Is.EqualTo(OAuth2AndOIDCConst.invalid_request));

            JObject asString;
            using (JsonTextReader reader = new JsonTextReader(new System.IO.StringReader(payload)) { DateParseHandling = DateParseHandling.None })
            {
                asString = JObject.Load(reader);
            }
            Assert.That(CmnJwtToken.TryGetStringClaim(asString, "binding_message", true, out value, out err, out desc), Is.True);
            Assert.That(value, Is.EqualTo("2026-01-01T00:00:00Z"));
        }

        /// <summary>Verify（jws を受ける版）：渡した鍵で検証し、ペイロードを返す。別の鍵では通らない。</summary>
        [Test]
        [Basis("RFC 7515 5.2 の手順 8・10（署名を検証し、通らなければ無効）")]
        public void CmnJwtToken_Verify()
        {
            string jwt = this.Sign(new JObject { [OAuth2AndOIDCConst.sub] = "user01" });
            string payload;

            Assert.That(CmnJwtToken.Verify(jwt, this._opPublic, out payload), Is.True);
            Assert.That((string)JObject.Parse(payload)[OAuth2AndOIDCConst.sub], Is.EqualTo("user01"));

            Assert.That(CmnJwtToken.Verify(jwt, this._otherPublic, out payload), Is.False);
            Assert.That(payload, Is.Empty);
        }

        /// <summary>
        /// Verify：署名を確かめたペイロードを UTF-8 で読む。ASCII 以外の文字（名前・iss など）が、そのまま返る（#732）。
        /// 2026/12/01 まで us_ascii で読み、"東京" と "大阪" はどちらも "??????" になっていた。
        /// </summary>
        [Test]
        [Basis("RFC 7519 7.2 の 10（メッセージは、UTF-8 で符号化した JSON として読む）")]
        [Basis("#732")]
        public void CmnJwtToken_Verify_Utf8Payload()
        {
            string payload;

            string jwt1 = this.Sign(new JObject { [OAuth2AndOIDCConst.iss] = "東京", ["name"] = "日本語の名前" });
            Assert.That(CmnJwtToken.Verify(jwt1, this._opPublic, out payload), Is.True);
            Assert.That((string)JObject.Parse(payload)[OAuth2AndOIDCConst.iss], Is.EqualTo("東京"));
            Assert.That((string)JObject.Parse(payload)["name"], Is.EqualTo("日本語の名前"));

            // バイト数が同じで中身の違う値は、違う値のまま
            string jwt2 = this.Sign(new JObject { [OAuth2AndOIDCConst.iss] = "大阪" });
            Assert.That(CmnJwtToken.Verify(jwt2, this._opPublic, out payload), Is.True);
            Assert.That((string)JObject.Parse(payload)[OAuth2AndOIDCConst.iss], Is.EqualTo("大阪"));
        }

        /// <summary>
        /// Verify：扱わない alg（HS256・none・実装していない EdDSA）は、鍵を渡しても false（例外にしない）。
        /// 2026/11/10 までは NotSupportedException だった（#683）。
        /// </summary>
        [Test]
        [Basis("RFC 8725 3.1（ライブラリは、受ける alg の集合を決められ、ほかの alg を使ってはならない）")]
        [Basis("#683")]
        public void CmnJwtToken_Verify_UnexpectedAlg()
        {
            string hs256 = new JWS_HS256(new byte[32]).Create("{\"sub\":\"x\"}");
            string none = Base64Url("{\"alg\":\"none\",\"typ\":\"JWT\"}") + "." + Base64Url("{\"sub\":\"x\"}") + ".";
            string payload;

            Assert.That(CmnJwtToken.Verify(hs256, this._opPublic, out payload), Is.False);
            Assert.That(payload, Is.Empty);
            Assert.That(CmnJwtToken.Verify(none, this._opPublic, out payload), Is.False);
            Assert.That(payload, Is.Empty);

            // **実装していない alg**（EdDSA は FAPI 2.0 が認めるが、Open棟梁 の JWS は扱わない）
            string eddsa = Base64Url("{\"alg\":\"EdDSA\"}") + "." + Base64Url("{\"sub\":\"x\"}") + ".AAAA";
            Assert.That(CmnJwtToken.Verify(eddsa, this._opPublic, out payload), Is.False);
            Assert.That(payload, Is.Empty);
        }

        /// <summary>
        /// Verify（jws を渡す）：扱う非対称の alg（RS・PS・ES）は、渡した鍵の alg と同じなら、素の JWS でも通る。
        /// 2026/11/10 までは、素の JWS は RS256 だけで、ほかは NotSupportedException だった（#683）。
        /// </summary>
        [Test]
        [Basis("OpenID Connect Core 1.0 3.1.3.7 の 7（id_token の alg は、既定の RS256 か、登録の id_token_signed_response_alg）")]
        [Basis("#683")]
        [TestCase(JwtConst.RS256)]
        [TestCase(JwtConst.RS384)]
        [TestCase(JwtConst.PS256)]
        [TestCase(JwtConst.PS512)]
        [TestCase(JwtConst.ES256)]
        [TestCase(JwtConst.ES384)]
        [TestCase(JwtConst.ES512)]
        public void CmnJwtToken_Verify_AsymmetricAlgs(string alg)
        {
            (JWS signer, JWS verifier) = CreateKeyPair(alg);
            string jwt = signer.Create("{\"sub\":\"user01\"}");
            string payload;

            Assert.That(CmnJwtToken.Verify(jwt, verifier, out payload), Is.True, alg);
            Assert.That((string)JObject.Parse(payload)[OAuth2AndOIDCConst.sub], Is.EqualTo("user01"));

            // 別の鍵では通らない
            (JWS _, JWS other) = CreateKeyPair(alg);
            Assert.That(CmnJwtToken.Verify(jwt, other, out payload), Is.False, alg);
        }

        /// <summary>
        /// Verify：ヘッダの alg が、渡した検証鍵の alg と違えば false（同じ RSA の鍵でも、RS256 の鍵で PS256 の JWS は通さない）。
        /// </summary>
        [Test]
        [Basis("RFC 8725 3.1（使う alg は、その鍵で決めた alg に限る）")]
        [Basis("#683")]
        public void CmnJwtToken_Verify_AlgMismatch()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                string ps256 = JwsFactory.CreateFromRsaParameters(JwtConst.PS256, rsa.ExportParameters(true)).Create("{\"sub\":\"x\"}");
                string payload;

                // 同じ RSA の鍵の、PS256 の検証鍵なら通る（鍵そのものは正しい）
                Assert.That(CmnJwtToken.Verify(ps256,
                    JwsFactory.CreateFromRsaParameters(JwtConst.PS256, rsa.ExportParameters(false)), out payload), Is.True);

                // 同じ RSA の鍵の、RS256 の検証鍵では通らない
                Assert.That(CmnJwtToken.Verify(ps256,
                    JwsFactory.CreateFromRsaParameters(JwtConst.RS256, rsa.ExportParameters(false)), out payload), Is.False);
                Assert.That(payload, Is.Empty);
            }
        }

        /// <summary>
        /// Verify（jwe を受ける版）：JWE（Nested JWT）の中の JWS は、alg を問わず（扱う非対称の alg なら）通る。
        /// 2026/11/10 までは、JWE の中は ES256 だけで、ほかは NotSupportedException だった（#683）。
        /// </summary>
        [Test]
        [Basis("OpenID Connect Core 1.0 2（id_token は署名し、暗号化するなら署名してから暗号化する）・3.1.3.7 の 1（暗号化されていれば、登録の鍵と alg で復号する）")]
        [Basis("RFC 7519 7.2 の 7（JWE なら JWE の検証の手順に従う）・8（Nested JWT なら、中を JWT として検証し直す。この実装は cty を見ず、中が JWS なら検証する）")]
        [Basis("#683")]
        [TestCase(JwtConst.ES256)]
        [TestCase(JwtConst.PS256)]
        [TestCase(JwtConst.RS256)]
        public void CmnJwtToken_Verify_NestedJwt(string alg)
        {
            (JWS signer, JWS verifier) = CreateKeyPair(alg);
            JWE jwe = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng);
            string nested = jwe.Create(signer.Create("{\"sub\":\"user01\"}"));
            string payload;

            Assert.That(nested.Split('.').Length, Is.EqualTo(5));
            Assert.That(CmnJwtToken.Verify(nested, verifier, jwe, out payload), Is.True, alg);
            Assert.That((string)JObject.Parse(payload)[OAuth2AndOIDCConst.sub], Is.EqualTo("user01"));

            // 中の JWS の alg と、渡した鍵の alg が違えば false（PS256 の中身に、同じ形の RS256 の鍵）
            if (alg == JwtConst.PS256)
            {
                Assert.That(CmnJwtToken.Verify(nested, JwsFactory.CreateFromRsaParameters(JwtConst.RS256,
                    ((JWS_PS256_Param)verifier).RsaPublicParameters), jwe, out payload), Is.False);
            }

            // 復号の鍵が違えば false（例外にしない。以前は Decrypt の失敗を見ていなかった）
            JWE otherJwe = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng);
            Assert.That(CmnJwtToken.Verify(nested, verifier, otherJwe, out payload), Is.False, alg);
            Assert.That(payload, Is.Empty);
        }

        /// <summary>Verify（jwe を受ける版）：jwe を渡した（暗号化を求めた）のに、素の JWS なら false（同じ JWS も、jwe を渡さなければ通る）。</summary>
        [Test]
        [Basis("OpenID Connect Core 1.0 3.1.3.7 の 1（暗号化を取り決めたのに暗号化されていなければ、RP は断るべき）")]
        [Basis("#683")]
        public void CmnJwtToken_Verify_PlainJwsWithJwe()
        {
            (JWS signer, JWS verifier) = CreateKeyPair(JwtConst.ES256);
            string jws = signer.Create("{\"sub\":\"x\"}");
            JWE jwe = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng);
            string payload;

            Assert.That(CmnJwtToken.Verify(jws, verifier, jwe, out payload), Is.False);
            Assert.That(payload, Is.Empty);
            Assert.That(CmnJwtToken.Verify(jws, verifier, null, out payload), Is.True);
        }

        /// <summary>Verify（jwe を受ける版）：JWE の中が JWS でない、区切りの数が合わない、空の入力は false。</summary>
        [Test]
        [Basis("RFC 7519 7.2 の 6（JWS か JWE かを見分ける）")]
        [Basis("設計：CmnJwtToken.Verify（jwe を受ける版）の remarks（区切りの数が 3 でも 5 でもないもの、中が JWS でない JWE は false）")]
        [Basis("#683")]
        public void CmnJwtToken_Verify_Malformed()
        {
            JWE jwe = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng);
            string payload;

            // JWE の中が JWE（Nested の入れ子）
            Assert.That(CmnJwtToken.Verify(jwe.Create(jwe.Create("{\"sub\":\"x\"}")), this._opPublic, jwe, out payload), Is.False);
            // JWE の中が JWS でない（素の JSON）
            Assert.That(CmnJwtToken.Verify(jwe.Create("{\"sub\":\"x\"}"), this._opPublic, jwe, out payload), Is.False);
            // 区切りが 2 つ・4 つ
            Assert.That(CmnJwtToken.Verify("a.b", this._opPublic, out payload), Is.False);
            Assert.That(CmnJwtToken.Verify("a.b.c.d", this._opPublic, out payload), Is.False);
            // 空
            Assert.That(CmnJwtToken.Verify("", this._opPublic, out payload), Is.False);
            Assert.That(payload, Is.Empty);
        }

        /// <summary>
        /// Verify（jws を渡さない）：受ける alg は RS256・ES256 だけ。ほかの alg（PS256・ES384 など）は false（例外にしない）。
        /// 鍵を選ぶ前に断るので、設定（証明書・JWK Set）が無くても確かめられる。kid で JWK を引く経路は、配備の設定に依るので対象外。
        /// </summary>
        [Test]
        [Basis("RFC 8725 3.1（受ける alg の集合を決める。鍵を渡さないときは、呼ぶ側が alg を決められないので、従来の 2 つに限る）")]
        [Basis("設計：CmnJwtToken.Verify（jwe を受ける版）の remarks（jws を渡さないとき、RS256・ES256 だけ）")]
        [Basis("#683")]
        [TestCase(JwtConst.PS256)]
        [TestCase(JwtConst.ES384)]
        public void CmnJwtToken_Verify_NoKey_OnlyRs256Es256(string alg)
        {
            (JWS signer, JWS _) = CreateKeyPair(alg);
            string jwt = signer.Create("{\"sub\":\"x\"}");
            string payload;

            Assert.That(JwtReader.TryReadKid(jwt), Is.Null.Or.Empty);
            Assert.That(CmnJwtToken.Verify(jwt, out payload), Is.False, alg);
            Assert.That(payload, Is.Empty);
        }

        /// <summary>
        /// Verify（jwe を渡さない）：扱わない JWE の alg（RSA-OAEP・RSA1_5 以外）は false。
        /// 2026/11/10 までは NotSupportedException だった。鍵を読む前に断るので、設定が無くても確かめられる（#683）。
        /// </summary>
        [Test]
        [Basis("設計：CmnJwtToken.Verify（jwe を受ける版）の remarks（jwe を渡さないとき、扱わない JWE の alg は false）")]
        [Basis("#683")]
        public void CmnJwtToken_Verify_UnsupportedJweAlg()
        {
            string dir = Base64Url("{\"alg\":\"dir\",\"enc\":\"A256GCM\"}") + "..AAAA.AAAA.AAAA";
            string payload;

            Assert.That(dir.Split('.').Length, Is.EqualTo(5));
            Assert.That(CmnJwtToken.Verify(dir, this._opPublic, out payload), Is.False);
            Assert.That(payload, Is.Empty);
        }

        /// <summary>
        /// Verify（jwe を渡さない）：受ける JWE の alg は DecryptionAlg の 1 つだけ（既定 RSA-OAEP）。
        /// RSA1_5 の JWE は、既定では false。DecryptionAlg を RSA1_5 にすると、RSA-OAEP の JWE が false。
        /// どちらも鍵を読む前に断るので、設定が無くても確かめられる。2026/12/15 までは、ヘッダの alg で両方を受けていた（#819）。
        /// </summary>
        [Test]
        [Basis("RFC 8725 3.1（1 つの鍵は、ちょうど 1 つの alg で使う）・3.2（RSA1_5 を避ける）・RFC 7516 11.4（alg の差し替え）")]
        [Basis("設計：CmnJwtToken.DecryptionAlg の remarks（既定 RSA-OAEP。この alg の JWE だけを復号する）")]
        [Basis("#819")]
        public void CmnJwtToken_Verify_DecryptionAlg_OnlyOne()
        {
            (JWS signer, JWS verifier) = CreateKeyPair(JwtConst.RS256);
            string inner = signer.Create("{\"sub\":\"user01\"}");
            string rsa15 = new JWE_Rsa15A128CbcHS256_Param(EnumASymmetricAlgorithm.RsaCng).Create(inner);
            string oaep = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng).Create(inner);
            string payload;

            Assert.That(CmnJwtToken.DecryptionAlg, Is.EqualTo(JwtConst.RSA_OAEP), "既定");

            payload = "x";
            Assert.That(CmnJwtToken.Verify(rsa15, verifier, out payload), Is.False, "既定では RSA1_5 を受けない");
            Assert.That(payload, Is.Empty);

            string noAlg = Base64Url("{\"enc\":\"A256GCM\"}") + ".AAAA.AAAA.AAAA.AAAA";
            payload = "x";
            Assert.That(CmnJwtToken.Verify(noAlg, verifier, out payload), Is.False, "ヘッダに alg の無い JWE");
            Assert.That(payload, Is.Empty);

            string original = CmnJwtToken.DecryptionAlg;
            try
            {
                CmnJwtToken.DecryptionAlg = JwtConst.RSA1_5;
                payload = "x";
                Assert.That(CmnJwtToken.Verify(oaep, verifier, out payload), Is.False, "RSA1_5 にすると RSA-OAEP を受けない");
                Assert.That(payload, Is.Empty);
            }
            finally
            {
                CmnJwtToken.DecryptionAlg = original;
            }
        }

        /// <summary>DecryptionAlg：RSA-OAEP・RSA1_5 のほか（大文字小文字の違い・null・dir）は ArgumentOutOfRangeException で、値は変わらない。</summary>
        /// <param name="value">設定する値</param>
        [TestCase("rsa-oaep")]
        [TestCase("RSA-OAEP-256")]
        [TestCase("dir")]
        [TestCase("")]
        [TestCase(null)]
        [Basis("設計：CmnJwtToken.DecryptionAlg の exception（RSA-OAEP・RSA1_5 のほか）")]
        [Basis("#819")]
        public void CmnJwtToken_DecryptionAlg_Rejected(string value)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => CmnJwtToken.DecryptionAlg = value);
            Assert.That(CmnJwtToken.DecryptionAlg, Is.EqualTo(JwtConst.RSA_OAEP));
        }

#if NETCOREAPP
        /// <summary>
        /// Verify（jwe を渡さない）：設定の秘密鍵（SpRp_RsaPfxFilePath）で、DecryptionAlg の JWE を復号して検証する。
        /// 既定の RSA-OAEP と、DecryptionAlg を RSA1_5 にしたときの RSA1_5（net10.0 だけ。構成を差し替える）。
        /// </summary>
        [Test]
        [Basis("設計：CmnJwtToken.Verify の jwe の param（null なら、CmnClientParams.RsaPfxFilePath で DecryptionAlg の JWE だけを受ける）")]
        [Basis("#819")]
        public void CmnJwtToken_Verify_DecryptionAlg_ConfiguredKey()
        {
            (JWS signer, JWS verifier) = CreateKeyPair(JwtConst.RS256);
            string inner = signer.Create("{\"sub\":\"user01\"}");
            RSAParameters pub;
            using (RSA rsa = TestCertificates.RsaPublicKey())
            {
                pub = rsa.ExportParameters(false);
            }
            string rsa15 = new JWE_Rsa15A128CbcHS256_Param(EnumASymmetricAlgorithm.RsaCng, pub).Create(inner);
            string oaep = new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, pub).Create(inner);

            Dictionary<string, string> values = new Dictionary<string, string>
            {
                { "appSettings:SpRp_RsaPfxFilePath", TestCertificates.RsaPfx },
                { "appSettings:SpRp_RsaPfxPassword", TestCertificates.Password }
            };

            string original = CmnJwtToken.DecryptionAlg;
            try
            {
                GetConfigParameter.InitConfiguration(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
                string payload;

                Assert.That(CmnJwtToken.Verify(oaep, verifier, out payload), Is.True, "既定の RSA-OAEP");
                Assert.That((string)JObject.Parse(payload)[OAuth2AndOIDCConst.sub], Is.EqualTo("user01"));

                CmnJwtToken.DecryptionAlg = JwtConst.RSA1_5;
                Assert.That(CmnJwtToken.Verify(rsa15, verifier, out payload), Is.True, "RSA1_5 にしたとき");
                Assert.That((string)JObject.Parse(payload)[OAuth2AndOIDCConst.sub], Is.EqualTo("user01"));
            }
            finally
            {
                CmnJwtToken.DecryptionAlg = original;
                GetConfigParameter.InitConfiguration(
                    new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>()).Build());
            }
        }
#endif

        /// <summary>alg に合った鍵の組（署名する JWS と、公開鍵だけの検証する JWS）を作る</summary>
        private static (JWS Signer, JWS Verifier) CreateKeyPair(string alg)
        {
            if (JwsFactory.GetKty(alg) == JwtConst.RSA)
            {
                using (RSA rsa = RSA.Create(2048))
                {
                    return (JwsFactory.CreateFromRsaParameters(alg, rsa.ExportParameters(true)),
                        JwsFactory.CreateFromRsaParameters(alg, rsa.ExportParameters(false)));
                }
            }

            ECCurve curve = alg == JwtConst.ES256 ? ECCurve.NamedCurves.nistP256
                : alg == JwtConst.ES384 ? ECCurve.NamedCurves.nistP384 : ECCurve.NamedCurves.nistP521;
            using (ECDsa ec = ECDsa.Create(curve))
            {
                return (JwsFactory.CreateFromEcParameters(alg, ec.ExportParameters(true), true),
                    JwsFactory.CreateFromEcParameters(alg, ec.ExportParameters(false)));
            }
        }

        /// <summary>base64url（区切りの無い none の JWT を作るため）</summary>
        private static string Base64Url(string s)
        {
            return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(s)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        #endregion

        #region AccessToken

        /// <summary>
        /// AccessToken.Verify（jws / iss / auds）：sub・scopes・roles を返す。aud は文字列でも配列でもよい。
        /// iss・aud・鍵・exp のどれかが違えば通らない。
        /// </summary>
        [Test]
        [Basis("RFC 9068 4（iss が一致し、aud が含まれ、署名が正しく、exp より前であること。typ の照合はこのテストの対象外）")]
        [Basis("RFC 7519 4.1.3（aud は配列でもよい）")]
        public void AccessToken_Verify()
        {
            JObject p = new JObject
            {
                [OAuth2AndOIDCConst.iss] = Iss,
                [OAuth2AndOIDCConst.aud] = Aud,
                [OAuth2AndOIDCConst.sub] = "user01",
                [OAuth2AndOIDCConst.scopes] = new JArray("openid", "profile"),
                [OAuth2AndOIDCConst.Scope_Roles] = new JArray("admin")
            };
            string at = this.Sign(p);

            string sub; List<string> roles, scopes; JObject jobj;
            Assert.That(AccessToken.Verify(at, this._opPublic, Iss, new[] { Aud }, out sub, out roles, out scopes, out jobj), Is.True);
            Assert.That(sub, Is.EqualTo("user01"));
            Assert.That(scopes, Is.EqualTo(new[] { "openid", "profile" }));
            Assert.That(roles, Is.EqualTo(new[] { "admin" }));

            // aud が配列（含まれていればよい）
            p[OAuth2AndOIDCConst.aud] = new JArray("other", Aud);
            Assert.That(AccessToken.Verify(this.Sign(p), this._opPublic, Iss, new[] { Aud }, out sub, out roles, out scopes, out jobj), Is.True);

            Assert.That(AccessToken.Verify(at, this._otherPublic, Iss, new[] { Aud }, out sub, out roles, out scopes, out jobj), Is.False, "別の鍵");
            Assert.That(AccessToken.Verify(at, this._opPublic, "https://other/", new[] { Aud }, out sub, out roles, out scopes, out jobj), Is.False, "iss");
            Assert.That(AccessToken.Verify(at, this._opPublic, Iss, new[] { "client02" }, out sub, out roles, out scopes, out jobj), Is.False, "aud");

            p[OAuth2AndOIDCConst.aud] = Aud;
            Assert.That(AccessToken.Verify(this.Sign(p, true), this._opPublic, Iss, new[] { Aud }, out sub, out roles, out scopes, out jobj), Is.False, "exp");

            p.Remove(OAuth2AndOIDCConst.aud);
            Assert.That(AccessToken.Verify(this.Sign(p), this._opPublic, Iss, new[] { Aud }, out sub, out roles, out scopes, out jobj), Is.False, "aud が無い");
        }

        /// <summary>
        /// AccessToken.Verify（jws / iss / auds）：暗号化しない JWT も、渡した鍵の alg（ES・PS・RS）で通る。別の鍵では通らない。
        /// 2026/11/10 より前は、暗号化しない JWT は RS256 だけで、ほかは NotSupportedException だった（#683 で直した）。
        /// </summary>
        [Test]
        [Basis("#695")]
        [Basis("#683")]
        [TestCase(JwtConst.ES256)]
        [TestCase(JwtConst.ES384)]
        [TestCase(JwtConst.PS256)]
        [TestCase(JwtConst.RS384)]
        public void AccessToken_Verify_PlainAsymmetricAlgs(string alg)
        {
            (JWS signer, JWS verifier) = CreateKeyPair(alg);
            JObject p = new JObject
            {
                [OAuth2AndOIDCConst.iss] = Iss,
                [OAuth2AndOIDCConst.aud] = Aud,
                [OAuth2AndOIDCConst.sub] = "user01",
                [OAuth2AndOIDCConst.exp] = DateTimeOffset.Now.AddHours(1).ToUnixTimeSeconds().ToString()
            };
            string at = signer.Create(p.ToString(Formatting.None));

            string sub; List<string> roles, scopes; JObject jobj;
            Assert.That(AccessToken.Verify(at, verifier, Iss, new[] { Aud }, out sub, out roles, out scopes, out jobj), Is.True, alg);
            Assert.That(sub, Is.EqualTo("user01"));

            (JWS _, JWS other) = CreateKeyPair(alg);
            Assert.That(AccessToken.Verify(at, other, Iss, new[] { Aud }, out sub, out roles, out scopes, out jobj), Is.False, "別の鍵");
        }

        /// <summary>
        /// AccessToken.Verify（requireAtJwt を受ける版）：true なら、ヘッダの typ が at+jwt（application/at+jwt）のものだけを通す。
        /// 同じ発行者の ID トークン（typ が JWT）・typ の無いものは断る。false・requireAtJwt を受けない版は、従来どおり typ を見ない。
        /// </summary>
        [Test]
        [Basis("RFC 9068 4（リソース サーバは、typ が at+jwt か application/at+jwt であることを確かめ、ほかの値は断る）")]
        [Basis("OTR-REQ-RFC9068-4-1")]
        [Basis("#805")]
        public void AccessToken_Verify_RequireAtJwt()
        {
            JObject p = new JObject
            {
                [OAuth2AndOIDCConst.iss] = Iss,
                [OAuth2AndOIDCConst.aud] = Aud,
                [OAuth2AndOIDCConst.sub] = "user01",
            };
            string sub = null; List<string> roles, scopes; JObject jobj;
            Func<string, bool, bool> verify = (jwt, require) =>
                AccessToken.Verify(jwt, this._opPublic, Iss, new[] { Aud }, require, out sub, out roles, out scopes, out jobj);

            this._op.JWSHeader.typ = JwtConst.AT_JWT;
            string at = this.Sign(p);
            this._op.JWSHeader.typ = "application/AT+JWT";
            string atLong = this.Sign(p);
            this._op.JWSHeader.typ = JwtConst.JWT;
            string idTokenLike = this.Sign(p);
            this._op.JWSHeader.typ = null;
            string noTyp = this.Sign(p);
            this._op.JWSHeader.typ = JwtConst.AT_JWT;
            string expired = this.Sign(p, true);

            Assert.That(verify(at, true), Is.True, "at+jwt");
            Assert.That(sub, Is.EqualTo("user01"));
            Assert.That(verify(atLong, true), Is.True, "application/ 付きの大文字");
            Assert.That(verify(idTokenLike, true), Is.False, "typ が JWT（同じ発行者の ID トークンなど）");
            Assert.That(verify(noTyp, true), Is.False, "typ が無い");
            Assert.That(verify(expired, true), Is.False, "typ が合っても、ほかの確認（exp）は行う");
            Assert.That(AccessToken.Verify(at, this._otherPublic, Iss, new[] { Aud }, true, out sub, out roles, out scopes, out jobj),
                Is.False, "typ が合っても、署名は確かめる");
            Assert.That(verify("not a jwt", true), Is.False, "JWT でない（例外にしない）");
            Assert.That(AccessToken.Verify(at, this._opPublic, "https://other/", new[] { Aud }, true, out sub, out roles, out scopes, out jobj),
                Is.False, "typ が合っても、iss は確かめる");
            Assert.That(AccessToken.Verify(at, this._opPublic, Iss, new[] { "client02" }, true, out sub, out roles, out scopes, out jobj),
                Is.False, "typ が合っても、aud は確かめる");

            // 外側のヘッダが at+jwt の JWE（5 つの区切り）も、typ の確認の後の復号の確認で断る（受けない alg。DecryptionAlg は RSA-OAEP）。
            // DecryptionAlg の JWE なら、設定の秘密鍵（RsaPfxFilePath）で復号する。設定が無ければ、設定の誤りとして例外（CmnJwtToken.Verify の remarks）
            string atJweLike = Base64Url("{\"alg\":\"RSA1_5\",\"enc\":\"A128CBC-HS256\",\"typ\":\"at+jwt\"}") + ".aaaa.bbbb.cccc.dddd";
            Assert.That(verify(atJweLike, true), Is.False, "外側が at+jwt の JWE");

            // false なら typ を見ない（従来どおり）
            Assert.That(verify(idTokenLike, false), Is.True, "false：typ が JWT");
            Assert.That(verify(noTyp, false), Is.True, "false：typ が無い");

            // requireAtJwt を受けない版は、従来どおり typ を見ない（後方互換性）
            Assert.That(AccessToken.Verify(idTokenLike, this._opPublic, Iss, new[] { Aud }, out sub, out roles, out scopes, out jobj),
                Is.True, "requireAtJwt を受けない版：typ が JWT");
        }

        /// <summary>期待値（iss・auds）を渡さないのは誤用（設定に落とさず、ArgumentNullException）。</summary>
        [Test]
        public void AccessToken_Verify_NoExpectation_Throws()
        {
            string sub; List<string> roles, scopes; JObject jobj;
            Assert.Throws<ArgumentNullException>(() => AccessToken.Verify("x", this._opPublic, "", new[] { Aud }, out sub, out roles, out scopes, out jobj));
            Assert.Throws<ArgumentNullException>(() => AccessToken.Verify("x", this._opPublic, Iss, new string[0], out sub, out roles, out scopes, out jobj));
            Assert.Throws<ArgumentNullException>(() => AccessToken.Verify("x", this._opPublic, "", new[] { Aud }, true, out sub, out roles, out scopes, out jobj));
            Assert.Throws<ArgumentNullException>(() => AccessToken.Verify("x", this._opPublic, Iss, null, true, out sub, out roles, out scopes, out jobj));
        }

        #endregion

        #region IdToken

        /// <summary>
        /// IdToken.CreateHash は SHA-256 の左半分を base64url にした値（OpenID Connect Core 1.0 付録 A の例）。
        /// VerifyHash はその値と照合する。
        /// </summary>
        [Test]
        [Basis("OpenID Connect Core 1.0 3.1.3.6（at_hash）・付録 A.3（access_token と at_hash の例）")]
        public void IdToken_Hash()
        {
            Assert.That(IdToken.CreateHash("jHkWEdUXMU1BwAsC4vtUsZwnNvTIxEl0z9K3vx5KF0Y"), Is.EqualTo("77QmUPtjPfzWtF2AnpK9RQ"));
            Assert.That(IdToken.VerifyHash("jHkWEdUXMU1BwAsC4vtUsZwnNvTIxEl0z9K3vx5KF0Y", "77QmUPtjPfzWtF2AnpK9RQ"), Is.True);
            Assert.That(IdToken.VerifyHash("other", "77QmUPtjPfzWtF2AnpK9RQ"), Is.False);
        }

        /// <summary>
        /// IdToken.CreateHash（alg を受ける版）：alg のハッシュ（256・384・512）の左半分を base64url にした値（#730）。
        /// .NET の SHA256・SHA384・SHA512 で別に求めた値と一致する。256 の alg は、alg を受けない版（SHA-256）と同じ値。
        /// </summary>
        [Test]
        [Basis("OpenID Connect Core 1.0 3.1.3.6（at_hash：ID トークンの alg のハッシュの左半分）・3.3.2.11（c_hash。HS512 なら SHA-512 の左 256 ビット）")]
        [Basis("FAPI 1.0 Advanced 5.1.1（s_hash：ID トークンの alg のハッシュの左半分）")]
        [Basis("RFC 7518 3.1（HS・RS・ES・PS の 256 / 384 / 512 は、SHA-256 / 384 / 512）")]
        [Basis("別実装：.NET の SHA256・SHA384・SHA512 で求めた値の左半分")]
        [Basis("#730")]
        [TestCase(JwtConst.HS256, 256)]
        [TestCase(JwtConst.RS256, 256)]
        [TestCase(JwtConst.PS256, 256)]
        [TestCase(JwtConst.ES256, 256)]
        [TestCase(JwtConst.HS384, 384)]
        [TestCase(JwtConst.RS384, 384)]
        [TestCase(JwtConst.PS384, 384)]
        [TestCase(JwtConst.ES384, 384)]
        [TestCase(JwtConst.HS512, 512)]
        [TestCase(JwtConst.RS512, 512)]
        [TestCase(JwtConst.PS512, 512)]
        [TestCase(JwtConst.ES512, 512)]
        public void IdToken_Hash_Alg(string alg, int bits)
        {
            const string input = "jHkWEdUXMU1BwAsC4vtUsZwnNvTIxEl0z9K3vx5KF0Y";
            string expected = JwtTokenTests.LeftHalfHash(input, bits);

            Assert.That(IdToken.CreateHash(input, alg), Is.EqualTo(expected), alg);
            Assert.That(IdToken.VerifyHash(input, expected, alg), Is.True, alg);
            Assert.That(IdToken.VerifyHash("other", expected, alg), Is.False, alg);

            if (bits == 256)
            {
                // alg を受けない版（SHA-256）と同じ値（OIDC Core 付録 A.3 の at_hash）
                Assert.That(IdToken.CreateHash(input, alg), Is.EqualTo("77QmUPtjPfzWtF2AnpK9RQ"), alg);
            }
            else
            {
                // SHA-256 で求めた値とは違う（長さも違う：384 は 24 バイト、512 は 32 バイト）
                Assert.That(IdToken.VerifyHash(input, IdToken.CreateHash(input), alg), Is.False, alg);
            }
        }

        /// <summary>
        /// IdToken.CreateHash（alg を受ける版）：CmnJwtToken.Verify が受ける alg（JwsFactory.SupportedAlgs）は、すべてハッシュが決まる（#730）。
        /// JwsFactory に alg を足したのに、ハッシュの表に足し忘れると、IdToken.Verify が false でなく ArgumentException になる。その足し忘れに気付くためのテスト。
        /// </summary>
        [Test]
        [Basis("設計：IdToken.VerifyCore の remarks（署名を確かめた JWS の alg のハッシュで照合する）・CmnJwtToken.Verify の remarks（受ける alg は JwsFactory.IsSupported）")]
        [Basis("#730")]
        public void IdToken_Hash_CoversSupportedAlgs()
        {
            foreach (string alg in JwsFactory.SupportedAlgs)
            {
                Assert.DoesNotThrow(() => IdToken.CreateHash("at01", alg), alg);
            }
        }

        /// <summary>IdToken.CreateHash・VerifyHash（alg を受ける版）：ハッシュの決まらない alg は ArgumentException（#730）。</summary>
        [Test]
        [Basis("設計：IdToken.CreateHash（alg を受ける版）の remarks（扱わない alg は ArgumentException）")]
        [Basis("#730")]
        [TestCase("none")]
        [TestCase("EdDSA")]
        [TestCase("rs256")]
        [TestCase("")]
        [TestCase(null)]
        public void IdToken_Hash_UnsupportedAlg_Throws(string alg)
        {
            ArgumentException create = Assert.Throws<ArgumentException>(() => IdToken.CreateHash("at01", alg));
            Assert.That(create.ParamName, Is.EqualTo("alg"));

            ArgumentException verify = Assert.Throws<ArgumentException>(() => IdToken.VerifyHash("at01", "x", alg));
            Assert.That(verify.ParamName, Is.EqualTo("alg"));
        }

        /// <summary>
        /// IdToken.Verify（jws / iss / aud）：at_hash・c_hash・s_hash を、ID トークンの alg のハッシュで照合する（#730）。
        /// 2026/12/01 まで SHA-256 で固定しており、RS384・ES512 などでは、alg に合った正しいハッシュでも false だった。
        /// 256 以外の alg で、SHA-256 で求めたハッシュ（仕様に合わない）は false。
        /// </summary>
        [Test]
        [Basis("OpenID Connect Core 1.0 3.2.2.9（at_hash の照合は、alg に JWA で対応するハッシュで求める）・3.3.2.10（c_hash も同じ）")]
        [Basis("FAPI 1.0 Advanced 5.1.1（s_hash は alg のハッシュ）・5.2.3.1 の 4（s_hash を確かめる）")]
        [Basis("#730")]
        [TestCase(JwtConst.RS256)]
        [TestCase(JwtConst.ES256)]
        [TestCase(JwtConst.RS384)]
        [TestCase(JwtConst.PS512)]
        [TestCase(JwtConst.ES384)]
        [TestCase(JwtConst.ES512)]
        public void IdToken_Verify_HashByAlg(string alg)
        {
            (JWS signer, JWS verifier) = CreateKeyPair(alg);
            JObject p = new JObject
            {
                [OAuth2AndOIDCConst.iss] = Iss,
                [OAuth2AndOIDCConst.aud] = Aud,
                [OAuth2AndOIDCConst.sub] = "user01",
                [OAuth2AndOIDCConst.exp] = DateTimeOffset.Now.AddHours(1).ToUnixTimeSeconds().ToString(),
                [OAuth2AndOIDCConst.at_hash] = IdToken.CreateHash("at01", alg),
                [OAuth2AndOIDCConst.c_hash] = IdToken.CreateHash("code01", alg),
                [OAuth2AndOIDCConst.s_hash] = IdToken.CreateHash("state01", alg)
            };
            string idToken = signer.Create(p.ToString(Formatting.None));
            HashClaimType every = HashClaimType.AtHash | HashClaimType.CHash | HashClaimType.SHash;

            string sub, nonce; JObject jobj;
            Assert.That(IdToken.Verify(idToken, "at01", "code01", "state01", verifier, Iss, Aud, out sub, out nonce, out jobj), Is.True, alg);
            Assert.That(IdToken.Verify(idToken, "at01", "code01", "state01", verifier, Iss, Aud, every, out sub, out nonce, out jobj), Is.True, alg + "（必須）");
            Assert.That(IdToken.Verify(idToken, "at02", "code01", "state01", verifier, Iss, Aud, out sub, out nonce, out jobj), Is.False, alg + "：at_hash");
            Assert.That(IdToken.Verify(idToken, "at01", "code02", "state01", verifier, Iss, Aud, out sub, out nonce, out jobj), Is.False, alg + "：c_hash");
            Assert.That(IdToken.Verify(idToken, "at01", "code01", "state02", verifier, Iss, Aud, out sub, out nonce, out jobj), Is.False, alg + "：s_hash");

            // SHA-256 で求めたハッシュ：256 の alg なら同じ値で通り、それ以外は断る
            p[OAuth2AndOIDCConst.at_hash] = IdToken.CreateHash("at01");
            p[OAuth2AndOIDCConst.c_hash] = IdToken.CreateHash("code01");
            p[OAuth2AndOIDCConst.s_hash] = IdToken.CreateHash("state01");
            string sha256Hashes = signer.Create(p.ToString(Formatting.None));
            bool is256 = alg.EndsWith("256", StringComparison.Ordinal);
            Assert.That(IdToken.Verify(sha256Hashes, "at01", "", "", verifier, Iss, Aud, out sub, out nonce, out jobj), Is.EqualTo(is256), alg + "：SHA-256 の at_hash");
            Assert.That(IdToken.Verify(sha256Hashes, "", "code01", "", verifier, Iss, Aud, out sub, out nonce, out jobj), Is.EqualTo(is256), alg + "：SHA-256 の c_hash");
            Assert.That(IdToken.Verify(sha256Hashes, "", "", "state01", verifier, Iss, Aud, out sub, out nonce, out jobj), Is.EqualTo(is256), alg + "：SHA-256 の s_hash");
        }

        /// <summary>input の ASCII のオクテット列の SHA-256 / 384 / 512 の左半分を base64url にする（部品とは別の実装）</summary>
        private static string LeftHalfHash(string input, int bits)
        {
            byte[] octets = System.Text.Encoding.ASCII.GetBytes(input);
            byte[] hash;
            using (HashAlgorithm ha = bits == 256 ? (HashAlgorithm)SHA256.Create() : bits == 384 ? (HashAlgorithm)SHA384.Create() : SHA512.Create())
            {
                hash = ha.ComputeHash(octets);
            }

            byte[] half = new byte[hash.Length / 2];
            Array.Copy(hash, half, half.Length);
            return Convert.ToBase64String(half).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        /// <summary>
        /// IdToken.Verify（jws / iss / aud）：sub・nonce を返す。at_hash・c_hash・s_hash があれば照合する。
        /// </summary>
        [Test]
        [Basis("OIDC Core 3.1.3.7 の 2・3・6・9（iss の一致・aud に client_id・署名・exp）")]
        [Basis("OIDC Core 3.2.2.9（at_hash）・3.3.2.10（c_hash）")]
        public void IdToken_Verify()
        {
            JObject p = new JObject
            {
                [OAuth2AndOIDCConst.iss] = Iss,
                [OAuth2AndOIDCConst.aud] = Aud,
                [OAuth2AndOIDCConst.sub] = "user01",
                [OAuth2AndOIDCConst.nonce] = "nonce01",
                [OAuth2AndOIDCConst.at_hash] = IdToken.CreateHash("at01"),
                [OAuth2AndOIDCConst.c_hash] = IdToken.CreateHash("code01"),
                [OAuth2AndOIDCConst.s_hash] = IdToken.CreateHash("state01")
            };
            string idToken = this.Sign(p);

            string sub, nonce; JObject jobj;
            Assert.That(IdToken.Verify(idToken, "at01", "code01", "state01", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.True);
            Assert.That(sub, Is.EqualTo("user01"));
            Assert.That(nonce, Is.EqualTo("nonce01"));

            // ハッシュの元が無ければ、照合しない
            Assert.That(IdToken.Verify(idToken, "", "", "", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.True);

            Assert.That(IdToken.Verify(idToken, "at02", "code01", "state01", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.False, "at_hash");
            Assert.That(IdToken.Verify(idToken, "at01", "code02", "state01", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.False, "c_hash");
            Assert.That(IdToken.Verify(idToken, "at01", "code01", "state02", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.False, "s_hash");
            Assert.That(IdToken.Verify(idToken, "", "", "", this._otherPublic, Iss, Aud, out sub, out nonce, out jobj), Is.False, "別の鍵");
            Assert.That(IdToken.Verify(idToken, "", "", "", this._opPublic, "https://other/", Aud, out sub, out nonce, out jobj), Is.False, "iss");
            Assert.That(IdToken.Verify(idToken, "", "", "", this._opPublic, Iss, "client02", out sub, out nonce, out jobj), Is.False, "aud");

            // aud が配列：値がすべて自分なら通す。信頼しない相手が並べば断る（OIDC Core 3.1.3.7 の 3。#804）
            p[OAuth2AndOIDCConst.aud] = new JArray(Aud);
            Assert.That(IdToken.Verify(this.Sign(p), "", "", "", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.True);
            p[OAuth2AndOIDCConst.aud] = new JArray("other", Aud);
            Assert.That(IdToken.Verify(this.Sign(p), "", "", "", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.False, "信頼しない相手が並ぶ（#804）");

            Assert.That(IdToken.Verify(this.Sign(p, true), "", "", "", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.False, "exp");

            Assert.Throws<ArgumentNullException>(() => IdToken.Verify(idToken, "", "", "", this._opPublic, "", Aud, out sub, out nonce, out jobj));
            Assert.Throws<ArgumentNullException>(() => IdToken.Verify(idToken, "", "", "", this._opPublic, Iss, "", out sub, out nonce, out jobj));
        }

        /// <summary>
        /// IdToken.Verify（requiredHashes を受ける版）：必須にしたハッシュ・クレームが無ければ false。在れば照合する（#734）。
        /// None なら、在るときだけ照合する既存の版と同じ（無ければ通す）。
        /// </summary>
        [Test]
        [Basis("OIDC Core 3.2.2.10（id_token token の at_hash は必須）・3.3.2.11（code id_token の c_hash は必須）")]
        [Basis("FAPI 1.0 Advanced 5.2.3.1 の 4（detached signature の s_hash を確かめる）")]
        [Basis("#734")]
        public void IdToken_Verify_RequiredHashes()
        {
            JObject p = new JObject
            {
                [OAuth2AndOIDCConst.iss] = Iss,
                [OAuth2AndOIDCConst.aud] = Aud,
                [OAuth2AndOIDCConst.sub] = "user01"
            };
            string noHash = this.Sign(p);

            string sub, nonce; JObject jobj;

            // ハッシュの無い ID トークン：None（既存の版と同じ）は通し、必須にすると断る
            Assert.That(IdToken.Verify(noHash, "at01", "code01", "state01", this._opPublic, Iss, Aud, HashClaimType.None, out sub, out nonce, out jobj), Is.True, "None");
            Assert.That(IdToken.Verify(noHash, "at01", "code01", "state01", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.True, "既存の版");
            Assert.That(IdToken.Verify(noHash, "at01", "", "", this._opPublic, Iss, Aud, HashClaimType.AtHash, out sub, out nonce, out jobj), Is.False, "at_hash が無い");
            Assert.That(IdToken.Verify(noHash, "", "code01", "", this._opPublic, Iss, Aud, HashClaimType.CHash, out sub, out nonce, out jobj), Is.False, "c_hash が無い");
            Assert.That(IdToken.Verify(noHash, "", "", "state01", this._opPublic, Iss, Aud, HashClaimType.SHash, out sub, out nonce, out jobj), Is.False, "s_hash が無い");

            // at_hash だけが在る：AtHash は通し、AtHash | CHash は断る
            p[OAuth2AndOIDCConst.at_hash] = IdToken.CreateHash("at01");
            string atOnly = this.Sign(p);
            Assert.That(IdToken.Verify(atOnly, "at01", "", "", this._opPublic, Iss, Aud, HashClaimType.AtHash, out sub, out nonce, out jobj), Is.True, "at_hash が在る");
            Assert.That(IdToken.Verify(atOnly, "at01", "code01", "", this._opPublic, Iss, Aud, HashClaimType.AtHash | HashClaimType.CHash, out sub, out nonce, out jobj), Is.False, "c_hash が無い（組み合わせ）");
            Assert.That(IdToken.Verify(atOnly, "at02", "", "", this._opPublic, Iss, Aud, HashClaimType.AtHash, out sub, out nonce, out jobj), Is.False, "必須でも照合する");

            // すべて在る：すべて必須でも通し、どれかが違えば断る
            p[OAuth2AndOIDCConst.c_hash] = IdToken.CreateHash("code01");
            p[OAuth2AndOIDCConst.s_hash] = IdToken.CreateHash("state01");
            string all = this.Sign(p);
            HashClaimType every = HashClaimType.AtHash | HashClaimType.CHash | HashClaimType.SHash;
            Assert.That(IdToken.Verify(all, "at01", "code01", "state01", this._opPublic, Iss, Aud, every, out sub, out nonce, out jobj), Is.True, "すべて在る");
            Assert.That(IdToken.Verify(all, "at01", "code01", "state02", this._opPublic, Iss, Aud, every, out sub, out nonce, out jobj), Is.False, "s_hash が違う");

            // 空文字の at_hash は、無いものとする（None なら照合を飛ばして通し、必須なら断る）
            p[OAuth2AndOIDCConst.at_hash] = "";
            string emptyAt = this.Sign(p);
            Assert.That(IdToken.Verify(emptyAt, "at01", "", "", this._opPublic, Iss, Aud, HashClaimType.None, out sub, out nonce, out jobj), Is.True, "空文字（None）");
            Assert.That(IdToken.Verify(emptyAt, "at01", "", "", this._opPublic, Iss, Aud, HashClaimType.AtHash, out sub, out nonce, out jobj), Is.False, "空文字（必須）");
        }

        /// <summary>
        /// IdToken.Verify（requiredHashes を受ける版）：必須にしたハッシュの照合の元が空なら ArgumentException（呼び出し側の誤り。#734）。
        /// 設定で判定する版も、設定を読む前に確かめる。
        /// </summary>
        [Test]
        [Basis("設計：IdToken.Verify（requiredHashes を受ける版）の param（必須にしたものの照合の元が空なら ArgumentException）")]
        [Basis("#734")]
        public void IdToken_Verify_RequiredHashes_EmptyInput_Throws()
        {
            string idToken = this.Sign(new JObject { [OAuth2AndOIDCConst.iss] = Iss, [OAuth2AndOIDCConst.aud] = Aud });
            string sub, nonce; JObject jobj;

            ArgumentException at = Assert.Throws<ArgumentException>(() => IdToken.Verify(
                idToken, "", "code01", "state01", this._opPublic, Iss, Aud, HashClaimType.AtHash, out sub, out nonce, out jobj));
            Assert.That(at.ParamName, Is.EqualTo("access_token"));

            ArgumentException c = Assert.Throws<ArgumentException>(() => IdToken.Verify(
                idToken, "at01", null, "state01", this._opPublic, Iss, Aud, HashClaimType.CHash, out sub, out nonce, out jobj));
            Assert.That(c.ParamName, Is.EqualTo("code"));

            ArgumentException s = Assert.Throws<ArgumentException>(() => IdToken.Verify(
                idToken, "at01", "code01", "", HashClaimType.SHash, out sub, out nonce, out jobj));
            Assert.That(s.ParamName, Is.EqualTo("state"), "設定で判定する版");

            // 定義に無いビットは、黙って無視せず例外にする（必須のつもりが効かないため）
            ArgumentOutOfRangeException undefined = Assert.Throws<ArgumentOutOfRangeException>(() => IdToken.Verify(
                idToken, "at01", "code01", "state01", this._opPublic, Iss, Aud, (HashClaimType)8, out sub, out nonce, out jobj));
            Assert.That(undefined.ParamName, Is.EqualTo("requiredHashes"));
        }

        /// <summary>
        /// IdToken.Verify（jws / iss / aud）：暗号化しない id_token も、渡した鍵の alg（ES・PS・RS）で通る。別の鍵では通らない。
        /// 2026/11/10 より前は、暗号化しない id_token は RS256 だけで、ほかは NotSupportedException だった（#683 で直した）。
        /// </summary>
        [Test]
        [Basis("#695")]
        [Basis("#683")]
        [Basis("OpenID Connect Core 1.0 3.1.3.7 の 7（id_token の alg は、既定の RS256 か、登録の id_token_signed_response_alg）")]
        [TestCase(JwtConst.ES256)]
        [TestCase(JwtConst.ES384)]
        [TestCase(JwtConst.PS256)]
        [TestCase(JwtConst.RS384)]
        public void IdToken_Verify_PlainAsymmetricAlgs(string alg)
        {
            (JWS signer, JWS verifier) = CreateKeyPair(alg);
            JObject p = new JObject
            {
                [OAuth2AndOIDCConst.iss] = Iss,
                [OAuth2AndOIDCConst.aud] = Aud,
                [OAuth2AndOIDCConst.sub] = "user01",
                [OAuth2AndOIDCConst.nonce] = "nonce01",
                [OAuth2AndOIDCConst.exp] = DateTimeOffset.Now.AddHours(1).ToUnixTimeSeconds().ToString()
            };
            string idToken = signer.Create(p.ToString(Formatting.None));

            string sub, nonce; JObject jobj;
            Assert.That(IdToken.Verify(idToken, "", "", "", verifier, Iss, Aud, out sub, out nonce, out jobj), Is.True, alg);
            Assert.That(sub, Is.EqualTo("user01"));
            Assert.That(nonce, Is.EqualTo("nonce01"));

            (JWS _, JWS other) = CreateKeyPair(alg);
            Assert.That(IdToken.Verify(idToken, "", "", "", other, Iss, Aud, out sub, out nonce, out jobj), Is.False, "別の鍵");
        }

        #endregion

        #region ID トークンの aud に、信頼しない相手（#804）

        /// <summary>
        /// IdToken.Verify（jws / iss / aud）：**aud の値は、すべて渡した aud でなければならない。**
        /// 信頼しない相手が並んだもの（配列）は断る。1 要素の配列・同じ値の繰り返しは通す（#804）。
        /// 2026/12/17 までは、aud を含めば通していた。ResponseObject・AccessToken は、含めば通す（仕様が含むことだけを求める）。
        /// </summary>
        [Test]
        [Basis("OIDC Core 3.1.3.7 の 3（aud が client_id を含まない、または信頼しない相手を含むなら、ID トークンを断る）")]
        [Basis("OTR-REQ-OIDC-CORE-3.1.3.7-3")]
        [Basis("#804")]
        public void IdToken_UntrustedAudInArray_Rejects()
        {
            string sub, nonce; JObject jobj; List<string> roles, scopes;
            Func<JToken, string> sign = aud => this.Sign(new JObject
            {
                [OAuth2AndOIDCConst.iss] = Iss,
                [OAuth2AndOIDCConst.aud] = aud,
                [OAuth2AndOIDCConst.sub] = "user01"
            });

            Assert.That(IdToken.Verify(sign(Aud), "", "", "", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.True, "文字列");
            Assert.That(IdToken.Verify(sign(new JArray(Aud)), "", "", "", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.True, "1 要素の配列");
            Assert.That(IdToken.Verify(sign(new JArray(Aud, Aud)), "", "", "", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.True, "同じ値の繰り返し");
            Assert.That(IdToken.Verify(sign(new JArray(Aud, "other")), "", "", "", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.False, "信頼しない相手が後ろに並ぶ");
            Assert.That(IdToken.Verify(sign(new JArray("other", Aud)), "", "", "", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.False, "信頼しない相手が前に並ぶ");
            Assert.That(IdToken.Verify(sign(new JArray()), "", "", "", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.False, "空の配列");

            // ResponseObject・AccessToken は、含めば通す（JARM 2.4・RFC 9068 4 は含むことを求める）
            string mixed = sign(new JArray("other", Aud));
            Assert.That(ResponseObject.Verify(mixed, this._opPublic, Iss, Aud, out jobj), Is.True, "ResponseObject");
            Assert.That(AccessToken.Verify(mixed, this._opPublic, Iss, new[] { Aud }, out sub, out roles, out scopes, out jobj), Is.True, "AccessToken");
        }

        #endregion

        #region aud が文字列でない（#786）

        /// <summary>
        /// IdToken・ResponseObject・AccessToken の、jws・iss・aud を受ける Verify：
        /// **aud が文字列でも文字列の配列でもないなら、例外ではなく false**（#786）。
        /// 2026/12/13 まで、オブジェクト（配列の要素を含む）で例外を投げていた。AccessToken は、数値を文字列にして照合していた。
        /// </summary>
        [Test]
        [Basis("RFC 7519 4.1.3（aud は StringOrURI の配列か、1 つの StringOrURI）")]
        [Basis("#786")]
        public void Verify_AudNotString()
        {
            JToken[] auds = new JToken[]
            {
                new JObject(new JProperty("x", Aud)),
                new JArray(new JObject(new JProperty("x", Aud)), Aud),
                new JValue(123),
                new JArray(123, Aud)
            };

            foreach (JToken aud in auds)
            {
                JObject p = new JObject
                {
                    [OAuth2AndOIDCConst.iss] = Iss,
                    [OAuth2AndOIDCConst.aud] = aud,
                    [OAuth2AndOIDCConst.sub] = "user01"
                };
                string token = this.Sign(p);
                string label = aud.ToString(Formatting.None);

                string sub, nonce; JObject jobj;
                Assert.That(IdToken.Verify(token, "", "", "", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.False, "IdToken : " + label);
                Assert.That(ResponseObject.Verify(token, this._opPublic, Iss, Aud, out jobj), Is.False, "ResponseObject : " + label);

                List<string> roles, scopes;
                Assert.That(AccessToken.Verify(token, this._opPublic, Iss, new[] { Aud, "123" }, out sub, out roles, out scopes, out jobj), Is.False, "AccessToken : " + label);
            }

            // 文字列・文字列の配列は、今までどおり照合する
            // （ID トークンは、aud の値がすべて自分でなければならない。ほかは含めば通す。#804）
            JObject ok = new JObject
            {
                [OAuth2AndOIDCConst.iss] = Iss,
                [OAuth2AndOIDCConst.aud] = new JArray("other", Aud),
                [OAuth2AndOIDCConst.sub] = "user01"
            };
            string okToken = this.Sign(ok);
            ok[OAuth2AndOIDCConst.aud] = new JArray(Aud);
            string okIdToken = this.Sign(ok);
            {
                string sub, nonce; JObject jobj; List<string> roles, scopes;
                Assert.That(IdToken.Verify(okIdToken, "", "", "", this._opPublic, Iss, Aud, out sub, out nonce, out jobj), Is.True);
                Assert.That(ResponseObject.Verify(okToken, this._opPublic, Iss, Aud, out jobj), Is.True);
                Assert.That(AccessToken.Verify(okToken, this._opPublic, Iss, new[] { Aud }, out sub, out roles, out scopes, out jobj), Is.True);
            }
        }

        #endregion

        #region ResponseObject

        /// <summary>
        /// ResponseObject.Verify（jws / iss / aud）：iss・aud・exp を照合する。
        /// **error を持つ応答も、iss・aud・exp を照合する**（通れば true で、エラーの内容は jobj で受け取る）。
        /// 2026/10/30 まで、error を持つ応答は、署名が正しければ iss・aud・exp を見ずに true だった（#644）。
        /// false でも、署名が正しければ jobj を返す。exp が無い応答は、例外にせず false。
        /// </summary>
        [Test]
        [Basis("JARM 2.1（JWT は常に iss・aud・exp を持つ）・2.1.1（error の応答の例にも iss・aud・exp がある）")]
        [Basis("JARM 2.4 の 2・3・4（iss・aud・exp が合わなければ、応答を断る）")]
        [Basis("#644")]
        public void ResponseObject_Verify()
        {
            JObject p = new JObject
            {
                [OAuth2AndOIDCConst.iss] = Iss,
                [OAuth2AndOIDCConst.aud] = Aud,
                [OAuth2AndOIDCConst.code] = "code01"
            };
            string response = this.Sign(p);
            JObject jobj;

            Assert.That(ResponseObject.Verify(response, this._opPublic, Iss, Aud, out jobj), Is.True);
            Assert.That((string)jobj[OAuth2AndOIDCConst.code], Is.EqualTo("code01"));

            Assert.That(ResponseObject.Verify(response, this._otherPublic, Iss, Aud, out jobj), Is.False, "別の鍵");
            Assert.That(ResponseObject.Verify(response, this._opPublic, "https://other/", Aud, out jobj), Is.False, "iss");
            Assert.That(ResponseObject.Verify(response, this._opPublic, Iss, "client02", out jobj), Is.False, "aud");
            Assert.That(ResponseObject.Verify(this.Sign(p, true), this._opPublic, Iss, Aud, out jobj), Is.False, "exp");

            // exp が無い応答は、例外にせず false
            JObject noExp = new JObject
            {
                [OAuth2AndOIDCConst.iss] = Iss,
                [OAuth2AndOIDCConst.aud] = Aud,
                [OAuth2AndOIDCConst.code] = "code01"
            };
            Assert.That(ResponseObject.Verify(this._op.Create(noExp.ToString(Formatting.None)), this._opPublic, Iss, Aud, out jobj), Is.False, "exp が無い");

            // error の応答も、iss・aud・exp を照合する（#644）
            JObject error = new JObject
            {
                [OAuth2AndOIDCConst.iss] = Iss,
                [OAuth2AndOIDCConst.aud] = Aud,
                [OAuth2AndOIDCConst.error] = "access_denied"
            };
            Assert.That(ResponseObject.Verify(this.Sign(error), this._opPublic, Iss, Aud, out jobj), Is.True, "error の応答");
            Assert.That((string)jobj[OAuth2AndOIDCConst.error], Is.EqualTo("access_denied"));

            Assert.That(ResponseObject.Verify(this.Sign(error), this._opPublic, Iss, "client02", out jobj), Is.False, "error の応答：aud が違う");
            Assert.That((string)jobj[OAuth2AndOIDCConst.error], Is.EqualTo("access_denied"), "false でも、署名が正しければ jobj を返す");
            Assert.That(ResponseObject.Verify(this.Sign(error), this._opPublic, "https://other/", Aud, out jobj), Is.False, "error の応答：iss が違う");
            Assert.That(ResponseObject.Verify(this.Sign(error, true), this._opPublic, Iss, Aud, out jobj), Is.False, "error の応答：exp");

            JObject bareError = new JObject { [OAuth2AndOIDCConst.error] = "access_denied" };
            Assert.That(ResponseObject.Verify(this.Sign(bareError), this._opPublic, Iss, Aud, out jobj), Is.False, "error の応答：iss・aud が無い");
            Assert.That(ResponseObject.Verify(this.Sign(bareError), this._otherPublic, Iss, Aud, out jobj), Is.False, "error の応答：別の鍵");
            Assert.That(jobj, Is.Null, "署名が通らなければ jobj は null");

            Assert.Throws<ArgumentNullException>(() => ResponseObject.Verify(response, this._opPublic, "", Aud, out jobj));
            Assert.Throws<ArgumentNullException>(() => ResponseObject.Verify(response, this._opPublic, Iss, "", out jobj));
        }

        #endregion

        #region NumericDate（#647）

        /// <summary>ペイロードに exp を入れて署名する（exp はそのまま入れる。数値・小数・文字列・無し）</summary>
        private string SignWithExp(JObject payload, JToken exp)
        {
            JObject p = (JObject)payload.DeepClone();
            if (exp != null)
            {
                p[OAuth2AndOIDCConst.exp] = exp;
            }
            return this._op.Create(p.ToString(Formatting.None));
        }

        /// <summary>
        /// CmnJwtToken.VerifyExp・VerifyNbf：小数・指数表記の NumericDate を読む。カルチャに依らない。
        /// 無い・読めない値（long の範囲を超える値を含む）は、例外にせず false。
        /// </summary>
        /// <remarks>
        /// **exp と同じ秒は通す**（いまの秒 ≦ exp で通す。従来の振る舞いのまま）。RFC 7519 4.1.4 の
        /// 「exp 以後は受けない」より 1 秒緩い。時計に依って不安定になるので、この境界はテストしていない（観測）。
        /// </remarks>
        [Test]
        [Basis("RFC 7519 2（NumericDate は JSON の数値で、整数でない値も表せる）")]
        [Basis("RFC 7519 4.1.4（exp を過ぎたら受けない）・4.1.5（nbf より前は受けない）")]
        [Basis("#647")]
        public void CmnJwtToken_NumericDate()
        {
            long now = DateTimeOffset.Now.ToUnixTimeSeconds();

            Assert.That(CmnJwtToken.VerifyExp((now + 60) + ".5"), Is.True, "小数（未来）");
            Assert.That(CmnJwtToken.VerifyExp((now - 60) + ".5"), Is.False, "小数（過去）");
            Assert.That(CmnJwtToken.VerifyExp(((decimal)(now + 3600)).ToString("E12", System.Globalization.CultureInfo.InvariantCulture)), Is.True, "指数表記");
            Assert.That(CmnJwtToken.VerifyNbf((now - 60) + ".5"), Is.True, "小数（過去）");
            Assert.That(CmnJwtToken.VerifyNbf((now + 60) + ".5"), Is.False, "小数（未来）");

            // 読めない値は、例外にせず false（2026/11/05 までは long.Parse の例外）
            Assert.That(CmnJwtToken.VerifyExp("abc"), Is.False, "数値でない");
            Assert.That(CmnJwtToken.VerifyExp(""), Is.False, "空");
            Assert.That(CmnJwtToken.VerifyExp(null), Is.False, "null");
            Assert.That(CmnJwtToken.VerifyNbf("abc"), Is.False, "nbf：数値でない");
            Assert.That(CmnJwtToken.VerifyExp("1e400"), Is.False, "decimal に収まらない");
            Assert.That(CmnJwtToken.VerifyExp("1e20"), Is.False, "long の範囲を超える（極端に遠い未来を通さない）");
            Assert.That(CmnJwtToken.VerifyExp("-1"), Is.False, "負の値（1970 年より前）");
            Assert.That(CmnJwtToken.VerifyNbf("-1"), Is.True, "nbf：負の値（1970 年より前なので、もう有効）");

            // カルチャに依らない（小数点が "," のカルチャでも、"." を小数点として読む）
            System.Globalization.CultureInfo saved = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                Assert.That(CmnJwtToken.VerifyExp((now + 60) + ".5"), Is.True, "de-DE でも小数を読む");
                Assert.That(CmnJwtToken.VerifyExp((now - 60) + ".5"), Is.False, "de-DE：小数（過去）");
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = saved;
            }
        }

        /// <summary>
        /// AccessToken・IdToken・ResponseObject の Verify：exp が小数の数値でも読む。
        /// 文字列の exp（従来どおり）も読む。無い・読めない exp は、例外にせず false。
        /// </summary>
        [Test]
        [Basis("RFC 7519 2（NumericDate は JSON の数値で、整数でない値も表せる）・4.1.4（exp を過ぎたら受けない）")]
        [Basis("#647")]
        public void Verify_ExpAsNumericDate()
        {
            long now = DateTimeOffset.Now.ToUnixTimeSeconds();
            JObject p = new JObject
            {
                [OAuth2AndOIDCConst.iss] = Iss,
                [OAuth2AndOIDCConst.aud] = Aud,
                [OAuth2AndOIDCConst.sub] = "user01"
            };

            // 期待：未来なら true、過去・無し・読めないなら false
            JToken[] valid =
            {
                new JValue(now + 3600.5),
                new JValue(now + 3600),
                new JValue((now + 3600).ToString()),
                // 指数表記（JSON の字面のまま入れる）
                new JRaw(((decimal)(now + 3600)).ToString("E12", System.Globalization.CultureInfo.InvariantCulture))
            };
            JToken[] invalid =
            {
                new JValue(now - 3600.5), null, new JValue("abc"), new JObject(), new JValue(true),
                new JValue(-1),
                // long の範囲を超える（double で届く）
                new JValue(1e20),
                // 1 秒前の小数（16 桁）。15 桁に丸めると now になり、通ってしまう（net48 の既定の書式。レビューの指摘 1）。
                //   **端数は double で表せる値にする**（10 桁の秒では double の刻みが約 2.4e-7 なので、0.9999999 は now に丸まる）
                new JValue((double)(now - 1) + 0.999996)
            };

            string sub, nonce; List<string> roles, scopes; JObject jobj;
            Func<string, bool> at = t => AccessToken.Verify(t, this._opPublic, Iss, new[] { Aud }, out sub, out roles, out scopes, out jobj);
            Func<string, bool> id = t => IdToken.Verify(t, "", "", "", this._opPublic, Iss, Aud, out sub, out nonce, out jobj);
            Func<string, bool> ro = t => ResponseObject.Verify(t, this._opPublic, Iss, Aud, out jobj);

            foreach (JToken exp in valid)
            {
                string token = this.SignWithExp(p, exp);
                Assert.That(at(token), Is.True, "AccessToken：" + exp.Type + " " + exp);
                Assert.That(id(token), Is.True, "IdToken：" + exp.Type + " " + exp);
                Assert.That(ro(token), Is.True, "ResponseObject：" + exp.Type + " " + exp);
            }

            foreach (JToken exp in invalid)
            {
                string token = this.SignWithExp(p, exp);
                string label = exp == null ? "無し" : exp.Type + " " + exp.ToString(Formatting.None);
                Assert.That(at(token), Is.False, "AccessToken：" + label);
                Assert.That(id(token), Is.False, "IdToken：" + label);
                Assert.That(ro(token), Is.False, "ResponseObject：" + label);
            }
        }

        /// <summary>
        /// CmnJwtToken.TryReadNumericDate：JSON の数値の NumericDate を、整数・小数・指数表記で読む。
        /// 文字列は acceptString が false なら読まない。数値でない型・long を超える値は読めない（seconds は 0）。カルチャに依らない。
        /// </summary>
        [Test]
        [Basis("RFC 7519 2（NumericDate は JSON の数値で、整数でない値も表せる）")]
        [Basis("設計：CmnJwtToken.TryReadNumericDate の remarks（カルチャに依らない。long の範囲を超える値は読めない）")]
        [Basis("#661")]
        public void CmnJwtToken_TryReadNumericDate()
        {
            decimal seconds;

            Assert.That(CmnJwtToken.TryReadNumericDate(new JValue(1000L), false, out seconds), Is.True, "整数");
            Assert.That(seconds, Is.EqualTo(1000m));
            Assert.That(CmnJwtToken.TryReadNumericDate(new JValue(1000.5), false, out seconds), Is.True, "小数");
            Assert.That(seconds, Is.EqualTo(1000.5m));
            Assert.That(CmnJwtToken.TryReadNumericDate(JToken.Parse("1.0E3"), false, out seconds), Is.True, "指数表記");
            Assert.That(seconds, Is.EqualTo(1000m));

            Assert.That(CmnJwtToken.TryReadNumericDate(new JValue("1000"), false, out seconds), Is.False, "文字列（acceptString でない）");
            Assert.That(seconds, Is.EqualTo(0m));

            foreach (JToken bad in new JToken[] { null, JValue.CreateNull(), new JValue("abc"), new JValue(true), new JObject(), new JArray(1000), new JValue(1e20) })
            {
                string label = bad == null ? "null" : bad.Type + " " + bad.ToString(Formatting.None);
                Assert.That(CmnJwtToken.TryReadNumericDate(bad, true, out seconds), Is.False, label);
                Assert.That(seconds, Is.EqualTo(0m), label + "：seconds は 0");
            }

            System.Globalization.CultureInfo saved = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                Assert.That(CmnJwtToken.TryReadNumericDate(new JValue(1000.5), false, out seconds), Is.True, "de-DE：小数");
                Assert.That(seconds, Is.EqualTo(1000.5m));
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = saved;
            }
        }

        /// <summary>
        /// CmnJwtToken.TryReadNumericDate：acceptString が true なら、数値の文字列も読む（カルチャに依らない）。
        /// </summary>
        [Test]
        [Observation("NumericDate は JSON の数値（RFC 7519 2）なので、文字列を読むのは仕様の外。exp・nbf は従来から文字列でも読んでいた（CreateExpClaim などが文字列を返す）ので、互換のために残している（#647・#661）")]
        public void CmnJwtToken_TryReadNumericDate_String()
        {
            decimal seconds;

            Assert.That(CmnJwtToken.TryReadNumericDate(new JValue("1000"), true, out seconds), Is.True, "文字列");
            Assert.That(seconds, Is.EqualTo(1000m));

            System.Globalization.CultureInfo saved = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                Assert.That(CmnJwtToken.TryReadNumericDate(new JValue("1000.5"), true, out seconds), Is.True, "de-DE：小数の文字列");
                Assert.That(seconds, Is.EqualTo(1000.5m));
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = saved;
            }
        }

        /// <summary>
        /// CmnJwtToken.ClockSkewSeconds：nbf・iat が、許容幅（既定 10 秒）までは未来でも通り、それより先は断る。
        /// 0 にすると従来どおり許容しない。上限は 60 秒で、範囲外は ArgumentOutOfRangeException。exp は対象外。
        /// </summary>
        [Test]
        [Basis("FAPI 2.0 Security Profile 5.3.2.1 の 13・Note 3（iat・nbf が 0〜10 秒先の JWT は受け付ける。60 秒より先は断る。10〜60 秒は受けてもよい）")]
        [Basis("#689")]
        public void ClockSkew_NbfAndIat()
        {
            int original = CmnJwtToken.ClockSkewSeconds;
            try
            {
                Assert.That(CmnJwtToken.DefaultClockSkewSeconds, Is.EqualTo(10));
                CmnJwtToken.ClockSkewSeconds = CmnJwtToken.DefaultClockSkewSeconds;
                const long now = 1000;

                // 既定 10 秒
                foreach (Func<JToken, long, bool> verify in new Func<JToken, long, bool>[] {
                    CmnJwtToken.VerifyNbfClaimWithClockSkew, CmnJwtToken.VerifyIatClaim })
                {
                    Assert.That(verify(new JValue(now - 100), now), Is.True, "過去");
                    Assert.That(verify(new JValue(now), now), Is.True, "いま");
                    Assert.That(verify(new JValue(now + 8), now), Is.True, "8 秒先");
                    Assert.That(verify(new JValue(now + 10), now), Is.True, "10 秒先（許容の境界）");
                    Assert.That(verify(new JValue(now + 10.5), now), Is.False, "10.5 秒先（小数はそのまま比べる）");
                    Assert.That(verify(new JValue(now + 11), now), Is.False, "11 秒先");
                    Assert.That(verify(new JValue((now + 8).ToString()), now), Is.True, "文字列（8 秒先）");
                    Assert.That(verify(new JValue("abc"), now), Is.False, "読めない");
                    Assert.That(verify(null, now), Is.False, "無い");
                }

                // 0 にすると、従来どおり許容しない
                CmnJwtToken.ClockSkewSeconds = 0;
                Assert.That(CmnJwtToken.VerifyNbfClaimWithClockSkew(new JValue(now), now), Is.True, "0：いま");
                Assert.That(CmnJwtToken.VerifyNbfClaimWithClockSkew(new JValue(now + 1), now), Is.False, "0：1 秒先");
                Assert.That(CmnJwtToken.VerifyIatClaim(new JValue(now + 1), now), Is.False, "0：iat が 1 秒先");

                // 上限 60 秒
                CmnJwtToken.ClockSkewSeconds = 60;
                Assert.That(CmnJwtToken.VerifyNbfClaimWithClockSkew(new JValue(now + 60), now), Is.True, "60：60 秒先");
                Assert.That(CmnJwtToken.VerifyNbfClaimWithClockSkew(new JValue(now + 61), now), Is.False, "60：61 秒先");
                Assert.That(CmnJwtToken.VerifyIatClaim(new JValue(now + 61), now), Is.False, "60：iat が 61 秒先");

                // exp は対象外（過ぎた exp は、ずれで救わない）
                Assert.That(CmnJwtToken.VerifyExpClaim(new JValue(now - 1), now), Is.False, "exp は許容しない");

                // 範囲外は例外で、値は変わらない
                Assert.Throws<ArgumentOutOfRangeException>(() => CmnJwtToken.ClockSkewSeconds = -1);
                Assert.Throws<ArgumentOutOfRangeException>(() => CmnJwtToken.ClockSkewSeconds = 61);
                Assert.That(CmnJwtToken.ClockSkewSeconds, Is.EqualTo(60));
            }
            finally
            {
                CmnJwtToken.ClockSkewSeconds = original;
            }
        }

        /// <summary>
        /// CmnJwtToken.VerifyExpClaim・VerifyNbfClaim：渡した時刻で exp・nbf を確かめる。
        /// exp より後・nbf より前は false。小数はそのまま比べる。無い・読めない値は false。
        /// </summary>
        [Test]
        [Basis("RFC 7519 4.1.4（exp 以後は受けない）・4.1.5（nbf より前は受けない）")]
        [Basis("#661")]
        public void CmnJwtToken_VerifyExpNbfClaim()
        {
            Assert.That(CmnJwtToken.VerifyExpClaim(new JValue(1000L), 999), Is.True, "exp：前");
            Assert.That(CmnJwtToken.VerifyExpClaim(new JValue(1000L), 1001), Is.False, "exp：後");
            Assert.That(CmnJwtToken.VerifyExpClaim(new JValue(1000.5), 1000), Is.True, "exp：小数（前）");
            Assert.That(CmnJwtToken.VerifyExpClaim(new JValue(1000.5), 1001), Is.False, "exp：小数（後）");

            Assert.That(CmnJwtToken.VerifyNbfClaim(new JValue(1000L), 999), Is.False, "nbf：前");
            Assert.That(CmnJwtToken.VerifyNbfClaim(new JValue(1000L), 1000), Is.True, "nbf：同じ秒");
            Assert.That(CmnJwtToken.VerifyNbfClaim(new JValue(999.5), 999), Is.False, "nbf：小数（前）");
            Assert.That(CmnJwtToken.VerifyNbfClaim(new JValue(999.5), 1000), Is.True, "nbf：小数（後）");

            foreach (JToken bad in new JToken[] { null, new JValue("abc"), new JObject(), new JValue(1e20) })
            {
                string label = bad == null ? "null" : bad.Type + " " + bad.ToString(Formatting.None);
                Assert.That(CmnJwtToken.VerifyExpClaim(bad, 0), Is.False, "exp：" + label);
                Assert.That(CmnJwtToken.VerifyNbfClaim(bad, 2000), Is.False, "nbf：" + label);
            }
        }

        /// <summary>
        /// CmnJwtToken.VerifyExpClaim・VerifyNbfClaim：exp と同じ秒は通し、数値の文字列の exp・nbf も読む。
        /// </summary>
        [Test]
        [Observation("exp と同じ秒を通すのは、RFC 7519 4.1.4（exp 以後は受けない）より 1 秒緩い。文字列の exp・nbf を読むのは、NumericDate（JSON の数値。RFC 7519 2）の外。どちらも以前の振る舞いを互換のために残している（#647）")]
        public void CmnJwtToken_VerifyExpNbfClaim_Compat()
        {
            Assert.That(CmnJwtToken.VerifyExpClaim(new JValue(1000L), 1000), Is.True, "exp：同じ秒");
            Assert.That(CmnJwtToken.VerifyExpClaim(new JValue("1000"), 1000), Is.True, "exp：文字列");
            Assert.That(CmnJwtToken.VerifyNbfClaim(new JValue("1000"), 1000), Is.True, "nbf：文字列");
        }

        #endregion
    }
}
