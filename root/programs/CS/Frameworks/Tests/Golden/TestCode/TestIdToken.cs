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
//* クラス名        ：TestIdToken
//* クラス日本語名  ：Framework.Authentication.IdTokenのテスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/09/10  玄人 幸道         新規作成（#584）
//*  2026/10/11  玄人 幸道         IdToken.Verifyの、検証鍵とiss / audを渡す版のテストを追加（#601）
//*  2026/10/12  玄人 幸道         設定で判定するIdToken.Verifyの、audの確認のテストを追加（#603）
//*  2026/11/10  玄人 幸道         設定で判定するIdToken.Verifyの、証明書の経路（kid 無し）のテストを追加（#684）
//*  2026/12/07  玄人 幸道         JWK Set に書く鍵を 2048 ビットにした（引数の無い JWS_RS256_Param() は 1024 ビットで、#754 の後は kid で引く検証が断る）
//*  2026/12/17  玄人 幸道         aud の array に信頼しない相手が並んだ ID トークンを断るようにしたので、期待値を変え、自分だけの array のケースを足した（#804）
//**********************************************************************************

using System;
using System.IO;
using System.Security.Cryptography;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Diagnostics;
using Touryo.Infrastructure.Public.Security.Jwt;

namespace TestCode
{
    /// <summary>Framework.Authentication.IdTokenのテスト</summary>
    /// <remarks>
    /// at_hash / c_hash / s_hash の計算（CreateHash / VerifyHash）（#584）。
    ///
    /// ＜期待値は、実装と独立に求めた値を使う＞
    ///   VerifyHash は、同じ CreateHash で作り直した値と比べるだけである。
    ///   **作る側が誤っていても、本フレームワーク同士では一致する。**
    ///   2026/09/10 まで、CreateHash は左半分ではなく左右の XOR を返していたが、
    ///   これでは気付けなかった。
    ///
    ///   そのため期待値には、OpenID Connect Core 1.0 付録 A の例示値と、
    ///   #584 で実測に使った値（Python の hashlib で求めたもの）を置く。
    ///
    /// 検証鍵と iss / aud を渡す Verify（#601）。
    ///
    /// ＜鍵は、実行のたびに作る＞
    ///   相手（OP）の鍵と、それとは別の鍵を作る。id_token も実行のたびに署名するため、
    ///   出すのは検証の結果（bool）だけにする。
    ///
    /// 設定で判定する Verify の aud（#603）。
    ///
    /// ＜認可サーバを兼ねる配備を、設定で作る＞
    ///   App.config / appsettings.json に JwkSetFilePath（TestJwkSet.json）・SpRp_Isser・
    ///   OAuth2AndOidcClientID / OAuth2AndOidcClientIDs を置く。
    ///   TestJwkSet.json は、実行のたびに作った鍵で書き出し、終わったら消す。
    /// </remarks>
    public class TestIdToken
    {
        #region public

        /// <summary>Root</summary>
        public static void Root()
        {
            TestIdToken.TestCreateHash();

            MyDebug.OutputDebugAndConsole("----------------------------------------------------------------------------------------------------");

            TestIdToken.TestVerifyHash();

            MyDebug.OutputDebugAndConsole("----------------------------------------------------------------------------------------------------");

            TestIdToken.TestVerifyByJws();

            MyDebug.OutputDebugAndConsole("----------------------------------------------------------------------------------------------------");

            TestIdToken.TestVerifyBySettings();

            MyDebug.OutputDebugAndConsole("----------------------------------------------------------------------------------------------------");

            TestIdToken.TestVerifyByCertificate();
        }

        #endregion

        #region private

        /// <summary>CreateHash</summary>
        /// <remarks>
        /// SHA-256 の**左半分**（先頭 16 バイト）を base64url にした値になること。
        /// </remarks>
        private static void TestCreateHash()
        {
            MyDebug.OutputDebugAndConsole("IdToken.CreateHash");

            // OpenID Connect Core 1.0 付録 A の例（access_token → at_hash）
            TestIdToken.OutputCreateHash("at_hash（OIDC Core 付録 A）",
                "jHkWEdUXMU1BwAsC4vtUsZwnNvTIxEl0z9K3vx5KF0Y",
                "77QmUPtjPfzWtF2AnpK9RQ");

            // OpenID Connect Core 1.0 付録 A の例（code → c_hash）
            TestIdToken.OutputCreateHash("c_hash（OIDC Core 付録 A）",
                "Qcb0Orv1zh30vL1MPRsbm-diHiMwcLyZvn1arpZv-Jxf_11jnpEX3Tgfvk",
                "LDktKdoQak3Pk0cnXxCltA");

            // #584 で実測に使った state → s_hash
            TestIdToken.OutputCreateHash("s_hash（#584）",
                "state-hybrid",
                "QCiR2bEHBPw1Pd2r2ZtS_Q");
        }

        /// <summary>VerifyHash</summary>
        /// <remarks>
        /// **修正前の版で発行された値（左右の XOR）は、検証に失敗する。**
        /// 互換性が切れることを、ケースとして残しておく。
        /// </remarks>
        private static void TestVerifyHash()
        {
            MyDebug.OutputDebugAndConsole("IdToken.VerifyHash");

            // 左半分（OIDC の定義）
            TestIdToken.OutputVerifyHash("左半分（OIDC の定義）",
                "state-hybrid", "QCiR2bEHBPw1Pd2r2ZtS_Q");

            // 左右の XOR（2026/09/10 までの CreateHash が返していた値）
            TestIdToken.OutputVerifyHash("左右の XOR（修正前の値）",
                "state-hybrid", "iZPw3gFUI31HD9TANpAVbQ");
        }

        /// <summary>Verify（jws / iss / aud）</summary>
        /// <remarks>
        /// 渡した鍵・iss・aud で検証されること（#601）。
        /// 2026/10/11 まで、鍵と iss は設定から判定され、相手（OP）の id_token を検証できなかった。
        /// </remarks>
        private static void TestVerifyByJws()
        {
            MyDebug.OutputDebugAndConsole("IdToken.Verify（jws / iss / aud）");

            const string iss = "https://op.example.com/";
            const string aud = "client01";

            // 相手（OP）の鍵（kid は、自分の JWK Set に無い値にする）
            JWS_RS256_Param opJws = new JWS_RS256_Param();
            opJws.JWSHeader.kid = "op-kid";
            string idToken = TestIdToken.CreateIdToken(opJws, iss, aud);

            JWS opPublicJws = new JWS_RS256_Param(opJws.RsaPublicParameters);
            JWS otherPublicJws = new JWS_RS256_Param(new JWS_RS256_Param().RsaPublicParameters);

            TestIdToken.OutputVerifyByJws("相手の鍵・iss・aud", idToken, opPublicJws, iss, aud, true);
            TestIdToken.OutputVerifyByJws("別の鍵", idToken, otherPublicJws, iss, aud, false);
            TestIdToken.OutputVerifyByJws("iss が違う", idToken, opPublicJws, "https://other.example.com/", aud, false);
            TestIdToken.OutputVerifyByJws("aud が違う", idToken, opPublicJws, iss, "client02", false);

            // aud を array で返す OP もある。値がすべて自分（渡した aud）なら通し、
            // 信頼しない相手が並べば断る（OIDC Core 3.1.3.7 の 3。2026/12/17 までは、含めば通していた。#804）
            TestIdToken.OutputVerifyByJws("aud が array（自分だけ）",
                TestIdToken.CreateIdToken(opJws, iss, new JArray(aud)), opPublicJws, iss, aud, true);
            string idTokenAudArray = TestIdToken.CreateIdToken(opJws, iss, new JArray(aud, "client02"));
            TestIdToken.OutputVerifyByJws("aud が array（自分と、信頼しない相手）", idTokenAudArray, opPublicJws, iss, aud, false);
            TestIdToken.OutputVerifyByJws("aud が array（含まれない）", idTokenAudArray, opPublicJws, iss, "client03", false);

            // 期待値を渡さないのは誤用（設定に落とさず、ArgumentNullException にする）
            TestIdToken.OutputVerifyByJws("iss が空（例外になること）", idToken, opPublicJws, "", aud, false);
            TestIdToken.OutputVerifyByJws("aud が空（例外になること）", idToken, opPublicJws, iss, "", false);
        }

        /// <summary>Verify（設定で判定する版）の aud</summary>
        /// <remarks>
        /// 認可サーバを兼ねる配備（JwkSetFilePath が在る）でも、aud を確認すること（#603）。
        /// 2026/10/12 まで、この配備では aud を確認せず、「aud が設定に無い」も True になっていた。
        /// </remarks>
        private static void TestVerifyBySettings()
        {
            MyDebug.OutputDebugAndConsole("IdToken.Verify（設定で判定する版。JwkSetFilePath が在る配備）");

            JWS_RS256_Param jws = TestIdToken.SaveTestJwkSet();
            try
            {
                const string iss = TestIdToken.TestIssuer;

                TestIdToken.OutputVerifyBySettings("aud が ClientID",
                    TestIdToken.CreateIdToken(jws, iss, "client01"), true);
                TestIdToken.OutputVerifyBySettings("aud が ClientIDs に在る",
                    TestIdToken.CreateIdToken(jws, iss, "client02"), true);
                TestIdToken.OutputVerifyBySettings("aud が設定に無い",
                    TestIdToken.CreateIdToken(jws, iss, "client03"), false);
                // 値がすべて設定の client_id なら通し、設定に無い相手が並べば断る（OIDC Core 3.1.3.7 の 3。#804）
                TestIdToken.OutputVerifyBySettings("aud が array（ClientID・ClientIDs だけ）",
                    TestIdToken.CreateIdToken(jws, iss, new JArray("client01", "client02")), true);
                TestIdToken.OutputVerifyBySettings("aud が array（ClientID と、設定に無い相手）",
                    TestIdToken.CreateIdToken(jws, iss, new JArray("client03", "client01")), false);
                TestIdToken.OutputVerifyBySettings("aud が array（設定の値を含まない）",
                    TestIdToken.CreateIdToken(jws, iss, new JArray("client03", "client04")), false);
                TestIdToken.OutputVerifyBySettings("iss が SpRp_Isser と違う",
                    TestIdToken.CreateIdToken(jws, "https://other.example.com/", "client01"), false);
            }
            finally
            {
                File.Delete(TestIdToken.TestJwkSetFilePath);
            }
        }

        /// <summary>Verify（設定で判定する版）の、証明書の経路（kid 無し）</summary>
        /// <remarks>
        /// 鍵を渡さず、ヘッダに kid が無いときは、証明書で検証する（#683・#684）。
        /// **受けるのは RS256（SpRp_RsaCerFilePath）と ES256（SpRp_EcdsaCerFilePath）だけ**。
        /// PS256 は、同じ RSA の鍵で署名しても通さない（鍵を渡さないときは、呼ぶ側が alg を決められないため。RFC 8725 3.1）。
        /// 署名は、設定の証明書と組の秘密鍵（*_Server.pfx）で行う。
        /// </remarks>
        private static void TestVerifyByCertificate()
        {
            MyDebug.OutputDebugAndConsole("IdToken.Verify（設定で判定する版。kid 無し。証明書で検証する）");

            const string iss = TestIdToken.TestIssuer;

            TestIdToken.OutputVerifyBySettings("RS256（SpRp_RsaCerFilePath）",
                TestIdToken.CreateIdToken(TestIdToken.CreateCertificateSigner(JwtConst.RS256), iss, "client01"), true);
            TestIdToken.OutputVerifyBySettings("ES256（SpRp_EcdsaCerFilePath）",
                TestIdToken.CreateIdToken(TestIdToken.CreateCertificateSigner(JwtConst.ES256), iss, "client01"), true);
            TestIdToken.OutputVerifyBySettings("PS256（同じ RSA の鍵。証明書の経路では受けない）",
                TestIdToken.CreateIdToken(TestIdToken.CreateCertificateSigner(JwtConst.PS256), iss, "client01"), false);
            TestIdToken.OutputVerifyBySettings("RS256（別の鍵で署名）",
                TestIdToken.CreateIdToken(new JWS_RS256_Param(), iss, "client01"), false);
        }

        #endregion

        #region 設定で判定する版のヘルパ（TestResponseObject からも使う）

        /// <summary>設定の証明書と組の秘密鍵（C:\root\files\resource\X509 の *_Server.pfx）</summary>
        internal const string ServerRsaPfx = @"C:\root\files\resource\X509\SHA256RSA_Server.pfx";

        /// <summary>同上（ES256）</summary>
        internal const string ServerEcdsaPfx = @"C:\root\files\resource\X509\SHA256ECDSA_Server.pfx";

        /// <summary>
        /// 証明書の経路で検証される署名鍵を作る（**kid を付けない**。kid が在ると、JWK Set を先に引く）。
        /// RS256・PS256 は SHA256RSA_Server.pfx、ES256 は SHA256ECDSA_Server.pfx。
        /// </summary>
        /// <param name="alg">RS256 / PS256 / ES256</param>
        /// <returns>JWS</returns>
        internal static JWS CreateCertificateSigner(string alg)
        {
            JWS jws = JwsFactory.CreateFromPfx(alg,
                alg == JwtConst.ES256 ? TestIdToken.ServerEcdsaPfx : TestIdToken.ServerRsaPfx, "test");
            jws.JWSHeader.kid = null;
            return jws;
        }

        /// <summary>App.config / appsettings.json の SpRp_Isser</summary>
        internal const string TestIssuer = "https://as.example.com/";

        /// <summary>App.config / appsettings.json の JwkSetFilePath</summary>
        internal const string TestJwkSetFilePath = "TestJwkSet.json";

        /// <summary>
        /// 鍵を作り、その公開鍵を JwkSetFilePath の JWK Set に書き出す。
        /// </summary>
        /// <returns>署名に使う鍵（kid は JWK Set のものを設定済み）</returns>
        internal static JWS_RS256_Param SaveTestJwkSet()
        {
            // 鍵は 2048 ビットで作る（引数の無い JWS_RS256_Param() は 1024 ビットで、kid で引く検証は断る。RFC 7518 3.3。#754）
            JWS_RS256_Param jws;
            using (RSA rsa = RSA.Create(2048))
            {
                jws = new JWS_RS256_Param(rsa.ExportParameters(true));
            }

            JObject jwk = JObject.Parse(
                new RsaPublicKeyConverter().ParamToJwk(jws.RsaPublicParameters));
            jws.JWSHeader.kid = (string)jwk[JwtConst.kid];

            JwkSet jwkSet = JwkSet.AddJwkToJwkSet(new JwkSet(), jwk);
            JwkSet.SaveJwkSet(TestIdToken.TestJwkSetFilePath, jwkSet);

            return jws;
        }

        #endregion

        #region 組み立てのヘルパ

        /// <summary>id_token を作る</summary>
        /// <param name="jws">署名に使う鍵</param>
        /// <param name="iss">iss</param>
        /// <param name="aud">aud（string か JArray）</param>
        /// <returns>id_token</returns>
        private static string CreateIdToken(JWS jws, string iss, JToken aud)
        {
            JObject payload = new JObject();
            payload[OAuth2AndOIDCConst.iss] = iss;
            payload[OAuth2AndOIDCConst.aud] = aud;
            payload[OAuth2AndOIDCConst.sub] = "user01";
            payload[OAuth2AndOIDCConst.nonce] = "nonce01";
            payload[OAuth2AndOIDCConst.exp] = DateTimeOffset.Now.AddHours(1).ToUnixTimeSeconds().ToString();

            return jws.Create(payload.ToString(Formatting.None));
        }

        #endregion

        #region 出力のヘルパ

        /// <summary>CreateHash の結果を出力する</summary>
        /// <param name="caseName">ケース名</param>
        /// <param name="input">入力（access_token / code / state）</param>
        /// <param name="expected">期待値（実装と独立に求めた値）</param>
        private static void OutputCreateHash(string caseName, string input, string expected)
        {
            try
            {
                string actual = IdToken.CreateHash(input);

                MyDebug.OutputDebugAndConsole(
                    caseName + " : " + actual + "（期待値と一致 : " + (actual == expected) + "）");
            }
            catch (Exception ex)
            {
                // メッセージは環境の言語で変わるため、型名だけを出す。
                MyDebug.OutputDebugAndConsole(caseName + " : 例外 " + ex.GetType().FullName);
            }
        }

        /// <summary>VerifyHash の結果を出力する</summary>
        /// <param name="caseName">ケース名</param>
        /// <param name="input">入力（access_token / code / state）</param>
        /// <param name="hash">検証するハッシュ値</param>
        private static void OutputVerifyHash(string caseName, string input, string hash)
        {
            try
            {
                MyDebug.OutputDebugAndConsole(
                    caseName + " : " + IdToken.VerifyHash(input, hash));
            }
            catch (Exception ex)
            {
                // メッセージは環境の言語で変わるため、型名だけを出す。
                MyDebug.OutputDebugAndConsole(caseName + " : 例外 " + ex.GetType().FullName);
            }
        }

        /// <summary>Verify（jws / iss / aud）の結果を出力する</summary>
        /// <param name="caseName">ケース名</param>
        /// <param name="idToken">id_token</param>
        /// <param name="jws">検証に使う鍵</param>
        /// <param name="iss">期待する iss</param>
        /// <param name="aud">期待する aud</param>
        /// <param name="expected">期待値</param>
        private static void OutputVerifyByJws(string caseName,
            string idToken, JWS jws, string iss, string aud, bool expected)
        {
            try
            {
                string sub = "";
                string nonce = "";
                JObject jobj = null;

                bool actual = IdToken.Verify(idToken, "", "", "",
                    jws, iss, aud, out sub, out nonce, out jobj);

                MyDebug.OutputDebugAndConsole(
                    caseName + " : " + actual + "（期待値と一致 : " + (actual == expected) + "）"
                    + (actual ? "、sub : " + sub : ""));
            }
            catch (Exception ex)
            {
                // メッセージは環境の言語で変わるため、型名だけを出す。
                MyDebug.OutputDebugAndConsole(caseName + " : 例外 " + ex.GetType().FullName);
            }
        }

        /// <summary>Verify（設定で判定する版）の結果を出力する</summary>
        /// <param name="caseName">ケース名</param>
        /// <param name="idToken">id_token</param>
        /// <param name="expected">期待値</param>
        private static void OutputVerifyBySettings(string caseName, string idToken, bool expected)
        {
            try
            {
                string sub = "";
                string nonce = "";
                JObject jobj = null;

                bool actual = IdToken.Verify(idToken, "", "", "",
                    out sub, out nonce, out jobj);

                MyDebug.OutputDebugAndConsole(
                    caseName + " : " + actual + "（期待値と一致 : " + (actual == expected) + "）");
            }
            catch (Exception ex)
            {
                // メッセージは環境の言語で変わるため、型名だけを出す。
                MyDebug.OutputDebugAndConsole(caseName + " : 例外 " + ex.GetType().FullName);
            }
        }

        #endregion
    }
}
