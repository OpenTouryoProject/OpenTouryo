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
//* クラス名        ：OAuth2AndOIDCClientRequestsTests
//* クラス日本語名  ：OAuth2AndOIDCClient の各要求（グラント・トークン管理・拡張グラント・PAR・UserInfo）の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（#634。partial に分けたファイルのカバレッジの拡充）
//*  2026/10/30  玄人 幸道         期待値の根拠（Basis）を付けた（#640）
//*  2026/10/30  玄人 幸道         CibaAuthZRequest を、request_uri の版と Request Object の版に分けた（根拠が違うため。#640）
//*  2026/11/04  玄人 幸道         DeviceAuthZ の scope を受ける版のテストを追加（#650）
//*  2026/11/07  玄人 幸道         private_key_jwt ＋ PKCE の版（GetAccessTokenByCodeWithPkceAsync）のテストを追加（#670）
//*  2026/11/08  玄人 幸道         redirect_uri が記号を含んでも受けた値のまま届くことのテストを追加（#677）
//*  2026/12/08  玄人 幸道         PKCE の版が秘密を送ることに合わせ、Code_Pkce の期待値を反転し（client_secret を送る）、
//*                                client_secret_basic・公開クライアント・tls_client_auth のテストを追加した（#758）
//*  2026/12/11  玄人 幸道         秘密を持たない公開クライアントの更新・取り消し（client_id だけを送る）のテストを追加した（#768）
//*  2026/12/12  玄人 幸道         SetClientAuthentication を通らない版とデバイス フローが、client_id が空なら送らずに ArgumentNullException にすることのテストを追加した（#784）
//*  2026/12/13  玄人 幸道         CIBA の request_uri の版を消したので、CibaAuthZRequest_RequestUri を消した。
//*                                アサーションを受ける GetAccessTokenByCodeAsync の、authMethod を受ける古い版（Obsolete）が、受けない版と同じ本文を送ることのテストを足した（#788）
//*  2026/12/17  玄人 幸道         デバイス フローの、クライアント認証の方式を受ける版のテストを追加した（#810）
//*  2026/12/17  玄人 幸道         [Obsolete] にした GetRegistrationEndpointAsync の呼び出しで、警告を抑えた（#812）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;

namespace TestFramework.Authentication
{
    /// <summary>OAuth2AndOIDCClient の各要求（グラント・トークン管理・拡張グラント・PAR・UserInfo）の単体テスト</summary>
    /// <remarks>
    /// HTTP は StubHttp で差し替える（ネットワークに出ない）。
    /// 送った要求（メソッド・URL・Authorization・本文）が、各 RFC の形になっていることを確かめる。
    /// </remarks>
    [TestFixture]
    public class OAuth2AndOIDCClientRequestsTests
    {
        private static readonly Uri TokenEndpoint = new Uri("https://as.example.com/token");
        private const string RedirectUri = "https://rp.example.com/cb";

        #region 補助

        /// <summary>要求を送り、受けた要求（1 件）を返す。応答は {"ok":true}</summary>
        private static Tuple<HttpRequestMessage, string> Send(Func<string> send)
        {
            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{\"ok\":true}")))
            {
                Assert.That(send(), Is.EqualTo("{\"ok\":true}"), "応答の本文をそのまま返す");
                Assert.That(http.Requests.Count, Is.EqualTo(1));
                return http.Requests[0];
            }
        }

        /// <summary>application/x-www-form-urlencoded の本文を読む</summary>
        private static Dictionary<string, string> Form(string body)
        {
            Dictionary<string, string> form = new Dictionary<string, string>();

            foreach (string pair in (body ?? "").Split(new char[] { '&' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] kv = pair.Split(new char[] { '=' }, 2);
                form[WebUtility.UrlDecode(kv[0])] = (kv.Length < 2) ? "" : WebUtility.UrlDecode(kv[1]);
            }

            return form;
        }

        /// <summary>Basic 認証で client01:secret01 を送ったこと</summary>
        private static void AssertBasic(HttpRequestMessage req)
        {
            Assert.That(req.Headers.Authorization.Scheme, Is.EqualTo("Basic"));
            Assert.That(req.Headers.Authorization.Parameter,
                Is.EqualTo(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("client01:secret01"))));
        }

        /// <summary>非同期のメソッドが、内側で ArgumentException を投げること</summary>
        private static void AssertArgumentException(Action wait)
        {
            AggregateException ex = Assert.Throws<AggregateException>(() => wait());
            Assert.That(ex.InnerException, Is.InstanceOf<ArgumentException>());
        }

        #endregion

        #region Authorization Code（RFC 6749 4.1）

        /// <summary>認可コード：Basic（既定）は Authorization ヘッダ、本文は grant_type・code・redirect_uri だけ。</summary>
        [Test]
        [Basis("RFC 6749 4.1.3（grant_type=authorization_code・code・redirect_uri）")]
        [Basis("RFC 6749 2.3.1（client_secret_basic は HTTP Basic）")]
        public void Code_ClientSecretBasic()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                TokenEndpoint, "client01", "secret01", RedirectUri, "code01").Result);

            Assert.That(r.Item1.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(r.Item1.RequestUri, Is.EqualTo(TokenEndpoint));
            AssertBasic(r.Item1);

            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.grant_type], Is.EqualTo(OAuth2AndOIDCConst.AuthorizationCodeGrantType));
            Assert.That(form[OAuth2AndOIDCConst.code], Is.EqualTo("code01"));
            Assert.That(form[OAuth2AndOIDCConst.redirect_uri], Is.EqualTo(RedirectUri));
            Assert.That(form.ContainsKey(OAuth2AndOIDCConst.client_secret), Is.False);
        }

        /// <summary>認可コード：client_secret_post は本文に client_id / client_secret。Authorization は無い。</summary>
        [Test]
        [Basis("RFC 6749 2.3.1（本文に client_id・client_secret を載せてもよい）")]
        public void Code_ClientSecretPost()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                TokenEndpoint, "client01", "secret01", RedirectUri, "code01",
                OAuth2AndOIDCEnum.AuthMethods.client_secret_post).Result);

            Assert.That(r.Item1.Headers.Authorization, Is.Null);
            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.client_id], Is.EqualTo("client01"));
            Assert.That(form[OAuth2AndOIDCConst.client_secret], Is.EqualTo("secret01"));
        }

        /// <summary>
        /// 認可コード（PKCE、client_secret_post。既定）：秘密を渡したら、本文に client_id・client_secret と code_verifier（#758）。
        /// </summary>
        /// <remarks>
        /// #758 の前は client_secret を送らないことを確かめていた（根拠に RFC 6749 4.1.3 の「認証しないなら」を当てていた）。
        /// 秘密を持つクライアントは、PKCE を併用しても認証する（RFC 6749 3.2.1）。
        /// </remarks>
        [Test]
        [Basis("RFC 7636 4.5（Token 要求に code_verifier を送る）")]
        [Basis("RFC 6749 3.2.1（秘密を持つクライアントは、トークン エンドポイントで認証する）")]
        [Basis("RFC 6749 2.3.1（本文に client_id・client_secret を載せてもよい）")]
        [Basis("#758")]
        public void Code_Pkce()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                TokenEndpoint, "client01", "secret01", RedirectUri, "code01", "verifier01").Result);

            Assert.That(r.Item1.Headers.Authorization, Is.Null);
            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.grant_type], Is.EqualTo(OAuth2AndOIDCConst.AuthorizationCodeGrantType));
            Assert.That(form[OAuth2AndOIDCConst.code], Is.EqualTo("code01"));
            Assert.That(form[OAuth2AndOIDCConst.redirect_uri], Is.EqualTo(RedirectUri));
            Assert.That(form[OAuth2AndOIDCConst.client_id], Is.EqualTo("client01"));
            Assert.That(form[OAuth2AndOIDCConst.code_verifier], Is.EqualTo("verifier01"));
            Assert.That(form[OAuth2AndOIDCConst.client_secret], Is.EqualTo("secret01"));
        }

        /// <summary>
        /// 認可コード（PKCE、client_secret_basic）：秘密は Authorization ヘッダ、本文は grant_type・code・code_verifier・redirect_uri（#758）。
        /// </summary>
        /// <remarks>#758 の前は ArgumentException（送らない）だった。</remarks>
        [Test]
        [Basis("RFC 7636 4.5（Token 要求に code_verifier を送る）")]
        [Basis("RFC 6749 2.3.1（client_secret_basic は HTTP Basic）")]
        [Basis("#758")]
        public void Code_Pkce_ClientSecretBasic()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                TokenEndpoint, "client01", "secret01", RedirectUri, "code01", "verifier01",
                OAuth2AndOIDCEnum.AuthMethods.client_secret_basic).Result);

            AssertBasic(r.Item1);
            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.grant_type], Is.EqualTo(OAuth2AndOIDCConst.AuthorizationCodeGrantType));
            Assert.That(form[OAuth2AndOIDCConst.code], Is.EqualTo("code01"));
            Assert.That(form[OAuth2AndOIDCConst.redirect_uri], Is.EqualTo(RedirectUri));
            Assert.That(form[OAuth2AndOIDCConst.code_verifier], Is.EqualTo("verifier01"));
            Assert.That(form.ContainsKey(OAuth2AndOIDCConst.client_secret), Is.False, "秘密はヘッダだけで送る");
        }

        /// <summary>
        /// 認可コード（PKCE、公開クライアント）：秘密が空（"" も null も）なら、client_secret_post・client_secret_basic のどちらでも、
        /// 本文に client_id と code_verifier。client_secret も Authorization も送らない（#758 の前の client_secret_post と同じ本文）。
        /// </summary>
        [Test]
        [Basis("RFC 7636 4.5（Token 要求に code_verifier を送る）")]
        [Basis("RFC 6749 4.1.3（クライアント認証をしないなら client_id を送る）")]
        [Basis("#758")]
        public void Code_Pkce_PublicClient(
            [Values(OAuth2AndOIDCEnum.AuthMethods.client_secret_post, OAuth2AndOIDCEnum.AuthMethods.client_secret_basic)] OAuth2AndOIDCEnum.AuthMethods authMethod,
            [Values("", null)] string secret)
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                TokenEndpoint, "client01", secret, RedirectUri, "code01", "verifier01", authMethod).Result);

            Assert.That(r.Item1.Headers.Authorization, Is.Null);
            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form.Keys, Is.EquivalentTo(new string[] {
                OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.code, OAuth2AndOIDCConst.client_id,
                OAuth2AndOIDCConst.code_verifier, OAuth2AndOIDCConst.redirect_uri }));
            Assert.That(form[OAuth2AndOIDCConst.client_id], Is.EqualTo("client01"));
            Assert.That(form[OAuth2AndOIDCConst.code_verifier], Is.EqualTo("verifier01"));
        }

        /// <summary>
        /// 認可コード（PKCE、tls_client_auth）：本文に client_id と code_verifier。client_secret（渡しても）・Authorization は送らない（#758）。
        /// </summary>
        /// <remarks>#758 の前は ArgumentException（送らない）だった。証明書は TLS の層で示すので、ここでは見ない。</remarks>
        [Test]
        [Basis("RFC 7636 4.5（Token 要求に code_verifier を送る）")]
        [Basis("RFC 8705 2（tls_client_auth は本文に client_id）")]
        [Basis("#758")]
        public void Code_Pkce_TlsClientAuth()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                TokenEndpoint, "client01", "secret01", RedirectUri, "code01", "verifier01",
                OAuth2AndOIDCEnum.AuthMethods.tls_client_auth).Result);

            Assert.That(r.Item1.Headers.Authorization, Is.Null);
            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.client_id], Is.EqualTo("client01"));
            Assert.That(form[OAuth2AndOIDCConst.code_verifier], Is.EqualTo("verifier01"));
            Assert.That(form.ContainsKey(OAuth2AndOIDCConst.client_secret), Is.False);
        }

        /// <summary>
        /// 認可コード（PKCE）：認証として成り立たない組み合わせは、ArgumentNullException（送らない。#758）。
        /// アサーションの方式は秘密の有無によらず client_assertion が無い。秘密で認証する方式・tls_client_auth は client_id が要る。
        /// </summary>
        [Test]
        [Basis("設計：OAuth2AndOIDCClient.GetAccessTokenByCodeAsync（code_verifier を受ける版）の remarks・SetClientAuthentication の remarks（#678・#758）")]
        public void Code_Pkce_MissingCredential()
        {
            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                foreach (OAuth2AndOIDCEnum.AuthMethods jwt in new OAuth2AndOIDCEnum.AuthMethods[] {
                    OAuth2AndOIDCEnum.AuthMethods.private_key_jwt, OAuth2AndOIDCEnum.AuthMethods.client_secret_jwt })
                {
                    foreach (string secret in new string[] { "secret01", "", null })
                    {
                        AggregateException ex = Assert.Throws<AggregateException>(() => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                            TokenEndpoint, "client01", secret, RedirectUri, "code01", "verifier01", jwt).Wait());
                        Assert.That(ex.InnerException, Is.InstanceOf<ArgumentNullException>());
                        Assert.That(((ArgumentNullException)ex.InnerException).ParamName, Is.EqualTo("client_assertion"));
                    }
                }

                foreach (OAuth2AndOIDCEnum.AuthMethods authMethod in new OAuth2AndOIDCEnum.AuthMethods[] {
                    OAuth2AndOIDCEnum.AuthMethods.client_secret_post, OAuth2AndOIDCEnum.AuthMethods.client_secret_basic,
                    OAuth2AndOIDCEnum.AuthMethods.tls_client_auth })
                {
                    foreach (string client_id in new string[] { "", null })
                    {
                        AggregateException ex = Assert.Throws<AggregateException>(() => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                            TokenEndpoint, client_id, "secret01", RedirectUri, "code01", "verifier01", authMethod).Wait());
                        Assert.That(ex.InnerException, Is.InstanceOf<ArgumentNullException>());
                        Assert.That(((ArgumentNullException)ex.InnerException).ParamName, Is.EqualTo("client_id"));
                    }
                }

                Assert.That(http.Requests, Is.Empty, "送らない");
            }
        }

        /// <summary>
        /// 認可コード（FAPI1 の private_key_jwt）：assertion と、RFC 7523 2.2 の client_assertion_type / client_assertion の両方を送る。
        /// </summary>
        [Test]
        [Basis("RFC 7523 2.2（client_assertion_type と client_assertion）")]
        public void Code_PrivateKeyJwt()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                TokenEndpoint, RedirectUri, "code01", "assertion01").Result);

            Assert.That(r.Item1.Headers.Authorization, Is.Null);
            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.assertion], Is.EqualTo("assertion01"));
            Assert.That(form[OAuth2AndOIDCConst.client_assertion_type], Is.EqualTo(OAuth2AndOIDCConst.JwtBearerClientAssertionType));
            Assert.That(form[OAuth2AndOIDCConst.client_assertion], Is.EqualTo("assertion01"));
            Assert.That(form.ContainsKey(OAuth2AndOIDCConst.code_verifier), Is.False, "PKCE の版でなければ code_verifier は送らない（#670）");
        }

        /// <summary>
        /// 認可コード（private_key_jwt）：authMethod を受ける古い版（Obsolete）に private_key_jwt を渡すと、
        /// authMethod を受けない版と同じ本文を送る（#788）。
        /// </summary>
        [Test]
        [Basis("#788")]
        public void Code_PrivateKeyJwt_ObsoleteOverloadSendsSameBody()
        {
            Dictionary<string, string> expected = Form(Send(() => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                TokenEndpoint, RedirectUri, "code01", "assertion01").Result).Item2);

#pragma warning disable CS0618
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                TokenEndpoint, RedirectUri, "code01", "assertion01", OAuth2AndOIDCEnum.AuthMethods.private_key_jwt).Result);
#pragma warning restore CS0618

            Assert.That(r.Item1.Headers.Authorization, Is.Null);
            Assert.That(Form(r.Item2), Is.EqualTo(expected));
        }

        /// <summary>
        /// 認可コード（private_key_jwt ＋ PKCE）：アサーションの版と同じ本文に、code_verifier を足して送る（#670）。
        /// </summary>
        [Test]
        [Basis("RFC 7636 4.5（Token 要求に code_verifier を送る）")]
        [Basis("RFC 7523 2.2（client_assertion_type と client_assertion）")]
        public void Code_PrivateKeyJwtWithPkce()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByCodeWithPkceAsync(
                TokenEndpoint, RedirectUri, "code01", "verifier01", "assertion01").Result);

            Assert.That(r.Item1.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(r.Item1.RequestUri, Is.EqualTo(TokenEndpoint));
            Assert.That(r.Item1.Headers.Authorization, Is.Null, "秘密は送らない（Basic を付けない）");

            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.grant_type], Is.EqualTo(OAuth2AndOIDCConst.AuthorizationCodeGrantType));
            Assert.That(form[OAuth2AndOIDCConst.code], Is.EqualTo("code01"));
            Assert.That(form[OAuth2AndOIDCConst.redirect_uri], Is.EqualTo(RedirectUri));
            Assert.That(form[OAuth2AndOIDCConst.code_verifier], Is.EqualTo("verifier01"));
            Assert.That(form[OAuth2AndOIDCConst.client_assertion_type], Is.EqualTo(OAuth2AndOIDCConst.JwtBearerClientAssertionType));
            Assert.That(form[OAuth2AndOIDCConst.client_assertion], Is.EqualTo("assertion01"));
            Assert.That(form[OAuth2AndOIDCConst.assertion], Is.EqualTo("assertion01"), "従来の assertion も送る（アサーションの版と同じ）");
            Assert.That(form.ContainsKey(OAuth2AndOIDCConst.client_secret), Is.False);
        }

        /// <summary>
        /// 認可コード（private_key_jwt ＋ PKCE）：code_verifier・assertion のどちらかが空なら ArgumentNullException（送らない。#670）。
        /// </summary>
        [Test]
        [Basis("設計：OAuth2AndOIDCClient.GetAccessTokenByCodeWithPkceAsync の remarks（code_verifier・assertion は必須。#670）")]
        public void Code_PrivateKeyJwtWithPkce_RequiresBoth()
        {
            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                foreach (string verifier in new string[] { null, "" })
                {
                    AggregateException ex = Assert.Throws<AggregateException>(() => OAuth2AndOIDCClient.GetAccessTokenByCodeWithPkceAsync(
                        TokenEndpoint, RedirectUri, "code01", verifier, "assertion01").Wait());
                    Assert.That(ex.InnerException, Is.InstanceOf<ArgumentNullException>());
                    Assert.That(((ArgumentNullException)ex.InnerException).ParamName, Is.EqualTo("code_verifier"));
                }

                foreach (string assertion in new string[] { null, "" })
                {
                    AggregateException ex = Assert.Throws<AggregateException>(() => OAuth2AndOIDCClient.GetAccessTokenByCodeWithPkceAsync(
                        TokenEndpoint, RedirectUri, "code01", "verifier01", assertion).Wait());
                    Assert.That(ex.InnerException, Is.InstanceOf<ArgumentNullException>());
                    Assert.That(((ArgumentNullException)ex.InnerException).ParamName, Is.EqualTo("assertion"));
                }

                Assert.That(http.Requests, Is.Empty, "送らない");
            }
        }

        /// <summary>
        /// 認可コード：redirect_uri は、記号（&amp; &lt; &gt; " '）や 0xA0〜0xFF の文字を含んでも、受けた値のまま届く
        /// （HTML エンコードしない。既存の 4 つの版と、本体の 3 つの分岐とも。#677）。
        /// </summary>
        [Test]
        [Basis("RFC 6749 4.1.3（redirect_uri は認可要求と同じ値）")]
        [Basis("#677")]
        public void Code_RedirectUriAsIs()
        {
            const string redirect = "https://rp.example.com/cb?a=1&b=<x>&c=\"y\"&d='z'&e=é";

            foreach (Func<string> send in new Func<string>[]
            {
                // 通常（Basic・Post）
                () => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(TokenEndpoint, "client01", "secret01", redirect, "code01").Result,
                () => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(TokenEndpoint, "client01", "secret01", redirect, "code01",
                    OAuth2AndOIDCEnum.AuthMethods.client_secret_post).Result,
                // PKCE
                () => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(TokenEndpoint, "client01", "secret01", redirect, "code01", "verifier01").Result,
                // アサーション（PKCE なし・あり）
                () => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(TokenEndpoint, redirect, "code01", "assertion01").Result,
                () => OAuth2AndOIDCClient.GetAccessTokenByCodeWithPkceAsync(TokenEndpoint, redirect, "code01", "verifier01", "assertion01").Result
            })
            {
                Dictionary<string, string> form = Form(Send(send).Item2);
                Assert.That(form[OAuth2AndOIDCConst.redirect_uri], Is.EqualTo(redirect));
            }
        }

        /// <summary>認可コード：方式と引数の組み合わせが合わなければ ArgumentException（送らない）。</summary>
        [Test]
        public void Code_InvalidCombination()
        {
            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                // 通常の要求で、秘密を使わない方式
                AssertArgumentException(() => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                    TokenEndpoint, "client01", "secret01", RedirectUri, "code01",
                    OAuth2AndOIDCEnum.AuthMethods.private_key_jwt).Wait());

                // PKCE でアサーションの方式（client_assertion を受けない版なので、送れない。
                //   #758 の前は client_secret_post 以外をすべて断っていた。client_secret_basic・tls_client_auth は通るようになった）
                foreach (OAuth2AndOIDCEnum.AuthMethods jwt in new OAuth2AndOIDCEnum.AuthMethods[] {
                    OAuth2AndOIDCEnum.AuthMethods.private_key_jwt, OAuth2AndOIDCEnum.AuthMethods.client_secret_jwt })
                {
                    AssertArgumentException(() => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                        TokenEndpoint, "client01", "secret01", RedirectUri, "code01", "verifier01", jwt).Wait());
                }

                // assertion で private_key_jwt 以外（authMethod を受ける古い版。Obsolete。#788）
#pragma warning disable CS0618
                AssertArgumentException(() => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(
                    TokenEndpoint, RedirectUri, "code01", "assertion01",
                    OAuth2AndOIDCEnum.AuthMethods.client_secret_basic).Wait());
#pragma warning restore CS0618

                Assert.That(http.Requests, Is.Empty, "送らない");
            }
        }

        #endregion

        #region Client Credentials / Password / Refresh

        /// <summary>Client Credentials（RFC 6749 4.4）：Basic と grant_type・scope。</summary>
        [Test]
        [Basis("RFC 6749 4.4.2（grant_type=client_credentials・scope）")]
        [Basis("RFC 6749 2.3.1（client_secret_basic は HTTP Basic）")]
        public void ClientCredentials()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.ClientCredentialsGrantAsync(
                TokenEndpoint, "client01", "secret01", "read write").Result);

            AssertBasic(r.Item1);
            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.grant_type], Is.EqualTo(OAuth2AndOIDCConst.ClientCredentialsGrantType));
            Assert.That(form[OAuth2AndOIDCConst.scope], Is.EqualTo("read write"));
        }

        /// <summary>Resource Owner Password Credentials（RFC 6749 4.3）：Basic と username・password・scope。</summary>
        [Test]
        [Basis("RFC 6749 4.3.2（grant_type=password・username・password・scope）")]
        [Basis("RFC 6749 付録 B（UTF-8 にしてから URL エンコードする）")]
        public void ResourceOwnerPasswordCredentials()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.ResourceOwnerPasswordCredentialsGrantAsync(
                TokenEndpoint, "client01", "secret01", "user01", "p@ss&word", "openid").Result);

            AssertBasic(r.Item1);
            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.grant_type], Is.EqualTo(OAuth2AndOIDCConst.ResourceOwnerPasswordCredentialsGrantType));
            Assert.That(form["username"], Is.EqualTo("user01"));
            Assert.That(form["password"], Is.EqualTo("p@ss&word"), "記号も URL エンコードされて届く");
            Assert.That(form[OAuth2AndOIDCConst.scope], Is.EqualTo("openid"));
        }

        /// <summary>Refresh Token（RFC 6749 6）：Basic と grant_type・refresh_token。</summary>
        [Test]
        [Basis("RFC 6749 6（grant_type=refresh_token・refresh_token。クライアント認証をする）")]
        public void RefreshToken()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.UpdateAccessTokenByRefreshTokenAsync(
                TokenEndpoint, "client01", "secret01", "rt01").Result);

            AssertBasic(r.Item1);
            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.grant_type], Is.EqualTo(OAuth2AndOIDCConst.RefreshTokenGrantType));
            Assert.That(form[OAuth2AndOIDCConst.RefreshToken], Is.EqualTo("rt01"));
        }

        #endregion

        #region Revoke（RFC 7009）・Introspect（RFC 7662）

        /// <summary>Revoke / Introspect：Basic（既定）は Authorization ヘッダ、本文は token と token_type_hint。</summary>
        [Test]
        [Basis("RFC 7009 2.1（token と token_type_hint。クライアント認証は RFC 6749 2.3）")]
        [Basis("RFC 7662 2.1（token と token_type_hint）")]
        public void RevokeAndIntrospect_ClientSecretBasic()
        {
            Uri revoke = new Uri("https://as.example.com/revoke");
            Uri introspect = new Uri("https://as.example.com/introspect");

            foreach (Tuple<HttpRequestMessage, string> r in new Tuple<HttpRequestMessage, string>[]
            {
                Send(() => OAuth2AndOIDCClient.RevokeTokenAsync(revoke, "client01", "secret01", "at01", "access_token").Result),
                Send(() => OAuth2AndOIDCClient.IntrospectTokenAsync(introspect, "client01", "secret01", "at01", "access_token").Result)
            })
            {
                AssertBasic(r.Item1);
                Dictionary<string, string> form = Form(r.Item2);
                Assert.That(form[OAuth2AndOIDCConst.token], Is.EqualTo("at01"));
                Assert.That(form[OAuth2AndOIDCConst.token_type_hint], Is.EqualTo("access_token"));
                Assert.That(form.ContainsKey(OAuth2AndOIDCConst.client_secret), Is.False);
            }
        }

        /// <summary>Revoke / Introspect：client_secret_post は本文に client_id / client_secret。それ以外の方式は ArgumentException。</summary>
        [Test]
        [Basis("RFC 7009 2.1（token。クライアント認証は RFC 6749 2.3）")]
        [Basis("RFC 7662 2.1（token）")]
        [Basis("RFC 6749 2.3.1（本文に client_id・client_secret を載せてもよい）")]
        public void RevokeAndIntrospect_ClientSecretPost()
        {
            Uri revoke = new Uri("https://as.example.com/revoke");
            Uri introspect = new Uri("https://as.example.com/introspect");

            foreach (Tuple<HttpRequestMessage, string> r in new Tuple<HttpRequestMessage, string>[]
            {
                Send(() => OAuth2AndOIDCClient.RevokeTokenAsync(revoke, "client01", "secret01", "rt01", "refresh_token",
                    OAuth2AndOIDCEnum.AuthMethods.client_secret_post).Result),
                Send(() => OAuth2AndOIDCClient.IntrospectTokenAsync(introspect, "client01", "secret01", "rt01", "refresh_token",
                    OAuth2AndOIDCEnum.AuthMethods.client_secret_post).Result)
            })
            {
                Assert.That(r.Item1.Headers.Authorization, Is.Null);
                Dictionary<string, string> form = Form(r.Item2);
                Assert.That(form[OAuth2AndOIDCConst.client_id], Is.EqualTo("client01"));
                Assert.That(form[OAuth2AndOIDCConst.client_secret], Is.EqualTo("secret01"));
                Assert.That(form[OAuth2AndOIDCConst.token], Is.EqualTo("rt01"));
            }

            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                AssertArgumentException(() => OAuth2AndOIDCClient.RevokeTokenAsync(revoke, "client01", "secret01", "t", "h",
                    OAuth2AndOIDCEnum.AuthMethods.private_key_jwt).Wait());
                AssertArgumentException(() => OAuth2AndOIDCClient.IntrospectTokenAsync(introspect, "client01", "secret01", "t", "h",
                    OAuth2AndOIDCEnum.AuthMethods.tls_client_auth).Wait());
                Assert.That(http.Requests, Is.Empty, "送らない");
            }
        }

        #endregion

        #region 秘密を持たない公開クライアントの更新・取り消し（#768）

        /// <summary>更新（authMethod を受ける版）と取り消し（両方の版）を、指定した秘密と方式で送る</summary>
        private static Tuple<HttpRequestMessage, string>[] SendRefreshAndRevoke(string client_secret, OAuth2AndOIDCEnum.AuthMethods authMethod)
        {
            Uri revoke = new Uri("https://as.example.com/revoke");

            return new Tuple<HttpRequestMessage, string>[]
            {
                Send(() => OAuth2AndOIDCClient.UpdateAccessTokenByRefreshTokenAsync(
                    TokenEndpoint, "client01", client_secret, null, "rt01", authMethod).Result),
                Send(() => OAuth2AndOIDCClient.RevokeTokenAsync(
                    revoke, "client01", client_secret, null, "rt01", "refresh_token", authMethod).Result),
                Send(() => OAuth2AndOIDCClient.RevokeTokenAsync(
                    revoke, "client01", client_secret, "rt01", "refresh_token", authMethod).Result)
            };
        }

        /// <summary>
        /// 秘密が空（null も）で、方式が client_secret_basic・client_secret_post なら、更新・取り消しとも、
        /// 認証を付けず（Authorization ヘッダが無い）、本文に client_id だけを載せる（client_secret は無い）。
        /// 2026/12/11 までは、空の Basic のヘッダか、空の client_secret= を送っていた（#768）。
        /// </summary>
        [Test]
        [TestCase(OAuth2AndOIDCEnum.AuthMethods.client_secret_basic, "")]
        [TestCase(OAuth2AndOIDCEnum.AuthMethods.client_secret_basic, null)]
        [TestCase(OAuth2AndOIDCEnum.AuthMethods.client_secret_post, "")]
        [TestCase(OAuth2AndOIDCEnum.AuthMethods.client_secret_post, null)]
        [Basis("RFC 6749 2.3.1（秘密が空文字列なら client_secret を省いてよい）")]
        [Basis("RFC 6749 3.2.1（client_id で自身を示してよい）・6（grant_type=refresh_token・refresh_token）")]
        [Basis("RFC 7009 2.1（token と token_type_hint）・5（公開クライアントの要求は client_id を含む）")]
        [Basis("#768")]
        public void PublicClient_RefreshAndRevoke_ClientIdOnly(OAuth2AndOIDCEnum.AuthMethods authMethod, string client_secret)
        {
            Tuple<HttpRequestMessage, string>[] rs = SendRefreshAndRevoke(client_secret, authMethod);

            foreach (Tuple<HttpRequestMessage, string> r in rs)
            {
                Assert.That(r.Item1.Headers.Authorization, Is.Null, "認証のヘッダは付けない");
                Dictionary<string, string> form = Form(r.Item2);
                Assert.That(form[OAuth2AndOIDCConst.client_id], Is.EqualTo("client01"));
                Assert.That(form.ContainsKey(OAuth2AndOIDCConst.client_secret), Is.False, "client_secret は送らない");
                Assert.That(form.ContainsKey(OAuth2AndOIDCConst.client_assertion), Is.False);
            }

            Dictionary<string, string> refresh = Form(rs[0].Item2);
            Assert.That(refresh[OAuth2AndOIDCConst.grant_type], Is.EqualTo(OAuth2AndOIDCConst.RefreshTokenGrantType));
            Assert.That(refresh[OAuth2AndOIDCConst.RefreshToken], Is.EqualTo("rt01"));

            foreach (Tuple<HttpRequestMessage, string> r in new Tuple<HttpRequestMessage, string>[] { rs[1], rs[2] })
            {
                Dictionary<string, string> form = Form(r.Item2);
                Assert.That(form[OAuth2AndOIDCConst.token], Is.EqualTo("rt01"));
                Assert.That(form[OAuth2AndOIDCConst.token_type_hint], Is.EqualTo("refresh_token"));
            }
        }

        /// <summary>
        /// 秘密が在れば、更新・取り消しとも、今までどおり認証する（client_secret_basic はヘッダ、client_secret_post は本文）。
        /// </summary>
        [Test]
        [TestCase(OAuth2AndOIDCEnum.AuthMethods.client_secret_basic)]
        [TestCase(OAuth2AndOIDCEnum.AuthMethods.client_secret_post)]
        [Basis("RFC 6749 6（秘密を持つクライアントは認証する）・2.3.1（Basic か、本文の client_id・client_secret）")]
        [Basis("RFC 7009 2.1（クライアント認証は RFC 6749 2.3）")]
        public void ConfidentialClient_RefreshAndRevoke_Authenticated(OAuth2AndOIDCEnum.AuthMethods authMethod)
        {
            foreach (Tuple<HttpRequestMessage, string> r in SendRefreshAndRevoke("secret01", authMethod))
            {
                Dictionary<string, string> form = Form(r.Item2);
                if (authMethod == OAuth2AndOIDCEnum.AuthMethods.client_secret_basic)
                {
                    AssertBasic(r.Item1);
                    Assert.That(form.ContainsKey(OAuth2AndOIDCConst.client_secret), Is.False);
                }
                else
                {
                    Assert.That(r.Item1.Headers.Authorization, Is.Null);
                    Assert.That(form[OAuth2AndOIDCConst.client_id], Is.EqualTo("client01"));
                    Assert.That(form[OAuth2AndOIDCConst.client_secret], Is.EqualTo("secret01"));
                }
            }
        }

        /// <summary>公開クライアントとして送るとき、client_id が空（null も）なら、送らずに ArgumentNullException。</summary>
        [Test]
        [TestCase("")]
        [TestCase(null)]
        [Basis("RFC 7009 5（公開クライアントの要求は client_id を含む）")]
        [Basis("RFC 6749 4.1.3（認証しないクライアントは client_id が必須）")]
        public void PublicClient_EmptyClientId_NotSent(string client_id)
        {
            Uri revoke = new Uri("https://as.example.com/revoke");

            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                foreach (Action wait in new Action[]
                {
                    () => OAuth2AndOIDCClient.UpdateAccessTokenByRefreshTokenAsync(TokenEndpoint, client_id, "", null, "rt01",
                        OAuth2AndOIDCEnum.AuthMethods.client_secret_post).Wait(),
                    () => OAuth2AndOIDCClient.RevokeTokenAsync(revoke, client_id, "", null, "rt01", "refresh_token",
                        OAuth2AndOIDCEnum.AuthMethods.client_secret_basic).Wait(),
                    () => OAuth2AndOIDCClient.RevokeTokenAsync(revoke, client_id, "", "rt01", "refresh_token").Wait()
                })
                {
                    AggregateException ex = Assert.Throws<AggregateException>(() => wait());
                    Assert.That(ex.InnerException, Is.InstanceOf<ArgumentNullException>());
                }

                Assert.That(http.Requests, Is.Empty, "送らない");
            }
        }

        /// <summary>
        /// Basic だけの更新の版（authMethod を受けない）は、秘密が空でも Basic のヘッダ（client01: ）を付ける（変えていない）。
        /// </summary>
        [Test]
        [Basis("設計：OAuth2AndOIDCClient.UpdateAccessTokenByRefreshTokenAsync（Basic の版）の remarks（秘密が空でも Basic のヘッダを付ける。#768）")]
        public void RefreshBasicOnly_EmptySecret_Unchanged()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.UpdateAccessTokenByRefreshTokenAsync(
                TokenEndpoint, "client01", "", "rt01").Result);

            Assert.That(r.Item1.Headers.Authorization.Scheme, Is.EqualTo("Basic"));
            Assert.That(r.Item1.Headers.Authorization.Parameter,
                Is.EqualTo(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("client01:"))));
            Assert.That(Form(r.Item2).ContainsKey(OAuth2AndOIDCConst.client_id), Is.False);
        }

        /// <summary>
        /// Introspect は、秘密が空でも、公開クライアントの扱いをしない（client_secret_post なら空の client_secret= を送る）。
        /// </summary>
        [Test]
        [Observation("Introspect で秘密が空のときに送るものは、仕様で決まらない（呼ぶのは保護されたリソースで、認可を求める：RFC 7662 2.1）。今の振る舞いを写した（#768 で変えていない）")]
        public void Introspect_EmptySecret_NotPublicClient()
        {
            Uri introspect = new Uri("https://as.example.com/introspect");

            foreach (Tuple<HttpRequestMessage, string> r in new Tuple<HttpRequestMessage, string>[]
            {
                Send(() => OAuth2AndOIDCClient.IntrospectTokenAsync(introspect, "client01", "", null, "at01", "access_token",
                    OAuth2AndOIDCEnum.AuthMethods.client_secret_post).Result),
                Send(() => OAuth2AndOIDCClient.IntrospectTokenAsync(introspect, "client01", "", "at01", "access_token",
                    OAuth2AndOIDCEnum.AuthMethods.client_secret_post).Result)
            })
            {
                Dictionary<string, string> form = Form(r.Item2);
                Assert.That(form[OAuth2AndOIDCConst.client_id], Is.EqualTo("client01"));
                Assert.That(form[OAuth2AndOIDCConst.client_secret], Is.EqualTo(""));
            }
        }

        #endregion

        #region client_id が空のとき（#784）

        /// <summary>
        /// SetClientAuthentication を通らない版（クライアント認証を自分で組み立てる版）とデバイス フローは、client_id が空（null も）なら、送らずに ArgumentNullException（#784）。
        /// 2026/12/12 まで、Basic の版は Authorization ヘッダを付けずに、本文で送る版は空の client_id で送っていた。
        /// </summary>
        [Test]
        [TestCase("")]
        [TestCase(null)]
        [Basis("RFC 6749 2.3.1（client_secret_basic は client_id を user-id として送る。client_secret_post は client_id が必須）")]
        [Basis("RFC 8628 3.1・3.4（認証しないクライアントは client_id が必須）")]
        [Basis("設計：OAuth2AndOIDCClient の各版の remarks（client_id が空なら ArgumentNullException）")]
        [Basis("#784")]
        public void OldOverloads_EmptyClientId_NotSent(string client_id)
        {
            Uri revoke = new Uri("https://as.example.com/revoke");
            Uri introspect = new Uri("https://as.example.com/introspect");
            Uri device = new Uri("https://as.example.com/device");
            OAuth2AndOIDCEnum.AuthMethods basic = OAuth2AndOIDCEnum.AuthMethods.client_secret_basic;
            OAuth2AndOIDCEnum.AuthMethods post = OAuth2AndOIDCEnum.AuthMethods.client_secret_post;

            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                Dictionary<string, Action> calls = new Dictionary<string, Action>
                {
                    { "Code（Basic）", () => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(TokenEndpoint, client_id, "secret01", RedirectUri, "code01").Wait() },
                    { "Code（post）", () => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(TokenEndpoint, client_id, "secret01", RedirectUri, "code01", post).Wait() },
                    { "Code PKCE 公開（Basic）", () => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(TokenEndpoint, client_id, "", RedirectUri, "code01", "verifier01", basic).Wait() },
                    { "Code PKCE 公開（post）", () => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(TokenEndpoint, client_id, null, RedirectUri, "code01", "verifier01", post).Wait() },
                    { "ClientCredentials", () => OAuth2AndOIDCClient.ClientCredentialsGrantAsync(TokenEndpoint, client_id, "secret01", "scope01").Wait() },
                    { "ROPC", () => OAuth2AndOIDCClient.ResourceOwnerPasswordCredentialsGrantAsync(TokenEndpoint, client_id, "secret01", "user01", "pass01", "scope01").Wait() },
                    { "Refresh（Basic だけの版）", () => OAuth2AndOIDCClient.UpdateAccessTokenByRefreshTokenAsync(TokenEndpoint, client_id, "secret01", "rt01").Wait() },
                    { "Revoke（Basic）", () => OAuth2AndOIDCClient.RevokeTokenAsync(revoke, client_id, "secret01", "rt01", "refresh_token", basic).Wait() },
                    { "Revoke（post）", () => OAuth2AndOIDCClient.RevokeTokenAsync(revoke, client_id, "secret01", "rt01", "refresh_token", post).Wait() },
                    { "Introspect（Basic）", () => OAuth2AndOIDCClient.IntrospectTokenAsync(introspect, client_id, "secret01", "at01", "access_token", basic).Wait() },
                    { "Introspect（post）", () => OAuth2AndOIDCClient.IntrospectTokenAsync(introspect, client_id, "secret01", "at01", "access_token", post).Wait() },
                    { "CIBA（Basic）", () => OAuth2AndOIDCClient.GetAccessTokenByCibaAsync(TokenEndpoint, client_id, "secret01", "req01", basic).Wait() },
                    { "CIBA（post）", () => OAuth2AndOIDCClient.GetAccessTokenByCibaAsync(TokenEndpoint, client_id, "secret01", "req01", post).Wait() },
                    { "DeviceAuthZ", () => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(device, client_id).Wait() },
                    { "DeviceAuthZ（scope）", () => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(device, client_id, "openid").Wait() },
                    { "DeviceToken", () => OAuth2AndOIDCClient.GetAccessTokenByDeviceAuthZAsync(TokenEndpoint, client_id, "dc01").Wait() },
                };

                foreach (KeyValuePair<string, Action> call in calls)
                {
                    AggregateException ex = Assert.Throws<AggregateException>(() => call.Value(), call.Key);
                    Assert.That(ex.InnerException, Is.InstanceOf<ArgumentNullException>(), call.Key);
                    Assert.That(((ArgumentNullException)ex.InnerException).ParamName,
                        Is.EqualTo(call.Key.StartsWith("DeviceAuthZ") ? "clientId" : "client_id"), call.Key);
                }

                Assert.That(http.Requests, Is.Empty, "送らない");
            }
        }

        /// <summary>知らない方式は、client_id が空でも、今までどおり ArgumentException（方式の誤りを先に知らせる。#784）。</summary>
        [Test]
        [Basis("設計：OAuth2AndOIDCClient.GetAccessTokenByCodeAsync・RevokeTokenAsync・IntrospectTokenAsync・GetAccessTokenByCibaAsync（client_assertion を受けず、authMethod を受ける版）の実装（知らない方式は ArgumentException）")]
        [Basis("#784")]
        public void OldOverloads_UnknownMethod_EmptyClientId_ArgumentException()
        {
            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                // これらの版は、JWT の方式も tls_client_auth も受けない（SetClientAuthentication に寄せていない。#784）
                foreach (OAuth2AndOIDCEnum.AuthMethods m in new OAuth2AndOIDCEnum.AuthMethods[] {
                    OAuth2AndOIDCEnum.AuthMethods.private_key_jwt, OAuth2AndOIDCEnum.AuthMethods.tls_client_auth })
                {
                    foreach (Action wait in new Action[]
                    {
                        () => OAuth2AndOIDCClient.GetAccessTokenByCodeAsync(TokenEndpoint, "", "secret01", RedirectUri, "code01", m).Wait(),
                        () => OAuth2AndOIDCClient.IntrospectTokenAsync(new Uri("https://as.example.com/introspect"), "", "secret01", "at01", "access_token", m).Wait(),
                        () => OAuth2AndOIDCClient.GetAccessTokenByCibaAsync(TokenEndpoint, "", "secret01", "req01", m).Wait(),
                    })
                    {
                        AggregateException ex = Assert.Throws<AggregateException>(() => wait(), m.ToString());
                        Assert.That(ex.InnerException, Is.TypeOf<ArgumentException>(), m.ToString());
                    }
                }

                Assert.That(http.Requests, Is.Empty, "送らない");
            }
        }

        #endregion

        #region 拡張グラント（JWT Bearer・Device・CIBA）

        /// <summary>JWT Bearer（RFC 7523 2.1）：grant_type と assertion。クライアント認証は付けない。</summary>
        [Test]
        [Basis("RFC 7523 2.1（grant_type=urn:ietf:params:oauth:grant-type:jwt-bearer と assertion。クライアント認証は任意）")]
        public void JwtBearer()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.JwtBearerTokenFlowAsync(
                TokenEndpoint, "jwt01").Result);

            Assert.That(r.Item1.Headers.Authorization, Is.Null);
            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.grant_type], Is.EqualTo(OAuth2AndOIDCConst.JwtBearerTokenFlowGrantType));
            Assert.That(form[OAuth2AndOIDCConst.assertion], Is.EqualTo("jwt01"));
        }

        /// <summary>Device（RFC 8628）：認可要求は client_id だけ、Token 要求は grant_type・client_id・device_code。</summary>
        [Test]
        [Basis("RFC 8628 3.1（認可要求は client_id）・3.4（Token 要求は grant_type・device_code・client_id）")]
        public void DeviceAuthZ()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(
                new Uri("https://as.example.com/device"), "client01").Result);

            Assert.That(Form(r.Item2), Is.EqualTo(new Dictionary<string, string> { { OAuth2AndOIDCConst.client_id, "client01" } }));

            r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByDeviceAuthZAsync(TokenEndpoint, "client01", "device01").Result);

            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.grant_type], Is.EqualTo(OAuth2AndOIDCConst.DeviceAuthZGrantType));
            Assert.That(form[OAuth2AndOIDCConst.client_id], Is.EqualTo("client01"));
            Assert.That(form[OAuth2AndOIDCConst.device_code], Is.EqualTo("device01"));
        }

        /// <summary>Device（RFC 8628）：scope を受ける版は、認可要求に client_id と scope を載せる（#650）。</summary>
        [Test]
        [Basis("RFC 8628 3.1（認可要求の scope は任意。中身は RFC 6749 3.3）")]
        public void DeviceAuthZ_WithScope()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(
                new Uri("https://as.example.com/device"), "client01", "openid profile").Result);

            Assert.That(Form(r.Item2), Is.EqualTo(new Dictionary<string, string>
            {
                { OAuth2AndOIDCConst.client_id, "client01" },
                { OAuth2AndOIDCConst.scope, "openid profile" }
            }));
        }

        /// <summary>Device（RFC 8628）：scope が null・空なら、scope を受けない版と同じ本文（client_id だけ）になる（#650）。</summary>
        /// <param name="scope">scope</param>
        [TestCase(null)]
        [TestCase("")]
        [Basis("RFC 8628 3.1（scope は任意。送らなければ client_id だけ）")]
        public void DeviceAuthZ_WithoutScope(string scope)
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(
                new Uri("https://as.example.com/device"), "client01", scope).Result);

            Assert.That(Form(r.Item2), Is.EqualTo(new Dictionary<string, string> { { OAuth2AndOIDCConst.client_id, "client01" } }));
        }

        /// <summary>
        /// Device（RFC 8628）：クライアント認証の方式を受ける版は、認可要求・Token 要求の両方で、方式どおりに認証する（#810）。
        /// client_id は、方式が要求するとき（client_secret_post・tls_client_auth）だけ本文に載せる。
        /// </summary>
        [Test]
        [Basis("RFC 8628 3.1（認可要求は、RFC 6749 3.2.1 のクライアント認証を Token エンドポイントと同じ形で行う）")]
        [Basis("RFC 8628 3.4（client credentials を発行されたクライアントは、Token 要求で認証しなければならない）")]
        [Basis("RFC 6749 2.3.1（Basic・本文の client_id / client_secret）・RFC 7523 2.2（client_assertion）・RFC 8705 2（tls_client_auth は client_id）")]
        [Basis("#810")]
        public void DeviceAuthZ_ClientAuthentication()
        {
            Uri device = new Uri("https://as.example.com/device");

            // client_secret_basic：Authorization ヘッダ。本文に client_id を載せない
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(
                device, "client01", "secret01", null, "openid", OAuth2AndOIDCEnum.AuthMethods.client_secret_basic).Result);
            AssertBasic(r.Item1);
            Assert.That(Form(r.Item2), Is.EqualTo(new Dictionary<string, string> { { OAuth2AndOIDCConst.scope, "openid" } }));

            r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByDeviceAuthZAsync(
                TokenEndpoint, "client01", "secret01", null, "device01", OAuth2AndOIDCEnum.AuthMethods.client_secret_basic).Result);
            AssertBasic(r.Item1);
            Assert.That(Form(r.Item2), Is.EqualTo(new Dictionary<string, string>
            {
                { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.DeviceAuthZGrantType },
                { OAuth2AndOIDCConst.device_code, "device01" }
            }));

            // client_secret_post：本文に client_id・client_secret。scope が空なら載せない
            r = Send(() => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(
                device, "client01", "secret01", null, "", OAuth2AndOIDCEnum.AuthMethods.client_secret_post).Result);
            Assert.That(r.Item1.Headers.Authorization, Is.Null);
            Assert.That(Form(r.Item2), Is.EqualTo(new Dictionary<string, string>
            {
                { OAuth2AndOIDCConst.client_id, "client01" },
                { OAuth2AndOIDCConst.client_secret, "secret01" }
            }));

            r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByDeviceAuthZAsync(
                TokenEndpoint, "client01", "secret01", null, "device01", OAuth2AndOIDCEnum.AuthMethods.client_secret_post).Result);
            Assert.That(r.Item1.Headers.Authorization, Is.Null);
            Assert.That(Form(r.Item2), Is.EqualTo(new Dictionary<string, string>
            {
                { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.DeviceAuthZGrantType },
                { OAuth2AndOIDCConst.device_code, "device01" },
                { OAuth2AndOIDCConst.client_id, "client01" },
                { OAuth2AndOIDCConst.client_secret, "secret01" }
            }));

            // private_key_jwt（client_secret_jwt も送り方は同じ）：client_assertion_type・client_assertion。client_id は載せない
            foreach (OAuth2AndOIDCEnum.AuthMethods m in new OAuth2AndOIDCEnum.AuthMethods[] {
                OAuth2AndOIDCEnum.AuthMethods.private_key_jwt, OAuth2AndOIDCEnum.AuthMethods.client_secret_jwt })
            {
                r = Send(() => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(
                    device, "client01", null, "assertion01", "openid", m).Result);
                Assert.That(r.Item1.Headers.Authorization, Is.Null, m.ToString());
                Assert.That(Form(r.Item2), Is.EqualTo(new Dictionary<string, string>
                {
                    { OAuth2AndOIDCConst.scope, "openid" },
                    { OAuth2AndOIDCConst.client_assertion_type, OAuth2AndOIDCConst.JwtBearerClientAssertionType },
                    { OAuth2AndOIDCConst.client_assertion, "assertion01" }
                }), m.ToString());

                r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByDeviceAuthZAsync(
                    TokenEndpoint, "client01", null, "assertion01", "device01", m).Result);
                Assert.That(r.Item1.Headers.Authorization, Is.Null, m.ToString());
                Assert.That(Form(r.Item2), Is.EqualTo(new Dictionary<string, string>
                {
                    { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.DeviceAuthZGrantType },
                    { OAuth2AndOIDCConst.device_code, "device01" },
                    { OAuth2AndOIDCConst.client_assertion_type, OAuth2AndOIDCConst.JwtBearerClientAssertionType },
                    { OAuth2AndOIDCConst.client_assertion, "assertion01" }
                }), m.ToString());
            }

            // tls_client_auth：本文は client_id だけ（証明書は TLS の層）
            r = Send(() => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(
                device, "client01", null, null, null, OAuth2AndOIDCEnum.AuthMethods.tls_client_auth).Result);
            Assert.That(r.Item1.Headers.Authorization, Is.Null);
            Assert.That(Form(r.Item2), Is.EqualTo(new Dictionary<string, string> { { OAuth2AndOIDCConst.client_id, "client01" } }));

            r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByDeviceAuthZAsync(
                TokenEndpoint, "client01", null, null, "device01", OAuth2AndOIDCEnum.AuthMethods.tls_client_auth).Result);
            Assert.That(r.Item1.Headers.Authorization, Is.Null);
            Assert.That(Form(r.Item2), Is.EqualTo(new Dictionary<string, string>
            {
                { OAuth2AndOIDCConst.grant_type, OAuth2AndOIDCConst.DeviceAuthZGrantType },
                { OAuth2AndOIDCConst.device_code, "device01" },
                { OAuth2AndOIDCConst.client_id, "client01" }
            }));
        }

        /// <summary>
        /// Device（RFC 8628）：クライアント認証の方式を受ける版で、方式に必要な値が空なら送らずに ArgumentNullException、
        /// 知らない方式は ArgumentException（SetClientAuthentication の約束。#810）。
        /// </summary>
        [Test]
        [Basis("設計：OAuth2AndOIDCClient.SetClientAuthentication の remarks（空では認証として成り立たない値は、送る前に ArgumentNullException。知らない方式は ArgumentException）")]
        [Basis("#810")]
        public void DeviceAuthZ_ClientAuthentication_Invalid()
        {
            Uri device = new Uri("https://as.example.com/device");

            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                Dictionary<string, Tuple<Action, string>> calls = new Dictionary<string, Tuple<Action, string>>
                {
                    { "認可（Basic・client_id が空）", Tuple.Create<Action, string>(() => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(device, "", "secret01", null, null, OAuth2AndOIDCEnum.AuthMethods.client_secret_basic).Wait(), "client_id") },
                    { "認可（post・client_id が null）", Tuple.Create<Action, string>(() => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(device, null, "secret01", null, null, OAuth2AndOIDCEnum.AuthMethods.client_secret_post).Wait(), "client_id") },
                    { "認可（tls・client_id が空）", Tuple.Create<Action, string>(() => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(device, "", null, null, null, OAuth2AndOIDCEnum.AuthMethods.tls_client_auth).Wait(), "client_id") },
                    { "認可（private_key_jwt・client_assertion が空）", Tuple.Create<Action, string>(() => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(device, "client01", null, "", null, OAuth2AndOIDCEnum.AuthMethods.private_key_jwt).Wait(), "client_assertion") },
                    { "Token（Basic・client_id が空）", Tuple.Create<Action, string>(() => OAuth2AndOIDCClient.GetAccessTokenByDeviceAuthZAsync(TokenEndpoint, "", "secret01", null, "dc01", OAuth2AndOIDCEnum.AuthMethods.client_secret_basic).Wait(), "client_id") },
                    { "Token（client_secret_jwt・client_assertion が null）", Tuple.Create<Action, string>(() => OAuth2AndOIDCClient.GetAccessTokenByDeviceAuthZAsync(TokenEndpoint, "client01", null, null, "dc01", OAuth2AndOIDCEnum.AuthMethods.client_secret_jwt).Wait(), "client_assertion") },
                };

                foreach (KeyValuePair<string, Tuple<Action, string>> call in calls)
                {
                    AggregateException ex = Assert.Throws<AggregateException>(() => call.Value.Item1(), call.Key);
                    Assert.That(ex.InnerException, Is.InstanceOf<ArgumentNullException>(), call.Key);
                    Assert.That(((ArgumentNullException)ex.InnerException).ParamName, Is.EqualTo(call.Value.Item2), call.Key);
                }

                OAuth2AndOIDCEnum.AuthMethods unknown = (OAuth2AndOIDCEnum.AuthMethods)999;
                AggregateException ex1 = Assert.Throws<AggregateException>(() => OAuth2AndOIDCClient.DeviceAuthZRequestAsync(
                    device, "client01", "secret01", "assertion01", null, unknown).Wait());
                Assert.That(ex1.InnerException, Is.TypeOf<ArgumentException>());
                AggregateException ex2 = Assert.Throws<AggregateException>(() => OAuth2AndOIDCClient.GetAccessTokenByDeviceAuthZAsync(
                    TokenEndpoint, "client01", "secret01", "assertion01", "dc01", unknown).Wait());
                Assert.That(ex2.InnerException, Is.TypeOf<ArgumentException>());

                Assert.That(http.Requests, Is.Empty, "送らない");
            }
        }

        /// <summary>
        /// CIBA の認可要求（Request Object を送る版）：client_secret_post は本文に client_id / client_secret を載せ、
        /// Basic（既定）は client_id を本文に載せない（CIBA Core 7.1.1）。
        /// </summary>
        [Test]
        [Basis("CIBA Core 7.1.1（Request Object は request で送り、JWT の外には、クライアント認証の方式が要求するパラメタしか置かない）")]
        public void CibaAuthZRequest_RequestObject()
        {
            Uri ciba = new Uri("https://as.example.com/bc-authorize");

            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.CibaAuthZRequestAsync(ciba, "ro01", "client01", "secret01").Result);
            AssertBasic(r.Item1);
            Assert.That(Form(r.Item2), Is.EqualTo(new Dictionary<string, string> { { OAuth2AndOIDCConst.request, "ro01" } }));

            r = Send(() => OAuth2AndOIDCClient.CibaAuthZRequestAsync(ciba, "ro01", "client01", "secret01",
                OAuth2AndOIDCEnum.AuthMethods.client_secret_post).Result);
            Assert.That(r.Item1.Headers.Authorization, Is.Null);
            Assert.That(Form(r.Item2)[OAuth2AndOIDCConst.client_secret], Is.EqualTo("secret01"));
        }

        /// <summary>CIBA の Token 要求（client_assertion を受けない版）：client_secret_post は本文に資格情報。</summary>
        [Test]
        [Basis("CIBA Core 10.1（grant_type=urn:openid:params:grant-type:ciba と auth_req_id）")]
        [Basis("RFC 6749 2.3.1（本文に client_id・client_secret を載せてもよい）")]
        public void CibaToken_ClientSecretPost()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.GetAccessTokenByCibaAsync(
                TokenEndpoint, "client01", "secret01", "req01", OAuth2AndOIDCEnum.AuthMethods.client_secret_post).Result);

            Assert.That(r.Item1.Headers.Authorization, Is.Null);
            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.grant_type], Is.EqualTo(OAuth2AndOIDCConst.CibaGrantType));
            Assert.That(form[OAuth2AndOIDCConst.auth_req_id], Is.EqualTo("req01"));
            Assert.That(form[OAuth2AndOIDCConst.client_id], Is.EqualTo("client01"));
            Assert.That(form[OAuth2AndOIDCConst.client_secret], Is.EqualTo("secret01"));
        }

        #endregion

        #region Request Object の預け先・PAR（RFC 9126）

        /// <summary>Request Object の預け先（RFC 9101 5.2.1 の例）：生の本文として POST する。</summary>
        [Test]
        [Observation("RFC 9101 5.2.1 は、認可サーバが用意した URL へ POST する形を例として挙げるだけで、登録の方式・形式は範囲外（今の振る舞いを写した）")]
        public void RegisterRequestObject()
        {
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.RegisterRequestObjectAsync(
                new Uri("https://as.example.com/ros"), "eyJ.ro.01").Result);

            Assert.That(r.Item1.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(r.Item2, Is.EqualTo("eyJ.ro.01"));
        }

        /// <summary>
        /// PAR：Request Object を request に載せ、client_id は方式に依らず本文に載せる（RFC 9126 2.1）。
        /// private_key_jwt は client_assertion、client_secret_post は client_secret。
        /// </summary>
        [Test]
        [Basis("RFC 9126 2.1（client_id は認可要求の必須パラメタなので、PAR でも必須。クライアント認証は Token エンドポイントと同じ）")]
        [Basis("RFC 9126 3（request パラメタで Request Object を送れる）")]
        public void PushAuthorizationRequest()
        {
            Uri par = new Uri("https://as.example.com/par");

            // Request Object・Basic（既定）
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.PushAuthorizationRequestAsync(
                par, "ro01", "client01", "secret01").Result);
            AssertBasic(r.Item1);
            Dictionary<string, string> form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.request], Is.EqualTo("ro01"));
            Assert.That(form[OAuth2AndOIDCConst.client_id], Is.EqualTo("client01"), "Basic でも client_id を本文に載せる");

            // Request Object・private_key_jwt
            r = Send(() => OAuth2AndOIDCClient.PushAuthorizationRequestAsync(
                par, "ro01", "client01", null, "assertion01", OAuth2AndOIDCEnum.AuthMethods.private_key_jwt).Result);
            Assert.That(r.Item1.Headers.Authorization, Is.Null);
            form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.client_assertion], Is.EqualTo("assertion01"));
            Assert.That(form[OAuth2AndOIDCConst.client_assertion_type], Is.EqualTo(OAuth2AndOIDCConst.JwtBearerClientAssertionType));

            // パラメタ・client_secret_post（引数の Dictionary は変えない）
            Dictionary<string, string> p = new Dictionary<string, string>
            {
                { OAuth2AndOIDCConst.response_type, "code" }, { OAuth2AndOIDCConst.scope, "openid" }
            };
            r = Send(() => OAuth2AndOIDCClient.PushAuthorizationRequestAsync(
                par, p, "client01", "secret01", OAuth2AndOIDCEnum.AuthMethods.client_secret_post).Result);
            form = Form(r.Item2);
            Assert.That(form[OAuth2AndOIDCConst.response_type], Is.EqualTo("code"));
            Assert.That(form[OAuth2AndOIDCConst.client_secret], Is.EqualTo("secret01"));
            Assert.That(p.Count, Is.EqualTo(2), "引数の Dictionary は変えない");

            // 知らない方式は ArgumentException
            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                AssertArgumentException(() => OAuth2AndOIDCClient.PushAuthorizationRequestAsync(
                    par, p, "client01", "secret01", (OAuth2AndOIDCEnum.AuthMethods)(-1)).Wait());
                Assert.That(http.Requests, Is.Empty);
            }
        }

        #endregion

        #region UserInfo・Registration Endpoint・SendAsync

        /// <summary>UserInfo（OIDC Core 5.3）：GET と Bearer。</summary>
        [Test]
        [Basis("OIDC Core 5.3.1（アクセス トークンは Bearer で送る。GET を推奨）")]
        public void GetUserInfo()
        {
            Uri userInfo = new Uri("https://op.example.com/userinfo");
            Tuple<HttpRequestMessage, string> r = Send(() => OAuth2AndOIDCClient.GetUserInfoAsync(userInfo, "at01").Result);

            Assert.That(r.Item1.Method, Is.EqualTo(HttpMethod.Get));
            Assert.That(r.Item1.RequestUri, Is.EqualTo(userInfo));
            Assert.That(r.Item1.Headers.Authorization.Scheme, Is.EqualTo("Bearer"));
            Assert.That(r.Item1.Headers.Authorization.Parameter, Is.EqualTo("at01"));
        }

        /// <summary>GetRegistrationEndpointAsync：discovery の registration_endpoint。無い・文字列でない・JSON でないなら空文字。</summary>
        [TestCase("{\"registration_endpoint\":\"https://op.example.com/register\"}", ExpectedResult = "https://op.example.com/register")]
        [TestCase("{\"issuer\":\"https://op.example.com\"}", ExpectedResult = "")]
        [TestCase("{\"registration_endpoint\":1}", ExpectedResult = "")]
        [TestCase("[]", ExpectedResult = "")]
        [TestCase("not json", ExpectedResult = "")]
        public string GetRegistrationEndpoint(string discovery)
        {
            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, discovery)))
            {
#pragma warning disable CS0618 // [Obsolete] にした版の、振る舞いを変えていないことを確かめる（#812）
                return OAuth2AndOIDCClient.GetRegistrationEndpointAsync(
                    new Uri("https://op.example.com/.well-known/openid-configuration")).Result;
#pragma warning restore CS0618
            }
        }

        /// <summary>SendAsync：同じ HttpClient で送り、応答をそのまま返す。null は ArgumentNullException。</summary>
        [Test]
        public void SendAsync()
        {
            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.Accepted, "{}")))
            {
                HttpResponseMessage res = OAuth2AndOIDCClient.SendAsync(
                    new HttpRequestMessage(HttpMethod.Delete, "https://as.example.com/x")).Result;

                Assert.That(res.StatusCode, Is.EqualTo(HttpStatusCode.Accepted), "状態コードを見られる");
                Assert.That(http.Requests[0].Item1.Method, Is.EqualTo(HttpMethod.Delete));

                AggregateException ex = Assert.Throws<AggregateException>(() => OAuth2AndOIDCClient.SendAsync(null).Wait());
                Assert.That(ex.InnerException, Is.InstanceOf<ArgumentNullException>());
            }
        }

        /// <summary>HttpClient が無いとき、公開情報の取得（GetJwkSetAsync）は例外にせず空文字。</summary>
        [Test]
        public void GetJwkSet_NoHttpClient()
        {
            HttpClient original = OAuth2AndOIDCClient.HttpClient;

            try
            {
                OAuth2AndOIDCClient.HttpClient = null;
                Assert.That(OAuth2AndOIDCClient.GetJwkSetAsync(new Uri("https://op.example.com/jwks")).Result, Is.Empty);
            }
            finally
            {
                OAuth2AndOIDCClient.HttpClient = original;
            }
        }

        #endregion
    }
}
