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
//* クラス名        ：CmnClientParamsTests
//* クラス日本語名  ：相手（OP / IdP）の値を設定から読む版の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成
//*  2026/10/22  玄人 幸道         各プロパティが対応するキーを読むことのテストを足した（カバレッジの拡充）
//*  2026/10/30  玄人 幸道         期待値の根拠（Basis）を付けた（#640）
//*  2026/11/05  玄人 幸道         AccessToken.Verify（設定を読む版）が、設定の client_id で aud を確かめることのテストを足した（#655）
//*  2026/11/05  玄人 幸道         文字列でない aud・空・両方の設定・空白だけの設定のケースを足し、根拠を設計と RFC 7519 4.1.3 にした（#655 のレビュー）
//*  2026/11/05  玄人 幸道         読めない ClientIDs を断ること、IdToken・ResponseObject の aud の判定のテストを足した（#655 の 2 回目のレビュー）
//*  2026/11/06  玄人 幸道         改名した設定キーの読み方（SpRp_Issuer は改名前の名前も読み、SpRp_JwkSetUri・SpRp_RequestObjectRegUri・
//*                                SpRp_AuthRequestPushUri は読まない）と、改名前の名前が残っている設定の検出のテストを足した。
//*                                Properties_ReadTheirKeys の Isser を、新しい名前（SpRp_Issuer）で確かめるようにした。
//*                                RemoteJwkSetStore_ReadsConfig は、JWK Set の URL を SpRp_JwkSetUri で渡すようにした（改名前の名前を読まなくしたため。#666）
//*  2026/11/14  玄人 幸道         SpRp_Saml2SpEntityId の読み方（在れば Audience に照合する）のテストと、キーの対応を足した（#693）
//*  2026/12/07  玄人 幸道         JWK Set から kid で引いた 2048 ビットより短い RSA の鍵を、CmnJwtToken.Verify が使わないことのテストを足した（#754）
//*  2026/12/12  玄人 幸道         設定を読む Verify（IdToken・ResponseObject・AccessToken）が、期待する iss が空なら断ることのテストを足した（#779）
//*  2026/12/15  玄人 幸道         設定を読む Verify（IdToken・ResponseObject・AccessToken）も、nbf が在れば確かめることのテストを足した（#803）
//*  2026/12/15  玄人 幸道         短い鍵の JWS を、部品の署名器ではなく ShortRsaKeyJws で作るようにした（署名器が短い鍵を断るようになった。#816）
//*  2026/12/17  玄人 幸道         設定を読む IdToken.Verify が、aud の値がすべて設定の client_id でなければ断ることのテストを足した（ResponseObject は含めば通す。#804）
//*  2026/12/17  玄人 幸道         AccessToken.Verify（設定を読む版）が、OAuth2AndOidcRequireAtJwt で typ（at+jwt）を確かめるテストを足した（#805）
//*  2026/12/17  玄人 幸道         OAuth2AndOIDCClient が、OAuth2AndOidcRequireHttps で送り先の URL が https かを確かめるテストを足した（#806）
//*  2026/12/17  玄人 幸道         同じ設定で、鍵の取得（GetJwkSetAsync）も確かめることを足した（#811）
//*  2026/12/21  玄人 幸道         bool を返す AccessToken.Verify を Obsolete にしたので、警告（CS0618）を抑えた（振る舞いは従来どおり確かめる。#851）
//*  2026/12/31  玄人 幸道         JWK Set から検証鍵を kid と alg で選ぶテスト（CmnJwtToken_SelectsJwkByKidAndAlg）を追加（#884）
//*  2027/01/01  玄人 幸道         CmnJwtToken.Verify が、ヘッダの jwk を検証の鍵に使わないことのテストを足した（#878）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;
using System.Xml;

using Newtonsoft.Json.Linq;

using NUnit.Framework;

using TestCommon;

#if NETCOREAPP
using Microsoft.Extensions.Configuration;

using Touryo.Infrastructure.Public.Util;
#endif

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Framework.Exceptions;
using Touryo.Infrastructure.Public.Security.Jwt;

// bool を返す AccessToken.Verify（Obsolete。#851）の振る舞いも、従来どおり確かめる
#pragma warning disable CS0618

namespace TestFramework.Authentication
{
    /// <summary>相手（OP / IdP）の値を設定（CmnClientParams）から読む版の単体テスト</summary>
    /// <remarks>
    /// 設定が空なら、設定を読む版は何もせずに null（検証は NoKey）を返す。通信もしない。
    /// 値を入れた確認は、構成を差し替えられる net10.0 だけで行う（net48 の AppSettings は実行中に書き換えられない）。
    /// </remarks>
    [TestFixture]
    public class CmnClientParamsTests
    {
        /// <summary>設定が空なら、どの版も null / NoKey を返し、通信しない。</summary>
        [Test]
        [Basis("設計：SAML2Client.VerifyResponseWithReason（設定の版）の remarks（SpRp_RsaCerFilePath が空なら NoKey）")]
        [Basis("設計：RemoteJwkSetStore・SAML2Metadata の remarks（引けなければ null を返し、例外にしない）")]
        public void EmptyConfig_ReturnsNothing()
        {
            using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
            {
                Assert.That(RemoteJwkSetStore.GetJwkAsync("kid01").Result, Is.Null);
                Assert.That(RemoteJwkSetStore.GetJwkByDiscoveryAsync("kid01").Result, Is.Null);
                Assert.That(SAML2Metadata.GetAsync().Result, Is.Null);
                Assert.That(http.Requests.Count, Is.EqualTo(0), "通信しない");
            }

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, "dummy", "", "", "");
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.NoKey));
            Assert.That(r.IsValid, Is.False);
        }

        /// <summary>改名した設定キーの表（新しい名前 → 改名前の名前。#666）。表は読み取り専用。</summary>
        [Test]
        [Basis("設計：CmnClientParams.RenamedKeys の remarks（改名した設定キーの表）")]
        [Basis("#666")]
        public void RenamedKeys_Table()
        {
            Assert.That(CmnClientParams.RenamedKeys, Is.EquivalentTo(new Dictionary<string, string>
            {
                { "SpRp_Issuer", "SpRp_Isser" },
            }), "改名前の名前も読むのは SpRp_Issuer だけ（URL の 3 つは読まない）");

            Assert.Throws<NotSupportedException>(
                () => ((IDictionary<string, string>)CmnClientParams.RenamedKeys).Add("x", "y"), "読み取り専用");
        }

#if NETCOREAPP
        /// <summary>構成を差し替えて、テストの後で空に戻す</summary>
        private static void WithConfig(Dictionary<string, string> appSettings, Action action)
        {
            Dictionary<string, string> values = new Dictionary<string, string>();

            foreach (KeyValuePair<string, string> kv in appSettings)
            {
                values.Add("appSettings:" + kv.Key, kv.Value);
            }

            try
            {
                GetConfigParameter.InitConfiguration(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
                action();
            }
            finally
            {
                GetConfigParameter.InitConfiguration(
                    new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>()).Build());
            }
        }

        /// <summary>
        /// RemoteJwkSetStore：SpRp_JwkSetUri / SpRp_DiscoveryUri ＋ SpRp_Isser を読む。
        /// SpRp_Isser は改名前の名前（SpRp_Issuer が空なら読む）。JwkSetUri（改名前の名前）は読まないので、SpRp_JwkSetUri で渡す（#666）。
        /// </summary>
        [Test]
        [Basis("設計：RemoteJwkSetStore.GetJwkAsync(kid)・GetJwkByDiscoveryAsync(kid) の remarks（JwkSetUri・SpRp_DiscoveryUri・SpRp_Isser を渡す）")]
        public void RemoteJwkSetStore_ReadsConfig()
        {
            JObject jwk;
            using (RSA rsa = RSA.Create(2048))
            {
                jwk = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(rsa.ExportParameters(false)));
            }
            string kid = (string)jwk["kid"];
            string jwks = new JObject(new JProperty("keys", new JArray(jwk))).ToString();

            RemoteJwkSetStore.Clear();

            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_JwkSetUri", "https://op.example.com/jwks" },
                { "SpRp_DiscoveryUri", "https://op.example.com/.well-known/openid-configuration" },
                { "SpRp_Isser", "https://op.example.com" }
            }, () =>
            {
                using (StubHttp http = new StubHttp((req, body) => req.RequestUri.AbsolutePath.EndsWith("/jwks")
                    ? StubHttp.Json(HttpStatusCode.OK, jwks)
                    : StubHttp.Json(HttpStatusCode.OK,
                        "{\"issuer\":\"https://op.example.com\",\"jwks_uri\":\"https://op.example.com/jwks\"}")))
                {
                    Assert.That(RemoteJwkSetStore.GetJwkAsync(kid).Result, Is.Not.Null);
                    Assert.That(RemoteJwkSetStore.GetJwkByDiscoveryAsync(kid).Result, Is.Not.Null);
                }
            });

            RemoteJwkSetStore.Clear();
        }

        /// <summary>
        /// SAML2Metadata.GetAsync()：SpRp_Saml2MetadataUri ＋ SpRp_Saml2EntityId を読む。
        /// VerifyResponseWithReason（設定の版）：SpRp_RsaCerFilePath ＋ SpRp_Saml2EntityId ＋ SpRp_Saml2AcsUri を読む。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Metadata.GetAsync()・SAML2Client.VerifyResponseWithReason（設定の版）の remarks（読む設定の表）")]
        public void Saml2_ReadsConfig()
        {
            SAML2Metadata.Clear();

            string metadata = SAML2Bindings.CreateMetadata(SAML2BindingsTests.Issuer, "MIIB",
                new SAML2Enum.NameIDFormat[] { SAML2Enum.NameIDFormat.Unspecified },
                "https://idp.example.com/sso", "https://idp.example.com/sso").OuterXml;

            XmlDocument res = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true);
            string id = SAML2Bindings.GetIdInResponse(res, SAML2Bindings.CreateNamespaceManager(res));
            string saml = SAML2Bindings.EncodeAndSignPost(res.OuterXml, id, TestCertificates.RsaPrivateKey());

            Dictionary<string, string> config = new Dictionary<string, string>
            {
                { "SpRp_Saml2MetadataUri", "https://idp.example.com/samlmetadata" },
                { "SpRp_Saml2EntityId", SAML2BindingsTests.Issuer },
                { "SpRp_Saml2AcsUri", SAML2BindingsTests.Recipient },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer }
            };

            WithConfig(config, () =>
            {
                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, metadata)))
                {
                    SAML2Metadata md = SAML2Metadata.GetAsync().Result;
                    Assert.That(md, Is.Not.Null);
                    Assert.That(md.EntityId, Is.EqualTo(SAML2BindingsTests.Issuer));
                }

                SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, saml, SAML2BindingsTests.InResponseTo, "", "");
                Assert.That(r.IsValid, Is.True, r.ReasonDescription);
                Assert.That(r.AudienceMatched, Is.True, "ACS を照合した");
            });

            config["SpRp_Saml2AcsUri"] = "https://other.example.com/acs";
            WithConfig(config, () =>
            {
                Assert.That(SAML2Client.VerifyResponseWithReason(null, saml, "", "", "").Reason,
                    Is.EqualTo(SAML2VerifyResult.Reasons.AudienceMismatch));
            });

            SAML2Metadata.Clear();
        }

        /// <summary>
        /// VerifyResponseWithReason（設定の版）：SpRp_Saml2SpEntityId が在れば、Audience をそれと照合する（#693）。
        /// 無ければ、従来どおり SpRp_Saml2AcsUri と照合する。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.VerifyResponseWithReason（設定の版）の remarks（SpRp_Saml2SpEntityId が在れば Audience に照合する。空なら SpRp_Saml2AcsUri）")]
        [Basis("SAML 2.0 Profiles 4.1.4.2（Audience は SP の一意の識別子）")]
        public void Saml2_ReadsSpEntityId()
        {
            const string spEntityId = "http://sp.example.com/";
            RSA idp = TestCertificates.RsaPrivateKey();

            // Audience に SP の entityID を入れた応答と、従来の応答（Audience に ACS URL）
            string toEntityId = SAML2Client.CreatePostResponse(SAML2BindingsTests.Issuer, SAML2BindingsTests.Recipient, spEntityId,
                "req01", SAML2Enum.StatusCode.Success, "user01", SAML2Enum.NameIDFormat.Persistent,
                SAML2Enum.AuthnContextClassRef.Unspecified, 3600, null, idp);
            string toAcs = SAML2Client.CreatePostResponse(SAML2BindingsTests.Issuer, SAML2BindingsTests.Recipient,
                "req01", SAML2Enum.StatusCode.Success, "user01", SAML2Enum.NameIDFormat.Persistent,
                SAML2Enum.AuthnContextClassRef.Unspecified, 3600, null, idp);

            Dictionary<string, string> config = new Dictionary<string, string>
            {
                { "SpRp_Saml2EntityId", SAML2BindingsTests.Issuer },
                { "SpRp_Saml2AcsUri", SAML2BindingsTests.Recipient },
                { "SpRp_Saml2SpEntityId", spEntityId },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer }
            };

            WithConfig(config, () =>
            {
                SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, toEntityId, "req01", "", "");
                Assert.That(r.IsValid, Is.True, r.ReasonDescription);
                Assert.That(r.RecipientMatched, Is.True, "Recipient は ACS URL と照合する");
                Assert.That(SAML2Client.VerifyResponseWithReason(null, toAcs, "req01", "", "").Reason,
                    Is.EqualTo(SAML2VerifyResult.Reasons.AudienceMismatch), "entityID が在れば、ACS URL の Audience は通さない");
            });

            config["SpRp_Saml2SpEntityId"] = "";
            WithConfig(config, () =>
            {
                Assert.That(SAML2Client.VerifyResponseWithReason(null, toAcs, "req01", "", "").IsValid, Is.True, "空なら従来どおり");
                Assert.That(SAML2Client.VerifyResponseWithReason(null, toEntityId, "req01", "", "").Reason,
                    Is.EqualTo(SAML2VerifyResult.Reasons.AudienceMismatch), "空なら ACS URL と照合する");
            });
        }

        /// <summary>各プロパティは、対応する SpRp_* のキーを読む（キー名の取り違えが無いこと）。</summary>
        [Test]
        public void Properties_ReadTheirKeys()
        {
            Dictionary<string, Func<string>> props = new Dictionary<string, Func<string>>
            {
                { "SpRp_Issuer", () => CmnClientParams.Isser },
                { "SpRp_AuthRequestUri", () => CmnClientParams.SpRp_AuthRequestUri },
                { "SpRp_TokenRequestUri", () => CmnClientParams.SpRp_TokenRequestUri },
                { "SpRp_UserInfoUri", () => CmnClientParams.SpRp_UserInfoUri },
                { "SpRp_RedirectUri", () => CmnClientParams.SpRp_RedirectUri },
                { "SpRp_DiscoveryUri", () => CmnClientParams.SpRp_DiscoveryUri },
                { "SpRp_Saml2MetadataUri", () => CmnClientParams.SpRp_Saml2MetadataUri },
                { "SpRp_Saml2EntityId", () => CmnClientParams.SpRp_Saml2EntityId },
                { "SpRp_Saml2AcsUri", () => CmnClientParams.SpRp_Saml2AcsUri },
                { "SpRp_Saml2SpEntityId", () => CmnClientParams.SpRp_Saml2SpEntityId },
                { "SpRp_RsaCerFilePath", () => CmnClientParams.RsaCerFilePath },
                { "SpRp_EcdsaCerFilePath", () => CmnClientParams.EcdsaCerFilePath },
                { "SpRp_RsaPfxPassword", () => CmnClientParams.RsaPfxPassword },
                { "SpRp_RsaPfxFilePath", () => CmnClientParams.RsaPfxFilePath },
                { "SpRp_EcdsaPfxPassword", () => CmnClientParams.EcdsaPfxPassword },
                { "SpRp_EcdsaPfxFilePath", () => CmnClientParams.EcdsaPfxFilePath },
                { "SpRp_ClientCertPfxPassword", () => CmnClientParams.ClientCertPfxPassword },
                { "SpRp_ClientCertPfxFilePath", () => CmnClientParams.ClientCertPfxFilePath }
            };

            // 値はキー名そのものにする（違うキーを読んでいれば、別の値になる）。
            Dictionary<string, string> config = new Dictionary<string, string>();
            foreach (string key in props.Keys)
            {
                config.Add(key, "value-of-" + key);
            }

            WithConfig(config, () =>
            {
                foreach (KeyValuePair<string, Func<string>> p in props)
                {
                    Assert.That(p.Value(), Is.EqualTo("value-of-" + p.Key), p.Key);
                }
            });
        }

        /// <summary>
        /// AccessToken.Verify（設定を読む版）：設定の client_id（OAuth2AndOidcClientID / OAuth2AndOidcClientIDs）が在れば、
        /// aud がそのいずれかを含むものだけを通す（#655）。
        /// </summary>
        [Test]
        [Basis("設計：AccessToken.Verify（設定を読む版）の remarks（設定の client_id で aud を確かめる。IdToken の設定を読む版と同じ判定）")]
        [Basis("RFC 7519 4.1.3（aud は StringOrURI か、その配列。自分を含まなければ断る）")]
        [Basis("#655")]
        public void AccessToken_VerifyAudBySettings()
        {
            const string iss = "https://as.example.com";
            JWS_RS256_Param signer = new JWS_RS256_Param(TestCertificates.RsaPrivateKey().ExportParameters(true));

            Func<JToken, string> create = aud =>
            {
                JObject p = new JObject
                {
                    [OAuth2AndOIDCConst.iss] = iss,
                    [OAuth2AndOIDCConst.sub] = "user01",
                    [OAuth2AndOIDCConst.exp] = DateTimeOffset.Now.ToUnixTimeSeconds() + 300,
                };
                if (aud != null)
                {
                    p[OAuth2AndOIDCConst.aud] = aud;
                }
                return signer.Create(p.ToString(Newtonsoft.Json.Formatting.None));
            };

            Func<string, bool> verify = at =>
            {
                string sub; List<string> roles; List<string> scopes; JObject jobj;
                return AccessToken.Verify(at, out sub, out roles, out scopes, out jobj);
            };

            // 受け付けるクライアントを ClientIDs に並べる（リソース サーバの使い方）
            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Isser", iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientIDs:0", "client01" },
                { "OAuth2AndOidcClientIDs:1", "client02" },
            }, () =>
            {
                Assert.That(verify(create("client01")), Is.True, "ClientIDs に在る");
                Assert.That(verify(create(new JArray("rs01", "client02"))), Is.True, "配列が ClientIDs の 1 つを含む");
                Assert.That(verify(create("client03")), Is.False, "ClientIDs に無い");
                Assert.That(verify(create(new JArray("rs01", "client03"))), Is.False, "配列が ClientIDs を含まない");
                Assert.That(verify(create(null)), Is.False, "aud が無い");
                Assert.That(verify(create("")), Is.False, "aud が空");
                Assert.That(verify(create(new JArray())), Is.False, "aud が空の配列");

                // 文字列でない aud は、例外にせず false（ContainsAud。#655 のレビュー）
                Assert.That(verify(create(new JValue(1))), Is.False, "aud が数値");
                Assert.That(verify(create(new JObject { ["x"] = "client01" })), Is.False, "aud がオブジェクト");
                JArray nested = new JArray();
                nested.Add(new JArray("client01")); // new JArray(new JArray(...)) は中身を写すので、入れ子にならない
                Assert.That(verify(create(nested)), Is.False, "aud が入れ子の配列");
                Assert.That(verify(create(new JArray("client01", 1))), Is.False, "aud の配列に文字列でない要素");
            });

            // ClientID と ClientIDs の両方（合わせて受ける）
            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Isser", iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientID", "client01" },
                { "OAuth2AndOidcClientIDs:0", "client02" },
            }, () =>
            {
                Assert.That(verify(create("client01")), Is.True, "ClientID と一致");
                Assert.That(verify(create("client02")), Is.True, "ClientIDs と一致");
                Assert.That(verify(create("client03")), Is.False, "どちらとも違う");
            });

            // ClientIDs が空白・空文字だけなら、ClientID だけで判定する
            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Isser", iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientID", "client01" },
                { "OAuth2AndOidcClientIDs:0", "" },
                { "OAuth2AndOidcClientIDs:1", "  " },
            }, () =>
            {
                Assert.That(verify(create("client01")), Is.True, "ClientID と一致");
                Assert.That(verify(create("  ")), Is.False, "空白だけの値とは照合しない");
            });

            // ClientID だけ（クライアントの使い方）
            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Isser", iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientID", "client01" },
            }, () =>
            {
                Assert.That(verify(create("client01")), Is.True, "ClientID と一致");
                Assert.That(verify(create("client02")), Is.False, "ClientID と違う");
            });
        }

        /// <summary>
        /// AccessToken.Verify（設定を読む版）：OAuth2AndOidcRequireAtJwt が true なら、ヘッダの typ が at+jwt のものだけを通す。
        /// 無い・false なら、従来どおり typ を見ない。true / false 以外は FrameworkException（#805）。
        /// </summary>
        [Test]
        [Basis("RFC 9068 4（リソース サーバは、typ が at+jwt か application/at+jwt であることを確かめ、ほかの値は断る）")]
        [Basis("設計：OAuth2AndOIDCParams.RequireAtJwt の remarks（無ければ false。true / false 以外は FrameworkException。#805）")]
        public void AccessToken_VerifyAtJwtBySettings()
        {
            const string iss = "https://as.example.com";
            JWS_RS256_Param signer = new JWS_RS256_Param(TestCertificates.RsaPrivateKey().ExportParameters(true));

            Func<string, string> create = typ =>
            {
                JObject p = new JObject
                {
                    [OAuth2AndOIDCConst.iss] = iss,
                    [OAuth2AndOIDCConst.aud] = "client01",
                    [OAuth2AndOIDCConst.sub] = "user01",
                    [OAuth2AndOIDCConst.exp] = DateTimeOffset.Now.ToUnixTimeSeconds() + 300,
                };
                signer.JWSHeader.typ = typ;
                return signer.Create(p.ToString(Newtonsoft.Json.Formatting.None));
            };

            Func<string, bool> verify = at =>
            {
                string sub; List<string> roles; List<string> scopes; JObject jobj;
                return AccessToken.Verify(at, out sub, out roles, out scopes, out jobj);
            };

            Func<string, Dictionary<string, string>> config = require =>
            {
                Dictionary<string, string> c = new Dictionary<string, string>
                {
                    { "SpRp_Isser", iss },
                    { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                    { "OAuth2AndOidcClientID", "client01" },
                };
                if (require != null)
                {
                    c["OAuth2AndOidcRequireAtJwt"] = require;
                }
                return c;
            };

            WithConfig(config("true"), () =>
            {
                Assert.That(verify(create(JwtConst.AT_JWT)), Is.True, "at+jwt");
                Assert.That(verify(create("application/at+jwt")), Is.True, "application/at+jwt");
                Assert.That(verify(create(JwtConst.JWT)), Is.False, "typ が JWT");
                Assert.That(verify(create(null)), Is.False, "typ が無い");
            });

            foreach (string require in new string[] { null, "false" })
            {
                WithConfig(config(require), () =>
                {
                    Assert.That(verify(create(JwtConst.AT_JWT)), Is.True, "at+jwt：" + (require ?? "(なし)"));
                    Assert.That(verify(create(JwtConst.JWT)), Is.True, "typ を見ない：" + (require ?? "(なし)"));
                    Assert.That(verify(create(null)), Is.True, "typ を見ない（無い）：" + (require ?? "(なし)"));
                });
            }

            WithConfig(config("yes"), () =>
            {
                Assert.Throws<FrameworkException>(() => verify(create(JwtConst.AT_JWT)), "true / false でない");
            });
        }

        /// <summary>
        /// OAuth2AndOIDCClient の各口：OAuth2AndOidcRequireHttps が無い・true なら、http の送り先に送らずに ArgumentException。
        /// false なら確かめずに送る。true / false 以外は FrameworkException。構成を初期化していなければ、無いものとして確かめる（#806）。
        /// 鍵・メタデータの取得（GetJwkSetAsync・RemoteJwkSetStore・SAML2Metadata）も、同じ設定で、http からは取らない・false なら取る（#811）。
        /// </summary>
        [Test]
        [Basis("RFC 7009 2（取り消しのエンドポイントの URL が HTTPS であることを、クライアントが確かめる）")]
        [Basis("設計：OAuth2AndOIDCParams.RequireHttps の remarks（無ければ true。false なら確かめない。true / false 以外は FrameworkException。構成が無ければ true。#806）")]
        public void OAuth2AndOIDCClient_RequireHttpsBySettings()
        {
            Uri plain = new Uri("http://as.example.com/revoke");

            Func<StubHttp, Exception> revoke = http =>
            {
                try
                {
                    OAuth2AndOIDCClient.RevokeTokenAsync(plain, "cid", "sec", "tok", "access_token",
                        OAuth2AndOIDCEnum.AuthMethods.client_secret_basic).Wait();
                    return null;
                }
                catch (AggregateException ex)
                {
                    return ex.InnerException;
                }
            };

            foreach (string require in new string[] { null, "true", "TRUE" })
            {
                Dictionary<string, string> c = new Dictionary<string, string>();
                if (require != null)
                {
                    c["OAuth2AndOidcRequireHttps"] = require;
                }

                WithConfig(c, () =>
                {
                    using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
                    {
                        Assert.That(revoke(http), Is.InstanceOf<ArgumentException>(), "確かめる：" + (require ?? "(なし)"));
                        Assert.That(OAuth2AndOIDCClient.GetJwkSetAsync(new Uri("http://as.example.com/jwks")).Result, Is.Empty,
                            "取得も確かめる（#811）：" + (require ?? "(なし)"));
                        RemoteJwkSetStore.Clear();
                        SAML2Metadata.Clear();
                        Assert.That(RemoteJwkSetStore.GetJwkAsync("http://as.example.com/jwks", "kid").Result, Is.Null);
                        Assert.That(SAML2Metadata.GetAsync("http://as.example.com/metadata", "https://as.example.com").Result, Is.Null);
                        Assert.That(http.Requests.Count, Is.EqualTo(0), "送らない・取らない：" + (require ?? "(なし)"));
                    }
                });
            }

            WithConfig(new Dictionary<string, string> { { "OAuth2AndOidcRequireHttps", "false" } }, () =>
            {
                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
                {
                    Assert.That(revoke(http), Is.Null, "false なら確かめない");
                    Assert.That(OAuth2AndOIDCClient.GetJwkSetAsync(new Uri("http://as.example.com/jwks")).Result, Is.EqualTo("{}"),
                        "false なら取得も確かめない（#811）");
                    RemoteJwkSetStore.Clear();
                    SAML2Metadata.Clear();
                    RemoteJwkSetStore.GetJwkAsync("http://as.example.com/jwks", "kid").Wait();
                    SAML2Metadata.GetAsync("http://as.example.com/metadata", "https://as.example.com").Wait();
                    Assert.That(http.Requests.Count, Is.EqualTo(4), "送る・取る（RemoteJwkSetStore・SAML2Metadata も取りに行く）");
                }
            });

            WithConfig(new Dictionary<string, string> { { "OAuth2AndOidcRequireHttps", "no" } }, () =>
            {
                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
                {
                    Assert.That(revoke(http), Is.InstanceOf<FrameworkException>(), "true / false でない");
                    Assert.That(http.Requests.Count, Is.EqualTo(0), "送らない");
                }
            });

            // 構成を初期化していない（InitConfiguration を呼んでいない）アプリ：無いものとして確かめる（構成が無いことで例外にしない）
            try
            {
                GetConfigParameter.InitConfiguration((IConfiguration)null);
                Assert.That(OAuth2AndOIDCParams.RequireHttps, Is.True, "構成が無い");

                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "{}")))
                {
                    Assert.That(revoke(http), Is.InstanceOf<ArgumentException>(), "構成が無い：確かめる");
                    Assert.That(http.Requests.Count, Is.EqualTo(0), "構成が無い：送らない");
                }
            }
            finally
            {
                GetConfigParameter.InitConfiguration(
                    new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string>()).Build());
            }
        }

        /// <summary>
        /// AccessToken.Verify（設定を読む版）：設定の client_id が無ければ、従来どおり aud を確かめない（#655。4.0 で断る予定）。
        /// </summary>
        [Test]
        [Observation("設定が無いときに aud を確かめないのは、壊さないための従来の振る舞い（Keycloak コンパチ）。4.0 で断る既定に変える予定（#655）なので、変えたら気付くために残す")]
        public void AccessToken_NoClientIDs_SkipsAud()
        {
            const string iss = "https://as.example.com";
            JWS_RS256_Param signer = new JWS_RS256_Param(TestCertificates.RsaPrivateKey().ExportParameters(true));

            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Isser", iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
            }, () =>
            {
                JObject p = new JObject
                {
                    [OAuth2AndOIDCConst.iss] = iss,
                    [OAuth2AndOIDCConst.sub] = "user01",
                    [OAuth2AndOIDCConst.aud] = "anything",
                    [OAuth2AndOIDCConst.exp] = DateTimeOffset.Now.ToUnixTimeSeconds() + 300,
                };

                string sub; List<string> roles; List<string> scopes; JObject jobj;
                Assert.That(AccessToken.Verify(signer.Create(p.ToString(Newtonsoft.Json.Formatting.None)),
                    out sub, out roles, out scopes, out jobj), Is.True, "設定が無ければ aud を確かめない");
                Assert.That(sub, Is.EqualTo("user01"));
            });

            // 空白・空文字だけの値も、設定が無いのと同じ（環境変数の置き換えで空になった値など。#655 のレビュー）
            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Isser", iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientID", "  " },
                { "OAuth2AndOidcClientIDs:0", "" },
            }, () =>
            {
                JObject p = new JObject
                {
                    [OAuth2AndOIDCConst.iss] = iss,
                    [OAuth2AndOIDCConst.sub] = "user01",
                    [OAuth2AndOIDCConst.aud] = "anything",
                    [OAuth2AndOIDCConst.exp] = DateTimeOffset.Now.ToUnixTimeSeconds() + 300,
                };

                string sub; List<string> roles; List<string> scopes; JObject jobj;
                Assert.That(AccessToken.Verify(signer.Create(p.ToString(Newtonsoft.Json.Formatting.None)),
                    out sub, out roles, out scopes, out jobj), Is.True, "空白・空文字だけなら、設定が無いのと同じ");
            });
        }

        /// <summary>
        /// CmnJwtToken.Verify（検証鍵を選ぶ版）：kid で JWK Set（JwkSetFilePath）から引いた RSA の鍵が
        /// 2048 ビットより短ければ、署名が正しくても通さない（net10.0 だけ。構成を差し替える）。
        /// </summary>
        [Test]
        [Basis("RFC 7518 3.3（RS256 は 2048 ビット以上の鍵でなければならない）")]
        [Basis("#754")]
        public void CmnJwtToken_RejectsShortJwkFromJwkSet()
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jwkset_" + Guid.NewGuid().ToString("N") + ".json");

            using (RSA shortKey = RSA.Create(1024))
            using (RSA okKey = RSA.Create(2048))
            {
                JObject shortJwk = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(shortKey.ExportParameters(false)));
                shortJwk[JwtConst.kid] = "short";
                JObject okJwk = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(okKey.ExportParameters(false)));
                okJwk[JwtConst.kid] = "ok";

                Func<RSA, string, string> sign = (rsa, kid) =>
                {
                    // 署名器（JWS_RS256_Param）は短い鍵を断るので、2048 ビットの鍵で作ってから、渡した鍵で署名し直す（#816）
                    JWS_RS256_Param signer = new JWS_RS256_Param(okKey.ExportParameters(true));
                    signer.JWSHeader.kid = kid;
                    return ShortRsaKeyJws.ReSign(
                        signer.Create(new JObject { ["sub"] = "user01" }.ToString(Newtonsoft.Json.Formatting.None)), rsa, JwtConst.RS256);
                };

                try
                {
                    System.IO.File.WriteAllText(path, new JObject { ["keys"] = new JArray(shortJwk, okJwk) }.ToString());

                    WithConfig(new Dictionary<string, string> { { "JwkSetFilePath", path } }, () =>
                    {
                        string payload;
                        Assert.That(CmnJwtToken.Verify(sign(shortKey, "short"), out payload), Is.False, "1024 ビットの JWK");
                        Assert.That(CmnJwtToken.Verify(sign(okKey, "ok"), out payload), Is.True, "2048 ビットの JWK");
                    });
                }
                finally
                {
                    System.IO.File.Delete(path);
                }
            }
        }

        /// <summary>
        /// CmnJwtToken.Verify（検証鍵を選ぶ版）：JWK Set（JwkSetFilePath）からは kid と alg で選ぶ。
        /// 同じ kid の EC と RSA が並べば、RS256 の JWS は RSA の鍵で検証できる。同じ kid の RSA が 2 本なら、曖昧として JWK を使わない（net10.0 だけ。構成を差し替える）。#884
        /// </summary>
        [Test]
        [Basis("RFC 7517 4.5（kty の違う鍵が同じ kid を持つ例。鍵の組の中では鍵ごとに違う kid を使うべき）")]
        [Basis("設計：CmnJwtToken.SelectVerificationKey の remarks（JWK は kid と alg で選ぶ。2 本以上なら曖昧として引けない）")]
        public void CmnJwtToken_SelectsJwkByKidAndAlg()
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jwkset_" + Guid.NewGuid().ToString("N") + ".json");

            using (RSA key = RSA.Create(2048))
            using (RSA other = RSA.Create(2048))
            using (ECDsa ec = ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                JObject ecJwk = JObject.Parse(new EccPublicKeyConverter().ParamToJwk(ec.ExportParameters(false)));
                ecJwk[JwtConst.kid] = "k1";
                JObject rsaJwk = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(key.ExportParameters(false)));
                rsaJwk[JwtConst.kid] = "k1";
                JObject dup1 = (JObject)rsaJwk.DeepClone();
                dup1[JwtConst.kid] = "k2";
                JObject dup2 = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(other.ExportParameters(false)));
                dup2[JwtConst.kid] = "k2";

                Func<string, string> sign = kid =>
                {
                    JWS_RS256_Param signer = new JWS_RS256_Param(key.ExportParameters(true));
                    signer.JWSHeader.kid = kid;
                    return signer.Create(new JObject { ["sub"] = "user01" }.ToString(Newtonsoft.Json.Formatting.None));
                };

                try
                {
                    // EC を先に置く（kid が最初に合った鍵を引けば、RS256 の検証は失敗する）
                    System.IO.File.WriteAllText(path, new JObject { ["keys"] = new JArray(ecJwk, rsaJwk, dup1, dup2) }.ToString());

                    WithConfig(new Dictionary<string, string> { { "JwkSetFilePath", path } }, () =>
                    {
                        string payload;
                        Assert.That(CmnJwtToken.Verify(sign("k1"), out payload), Is.True, "同じ kid の EC と RSA：alg で RSA を選ぶ");
                        // 同じ kid の RSA が 2 本：曖昧なので JWK を使わず、証明書へ倒れる（kid を引けないときと同じ）。
                        // この構成には証明書（RsaCerFilePath）が無いので、例外で止まる（従来の、引けないときと同じ振る舞い）
                        bool rejected;
                        try
                        {
                            rejected = !CmnJwtToken.Verify(sign("k2"), out payload);
                        }
                        catch (ArgumentException)
                        {
                            rejected = true;
                        }

                        Assert.That(rejected, Is.True, "同じ kid の RSA が 2 本：曖昧");
                    });
                }
                finally
                {
                    System.IO.File.Delete(path);
                }
            }
        }

        /// <summary>
        /// CmnJwtToken.Verify（検証鍵を選ぶ版）：ヘッダの jwk を検証の鍵に使わない。
        /// 攻撃者の鍵で署名し、その公開鍵をヘッダの jwk に入れ、kid を JWK Set の鍵に合わせても、JWK Set の鍵で確かめるので false（#878）
        /// </summary>
        [Test]
        [Basis("設計：CmnJwtToken.Verify の remarks（jws を渡さないとき、JWK は JwkSetFilePath か jwks_uri から引く）")]
        [Basis("#878（GHSA-wvwj-cvrp-7pv5・GHSA-jfxm-w8g2-4rcv：ヘッダの jwk の鍵で検証して、署名を偽れる）")]
        public void CmnJwtToken_IgnoresHeaderJwk()
        {
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "jwkset_" + Guid.NewGuid().ToString("N") + ".json");

            using (RSA key = RSA.Create(2048))
            using (RSA attacker = RSA.Create(2048))
            {
                JObject rsaJwk = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(key.ExportParameters(false)));
                rsaJwk[JwtConst.kid] = "k1";
                JObject attackerJwk = JObject.Parse(new RsaPublicKeyConverter().ParamToJwk(attacker.ExportParameters(false)));

                Func<RSA, JObject, string> sign = (k, jwk) =>
                {
                    JWS_RS256_Param signer = new JWS_RS256_Param(k.ExportParameters(true));
                    signer.JWSHeader.kid = "k1";
                    signer.JWSHeader.jwk = jwk;
                    return signer.Create(new JObject { ["sub"] = "user01" }.ToString(Newtonsoft.Json.Formatting.None));
                };

                try
                {
                    System.IO.File.WriteAllText(path, new JObject { ["keys"] = new JArray(rsaJwk) }.ToString());

                    WithConfig(new Dictionary<string, string> { { "JwkSetFilePath", path } }, () =>
                    {
                        string payload;
                        Assert.That(CmnJwtToken.Verify(sign(key, null), out payload), Is.True, "対照：JWK Set の鍵で署名");
                        Assert.That(CmnJwtToken.Verify(sign(attacker, attackerJwk), out payload), Is.False, "攻撃者の鍵で署名し、ヘッダの jwk に入れる");
                        Assert.That(payload, Is.Empty);
                    });
                }
                finally
                {
                    System.IO.File.Delete(path);
                }
            }
        }

        /// <summary>設定を読む版のテスト用：iss・sub・aud・exp を持つ JWT を、テストの証明書の秘密鍵で作る（kid は付けない。iss・aud が null なら入れない）</summary>
        private static string CreateSettingsJwt(string iss, JToken aud)
        {
            JObject p = new JObject
            {
                [OAuth2AndOIDCConst.sub] = "user01",
                [OAuth2AndOIDCConst.exp] = DateTimeOffset.Now.ToUnixTimeSeconds() + 300,
            };
            if (iss != null)
            {
                // null なら iss を入れない（#779）
                p[OAuth2AndOIDCConst.iss] = iss;
            }
            if (aud != null)
            {
                p[OAuth2AndOIDCConst.aud] = aud;
            }
            return new JWS_RS256_Param(TestCertificates.RsaPrivateKey().ExportParameters(true))
                .Create(p.ToString(Newtonsoft.Json.Formatting.None));
        }

        /// <summary>
        /// 改名した URL の 3 つ（SpRp_JwkSetUri・SpRp_RequestObjectRegUri・SpRp_AuthRequestPushUri）は、改名前の名前を読まない。
        /// 改名前の名前は、汎用認証サイトが認可サーバ自身の口のパスとして使い、自己テストのクライアントと共存しうるため（#666）。
        /// </summary>
        [Test]
        [Basis("設計：CmnClientParams.RenamedKeys・OAuth2AndOIDCParams.JwkSetUri ほかの remarks（改名前の名前は読まない）")]
        [Basis("#666")]
        public void RenamedUrlKeys_DoNotReadOldNames()
        {
            Dictionary<string, KeyValuePair<string, Func<string>>> props = new Dictionary<string, KeyValuePair<string, Func<string>>>
            {
                { "SpRp_JwkSetUri", new KeyValuePair<string, Func<string>>("JwkSetUri", () => OAuth2AndOIDCParams.JwkSetUri) },
                { "SpRp_RequestObjectRegUri", new KeyValuePair<string, Func<string>>("RequestObjectRegUri", () => OAuth2AndOIDCParams.RequestObjectRegUri) },
                { "SpRp_AuthRequestPushUri", new KeyValuePair<string, Func<string>>("AuthRequestPushUri", () => OAuth2AndOIDCParams.AuthRequestPushUri) },
            };

            foreach (KeyValuePair<string, KeyValuePair<string, Func<string>>> p in props)
            {
                string newKey = p.Key;
                string oldKey = p.Value.Key;
                Func<string> read = p.Value.Value;

                Assert.That(CmnClientParams.RenamedKeys.ContainsKey(newKey), Is.False, newKey + "：読み替えの表に載せない");

                // 新しい名前だけ
                WithConfig(new Dictionary<string, string> { { newKey, "https://op.example.com/x" } }, () =>
                {
                    Assert.That(read(), Is.EqualTo("https://op.example.com/x"), newKey + "：新しい名前を読む");
                });

                // 改名前の名前だけ（サーバ自身の口のパス）：読まず、検出もしない
                WithConfig(new Dictionary<string, string> { { oldKey, "/server-path" } }, () =>
                {
                    Assert.That(read(), Is.Null, newKey + "：改名前の名前は読まない");
                    Assert.That(CmnClientParams.OldKeysStillUsed(), Is.Empty, newKey + "：改名前の名前を検出しない");
                });

                // 両方（サーバのパスと、クライアント役の URL が共存する）：新しい名前だけを読み、食い違いとして検出しない
                WithConfig(new Dictionary<string, string>
                {
                    { newKey, "https://op.example.com/x" }, { oldKey, "/server-path" }
                }, () =>
                {
                    Assert.That(read(), Is.EqualTo("https://op.example.com/x"), newKey + "：共存しても新しい名前だけ");
                    Assert.That(CmnClientParams.RenamedKeysInConflict(), Is.Empty, newKey + "：食い違いとして検出しない");
                });
            }
        }

        /// <summary>
        /// 改名した設定キー：新しい名前を優先し、空なら改名前の名前を読む。
        /// 改名前の名前だけなら OldKeysStillUsed に、新旧で値が違えば RenamedKeysInConflict に出る（#666）。
        /// </summary>
        [Test]
        [Basis("設計：CmnClientParams.RenamedKeys・OldKeysStillUsed・RenamedKeysInConflict の remarks（新しい名前を優先し、空なら改名前の名前を読む）")]
        [Basis("#666")]
        public void RenamedKeys_NewOldBoth()
        {
            Dictionary<string, Func<string>> props = new Dictionary<string, Func<string>>
            {
                { "SpRp_Issuer", () => CmnClientParams.Isser },
            };

            Assert.That(props.Keys, Is.EquivalentTo(CmnClientParams.RenamedKeys.Keys), "改名前の名前も読むキーを、すべて確かめる");

            foreach (KeyValuePair<string, Func<string>> p in props)
            {
                string newKey = p.Key;
                string oldKey = CmnClientParams.RenamedKeys[newKey];
                KeyValuePair<string, string>[] pair = new KeyValuePair<string, string>[]
                {
                    new KeyValuePair<string, string>(oldKey, newKey)
                };

                // 新しい名前だけ
                WithConfig(new Dictionary<string, string> { { newKey, "new" } }, () =>
                {
                    Assert.That(p.Value(), Is.EqualTo("new"), newKey + "：新しい名前だけ");
                    Assert.That(CmnClientParams.OldKeysStillUsed(), Is.Empty, newKey + "：新しい名前だけ");
                    Assert.That(CmnClientParams.RenamedKeysInConflict(), Is.Empty, newKey + "：新しい名前だけ");
                });

                // 改名前の名前だけ（読むが、OldKeysStillUsed に出る）
                WithConfig(new Dictionary<string, string> { { oldKey, "old" } }, () =>
                {
                    Assert.That(p.Value(), Is.EqualTo("old"), newKey + "：改名前の名前だけ");
                    Assert.That(CmnClientParams.OldKeysStillUsed(), Is.EqualTo(pair), newKey + "：改名前の名前だけ");
                    Assert.That(CmnClientParams.RenamedKeysInConflict(), Is.Empty, newKey + "：改名前の名前だけ");
                });

                // 新しい名前が空文字なら、無いのと同じ
                WithConfig(new Dictionary<string, string> { { newKey, "" }, { oldKey, "old" } }, () =>
                {
                    Assert.That(p.Value(), Is.EqualTo("old"), newKey + "：新しい名前が空文字");
                    Assert.That(CmnClientParams.OldKeysStillUsed(), Is.EqualTo(pair), newKey + "：新しい名前が空文字");
                });

                // 両方（値が違う）：新しい名前を使い、RenamedKeysInConflict に出る
                WithConfig(new Dictionary<string, string> { { newKey, "new" }, { oldKey, "old" } }, () =>
                {
                    Assert.That(p.Value(), Is.EqualTo("new"), newKey + "：両方（値が違う）");
                    Assert.That(CmnClientParams.OldKeysStillUsed(), Is.Empty, newKey + "：両方（値が違う）");
                    Assert.That(CmnClientParams.RenamedKeysInConflict(), Is.EqualTo(pair), newKey + "：両方（値が違う）");
                });

                // 両方（大文字・小文字だけが違う）：違う値として扱う
                WithConfig(new Dictionary<string, string>
                {
                    { newKey, "https://op.example.com" }, { oldKey, "https://OP.example.com" }
                }, () =>
                {
                    Assert.That(p.Value(), Is.EqualTo("https://op.example.com"), newKey + "：大文字・小文字だけが違う");
                    Assert.That(CmnClientParams.RenamedKeysInConflict(), Is.EqualTo(pair), newKey + "：大文字・小文字だけが違う");
                });

                // 両方（同じ値）：どちらにも出ない
                WithConfig(new Dictionary<string, string> { { newKey, "same" }, { oldKey, "same" } }, () =>
                {
                    Assert.That(p.Value(), Is.EqualTo("same"), newKey + "：両方（同じ値）");
                    Assert.That(CmnClientParams.OldKeysStillUsed(), Is.Empty, newKey + "：両方（同じ値）");
                    Assert.That(CmnClientParams.RenamedKeysInConflict(), Is.Empty, newKey + "：両方（同じ値）");
                });

                // どちらも無い：null（従来と同じ）
                WithConfig(new Dictionary<string, string>(), () =>
                {
                    Assert.That(p.Value(), Is.Null, newKey + "：どちらも無い");
                });

                // 新しい名前が空文字で、改名前の名前が無い：新しい名前の値（空文字）を返す（従来と同じ）
                WithConfig(new Dictionary<string, string> { { newKey, "" } }, () =>
                {
                    Assert.That(p.Value(), Is.EqualTo(""), newKey + "：新しい名前が空文字だけ");
                });
            }
        }

        /// <summary>
        /// 改名した設定キー：コンテナ・モード（FxContainerization）の環境変数も、名前ごとに読む。
        /// 順は、新しい名前（環境変数 → 設定ファイル）→ 改名前の名前（環境変数 → 設定ファイル）（#666）。
        /// </summary>
        [Test]
        [Basis("設計：CmnClientParams.RenamedKeys の remarks（環境変数も名前ごとに読む）・13_CONFIGURATION.md 4-3")]
        [Basis("#666")]
        public void RenamedKeys_Containerization()
        {
            KeyValuePair<string, string>[] pair = new KeyValuePair<string, string>[]
            {
                new KeyValuePair<string, string>("SpRp_Isser", "SpRp_Issuer")
            };

            try
            {
                // 新しい名前の環境変数 ＋ 改名前の名前の設定ファイル：環境変数（新しい名前）を使う
                Environment.SetEnvironmentVariable("SpRp_Issuer", "env-new", EnvironmentVariableTarget.Process);
                WithConfig(new Dictionary<string, string>
                {
                    { "FxContainerization", "on" }, { "SpRp_Isser", "file-old" }
                }, () =>
                {
                    Assert.That(CmnClientParams.Isser, Is.EqualTo("env-new"), "新しい名前の環境変数");
                    Assert.That(CmnClientParams.RenamedKeysInConflict(), Is.EqualTo(pair), "新旧で値が違う");
                });
                Environment.SetEnvironmentVariable("SpRp_Issuer", null, EnvironmentVariableTarget.Process);

                // 改名前の名前の環境変数 ＋ 新しい名前の設定ファイル：設定ファイル（新しい名前）を使い、RenamedKeysInConflict に出る
                //   （改名前の名前を環境変数で上書きしていた配備で、設定ファイルだけを新しい名前にした場合）
                Environment.SetEnvironmentVariable("SpRp_Isser", "env-old", EnvironmentVariableTarget.Process);
                WithConfig(new Dictionary<string, string>
                {
                    { "FxContainerization", "on" }, { "SpRp_Issuer", "file-new" }
                }, () =>
                {
                    Assert.That(CmnClientParams.Isser, Is.EqualTo("file-new"), "新しい名前の設定ファイルが優先");
                    Assert.That(CmnClientParams.RenamedKeysInConflict(), Is.EqualTo(pair), "改名前の名前の環境変数は読まれない");
                });

                // 改名前の名前の環境変数だけ：読み、OldKeysStillUsed に出る
                WithConfig(new Dictionary<string, string> { { "FxContainerization", "on" } }, () =>
                {
                    Assert.That(CmnClientParams.Isser, Is.EqualTo("env-old"), "改名前の名前の環境変数");
                    Assert.That(CmnClientParams.OldKeysStillUsed(), Is.EqualTo(pair), "改名前の名前の環境変数");
                });
            }
            finally
            {
                Environment.SetEnvironmentVariable("SpRp_Issuer", null, EnvironmentVariableTarget.Process);
                Environment.SetEnvironmentVariable("SpRp_Isser", null, EnvironmentVariableTarget.Process);
            }
        }

        /// <summary>
        /// AccessToken.Verify（設定を読む版）：OAuth2AndOidcClientIDs が文字列の配列として読めない設定は、
        /// 例外にせず、すべて断る（設定の誤り。#655 の 2 回目のレビュー）。
        /// </summary>
        [Test]
        [Basis("設計：CmnJwtToken.ReadConfiguredClientIDs・AccessToken.Verify（設定を読む版）の remarks（ClientIDs が読めなければ、設定の誤りとして断る）")]
        [Basis("#655")]
        public void AccessToken_BrokenClientIDs_Rejects()
        {
            const string iss = "https://as.example.com";

            // 配列の要素が、文字列でなくオブジェクト（OAuth2AndOidcClientIDs:0:x）
            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Isser", iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientIDs:0:x", "client01" },
            }, () =>
            {
                string sub; List<string> roles; List<string> scopes; JObject jobj;
                bool actual = false;
                Assert.DoesNotThrow(() => actual = AccessToken.Verify(CmnClientParamsTests.CreateSettingsJwt(iss, "client01"),
                    out sub, out roles, out scopes, out jobj), "例外にしない");
                Assert.That(actual, Is.False, "読めない設定は、すべて断る");
            });

            // 配列でなく、1 つの値（OAuth2AndOidcClientIDs = "client01"）
            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Isser", iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientIDs", "client01" },
            }, () =>
            {
                string sub; List<string> roles; List<string> scopes; JObject jobj;
                bool actual = true;
                Assert.DoesNotThrow(() => actual = AccessToken.Verify(CmnClientParamsTests.CreateSettingsJwt(iss, "client01"),
                    out sub, out roles, out scopes, out jobj), "例外にしない（配列でない値）");
                Assert.That(actual, Is.False, "配列でない値も、設定の誤りとして断る");
            });
        }

        /// <summary>
        /// IdToken.Verify・ResponseObject.Verify（設定を読む版）も、aud を AccessToken と同じ判定（VerifyAudByClientIDs）で確かめる。
        /// 文字列でない aud は、例外にせず false（2026/11/05 まで、数値は文字列に変えて照合し、オブジェクトは例外だった。#655）。
        /// </summary>
        [Test]
        [Basis("RFC 7519 4.1.3（aud は StringOrURI か、その配列）")]
        [Basis("設計：CmnJwtToken.VerifyAudByClientIDs の remarks（文字列でない aud は false。例外にしない）")]
        [Basis("#655")]
        [Basis("OIDC Core 3.1.3.7 の 3（ID トークンの aud に信頼しない相手が並べば断る。#804）")]
        public void IdTokenAndResponseObject_VerifyAudByClientIDs()
        {
            const string iss = "https://as.example.com";

            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Isser", iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientIDs:0", "123" },
                { "OAuth2AndOidcClientIDs:1", "client01" },
            }, () =>
            {
                Func<JToken, bool> idToken = aud =>
                {
                    string sub, nonce; JObject jobj;
                    return IdToken.Verify(CmnClientParamsTests.CreateSettingsJwt(iss, aud), "", "", "", out sub, out nonce, out jobj);
                };
                Func<JToken, bool> responseObject = aud =>
                {
                    JObject jobj;
                    return ResponseObject.Verify(CmnClientParamsTests.CreateSettingsJwt(iss, aud), out jobj);
                };

                foreach (KeyValuePair<string, Func<JToken, bool>> v in new Dictionary<string, Func<JToken, bool>>
                {
                    { "IdToken", idToken },
                    { "ResponseObject", responseObject },
                })
                {
                    Assert.That(v.Value("client01"), Is.True, v.Key + "：ClientIDs と一致");
                    Assert.That(v.Value("client02"), Is.False, v.Key + "：ClientIDs と違う");
                    Assert.That(v.Value(new JValue(123)), Is.False, v.Key + "：数値の aud（文字列に変えて照合しない）");

                    bool actual = true;
                    Assert.DoesNotThrow(() => actual = v.Value(new JObject { ["x"] = "client01" }), v.Key + "：オブジェクトの aud で例外にしない");
                    Assert.That(actual, Is.False, v.Key + "：オブジェクトの aud");

                    Assert.That(v.Value(new JArray("123", "client01")), Is.True, v.Key + "：配列の値がすべて ClientIDs");
                    Assert.That(v.Value(new JArray("client01", "123")), Is.True, v.Key + "：並びが設定と逆でも通す（集合として照合する。#804）");
                }

                // ID トークンは、aud の値がすべて設定の client_id でなければ断る（OIDC Core 3.1.3.7 の 3。#804）。
                // ResponseObject（JARM）は、含めば通す（JARM 2.4）
                Assert.That(idToken(new JArray("client01", "other")), Is.False, "IdToken：信頼しない相手が並ぶ（#804）");
                Assert.That(responseObject(new JArray("client01", "other")), Is.True, "ResponseObject：含めば通す");
            });
        }

        /// <summary>
        /// IdToken.Verify・ResponseObject.Verify・AccessToken.Verify（設定を読む版）も、nbf が在れば確かめる（#803）。
        /// 先の時刻（1 時間後）は断り、いまは通す。
        /// </summary>
        [Test]
        [Basis("RFC 7519 4.1.5（nbf より前の JWT は、受けてはならない）")]
        [Basis("OTR-REQ-RFC7519-4.1.5-1")]
        [Basis("#803")]
        public void SettingsVerify_FutureNbf_Rejects()
        {
            const string iss = "https://as.example.com";

            Dictionary<string, Func<string, bool>> verifiers = new Dictionary<string, Func<string, bool>>
            {
                { "IdToken", jwt => { string sub, nonce; JObject jobj; return IdToken.Verify(jwt, "", "", "", out sub, out nonce, out jobj); } },
                { "ResponseObject", jwt => { JObject jobj; return ResponseObject.Verify(jwt, out jobj); } },
                { "AccessToken", jwt => { string sub; List<string> roles; List<string> scopes; JObject jobj; return AccessToken.Verify(jwt, out sub, out roles, out scopes, out jobj); } },
            };

            Func<long, string> withNbf = nbf =>
            {
                JObject p = new JObject
                {
                    [OAuth2AndOIDCConst.iss] = iss,
                    [OAuth2AndOIDCConst.aud] = "client01",
                    [OAuth2AndOIDCConst.sub] = "user01",
                    [OAuth2AndOIDCConst.exp] = DateTimeOffset.Now.ToUnixTimeSeconds() + 7200,
                    [OAuth2AndOIDCConst.nbf] = nbf,
                };
                return new JWS_RS256_Param(TestCertificates.RsaPrivateKey().ExportParameters(true))
                    .Create(p.ToString(Newtonsoft.Json.Formatting.None));
            };

            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Issuer", iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientID", "client01" },
            }, () =>
            {
                long now = DateTimeOffset.Now.ToUnixTimeSeconds();
                foreach (KeyValuePair<string, Func<string, bool>> v in verifiers)
                {
                    Assert.That(v.Value(withNbf(now)), Is.True, v.Key + "：nbf がいま（対照）");
                    Assert.That(v.Value(withNbf(now + 3600)), Is.False, v.Key + "：nbf が 1 時間後");
                }
            });
        }

        /// <summary>
        /// IdToken.Verify・ResponseObject.Verify・AccessToken.Verify（設定を読む版）：期待する iss（SpRp_Issuer、改名前は SpRp_Isser）が
        /// 空なら、iss の無い（空の）トークンも false（#779）。2026/12/12 まで、null どうし・空文字どうしが一致して通っていた。
        /// </summary>
        [Test]
        [Basis("OpenID Connect Core 1.0 3.1.3.7 の 2.（ID トークンの iss は、OP の Issuer と完全に一致しなければならない）")]
        [Basis("JARM 2.4（応答の iss を確かめる）")]
        [Basis("RFC 9068 4（アクセス トークンの iss は、認可サーバの Issuer と完全に一致しなければならない）")]
        [Basis("設計：IdToken.Verify・ResponseObject.Verify・AccessToken.Verify（設定を読む版）の remarks（期待する iss が空なら false）")]
        [Basis("#779")]
        public void SettingsVerify_EmptyIssuer_Rejects()
        {
            const string iss = "https://as.example.com";

            Dictionary<string, Func<string, bool>> verifiers = new Dictionary<string, Func<string, bool>>
            {
                { "IdToken", jwt => { string sub, nonce; JObject jobj; return IdToken.Verify(jwt, "", "", "", out sub, out nonce, out jobj); } },
                { "ResponseObject", jwt => { JObject jobj; return ResponseObject.Verify(jwt, out jobj); } },
                { "AccessToken", jwt => { string sub; List<string> roles; List<string> scopes; JObject jobj; return AccessToken.Verify(jwt, out sub, out roles, out scopes, out jobj); } },
            };

            // 対照：設定に Issuer が在れば、一致するトークンを通し、iss の無いトークンは断る（鍵・aud・exp は合っている）
            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Issuer", iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientID", "client01" },
            }, () =>
            {
                foreach (KeyValuePair<string, Func<string, bool>> v in verifiers)
                {
                    Assert.That(v.Value(CmnClientParamsTests.CreateSettingsJwt(iss, "client01")), Is.True, v.Key + "：iss が設定と一致");
                    Assert.That(v.Value(CmnClientParamsTests.CreateSettingsJwt(null, "client01")), Is.False, v.Key + "：iss が無い");
                }
            });

            // 改名前の SpRp_Isser だけでも、期待する iss として読む（#666）
            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Isser", iss },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientID", "client01" },
            }, () =>
            {
                foreach (KeyValuePair<string, Func<string, bool>> v in verifiers)
                {
                    Assert.That(v.Value(CmnClientParamsTests.CreateSettingsJwt(iss, "client01")), Is.True, v.Key + "：iss が SpRp_Isser と一致");
                    Assert.That(v.Value(CmnClientParamsTests.CreateSettingsJwt(null, "client01")), Is.False, v.Key + "：SpRp_Isser が在り、iss が無い");
                }
            });

            // 設定に SpRp_Issuer・SpRp_Isser が無い：iss の無いトークンも、iss の在るトークンも断る
            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientID", "client01" },
            }, () =>
            {
                foreach (KeyValuePair<string, Func<string, bool>> v in verifiers)
                {
                    Assert.That(v.Value(CmnClientParamsTests.CreateSettingsJwt(null, "client01")), Is.False, v.Key + "：設定が無く、iss も無い（#779）");
                    Assert.That(v.Value(CmnClientParamsTests.CreateSettingsJwt(iss, "client01")), Is.False, v.Key + "：設定が無く、iss は在る");
                }
            });

            // 設定の SpRp_Issuer が空文字：iss が空文字のトークンも断る
            WithConfig(new Dictionary<string, string>
            {
                { "SpRp_Issuer", "" },
                { "SpRp_RsaCerFilePath", TestCertificates.RsaCer },
                { "OAuth2AndOidcClientID", "client01" },
            }, () =>
            {
                foreach (KeyValuePair<string, Func<string, bool>> v in verifiers)
                {
                    Assert.That(v.Value(CmnClientParamsTests.CreateSettingsJwt("", "client01")), Is.False, v.Key + "：設定も iss も空文字（#779）");
                }
            });
        }
#endif
    }
}
