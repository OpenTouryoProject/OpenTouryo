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
//* クラス名        ：SAML2RequirementTests
//* クラス日本語名  ：SAML 2.0 の要求の一覧（ANALYSIS.requirement.md）の隙間を埋める単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/14  玄人 幸道         新規作成（#756）
//**********************************************************************************

using System;
using System.Security.Cryptography;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security;

namespace TestFramework.Authentication
{
    /// <summary>SAML 2.0 の要求の一覧（ANALYSIS.requirement.md）の隙間を埋める単体テスト</summary>
    /// <remarks>
    /// **要求の一覧（Framework/Authentication/ANALYSIS.requirement.md の 1 節）で「無い」だった行**を、ここで測る（#756）。
    /// 根拠（[Basis]）には、仕様の節と、一覧の行の ID（OTR-REQ-…）を並べる。
    /// 既に測っている行は、それぞれのテスト（SAML2ClientTests・SAML2AttackTests・IdPSideTests など）が受け持つ。
    ///
    /// 止まるテストは、正しい形（対照）が通ることを確かめてから、1 つだけ崩した入力を渡し、断ることを確かめる。
    /// </remarks>
    [TestFixture]
    public class SAML2RequirementTests
    {
        private const string SpEntityId = "https://sp.example.com/";
        private const string IdPSso = "https://idp.example.com/sso";

        #region 道具

        /// <summary>SP の役の検証（理由つきの版。IdP の証明書）</summary>
        private static SAML2VerifyResult VerifyAsSp(string queryString, string samlResponse, string expectedIssuer = SAML2BindingsTests.Issuer)
        {
            return SAML2Client.VerifyResponseWithReason(queryString, samlResponse, new RSA[] { TestCertificates.RsaPublicKey() },
                expectedIssuer, "", "", null, null);
        }

        /// <summary>IdP の鍵で署名した Redirect の応答（クエリ文字列）</summary>
        private static string SignedRedirectResponse()
        {
            string saml = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true).OuterXml;
            DigitalSignParam ds = new DigitalSignParam(
                TestCertificates.RsaPrivateKey().ExportParameters(true), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            return SAML2Bindings.EncodeAndSignRedirect(SAML2Enum.RequestOrResponse.Response, saml, "", ds);
        }

        /// <summary>クエリ文字列の Signature を、除く（null）か、値を替える</summary>
        private static string ReplaceSignature(string query, string newValue)
        {
            return Regex.Replace(query, "&Signature=[^&]*", newValue == null ? "" : "&Signature=" + newValue);
        }

        /// <summary>クエリ文字列の Signature の先頭の 1 文字を替える（Base64 の文字のまま、値を壊す）</summary>
        private static string BreakSignature(string query)
        {
            return Regex.Replace(query, "(&Signature=)(.)",
                m => m.Groups[1].Value + (m.Groups[2].Value == "A" ? "B" : "A"));
        }

        /// <summary>XML を、HTTP-POST Binding の値（Base64）にする</summary>
        private static string ToPost(XmlDocument doc)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(doc.OuterXml));
        }

        /// <summary>空白を保って読む（署名を崩さない）</summary>
        private static XmlDocument Load(string xml)
        {
            XmlDocument doc = new XmlDocument();
            doc.PreserveWhitespace = true;
            doc.LoadXml(xml);
            return doc;
        }

        /// <summary>SP の鍵で署名した、POST の要求（デコードした XML）</summary>
        private static string SignedPostRequestXml(RSA sp)
        {
            string id;
            string post = SAML2Client.CreatePostRequest2(SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                SpEntityId, SAML2BindingsTests.Recipient, IdPSso, sp, out id);
            return SAML2Bindings.DecodePost(post);
        }

        /// <summary>IdP の役の要求の検証（鍵を固定で渡す版）</summary>
        private static bool VerifyAsIdP(string queryString, string samlRequest, RSA sp, out string iss)
        {
            string id;
            XmlDocument req;
            return SAML2Client.VerifyRequest(queryString, samlRequest, new RSA[] { sp }, out iss, out id, out req);
        }

        #endregion

        #region SP の役：応答を受ける

        /// <summary>
        /// SP の役：HTTP-Redirect の応答で、Signature が無い・空・壊れているなら、SignatureInvalid で断る。
        /// 対照として、正しい署名なら通る（SigAlg が無い応答は SAML2ClientTests.Redirect_NoSigAlg）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Bindings 3.4.4.1（署名した Redirect の応答は、SigAlg と Signature を付け、受け手は受けた値で署名を確かめる）")]
        [Basis("OTR-REQ-SAML-BIND-3.4.4.1-3")]
        public void Sp_RedirectResponse_MissingOrBrokenSignature_Rejected()
        {
            string query = SignedRedirectResponse();
            Assert.That(VerifyAsSp(query, null).IsValid, Is.True, "対照：正しい署名");

            foreach (var c in new[] {
                new { Label = "Signature が無い", Query = ReplaceSignature(query, null) },
                new { Label = "Signature が空", Query = ReplaceSignature(query, "") },
                new { Label = "Signature が壊れている", Query = BreakSignature(query) } })
            {
                SAML2VerifyResult r = VerifyAsSp(c.Query, null);
                Assert.That(r.IsValid, Is.False, c.Label);
                Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.SignatureInvalid), c.Label);
            }
        }

        /// <summary>
        /// SP の役：Issuer は完全一致で比べる（大文字・小文字の違い、末尾の "/" の有無を同じとみなさない）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 1.3.1（xs:string の値は、完全な二進の比較で比べる。大文字・小文字を区別しない比較に頼らない）")]
        [Basis("OTR-REQ-SAML-CORE-1.3.1-1")]
        public void Sp_Issuer_ExactMatch()
        {
            XmlDocument res = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true);
            string post = SAML2Bindings.EncodeAndSignPost(res.OuterXml,
                SAML2Bindings.GetIdInResponse(res, SAML2Bindings.CreateNamespaceManager(res)), TestCertificates.RsaPrivateKey());

            Assert.That(VerifyAsSp(null, post).IsValid, Is.True, "対照：同じ Issuer");

            foreach (string other in new[] {
                SAML2BindingsTests.Issuer.ToUpperInvariant(),
                SAML2BindingsTests.Issuer.TrimEnd('/'),
                SAML2BindingsTests.Issuer + " " })
            {
                SAML2VerifyResult r = VerifyAsSp(null, post, other);
                Assert.That(r.IsValid, Is.False, "期待する Issuer : " + other);
                Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.IssuerMismatch), "期待する Issuer : " + other);
            }
        }

        /// <summary>
        /// SP の役：署名の対象から中身を外す変換（XPath）を付けた署名は、受けない。
        /// NameID を署名の外に出した署名は、NameID を書き換えなくても、書き換えても通らない（.NET の SignedXml は、既定で安全な変換だけを受ける）。
        /// 断るのは .NET の SignedXml.CheckSignature で、部品（SignedXml2.Verify）は Transform を確かめない。.NET が変わったら、ここで気付く。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 5.4.4（検証する側は、SAML のメッセージのどの中身も、署名から外されていないことを確かめる）")]
        [Basis("OTR-REQ-SAML-CORE-5.4.4-1")]
        public void Sp_SignatureWithExcludingTransform_Rejected()
        {
            foreach (bool edit in new[] { false, true })
            {
                XmlDocument res = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true);
                XmlNamespaceManager ns = SAML2Bindings.CreateNamespaceManager(res);
                string id = SAML2Bindings.GetIdInResponse(res, ns);

                SignedXml sx = new SignedXml(res);
                sx.SigningKey = TestCertificates.RsaPrivateKey();
                Reference reference = new Reference("#" + id);
                reference.AddTransform(new XmlDsigEnvelopedSignatureTransform());
                XmlDocument xpath = new XmlDocument();
                xpath.LoadXml("<XPath xmlns=\"http://www.w3.org/2000/09/xmldsig#\" xmlns:saml=\"" + SAML2Const.UrnAssertion + "\">"
                    + "not(ancestor-or-self::saml:NameID)</XPath>");
                XmlDsigXPathTransform transform = new XmlDsigXPathTransform();
                transform.LoadInnerXml(xpath.SelectNodes("/*"));
                reference.AddTransform(transform);
                reference.AddTransform(new XmlDsigExcC14NTransform());
                sx.AddReference(reference);
                sx.SignedInfo.CanonicalizationMethod = SignedXml.XmlDsigExcC14NTransformUrl;
                sx.ComputeSignature();
                res.DocumentElement.InsertAfter(res.ImportNode(sx.GetXml(), true),
                    res.SelectSingleNode(SAML2Const.XPathIssuerInResponse, ns));

                if (edit)
                {
                    res.SelectSingleNode(SAML2Const.XPathNameIDInAssertion, ns).InnerText = "admin";
                }

                SAML2VerifyResult r = VerifyAsSp(null, ToPost(res));
                Assert.That(r.IsValid, Is.False, edit ? "NameID を書き換えた" : "書き換えていない");
                Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.SignatureInvalid), edit ? "NameID を書き換えた" : "書き換えていない");
            }
        }

        #endregion

        #region SP の役：要求を送る

        /// <summary>
        /// SP の役：作る AuthnRequest は、SP の識別子の Issuer を 1 つ持ち、Issuer に Format を付けない（省くか entity の MUST を、省く形で満たす）。
        /// 構造の検証（VerifyByXPath）は、Issuer の無い要求を通さない（IdP の役の確かめ）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.1（Issuer は在り、要求した SP の識別子を持つ。Format は省くか entity）")]
        [Basis("OTR-REQ-SAML-PROF-4.1.4.1-1")]
        [Basis("OTR-REQ-SAML-PROF-4.1.4.1-2")]
        public void Request_Issuer()
        {
            string id;
            XmlDocument req = SAML2Bindings.CreateRequest(SpEntityId, SAML2Enum.ProtocolBinding.HttpPost,
                SAML2Enum.NameIDFormat.Unspecified, SAML2BindingsTests.Recipient, out id);
            XmlNamespaceManager ns = SAML2Bindings.CreateNamespaceManager(req);

            XmlNodeList issuers = req.SelectNodes(SAML2Const.XPathIssuerInRequest, ns);
            Assert.That(issuers.Count, Is.EqualTo(1));
            Assert.That(issuers[0].InnerText, Is.EqualTo(SpEntityId));
            Assert.That(((XmlElement)issuers[0]).HasAttribute("Format"), Is.False, "Format を付けない");
            Assert.That(SAML2Bindings.VerifyByXPath(req, SAML2Enum.SamlSchema.Request, ns), Is.True, "対照");

            issuers[0].ParentNode.RemoveChild(issuers[0]);
            Assert.That(SAML2Bindings.VerifyByXPath(req, SAML2Enum.SamlSchema.Request, ns), Is.False, "Issuer の無い要求");
        }

        #endregion

        #region IdP の役：要求を受ける

        /// <summary>
        /// IdP の役：HTTP-Redirect の要求で、Signature が無い・SigAlg も Signature も無い・Signature が壊れているなら、false。
        /// 署名の無い要求を受けるか（WantAuthnRequestsSigned）は使う側が決めるので、部品の行は「署名が無ければ、検証の結果が成功にならない」まで。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Bindings 3.4.4.1（署名した Redirect の要求は、SigAlg と Signature を付け、受け手は受けた値で署名を確かめる）")]
        [Basis("SAML 2.0 Core 3.2.1（要求の署名が在れば、受け手は確かめ、正しくなければ中身に頼らない）")]
        [Basis("OTR-REQ-SAML-BIND-3.4.4.1-5")]
        [Basis("OTR-REQ-SAML-CORE-3.2.1-1")]
        public void IdP_RedirectRequest_MissingOrBrokenSignature_False()
        {
            using (RSA sp = RSA.Create(2048))
            {
                DigitalSignParam ds = new DigitalSignParam(sp.ExportParameters(true), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                string id, iss;
                string query = SAML2Client.CreateRedirectRequest(
                    SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    SpEntityId, SAML2BindingsTests.Recipient, IdPSso, "relay01", ds, out id);

                Assert.That(VerifyAsIdP(query, null, sp, out iss), Is.True, "対照：正しい署名");
                Assert.That(VerifyAsIdP(ReplaceSignature(query, null), null, sp, out iss), Is.False, "Signature が無い");
                Assert.That(VerifyAsIdP(Regex.Replace(query, "&(Signature|SigAlg)=[^&]*", ""), null, sp, out iss), Is.False,
                    "SigAlg も Signature も無い");
                Assert.That(VerifyAsIdP(BreakSignature(query), null, sp, out iss), Is.False, "Signature が壊れている");
            }
        }

        /// <summary>
        /// IdP の役：HTTP-POST の要求（XML の中の署名）で、署名が無い・署名の値が壊れている・署名の後に中身（Issuer）を書き換えた要求は、false。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 3.2.1（要求の署名が在れば、受け手は確かめ、正しくなければ中身に頼らない）")]
        [Basis("SAML 2.0 Bindings 3.5.5.2（HTTP-POST の XML の中の署名）")]
        [Basis("OTR-REQ-SAML-CORE-3.2.1-1")]
        public void IdP_PostRequest_MissingOrBrokenSignature_False()
        {
            using (RSA sp = RSA.Create(2048))
            {
                string xml = SignedPostRequestXml(sp);
                string iss;
                Assert.That(VerifyAsIdP(null, ToPost(Load(xml)), sp, out iss), Is.True, "対照：正しい署名");

                XmlDocument unsigned = Load(xml);
                XmlNode signature = unsigned.DocumentElement["Signature", SAML2Const.UrnDSig];
                unsigned.DocumentElement.RemoveChild(signature);
                Assert.That(VerifyAsIdP(null, ToPost(unsigned), sp, out iss), Is.False, "署名が無い");

                XmlDocument broken = Load(xml);
                XmlNode value = broken.GetElementsByTagName("SignatureValue", SAML2Const.UrnDSig)[0];
                value.InnerText = (value.InnerText[0] == 'A' ? "B" : "A") + value.InnerText.Substring(1);
                Assert.That(VerifyAsIdP(null, ToPost(broken), sp, out iss), Is.False, "署名の値が壊れている");

                XmlDocument edited = Load(xml);
                edited.SelectSingleNode(SAML2Const.XPathIssuerInRequest, SAML2Bindings.CreateNamespaceManager(edited))
                    .InnerText = "https://evil.example.com/";
                Assert.That(VerifyAsIdP(null, ToPost(edited), sp, out iss), Is.False, "署名の後に Issuer を書き換えた");
            }
        }

        /// <summary>
        /// IdP の役：HTTP-POST の要求の署名の付け替え（XML Signature Wrapping）。
        /// 署名した元の要求を、偽の根（署名の無い AuthnRequest）の Extensions に包むと、偽の根の ID が元と違っても、同じでも、false。
        /// SP の役の応答の付け替え（SAML2AttackTests。#753）と同じ型を、要求の側に当てる。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 5.4.2（署名は、署名する要素の根の ID への同じ文書の参照を 1 つだけ持つ）")]
        [Basis("SAML 2.0 Core 1.3.4（ID を名乗る要素は、ちょうど 1 つでなければならない）")]
        [Basis("OTR-REQ-SAML-CORE-5.4.2-2")]
        public void IdP_PostRequest_SignatureWrapping_False()
        {
            using (RSA sp = RSA.Create(2048))
            {
                string xml = SignedPostRequestXml(sp);

                foreach (bool sameId in new[] { false, true })
                {
                    XmlDocument doc = Load(xml);
                    XmlNamespaceManager ns = SAML2Bindings.CreateNamespaceManager(doc);
                    XmlElement original = (XmlElement)doc.DocumentElement.CloneNode(true);
                    XmlElement root = doc.DocumentElement;

                    root.RemoveChild(root["Signature", SAML2Const.UrnDSig]);
                    if (!sameId) root.SetAttribute("ID", "s2evil");
                    root.SelectSingleNode(SAML2Const.XPathIssuerInRequest, ns).InnerText = "https://evil.example.com/";

                    XmlElement extensions = doc.CreateElement("samlp", "Extensions", SAML2Const.UrnProtocol);
                    extensions.AppendChild(original);
                    root.InsertAfter(extensions, root.SelectSingleNode(SAML2Const.XPathIssuerInRequest, ns));

                    string iss;
                    Assert.That(VerifyAsIdP(null, ToPost(doc), sp, out iss), Is.False, sameId ? "偽の根が同じ ID" : "偽の根が別の ID");
                }
            }
        }

        #endregion

        #region IdP の役：応答を作る

        /// <summary>
        /// IdP の役：作る応答・Assertion の形（Web Browser SSO の profile の MUST）。
        /// Issuer に Format を付けない、bearer の SubjectConfirmation、その SubjectConfirmationData に Recipient・NotOnOrAfter・InResponseTo、
        /// NotBefore を持たない、AudienceRestriction、AuthnStatement、時刻は UTC（Z）、Conditions の NotBefore は NotOnOrAfter より前。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.2（Errata 05 の E26。Issuer の Format・bearer の確認・SubjectConfirmationData・AudienceRestriction・AuthnStatement）")]
        [Basis("SAML 2.0 Core 1.3.3（時刻は UTC で、時差を書かない）")]
        [Basis("SAML 2.0 Core 2.5.1.2（両方在れば、NotBefore は NotOnOrAfter より前）")]
        [Basis("OTR-REQ-SAML-PROF-4.1.4.2-3")]
        [Basis("OTR-REQ-SAML-PROF-4.1.4.2-4")]
        [Basis("OTR-REQ-SAML-PROF-4.1.4.2-5")]
        [Basis("OTR-REQ-SAML-CORE-1.3.3-1")]
        [Basis("OTR-REQ-SAML-CORE-2.5.1.2-1")]
        public void IdP_ResponseShape()
        {
            XmlDocument res = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true);
            XmlNamespaceManager ns = SAML2Bindings.CreateNamespaceManager(res);

            foreach (string xpath in new[] { SAML2Const.XPathIssuerInResponse, SAML2Const.XPathIssuerInAssertion })
            {
                XmlElement issuer = (XmlElement)res.SelectSingleNode(xpath, ns);
                Assert.That(issuer.InnerText, Is.EqualTo(SAML2BindingsTests.Issuer), xpath);
                Assert.That(issuer.HasAttribute("Format"), Is.False, xpath + "：Format を付けない");
            }

            XmlElement confirmation = (XmlElement)res.SelectSingleNode(SAML2Const.XPathSubjectConfirmationInAssertion, ns);
            Assert.That(confirmation.GetAttribute("Method"), Is.EqualTo(SAML2Const.UrnMethodBearer));

            XmlElement data = (XmlElement)res.SelectSingleNode(SAML2Const.XPathSubjectConfirmationDataInAssertion, ns);
            Assert.That(data.GetAttribute("Recipient"), Is.EqualTo(SAML2BindingsTests.Recipient));
            Assert.That(data.GetAttribute("InResponseTo"), Is.EqualTo(SAML2BindingsTests.InResponseTo));
            Assert.That(data.HasAttribute("NotOnOrAfter"), Is.True);
            Assert.That(data.HasAttribute("NotBefore"), Is.False, "SubjectConfirmationData は NotBefore を持たない");

            Assert.That(res.SelectNodes(SAML2Const.XPathAudienceRestrictionInAssertion, ns).Count, Is.EqualTo(1));
            Assert.That(res.SelectNodes(SAML2Const.XPathAssertionInResponse + "/saml:AuthnStatement", ns).Count, Is.EqualTo(1));

            XmlElement conditions = (XmlElement)res.SelectSingleNode(SAML2Const.XPathConditionsInAssertion, ns);
            string[] times = new[] {
                res.DocumentElement.GetAttribute("IssueInstant"),
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathAssertionInResponse, ns)).GetAttribute("IssueInstant"),
                data.GetAttribute("NotOnOrAfter"), conditions.GetAttribute("NotBefore"), conditions.GetAttribute("NotOnOrAfter") };
            foreach (string time in times)
            {
                Assert.That(time, Does.Match(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$"), "UTC（Z）：" + time);
            }

            Assert.That(DateTime.Parse(conditions.GetAttribute("NotBefore")).ToUniversalTime(),
                Is.LessThan(DateTime.Parse(conditions.GetAttribute("NotOnOrAfter")).ToUniversalTime()), "NotBefore < NotOnOrAfter");
        }

        /// <summary>
        /// IdP の役：POST の応答の署名は、根（Response）の直下の、enveloped の署名で、根の ID への同じ文書の参照を 1 つだけ持つ。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 5.4.1（enveloped の署名を使う）")]
        [Basis("SAML 2.0 Core 5.4.2（根の ID への同じ文書の参照を 1 つだけ持つ。URI は \"#\" と ID）")]
        [Basis("OTR-REQ-SAML-CORE-5.4.2-3")]
        public void IdP_SignatureShape()
        {
            XmlDocument res = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true);
            string id = SAML2Bindings.GetIdInResponse(res, SAML2Bindings.CreateNamespaceManager(res));
            XmlDocument signed = Load(SAML2Bindings.DecodePost(
                SAML2Bindings.EncodeAndSignPost(res.OuterXml, id, TestCertificates.RsaPrivateKey())));

            XmlElement signature = signed.DocumentElement["Signature", SAML2Const.UrnDSig];
            Assert.That(signature, Is.Not.Null, "根の直下の署名");

            XmlNodeList references = signature.GetElementsByTagName("Reference", SAML2Const.UrnDSig);
            Assert.That(references.Count, Is.EqualTo(1));
            Assert.That(((XmlElement)references[0]).GetAttribute("URI"), Is.EqualTo("#" + id));

            bool enveloped = false;
            foreach (XmlElement transform in ((XmlElement)references[0]).GetElementsByTagName("Transform", SAML2Const.UrnDSig))
            {
                if (transform.GetAttribute("Algorithm") == SignedXml.XmlDsigEnvelopedSignatureTransformUrl) enveloped = true;
            }
            Assert.That(enveloped, Is.True, "enveloped の変換");
        }

        #endregion

        #region IdP の役：メタデータを作る

        /// <summary>
        /// IdP の役：作るメタデータは、根の EntityDescriptor に entityID を持ち、IDPSSODescriptor の protocolSupportEnumeration に
        /// SAML 2.0 の protocol の名前空間を含み、SingleSignOnService を 1 つ以上持ち、その ResponseLocation を省く。
        /// </summary>
        [Test]
        [Basis("SAML Metadata 2.0 2.3.2（EntityDescriptor の entityID は必須）")]
        [Basis("SAML Metadata 2.0 2.4.1（protocolSupportEnumeration は、SAML 2.0 の protocol の名前空間を含む）")]
        [Basis("SAML Metadata 2.0 2.4.3（IDPSSODescriptor は SingleSignOnService を 1 つ以上持ち、その ResponseLocation は省く）")]
        [Basis("OTR-REQ-SAML-META-2.3.2-1")]
        [Basis("OTR-REQ-SAML-META-2.4.1-1")]
        [Basis("OTR-REQ-SAML-META-2.4.3-1")]
        public void IdP_MetadataShape()
        {
            XmlDocument md = SAML2Bindings.CreateMetadata("https://idp.example.com/", "MIIBpem",
                new[] { SAML2Enum.NameIDFormat.Unspecified }, "https://idp.example.com/redirect", "https://idp.example.com/post");
            XmlNamespaceManager ns = new XmlNamespaceManager(md.NameTable);
            ns.AddNamespace("md", SAML2Const.UrnMetadata);

            XmlElement root = md.DocumentElement;
            Assert.That(root.LocalName, Is.EqualTo("EntityDescriptor"));
            Assert.That(root.GetAttribute("entityID"), Is.EqualTo("https://idp.example.com/"));

            XmlElement idp = (XmlElement)md.SelectSingleNode("/md:EntityDescriptor/md:IDPSSODescriptor", ns);
            Assert.That(idp.GetAttribute("protocolSupportEnumeration").Split(' '), Does.Contain(SAML2Const.UrnProtocol));

            XmlNodeList sso = md.SelectNodes("/md:EntityDescriptor/md:IDPSSODescriptor/md:SingleSignOnService", ns);
            Assert.That(sso.Count, Is.GreaterThanOrEqualTo(1));
            foreach (XmlElement e in sso)
            {
                Assert.That(e.HasAttribute("ResponseLocation"), Is.False, e.GetAttribute("Binding"));
            }
        }

        #endregion
    }
}
