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
//* クラス名        ：OAuth2RequirementTests
//* クラス日本語名  ：OAuth 2.0 のクライアントの要求の一覧（ANALYSIS.requirement.md）の隙間を埋める単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/14  玄人 幸道         新規作成（#756）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;

namespace TestFramework.Authentication
{
    /// <summary>OAuth 2.0 のクライアントの要求の一覧（ANALYSIS.requirement.md）の隙間を埋める単体テスト</summary>
    /// <remarks>
    /// **要求の一覧（Framework/Authentication/ANALYSIS.requirement.md の 3 節）で「無い」だった行**を、ここで測る（#756）。
    /// 根拠（[Basis]）には、仕様の節と、一覧の行の ID（OTR-REQ-…）を並べる。
    /// 既に測っている行は、それぞれのテスト（OAuth2AndOIDCClientRequestsTests・OAuth2AndOIDCClientTests・AuthenticationHeaderTests など）が受け持つ。
    /// HTTP は StubHttp で差し替える（ネットワークに出ない）。
    /// </remarks>
    [TestFixture]
    public class OAuth2RequirementTests
    {
        private static readonly Uri TokenEndpoint = new Uri("https://as.example.com/token");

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

        /// <summary>
        /// トークン エンドポイント（認可コード・PKCE・Client Credentials・ROPC・Refresh・JWT Bearer）、取り消し、
        /// イントロスペクション、PAR の要求は、どれも POST で送る。
        /// </summary>
        [Test]
        [Basis("RFC 6749 3.2（クライアントは、アクセス トークンの要求に HTTP の POST を使わなければならない）")]
        [Basis("RFC 7009 2（取り消しの要求は POST）")]
        [Basis("RFC 7662 2.1（イントロスペクションの要求は POST）")]
        [Basis("RFC 9126 2.1（PAR の要求は POST）")]
        [Basis("OTR-REQ-RFC6749-3.2-1")]
        public void Requests_UsePost()
        {
            Dictionary<string, Action> requests = new Dictionary<string, Action>
            {
                { "code", () => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(TokenEndpoint, "client01", "secret01", "https://rp.example.com/cb", "code01").Wait() },
                { "pkce", () => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(TokenEndpoint, "client01", "", "https://rp.example.com/cb", "code01", "verifier01").Wait() },
                { "client_credentials", () => OAuth2AndOIDCClient.ClientCredentialsGrantAsync(TokenEndpoint, "client01", "secret01", "api").Wait() },
                { "password", () => OAuth2AndOIDCClient.ResourceOwnerPasswordCredentialsGrantAsync(TokenEndpoint, "client01", "secret01", "user01", "pass01", "api").Wait() },
                { "refresh_token", () => OAuth2AndOIDCClient.UpdateAccessTokenByRefreshTokenAsync(TokenEndpoint, "client01", "secret01", "rt01").Wait() },
                { "jwt-bearer", () => OAuth2AndOIDCClient.JwtBearerTokenFlowAsync(TokenEndpoint, "assertion01").Wait() },
                { "revoke", () => OAuth2AndOIDCClient.RevokeTokenAsync(new Uri("https://as.example.com/revoke"), "client01", "secret01", "rt01", "refresh_token").Wait() },
                { "introspect", () => OAuth2AndOIDCClient.IntrospectTokenAsync(new Uri("https://as.example.com/introspect"), "client01", "secret01", "at01", "access_token").Wait() },
                { "par", () => OAuth2AndOIDCClient.PushAuthorizationRequestAsync(new Uri("https://as.example.com/par"), "ro01", "client01", "secret01").Wait() },
            };

            foreach (KeyValuePair<string, Action> r in requests)
            {
                Assert.That(OAuth2RequirementTests.Send(r.Value).Method, Is.EqualTo(HttpMethod.Post), r.Key);
            }
        }

        /// <summary>
        /// Basic のヘッダを作るとき、制御文字と ":" を含む client_id・client_secret は、URL エンコードしてから連結する。
        /// 送る値（符号化した user-id・password）に、制御文字は無く、user-id は ":" を含まない（受ける側は復号して元の値を得る）。
        /// </summary>
        [Test]
        [Basis("RFC 7617 2（user-id と password は制御文字を含んではならない。user-id は \":\" を含めない）")]
        [Basis("RFC 6749 2.3.1（client_id と client_secret は application/x-www-form-urlencoded で符号化してから Basic にする）")]
        [Basis("OTR-REQ-RFC7617-2-1")]
        public void Basic_ControlCharsAndColonEncoded()
        {
            string decoded = Encoding.ASCII.GetString(Convert.FromBase64String(
                AuthenticationHeader.CreateBasicAuthenticationHeaderValue("a\u0001b:c", "d\ne:f").Parameter));

            Assert.That(decoded, Is.EqualTo("a%01b%3Ac:d%0Ae%3Af"));

            foreach (char c in decoded)
            {
                Assert.That(char.IsControl(c), Is.False, "送る値に制御文字は無い");
            }

            Assert.That(decoded.IndexOf(':'), Is.EqualTo(decoded.LastIndexOf(':')), "区切りの \":\" は 1 つだけ");
        }
    }
}
