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
//* クラス名        ：IdPSideTests
//* クラス日本語名  ：SP・RP 側と対になる IdP 側の処理の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（#634）
//*  2026/10/22  玄人 幸道         設定（CmnServerParams）を読む版のテストを追加
//*  2026/10/22  玄人 幸道         境界（鍵の並び・空の issuer・aud の配列・JwkSetDocument の設定とファイル無し）のテストを足した
//*  2026/10/29  玄人 幸道         期待値の根拠（Basis）を付けた（#640）
//*  2026/10/30  玄人 幸道         期待値の根拠（Basis）を広げた（#640）
//*  2026/10/30  玄人 幸道         VerifyPkce：メソッド名の大文字小文字を区別することにした（#643）
//*  2026/10/31  玄人 幸道         VerifyPkce：大文字小文字の根拠を RFC 6749 1.9 を主にして書き分けた（RFC 7636 6.2.1 は登録名の規定。#643）
//*  2026/11/14  玄人 幸道         仕様どおりの IdP・SP との相互運用（要求の Destination・応答の Audience に SP の entityID）のテストを足した。
//*                                Destination を受けない要求の作成（Obsolete）の警告（CS0618）を抑えた（#693）
//*  2026/11/20  玄人 幸道         応答・アサーションに入れる値の特殊な文字のエスケープ、inResponseTo が空のときの省略のテストを追加（#700）
//*  2026/12/09  玄人 幸道         NameIDPolicy の無い要求も通るテストを足した（SAML 2.0 Core 3.4.1。#763）
//*  2026/12/11  玄人 幸道         DTD を含む要求（XML 爆弾を含む）を、例外にせず false とするテストを足した（#770）
//*  2026/12/12  玄人 幸道         relayState を受けない CreatePostRequest2 のテストを足した（#785）
//*  2026/12/13  玄人 幸道         2 段目の状態コード（NoPassive など）を書く版と、SP の側で読む値のテストを足した（#794）
//*  2026/12/16  玄人 幸道         設定の Assertion の有効期間が負・1 秒未満（0.01 分）でも FrameworkException になることのテストを足した（#800）
//*  2026/12/17  玄人 幸道         ResponseObject.Create が expires_in を JSON の数値で入れること、値の型を持つ Create のテストを足した（#797）
//*  2026/12/18  玄人 幸道         AuthnInstant に認証した時刻を渡す CreateAssertion・CreatePostResponse のテストを足した（#824）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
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
using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Jwt;

// Destination を受けない SAML2Client.CreateRedirectRequest / CreatePostRequest は Obsolete だが（#693）、
// 利用者が使い続ける版なので、IdP の側の検証と往復させて振る舞いを確かめ続ける。
#pragma warning disable CS0618

namespace TestFramework.Authentication
{
    /// <summary>SP・RP 側と対になる IdP 側の処理の単体テスト</summary>
    /// <remarks>
    /// 対になる処理同士で往復させて確かめる
    /// （SP が作った要求を IdP が検証する、IdP が作った応答を SP が検証する、など）。
    /// </remarks>
    [TestFixture]
    public class IdPSideTests
    {
        private const string SpEntityId = "https://sp.example.com/";
        private const string IdPEntityId = SAML2BindingsTests.Issuer;
        private const string Acs = SAML2BindingsTests.Recipient;

        /// <summary>SHA256 の DigitalSign（秘密鍵）</summary>
        private static DigitalSign Signer(RSA rsa)
        {
            return new DigitalSignParam(rsa.ExportParameters(true), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        }

        #region SAML2 : 要求の検証（IdP 側）

        /// <summary>
        /// SP が作った要求（Redirect / POST）を、IdP が要求の Issuer から選んだ鍵で検証できる。
        /// iss と ID（応答の InResponseTo に使う）が返る。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.VerifyRequest（鍵を Issuer から返す処理を受ける版）の remarks（要求の Issuer から鍵を引き、複数なら署名が通るまで順に試す）")]
        public void VerifyRequest_RoundTrip()
        {
            using (RSA sp = RSA.Create(2048))
            using (RSA other = RSA.Create(2048))
            {
                Func<string, IEnumerable<RSA>> keysOf = iss => iss == SpEntityId ? new RSA[] { other, sp } : null;

                string id, iss, reqId;
                XmlDocument doc;

                string query = SAML2Client.CreateRedirectRequest(SAML2Enum.RequestOrResponse.Request,
                    SAML2Enum.ProtocolBinding.HttpRedirect, SAML2Enum.NameIDFormat.Unspecified,
                    SpEntityId, Acs, "relay01", Signer(sp), out id);

                Assert.That(SAML2Client.VerifyRequest(query, null, keysOf, out iss, out reqId, out doc), Is.True);
                Assert.That(iss, Is.EqualTo(SpEntityId));
                Assert.That(reqId, Is.EqualTo(id));

                string post = SAML2Client.CreatePostRequest(SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    SpEntityId, Acs, "relay01", sp, out id);

                Assert.That(SAML2Client.VerifyRequest(null, post, keysOf, out iss, out reqId, out doc), Is.True);
                Assert.That(reqId, Is.EqualTo(id));

                // 鍵を固定で渡す版
                Assert.That(SAML2Client.VerifyRequest(null, post, new RSA[] { sp }, out iss, out reqId, out doc), Is.True);
            }
        }

        /// <summary>
        /// 別の鍵・鍵が無い SP・壊れた要求・空の要求は false（例外にしない）。
        /// 鍵を返す処理が null なら ArgumentNullException。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.VerifyRequest（鍵を Issuer から返す処理を受ける版）の remarks（読めなくても例外にせず false。false のときの iss は検証されていない値）")]
        public void VerifyRequest_Rejected()
        {
            using (RSA sp = RSA.Create(2048))
            using (RSA other = RSA.Create(2048))
            {
                string id, iss, reqId;
                XmlDocument doc;
                string post = SAML2Client.CreatePostRequest(SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    SpEntityId, Acs, "relay01", sp, out id);

                Assert.That(SAML2Client.VerifyRequest(null, post, new RSA[] { other }, out iss, out reqId, out doc), Is.False, "別の鍵");
                Assert.That(iss, Is.EqualTo(SpEntityId), "切り分けのために iss は返る");
                Assert.That(SAML2Client.VerifyRequest(null, post, x => null, out iss, out reqId, out doc), Is.False, "鍵が無い SP は通さない");
                Assert.That(SAML2Client.VerifyRequest(null, "!!!", new RSA[] { sp }, out iss, out reqId, out doc), Is.False, "壊れた要求");
                Assert.That(SAML2Client.VerifyRequest(null, null, new RSA[] { sp }, out iss, out reqId, out doc), Is.False, "空");

                Assert.Throws<ArgumentNullException>(() => SAML2Client.VerifyRequest(
                    null, post, (Func<string, IEnumerable<RSA>>)null, out iss, out reqId, out doc));
            }
        }

        /// <summary>
        /// DTD を含む POST の要求は、署名が正しくても、読めない要求として false（例外にしない。DTD を処理しない）。
        /// XML 爆弾（実体を重ねて展開する DTD）も、展開せずに false。対照として、DTD を足す前は true。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.VerifyRequest（鍵を Issuer から返す処理を受ける版）の remarks（DTD を含む要求も、読めないものとして false。#770）")]
        [Basis("CWE-776（DTD の再帰的な実体参照の不適切な制限）")]
        public void VerifyRequest_Doctype_Rejected()
        {
            using (RSA sp = RSA.Create(2048))
            {
                string id, iss, reqId;
                XmlDocument doc;
                string post = SAML2Client.CreatePostRequest(SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    SpEntityId, Acs, "relay01", sp, out id);
                Assert.That(SAML2Client.VerifyRequest(null, post, new RSA[] { sp }, out iss, out reqId, out doc), Is.True, "前提：DTD が無ければ通る");

                string xml = Encoding.UTF8.GetString(Convert.FromBase64String(post));
                Assert.That(xml, Does.StartWith("<samlp:AuthnRequest"), "前提：XML 宣言が無い（DTD を先頭に足せる）");
                string withDtd = "<!DOCTYPE samlp:AuthnRequest [<!ENTITY unused \"x\">]>" + xml;
                string bomb = XmlAttackPayloads.BillionLaughs(xml.Replace("</samlp:AuthnRequest>",
                    "<samlp:Extensions>" + XmlAttackPayloads.Placeholder + "</samlp:Extensions></samlp:AuthnRequest>"));

                foreach (string attacked in new string[] { withDtd, bomb })
                {
                    string encoded = Convert.ToBase64String(new UTF8Encoding(false).GetBytes(attacked));
                    bool result = true;
                    Assert.That(() => result = SAML2Client.VerifyRequest(null, encoded, new RSA[] { sp }, out iss, out reqId, out doc), Throws.Nothing);
                    Assert.That(result, Is.False);
                    Assert.That(doc, Is.Null, "読めなかった");
                }
            }
        }

        /// <summary>
        /// 署名した POST の要求を、部品を使わずに組み立てる（ほかの実装の SP の要求に当たる）。
        /// nameIdPolicies は NameIDPolicy の数（0・1・2）。
        /// </summary>
        private static string CreateForeignPostRequest(RSA sp, int nameIdPolicies, out string id)
        {
            id = "_" + Guid.NewGuid().ToString("N");
            StringBuilder xml = new StringBuilder()
                .Append("<samlp:AuthnRequest xmlns:samlp=\"urn:oasis:names:tc:SAML:2.0:protocol\" xmlns:saml=\"urn:oasis:names:tc:SAML:2.0:assertion\"")
                .Append(" ID=\"").Append(id).Append("\" Version=\"2.0\" IssueInstant=\"2026-12-09T00:00:00Z\"")
                .Append(" AssertionConsumerServiceURL=\"").Append(Acs).Append("\">")
                .Append("<saml:Issuer>").Append(SpEntityId).Append("</saml:Issuer>");
            for (int i = 0; i < nameIdPolicies; i++)
            {
                xml.Append("<samlp:NameIDPolicy Format=\"urn:oasis:names:tc:SAML:1.1:nameid-format:unspecified\" AllowCreate=\"true\" />");
            }
            xml.Append("</samlp:AuthnRequest>");

            XmlDocument signed = new Touryo.Infrastructure.Public.Security.Xml.SignedXml2(sp).Create(xml.ToString(), id);
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(signed.OuterXml));
        }

        /// <summary>
        /// NameIDPolicy の無い要求（ITfoxtec.Identity.Saml2 の既定など）も、署名が正しければ通る。2 つある要求は、これまでどおり通さない。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 3.4.1（AuthnRequest の NameIDPolicy は任意。[Optional]・0 か 1 つ）")]
        [Basis("#763")]
        public void VerifyRequest_NameIDPolicyIsOptional()
        {
            using (RSA sp = RSA.Create(2048))
            {
                string id, iss, reqId;
                XmlDocument doc;

                string none = IdPSideTests.CreateForeignPostRequest(sp, 0, out id);
                Assert.That(SAML2Client.VerifyRequest(null, none, new RSA[] { sp }, out iss, out reqId, out doc), Is.True, "NameIDPolicy なし");
                Assert.That(reqId, Is.EqualTo(id));
                Assert.That(SAML2Bindings.GetNameIDPolicyFormatInRequest(doc, SAML2Bindings.CreateNamespaceManager(doc)), Is.Empty,
                    "無いときの形式は空（IdP が決める）");

                string one = IdPSideTests.CreateForeignPostRequest(sp, 1, out id);
                Assert.That(SAML2Client.VerifyRequest(null, one, new RSA[] { sp }, out iss, out reqId, out doc), Is.True, "NameIDPolicy が 1 つ");

                string two = IdPSideTests.CreateForeignPostRequest(sp, 2, out id);
                Assert.That(SAML2Client.VerifyRequest(null, two, new RSA[] { sp }, out iss, out reqId, out doc), Is.False, "NameIDPolicy が 2 つ");
            }
        }

        #endregion

        #region SAML2 : 応答の作成（IdP 側）

        /// <summary>
        /// IdP が作った応答（Redirect / POST）を、SP が検証できる。属性も読める。
        /// </summary>
        [Test]
        public void CreateResponse_RoundTrip()
        {
            List<Tuple<string, string, string, string>> attributes = new List<Tuple<string, string, string, string>>
            {
                Tuple.Create(SAML2Const.UrnOidMail, SAML2Const.FriendlyNameMail, SAML2Const.UrnAttrNameFormatUri, "user01@example.com")
            };

            RSA idp = TestCertificates.RsaPrivateKey();
            RSA[] idpPublic = new RSA[] { TestCertificates.RsaPublicKey() };

            string query = SAML2Client.CreateRedirectResponse(IdPEntityId, Acs, "req01", SAML2Enum.StatusCode.Success,
                "user01", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, attributes, "relay01", Signer(idp));

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(query, null, idpPublic,
                IdPEntityId, Acs, "req01", "relay01", "relay01");
            Assert.That(r.IsValid, Is.True, r.ReasonDescription);
            Assert.That(r.NameId, Is.EqualTo("user01"));
            Assert.That(SAML2Attributes.GetEmail(r.Attributes), Is.EqualTo("user01@example.com"));

            string post = SAML2Client.CreatePostResponse(IdPEntityId, Acs, "req01", SAML2Enum.StatusCode.Success,
                "user01", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, null, idp);

            SAML2VerifyResult r2 = SAML2Client.VerifyResponseWithReason(null, post, idpPublic,
                IdPEntityId, Acs, "req01", null, null);
            Assert.That(r2.IsValid, Is.True, r2.ReasonDescription);
            Assert.That(r2.Attributes, Is.Empty, "属性を渡さなければ出さない");
        }

        /// <summary>エラー応答は Assertion を持たない（SP 側では ErrorStatus）。鍵・必須の値が無ければ例外。</summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.2（エラーを返すなら Assertion を含めない）")]
        public void CreateResponse_ErrorAndArguments()
        {
            RSA idp = TestCertificates.RsaPrivateKey();

            string post = SAML2Client.CreatePostResponse(IdPEntityId, Acs, "req01", SAML2Enum.StatusCode.Requester,
                "", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified, 3600, null, idp);

            XmlDocument doc = new XmlDocument();
            doc.LoadXml(SAML2Bindings.DecodePost(post));
            Assert.That(doc.GetElementsByTagName(SAML2Const.ElementAssertion, SAML2Const.UrnAssertion).Count, Is.EqualTo(0));

            Assert.That(SAML2Client.VerifyResponseWithReason(null, post, new RSA[] { TestCertificates.RsaPublicKey() },
                IdPEntityId, Acs, "req01", null, null).Reason, Is.EqualTo(SAML2VerifyResult.Reasons.ErrorStatus));

            Assert.Throws<ArgumentNullException>(() => SAML2Client.CreatePostResponse(IdPEntityId, Acs, "req01",
                SAML2Enum.StatusCode.Success, "u", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified,
                3600, null, null));
            Assert.Throws<ArgumentNullException>(() => SAML2Client.CreateRedirectResponse(IdPEntityId, Acs, "req01",
                SAML2Enum.StatusCode.Success, "u", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified,
                3600, null, "", null));
            Assert.Throws<ArgumentNullException>(() => SAML2Client.CreatePostResponse(IdPEntityId, "", "req01",
                SAML2Enum.StatusCode.Success, "u", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified,
                3600, null, idp), "ACS URL が無い");
        }

        /// <summary>2 段目の状態コードの URI は、SAML Core 2.0 §3.2.2.2 の 19 個（並びも同じ）。知らない URI・空は null</summary>
        [Test]
        [Basis("SAML 2.0 Core 3.2.2.2（2 段目の状態コードの一覧。urn:oasis:names:tc:SAML:2.0:status: の後に名前）")]
        public void SecondLevelStatusCode_Uris()
        {
            string[] expected = new string[]
            {
                "AuthnFailed", "InvalidAttrNameOrValue", "InvalidNameIDPolicy", "NoAuthnContext", "NoAvailableIDP",
                "NoPassive", "NoSupportedIDP", "PartialLogout", "ProxyCountExceeded", "RequestDenied",
                "RequestUnsupported", "RequestVersionDeprecated", "RequestVersionTooHigh", "RequestVersionTooLow",
                "ResourceNotRecognized", "TooManyResponses", "UnknownAttrProfile", "UnknownPrincipal", "UnsupportedBinding"
            };

            Array values = Enum.GetValues(typeof(SAML2Enum.SecondLevelStatusCode));
            Assert.That(values.Length, Is.EqualTo(expected.Length));

            for (int i = 0; i < expected.Length; i++)
            {
                SAML2Enum.SecondLevelStatusCode value = (SAML2Enum.SecondLevelStatusCode)values.GetValue(i);
                string uri = SAML2Enum.EnumToString(value);
                Assert.That(uri, Is.EqualTo("urn:oasis:names:tc:SAML:2.0:status:" + expected[i]), value.ToString());

                SAML2Enum.SecondLevelStatusCode? back;
                SAML2Enum.StringToEnum(uri, out back);
                Assert.That(back, Is.EqualTo(value), "文字列から戻す");
            }

            SAML2Enum.SecondLevelStatusCode? none;
            SAML2Enum.StringToEnum("urn:example:status:Custom", out none);
            Assert.That(none, Is.Null, "仕様に無い URI");
            SAML2Enum.StringToEnum("urn:oasis:names:tc:SAML:2.0:status:Responder", out none);
            Assert.That(none, Is.Null, "最上位の値は 2 段目ではない");
            SAML2Enum.StringToEnum("", out none);
            Assert.That(none, Is.Null);
            SAML2Enum.StringToEnum(null, out none);
            Assert.That(none, Is.Null);
        }

        /// <summary>
        /// 2 段目を渡したときだけ、最上位の StatusCode の中に、入れ子の StatusCode を 1 つ書く。
        /// 渡さなければ（受けない版・null）、今までどおり 1 段だけ。Success には渡せない（#794）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 3.2.2.2（最上位の StatusCode の Value は最上位の一覧から。2 段目は、その中の任意の StatusCode）")]
        public void CreateResponse_SecondLevelStatusCode()
        {
            string id;
            XmlDocument doc = SAML2Bindings.CreateResponse(IdPEntityId, Acs, "req01",
                SAML2Enum.StatusCode.Responder, SAML2Enum.SecondLevelStatusCode.NoPassive, out id);

            XmlNodeList codes = doc.GetElementsByTagName(SAML2Const.ElementStatusCode, SAML2Const.UrnProtocol);
            Assert.That(codes.Count, Is.EqualTo(2));
            XmlElement top = (XmlElement)codes[0];
            XmlElement second = (XmlElement)codes[1];
            Assert.That(top.ParentNode.LocalName, Is.EqualTo("Status"));
            Assert.That(top.GetAttribute(SAML2Const.AttrValue), Is.EqualTo(SAML2Const.UrnStatusCodeResponder));
            Assert.That(second.ParentNode, Is.SameAs(top), "入れ子");
            Assert.That(second.GetAttribute(SAML2Const.AttrValue), Is.EqualTo("urn:oasis:names:tc:SAML:2.0:status:NoPassive"));
            Assert.That(second.Prefix, Is.EqualTo(top.Prefix), "同じ接頭辞（samlp）");

            foreach (SAML2Enum.StatusCode topValue in new SAML2Enum.StatusCode[] { SAML2Enum.StatusCode.Requester, SAML2Enum.StatusCode.VersionMismatch })
            {
                XmlDocument other = SAML2Bindings.CreateResponse(IdPEntityId, Acs, "req01",
                    topValue, SAML2Enum.SecondLevelStatusCode.RequestDenied, out id);
                XmlNodeList otherCodes = other.GetElementsByTagName(SAML2Const.ElementStatusCode, SAML2Const.UrnProtocol);
                Assert.That(otherCodes.Count, Is.EqualTo(2), topValue.ToString());
                Assert.That(((XmlElement)otherCodes[0]).GetAttribute(SAML2Const.AttrValue), Is.EqualTo(SAML2Enum.EnumToString(topValue)));
                Assert.That(((XmlElement)otherCodes[1]).GetAttribute(SAML2Const.AttrValue), Is.EqualTo(SAML2Const.UrnStatusCodeRequestDenied));
            }

            foreach (XmlDocument single in new XmlDocument[]
            {
                SAML2Bindings.CreateResponse(IdPEntityId, Acs, "req01", SAML2Enum.StatusCode.Responder, out id),
                SAML2Bindings.CreateResponse(IdPEntityId, Acs, "req01", SAML2Enum.StatusCode.Responder, null, out id)
            })
            {
                Assert.That(single.GetElementsByTagName(SAML2Const.ElementStatusCode, SAML2Const.UrnProtocol).Count, Is.EqualTo(1),
                    "2 段目を渡さなければ 1 段だけ");
            }

            Assert.Throws<ArgumentException>(() => SAML2Bindings.CreateResponse(IdPEntityId, Acs, "req01",
                SAML2Enum.StatusCode.Success, SAML2Enum.SecondLevelStatusCode.NoPassive, out id), "Success には 2 段目を付けない");
            Assert.Throws<ArgumentException>(() => SAML2Client.CreatePostResponse(IdPEntityId, Acs, null, "req01",
                SAML2Enum.StatusCode.Success, SAML2Enum.SecondLevelStatusCode.AuthnFailed,
                "u", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified,
                3600, null, TestCertificates.RsaPrivateKey()));
            Assert.Throws<ArgumentException>(() => SAML2Client.CreateRedirectResponse(IdPEntityId, Acs, null, "req01",
                SAML2Enum.StatusCode.Success, SAML2Enum.SecondLevelStatusCode.AuthnFailed,
                "u", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified,
                3600, null, "", Signer(TestCertificates.RsaPrivateKey())));

            // 最上位に置けない値（Obsolete。値 3・4）は、2 段目と一緒には渡せない（#794）
            Assert.That(SAML2Enum.EnumToString((SAML2Enum.StatusCode)3), Is.EqualTo(SAML2Const.UrnStatusCodeAuthnFailed), "値 3 は AuthnFailed");
            Assert.That(SAML2Enum.EnumToString((SAML2Enum.StatusCode)4), Is.EqualTo(SAML2Const.UrnStatusCodeUnknownPrincipal), "値 4 は UnknownPrincipal");
            Assert.Throws<ArgumentException>(() => SAML2Bindings.CreateResponse(IdPEntityId, Acs, "req01",
                (SAML2Enum.StatusCode)3, SAML2Enum.SecondLevelStatusCode.NoPassive, out id), "AuthnFailed");
            Assert.Throws<ArgumentException>(() => SAML2Bindings.CreateResponse(IdPEntityId, Acs, "req01",
                (SAML2Enum.StatusCode)4, SAML2Enum.SecondLevelStatusCode.NoPassive, out id), "UnknownPrincipal");
        }

        /// <summary>
        /// 2 段目を書いた応答（POST・Redirect）を、SP の側は ErrorStatus とし、2 段目を SecondLevelStatusCode・SecondLevelStatusCodeValue で返す。
        /// 2 段目が無ければ、どちらも null（#794）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 3.2.2.2（2 段目の状態コード）")]
        [Basis("#794（SP の側は 2 段目を読むが、判定には使わない）")]
        public void CreateResponse_SecondLevelStatusCode_ReadBySp()
        {
            RSA idp = TestCertificates.RsaPrivateKey();
            RSA[] idpPublic = new RSA[] { TestCertificates.RsaPublicKey() };

            string post = SAML2Client.CreatePostResponse(IdPEntityId, Acs, SpEntityId, "req01",
                SAML2Enum.StatusCode.Responder, SAML2Enum.SecondLevelStatusCode.NoPassive,
                "", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified, 3600, null, idp);
            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, post, idpPublic,
                IdPEntityId, Acs, "req01", null, null);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.ErrorStatus), r.ReasonDescription);
            Assert.That(r.StatusCode, Is.EqualTo(SAML2Enum.StatusCode.Responder));
            Assert.That(r.SecondLevelStatusCode, Is.EqualTo(SAML2Enum.SecondLevelStatusCode.NoPassive));
            Assert.That(r.SecondLevelStatusCodeValue, Is.EqualTo(SAML2Const.UrnStatusCodeNoPassive));

            string query = SAML2Client.CreateRedirectResponse(IdPEntityId, Acs, SpEntityId, "req01",
                SAML2Enum.StatusCode.Requester, SAML2Enum.SecondLevelStatusCode.UnknownPrincipal,
                "", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified, 3600, null,
                "relay01", Signer(idp));
            SAML2VerifyResult r2 = SAML2Client.VerifyResponseWithReason(query, null, idpPublic,
                IdPEntityId, Acs, "req01", "relay01", "relay01");
            Assert.That(r2.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.ErrorStatus), r2.ReasonDescription);
            Assert.That(r2.StatusCode, Is.EqualTo(SAML2Enum.StatusCode.Requester));
            Assert.That(r2.SecondLevelStatusCode, Is.EqualTo(SAML2Enum.SecondLevelStatusCode.UnknownPrincipal));
            Assert.That(r2.SecondLevelStatusCodeValue, Is.EqualTo(SAML2Const.UrnStatusCodeUnknownPrincipal));

            string single = SAML2Client.CreatePostResponse(IdPEntityId, Acs, "req01", SAML2Enum.StatusCode.Responder,
                "", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified, 3600, null, idp);
            SAML2VerifyResult r3 = SAML2Client.VerifyResponseWithReason(null, single, idpPublic,
                IdPEntityId, Acs, "req01", null, null);
            Assert.That(r3.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.ErrorStatus));
            Assert.That(r3.SecondLevelStatusCode, Is.Null, "2 段目が無い");
            Assert.That(r3.SecondLevelStatusCodeValue, Is.Null);

            // 成功の応答（Assertion あり）でも、2 段目は無い
            string success = SAML2Client.CreatePostResponse(IdPEntityId, Acs, SpEntityId, "req01",
                SAML2Enum.StatusCode.Success, null,
                "user01", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport, 3600, null, idp);
            SAML2VerifyResult r4 = SAML2Client.VerifyResponseWithReason(null, success, idpPublic,
                IdPEntityId, SpEntityId, Acs, "req01", null, null, null);
            Assert.That(r4.IsValid, Is.True, r4.ReasonDescription);
            Assert.That(r4.SecondLevelStatusCode, Is.Null);
            Assert.That(r4.SecondLevelStatusCodeValue, Is.Null);
        }

        /// <summary>
        /// 仕様に無い独自の 2 段目の URI は、SecondLevelStatusCode が null、SecondLevelStatusCodeValue がその URI（#794）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 3.2.2.2（独自の、より詳しい状態コードを URI で定めてよい）")]
        public void SecondLevelStatusCode_CustomUri_ReadBySp()
        {
            string id;
            XmlDocument doc = SAML2Bindings.CreateResponse(IdPEntityId, Acs, "req01", SAML2Enum.StatusCode.Responder, out id);
            XmlNode top = doc.GetElementsByTagName(SAML2Const.ElementStatusCode, SAML2Const.UrnProtocol)[0];
            XmlElement custom = doc.CreateElement(top.Prefix, SAML2Const.ElementStatusCode, SAML2Const.UrnProtocol);
            custom.SetAttribute(SAML2Const.AttrValue, "urn:example:status:Custom");
            top.AppendChild(custom);

            string post = SAML2Bindings.EncodeAndSignPost(doc.OuterXml, id, TestCertificates.RsaPrivateKey());
            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, post,
                new RSA[] { TestCertificates.RsaPublicKey() }, IdPEntityId, Acs, "req01", null, null);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.ErrorStatus), r.ReasonDescription);
            Assert.That(r.SecondLevelStatusCode, Is.Null);
            Assert.That(r.SecondLevelStatusCodeValue, Is.EqualTo("urn:example:status:Custom"));
        }

        #endregion

        #region SAML2 : 仕様どおりの IdP・SP との相互運用（#693）

        /// <summary>SSO の口（送り先）。特殊な文字（&amp;）を含め、属性としてエスケープされることも見る</summary>
        private const string Sso = "https://idp.example.com/sso?tenant=a&b=1";

        /// <summary>
        /// Destination を受ける版の要求（Redirect / POST）は、Destination に送り先を入れる。
        /// 署名は通り、IdP の側の検証（Destination を見ない従来の版）とも往復できる。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Bindings 3.4.5.2（HTTP-Redirect。署名した要求の Destination には、送り先の URL を入れなければならない）")]
        [Basis("SAML 2.0 Bindings 3.5.5.2（HTTP-POST。同上）")]
        public void CreateRequest_Destination()
        {
            using (RSA sp = RSA.Create(2048))
            {
                string id, iss, reqId;
                XmlDocument doc;

                string query = SAML2Client.CreateRedirectRequest(SAML2Enum.RequestOrResponse.Request,
                    SAML2Enum.ProtocolBinding.HttpRedirect, SAML2Enum.NameIDFormat.Persistent,
                    SpEntityId, Acs, Sso, "relay01", Signer(sp), out id);

                XmlDocument redirect = new XmlDocument();
                redirect.LoadXml(SAML2Bindings.DecodeRedirect(query));
                Assert.That(redirect.DocumentElement.GetAttribute(SAML2Const.AttrDestination), Is.EqualTo(Sso));
                Assert.That(SAML2Client.VerifyRequest(query, null, new RSA[] { sp }, out iss, out reqId, out doc), Is.True);
                Assert.That(reqId, Is.EqualTo(id));

                string post = SAML2Client.CreatePostRequest(SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Persistent,
                    SpEntityId, Acs, Sso, "relay01", sp, out id);

                XmlDocument posted = new XmlDocument();
                posted.LoadXml(SAML2Bindings.DecodePost(post));
                Assert.That(posted.DocumentElement.GetAttribute(SAML2Const.AttrDestination), Is.EqualTo(Sso));
                Assert.That(SAML2Client.VerifyRequest(null, post, new RSA[] { sp }, out iss, out reqId, out doc), Is.True);
                Assert.That(reqId, Is.EqualTo(id));

                // 従来の版（Destination を受けない）は、Destination を入れない（振る舞いは変えていない）
                string legacy = SAML2Client.CreatePostRequest(SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Persistent,
                    SpEntityId, Acs, "relay01", sp, out id);
                XmlDocument legacyDoc = new XmlDocument();
                legacyDoc.LoadXml(SAML2Bindings.DecodePost(legacy));
                Assert.That(legacyDoc.DocumentElement.HasAttribute(SAML2Const.AttrDestination), Is.False);
            }
        }

        /// <summary>Destination を受ける版は、送り先・鍵の null・空を ArgumentNullException にする（黙って Destination の無い要求を出さない）。</summary>
        [Test]
        [Basis("設計：SAML2Client.CreateRedirectRequest・CreatePostRequest（Destination を入れる版）の remarks（要求は必ず署名するので、destination の null・空は ArgumentNullException）")]
        public void CreateRequest_DestinationRequired()
        {
            using (RSA sp = RSA.Create(2048))
            {
                string id;
                Assert.That(Assert.Throws<ArgumentNullException>(() => SAML2Client.CreateRedirectRequest(
                    SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpRedirect, SAML2Enum.NameIDFormat.Persistent,
                    SpEntityId, Acs, "", "relay01", Signer(sp), out id)).ParamName, Is.EqualTo("destination"));
                Assert.That(Assert.Throws<ArgumentNullException>(() => SAML2Client.CreatePostRequest(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Persistent,
                    SpEntityId, Acs, null, "relay01", sp, out id)).ParamName, Is.EqualTo("destination"));
                Assert.That(Assert.Throws<ArgumentNullException>(() => SAML2Client.CreateRedirectRequest(
                    SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpRedirect, SAML2Enum.NameIDFormat.Persistent,
                    SpEntityId, Acs, Sso, "relay01", (DigitalSign)null, out id)).ParamName, Is.EqualTo("digitalSign"));
                Assert.That(Assert.Throws<ArgumentNullException>(() => SAML2Client.CreatePostRequest(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Persistent,
                    SpEntityId, Acs, Sso, "relay01", (RSA)null, out id)).ParamName, Is.EqualTo("rsa"));
            }
        }

        /// <summary>
        /// CreatePostRequest2（relayState を受けない。#785）は、Destination に送り先を入れ、
        /// IdP 側の VerifyRequest で通る要求を作る。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Bindings 3.5.5.2（HTTP-POST。署名した要求の Destination には、送り先の URL を入れなければならない）")]
        [Basis("設計：SAML2Client.CreatePostRequest2 の remarks（relayState を受けない。RelayState は呼び出し側がフォームに入れる。#785）")]
        public void CreatePostRequest2_DestinationAndVerify()
        {
            using (RSA sp = RSA.Create(2048))
            {
                string id, iss, reqId;
                XmlDocument doc;

                string post = SAML2Client.CreatePostRequest2(SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Persistent,
                    SpEntityId, Acs, Sso, sp, out id);

                XmlDocument posted = new XmlDocument();
                posted.LoadXml(SAML2Bindings.DecodePost(post));
                Assert.That(posted.DocumentElement.GetAttribute(SAML2Const.AttrDestination), Is.EqualTo(Sso));
                Assert.That(posted.DocumentElement.GetAttribute("ID"), Is.EqualTo(id));
                Assert.That(SAML2Client.VerifyRequest(null, post, new RSA[] { sp }, out iss, out reqId, out doc), Is.True);
                Assert.That(iss, Is.EqualTo(SpEntityId));
                Assert.That(reqId, Is.EqualTo(id));
            }
        }

        /// <summary>
        /// relayState を受ける CreatePostRequest（Obsolete）は、CreatePostRequest2 に渡すだけで、
        /// relayState を要求に入れない（#785 の前から。振る舞いは変えていない）。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.CreatePostRequest（Destination を入れる版）の remarks（relayState は使わない。#785）")]
        public void CreatePostRequest_RelayStateIsNotUsed()
        {
            using (RSA sp = RSA.Create(2048))
            {
                string id, iss, reqId;
                XmlDocument doc;
                const string relay = "relay-785-marker";

                string post = SAML2Client.CreatePostRequest(SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Persistent,
                    SpEntityId, Acs, Sso, relay, sp, out id);

                string decoded = SAML2Bindings.DecodePost(post);
                Assert.That(decoded, Does.Not.Contain(relay), "relayState は要求に入らない");
                XmlDocument posted = new XmlDocument();
                posted.LoadXml(decoded);
                Assert.That(posted.DocumentElement.GetAttribute(SAML2Const.AttrDestination), Is.EqualTo(Sso));
                Assert.That(SAML2Client.VerifyRequest(null, post, new RSA[] { sp }, out iss, out reqId, out doc), Is.True);
                Assert.That(reqId, Is.EqualTo(id));
            }
        }

        /// <summary>CreatePostRequest2 は、送り先・鍵の null・空を ArgumentNullException にする（黙って Destination の無い要求・無署名の要求を出さない）。</summary>
        [Test]
        [Basis("設計：SAML2Client.CreatePostRequest2 の remarks（要求は必ず署名するので、destination の null・空と rsa の null は ArgumentNullException）")]
        public void CreatePostRequest2_ArgumentNull()
        {
            using (RSA sp = RSA.Create(2048))
            {
                string id;
                Assert.That(Assert.Throws<ArgumentNullException>(() => SAML2Client.CreatePostRequest2(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Persistent,
                    SpEntityId, Acs, null, sp, out id)).ParamName, Is.EqualTo("destination"));
                Assert.That(Assert.Throws<ArgumentNullException>(() => SAML2Client.CreatePostRequest2(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Persistent,
                    SpEntityId, Acs, "", sp, out id)).ParamName, Is.EqualTo("destination"));
                Assert.That(Assert.Throws<ArgumentNullException>(() => SAML2Client.CreatePostRequest2(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Persistent,
                    SpEntityId, Acs, Sso, null, out id)).ParamName, Is.EqualTo("rsa"));
            }
        }

        /// <summary>
        /// Audience を指定する版の応答は、Audience に SP の entityID、Recipient に ACS URL を入れる。
        /// SP の側は、entityID を受ける版で通り、従来の版（Audience を ACS URL と照合）では AudienceMismatch になる。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.2（bearer の確認を持つ assertion は、SP の一意の識別子を Audience に入れた AudienceRestriction を持たなければならない）")]
        public void Response_AudienceIsSpEntityId()
        {
            RSA idp = TestCertificates.RsaPrivateKey();
            RSA[] idpPublic = new RSA[] { TestCertificates.RsaPublicKey() };

            string query = SAML2Client.CreateRedirectResponse(IdPEntityId, Acs, SpEntityId, "req01", SAML2Enum.StatusCode.Success,
                "user01", SAML2Enum.NameIDFormat.Persistent, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, null, "relay01", Signer(idp));

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(query, null, idpPublic,
                IdPEntityId, SpEntityId, Acs, "req01", "relay01", "relay01", null);
            Assert.That(r.IsValid, Is.True, r.ReasonDescription);
            Assert.That(r.Audience, Is.EqualTo(SpEntityId));
            Assert.That(r.Recipient, Is.EqualTo(Acs), "Recipient は ACS URL のまま");
            Assert.That(r.AudienceMatched, Is.True);

            Assert.That(SAML2Client.VerifyResponseWithReason(query, null, idpPublic,
                IdPEntityId, Acs, "req01", "relay01", "relay01").Reason,
                Is.EqualTo(SAML2VerifyResult.Reasons.AudienceMismatch), "従来の版は ACS URL と照合する");

            string post = SAML2Client.CreatePostResponse(IdPEntityId, Acs, SpEntityId, "req01", SAML2Enum.StatusCode.Success,
                "user01", SAML2Enum.NameIDFormat.Persistent, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, null, idp);

            SAML2VerifyResult r2 = SAML2Client.VerifyResponseWithReason(null, post, idpPublic,
                IdPEntityId, SpEntityId, Acs, "req01", null, null, null);
            Assert.That(r2.IsValid, Is.True, r2.ReasonDescription);
        }

        /// <summary>
        /// 従来の応答（Audience に ACS URL）を、entityID を受ける版で検証すると AudienceMismatch。
        /// entityID を与えなければ（null・空）、従来どおり ACS URL と照合して通る。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.2（Audience は SP の一意の識別子）")]
        [Basis("設計：SAML2Client.VerifyResponseWithReason（Audience を SP の entityID と照合する版）の remarks（null・空なら従来どおり）")]
        public void Response_LegacyAudience()
        {
            RSA idp = TestCertificates.RsaPrivateKey();
            RSA[] idpPublic = new RSA[] { TestCertificates.RsaPublicKey() };

            string post = SAML2Client.CreatePostResponse(IdPEntityId, Acs, "req01", SAML2Enum.StatusCode.Success,
                "user01", SAML2Enum.NameIDFormat.Persistent, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, null, idp);

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, post, idpPublic,
                IdPEntityId, SpEntityId, Acs, "req01", null, null, null);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.AudienceMismatch));
            Assert.That(r.IsValid, Is.False);

            foreach (string none in new string[] { null, "" })
            {
                SAML2VerifyResult r2 = SAML2Client.VerifyResponseWithReason(null, post, idpPublic,
                    IdPEntityId, none, Acs, "req01", null, null, null);
                Assert.That(r2.IsValid, Is.True, r2.ReasonDescription);
            }
        }

        /// <summary>
        /// entityID を与え、ACS URL を空にすると、Audience は entityID と照合し、Recipient は照合しない（RecipientMatched は null）。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.VerifyResponseWithReason（Audience を SP の entityID と照合する版）の param（expectedAcsUrl は Recipient に照合する。空なら照合しない）")]
        public void Response_EntityIdWithoutAcs()
        {
            string post = SAML2Client.CreatePostResponse(IdPEntityId, Acs, SpEntityId, "req01", SAML2Enum.StatusCode.Success,
                "user01", SAML2Enum.NameIDFormat.Persistent, SAML2Enum.AuthnContextClassRef.Unspecified, 3600, null,
                TestCertificates.RsaPrivateKey());

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, post, new RSA[] { TestCertificates.RsaPublicKey() },
                IdPEntityId, SpEntityId, "", "req01", null, null, null);
            Assert.That(r.IsValid, Is.True, r.ReasonDescription);
            Assert.That(r.AudienceMatched, Is.True);
            Assert.That(r.RecipientMatched, Is.Null, "ACS URL が空なら Recipient は照合しない");
        }

        /// <summary>Audience の値は、要素の値として入る（特殊な文字もエスケープされ、読み戻すと同じ値）。</summary>
        [Test]
        [Basis("設計：SAML2Bindings.CreateAssertion（Audience を指定する版）の remarks（要素の値として入れるので、特殊な文字もエスケープされる）")]
        public void Response_AudienceEscaped()
        {
            const string special = "urn:sp:a&b<c>\"d'";
            RSA idp = TestCertificates.RsaPrivateKey();

            string post = SAML2Client.CreatePostResponse(IdPEntityId, Acs, special, "req01", SAML2Enum.StatusCode.Success,
                "user01", SAML2Enum.NameIDFormat.Persistent, SAML2Enum.AuthnContextClassRef.Unspecified, 3600, null, idp);

            XmlDocument doc = new XmlDocument();
            doc.LoadXml(SAML2Bindings.DecodePost(post));
            List<List<string>> audiences = SAML2Bindings.GetAudiencesInAssertion(doc, SAML2Bindings.CreateNamespaceManager(doc));
            Assert.That(audiences.Count, Is.EqualTo(1));
            Assert.That(audiences[0], Is.EqualTo(new List<string> { special }));

            Assert.That(SAML2Client.VerifyResponseWithReason(null, post, new RSA[] { TestCertificates.RsaPublicKey() },
                IdPEntityId, special, Acs, "req01", null, null, null).IsValid, Is.True);
        }

        /// <summary>
        /// 応答・アサーションに入れる値（issuer・destination・inResponseTo・nameID・recipient）は、特殊な文字（引用符・&lt;・&amp;）を含んでも、
        /// 構造を変えず、エスケープされて入る（読み戻すと同じ値。署名も通る）。#700
        /// </summary>
        [Test]
        [Basis("設計：SAML2Bindings.CreateResponse・CreateAssertion の remarks（値は DOM の API で入れるので、特殊な文字もエスケープされる）")]
        public void Response_ValuesEscaped()
        {
            const string issuer = "urn:idp:a&b<c>\"d'";
            const string destination = "https://sp.example.com/acs?a=1&b=\"2\"";
            const string inResponseTo = "req\" injected=\"1";
            const string nameId = "u<ser>&\"01'@example.com";
            RSA idp = TestCertificates.RsaPrivateKey();

            string post = SAML2Client.CreatePostResponse(issuer, destination, inResponseTo, SAML2Enum.StatusCode.Success,
                nameId, SAML2Enum.NameIDFormat.Persistent, SAML2Enum.AuthnContextClassRef.Unspecified, 3600, null, idp);

            XmlDocument doc = new XmlDocument();
            doc.LoadXml(SAML2Bindings.DecodePost(post));

            // 構造：Response の根の要素に、属性が増えていない
            XmlElement root = doc.DocumentElement;
            List<string> names = new List<string>();
            foreach (XmlAttribute a in root.Attributes) names.Add(a.Name);
            Assert.That(names, Is.EquivalentTo(new[] { "Version", "ID", "IssueInstant", "InResponseTo", "Destination", "xmlns:saml", "xmlns:samlp" }));
            Assert.That(root.GetAttribute("InResponseTo"), Is.EqualTo(inResponseTo));
            Assert.That(root.GetAttribute("Destination"), Is.EqualTo(destination));

            XmlNamespaceManager mgr = SAML2Bindings.CreateNamespaceManager(doc);
            Assert.That(SAML2Bindings.GetIssuerInResponse(doc, mgr), Is.EqualTo(issuer));

            XmlNode confirmation = doc.GetElementsByTagName("SubjectConfirmationData", SAML2Const.UrnAssertion)[0];
            Assert.That(confirmation.Attributes.Count, Is.EqualTo(3), "InResponseTo・NotOnOrAfter・Recipient だけ");
            Assert.That(confirmation.Attributes["InResponseTo"].Value, Is.EqualTo(inResponseTo));
            Assert.That(doc.GetElementsByTagName("NameID", SAML2Const.UrnAssertion)[0].InnerText, Is.EqualTo(nameId));

            Assert.That(SAML2Client.VerifyResponseWithReason(null, post, new RSA[] { TestCertificates.RsaPublicKey() },
                issuer, destination, inResponseTo, null, null).IsValid, Is.True);
        }

        /// <summary>
        /// 特殊な文字を含む値は、Redirect 版・エラー応答（Assertion を作らない経路）・nameID が null の場合でも、構造を変えずに入る。#700
        /// </summary>
        [Test]
        [Basis("設計：SAML2Bindings.CreateResponse・CreateAssertion の remarks（値は DOM の API で入れるので、特殊な文字もエスケープされる）")]
        public void Response_ValuesEscaped_OtherPaths()
        {
            const string issuer = "urn:idp:a&b<c>\"d'";
            const string destination = "https://sp.example.com/acs?a=1&b=\"2\"";
            RSA idp = TestCertificates.RsaPrivateKey();
            RSA[] idpPublic = new RSA[] { TestCertificates.RsaPublicKey() };

            // エラー応答（Assertion を作らない）
            string error = SAML2Client.CreatePostResponse(issuer, destination, "req\" x=\"1", SAML2Enum.StatusCode.Requester,
                null, SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified, 3600, null, idp);
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(SAML2Bindings.DecodePost(error));
            Assert.That(doc.DocumentElement.Attributes.Count, Is.EqualTo(7), "Version・ID・IssueInstant・InResponseTo・Destination と xmlns の 2 つだけ");
            Assert.That(SAML2Bindings.GetIssuerInResponse(doc, SAML2Bindings.CreateNamespaceManager(doc)), Is.EqualTo(issuer));
            Assert.That(doc.GetElementsByTagName("Assertion", SAML2Const.UrnAssertion).Count, Is.EqualTo(0));

            // Redirect 版（nameID は null。空として入る）
            string query = SAML2Client.CreateRedirectResponse(issuer, destination, "req01", SAML2Enum.StatusCode.Success,
                null, SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified, 3600, null, "relay01", Signer(idp));
            Assert.That(query, Is.Not.Empty);
            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(query, null, idpPublic,
                issuer, destination, "req01", "relay01", "relay01");
            Assert.That(r.IsValid, Is.True, r.ReasonDescription);
        }

        /// <summary>
        /// inResponseTo が null・空なら、属性ごと省く（SAML Core 3.2.2・Profiles 4.1.4.2 で任意）。SP は、省かれた応答も検証できる。#700
        /// 特殊な文字の無い値では、従来と同じ出力（値がそのまま入る）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 3.2.2（Response の InResponseTo は任意）")]
        public void Response_EmptyInResponseToOmitted()
        {
            RSA idp = TestCertificates.RsaPrivateKey();

            foreach (string empty in new string[] { null, "" })
            {
                string post = SAML2Client.CreatePostResponse(IdPEntityId, Acs, empty, SAML2Enum.StatusCode.Success,
                    "user01", SAML2Enum.NameIDFormat.Persistent, SAML2Enum.AuthnContextClassRef.Unspecified, 3600, null, idp);

                XmlDocument doc = new XmlDocument();
                doc.LoadXml(SAML2Bindings.DecodePost(post));
                Assert.That(doc.DocumentElement.HasAttribute("InResponseTo"), Is.False);
                Assert.That(doc.GetElementsByTagName("SubjectConfirmationData", SAML2Const.UrnAssertion)[0]
                    .Attributes["InResponseTo"], Is.Null);

                Assert.That(SAML2Client.VerifyResponseWithReason(null, post, new RSA[] { TestCertificates.RsaPublicKey() },
                    IdPEntityId, Acs, null, null, null).IsValid, Is.True);
            }

            // 特殊な文字の無い値は、そのまま入る（従来と同じ）
            string ok = SAML2Client.CreatePostResponse(IdPEntityId, Acs, "req01", SAML2Enum.StatusCode.Success,
                "user01", SAML2Enum.NameIDFormat.Persistent, SAML2Enum.AuthnContextClassRef.Unspecified, 3600, null, idp);
            XmlDocument d2 = new XmlDocument();
            d2.LoadXml(SAML2Bindings.DecodePost(ok));
            Assert.That(d2.DocumentElement.GetAttribute("InResponseTo"), Is.EqualTo("req01"));
            Assert.That(d2.DocumentElement.GetAttribute("Destination"), Is.EqualTo(Acs));
            Assert.That(d2.GetElementsByTagName("Audience", SAML2Const.UrnAssertion)[0].InnerText, Is.EqualTo(Acs), "audience を渡さなければ recipient");
        }

        /// <summary>
        /// 手で組み立てた応答（AudienceRestriction が 1 つ、Audience が SP の entityID の 1 つ）は通る。
        /// 下の Response_MultipleAudiences の対照（組み立てと署名が正しいことを見る）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.2（bearer の確認を持つ assertion は、SP の一意の識別子を Audience に入れた AudienceRestriction を持たなければならない）")]
        public void Response_SingleAudienceRestriction()
        {
            string post = IdPSideTests.BuildResponseWithAudiences(new string[] { SpEntityId }, null);

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, post, new RSA[] { TestCertificates.RsaPublicKey() },
                IdPEntityId, SpEntityId, Acs, "req01", null, null, null);
            Assert.That(r.IsValid, Is.True, r.Reason + " : " + r.ReasonDescription);
            Assert.That(r.AudienceMatched, Is.True);
        }

        /// <summary>
        /// Audience が 1 つでない応答（AudienceRestriction が複数・1 つの中に複数・無い）は、照合の前に、構造の確かめで断る。
        /// </summary>
        /// <remarks>
        /// 仕様（SAML Core 2.5.1.4）は、AudienceRestriction も Audience も複数を許す
        /// （1 つの中は「または」、複数の AudienceRestriction はそれぞれ独立に評価する）。
        /// **今の構造の確かめ（SAML2Bindings.VerifyByXPath）は、Audience をちょうど 1 つに限っている**（#693 では変えていない。
        /// 変えるなら、受ける応答を広げることになる。そのときは、entityID との照合も、すべての AudienceRestriction を見る形に替える）。
        /// </remarks>
        [TestCase(new string[] { SpEntityId }, new string[] { "https://other.example.com/" }, Description = "AudienceRestriction が 2 つ（2 つ目に居ない）")]
        [TestCase(new string[] { SpEntityId }, new string[] { "https://other.example.com/", SpEntityId }, Description = "AudienceRestriction が 2 つ（どちらにも居る）")]
        [TestCase(new string[] { "https://other.example.com/", SpEntityId }, null, Description = "1 つの中に Audience が 2 つ")]
        [TestCase(null, null, Description = "AudienceRestriction が無い")]
        [Observation("今の構造の確かめ（VerifyByXPath）は Audience をちょうど 1 つに限る。仕様（SAML Core 2.5.1.4）は複数を許すので、仕様からは決まらない振る舞いを写した（#693）")]
        public void Response_MultipleAudiences(string[] first, string[] second)
        {
            string post = IdPSideTests.BuildResponseWithAudiences(first, second);

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, post, new RSA[] { TestCertificates.RsaPublicKey() },
                IdPEntityId, SpEntityId, Acs, "req01", null, null, null);
            Assert.That(r.IsValid, Is.False);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.SignatureInvalid), "構造の確かめで断る");
            Assert.That(r.AudienceMatched, Is.Null, "照合まで進まない");
        }

        /// <summary>AudienceRestriction を作り直した応答（POST。署名済み）を組み立てる</summary>
        /// <param name="first">1 つ目の AudienceRestriction の Audience の並び（null なら置かない）</param>
        /// <param name="second">2 つ目の AudienceRestriction の Audience の並び（null なら置かない）</param>
        /// <returns>SAMLResponse</returns>
        /// <remarks>SAML2Client.BuildResponse と同じ手順で組み立て、AudienceRestriction を作り直してから署名する。</remarks>
        private static string BuildResponseWithAudiences(string[] first, string[] second)
        {
            RSA idp = TestCertificates.RsaPrivateKey();

            string id;
            XmlDocument response = SAML2Bindings.CreateResponse(IdPEntityId, Acs, "req01", SAML2Enum.StatusCode.Success, out id);

            string assertionId;
            XmlDocument assertion = SAML2Bindings.CreateAssertion("req01", IdPEntityId, "user01",
                SAML2Enum.NameIDFormat.Persistent, SAML2Enum.AuthnContextClassRef.Unspecified, 3600, Acs, SpEntityId, out assertionId);

            // AudienceRestriction を作り直す（first・second の並び。null なら AudienceRestriction を置かない）
            XmlNode conditions = assertion.GetElementsByTagName("Conditions", SAML2Const.UrnAssertion)[0];
            List<XmlNode> olds = new List<XmlNode>();
            foreach (XmlNode old in conditions.SelectNodes("*[local-name()='AudienceRestriction']"))
            {
                olds.Add(old);
            }
            foreach (XmlNode old in olds)
            {
                conditions.RemoveChild(old);
            }
            foreach (string[] audiences in new string[][] { first, second })
            {
                if (audiences == null) continue;
                XmlElement restriction = assertion.CreateElement("saml", "AudienceRestriction", SAML2Const.UrnAssertion);
                foreach (string audience in audiences)
                {
                    XmlElement e = assertion.CreateElement("saml", SAML2Const.ElementAudience, SAML2Const.UrnAssertion);
                    e.InnerText = audience;
                    restriction.AppendChild(e);
                }
                conditions.AppendChild(restriction);
            }

            response.DocumentElement.AppendChild(response.ImportNode(assertion.DocumentElement, true));
            return SAML2Bindings.EncodeAndSignPost(response.OuterXml, id, idp);
        }

        #endregion

        #region SAML2 : メタデータに署名用の証明書を書き足す

        /// <summary>書き足した証明書は、いまの鍵の後ろに、渡した順で並び、SP 側で全部読める。空は飛ばす。</summary>
        [Test]
        [Basis("設計：SAML2Bindings.AppendSigningCertificates(metadata, certificates) の remarks（1 本目の後ろに、渡された順に並べる）")]
        public void AppendSigningCertificates()
        {
            XmlDocument metadata = SAML2Bindings.CreateMetadata(IdPEntityId, "CURRENT",
                new SAML2Enum.NameIDFormat[] { SAML2Enum.NameIDFormat.Unspecified },
                "https://idp.example.com/sso", "https://idp.example.com/sso");

            Assert.That(SAML2Bindings.AppendSigningCertificates(metadata, new string[] { "OLD1", "", "OLD2" }), Is.EqualTo(2));

            SAML2Metadata md = SAML2Metadata.Parse(metadata.OuterXml);
            Assert.That(md.SigningCertificates, Is.EqualTo(new List<string> { "CURRENT", "OLD1", "OLD2" }));

            Assert.That(SAML2Bindings.AppendSigningCertificates(metadata, null), Is.EqualTo(0));
            Assert.Throws<ArgumentNullException>(() => SAML2Bindings.AppendSigningCertificates(null, new string[] { "X" }));

            XmlDocument noKey = new XmlDocument();
            noKey.LoadXml("<md:EntityDescriptor xmlns:md=\"" + SAML2Const.UrnMetadata + "\" entityID=\"x\"/>");
            Assert.Throws<ArgumentException>(() => SAML2Bindings.AppendSigningCertificates(noKey, new string[] { "X" }), "署名用の KeyDescriptor が無い");
        }

        #endregion

        #region ResponseObject（JARM）

        /// <summary>Create で作った ResponseObject を、Verify（鍵・iss・aud を受ける版）で検証できる。exp は数値で入る。</summary>
        [Test]
        [Basis("JARM 2.1（iss・aud・exp を持つ）・2.4 の 3・4（aud が client_id と一致し、exp が過ぎていなければ受ける）")]
        public void ResponseObject_RoundTrip()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                JWS signer = new JWS_RS256_Param(rsa.ExportParameters(true));
                JWS verifier = new JWS_RS256_Param(rsa.ExportParameters(false));
                Dictionary<string, string> p = new Dictionary<string, string> { { "code", "c1" }, { "state", "s1" } };

                string response = ResponseObject.Create(p, signer, "https://as.example.com", "client01", DateTimeOffset.UtcNow.AddMinutes(5));

                JObject jobj;
                Assert.That(ResponseObject.Verify(response, verifier, "https://as.example.com", "client01", out jobj), Is.True);
                Assert.That((string)jobj["code"], Is.EqualTo("c1"));
                Assert.That(jobj["exp"].Type, Is.EqualTo(JTokenType.Integer));
                Assert.That(p.ContainsKey("iss"), Is.False, "引数は変えない");

                Assert.That(ResponseObject.Verify(response, verifier, "https://as.example.com", "client02", out jobj), Is.False, "aud が違う");

                string expired = ResponseObject.Create(p, signer, "https://as.example.com", "client01", DateTimeOffset.UtcNow.AddMinutes(-5));
                Assert.That(ResponseObject.Verify(expired, verifier, "https://as.example.com", "client01", out jobj), Is.False, "期限切れ");

                Assert.Throws<ArgumentNullException>(() => ResponseObject.Create(p, null, "i", "a", DateTimeOffset.UtcNow));
                Assert.Throws<ArgumentNullException>(() => ResponseObject.Create(p, signer, "", "a", DateTimeOffset.UtcNow));
                Assert.Throws<ArgumentNullException>(() => ResponseObject.Create(p, signer, "i", "", DateTimeOffset.UtcNow));
            }
        }

        /// <summary>ResponseObject の payload（JSON）を読む</summary>
        private static JObject ResponseObjectPayload(string response)
        {
            return JObject.Parse(Encoding.UTF8.GetString(CustomEncode.FromBase64UrlString(response.Split('.')[1])));
        }

        /// <summary>
        /// Create（Dictionary&lt;string, string&gt;）：expires_in は JSON の数値で入る。ほかのパラメタは文字列のまま。
        /// 0 以上の整数の文字列でなければ ArgumentException。Verify の後も、(string) で読めば同じ値になる。
        /// </summary>
        [Test]
        [Basis("JARM 2.1（パラメタの名前と文字列の値は JSON の文字列、数値（expires_in など）は JSON の数値で入れる）")]
        [Basis("RFC 6749 4.2.2（expires_in は秒の数）")]
        [Basis("#797")]
        public void ResponseObject_ExpiresInIsJsonNumber()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                JWS signer = new JWS_RS256_Param(rsa.ExportParameters(true));
                JWS verifier = new JWS_RS256_Param(rsa.ExportParameters(false));
                Dictionary<string, string> p = new Dictionary<string, string>
                {
                    { "access_token", "at1" }, { "token_type", "Bearer" }, { "expires_in", "3600" }, { "state", "s1" }
                };

                string response = ResponseObject.Create(p, signer, "https://as.example.com", "client01", DateTimeOffset.UtcNow.AddMinutes(5));
                JObject payload = ResponseObjectPayload(response);
                Assert.That(payload["expires_in"].Type, Is.EqualTo(JTokenType.Integer), "expires_in は数値");
                Assert.That((long)payload["expires_in"], Is.EqualTo(3600));
                Assert.That(payload["token_type"].Type, Is.EqualTo(JTokenType.String), "ほかは文字列のまま");
                Assert.That(payload["state"].Type, Is.EqualTo(JTokenType.String));
                Assert.That(p["expires_in"], Is.EqualTo("3600"), "引数は変えない");

                JObject jobj;
                Assert.That(ResponseObject.Verify(response, verifier, "https://as.example.com", "client01", out jobj), Is.True);
                Assert.That((string)jobj["expires_in"], Is.EqualTo("3600"), "(string) で読めば、以前と同じ値");

                p["expires_in"] = "0";
                Assert.That((long)ResponseObjectPayload(
                    ResponseObject.Create(p, signer, "https://as.example.com", "client01", DateTimeOffset.UtcNow.AddMinutes(5)))["expires_in"],
                    Is.EqualTo(0), "0");

                foreach (string bad in new string[] { "abc", "-1", "1.5", " 3600", "3600 ", "+3600", "", null, "１２" })
                {
                    p["expires_in"] = bad;
                    Assert.Throws<ArgumentException>(() =>
                        ResponseObject.Create(p, signer, "https://as.example.com", "client01", DateTimeOffset.UtcNow.AddMinutes(5)),
                        "expires_in = " + (bad ?? "(null)"));
                }
            }
        }

        /// <summary>
        /// Create（Dictionary&lt;string, object&gt;）：値は、その型のまま JSON に入る（string・整数・null）。
        /// expires_in は、整数でも文字列でも JSON の数値で入る。小数・bool などは ArgumentException。
        /// </summary>
        [Test]
        [Basis("JARM 2.1（パラメタの名前と文字列の値は JSON の文字列、数値は JSON の数値で入れる）")]
        [Basis("設計：ResponseObject.Create（Dictionary<string, object>）の remarks（値は string・null・整数だけ。#797）")]
        public void ResponseObject_TypedParams()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                JWS signer = new JWS_RS256_Param(rsa.ExportParameters(true));
                JWS verifier = new JWS_RS256_Param(rsa.ExportParameters(false));
                Dictionary<string, object> p = new Dictionary<string, object>
                {
                    { "code", "c1" }, { "expires_in", 3600 }, { "ext_count", 5L }, { "ext_null", null }
                };

                string response = ResponseObject.Create(p, signer, "https://as.example.com", "client01", DateTimeOffset.UtcNow.AddMinutes(5));
                JObject payload = ResponseObjectPayload(response);
                Assert.That(payload["code"].Type, Is.EqualTo(JTokenType.String));
                Assert.That(payload["expires_in"].Type, Is.EqualTo(JTokenType.Integer));
                Assert.That((long)payload["expires_in"], Is.EqualTo(3600));
                Assert.That(payload["ext_count"].Type, Is.EqualTo(JTokenType.Integer), "拡張の数値のパラメタ");
                Assert.That(payload["ext_null"].Type, Is.EqualTo(JTokenType.Null));

                JObject jobj;
                Assert.That(ResponseObject.Verify(response, verifier, "https://as.example.com", "client01", out jobj), Is.True);

                p["expires_in"] = "1800";
                Assert.That((long)ResponseObjectPayload(
                    ResponseObject.Create(p, signer, "https://as.example.com", "client01", DateTimeOffset.UtcNow.AddMinutes(5)))["expires_in"],
                    Is.EqualTo(1800), "expires_in の文字列も数値で入れる");

                p["expires_in"] = ulong.MaxValue;
                Assert.That((ulong)ResponseObjectPayload(
                    ResponseObject.Create(p, signer, "https://as.example.com", "client01", DateTimeOffset.UtcNow.AddMinutes(5)))["expires_in"],
                    Is.EqualTo(ulong.MaxValue), "ulong");

                foreach (object bad in new object[] { -1, -1L, 1.5, "abc", true })
                {
                    p["expires_in"] = bad;
                    Assert.Throws<ArgumentException>(() =>
                        ResponseObject.Create(p, signer, "https://as.example.com", "client01", DateTimeOffset.UtcNow.AddMinutes(5)),
                        "expires_in = " + bad);
                }

                p["expires_in"] = 3600;
                foreach (object bad in new object[] { 1.5, 1.5m, true, new JObject(), new string[] { "a" } })
                {
                    p["ext_bad"] = bad;
                    Assert.Throws<ArgumentException>(() =>
                        ResponseObject.Create(p, signer, "https://as.example.com", "client01", DateTimeOffset.UtcNow.AddMinutes(5)),
                        "ext_bad = " + bad.GetType().Name);
                }
            }
        }

        #endregion

        #region PKCE

        /// <summary>
        /// S256 はクライアントの計算と一致すれば通る。plain は許したときだけ。未知のメソッド・空は通さない。
        /// **メソッド名の大文字小文字は区別する**（s256・PLAIN は通さない）。2026/10/30 まで、区別しなかった（#643）。
        /// </summary>
        [Test]
        [Basis("RFC 7636 4.6（S256 は BASE64URL(SHA256(ASCII(code_verifier))) == code_challenge）・付録 B（値の例）")]
        [Basis("RFC 6749 1.9（パラメタの名前と値は、断りが無ければ大文字小文字を区別する）")]
        [Basis("RFC 7636 6.2.1（登録するメソッド名は大文字小文字を区別する。比べ方の規定ではないので、1.9 を補う根拠）")]
        [Basis("#643")]
        public void VerifyPkce()
        {
            const string verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
            string challenge = OAuth2AndOIDCClient.PKCE_S256_CodeChallengeMethod(verifier);
            Assert.That(challenge, Is.EqualTo("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM"), "RFC 7636 付録 B の例");

            bool usedS256;
            Assert.That(OAuth2AndOIDCSpec.VerifyPkce("S256", challenge, verifier, false, out usedS256), Is.True);
            Assert.That(usedS256, Is.True);
            Assert.That(OAuth2AndOIDCSpec.VerifyPkce("s256", challenge, verifier, false, out usedS256), Is.False, "大文字小文字は区別する（#643）");
            Assert.That(OAuth2AndOIDCSpec.VerifyPkce("PLAIN", verifier, verifier, true, out usedS256), Is.False, "大文字小文字は区別する（#643）");
            Assert.That(OAuth2AndOIDCSpec.VerifyPkce("S256", challenge, verifier + "x", false, out usedS256), Is.False);

            Assert.That(OAuth2AndOIDCSpec.VerifyPkce("plain", verifier, verifier, true, out usedS256), Is.True);
            Assert.That(usedS256, Is.False);
            Assert.That(OAuth2AndOIDCSpec.VerifyPkce("plain", verifier, verifier, false, out usedS256), Is.False, "plain を許さない");

            Assert.That(OAuth2AndOIDCSpec.VerifyPkce("S512", challenge, verifier, true, out usedS256), Is.False, "未知のメソッド");
            Assert.That(OAuth2AndOIDCSpec.VerifyPkce("", challenge, verifier, true, out usedS256), Is.False, "PKCE を使っていない");
            Assert.That(OAuth2AndOIDCSpec.VerifyPkce("S256", challenge, "", true, out usedS256), Is.False, "code_verifier が無い");
        }

        #endregion

        #region JwkSetDocument

        /// <summary>
        /// 本文と ETag を返す。同じ中身なら同じ ETag。ファイルが変われば読み直す（鍵の入れ替えに追随する）。
        /// パスが空なら ArgumentNullException。
        /// </summary>
        [Test]
        public void JwkSetDocument_FollowsFileChange()
        {
            string path = Path.Combine(Path.GetTempPath(), "jwkset_" + Guid.NewGuid().ToString("N") + ".json");

            try
            {
                File.WriteAllText(path, "{\"keys\":[]}");

                string etag1, etag2;
                Assert.That(JwkSetDocument.Get(path, out etag1), Is.EqualTo("{\"keys\":[]}"));
                Assert.That(etag1, Does.StartWith("\"").And.EndWith("\""));
                JwkSetDocument.Get(path, out etag2);
                Assert.That(etag2, Is.EqualTo(etag1), "同じ中身なら同じ ETag");

                File.WriteAllText(path, "{\"keys\":[{\"kty\":\"RSA\"}]}");
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));

                Assert.That(JwkSetDocument.Get(path, out etag2), Does.Contain("RSA"), "変われば読み直す");
                Assert.That(etag2, Is.Not.EqualTo(etag1));

                Assert.Throws<ArgumentNullException>(() => JwkSetDocument.Get("", out etag1));
            }
            finally
            {
                File.Delete(path);
            }
        }

        #endregion

        #region 認証した時刻（AuthnInstant。#824）

        /// <summary>Assertion の AuthnStatement の AuthnInstant と、Assertion の IssueInstant を読む</summary>
        private static Tuple<string, string> AuthnAndIssueInstant(XmlDocument doc)
        {
            XmlElement assertion = (XmlElement)doc.GetElementsByTagName(SAML2Const.ElementAssertion, SAML2Const.UrnAssertion)[0];
            XmlElement statement = (XmlElement)assertion.GetElementsByTagName("AuthnStatement", SAML2Const.UrnAssertion)[0];
            return Tuple.Create(statement.GetAttribute("AuthnInstant"), assertion.GetAttribute("IssueInstant"));
        }

        /// <summary>
        /// CreateAssertion（authnInstant を受ける版）：AuthnInstant に渡した時刻を入れ、IssueInstant は今の時刻のまま。
        /// Local は UTC に直し、Unspecified は UTC として扱う。受けない版は、AuthnInstant に今の時刻（IssueInstant と同じ）を入れる。
        /// </summary>
        [Test]
        [Basis("SAML Core 2.0 2.7.2（AuthnInstant：the time at which the authentication took place）")]
        [Basis("設計：SAML2Bindings.CreateAssertion（authnInstant を受ける版）の remarks（Local は UTC に、Unspecified は UTC として扱う）")]
        [Basis("#824")]
        public void CreateAssertion_AuthnInstant()
        {
            string id;
            DateTime authnUtc = new DateTime(2026, 12, 1, 3, 4, 5, DateTimeKind.Utc);

            XmlDocument doc = SAML2Bindings.CreateAssertion("req01", IdPEntityId, "user01",
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, Acs, SpEntityId, authnUtc, out id);
            Tuple<string, string> t = AuthnAndIssueInstant(doc);
            Assert.That(t.Item1, Is.EqualTo("2026-12-01T03:04:05Z"));
            Assert.That(t.Item2, Is.Not.EqualTo(t.Item1), "IssueInstant は今の時刻");
            Assert.That(doc.DocumentElement.GetAttribute("ID"), Is.EqualTo(id));

            doc = SAML2Bindings.CreateAssertion("req01", IdPEntityId, "user01",
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, Acs, SpEntityId, authnUtc.ToLocalTime(), out id);
            Assert.That(AuthnAndIssueInstant(doc).Item1, Is.EqualTo("2026-12-01T03:04:05Z"), "Local は UTC に直す");

            doc = SAML2Bindings.CreateAssertion("req01", IdPEntityId, "user01",
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, Acs, SpEntityId, new DateTime(2026, 12, 1, 3, 4, 5, DateTimeKind.Unspecified), out id);
            Assert.That(AuthnAndIssueInstant(doc).Item1, Is.EqualTo("2026-12-01T03:04:05Z"), "Unspecified は UTC として扱う");

            doc = SAML2Bindings.CreateAssertion("req01", IdPEntityId, "user01",
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, Acs, SpEntityId, new DateTime(2026, 12, 1, 3, 4, 5, 999, DateTimeKind.Utc), out id);
            Assert.That(AuthnAndIssueInstant(doc).Item1, Is.EqualTo("2026-12-01T03:04:05Z"), "秒未満は切り捨てる（IssueInstant などと同じ書き方）");

            doc = SAML2Bindings.CreateAssertion("req01", IdPEntityId, "user01",
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, Acs, SpEntityId, DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Local), out id);
            Assert.That(AuthnAndIssueInstant(doc).Item1, Does.StartWith("0001-01-01T"), "Local の最小値も、UTC に直して書ける");

            // 署名しても、AuthnInstant は渡した時刻
            doc = SAML2Bindings.CreateAssertion("req01", IdPEntityId, "user01",
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, Acs, SpEntityId, authnUtc, out id, TestCertificates.RsaPrivateKey());
            Assert.That(AuthnAndIssueInstant(doc).Item1, Is.EqualTo("2026-12-01T03:04:05Z"));

            // 受けない版は、AuthnInstant に今の時刻（IssueInstant と同じ）
            doc = SAML2Bindings.CreateAssertion("req01", IdPEntityId, "user01",
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, Acs, SpEntityId, out id);
            t = AuthnAndIssueInstant(doc);
            Assert.That(t.Item1, Is.EqualTo(t.Item2), "受けない版は従来どおり");
        }

        /// <summary>CreateAssertion（authnInstant を受ける版）：今より後の時刻は ArgumentOutOfRangeException。今より前・今は受ける。</summary>
        [Test]
        [Basis("SAML Core 2.0 2.7.2（AuthnInstant は認証した時刻。認証は済んだもの）")]
        [Basis("設計：SAML2Bindings.CreateAssertion（authnInstant を受ける版）の remarks（今より後の時刻は ArgumentOutOfRangeException）")]
        [Basis("#824")]
        public void CreateAssertion_AuthnInstant_Future_Throws()
        {
            string id;
            Assert.That(Assert.Throws<ArgumentOutOfRangeException>(() => SAML2Bindings.CreateAssertion("req01", IdPEntityId, "user01",
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, Acs, SpEntityId, DateTime.UtcNow.AddMinutes(1), out id)).ParamName, Is.EqualTo("authnInstant"));
            Assert.Throws<ArgumentOutOfRangeException>(() => SAML2Bindings.CreateAssertion("req01", IdPEntityId, "user01",
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, Acs, SpEntityId, DateTime.Now.AddMinutes(1), out id), "Local の未来も");

            Assert.That(SAML2Bindings.CreateAssertion("req01", IdPEntityId, "user01",
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, Acs, SpEntityId, DateTime.UtcNow, out id), Is.Not.Null, "今");
            Assert.That(SAML2Bindings.CreateAssertion("req01", IdPEntityId, "user01",
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, Acs, SpEntityId, DateTime.MinValue, out id), Is.Not.Null, "過去（どれだけ古くても、判断は SP がする）");
        }

        /// <summary>
        /// CreatePostResponse（authnInstant を受ける版）：署名を確かめられ、Assertion の AuthnInstant が渡した時刻になる。
        /// エラーの応答は Assertion を作らないので、時刻を使わない（未来の時刻でも例外にしない）。
        /// </summary>
        [Test]
        [Basis("SAML Core 2.0 2.7.2（AuthnInstant）")]
        [Basis("設計：SAML2Client.CreatePostResponse（authnInstant を受ける版）の remarks（エラーの応答は Assertion を作らないので、authnInstant を使わない）")]
        [Basis("#824")]
        public void CreatePostResponse_AuthnInstant()
        {
            RSA idp = TestCertificates.RsaPrivateKey();
            RSA[] idpPublic = new RSA[] { TestCertificates.RsaPublicKey() };
            DateTime authnUtc = DateTime.UtcNow.AddHours(-2);
            string expected = FormatConverter.ToW3cTimestamp(authnUtc);

            string post = SAML2Client.CreatePostResponse(IdPEntityId, Acs, SpEntityId, "req01",
                SAML2Enum.StatusCode.Success, null,
                "user01", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, null, authnUtc, idp);

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, post, idpPublic,
                IdPEntityId, SpEntityId, Acs, "req01", null, null, null);
            Assert.That(r.IsValid, Is.True, r.ReasonDescription);

            XmlDocument doc = new XmlDocument();
            doc.LoadXml(SAML2Bindings.DecodePost(post));
            Assert.That(AuthnAndIssueInstant(doc).Item1, Is.EqualTo(expected));

            // 受けない版は、今の時刻
            post = SAML2Client.CreatePostResponse(IdPEntityId, Acs, SpEntityId, "req01",
                SAML2Enum.StatusCode.Success, null,
                "user01", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, null, idp);
            doc = new XmlDocument();
            doc.LoadXml(SAML2Bindings.DecodePost(post));
            Tuple<string, string> t = AuthnAndIssueInstant(doc);
            Assert.That(t.Item1, Is.EqualTo(t.Item2));

            // エラーの応答は Assertion を作らない（未来の時刻でも例外にしない）
            post = SAML2Client.CreatePostResponse(IdPEntityId, Acs, SpEntityId, "req01",
                SAML2Enum.StatusCode.Responder, SAML2Enum.SecondLevelStatusCode.NoPassive,
                "", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified,
                3600, null, DateTime.UtcNow.AddHours(1), idp);
            doc = new XmlDocument();
            doc.LoadXml(SAML2Bindings.DecodePost(post));
            Assert.That(doc.GetElementsByTagName(SAML2Const.ElementAssertion, SAML2Const.UrnAssertion).Count, Is.EqualTo(0));

            // 成功の応答で未来の時刻は ArgumentOutOfRangeException、鍵の null は ArgumentNullException
            Assert.Throws<ArgumentOutOfRangeException>(() => SAML2Client.CreatePostResponse(IdPEntityId, Acs, SpEntityId, "req01",
                SAML2Enum.StatusCode.Success, null,
                "user01", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, null, DateTime.UtcNow.AddHours(1), idp));
            Assert.That(Assert.Throws<ArgumentNullException>(() => SAML2Client.CreatePostResponse(IdPEntityId, Acs, SpEntityId, "req01",
                SAML2Enum.StatusCode.Success, null,
                "user01", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, null, authnUtc, null)).ParamName, Is.EqualTo("rsa"));
        }

        #endregion

        #region 境界

        /// <summary>
        /// VerifyRequest（鍵を固定で渡す版）：鍵の並びが null なら ArgumentNullException。
        /// 並びの中の null は飛ばし、次の鍵を試す。
        /// </summary>
        [Test]
        public void VerifyRequest_KeyList()
        {
            using (RSA sp = RSA.Create(2048))
            {
                string id, iss, reqId;
                XmlDocument doc;
                string post = SAML2Client.CreatePostRequest(SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    SpEntityId, Acs, "relay01", sp, out id);

                Assert.That(SAML2Client.VerifyRequest(null, post, new RSA[] { null, sp }, out iss, out reqId, out doc), Is.True,
                    "null は飛ばす");
                Assert.That(reqId, Is.EqualTo(id));

                Assert.Throws<ArgumentNullException>(() =>
                    SAML2Client.VerifyRequest(null, post, (IEnumerable<RSA>)null, out iss, out reqId, out doc));
            }
        }

        /// <summary>CreatePostResponse / CreateRedirectResponse：issuer が空なら ArgumentNullException。</summary>
        [Test]
        public void CreateResponse_EmptyIssuer()
        {
            RSA idp = TestCertificates.RsaPrivateKey();

            Assert.Throws<ArgumentNullException>(() => SAML2Client.CreatePostResponse("", Acs, "req01",
                SAML2Enum.StatusCode.Success, "u", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified,
                3600, null, idp));
            Assert.Throws<ArgumentNullException>(() => SAML2Client.CreateRedirectResponse(null, Acs, "req01",
                SAML2Enum.StatusCode.Success, "u", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified,
                3600, null, "", Signer(idp)));
        }

        /// <summary>
        /// ResponseObject：responseParams が null なら ArgumentNullException。
        /// aud が配列の ResponseObject は、配列に期待する aud を含めば通る（RFC 7519 4.1.3）。
        /// </summary>
        [Test]
        [Basis("RFC 7519 4.1.3（aud は配列でもよい。自分を含まなければ拒否する）")]
        public void ResponseObject_Boundaries()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                JWS signer = new JWS_RS256_Param(rsa.ExportParameters(true));
                JWS verifier = new JWS_RS256_Param(rsa.ExportParameters(false));

                Assert.Throws<ArgumentNullException>(() =>
                    ResponseObject.Create((Dictionary<string, string>)null, signer, "https://as.example.com", "client01", DateTimeOffset.UtcNow));
                Assert.Throws<ArgumentNullException>(() =>
                    ResponseObject.Create((Dictionary<string, object>)null, signer, "https://as.example.com", "client01", DateTimeOffset.UtcNow));

                string arrayAud = signer.Create(new JObject(
                    new JProperty("code", "c1"),
                    new JProperty("iss", "https://as.example.com"),
                    new JProperty("aud", new JArray("other", "client01")),
                    new JProperty("exp", DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds())).ToString());

                JObject jobj;
                Assert.That(ResponseObject.Verify(arrayAud, verifier, "https://as.example.com", "client01", out jobj), Is.True);
                Assert.That(ResponseObject.Verify(arrayAud, verifier, "https://as.example.com", "client02", out jobj), Is.False);
            }
        }

        /// <summary>JwkSetDocument：ファイルが無ければ例外（設定の誤りを黙って通さない）。</summary>
        [Test]
        public void JwkSetDocument_MissingFile()
        {
            string etag;
            string path = Path.Combine(Path.GetTempPath(), "missing_" + Guid.NewGuid().ToString("N") + ".json");

            Assert.That(() => JwkSetDocument.Get(path, out etag), Throws.Exception);
        }

#if NETCOREAPP
        /// <summary>JwkSetDocument（設定を読む版）：JwkSetFilePath のファイルを返す（net10.0 だけ。構成を差し替える）。</summary>
        [Test]
        public void JwkSetDocument_ReadsConfig()
        {
            string path = Path.Combine(Path.GetTempPath(), "jwkset_" + Guid.NewGuid().ToString("N") + ".json");

            try
            {
                File.WriteAllText(path, "{\"keys\":[]}");

                WithConfig(new Dictionary<string, string> { { "JwkSetFilePath", path } }, () =>
                {
                    string etag;
                    Assert.That(JwkSetDocument.Get(out etag), Is.EqualTo("{\"keys\":[]}"));
                    Assert.That(etag, Is.Not.Empty);
                });
            }
            finally
            {
                File.Delete(path);
            }
        }
#endif

        #endregion

        #region 設定（CmnServerParams）を読む版

        /// <summary>
        /// 設定が空のとき：必須の値（IssuerId 等）が無ければ FrameworkException。
        /// RequirePkceS256 が無ければ plain も受ける。PreviousSigningCerFilePaths が無ければ何も足さない。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.CreateRedirectResponse・CreatePostResponse（設定を読む版）の remarks（CmnServerParams の値を使う。どれかが無ければ FrameworkException）")]
        public void ConfigOverloads_EmptyConfig()
        {
            Dictionary<string, string> p = new Dictionary<string, string> { { "code", "c1" } };

            Assert.Throws<FrameworkException>(() => ResponseObject.Create(p, "client01", DateTimeOffset.UtcNow.AddMinutes(5)));
            Assert.Throws<FrameworkException>(() => SAML2Client.CreatePostResponse(Acs, "req01", SAML2Enum.StatusCode.Success,
                "user01", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified, null));
            Assert.Throws<FrameworkException>(() => SAML2Client.CreateRedirectResponse(Acs, "req01", SAML2Enum.StatusCode.Success,
                "user01", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified, null, "relay01"));

            const string verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
            bool usedS256;
            Assert.That(OAuth2AndOIDCSpec.VerifyPkce("plain", verifier, verifier, out usedS256), Is.True, "既定は plain も受ける");

            XmlDocument metadata = SAML2Bindings.CreateMetadata(IdPEntityId, "CURRENT",
                new SAML2Enum.NameIDFormat[] { SAML2Enum.NameIDFormat.Unspecified },
                "https://idp.example.com/sso", "https://idp.example.com/sso");
            Assert.That(SAML2Bindings.AppendSigningCertificates(metadata), Is.EqualTo(0));
            Assert.Throws<ArgumentNullException>(() => SAML2Bindings.AppendSigningCertificates(null));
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

        /// <summary>汎用認証サイトと同じキーの、IdP / 認可サーバの設定</summary>
        private static Dictionary<string, string> ServerConfig()
        {
            return new Dictionary<string, string>
            {
                { "IssuerId", IdPEntityId },
                { "RsaPfxFilePath", TestCertificates.RsaPfx },
                { "RsaPfxPassword", TestCertificates.Password },
                { "Saml2AssertionExpireTimeSpanFromMinutes", "10" },
                { "RequirePkceS256", "true" },
                { "PreviousSigningCerFilePaths", TestCertificates.RsaCer + ", " + TestCertificates.PathOf("missing.cer") }
            };
        }

        /// <summary>
        /// 設定を読む版は、IssuerId・RsaPfxFilePath の鍵・有効期間・RequirePkceS256・PreviousSigningCerFilePaths を使う
        /// （net10.0 だけ。構成を差し替える）。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.CreateRedirectResponse・CreatePostResponse（設定を読む版）の remarks（CmnServerParams の値を使う。どれかが無ければ FrameworkException）")]
        public void ConfigOverloads_UseServerConfig()
        {
            WithConfig(ServerConfig(), () =>
            {
                RSA[] idpPublic = new RSA[] { TestCertificates.RsaPublicKey() };

                // ResponseObject：iss と鍵（kid 付き）
                string response = ResponseObject.Create(
                    new Dictionary<string, string> { { "code", "c1" }, { "expires_in", "3600" } }, "client01", DateTimeOffset.UtcNow.AddMinutes(5));
                Assert.That(ResponseObjectPayload(response)["expires_in"].Type, Is.EqualTo(JTokenType.Integer), "expires_in は数値（#797）");
                Assert.That(ResponseObjectPayload(ResponseObject.Create(
                    new Dictionary<string, object> { { "code", "c1" }, { "expires_in", 3600 } }, "client01", DateTimeOffset.UtcNow.AddMinutes(5)))["expires_in"].Type,
                    Is.EqualTo(JTokenType.Integer), "値の型を持つ版（#797）");
                Assert.Throws<ArgumentException>(() => ResponseObject.Create(
                    new Dictionary<string, string> { { "code", "c1" }, { "expires_in", "abc" } }, "client01", DateTimeOffset.UtcNow.AddMinutes(5)),
                    "設定を読む版も、読めない expires_in は ArgumentException（#797）");

                JObject jobj;
                Assert.That(ResponseObject.Verify(response, new JWS_RS256_X509(TestCertificates.RsaCer, ""),
                    IdPEntityId, "client01", out jobj), Is.True);

                JObject header = JObject.Parse(Encoding.UTF8.GetString(
                    CustomEncode.FromBase64UrlString(response.Split('.')[0])));
                Assert.That((string)header[JwtConst.kid], Is.Not.Null.And.Not.Empty, "kid で鍵を引かせる");
                Assert.That(header["jku"], Is.Null, "jku は入れない");

                // SAML2 の応答：issuer・鍵・有効期間（10 分）
                string query = SAML2Client.CreateRedirectResponse(Acs, "req01", SAML2Enum.StatusCode.Success,
                    "user01", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                    null, "relay01");
                SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(query, null, idpPublic,
                    IdPEntityId, Acs, "req01", "relay01", "relay01");
                Assert.That(r.IsValid, Is.True, r.ReasonDescription);
                Assert.That(r.NotOnOrAfter, Is.GreaterThan(DateTime.UtcNow.AddMinutes(9))
                    .And.LessThan(DateTime.UtcNow.AddMinutes(11)), "Saml2AssertionExpireTimeSpanFromMinutes（分）");

                string post = SAML2Client.CreatePostResponse(Acs, "req01", SAML2Enum.StatusCode.Success,
                    "user01", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport, null);
                SAML2VerifyResult r2 = SAML2Client.VerifyResponseWithReason(null, post, idpPublic,
                    IdPEntityId, Acs, "req01", null, null);
                Assert.That(r2.IsValid, Is.True, r2.ReasonDescription);

                // PKCE：RequirePkceS256 = true なら plain を断る
                const string verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
                bool usedS256;
                Assert.That(OAuth2AndOIDCSpec.VerifyPkce("plain", verifier, verifier, out usedS256), Is.False);
                Assert.That(OAuth2AndOIDCSpec.VerifyPkce("S256",
                    OAuth2AndOIDCClient.PKCE_S256_CodeChallengeMethod(verifier), verifier, out usedS256), Is.True);

                // メタデータ：読めるものだけ足す（読めないファイルは飛ばす）
                XmlDocument metadata = SAML2Bindings.CreateMetadata(IdPEntityId, "CURRENT",
                    new SAML2Enum.NameIDFormat[] { SAML2Enum.NameIDFormat.Unspecified },
                    "https://idp.example.com/sso", "https://idp.example.com/sso");
                Assert.That(SAML2Bindings.AppendSigningCertificates(metadata), Is.EqualTo(1));
            });
        }

        /// <summary>設定を読む版も、2 段目の状態コードを受ける（#794。net10.0 だけ。構成を差し替える）</summary>
        [Test]
        [Basis("SAML 2.0 Core 3.2.2.2（2 段目の状態コード）")]
        [Basis("設計：SAML2Client.CreateRedirectResponse・CreatePostResponse（設定を読む版。2 段目の状態コードを受ける）の remarks")]
        public void ConfigOverloads_SecondLevelStatusCode()
        {
            WithConfig(ServerConfig(), () =>
            {
                RSA[] idpPublic = new RSA[] { TestCertificates.RsaPublicKey() };

                string post = SAML2Client.CreatePostResponse(Acs, "req01",
                    SAML2Enum.StatusCode.Responder, SAML2Enum.SecondLevelStatusCode.NoPassive,
                    "", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified, null);
                SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, post, idpPublic,
                    IdPEntityId, Acs, "req01", null, null);
                Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.ErrorStatus), r.ReasonDescription);
                Assert.That(r.SecondLevelStatusCode, Is.EqualTo(SAML2Enum.SecondLevelStatusCode.NoPassive));

                string query = SAML2Client.CreateRedirectResponse(Acs, "req01",
                    SAML2Enum.StatusCode.Requester, SAML2Enum.SecondLevelStatusCode.RequestDenied,
                    "", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified, null, "relay01");
                SAML2VerifyResult r2 = SAML2Client.VerifyResponseWithReason(query, null, idpPublic,
                    IdPEntityId, Acs, "req01", "relay01", "relay01");
                Assert.That(r2.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.ErrorStatus), r2.ReasonDescription);
                Assert.That(r2.SecondLevelStatusCode, Is.EqualTo(SAML2Enum.SecondLevelStatusCode.RequestDenied));
            });
        }

        /// <summary>
        /// 有効期間が無い・数値でない・1 秒未満（#800）、RequirePkceS256 が true / false でなければ FrameworkException
        /// （黙って既定値で動かさない）。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.CreateRedirectResponse・CreatePostResponse（設定を読む版）の remarks（CmnServerParams の値を使う。どれかが無ければ FrameworkException）")]
        public void ConfigOverloads_InvalidValues()
        {
            foreach (string minutes in new string[] { null, "abc", "0", "-1", "0.01" }) // 0.01 分（0.6 秒）は 1 秒未満（#800）
            {
                Dictionary<string, string> config = ServerConfig();
                config.Remove("Saml2AssertionExpireTimeSpanFromMinutes");
                if (minutes != null)
                {
                    config.Add("Saml2AssertionExpireTimeSpanFromMinutes", minutes);
                }

                WithConfig(config, () =>
                {
                    Assert.Throws<FrameworkException>(() => SAML2Client.CreatePostResponse(Acs, "req01", SAML2Enum.StatusCode.Success,
                        "user01", SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.Unspecified, null),
                        "Saml2AssertionExpireTimeSpanFromMinutes = " + (minutes ?? "(なし)"));
                });
            }

            Dictionary<string, string> pkce = ServerConfig();
            pkce["RequirePkceS256"] = "yes";

            WithConfig(pkce, () =>
            {
                bool usedS256;
                Assert.Throws<FrameworkException>(() => OAuth2AndOIDCSpec.VerifyPkce("plain", "v", "v", out usedS256));
            });
        }
#endif

        #endregion
    }
}
