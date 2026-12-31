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
//* クラス名        ：WycheproofJoseTests
//* クラス日本語名  ：JOSE の部品を、Project Wycheproof のテスト ベクタで確かめる単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/31  玄人 幸道         新規作成（#880）
//*  2026/12/31  玄人 幸道         JWK の use・key_ops の 6 件を、観測から Jws_Verify へ移した（#884）
//*  2026/12/31  玄人 幸道         RSA・EC の鍵の組から、kid と alg で選ぶようにした（#884）
//*  2026/12/31  玄人 幸道         ROCA の弱い RSA 鍵の 2 件を、観測からベクタどおりの検証へ移した（#885）
//*  2026/12/31  玄人 幸道         base64url の非正規な書き方の 375 を、観測からベクタどおりの検証へ移した。367・370 は、ベクタの文字列が正規なので、理由を直して観測に残した（#886）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestPublic.Security.Jwt
{
    /// <summary>JOSE の部品を、Project Wycheproof のテスト ベクタで確かめる単体テスト</summary>
    /// <remarks>
    /// **ベクタは Security/Jwt/Wycheproof/ に写したもの**（C2SP/wycheproof の testvectors_v1。取った版は Wycheproof/README.md）。
    /// 1 件ごとに、ベクタの result（valid なら受ける、invalid なら断る）と、部品の振る舞いを比べる。
    ///
    /// **部品を使う側（Framework）が通る経路で確かめる**：
    /// ・JWS：ヘッダの alg と、ベクタの鍵（JWK）から、検証器を作る（RSA・EC は JwsFactory.CreateFromJwk。
    ///   jwks_uri の鍵で検証するときと同じ。HMAC は JWS_HS*(JWK)）。鍵の組（keys）なら、RSA・EC はヘッダの kid と alg で
    ///   JwkSet.GetJwkObject から選ぶ（#884）。HS* は kid だけで引く（受け手が持つ共通鍵の鍵の組から選ぶ口は、部品に無い）
    /// ・JWE：ヘッダの alg・enc に当たる部品（RSA-OAEP ＋ A256GCM、RSA1_5 ＋ A128CBC-HS256）に、ベクタの秘密鍵を渡して復号する
    /// 部品が持たない alg・enc の JWE のベクタは、回さずに数える（Coverage が件数を測る）。
    /// ベクタの result と部品の振る舞いが違う JWS は、KnownDeviations に理由の Issue と並べ、観測として測る（Jws_Verify_Known）。
    ///
    /// **MatchJwkAlg は静的な設定**なので、Jws_Verify_MatchJwkAlg は finally で元の値に戻す。
    /// このクラスのテストを並行して回さない（NUnit の既定は並行しない）。
    /// </remarks>
    [TestFixture]
    public class WycheproofJoseTests
    {
        #region ベクタの読み込み

        /// <summary>ベクタ 1 件</summary>
        public class Vector
        {
            /// <summary>ファイル名（拡張子なし）</summary>
            public string File;

            /// <summary>tcId</summary>
            public int TcId;

            /// <summary>comment</summary>
            public string Comment;

            /// <summary>valid / invalid</summary>
            public string Result;

            /// <summary>flags</summary>
            public string[] Flags;

            /// <summary>JWS・JWE（compact なら文字列、JSON serialization ならオブジェクト）</summary>
            public JToken Token;

            /// <summary>JWE か（項目が jwe）</summary>
            public bool IsJwe;

            /// <summary>検証に使う鍵（group の public、無ければ private）</summary>
            public JObject Key;

            /// <summary>復号に使う鍵（group の private）</summary>
            public JObject PrivateKey;

            /// <summary>平文（JWE だけ。16 進）</summary>
            public string Pt;

            /// <summary>名前</summary>
            public override string ToString()
            {
                return this.File + "_" + this.TcId;
            }
        }

        /// <summary>ファイルを読み、ベクタの一覧にする</summary>
        /// <param name="file">ファイル名（拡張子なし）</param>
        /// <returns>ベクタの一覧（JWS は項目 jws、JWE は項目 jwe）</returns>
        public static List<Vector> Load(string file)
        {
            // TestCaseSource は TestContext より前に呼ばれるので、アセンブリの場所から引く
            string dir = Path.Combine(
                Path.GetDirectoryName(typeof(WycheproofJoseTests).Assembly.Location), "Security", "Jwt", "Wycheproof");
            JObject root = JObject.Parse(System.IO.File.ReadAllText(Path.Combine(dir, file + ".json")));

            List<Vector> list = new List<Vector>();
            foreach (JObject group in root["testGroups"])
            {
                JObject priv = group["private"] as JObject;
                JObject pub = group["public"] as JObject;

                foreach (JObject test in group["tests"])
                {
                    list.Add(new Vector()
                    {
                        File = file,
                        TcId = (int)test["tcId"],
                        Comment = (string)test["comment"],
                        Result = (string)test["result"],
                        Flags = test["flags"].Select(x => (string)x).ToArray(),
                        Token = test["jws"] ?? test["jwe"],
                        IsJwe = test["jwe"] != null,
                        Key = pub ?? priv,
                        PrivateKey = priv,
                        Pt = (string)test["pt"]
                    });
                }
            }

            return list;
        }

        /// <summary>compact serialization のヘッダを読む（読めなければ null）</summary>
        /// <param name="token">JWS・JWE</param>
        /// <returns>ヘッダ</returns>
        private static JObject ReadHeader(JToken token)
        {
            if (token == null || token.Type != JTokenType.String)
            {
                return null;
            }

            try
            {
                string[] parts = ((string)token).Split('.');
                return JObject.Parse(CustomEncode.ByteToString(
                    CustomEncode.FromBase64UrlString(parts[0]), CustomEncode.UTF_8));
            }
            catch (Exception)
            {
                return null;
            }
        }

        #endregion

        #region JWS

        /// <summary>
        /// ベクタの result と、部品の振る舞いが違う JWS（ファイル名, tcId → 理由）
        /// </summary>
        /// <remarks>
        /// **今の振る舞いを写した観測**（Jws_Verify_Known が測る）。直したら、ここから外して Jws_Verify に移す。
        /// ・鍵の alg と違う alg で署名したもの：MatchJwkAlg が既定で false なので受ける（RFC 8725 3.1。#819）。true なら断る（Jws_Verify_MatchJwkAlg）
        /// ・共通鍵の鍵の組の重なり・混在（HS256）：#884（RSA・EC は kid と alg で選ぶが、共通鍵の鍵の組から選ぶ口は部品に無い。Framework は公開の鍵の組の共通鍵を使わない）
        /// ・invalidBase64Padding・invalidBase64PaddingInPayload（ベクタは invalid）：ベクタの jws の文字列は、= を含まない正規な base64url で、MAC も合うので、部品は受ける（RFC 7515 2 に照らして正しい形。#886 で調べた。375 の非正規な書き方は断る）
        /// ・不正な文字を挿したもの（ベクタは valid）：部品は断る（Compact Serialization の文字を確かめる。#814）
        /// </remarks>
        private static readonly Dictionary<string, string> KnownDeviations = new Dictionary<string, string>()
        {
            { "json_web_signature_test_332", "#819" }, { "json_web_signature_test_334", "#819" },
            { "json_web_signature_test_336", "#819" }, { "json_web_signature_test_338", "#819" },
            { "json_web_signature_test_340", "#819" }, { "json_web_key_test_19", "#819" },
            { "json_web_key_test_20", "#819" },
            { "json_web_key_test_1", "#884" }, { "json_web_key_test_4", "#884" },
            { "json_web_crypto_test_47", "#884" },
            { "json_web_signature_test_367", "#886" }, { "json_web_signature_test_370", "#886" },
            { "json_web_signature_test_372", "#814" }, { "json_web_signature_test_373", "#814" }
        };

        /// <summary>JWS のファイル</summary>
        private static readonly string[] JwsFiles = new string[] { "json_web_signature_test", "json_web_key_test", "json_web_crypto_test" };

        /// <summary>JWS のベクタ（ベクタの result どおりに振る舞うもの）</summary>
        public static IEnumerable<TestCaseData> JwsVectors()
        {
            foreach (string file in WycheproofJoseTests.JwsFiles)
            {
                foreach (Vector v in WycheproofJoseTests.Load(file).Where(x => !x.IsJwe))
                {
                    if (!WycheproofJoseTests.KnownDeviations.ContainsKey(v.ToString()))
                    {
                        yield return new TestCaseData(v).SetName("Jws_" + v.ToString());
                    }
                }
            }
        }

        /// <summary>JWS のベクタ（ベクタの result と、部品の振る舞いが違うもの）</summary>
        public static IEnumerable<TestCaseData> KnownJwsVectors()
        {
            foreach (string file in WycheproofJoseTests.JwsFiles)
            {
                foreach (Vector v in WycheproofJoseTests.Load(file).Where(x => !x.IsJwe))
                {
                    string reason;
                    if (WycheproofJoseTests.KnownDeviations.TryGetValue(v.ToString(), out reason))
                    {
                        yield return new TestCaseData(v, reason).SetName("JwsKnown_" + v.ToString());
                    }
                }
            }
        }

        /// <summary>
        /// JWS のベクタを、部品を使う側の経路で検証し、ベクタの result と比べる。
        /// </summary>
        /// <param name="v">ベクタ</param>
        [TestCaseSource(nameof(JwsVectors))]
        [Basis("Project Wycheproof testvectors_v1（json_web_signature_test・json_web_key_test・json_web_crypto_test。tcId はテストの名前）")]
        public void Jws_Verify(Vector v)
        {
            bool accepted = WycheproofJoseTests.VerifyJws(v.Key, v.Token);

            Assert.That(accepted, Is.EqualTo(v.Result == "valid"),
                v.Comment + "（flags：" + string.Join(",", v.Flags) + "）");
        }

        /// <summary>JWS のベクタ（鍵の alg と違う alg で署名したもの。#819）</summary>
        public static IEnumerable<TestCaseData> MismatchedAlgVectors()
        {
            return WycheproofJoseTests.KnownJwsVectors()
                .Where(x => (string)x.Arguments[1] == "#819")
                .Select(x => new TestCaseData(x.Arguments[0]).SetName("JwsMatchJwkAlg_" + x.Arguments[0].ToString()));
        }

        /// <summary>
        /// ベクタの result と違う振る舞いの JWS が、今も同じ振る舞いをする（invalid を受ける・valid を断る）。
        /// </summary>
        /// <param name="v">ベクタ</param>
        /// <param name="reason">理由の Issue</param>
        [TestCaseSource(nameof(KnownJwsVectors))]
        [Observation("Wycheproof のベクタと違う、今の部品の振る舞いを写した（理由の Issue は KnownDeviations。直したら Jws_Verify に移す）")]
        public void Jws_Verify_Known(Vector v, string reason)
        {
            bool accepted = WycheproofJoseTests.VerifyJws(v.Key, v.Token);

            Assert.That(accepted, Is.EqualTo(v.Result != "valid"), reason + "：" + v.Comment);
        }

        /// <summary>
        /// 鍵の alg と違う alg で署名した JWS は、MatchJwkAlg を true にすれば断る。
        /// </summary>
        /// <param name="v">ベクタ</param>
        [TestCaseSource(nameof(MismatchedAlgVectors))]
        [Basis("RFC 8725 3.1（1 つの鍵を 1 つの alg で）")]
        [Basis("Project Wycheproof testvectors_v1（WrongPrimitive・mismatchedAlgAndCurve）")]
        public void Jws_Verify_MatchJwkAlg(Vector v)
        {
            bool accepted;
            bool original = JwsFactory.MatchJwkAlg;
            try
            {
                JwsFactory.MatchJwkAlg = true;
                accepted = WycheproofJoseTests.VerifyJws(v.Key, v.Token);
            }
            finally
            {
                JwsFactory.MatchJwkAlg = original;
            }

            Assert.That(accepted, Is.False, v.Comment);
        }

        /// <summary>
        /// 回したベクタの件数（ファイルを取り直したとき、回す・回さないの顔ぶれが黙って変わらないように）。
        /// </summary>
        [Test]
        [Observation("cb2308fa のベクタの件数を写した（取り直したら数え直す。Wycheproof/README.md）")]
        public void Coverage()
        {
            List<Vector> jws = WycheproofJoseTests.JwsFiles.SelectMany(f => WycheproofJoseTests.Load(f)).Where(x => !x.IsJwe).ToList();
            Assert.That(jws.Count, Is.EqualTo(401 + 26 + 49), "JWS のベクタ（すべて回す）");
            Assert.That(WycheproofJoseTests.KnownDeviations.Keys.All(k => jws.Any(v => v.ToString() == k)), Is.True,
                "KnownDeviations の件は、どれもベクタに在る");
            Assert.That(WycheproofJoseTests.KnownDeviations.Count, Is.EqualTo(14));

            List<Vector> jwe = WycheproofJoseTests.Load("json_web_encryption_test")
                .Concat(WycheproofJoseTests.Load("json_web_crypto_test")).Where(x => x.IsJwe).ToList();
            Assert.That(jwe.Count, Is.EqualTo(139 + 34), "JWE のベクタ");
            Assert.That(jwe.Count(x => WycheproofJoseTests.IsSupportedJwe(WycheproofJoseTests.ReadHeader(x.Token))), Is.EqualTo(4),
                "部品が持つ alg・enc（RSA-OAEP ＋ A256GCM、RSA1_5 ＋ A128CBC-HS256）の JWE のベクタ（ほかは回さない）");
        }

        /// <summary>部品を使う側の経路で、JWS を検証する（断ったら false）</summary>
        /// <param name="key">鍵（JWK か、keys を持つ鍵の組）</param>
        /// <param name="token">JWS</param>
        /// <returns>受けたら true</returns>
        public static bool VerifyJws(JObject key, JToken token)
        {
            // compact serialization でなければ、部品は読まない（JSON serialization は扱わない）
            JObject header = WycheproofJoseTests.ReadHeader(token);
            if (header == null)
            {
                return false;
            }

            string alg = (string)header["alg"];
            JObject jwk = key;

            try
            {
                bool hmac = alg == JwtConst.HS256 || alg == JwtConst.HS384 || alg == JwtConst.HS512;

                if (key["keys"] != null)
                {
                    JwkSet set = JwkSet.ParseJwkSet(key.ToString());

                    // RSA・EC は、Framework と同じく kid と alg で選ぶ（曖昧・秘密の値を持つ鍵は選ばない。#884）。
                    // HS* は、受け手が持つ共通鍵の鍵の組から引く。部品にその口は無いので、kid だけで引く（最初に合った鍵）
                    jwk = hmac
                        ? JwkSet.GetJwkObject(set, (string)header["kid"])
                        : JwkSet.GetJwkObject(set, (string)header["kid"], alg);
                }

                JWS jws;
                if (hmac)
                {
                    // HMAC の鍵は、部品を使う側では client_secret から作る（JWK の oct だけを鍵にする）
                    if (jwk == null || (string)jwk["kty"] != "oct")
                    {
                        return false;
                    }

                    jws = alg == JwtConst.HS256 ? new JWS_HS256(jwk.ToString())
                        : alg == JwtConst.HS384 ? (JWS)new JWS_HS384(jwk.ToString())
                        : new JWS_HS512(jwk.ToString());
                }
                else
                {
                    jws = JwsFactory.CreateFromJwk(alg, jwk);
                }

                return jws != null && jws.Verify((string)token);
            }
            catch (Exception)
            {
                return false;
            }
        }

        #endregion

        #region JWE

        /// <summary>部品が持つ JWE の alg・enc か</summary>
        /// <param name="header">ヘッダ</param>
        /// <returns>持つなら true</returns>
        private static bool IsSupportedJwe(JObject header)
        {
            string alg = (string)header?["alg"];
            string enc = (string)header?["enc"];
            return (alg == JwtConst.RSA_OAEP && enc == JwtConst.A256GCM)
                || (alg == JwtConst.RSA1_5 && enc == JwtConst.A128CBC_HS256);
        }

        /// <summary>JWE のベクタ（部品が持つ alg・enc のもの）</summary>
        public static IEnumerable<TestCaseData> JweVectors()
        {
            foreach (Vector v in WycheproofJoseTests.Load("json_web_encryption_test")
                .Concat(WycheproofJoseTests.Load("json_web_crypto_test")).Where(x => x.IsJwe))
            {
                if (WycheproofJoseTests.IsSupportedJwe(WycheproofJoseTests.ReadHeader(v.Token)))
                {
                    yield return new TestCaseData(v).SetName("Jwe_" + v.ToString());
                }
            }
        }

        /// <summary>
        /// JWE のベクタを、ヘッダの alg・enc に当たる部品で復号し、ベクタの result と比べる（valid なら平文も）。
        /// </summary>
        /// <param name="v">ベクタ</param>
        [TestCaseSource(nameof(JweVectors))]
        [Basis("Project Wycheproof testvectors_v1（json_web_encryption_test・json_web_crypto_test。tcId はテストの名前）")]
        public void Jwe_Decrypt(Vector v)
        {
            JObject header = WycheproofJoseTests.ReadHeader(v.Token);
            RSAParameters param = new RsaPrivateKeyConverter().JwkToParam(v.PrivateKey);

            JWE jwe = (string)header["alg"] == JwtConst.RSA_OAEP
                ? (JWE)new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, param)
                : new JWE_Rsa15A128CbcHS256_Param(EnumASymmetricAlgorithm.RsaCng, param);

            bool decrypted;
            byte[] payload = null;
            try
            {
                decrypted = jwe.Decrypt((string)v.Token, out payload);
            }
            catch (Exception)
            {
                decrypted = false;
            }

            Assert.That(decrypted, Is.EqualTo(v.Result == "valid"),
                v.Comment + "（flags：" + string.Join(",", v.Flags) + "）");

            if (decrypted)
            {
                Assert.That(string.Concat(payload.Select(b => b.ToString("x2"))), Is.EqualTo(v.Pt.ToLowerInvariant()));
            }
        }

        /// <summary>
        /// 別の実装が作った JWE（RFC 7520 5.1・5.2 の例）を、秘密鍵の JWK から復号すると、RFC 7520 の平文（図 72）が返る。
        /// </summary>
        /// <remarks>
        /// Wycheproof は、RFC 7520 の図 81（5.1）・図 92（5.2）を、json_web_encryption_test の tcId 128・129 に写している
        /// （JWE の Compact Serialization と平文が、RFC の図と同じことを、写すときに確かめた）。鍵は図 73（5.1）・図 84（5.2）。
        /// </remarks>
        /// <param name="tcId">Wycheproof の tcId</param>
        /// <param name="alg">ヘッダの alg</param>
        /// <param name="enc">ヘッダの enc</param>
        [TestCase(128, "RSA1_5", "A128CBC-HS256", TestName = "Rfc7520_5_1_RSA1_5_A128CBC-HS256")]
        [TestCase(129, "RSA-OAEP", "A256GCM", TestName = "Rfc7520_5_2_RSA-OAEP_A256GCM")]
        [Basis("RFC 7520 5.1（RSA1_5 ＋ A128CBC-HS256。図 81）・5.2（RSA-OAEP ＋ A256GCM。図 92）の JWE の例、5 の平文（図 72）")]
        [Basis("RFC 7516 5.2（復号の手順）")]
        public void Rfc7520_Decrypt(int tcId, string alg, string enc)
        {
            Vector v = WycheproofJoseTests.Load("json_web_encryption_test").Single(x => x.TcId == tcId);
            JObject header = WycheproofJoseTests.ReadHeader(v.Token);
            Assert.That((string)header["alg"], Is.EqualTo(alg));
            Assert.That((string)header["enc"], Is.EqualTo(enc));

            RSAParameters param = new RsaPrivateKeyConverter().JwkToParam(v.PrivateKey);
            JWE jwe = alg == JwtConst.RSA_OAEP
                ? (JWE)new JWE_RsaOaepAesGcm_Param(EnumASymmetricAlgorithm.RsaCng, param)
                : new JWE_Rsa15A128CbcHS256_Param(EnumASymmetricAlgorithm.RsaCng, param);

            byte[] payload;
            Assert.That(jwe.Decrypt((string)v.Token, out payload), Is.True);
            Assert.That(payload, Is.EqualTo(System.Text.Encoding.UTF8.GetBytes(
                "You can trust us to stick with you through thick and thin\u2013to the bitter end. " +
                "And you can trust us to keep any secret of yours\u2013closer than you keep it yourself. " +
                "But you cannot trust us to let you face trouble alone, and go off without a word. We are your friends, Frodo.")));
        }

        #endregion
    }
}
