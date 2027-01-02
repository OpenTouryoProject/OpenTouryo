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
//* クラス名        ：DPoPProofTests
//* クラス日本語名  ：DPoPProof（RFC 9449 の証明）と、DPoP で送る口の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（#634）
//*  2026/10/22  玄人 幸道         htu の比較のテストを UriOperatorTests から移した（比較を DPoPProof の private へ移したため）
//*  2026/10/22  玄人 幸道         引数の境界と、送り直さない応答のテストを足した（カバレッジの拡充）
//*  2026/10/29  玄人 幸道         期待値の根拠（Basis）を付けた（#640）
//*  2026/10/30  玄人 幸道         期待値の根拠（Basis）を広げた（#640）
//*  2026/10/30  玄人 幸道         htu の比較を RFC 9449 4.3 どおりにした（末尾の "/"・パスの大文字小文字は別。#642）
//*  2026/11/05  玄人 幸道         小数の iat を受けることのテストを足した（#647）
//*  2026/11/08  玄人 幸道         クライアント認証ありの版で、空の値を送らないことのテストを足した（#678）
//*  2026/12/02  玄人 幸道         符号化していない非 ASCII・空白を含む htu を、Create は ArgumentException、Verify は false にすることのテストを足した（#728）
//*  2026/12/07  玄人 幸道         jwk の RSA の鍵が 2048 ビットより短い・n が読めない証明を断ることのテストを足した（#749）
//*  2026/12/15  玄人 幸道         短い鍵の JWS を、部品の署名器ではなく ShortRsaKeyJws で作るようにした（署名器が短い鍵を断るようになった。#816）
//*  2026/12/15  玄人 幸道         Create が、MAC の署名器・種類の違う公開鍵・組でない公開鍵を断ることのテストを足した（#807）
//*  2026/12/20  玄人 幸道         Create が、署名器のヘッダを作る間だけ書き換え、元に戻すことのテストを足した（#840。#837 のテストを取り下げ、従来の形に合わせた）
//*  2026/12/31  玄人 幸道         ROCA の弱い RSA 鍵の jwk を断るテスト（Verify_RejectsRocaKey）を追加（#885）
//*  2027/01/02  玄人 幸道         JSON の形・引用符・波括弧で包んだ証明を断るテスト（Verify_FormatConfusion_Rejected）を追加（#873）
//*  2027/01/02  玄人 幸道         クレームが JSON の文法に合わない証明を断るテスト（Verify_ClaimsNotJsonGrammar_Rejected）を追加（#890）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security.Jwt;

namespace TestFramework.Authentication
{
    /// <summary>DPoPProof（RFC 9449 の証明）と、OAuth2AndOIDCClient の DPoP で送る口の単体テスト</summary>
    [TestFixture]
    public class DPoPProofTests
    {
        private const string TokenEndpoint = "https://as.example.com/token";
        private const string UserInfoEndpoint = "https://rs.example.com/userinfo";

        /// <summary>鍵（秘密鍵の JWK と、その署名器・公開鍵）</summary>
        private class Key
        {
            public JObject Private;
            public JObject Public;
            public JWS Signer;
        }

        /// <summary>alg に合う鍵を作る</summary>
        /// <param name="alg">alg</param>
        /// <param name="rsaBits">RSA の鍵のビット数（RSA の alg のときだけ使う）</param>
        private static Key CreateKey(string alg, int rsaBits = 2048)
        {
            JObject priv;

            if (alg.StartsWith("ES", StringComparison.Ordinal))
            {
                using (ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256))
                {
                    priv = JObject.Parse(new EccPrivateKeyConverter().ParamToJwk(ecdsa.ExportParameters(true)));
                }
            }
            else
            {
                using (RSA rsa = RSA.Create(rsaBits))
                {
                    priv = JObject.Parse(new RsaPrivateKeyConverter().ParamToJwk(rsa.ExportParameters(true)));
                }
            }

            return new Key() { Private = priv, Public = JwkOperator.ToPublic(priv), Signer = JwsFactory.CreateFromPrivateJwk(alg, priv) };
        }

        /// <summary>任意のヘッダとペイロードで、証明もどきを作る（検証が断ることを確かめるため）</summary>
        private static string Craft(Key key, string typ, JToken jwk, Dictionary<string, object> payload)
        {
            key.Signer.JWSHeader.typ = typ;
            key.Signer.JWSHeader.jwk = jwk;

            try
            {
                return key.Signer.Create(JsonConvert.SerializeObject(payload));
            }
            finally
            {
                key.Signer.JWSHeader.typ = JwtConst.JWT;
                key.Signer.JWSHeader.jwk = null;
            }
        }

        /// <summary>正しいペイロード</summary>
        private static Dictionary<string, object> Payload(long iat)
        {
            return new Dictionary<string, object>
            {
                { "jti", Guid.NewGuid().ToString("N") }, { "htm", "POST" }, { "htu", TokenEndpoint }, { "iat", iat }
            };
        }

        #region 作る・検証する

        /// <summary>
        /// 署名器のヘッダに typ・cty・jwk・kid・jku が設定されていても、証明は typ が dpop+jwt、jwk が publicJwk になり、
        /// cty・kid・jku は署名器のとおり出る。作り終わると、署名器のヘッダの typ・jwk は元に戻る（#840）。
        /// </summary>
        [Test]
        [Basis("RFC 9449 4.2（証明のヘッダの typ は dpop+jwt、jwk は公開鍵）")]
        [Basis("設計（DPoPProof.Create の remarks：signer の JWSHeader の typ / jwk は、作る間だけ書き換え、元に戻す）")]
        public void Create_RestoresSignerHeader()
        {
            Key key = CreateKey("ES256");
            JObject presetJwk = JwkOperator.ToPublic(CreateKey("ES256").Private);
            JValue presetCty = new JValue("preset");
            key.Signer.JWSHeader.typ = "preset";
            key.Signer.JWSHeader.cty = presetCty;
            key.Signer.JWSHeader.jwk = presetJwk;
            key.Signer.JWSHeader.kid = "k1";
            key.Signer.JWSHeader.jku = "https://client.example.com/jwks";

            JObject h = JwtReader.TryReadHeader(DPoPProof.Create(key.Signer, key.Public, "POST", TokenEndpoint));
            Assert.That((string)h["typ"], Is.EqualTo("dpop+jwt"));
            Assert.That(JToken.DeepEquals(h["jwk"], key.Public), Is.True);
            Assert.That((string)h["cty"], Is.EqualTo("preset"), "cty は署名器のとおり");
            Assert.That((string)h["kid"], Is.EqualTo("k1"), "kid は署名器のとおり");
            Assert.That((string)h["jku"], Is.EqualTo("https://client.example.com/jwks"), "jku は署名器のとおり");

            Assert.That(key.Signer.JWSHeader.typ, Is.EqualTo("preset"));
            Assert.That(key.Signer.JWSHeader.cty, Is.SameAs(presetCty));
            Assert.That(key.Signer.JWSHeader.jwk, Is.SameAs(presetJwk));
        }

        /// <summary>作った証明を検証でき、jkt は公開鍵の RFC 7638 の指紋になる（RS256 / ES256）。</summary>
        [TestCase("RS256")]
        [TestCase("ES256")]
        [TestCase("PS256")]
        [Basis("RFC 9449 4.2（typ は dpop+jwt。jwk は公開鍵で、秘密鍵を含めない。htu はクエリと素片を除く。iat は作成時刻）")]
        [Basis("RFC 9449 6.1（jkt は JWK の SHA-256 の指紋）")]
        public void CreateAndVerify(string alg)
        {
            Key key = CreateKey(alg);
            string proof = DPoPProof.Create(key.Signer, key.Public, "POST", TokenEndpoint + "?q=1#f");

            Assert.That(JwtReader.TryReadTyp(proof), Is.EqualTo("dpop+jwt"));
            Assert.That((string)JwtReader.TryReadPayload(proof)["htu"], Is.EqualTo(TokenEndpoint), "htu はクエリと素片を落とす");
            Assert.That(JwtReader.TryReadPayload(proof)["iat"].Type, Is.EqualTo(JTokenType.Integer), "iat は数値");
            Assert.That(JwtReader.TryReadHeader(proof)["jwk"]["d"], Is.Null, "秘密鍵を出さない");

            string jkt, err;
            JObject payload;
            Assert.That(DPoPProof.Verify(proof, "POST", TokenEndpoint, out jkt, out payload, out err), Is.True, err);
            Assert.That(jkt, Is.EqualTo(JwkOperator.Thumbprint(key.Public)));
            Assert.That(payload["jti"], Is.Not.Null);

            // 署名器のヘッダは元に戻る。
            Assert.That(key.Signer.JWSHeader.typ, Is.EqualTo(JwtConst.JWT));
            Assert.That(key.Signer.JWSHeader.jwk, Is.Null);
        }

        /// <summary>Create：署名器の alg が MAC（HS256・HS384・HS512）なら、証明を作らずに ArgumentException。</summary>
        [Test]
        [Basis("RFC 9449 4.2（alg は非対称の署名のアルゴリズムの識別子で、none・MAC であってはならない）")]
        [Basis("OTR-REQ-RFC9449-4.2-2")]
        [Basis("#807")]
        public void Create_RejectsMacSigner()
        {
            JObject publicJwk = CreateKey("ES256").Public;
            byte[] k = new byte[64];

            foreach (JWS mac in new JWS[] { new JWS_HS256(k), new JWS_HS384(k), new JWS_HS512(k) })
            {
                ArgumentException e = Assert.Throws<ArgumentException>(
                    () => DPoPProof.Create(mac, publicJwk, "POST", TokenEndpoint), mac.JWSHeader.alg);
                Assert.That(e.ParamName, Is.EqualTo("signer"));
            }

            // ヘッダの alg が none・空・扱わない値の署名器も断る（JWSHeader.alg は書き換えられる）。
            foreach (string alg in new string[] { "none", "", null, "EdDSA" })
            {
                Key key = CreateKey("ES256");
                key.Signer.JWSHeader.alg = alg;

                ArgumentException e = Assert.Throws<ArgumentException>(
                    () => DPoPProof.Create(key.Signer, key.Public, "POST", TokenEndpoint), alg ?? "null");
                Assert.That(e.ParamName, Is.EqualTo("signer"));
            }
        }

        /// <summary>
        /// Create：公開鍵の種類が署名器の alg と合わない（RS256 に EC の鍵、ES384 に P-256 の鍵）、
        /// または種類は合っても署名器の鍵と組でない（別の鍵）なら、ArgumentException。署名器のヘッダは元に戻る。
        /// </summary>
        [Test]
        [Basis("RFC 9449 4.2（jwk はクライアントが選んだ公開鍵）・4.3（5：alg は非対称の署名。6：署名は jwk の公開鍵で検証できる）")]
        [Basis("OTR-REQ-RFC9449-4.2-2")]
        [Basis("#807")]
        public void Create_RejectsMismatchedPublicJwk()
        {
            Key rsa = CreateKey("RS256");
            Key ec = CreateKey("ES256");

            JWS es384;
            using (ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP384))
            {
                es384 = JwsFactory.CreateFromPrivateJwk("ES384",
                    JObject.Parse(new EccPrivateKeyConverter(JWS_ECDSA.ES._384).ParamToJwk(ecdsa.ExportParameters(true))));
            }

            Tuple<string, JWS, JObject>[] cases = new Tuple<string, JWS, JObject>[]
            {
                Tuple.Create("RS256 に EC の鍵", rsa.Signer, ec.Public),
                Tuple.Create("ES256 に RSA の鍵", ec.Signer, rsa.Public),
                Tuple.Create("ES384 に P-256 の鍵", es384, ec.Public),
                Tuple.Create("RS256 に別の RSA の鍵", rsa.Signer, CreateKey("RS256").Public),
                Tuple.Create("ES256 に別の P-256 の鍵", ec.Signer, CreateKey("ES256").Public),
            };

            JObject presetJwk = new JObject { ["kty"] = "oct" };

            foreach (Tuple<string, JWS, JObject> c in cases)
            {
                // 断った後も、署名器のヘッダは呼ぶ前の値に戻る（署名した後に断る、組でない 2 つで finally を通る）。
                c.Item2.JWSHeader.typ = "preset";
                c.Item2.JWSHeader.jwk = presetJwk;

                ArgumentException e = Assert.Throws<ArgumentException>(
                    () => DPoPProof.Create(c.Item2, c.Item3, "POST", TokenEndpoint), c.Item1);
                Assert.That(e.ParamName, Is.EqualTo("publicJwk"), c.Item1);
                Assert.That(c.Item2.JWSHeader.typ, Is.EqualTo("preset"), c.Item1 + "：typ は元に戻る");
                Assert.That(c.Item2.JWSHeader.jwk, Is.SameAs(presetJwk), c.Item1 + "：jwk は元に戻る");

                c.Item2.JWSHeader.typ = JwtConst.JWT;
                c.Item2.JWSHeader.jwk = null;
            }

            // 組なら作れる（RS256・ES256 は CreateAndVerify と同じ。PS256・ES384 も）。
            Key ps = CreateKey("PS256");
            JObject es384Public;
            using (ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP384))
            {
                JObject priv = JObject.Parse(new EccPrivateKeyConverter(JWS_ECDSA.ES._384).ParamToJwk(ecdsa.ExportParameters(true)));
                es384 = JwsFactory.CreateFromPrivateJwk("ES384", priv);
                es384Public = JwkOperator.ToPublic(priv);
            }

            Assert.That(DPoPProof.Create(rsa.Signer, rsa.Public, "POST", TokenEndpoint), Is.Not.Null, "RS256");
            Assert.That(DPoPProof.Create(ec.Signer, ec.Public, "POST", TokenEndpoint), Is.Not.Null, "ES256");
            Assert.That(DPoPProof.Create(ps.Signer, ps.Public, "POST", TokenEndpoint), Is.Not.Null, "PS256");
            Assert.That(DPoPProof.Create(es384, es384Public, "POST", TokenEndpoint), Is.Not.Null, "ES384");
        }

        /// <summary>Verify：iat が小数の数値でも受ける（窓の中なら）。</summary>
        [Test]
        [Basis("RFC 9449 4.2（iat は作成時刻。RFC 7519 4.1.6 の iat）・RFC 7519 2（NumericDate は整数でない値も表せる）")]
        [Basis("#647")]
        public void Verify_FractionalIat()
        {
            Key key = CreateKey("ES256");
            double now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

            Dictionary<string, object> fractional = Payload(0);
            fractional["iat"] = now;

            string jkt, err;
            JObject payload;
            Assert.That(DPoPProof.Verify(Craft(key, "dpop+jwt", key.Public, fractional), "POST", TokenEndpoint, out jkt, out payload, out err), Is.True, err);
            Assert.That(payload["iat"].Type, Is.EqualTo(JTokenType.Float), "小数のまま届いている");
        }

        /// <summary>Create：秘密鍵の JWK をヘッダに入れようとすると ArgumentException。htu は絶対 URL。</summary>
        [Test]
        [Basis("RFC 9449 4.2（jwk に秘密鍵を含めない）")]
        public void Create_RejectsBadArguments()
        {
            Key key = CreateKey("ES256");

            Assert.Throws<ArgumentException>(() => DPoPProof.Create(key.Signer, key.Private, "POST", TokenEndpoint));
            Assert.Throws<ArgumentException>(() => DPoPProof.Create(key.Signer, key.Public, "POST", "/token"));
            Assert.Throws<ArgumentException>(() => DPoPProof.Create(key.Signer, key.Public, "POST", "ftp://as.example.com/token"), "http / https でない");
            Assert.Throws<ArgumentNullException>(() => DPoPProof.Create(null, key.Public, "POST", TokenEndpoint));
            Assert.Throws<ArgumentNullException>(() => DPoPProof.Create(key.Signer, key.Public, "", TokenEndpoint));
        }

        /// <summary>Verify は、RFC 9449 4.3 の各項目で断る（例外にしない）。</summary>
        [Test]
        [Basis("RFC 9449 4.3 の 2〜9・11（JWT の形・必須のクレーム・typ・alg・署名・秘密鍵の jwk・htm・htu・iat の窓）")]
        [Basis("RFC 9449 4.2（jti・htm・htu・iat は必須）・RFC 7519 4.1.6（iat は NumericDate）")]
        [Basis("#642")]
        public void Verify_Rejects()
        {
            Key key = CreateKey("ES256");
            Key other = CreateKey("ES256");
            Key rsa = CreateKey("RS256");
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            string jkt, err;
            JObject payload;
            Func<string, string, string, bool> verify = (p, htm, htu) => DPoPProof.Verify(p, htm, htu, out jkt, out payload, out err);

            string ok = DPoPProof.Create(key.Signer, key.Public, "POST", TokenEndpoint);
            Assert.That(verify(ok, "GET", TokenEndpoint), Is.False, "htm");
            Assert.That(verify(ok, "POST", "https://as.example.com/other"), Is.False, "htu");
            Assert.That(verify(ok, "POST", TokenEndpoint + "/"), Is.False, "末尾の / は別（#642）");

            Assert.That(verify(Craft(key, "JWT", key.Public, Payload(now)), "POST", TokenEndpoint), Is.False, "typ");
            Assert.That(verify(Craft(key, "dpop+jwt", null, Payload(now)), "POST", TokenEndpoint), Is.False, "jwk が無い");
            Assert.That(verify(Craft(key, "dpop+jwt", key.Private, Payload(now)), "POST", TokenEndpoint), Is.False, "秘密鍵の jwk");
            Assert.That(verify(Craft(key, "dpop+jwt", other.Public, Payload(now)), "POST", TokenEndpoint), Is.False, "別の鍵の jwk（署名が合わない）");
            Assert.That(verify(Craft(key, "dpop+jwt", rsa.Public, Payload(now)), "POST", TokenEndpoint), Is.False, "alg と鍵の種類が違う");
            Assert.That(verify(Craft(key, "dpop+jwt", key.Public, Payload(now - 600)), "POST", TokenEndpoint), Is.False, "iat が古い");
            Assert.That(verify(Craft(key, "dpop+jwt", key.Public, Payload(now + 600)), "POST", TokenEndpoint), Is.False, "iat が未来");

            Dictionary<string, object> stringIat = Payload(now);
            stringIat["iat"] = now.ToString();
            Assert.That(verify(Craft(key, "dpop+jwt", key.Public, stringIat), "POST", TokenEndpoint), Is.False, "iat が文字列");

            Dictionary<string, object> oldFractionalIat = Payload(now);
            oldFractionalIat["iat"] = now - 600.5;
            Assert.That(verify(Craft(key, "dpop+jwt", key.Public, oldFractionalIat), "POST", TokenEndpoint), Is.False, "iat が古い（小数）");

            Dictionary<string, object> noJti = Payload(now);
            noJti.Remove("jti");
            Assert.That(verify(Craft(key, "dpop+jwt", key.Public, noJti), "POST", TokenEndpoint), Is.False, "jti が無い");

            Assert.That(verify(null, "POST", TokenEndpoint), Is.False, "空");
            Assert.That(verify("a.b.c", "POST", TokenEndpoint), Is.False, "JWS でない");

            // 受ける alg を絞れる。
            Assert.That(DPoPProof.Verify(ok, "POST", TokenEndpoint, DPoPProof.DefaultPastWindow, DPoPProof.DefaultFutureWindow,
                new string[] { "RS256" }, out jkt, out payload, out err), Is.False, "algs に無い");
        }

        /// <summary>
        /// Verify：正しい証明を、JSON の形・引用符・波括弧で包んだものは断る（区切りの数が同じでも）。
        /// 署名を確かめる前にペイロードを区切りで読む（JwtReader）が、署名は同じ文字列で、Compact Serialization の形を確かめて検証するので、
        /// 形を確かめずに読んだペイロードだけで通ることは無い。
        /// </summary>
        [Test]
        [Basis("draft-ietf-oauth-rfc8725bis-10 3.14（読むときに JWT が正しい形であることを確かめる。ほかの文字、特に波括弧と引用符を含むものは JWT でなく、断る）・2.13（形の取り違え）")]
        [Basis("RFC 9449 4.3 の 2（証明は、形の正しい JWT である）")]
        [Basis("OTR-THR-RFC8725BIS-2.13-1")]
        public void Verify_FormatConfusion_Rejected()
        {
            Key key = CreateKey("ES256");
            string ok = DPoPProof.Create(key.Signer, key.Public, "POST", TokenEndpoint);
            string[] p = ok.Split('.');

            string jkt, err;
            JObject payload;
            Assert.That(DPoPProof.Verify(ok, "POST", TokenEndpoint, out jkt, out payload, out err), Is.True, "対照：" + err);

            string[][] confused =
            {
                new[] { "{\"protected\":\"" + p[0] + "\",\"payload\":\"" + p[1] + "\",\"signature\":\"" + p[2] + "\"}", "Flattened JSON Serialization" },
                new[] { "{\"a\":\"" + ok + "\"}", "JSON のオブジェクトの値に入れる（区切りの数は同じ）" },
                new[] { "\"" + ok + "\"", "引用符で包む（区切りの数は同じ）" },
                new[] { "{" + ok + "}", "波括弧で包む（区切りの数は同じ）" },
                new[] { ok + "\"", "後ろに引用符" }
            };

            foreach (string[] c in confused)
            {
                bool result = true;
                Assert.DoesNotThrow(() => result = DPoPProof.Verify(c[0], "POST", TokenEndpoint, out jkt, out payload, out err), c[1]);
                Assert.That(result, Is.False, c[1]);
            }
        }

        /// <summary>
        /// Verify：クレーム（ペイロード）が JSON の文法に合わない証明は、署名が正しくても断る（Newtonsoft.Json が受ける寛容な形でも）。
        /// 正しい JSON なら通る（対照）。ペイロードは署名の前に JwtReader で読むので、JwtReader が JSON の文法で確かめる。
        /// </summary>
        [Test]
        [Basis("RFC 9449 4.3 の 2（証明は、形の正しい JWT である）")]
        [Basis("RFC 7519 7.2 の 10（クレームは、完全に有効な JSON のオブジェクトである）")]
        [Basis("OTR-REQ-RFC7519-7.2-1")]
        public void Verify_ClaimsNotJsonGrammar_Rejected()
        {
            Key key = CreateKey("ES256");
            string claims = JsonConvert.SerializeObject(Payload(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
            string jkt, err;
            JObject payload;

            Func<string, string> sign = body =>
            {
                key.Signer.JWSHeader.typ = JwtConst.DPOP_JWT;
                key.Signer.JWSHeader.jwk = key.Public;
                try
                {
                    return key.Signer.Create(body);
                }
                finally
                {
                    key.Signer.JWSHeader.typ = JwtConst.JWT;
                    key.Signer.JWSHeader.jwk = null;
                }
            };

            Assert.That(DPoPProof.Verify(sign(claims), "POST", TokenEndpoint, out jkt, out payload, out err), Is.True, "対照：" + err);

            string[][] lenient =
            {
                new[] { claims.Replace("\"htm\"", "'htm'"), "一重引用符" },
                new[] { claims.Replace("\"htm\"", "htm"), "引用符の無い名前" },
                new[] { claims.Substring(0, claims.Length - 1) + ",}", "末尾のカンマ" },
                new[] { claims.Substring(0, claims.Length - 1) + "/*c*/}", "コメント" }
            };
            foreach (string[] c in lenient)
            {
                bool result = true;
                string proof = sign(c[0]);
                Assert.DoesNotThrow(() => result = DPoPProof.Verify(proof, "POST", TokenEndpoint, out jkt, out payload, out err), c[1]);
                Assert.That(result, Is.False, c[1]);
            }
        }

        /// <summary>Verify：jwk の RSA の鍵が 2048 ビットより短い証明は、署名が正しくても断る（#749）。</summary>
        [TestCase("RS256")]
        [TestCase("RS512")]
        [TestCase("PS256")]
        [TestCase("PS384")] // PS512 は、1024 ビットの鍵では署名を作れない（PSS の符号化に 130 バイト要る。RFC 8017 9.1.1）

        [Basis("RFC 7518 3.3（RS256・RS384・RS512 は 2048 ビット以上の鍵でなければならない）・3.5（PS256・PS384・PS512 も同じ）")]
        [Basis("#749")]
        public void Verify_RejectsShortRsaKey(string alg)
        {
            // 署名器は短い鍵を断るので、2048 ビットの鍵で作ってから、ヘッダの jwk を短い鍵に替えて署名し直す（#816）
            string proof;
            using (RSA shortRsa = RSA.Create(1024))
            {
                JObject shortJwk = JwkOperator.ToPublic(JObject.Parse(new RsaPrivateKeyConverter().ParamToJwk(shortRsa.ExportParameters(true))));
                Key carrier = CreateKey(alg);
                proof = ShortRsaKeyJws.ReSign(DPoPProof.Create(carrier.Signer, carrier.Public, "POST", TokenEndpoint),
                    shortRsa, alg, h => h[JwtConst.jwk] = shortJwk);
            }

            string jkt, err;
            JObject payload;
            Assert.That(DPoPProof.Verify(proof, "POST", TokenEndpoint, out jkt, out payload, out err), Is.False, "1024 ビット");
            Assert.That(err, Does.Contain("2048 bits or larger"), "署名ではなく、鍵の長さで断っている");
            Assert.That(jkt, Is.Empty);

            // 2048 ビットなら通る（境界の内側）。
            Key okKey = CreateKey(alg, 2048);
            string ok = DPoPProof.Create(okKey.Signer, okKey.Public, "POST", TokenEndpoint);
            Assert.That(DPoPProof.Verify(ok, "POST", TokenEndpoint, out jkt, out payload, out err), Is.True, err);
        }

        /// <summary>
        /// Verify：jwk が ROCA（CVE-2017-15361）の弱い RSA 鍵（2049 ビット。長さは足りる）の証明は、署名を確かめる前に断る（#885）。
        /// 鍵は Project Wycheproof（C2SP/wycheproof。Apache-2.0）の json_web_key_test の jws_rsa_roca_key の公開鍵。
        /// 秘密鍵では署名できない（.NET の RSA が読めない）ので、署名は別の鍵で作る（鍵で断れば、署名は見ない）。
        /// </summary>
        [Test]
        [Basis("CVE-2017-15361（ROCA の鍵は、公開鍵から秘密鍵を求められる）")]
        [Basis("設計：JwsFactory.HasAcceptableKeyLength の remarks（ROCA の弱い RSA 鍵も false）")]
        public void Verify_RejectsRocaKey()
        {
            JObject rocaJwk = new JObject
            {
                ["kty"] = "RSA",
                ["e"] = "AQAB",
                ["n"] = "AanFpofbj7KjD4Lf-N2hVMKR7yewSyXhhbirIMTGpfYEhZ_lnt5UoK98DnKIgArXGTu3MaW_HhFw16HGaTDUHqPrId7fe4r11CqRw09yBFuW79V8sYIwHdzCaWflUI6auImYbVfoN9_nD5n8N8SY9DwXw7mwZM9wREPXoDPgOoIWl6q_MPsp7n0zs3Z5ZaiQWOOzl1S9OhwAfSiiOwz6efnXEaxuTEtPd7BjSx7NaFka8Dx9U7YqXy2RFj1O9PjyaDGuRh7YXsX3iMUSP_wSyHQg_c_qHRtKUsNSGCT7OZg0hzm2KphtjnayKJvC64vAbROBR4Ubg6Bxg9IQVZ-QYyE"
            };

            string proof;
            using (RSA other = RSA.Create(2048))
            {
                Key carrier = CreateKey("RS256");
                proof = ShortRsaKeyJws.ReSign(DPoPProof.Create(carrier.Signer, carrier.Public, "POST", TokenEndpoint),
                    other, "RS256", h => h[JwtConst.jwk] = rocaJwk);
            }

            string jkt, err;
            JObject payload;
            Assert.That(DPoPProof.Verify(proof, "POST", TokenEndpoint, out jkt, out payload, out err), Is.False);
            Assert.That(err, Does.Contain("ROCA"), "署名ではなく、鍵で断っている");
            Assert.That(jkt, Is.Empty);
        }

        /// <summary>Verify：jwk の RSA の鍵の n が無い・BASE64URL でない証明は、例外にせず断る（#749）。</summary>
        [Test]
        [Basis("設計：JwsFactory.HasAcceptableKeyLength の remarks（RSA で n が読めなければ false）・DPoPProof.Verify の remarks（外から来る値なので、例外にせず false）")]
        [Basis("#749")]
        public void Verify_RejectsUnreadableRsaModulus()
        {
            Key key = CreateKey("RS256");
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            JObject noN = (JObject)key.Public.DeepClone();
            noN.Remove("n");
            JObject badN = (JObject)key.Public.DeepClone();
            badN["n"] = "!";

            string jkt, err;
            JObject payload;
            Assert.That(DPoPProof.Verify(Craft(key, "dpop+jwt", noN, Payload(now)), "POST", TokenEndpoint, out jkt, out payload, out err), Is.False, "n が無い");
            Assert.That(DPoPProof.Verify(Craft(key, "dpop+jwt", badN, Payload(now)), "POST", TokenEndpoint, out jkt, out payload, out err), Is.False, "n が BASE64URL でない");
        }

        /// <summary>
        /// 引数の境界：Create は publicJwk が null なら ArgumentNullException、CreateAth は空なら空文字。
        /// VerifyForResource は、証明そのものが通らなければ false（鍵や ath を見る前に断る）。
        /// </summary>
        [Test]
        public void Arguments()
        {
            Key key = CreateKey("ES256");

            Assert.Throws<ArgumentNullException>(() => DPoPProof.Create(key.Signer, null, "POST", TokenEndpoint));
            Assert.That(DPoPProof.CreateAth(""), Is.Empty);
            Assert.That(DPoPProof.CreateAth(null), Is.Empty);

            string proof = DPoPProof.Create(key.Signer, key.Public, "POST", TokenEndpoint, "at01", null);
            JObject payload;
            string err;
            Assert.That(DPoPProof.VerifyForResource(proof, "GET", TokenEndpoint, "at01", JwkOperator.Thumbprint(key.Public),
                out payload, out err), Is.False, "htm が違う");
            Assert.That(err, Does.Contain("htm"));
            Assert.That(DPoPProof.VerifyForResource(proof, "POST", TokenEndpoint, "at01", "",
                out payload, out err), Is.False, "cnf.jkt が空");
        }

        /// <summary>
        /// htu の比較（RFC 9449 4.3）：クエリ・素片を除き、RFC 3986 の正規化の後に完全一致で比べる。
        /// スキーム・ホストの大文字小文字、既定のポート、空のパス、ドット セグメント、%エンコードの書き方の違いは同じとみなす。
        /// 比較は private なので、Verify を通して確かめる（証明の htu と、期待する URL の両方を変える）。
        /// </summary>
        [TestCase("https://as.example.com/token", "https://as.example.com/token")]
        [TestCase("https://as.example.com/token?x=1#f", "https://as.example.com/token")]
        [TestCase("HTTPS://AS.example.com/token", "https://as.example.com/token")]
        [TestCase("https://as.example.com:443/token", "https://as.example.com/token")]
        [TestCase("https://as.example.com/token", "https://as.example.com/token?x=1")]
        [TestCase("https://as.example.com", "https://as.example.com/")]
        [TestCase("https://as.example.com/a/./b/../token", "https://as.example.com/a/token")]
        [TestCase("https://as.example.com/%7Etoken", "https://as.example.com/~token")]
        [TestCase("https://as.example.com/a%2fb", "https://as.example.com/a%2Fb")]
        [Basis("RFC 9449 4.3 の 9（htu は要求の URI と一致する。クエリと素片は無視する）と、その後の段落（比べる前に RFC 3986 の正規化をする）")]
        [Basis("RFC 3986 6.2.2.1（スキーム・ホスト・%エンコードの 16 進の大文字小文字）・6.2.2.2（予約外文字の %エンコード）・6.2.2.3（ドット セグメント）・6.2.3（既定のポート・空のパスは \"/\"）")]
        [Basis("#642")]
        public void Verify_Htu_Same(string proofHtu, string expectedHtu)
        {
            Assert.That(VerifyHtu(proofHtu, expectedHtu), Is.True);
        }

        /// <summary>
        /// htu の比較：パス・ホスト・ポート・スキームが違えば別。相対 URL・空は断る。
        /// **末尾の "/" と、パスの大文字小文字も別**（#642）。予約文字の %エンコードは、戻した文字と別。
        /// </summary>
        [TestCase("https://as.example.com/token/", "https://as.example.com/token")]
        [TestCase("https://as.example.com/token", "https://as.example.com/token/")]
        [TestCase("https://as.example.com/Token", "https://as.example.com/token")]
        [TestCase("https://as.example.com/a%2Fb", "https://as.example.com/a/b")]
        [TestCase("https://as.example.com/token2", "https://as.example.com/token")]
        [TestCase("https://evil.example.com/token", "https://as.example.com/token")]
        [TestCase("https://as.example.com:8443/token", "https://as.example.com/token")]
        [TestCase("http://as.example.com/token", "https://as.example.com/token")]
        [TestCase("/token", "https://as.example.com/token")]
        [TestCase("", "https://as.example.com/token")]
        [TestCase("https://as.example.com/token", "/token")]
        [TestCase("https://as.example.com/token", null)]
        [Basis("RFC 9449 4.3 の 9（htu は要求の URI と一致する）")]
        [Basis("RFC 3986 6.2.2.1（スキーム・ホスト以外は大文字小文字を区別する）・2.2（予約文字と、その %エンコードは別）")]
        [Basis("#642")]
        public void Verify_Htu_Different(string proofHtu, string expectedHtu)
        {
            Assert.That(VerifyHtu(proofHtu, expectedHtu), Is.False);
        }

        /// <summary>
        /// htu の読み方（#728）：符号化していない非 ASCII・空白を含む htu は、Create では ArgumentException、Verify では（どちら側でも）false。
        /// 符号化した値なら、作れて、比べられる。2026/12/02 まで、符号化していない値も受けていた。
        /// </summary>
        [Test]
        [Basis("RFC 3986 2（URI は ASCII の限られた文字。空白・非 ASCII は符号化する）")]
        [Basis("設計：DPoPProof.Create・IsSameHtu の remarks（符号化していない空白・非 ASCII などを含む htu は断る）・UriOperator.GetUrlWithoutQueryAndFragment の remarks（捨てるクエリ・素片の中では断らない）")]
        [Basis("RFC 9449 4.2（htu はクエリと素片を除く）")]
        [Basis("#728")]
        public void Htu_UnencodedCharacters()
        {
            Key key = CreateKey("ES256");
            const string encoded = "https://as.example.com/%E6%97%A5%E6%9C%AC";

            Assert.Throws<ArgumentException>(() => DPoPProof.Create(key.Signer, key.Public, "POST", "https://as.example.com/日本"), "非 ASCII");
            Assert.Throws<ArgumentException>(() => DPoPProof.Create(key.Signer, key.Public, "POST", "https://as.example.com/a b"), "空白");
            Assert.That(DPoPProof.Create(key.Signer, key.Public, "POST", encoded), Is.Not.Empty, "符号化した値");

            Assert.That(VerifyHtu(encoded, encoded), Is.True, "符号化した値どうし");
            Assert.That(VerifyHtu("https://as.example.com/日本", encoded), Is.False, "証明の側が符号化していない");
            Assert.That(VerifyHtu(encoded, "https://as.example.com/日本"), Is.False, "要求の側が符号化していない");

            // 捨てるクエリ・素片の中の文字では断らない（htu はクエリと素片を除く。RFC 9449 4.2）
            Assert.That(DPoPProof.Create(key.Signer, key.Public, "POST", "https://as.example.com/token?x=a|b&y=日本"), Is.Not.Empty, "クエリだけに符号化していない文字");
            Assert.That(VerifyHtu("https://as.example.com/token", "https://as.example.com/token?x=a|b#日本"), Is.True, "要求の URL のクエリ・素片だけに符号化していない文字");
        }

        /// <summary>証明の htu を差し替えて作り、期待する URL で検証する</summary>
        private static bool VerifyHtu(string proofHtu, string expectedHtu)
        {
            Key key = CreateKey("ES256");
            Dictionary<string, object> p = Payload(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            p["htu"] = proofHtu;

            string jkt, err;
            JObject payload;
            return DPoPProof.Verify(Craft(key, JwtConst.DPOP_JWT, key.Public, p), "POST", expectedHtu, out jkt, out payload, out err);
        }

        /// <summary>
        /// VerifyForResource：ath が access_token の指紋と一致し、鍵が cnf.jkt と同じこと。
        /// ath は RFC 9449 7.1 の例と一致する。
        /// </summary>
        [Test]
        [Basis("RFC 9449 7.1（ath と鍵の紐付け。ath の値は Figure 14 の例）")]
        public void VerifyForResource()
        {
            const string token = "Kz~8mXK1EalYznwH-LC-1fBAo.4Ljp~zsPE_NeO.gxU";
            Assert.That(DPoPProof.CreateAth(token), Is.EqualTo("fUHyO2r2Z3DZ53EsNrWBb0xWXoaNy59IiKCAqksmQEo"));

            Key key = CreateKey("ES256");
            string jkt = JwkOperator.Thumbprint(key.Public);
            string proof = DPoPProof.Create(key.Signer, key.Public, "GET", UserInfoEndpoint, token, null);

            JObject payload;
            string err;
            Assert.That(DPoPProof.VerifyForResource(proof, "GET", UserInfoEndpoint, token, jkt, out payload, out err), Is.True, err);
            Assert.That(DPoPProof.VerifyForResource(proof, "GET", UserInfoEndpoint, token + "x", jkt, out payload, out err), Is.False, "別のトークン");
            Assert.That(DPoPProof.VerifyForResource(proof, "GET", UserInfoEndpoint, token, "other", out payload, out err), Is.False, "別の鍵");
            Assert.That(DPoPProof.VerifyForResource(null, "GET", UserInfoEndpoint, token, jkt, out payload, out err), Is.False, "証明が無い");

            string noAth = DPoPProof.Create(key.Signer, key.Public, "GET", UserInfoEndpoint);
            Assert.That(DPoPProof.VerifyForResource(noAth, "GET", UserInfoEndpoint, token, jkt, out payload, out err), Is.False, "ath が無い");
        }

        /// <summary>CreateProofId：jkt と jti の組で決まり、区切りがあるので境目の違う組は別の値になる。</summary>
        [Test]
        [Basis("設計：DPoPProof.CreateProofId の remarks（jkt と jti の組にする。区切りに \".\" を入れる）")]
        public void CreateProofId()
        {
            Assert.That(DPoPProof.CreateProofId("ab", "c"), Is.Not.EqualTo(DPoPProof.CreateProofId("a", "bc")));
            Assert.That(DPoPProof.CreateProofId("ab", "c"), Is.EqualTo(DPoPProof.CreateProofId("ab", "c")));
            Assert.That(DPoPProof.CreateProofId("", "c"), Is.Empty);
        }

        #endregion

        #region 送る（OAuth2AndOIDCClient）

        /// <summary>
        /// UserInfo：Authorization: DPoP と、ath を入れた証明を添える。
        /// use_dpop_nonce で断られたら、受け取った nonce を入れて 1 回だけ送り直す。
        /// </summary>
        [Test]
        [Basis("RFC 9449 9（リソース サーバは 401 と WWW-Authenticate: DPoP の use_dpop_nonce、DPoP-Nonce で nonce を求める）")]
        [Basis("RFC 9449 7.1（Authorization ヘッダは DPoP の方式。証明に ath を入れる）")]
        [Basis("設計：OAuth2AndOIDCClient.SendWithDPoPAsync の remarks（use_dpop_nonce で断られたら、1 回だけ送り直す）")]
        public void SendWithDPoP_NonceRetry()
        {
            Key key = CreateKey("ES256");
            const string token = "at01";

            using (StubHttp http = new StubHttp((req, body) =>
            {
                string proof = req.Headers.GetValues("DPoP").First();
                string nonce = (string)JwtReader.TryReadPayload(proof)["nonce"];

                if (nonce != "n1")
                {
                    HttpResponseMessage challenge = StubHttp.Json(HttpStatusCode.Unauthorized, "");
                    challenge.Headers.Add("WWW-Authenticate", "DPoP error=\"use_dpop_nonce\"");
                    challenge.Headers.Add("DPoP-Nonce", "n1");
                    return challenge;
                }

                return StubHttp.Json(HttpStatusCode.OK, "{\"sub\":\"user01\"}");
            }))
            {
                string json = OAuth2AndOIDCClient.GetUserInfoAsync(new Uri(UserInfoEndpoint), token, key.Signer, key.Public).Result;

                Assert.That(json, Does.Contain("user01"));
                Assert.That(http.Requests.Count, Is.EqualTo(2), "1 回だけ送り直す");

                HttpRequestMessage last = http.Requests[1].Item1;
                Assert.That(last.Headers.Authorization.Scheme, Is.EqualTo("DPoP"));
                Assert.That(last.Headers.Authorization.Parameter, Is.EqualTo(token));

                JObject payload;
                string err;
                Assert.That(DPoPProof.VerifyForResource(last.Headers.GetValues("DPoP").First(), "GET", UserInfoEndpoint,
                    token, JwkOperator.Thumbprint(key.Public), out payload, out err), Is.True, err);
            }
        }

        /// <summary>Token：本文の use_dpop_nonce（400）でも送り直す。nonce を覚えて、次の要求に最初から入れる。</summary>
        [Test]
        [Basis("RFC 9449 8（認可サーバは 400 の use_dpop_nonce と DPoP-Nonce で nonce を求める）")]
        [Basis("設計：OAuth2AndOIDCClient.SendWithDPoPAsync の remarks（DPoP-Nonce をオリジンごとに覚え、次の要求に入れる）")]
        public void TokenRequestWithDPoP_RemembersNonce()
        {
            Key key = CreateKey("RS256");
            Dictionary<string, string> body = new Dictionary<string, string>
            {
                { "grant_type", "refresh_token" }, { "refresh_token", "rt" }, { "client_id", "spa01" }
            };

            using (StubHttp http = new StubHttp((req, b) =>
            {
                string nonce = (string)JwtReader.TryReadPayload(req.Headers.GetValues("DPoP").First())["nonce"];

                if (nonce != "n2")
                {
                    HttpResponseMessage err = StubHttp.Json(HttpStatusCode.BadRequest, "{\"error\":\"use_dpop_nonce\"}");
                    err.Headers.Add("DPoP-Nonce", "n2");
                    return err;
                }

                return StubHttp.Json(HttpStatusCode.OK, "{\"token_type\":\"DPoP\"}");
            }))
            {
                Uri uri = new Uri("https://as-nonce.example.com/token");
                Assert.That(OAuth2AndOIDCClient.TokenRequestWithDPoPAsync(uri, body, key.Signer, key.Public).Result, Does.Contain("DPoP"));
                Assert.That(http.Requests.Count, Is.EqualTo(2));
                Assert.That(http.Requests[0].Item2, Does.Contain("client_id=spa01"));
                Assert.That(body.Count, Is.EqualTo(3), "引数の Dictionary は変えない");

                OAuth2AndOIDCClient.TokenRequestWithDPoPAsync(uri, body, key.Signer, key.Public).Wait();
                Assert.That(http.Requests.Count, Is.EqualTo(3), "覚えた nonce で、1 回で通る");
            }
        }

        /// <summary>Token（クライアント認証あり）：client_secret_basic なら Authorization: Basic、DPoP ヘッダも付く。</summary>
        [Test]
        [Basis("RFC 9449 5（Token 要求に DPoP ヘッダを付ける）")]
        [Basis("RFC 6749 2.3.1（client_secret_basic は HTTP Basic）")]
        public void TokenRequestWithDPoP_ClientAuthentication()
        {
            Key key = CreateKey("ES256");

            using (StubHttp http = new StubHttp((req, b) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                OAuth2AndOIDCClient.TokenRequestWithDPoPAsync(new Uri(TokenEndpoint),
                    new Dictionary<string, string> { { "grant_type", "client_credentials" } },
                    "client01", "secret01", null, OAuth2AndOIDCEnum.AuthMethods.client_secret_basic,
                    key.Signer, key.Public).Wait();

                HttpRequestMessage req = http.Requests[0].Item1;
                Assert.That(req.Headers.Authorization.Scheme, Is.EqualTo("Basic"));
                Assert.That(req.Headers.Contains("DPoP"), Is.True);
            }
        }

        /// <summary>
        /// Token（クライアント認証あり）：空では認証として成り立たない値（private_key_jwt の client_assertion・tls_client_auth の client_id）が
        /// 空なら ArgumentNullException で、送らない（#678）。client_secret が空でも、Basic は送る。
        /// </summary>
        [Test]
        [Basis("設計：OAuth2AndOIDCClient.SetClientAuthentication の remarks（空では認証として成り立たない値は ArgumentNullException。client_secret は検査しない）")]
        [Basis("#678")]
        public void TokenRequestWithDPoP_MissingCredential()
        {
            Key key = CreateKey("ES256");
            Dictionary<string, string> body = new Dictionary<string, string> { { "grant_type", "client_credentials" } };

            using (StubHttp http = new StubHttp((req, b) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                AggregateException ex = Assert.Throws<AggregateException>(() => OAuth2AndOIDCClient.TokenRequestWithDPoPAsync(
                    new Uri(TokenEndpoint), body, "client01", null, null, OAuth2AndOIDCEnum.AuthMethods.private_key_jwt,
                    key.Signer, key.Public).Wait());
                Assert.That(ex.InnerException, Is.TypeOf<ArgumentNullException>());
                Assert.That(((ArgumentNullException)ex.InnerException).ParamName, Is.EqualTo("client_assertion"));

                ex = Assert.Throws<AggregateException>(() => OAuth2AndOIDCClient.TokenRequestWithDPoPAsync(
                    new Uri(TokenEndpoint), body, "", null, null, OAuth2AndOIDCEnum.AuthMethods.tls_client_auth,
                    key.Signer, key.Public).Wait());
                Assert.That(((ArgumentNullException)ex.InnerException).ParamName, Is.EqualTo("client_id"));

                Assert.That(http.Requests, Is.Empty, "送らない");

                OAuth2AndOIDCClient.TokenRequestWithDPoPAsync(
                    new Uri(TokenEndpoint), body, "client01", "", null, OAuth2AndOIDCEnum.AuthMethods.client_secret_basic,
                    key.Signer, key.Public).Wait();
                Assert.That(http.Requests.Count, Is.EqualTo(1), "client_secret が空でも送る");
            }
        }


        /// <summary>
        /// 送り直さない応答：use_dpop_nonce 以外の 401・JSON でない 400・成功（nonce 付き）は、1 回で終える。
        /// 同じ nonce で再び断られたら、それ以上は送り直さない（1 回だけ）。
        /// </summary>
        [TestCase(HttpStatusCode.Unauthorized, "", "DPoP error=\"invalid_token\"", 1, TestName = "SendWithDPoP_NoRetry(401 invalid_token)")]
        [TestCase(HttpStatusCode.BadRequest, "not json", null, 1, TestName = "SendWithDPoP_NoRetry(400 not json)")]
        [TestCase(HttpStatusCode.BadRequest, "{\"error\":\"invalid_grant\"}", null, 1, TestName = "SendWithDPoP_NoRetry(400 invalid_grant)")]
        [TestCase(HttpStatusCode.OK, "{}", null, 1, TestName = "SendWithDPoP_NoRetry(200 with nonce)")]
        [TestCase(HttpStatusCode.BadRequest, "{\"error\":\"use_dpop_nonce\"}", null, 2, TestName = "SendWithDPoP_NoRetry(same nonce twice)")]
        [Basis("設計：OAuth2AndOIDCClient.SendWithDPoPAsync の remarks（送り直すのは use_dpop_nonce で断られたときだけ。1 回だけ）")]
        public void SendWithDPoP_NoRetry(HttpStatusCode status, string body, string wwwAuthenticate, int expectedRequests)
        {
            Key key = CreateKey("ES256");

            // nonce の記憶はオリジンごとで、プロセス全体に効くので、テストごとにホストを変える。
            string url = "https://" + Guid.NewGuid().ToString("N") + ".example.com/token";

            using (StubHttp http = new StubHttp((req, b) =>
            {
                HttpResponseMessage res = StubHttp.Json(status, body);
                res.Headers.Add("DPoP-Nonce", "fixed");

                if (wwwAuthenticate != null)
                {
                    res.Headers.Add("WWW-Authenticate", wwwAuthenticate);
                }

                return res;
            }))
            {
                HttpResponseMessage res = OAuth2AndOIDCClient.SendWithDPoPAsync(
                    () => new HttpRequestMessage(HttpMethod.Post, url), key.Signer, key.Public, null).Result;

                Assert.That(res.StatusCode, Is.EqualTo(status), "最後の応答をそのまま返す");
                Assert.That(http.Requests.Count, Is.EqualTo(expectedRequests));
                Assert.That(http.Requests[0].Item1.Headers.Authorization, Is.Null, "accessToken が無ければ Authorization を付けない");
            }
        }

        /// <summary>SendWithDPoPAsync：要求を作る処理が null なら ArgumentNullException。</summary>
        [Test]
        public void SendWithDPoP_NullRequest()
        {
            Key key = CreateKey("ES256");

            AggregateException ex = Assert.Throws<AggregateException>(() =>
                OAuth2AndOIDCClient.SendWithDPoPAsync(null, key.Signer, key.Public, null).Wait());
            Assert.That(ex.InnerException, Is.InstanceOf<ArgumentNullException>());
        }
        #endregion
    }
}
