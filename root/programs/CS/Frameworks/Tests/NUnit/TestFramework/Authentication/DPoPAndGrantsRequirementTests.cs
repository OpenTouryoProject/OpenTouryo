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
//* クラス名        ：DPoPAndGrantsRequirementTests
//* クラス日本語名  ：DPoP・CIBA・デバイス グラントの要求の一覧（ANALYSIS.requirement.md）の隙間を埋める単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/14  玄人 幸道         新規作成（#756）
//*  2026/12/17  玄人 幸道         チャレンジを認証パラメタとして読むことのテストを追加した（#808）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Str;

namespace TestFramework.Authentication
{
    /// <summary>DPoP・CIBA・デバイス グラントの要求の一覧（ANALYSIS.requirement.md）の隙間を埋める単体テスト</summary>
    /// <remarks>
    /// **要求の一覧（Framework/Authentication/ANALYSIS.requirement.md の 4 節）で「無い」だった行**を、ここで測る（#756）。
    /// 根拠（[Basis]）には、仕様の節と、一覧の行の ID（OTR-REQ-…）を並べる。
    /// 既に測っている行は、それぞれのテスト（DPoPProofTests・OAuth2AndOIDCClientRequestsTests・RequestObjectTests など）が受け持つ。
    /// HTTP は StubHttp で差し替える（ネットワークに出ない）。
    /// </remarks>
    [TestFixture]
    public class DPoPAndGrantsRequirementTests
    {
        private const string TokenEndpoint = "https://as.example.com/token";

        /// <summary>ES256 の鍵（署名器と公開鍵）を作る</summary>
        private static void CreateKey(out JWS signer, out JObject publicJwk)
        {
            JObject priv;

            using (ECDsa ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                priv = JObject.Parse(new EccPrivateKeyConverter().ParamToJwk(ecdsa.ExportParameters(true)));
            }

            publicJwk = JwkOperator.ToPublic(priv);
            signer = JwsFactory.CreateFromPrivateJwk("ES256", priv);
        }

        /// <summary>ヘッダとペイロードを base64url で並べ、署名の部分を付ける（署名が null なら空）</summary>
        private static string Compact(JObject header, JObject payload, Func<byte[], byte[]> sign)
        {
            string input = CustomEncode.ToBase64UrlString(Encoding.UTF8.GetBytes(header.ToString(Formatting.None)))
                + "." + CustomEncode.ToBase64UrlString(Encoding.UTF8.GetBytes(payload.ToString(Formatting.None)));

            byte[] signature = sign(Encoding.ASCII.GetBytes(input));
            return input + "." + ((signature == null) ? "" : CustomEncode.ToBase64UrlString(signature));
        }

        /// <summary>要求を 1 件送り、受けた要求を返す</summary>
        private static HttpRequestMessage Send(Action send)
        {
            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                send();
                Assert.That(http.Requests.Count, Is.EqualTo(1));
                return http.Requests[0].Item1;
            }
        }

        #region DPoP（RFC 9449）

        /// <summary>作る証明の jti は、証明ごとに違い、UUID v4（122 ビットの乱数。32 桁の 16 進）である。</summary>
        [Test]
        [Basis("RFC 9449 4.2（jti は、同じ文脈のほかの証明と同じ値になる確率が無視できる値。96 ビット以上の擬似乱数か、RFC 4122 の UUID v4）")]
        [Basis("RFC 4122 4.4・4.1.3（UUID v4 は、version の 4 ビットが 0100。clock_seq_hi_and_reserved の上の 2 ビットが 1・0）")]
        [Basis("OTR-REQ-RFC9449-4.2-3")]
        public void DPoP_JtiIsUnique()
        {
            JWS signer;
            JObject publicJwk;
            DPoPAndGrantsRequirementTests.CreateKey(out signer, out publicJwk);

            HashSet<string> jtis = new HashSet<string>();

            for (int i = 0; i < 100; i++)
            {
                string jti = (string)JwtReader.TryReadPayload(DPoPProof.Create(signer, publicJwk, "POST", TokenEndpoint))["jti"];

                Assert.That(Regex.IsMatch(jti, "^[0-9a-f]{12}4[0-9a-f]{3}[89ab][0-9a-f]{15}$"), Is.True, jti);
                Assert.That(jtis.Add(jti), Is.True, "重ならない");
            }
        }

        /// <summary>
        /// Verify は、alg が none の証明と、共通鍵（HS256）で署名した証明を断る（ヘッダの jwk に公開鍵が在っても）。
        /// 同じヘッダ（alg 以外）とペイロードを ES256 で署名すれば通るので、断った理由は alg である。
        /// </summary>
        [Test]
        [Basis("RFC 9449 4.3 の 5（alg は登録された非対称の署名のアルゴリズムで、none でない）")]
        [Basis("RFC 9449 11.6（非対称の安全な署名のアルゴリズムだけを使えるようにする。none を許してはならない）")]
        [Basis("OTR-REQ-RFC9449-4.3-5")]
        public void DPoP_Verify_RejectsNoneAndMac()
        {
            JWS signer;
            JObject publicJwk;
            DPoPAndGrantsRequirementTests.CreateKey(out signer, out publicJwk);

            JObject payload = new JObject
            {
                { "jti", Guid.NewGuid().ToString("N") }, { "htm", "POST" }, { "htu", TokenEndpoint },
                { "iat", DateTimeOffset.UtcNow.ToUnixTimeSeconds() }
            };

            string none = DPoPAndGrantsRequirementTests.Compact(
                new JObject { { "typ", "dpop+jwt" }, { "alg", "none" }, { "jwk", publicJwk } }, payload, b => null);

            byte[] key = new byte[32];
            string mac = DPoPAndGrantsRequirementTests.Compact(
                new JObject { { "typ", "dpop+jwt" }, { "alg", "HS256" }, { "jwk", publicJwk } }, payload,
                b => { using (HMACSHA256 hmac = new HMACSHA256(key)) { return hmac.ComputeHash(b); } });

            signer.JWSHeader.typ = "dpop+jwt";
            signer.JWSHeader.jwk = publicJwk;
            string es256 = signer.Create(payload.ToString(Formatting.None));

            string jkt, err;
            JObject p;
            Assert.That(DPoPProof.Verify(none, "POST", TokenEndpoint, out jkt, out p, out err), Is.False, "none");
            Assert.That(DPoPProof.Verify(mac, "POST", TokenEndpoint, out jkt, out p, out err), Is.False, "HS256");
            Assert.That(DPoPProof.Verify(es256, "POST", TokenEndpoint, out jkt, out p, out err), Is.True, err);
        }

        /// <summary>
        /// 証明の jwk の指紋（Verify が返す jkt。JwkOperator.Thumbprint）は、RFC 9449 の例の公開鍵（Figure 4）で、
        /// 例の cnf.jkt（Figure 9）と一致する。
        /// </summary>
        [Test]
        [Basis("RFC 9449 6.1（jkt は、DPoP の公開鍵の RFC 7638 の JWK SHA-256 Thumbprint を base64url にした値。Figure 9 の値は Section 5 の例の公開鍵の指紋）")]
        [Basis("OTR-REQ-RFC9449-6.1-1")]
        public void DPoP_Jkt_Rfc9449Example()
        {
            JObject figure4 = JObject.Parse(
                "{\"kty\":\"EC\",\"x\":\"l8tFrhx-34tV3hRICRDY9zCkDlpBhF42UQUfWVAWBFs\","
                + "\"y\":\"9VE4jf_Ok_o64zbTTlcuNJajHmt6v9TDVrU0CdvGRDA\",\"crv\":\"P-256\"}");

            Assert.That(JwkOperator.Thumbprint(figure4), Is.EqualTo("0ZcOCORZNYy-DWpqq30jZyJGHTN0d2HglBV3uiguA4I"));
        }

        /// <summary>
        /// 成功（200）の応答に付いた DPoP-Nonce は、送り直さずに覚え、次のトークン要求の証明に入れる。
        /// </summary>
        [Test]
        [Basis("RFC 9449 8.2（200 の応答の DPoP-Nonce で新しい nonce を渡されたら、クライアントは次のトークン要求から、その値を使わなければならない）")]
        [Basis("OTR-REQ-RFC9449-8.2-1")]
        public void DPoP_NonceFromSuccessResponse()
        {
            JWS signer;
            JObject publicJwk;
            DPoPAndGrantsRequirementTests.CreateKey(out signer, out publicJwk);

            Dictionary<string, string> body = new Dictionary<string, string>
            {
                { "grant_type", "refresh_token" }, { "refresh_token", "rt" }, { "client_id", "spa01" }
            };

            using (StubHttp http = new StubHttp((req, b) =>
            {
                HttpResponseMessage ok = StubHttp.Json(HttpStatusCode.OK, "{\"token_type\":\"DPoP\"}");
                ok.Headers.Add("DPoP-Nonce", "n-ok-1");
                return ok;
            }))
            {
                Uri uri = new Uri("https://as-nonce-ok.example.com/token");

                OAuth2AndOIDCClient.TokenRequestWithDPoPAsync(uri, body, signer, publicJwk).Wait();
                Assert.That(http.Requests.Count, Is.EqualTo(1), "成功の応答では送り直さない");
                Assert.That(JwtReader.TryReadPayload(http.Requests[0].Item1.Headers.GetValues("DPoP").First())["nonce"], Is.Null);

                OAuth2AndOIDCClient.TokenRequestWithDPoPAsync(uri, body, signer, publicJwk).Wait();
                Assert.That(http.Requests.Count, Is.EqualTo(2));
                Assert.That((string)JwtReader.TryReadPayload(http.Requests[1].Item1.Headers.GetValues("DPoP").First())["nonce"],
                    Is.EqualTo("n-ok-1"), "次の要求に入れる");
            }
        }

        /// <summary>
        /// リソースの 401 のチャレンジに、ほかの認証パラメタ（realm・algs・知らないもの）が並んでいても、error の use_dpop_nonce を読み、
        /// 受け取った nonce を入れて 1 回だけ送り直す。
        /// </summary>
        /// <remarks>
        /// 知らないパラメタを無視すること（RFC 9449 7.1 の MUST）は、DPoP_Challenge_AuthParams で測る（#808）。
        /// </remarks>
        [Test]
        [Basis("RFC 9449 7.1（チャレンジには realm・algs などの認証パラメタが並ぶ。error に use_dpop_nonce を使える）")]
        [Basis("RFC 9449 9（リソース サーバは 401 と WWW-Authenticate: DPoP の use_dpop_nonce、DPoP-Nonce で nonce を求める）")]
        public void DPoP_Challenge_WithOtherParameters()
        {
            JWS signer;
            JObject publicJwk;
            DPoPAndGrantsRequirementTests.CreateKey(out signer, out publicJwk);

            using (StubHttp http = new StubHttp((req, b) =>
            {
                string nonce = (string)JwtReader.TryReadPayload(req.Headers.GetValues("DPoP").First())["nonce"];

                if (nonce != "n-rs-1")
                {
                    HttpResponseMessage challenge = StubHttp.Json(HttpStatusCode.Unauthorized, "");
                    challenge.Headers.Add("WWW-Authenticate",
                        "DPoP realm=\"api\", unknown_param=\"x\", error=\"use_dpop_nonce\", algs=\"ES256 PS256\"");
                    challenge.Headers.Add("DPoP-Nonce", "n-rs-1");
                    return challenge;
                }

                return StubHttp.Json(HttpStatusCode.OK, "{\"sub\":\"user01\"}");
            }))
            {
                string json = OAuth2AndOIDCClient.GetUserInfoAsync(
                    new Uri("https://rs-unknown.example.com/userinfo"), "at01", signer, publicJwk).Result;

                Assert.That(json, Does.Contain("user01"));
                Assert.That(http.Requests.Count, Is.EqualTo(2), "1 回だけ送り直す");
            }
        }

        /// <summary>
        /// リソースの 401 のチャレンジを認証パラメタとして読み、DPoP の方式で error が use_dpop_nonce のときだけ送り直す（#808）。
        /// 知らないパラメタ・error_description の値に use_dpop_nonce が在っても、ほかの方式のチャレンジでも、読めないチャレンジでも、送り直さない。
        /// </summary>
        /// <param name="wwwAuthenticate">WWW-Authenticate の値</param>
        /// <param name="expectedRequests">送った回数（送り直せば 2）</param>
        /// <remarks>
        /// 送り直した 2 回目も同じ nonce で断られるので、それ以上は送らない（SendWithDPoPAsync の「1 回だけ」）。
        /// 読めないチャレンジは、.NET の WWW-Authenticate の解析が外すものもある（その場合も、送り直さないことは同じ）。
        /// 部品の側の読み方は、TryParseAuthParams で直接確かめる。
        /// 1 つのヘッダに並んだ複数のチャレンジ（RFC 9110 11.6.1）は、.NET の解析が方式ごとに分ける。
        /// </remarks>
        [TestCase("DPoP error=\"use_dpop_nonce\"", 2, TestName = "DPoP_Challenge_AuthParams(quoted)")]
        [TestCase("DPoP error=use_dpop_nonce", 2, TestName = "DPoP_Challenge_AuthParams(token)")]
        [TestCase("dpop ERROR = \"use_dpop_nonce\"", 2, TestName = "DPoP_Challenge_AuthParams(case-insensitive scheme and name, BWS)")]
        [TestCase("DPoP realm=\"api\", unknown_param=\"x\", error=\"use_dpop_nonce\", algs=\"ES256 PS256\"", 2, TestName = "DPoP_Challenge_AuthParams(other params)")]
        [TestCase("DPoP error_description=\"a \\\"quoted\\\", text\", error=\"use_dpop_nonce\"", 2, TestName = "DPoP_Challenge_AuthParams(quoted-pair and comma in value)")]
        [TestCase("DPoP error=\"invalid_token\", unknown_param=\"use_dpop_nonce\"", 1, TestName = "DPoP_Challenge_AuthParams(unknown param value)")]
        [TestCase("DPoP error=\"invalid_token\", error_description=\"try use_dpop_nonce\"", 1, TestName = "DPoP_Challenge_AuthParams(error_description value)")]
        [TestCase("DPoP use_dpop_nonce=\"x\"", 1, TestName = "DPoP_Challenge_AuthParams(param name)")]
        [TestCase("Bearer error=\"use_dpop_nonce\"", 1, TestName = "DPoP_Challenge_AuthParams(Bearer scheme)")]
        [TestCase("DPoP error=\"use_dpop_nonce\", error=\"invalid_token\"", 1, TestName = "DPoP_Challenge_AuthParams(duplicate name)")]
        [TestCase("DPoP error=\"use_dpop_nonce\", foo=1, foo=2", 2, TestName = "DPoP_Challenge_AuthParams(duplicate unknown param)")]
        [TestCase("Bearer realm=\"x\", DPoP error=\"use_dpop_nonce\"", 2, TestName = "DPoP_Challenge_AuthParams(two challenges, DPoP second)")]
        [TestCase("DPoP error=\"use_dpop_nonce\", Bearer realm=\"x\"", 2, TestName = "DPoP_Challenge_AuthParams(two challenges, DPoP first)")]
        [TestCase("DPoP error=\"use_dpop_nonce", 1, TestName = "DPoP_Challenge_AuthParams(unterminated quote)")]
        [TestCase("DPoP use_dpop_nonce", 1, TestName = "DPoP_Challenge_AuthParams(token68)")]
        [Basis("RFC 9449 7.1（チャレンジの知らない認証パラメタは無視しなければならない。error に use_dpop_nonce を使える）")]
        [Basis("RFC 9449 9（リソース サーバは 401 と WWW-Authenticate: DPoP の error=\"use_dpop_nonce\"、DPoP-Nonce で nonce を求める）")]
        [Basis("RFC 9110 11.1・11.2（方式と、パラメタの名前は大文字・小文字を区別しない。auth-param は token BWS \"=\" BWS ( token / quoted-string )。同じ名前は 1 度だけ）")]
        [Basis("#808")]
        public void DPoP_Challenge_AuthParams(string wwwAuthenticate, int expectedRequests)
        {
            JWS signer;
            JObject publicJwk;
            DPoPAndGrantsRequirementTests.CreateKey(out signer, out publicJwk);

            // nonce の記憶はオリジンごとで、プロセス全体に効くので、ケースごとにホストを変える。
            string url = "https://" + Guid.NewGuid().ToString("N") + ".example.com/userinfo";

            using (StubHttp http = new StubHttp((req, b) =>
            {
                HttpResponseMessage challenge = StubHttp.Json(HttpStatusCode.Unauthorized, "");
                challenge.Headers.TryAddWithoutValidation("WWW-Authenticate", wwwAuthenticate);
                challenge.Headers.Add("DPoP-Nonce", "n-808");
                return challenge;
            }))
            {
                HttpResponseMessage res = OAuth2AndOIDCClient.SendWithDPoPAsync(
                    () => new HttpRequestMessage(HttpMethod.Get, url), signer, publicJwk, "at01").Result;

                Assert.That(res.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
                Assert.That(http.Requests.Count, Is.EqualTo(expectedRequests));
            }
        }

        /// <summary>
        /// チャレンジの認証パラメタの読み方（OAuth2AndOIDCClient.TryParseAuthParams。private なのでリフレクションで呼ぶ。#808）。
        /// .NET の WWW-Authenticate の解析が外す形（引用符が閉じていない・token68）も、部品の側で読めないと判断することを確かめる。
        /// </summary>
        /// <param name="parameter">方式の後ろの文字列</param>
        /// <param name="expectedParsed">読めるか</param>
        /// <param name="expectedError">error の値（無ければ null）</param>
        [TestCase(null, true, null, TestName = "TryParseAuthParams(null)")]
        [TestCase("", true, null, TestName = "TryParseAuthParams(empty)")]
        [TestCase("error=\"use_dpop_nonce\"", true, "use_dpop_nonce", TestName = "TryParseAuthParams(quoted)")]
        [TestCase("ERROR = use_dpop_nonce", true, "use_dpop_nonce", TestName = "TryParseAuthParams(token, BWS, case-insensitive name)")]
        [TestCase(" , error=\"a\" ,, realm=\"r\" , ", true, "a", TestName = "TryParseAuthParams(empty elements and OWS)")]
        [TestCase("error_description=\"a \\\"q\\\", t\", error=use_dpop_nonce", true, "use_dpop_nonce", TestName = "TryParseAuthParams(quoted-pair and comma)")]
        [TestCase("error=a, error=b", true, null, TestName = "TryParseAuthParams(duplicate error is dropped)")]
        [TestCase("error=a, foo=1, FOO=2", true, "a", TestName = "TryParseAuthParams(duplicate other is dropped)")]
        [TestCase("error=\"use_dpop_nonce", false, null, TestName = "TryParseAuthParams(unterminated quote)")]
        [TestCase("error=\"a\\", false, null, TestName = "TryParseAuthParams(trailing backslash)")]
        [TestCase("use_dpop_nonce", false, null, TestName = "TryParseAuthParams(token68)")]
        [TestCase("abc==", false, null, TestName = "TryParseAuthParams(token68 with padding)")]
        [TestCase("error=", false, null, TestName = "TryParseAuthParams(empty value)")]
        [TestCase("=x", false, null, TestName = "TryParseAuthParams(empty name)")]
        [TestCase("error=\"a\" realm=\"r\"", false, null, TestName = "TryParseAuthParams(missing comma)")]
        [Basis("RFC 9110 11.2（auth-param は token BWS \"=\" BWS ( token / quoted-string )。名前は大文字・小文字を区別しない。同じ名前は 1 度だけ）")]
        [Basis("RFC 9110 5.6.1（並びの空の要素は数えない）・5.6.4（quoted-string と quoted-pair）")]
        [Basis("#808")]
        public void TryParseAuthParams(string parameter, bool expectedParsed, string expectedError)
        {
            MethodInfo method = typeof(OAuth2AndOIDCClient).GetMethod(
                "TryParseAuthParams", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(method, Is.Not.Null);

            object[] args = new object[] { parameter, null };
            bool parsed = (bool)method.Invoke(null, args);
            Dictionary<string, string> authParams = (Dictionary<string, string>)args[1];

            Assert.That(parsed, Is.EqualTo(expectedParsed));

            if (parsed)
            {
                string error = null;
                authParams.TryGetValue("error", out error);
                Assert.That(error, Is.EqualTo(expectedError));
            }
        }

        #endregion

        #region CIBA・デバイス グラント

        /// <summary>
        /// CIBA の認証要求・トークン要求、デバイスの認可要求・トークン要求は、どれも POST で送る。
        /// </summary>
        [Test]
        [Basis("CIBA Core 7.1（クライアントは、認証要求を HTTP POST で送らなければならない）")]
        [Basis("RFC 8628 3.1（デバイスの認可要求は、デバイスの認可エンドポイントへの HTTP POST）")]
        [Basis("RFC 6749 3.2（トークン要求は POST。CIBA Core 10.1・RFC 8628 3.4 のトークン要求も、トークン エンドポイントへの要求）")]
        [Basis("OTR-REQ-CIBA-7.1-1")]
        [Basis("OTR-REQ-RFC8628-3.1-1")]
        public void Grants_UsePost()
        {
            Uri ciba = new Uri("https://as.example.com/bc-authorize");
            Uri device = new Uri("https://as.example.com/device");
            Uri token = new Uri(TokenEndpoint);

            Dictionary<string, Action> requests = new Dictionary<string, Action>
            {
                { "ciba", () => OAuth2AndOIDCClient.CibaAuthZRequestAsync(ciba, "ro01", "client01", "secret01").Wait() },
                { "ciba（client_assertion）", () => OAuth2AndOIDCClient.CibaAuthZRequestAsync(ciba, "ro01", "client01", null, "jwt01",
                    OAuth2AndOIDCEnum.AuthMethods.private_key_jwt).Wait() },
                { "ciba token", () => OAuth2AndOIDCClient.GetAccessTokenByCibaAsync(token, "client01", "secret01", "req01").Wait() },
                { "ciba token（client_assertion）", () => OAuth2AndOIDCClient.GetAccessTokenByCibaAsync(token, "client01", null, "jwt01", "req01",
                    OAuth2AndOIDCEnum.AuthMethods.private_key_jwt).Wait() },
                { "device", () => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(device, "client01").Wait() },
                { "device（scope）", () => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(device, "client01", "openid").Wait() },
                { "device token", () => OAuth2AndOIDCClient.GetAccessTokenByDeviceAuthZAsync(token, "client01", "dc01").Wait() },
            };

            foreach (KeyValuePair<string, Action> r in requests)
            {
                Assert.That(DPoPAndGrantsRequirementTests.Send(r.Value).Method, Is.EqualTo(HttpMethod.Post), r.Key);
            }
        }

        #endregion
    }
}
