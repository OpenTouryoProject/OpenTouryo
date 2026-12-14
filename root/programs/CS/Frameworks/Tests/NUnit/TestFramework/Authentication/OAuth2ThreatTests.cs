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
//* クラス名        ：OAuth2ThreatTests
//* クラス日本語名  ：OAuth 2.0・OIDC の脅威の一覧（Framework/Authentication/ANALYSIS.threat.md）の隙間を埋める単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/14  玄人 幸道         新規作成（#756）
//**********************************************************************************

using System;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security.Jwt;

namespace TestFramework.Authentication
{
    /// <summary>OAuth 2.0・OIDC の脅威の一覧（Framework/Authentication/ANALYSIS.threat.md）の隙間を埋める単体テスト</summary>
    /// <remarks>
    /// **脅威の一覧（Framework/Authentication/ANALYSIS.threat.md）で「無い」だった行**を、ここで測る（#756）。
    /// 根拠（[Basis]）には、原典の節と、一覧の行の ID（OTR-THR-…）を並べる。
    /// </remarks>
    [TestFixture]
    public class OAuth2ThreatTests
    {
        /// <summary>
        /// PKCE のダウングレード：認可要求に code_challenge が無かった code に、code_verifier の付いたトークン要求が来たら断る。
        /// 認可要求に code_challenge が在れば、同じ code_verifier で通る（対照）。
        /// </summary>
        /// <param name="allowPlain">plain を受けるか</param>
        [TestCase(true)]
        [TestCase(false)]
        [Basis("RFC 9700 4.8.2（認可要求に code_challenge が無ければ、code_verifier を含むトークン要求を断る。認可サーバの MUST）")]
        [Basis("OTR-THR-RFC9700-4.8-1")]
        public void VerifyPkce_DowngradeRejected(bool allowPlain)
        {
            // RFC 7636 付録 B の値
            string verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
            string challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";
            bool usedS256;

            Assert.That(OAuth2AndOIDCSpec.VerifyPkce("S256", challenge, verifier, allowPlain, out usedS256), Is.True, "code_challenge が在れば通る");
            Assert.That(usedS256, Is.True);

            Assert.That(OAuth2AndOIDCSpec.VerifyPkce("", "", verifier, allowPlain, out usedS256), Is.False);
            Assert.That(OAuth2AndOIDCSpec.VerifyPkce("S256", "", verifier, allowPlain, out usedS256), Is.False, "method だけが残った");
            Assert.That(OAuth2AndOIDCSpec.VerifyPkce("plain", "", verifier, allowPlain, out usedS256), Is.False, "method だけが残った（plain）");
            Assert.That(OAuth2AndOIDCSpec.VerifyPkce(null, null, verifier, allowPlain, out usedS256), Is.False);
            Assert.That(usedS256, Is.False);
        }

        /// <summary>
        /// ID トークンの iss は、期待する Issuer Identifier と、パスまで含めて完全に一致しなければ断る。
        /// 同じホストの別の Issuer（パスが違う）・末尾の / の有無も、別の Issuer として扱う。
        /// </summary>
        /// <param name="iss">ID トークンの iss</param>
        [TestCase("https://op.example.com/sales")]
        [TestCase("https://op.example.com")]
        [TestCase("https://op.example.com/sales/")]
        [Basis("OpenID Connect Core 1.0 16.15（ディスカバリの issuer は、ID トークンの iss と完全に一致しなければならない。パスは Issuer Identifier の一部）")]
        [Basis("OTR-THR-OIDC-16.15-1")]
        public void IdToken_IssOtherPath_Rejected(string iss)
        {
            const string expected = "https://op.example.com/";
            JWS_RS256_Param op = new JWS_RS256_Param();
            JWS opPublic = new JWS_RS256_Param(op.RsaPublicParameters);
            Func<string, string> create = (string value) => op.Create(new JObject
            {
                { OAuth2AndOIDCConst.iss, value },
                { OAuth2AndOIDCConst.aud, "client01" },
                { OAuth2AndOIDCConst.sub, "user01" },
                { OAuth2AndOIDCConst.exp, DateTimeOffset.Now.AddHours(1).ToUnixTimeSeconds() },
            }.ToString(Formatting.None));

            string sub, nonce;
            JObject jobj;
            Assert.That(IdToken.Verify(create(expected), null, null, null, opPublic, expected, "client01", out sub, out nonce, out jobj), Is.True, "対照");
            Assert.That(IdToken.Verify(create(iss), null, null, null, opPublic, expected, "client01", out sub, out nonce, out jobj), Is.False);
        }
    }
}
