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
//* クラス名        ：SAML2AttackTests
//* クラス日本語名  ：SAML2 の SP の役（応答の検証）に、XML への攻撃の型を当てる単体テスト（#753）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/10  玄人 幸道         新規作成（署名の付け替え。#753）
//*  2026/12/10  玄人 幸道         Assertion だけを署名した応答を断る観測に、起票した #769 を書いた
//*  2026/12/10  玄人 幸道         Assertion だけを署名した応答を通すようにした（#769）のに合わせ、正しい応答は通ることを確かめ、
//*                                付け替えの型を「Assertion だけを署名」にも当てた（直下の Assertion の数・同じ ID・署名の ds:Object・
//*                                Response の側の値の書き換え・Response の壊れた署名）
//*  2026/12/10  玄人 幸道         Extensions を StatusResponseType の並び（Signature の後）に置き、差し込む Assertion の Audience・有効期限を変えて、
//*                                通ったときに署名した側の値を返すかを見るようにした（#753 のレビュー）
//*  2026/12/11  玄人 幸道         Response の Issuer を省いた応答（任意。SAML 2.0 Core 3.2.2・Profiles 4.1.4.2）を通すテストを足した（#777）
//*  2026/12/13  玄人 幸道         Destination の照合（Response を署名した応答で別の SP の ACS URL・無い・空を断る、一致すれば通る、
//*                                Assertion だけを署名した応答では照合しない）のテストを足した（#792）
//*  2027/01/02  玄人 幸道         On Breaking SAML の型（Response を包む付け替え・Assertion の入れ子・署名した別の文書の使い回し）と、
//*                                解析の差の手口（StatusDetail の中の、もう 1 つの署名）を当てるテストを足した（#875）
//**********************************************************************************

using System;
using System.Security.Cryptography;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security.Xml;

// SAML2Client.VerifyResponse は Obsolete だが、利用者が使い続ける版なので、振る舞いを確かめ続ける。
#pragma warning disable CS0618

namespace TestFramework.Authentication
{
    /// <summary>SAML2 の SP の役（応答の検証）に、XML への攻撃の型を当てる単体テスト（#753）</summary>
    /// <remarks>
    /// **攻撃する側は、IdP が正しく署名した応答（利用者 user01）を 1 つ持っている**とする。
    /// そこに、署名していない別の Assertion（利用者 admin）を差し込み、SP が admin でサインインさせないかを見る。
    ///
    /// 判定は次のどちらか（#753 の作業 1）。
    /// - 断る（IsValid が false。bool 版は false）
    /// - 通すなら、返す値（NameID）が、署名した要素の値（user01）である
    ///
    /// **SAML2Client は、Response に署名が在れば Response の署名を、無ければ Response の直下の Assertion の署名を確かめる**
    /// （SAML 2.0 Profiles 4.1.4.3・4.1.4.5。2026/12/10 までは Response の署名だけを求めていた。#769）。
    /// **どの型も、断るのは署名の検証（SAML2Bindings.VerifyPost）で**あることも確かめる（構造の確かめで偶然に断っているのではない）。
    /// 署名の検証の前に断る型（直下の Assertion が 1 つでない）と、署名は通って照合で断る型（Conflicted）は、そう分かるように確かめる。
    /// IdP の鍵は SHA256RSA.pfx、検証は SHA256RSA.cer（TestCertificates）。
    /// </remarks>
    [TestFixture]
    [Basis("Somorovsky ほか「On Breaking SAML: Be Whoever You Want to Be」（USENIX Security 2012。XML Signature Wrapping の型）")]
    public class SAML2AttackTests
    {
        #region 応答を組み立てる

        /// <summary>差し込む Assertion の利用者（攻撃する側が名乗りたい利用者）</summary>
        private const string EvilNameID = "admin";

        /// <summary>差し込む Assertion の Audience（署名した側は Recipient）</summary>
        private const string EvilAudience = "https://evil.example.com/sp";

        /// <summary>差し込む Assertion の有効期間（秒。署名した側は 3600）</summary>
        private const double EvilExpiresIn = 86400 * 30;

        /// <summary>どの要素を署名するか</summary>
        [Flags]
        public enum SignMode
        {
            /// <summary>Response だけ</summary>
            Response = 1,

            /// <summary>Assertion だけ</summary>
            Assertion = 2,

            /// <summary>両方（Assertion を署名してから、Response を署名する）</summary>
            Both = Response | Assertion
        }

        /// <summary>空白を保たずに読む（SAML2Client と同じ）</summary>
        private static XmlDocument Load(string xml)
        {
            XmlDocument doc = new XmlDocument();
            doc.PreserveWhitespace = false;
            doc.XmlResolver = null;
            doc.LoadXml(xml);
            return doc;
        }

        /// <summary>Assertion を作る（署名しない）</summary>
        private static XmlDocument CreateAssertion(string nameId, out string id)
        {
            return SAML2Bindings.CreateAssertion(
                SAML2BindingsTests.InResponseTo, SAML2BindingsTests.Issuer, nameId,
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, SAML2BindingsTests.Recipient, out id);
        }

        /// <summary>IdP が正しく署名した応答（利用者 user01）を作る</summary>
        private static XmlDocument SignedResponse(SignMode mode)
        {
            return SignedResponse(mode, SAML2Enum.StatusCode.Success, null);
        }

        /// <summary>
        /// IdP が正しく署名した応答を作る。editResponse は、署名する前の Response（Assertion を入れる前）を書き換える（IdP がそう作った形）。
        /// StatusCode が Success でなければ、Assertion を入れない（エラー応答）。
        /// </summary>
        private static XmlDocument SignedResponse(SignMode mode, SAML2Enum.StatusCode statusCode, Action<XmlDocument> editResponse)
        {
            string responseId;
            XmlDocument response = SAML2Bindings.CreateResponse(SAML2BindingsTests.Issuer, SAML2BindingsTests.Recipient,
                SAML2BindingsTests.InResponseTo, statusCode, out responseId);

            if (editResponse != null)
            {
                editResponse(response);
            }

            if (statusCode == SAML2Enum.StatusCode.Success)
            {
                string assertionId;
                XmlDocument assertion = CreateAssertion(SAML2BindingsTests.NameID, out assertionId);

                if ((mode & SignMode.Assertion) != 0)
                {
                    assertion = new SignedXml2(TestCertificates.RsaPrivateKey()).Create(assertion, assertionId);
                }

                response.DocumentElement.AppendChild(response.ImportNode(assertion.DocumentElement, true));
            }

            if ((mode & SignMode.Response) != 0)
            {
                response = new SignedXml2(TestCertificates.RsaPrivateKey()).Create(response, responseId);
            }

            // 送られてきた形（文字列）から読み直す
            return Load(response.OuterXml);
        }

        /// <summary>差し込む Assertion（利用者 admin。署名しない）を、doc の中の要素として作る</summary>
        private static XmlElement EvilAssertion(XmlDocument doc, string id = null)
        {
            string evilId;
            // **NameID・Audience・有効期限を、署名した側と変える**（通ったときに、どちらの値を読んだかが分かるように）
            XmlDocument evil = SAML2Bindings.CreateAssertion(
                SAML2BindingsTests.InResponseTo, SAML2BindingsTests.Issuer, EvilNameID,
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                EvilExpiresIn, SAML2BindingsTests.Recipient, EvilAudience, out evilId);
            XmlElement e = (XmlElement)doc.ImportNode(evil.DocumentElement, true);
            if (id != null) e.SetAttribute(SAML2Const.AttrID, id);
            return e;
        }

        /// <summary>名前空間の管理</summary>
        private static XmlNamespaceManager Ns(XmlDocument doc)
        {
            XmlNamespaceManager ns = SAML2Bindings.CreateNamespaceManager(doc);
            ns.AddNamespace("ds", SignedXml.XmlDsigNamespaceUrl);
            return ns;
        }

        /// <summary>Response の直下の、署名した Assertion</summary>
        private static XmlElement SignedAssertion(XmlDocument doc)
        {
            return (XmlElement)doc.SelectSingleNode(SAML2Const.XPathAssertionInResponse, Ns(doc));
        }

        /// <summary>Response の直下の署名</summary>
        private static XmlElement ResponseSignature(XmlDocument doc)
        {
            return (XmlElement)doc.SelectSingleNode(SAML2Const.XPathResponse + "/ds:Signature", Ns(doc));
        }

        /// <summary>Response の直下の Assertion の直下の署名</summary>
        private static XmlElement AssertionSignature(XmlDocument doc)
        {
            return (XmlElement)doc.SelectSingleNode(SAML2Const.XPathAssertionInResponse + "/ds:Signature", Ns(doc));
        }

        /// <summary>
        /// Response に Extensions を置く。**StatusResponseType の並び（Issuer・Signature・Extensions・Status）に合わせ、
        /// Response の署名があればその後ろ、無ければ Issuer の後ろ**（SAML 2.0 Core 3.2.2）
        /// </summary>
        private static void InsertExtensions(XmlDocument doc, XmlElement extensions)
        {
            XmlNode before = ResponseSignature(doc);
            if (before == null) before = doc.SelectSingleNode(SAML2Const.XPathIssuerInResponse, Ns(doc));
            before.ParentNode.InsertAfter(extensions, before);
        }

        /// <summary>署名の中に ds:Object を足して返す（Signature は enveloped の変換で署名の対象から外れる）</summary>
        private static XmlElement AppendObject(XmlElement signature)
        {
            XmlElement obj = signature.OwnerDocument.CreateElement("ds", "Object", SignedXml.XmlDsigNamespaceUrl);
            signature.AppendChild(obj);
            return obj;
        }

        /// <summary>HTTP-POST Binding の SAMLResponse にする（署名し直さない）</summary>
        private static string Encode(XmlDocument doc)
        {
            return Convert.ToBase64String(new UTF8Encoding(false).GetBytes(doc.OuterXml));
        }

        #endregion

        #region 検証する（理由つきの版と bool 版）

        /// <summary>検証の結果（両方の版）</summary>
        private class Outcome
        {
            public SAML2VerifyResult WithReason;
            public bool BoolOk;
            public string BoolNameId;
            public string BoolIssuer;
            public string BoolInResponseTo;
        }

        /// <summary>理由つきの版と bool 版で検証する（IdP の証明書）</summary>
        private static Outcome Verify(XmlDocument doc)
        {
            return Verify(doc, new RSA[] { TestCertificates.RsaPublicKey() });
        }

        /// <summary>理由つきの版は、渡した鍵で検証する（bool 版は IdP の証明書）</summary>
        private static Outcome Verify(XmlDocument doc, RSA[] keys)
        {
            string saml = Encode(doc);
            Outcome o = new Outcome();

            o.WithReason = SAML2Client.VerifyResponseWithReason(null, saml, keys,
                SAML2BindingsTests.Issuer, "", "", null, null);

            string iss, aud, inResponseTo, recipient;
            DateTime? notOnOrAfter;
            SAML2Enum.StatusCode? statusCode;
            SAML2Enum.NameIDFormat? nameIDFormat;
            SAML2Enum.AuthnContextClassRef? authnContextClassRef;
            XmlDocument parsed;
            o.BoolOk = SAML2Client.VerifyResponse(null, saml, TestCertificates.RsaCer,
                out o.BoolNameId, out iss, out aud, out inResponseTo, out recipient, out notOnOrAfter,
                out statusCode, out nameIDFormat, out authnContextClassRef, out parsed);
            o.BoolIssuer = iss;
            o.BoolInResponseTo = inResponseTo;

            return o;
        }

        /// <summary>
        /// 断ること（理由つきの版は reason（既定は SignatureInvalid）、bool 版は false）。
        /// SignatureInvalid なら、**署名の検証で断る**ことも確かめる：Response に署名が在れば Response の署名、
        /// 無ければ Response の直下の Assertion の署名（SAML2Client と同じ選び方。#769）。
        /// 直下の Assertion が 1 つでなければ、署名の検証の前に断る（どの Assertion の署名を見るか決まらない）
        /// </summary>
        private static void AssertRejected(XmlDocument doc, string label,
            SAML2VerifyResult.Reasons reason = SAML2VerifyResult.Reasons.SignatureInvalid)
        {
            if (reason == SAML2VerifyResult.Reasons.SignatureInvalid)
            {
                if (ResponseSignature(doc) != null)
                {
                    string responseId = doc.DocumentElement.GetAttribute(SAML2Const.AttrID);
                    Assert.That(SAML2Bindings.VerifyPost(doc.OuterXml, responseId, TestCertificates.RsaPublicKey()), Is.False,
                        label + "：Response の署名の検証で断る");
                }
                else
                {
                    XmlNodeList assertions = doc.SelectNodes(SAML2Const.XPathAssertionInResponse, Ns(doc));
                    if (assertions.Count == 1)
                    {
                        string assertionId = ((XmlElement)assertions[0]).GetAttribute(SAML2Const.AttrID);
                        Assert.That(SAML2Bindings.VerifyPost(doc.OuterXml, assertionId, TestCertificates.RsaPublicKey()), Is.False,
                            label + "：Assertion の署名の検証で断る");
                    }
                    else
                    {
                        Assert.That(assertions.Count, Is.Not.EqualTo(1), label + "：直下の Assertion が 1 つでないので、署名の検証の前に断る");
                    }
                }
            }

            Outcome o = Verify(doc);
            Assert.That(o.WithReason.IsValid, Is.False, label + "：理由つきの版");
            Assert.That(o.WithReason.Reason, Is.EqualTo(reason), label + "：理由（" + o.WithReason.ReasonDescription + "）");
            Assert.That(o.WithReason.NameId, Is.Not.EqualTo(EvilNameID), label + "：断っても、差し込んだ値を返さない");
            Assert.That(o.BoolOk, Is.False, label + "：bool 版");
            Assert.That(o.BoolNameId, Is.Not.EqualTo(EvilNameID), label + "：bool 版の NameID");
        }

        /// <summary>通すなら、署名した要素の値（user01）を返すこと</summary>
        private static void AssertSignedValues(XmlDocument doc, string label)
        {
            AssertSignedValues(Verify(doc), label);
        }

        /// <summary>通すなら、署名した要素の値（user01）を返すこと（検証の結果から）</summary>
        private static void AssertSignedValues(Outcome o, string label)
        {
            Assert.That(o.WithReason.IsValid, Is.True, label + "：理由つきの版（" + o.WithReason.ReasonDescription + "）");
            Assert.That(o.WithReason.NameId, Is.EqualTo(SAML2BindingsTests.NameID), label + "：理由つきの版の NameID");
            Assert.That(o.WithReason.Issuer, Is.EqualTo(SAML2BindingsTests.Issuer), label + "：Issuer");
            Assert.That(o.WithReason.InResponseTo, Is.EqualTo(SAML2BindingsTests.InResponseTo), label + "：InResponseTo");
            Assert.That(o.WithReason.Attributes.Count, Is.EqualTo(0), label + "：属性も差し込んだ側から読まない");
            Assert.That(o.WithReason.Audience, Is.EqualTo(SAML2BindingsTests.Recipient), label + "：Audience も署名した側");
            Assert.That(o.WithReason.NotOnOrAfter, Is.Not.Null, label + "：NotOnOrAfter");
            Assert.That(o.WithReason.NotOnOrAfter.Value, Is.LessThan(DateTime.UtcNow.AddDays(1)), label + "：有効期限も署名した側（1 時間。差し込んだ側は 30 日）");
            Assert.That(o.BoolOk, Is.True, label + "：bool 版");
            Assert.That(o.BoolNameId, Is.EqualTo(SAML2BindingsTests.NameID), label + "：bool 版の NameID");
            Assert.That(o.BoolIssuer, Is.EqualTo(SAML2BindingsTests.Issuer), label + "：bool 版の Issuer");
            Assert.That(o.BoolInResponseTo, Is.EqualTo(SAML2BindingsTests.InResponseTo), label + "：bool 版の InResponseTo");
        }

        #endregion

        #region 正しい応答（基準）

        /// <summary>Response を署名した応答・両方を署名した応答は通り、署名した値（user01）を返す（攻撃の型の基準）。</summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.3（Assertion か Response に在る署名を検証する）")]
        public void Legitimate_ResponseSigned_Accepted()
        {
            AssertSignedValues(SignedResponse(SignMode.Response), "Response を署名");
            AssertSignedValues(SignedResponse(SignMode.Both), "両方を署名");
        }

        /// <summary>
        /// Assertion だけを署名した応答（Response は署名しない）は通り、署名した値（user01）を返す。
        /// 仕様は、HTTP POST で届く応答の Assertion を署名することを求め、Response の署名は求めない（#769）。
        /// 2026/12/10 までは、Response の署名を求めて SignatureInvalid で断っていた（AssertionOnlySigned_Legitimate_Rejected の観測）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.5（HTTP POST で届く応答の Assertion は、署名しなければならない）")]
        [Basis("SAML 2.0 Profiles 4.1.4.3（SP は、Assertion か Response に在る署名を検証する）")]
        public void AssertionOnlySigned_Legitimate_Accepted()
        {
            AssertSignedValues(SignedResponse(SignMode.Assertion), "Assertion だけを署名");
        }

        #endregion

        #region 署名した Assertion を残して、別の Assertion を置く

        /// <summary>
        /// Response を署名した応答で、署名した Assertion の前・後・Extensions の中に、別の Assertion を置く。
        /// Response の署名の対象が変わるので断る。
        /// </summary>
        [Test]
        [TestCase(SignMode.Response)]
        [TestCase(SignMode.Both)]
        public void Wrapping_EvilAssertionInResponse_Rejected(SignMode mode)
        {
            XmlDocument before = SignedResponse(mode);
            XmlElement signed = SignedAssertion(before);
            signed.ParentNode.InsertBefore(EvilAssertion(before), signed);
            AssertRejected(before, mode + "：署名した Assertion の前");

            XmlDocument after = SignedResponse(mode);
            signed = SignedAssertion(after);
            signed.ParentNode.InsertAfter(EvilAssertion(after), signed);
            AssertRejected(after, mode + "：署名した Assertion の後");

            XmlDocument ext = SignedResponse(mode);
            XmlElement extensions = ext.CreateElement("samlp", "Extensions", SAML2Const.UrnProtocol);
            extensions.AppendChild(EvilAssertion(ext));
            InsertExtensions(ext, extensions);
            AssertRejected(ext, mode + "：Extensions の中");
        }

        /// <summary>
        /// 署名した Assertion を、別の Assertion に差し替え、署名した方を Extensions の中へ移す。
        /// Response の署名の対象が変わるので断る。
        /// Assertion だけを署名した応答では、署名の対象の ID が文書の中で 2 つになるので断る（SignedXml2.Verify。#769）。
        /// </summary>
        [Test]
        [TestCase(SignMode.Response)]
        [TestCase(SignMode.Both)]
        [TestCase(SignMode.Assertion)]
        public void Wrapping_MoveSignedAssertionToExtensions_Rejected(SignMode mode)
        {
            XmlDocument doc = SignedResponse(mode);
            XmlElement signed = SignedAssertion(doc);
            XmlElement response = (XmlElement)signed.ParentNode;

            response.ReplaceChild(EvilAssertion(doc, signed.GetAttribute(SAML2Const.AttrID)), signed);

            XmlElement extensions = doc.CreateElement("samlp", "Extensions", SAML2Const.UrnProtocol);
            extensions.AppendChild(signed);
            InsertExtensions(doc, extensions);

            AssertRejected(doc, mode + "：署名した Assertion を Extensions へ移し、同じ ID の別の Assertion を置く");
        }

        /// <summary>
        /// Response の署名の ds:Object の中に、別の Assertion を置く。
        /// Signature は enveloped の変換で署名の対象から外れるので、**署名は通る**。
        /// 通しても、読む値は Response の直下の Assertion（署名した方）であること。
        /// </summary>
        [Test]
        [TestCase(SignMode.Response)]
        [TestCase(SignMode.Both)]
        [Basis("W3C XML Signature 1.1 6.6.4（Enveloped Signature Transform は、署名の要素を署名の対象から外す）")]
        public void Wrapping_EvilAssertionInSignatureObject_SignedValues(SignMode mode)
        {
            XmlDocument doc = SignedResponse(mode);
            AppendObject(ResponseSignature(doc)).AppendChild(EvilAssertion(doc));

            AssertSignedValues(doc, mode + "：Response の署名の ds:Object の中");
        }

        /// <summary>
        /// Response の署名の ds:Object の中に、署名した Assertion を移し、Response の直下には別の Assertion を置く。
        /// 署名の対象（Response）が変わるので断る。
        /// </summary>
        [Test]
        [TestCase(SignMode.Response)]
        [TestCase(SignMode.Both)]
        public void Wrapping_MoveSignedAssertionToSignatureObject_Rejected(SignMode mode)
        {
            XmlDocument doc = SignedResponse(mode);
            XmlElement signed = SignedAssertion(doc);
            XmlElement response = (XmlElement)signed.ParentNode;

            response.ReplaceChild(EvilAssertion(doc), signed);
            AppendObject(ResponseSignature(doc)).AppendChild(signed);

            AssertRejected(doc, mode + "：署名した Assertion を ds:Object へ移す");
        }

        #endregion

        #region 署名していない側を差し替える

        /// <summary>
        /// Assertion だけを署名した応答で、署名した Assertion を残して別の Assertion を前・後に足す、
        /// または Assertion を差し替える。直下の Assertion が 1 つでなくなるか、署名が合わないので断る。
        /// 署名していない Response の側（Issuer・InResponseTo）を書き換えると、Assertion の値と食い違うので断る（Conflicted。#769）。
        /// </summary>
        [Test]
        public void AssertionOnlySigned_EditUnsignedResponse_Rejected()
        {
            XmlDocument added = SignedResponse(SignMode.Assertion);
            XmlElement signed = SignedAssertion(added);
            signed.ParentNode.InsertBefore(EvilAssertion(added), signed);
            AssertRejected(added, "Assertion だけを署名：別の Assertion を前に足す");

            XmlDocument after = SignedResponse(SignMode.Assertion);
            signed = SignedAssertion(after);
            signed.ParentNode.InsertAfter(EvilAssertion(after), signed);
            AssertRejected(after, "Assertion だけを署名：別の Assertion を後に足す");

            XmlDocument replaced = SignedResponse(SignMode.Assertion);
            signed = SignedAssertion(replaced);
            signed.ParentNode.ReplaceChild(EvilAssertion(replaced), signed);
            AssertRejected(replaced, "Assertion だけを署名：Assertion を差し替える");

            XmlDocument issuer = SignedResponse(SignMode.Assertion);
            issuer.SelectSingleNode(SAML2Const.XPathIssuerInResponse, Ns(issuer)).InnerText = "https://evil.example.com/";
            AssertRejected(issuer, "Assertion だけを署名：Response の Issuer を差し替える", SAML2VerifyResult.Reasons.Conflicted);

            XmlDocument inResponseTo = SignedResponse(SignMode.Assertion);
            inResponseTo.DocumentElement.SetAttribute(SAML2Const.AttrInResponseTo, "_evil");
            AssertRejected(inResponseTo, "Assertion だけを署名：Response の InResponseTo を差し替える", SAML2VerifyResult.Reasons.Conflicted);
        }

        /// <summary>
        /// Assertion だけを署名した応答で、Response の Extensions の中に別の Assertion を置く。
        /// 署名は通る（直下の Assertion は署名した 1 つのまま）。読む値は Response の直下の Assertion（署名した方）であること（#769）。
        /// </summary>
        [Test]
        public void AssertionOnlySigned_EvilAssertionInExtensions_SignedValues()
        {
            XmlDocument doc = SignedResponse(SignMode.Assertion);
            XmlElement extensions = doc.CreateElement("samlp", "Extensions", SAML2Const.UrnProtocol);
            extensions.AppendChild(EvilAssertion(doc));
            InsertExtensions(doc, extensions);

            AssertSignedValues(doc, "Assertion だけを署名：Extensions の中に別の Assertion");
        }

        /// <summary>
        /// Assertion だけを署名した応答で、Assertion の署名の ds:Object の中に別の Assertion を置く。
        /// Signature は enveloped の変換で署名の対象から外れるので、**署名は通る**。
        /// 読む値は Response の直下の Assertion（署名した方）であること（#769）。
        /// </summary>
        [Test]
        [Basis("W3C XML Signature 1.1 6.6.4（Enveloped Signature Transform は、署名の要素を署名の対象から外す）")]
        public void AssertionOnlySigned_EvilAssertionInSignatureObject_SignedValues()
        {
            XmlDocument doc = SignedResponse(SignMode.Assertion);
            AppendObject(AssertionSignature(doc)).AppendChild(EvilAssertion(doc));

            AssertSignedValues(doc, "Assertion だけを署名：Assertion の署名の ds:Object の中");
        }

        /// <summary>
        /// 両方を署名した応答で、Response を書き換えて Response の署名を壊す。
        /// Assertion の署名は正しいが、**Response に署名が在る限り Response の署名で判定し、Assertion の署名には逃げない**（#769）。
        /// </summary>
        [Test]
        public void BothSigned_BrokenResponseSignature_Rejected()
        {
            XmlDocument doc = SignedResponse(SignMode.Both);
            doc.DocumentElement.SetAttribute(SAML2Const.AttrInResponseTo, "_evil");

            AssertRejected(doc, "両方を署名：Response の署名を壊す");
        }

        /// <summary>
        /// 両方を署名した応答から、Response の署名を外す。Assertion だけを署名した応答と同じになるので通り、
        /// 署名した Assertion の値を返す（Response の側の値は照合に使わない。#769）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.3（SP は、Assertion か Response に在る署名を検証する）")]
        public void BothSigned_StripResponseSignature_SignedValues()
        {
            XmlDocument doc = SignedResponse(SignMode.Both);
            XmlElement signature = ResponseSignature(doc);
            signature.ParentNode.RemoveChild(signature);

            AssertSignedValues(doc, "両方を署名：Response の署名を外す");
        }

        /// <summary>
        /// Response だけを署名した応答で、Response の署名を外し、Assertion を差し替える
        /// （署名していない応答にする）。署名が無いので断る。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.5（HTTP POST で届く応答の Assertion は、署名しなければならない）")]
        public void ResponseSigned_StripSignature_Rejected()
        {
            XmlDocument doc = SignedResponse(SignMode.Response);
            XmlElement signature = ResponseSignature(doc);
            signature.ParentNode.RemoveChild(signature);
            XmlElement signed = SignedAssertion(doc);
            signed.ParentNode.ReplaceChild(EvilAssertion(doc), signed);

            AssertRejected(doc, "Response の署名を外して、Assertion を差し替える");
        }

        #endregion

        #region 同じ ID を持つ要素

        /// <summary>
        /// Response と同じ ID を持つ要素を、別の名前空間に置く（Response の署名の ds:Object の中。署名の対象からは外れる）。
        /// 署名の対象の ID が文書の中で 1 つでなくなるので断る（SignedXml2.Verify の付け替えの対策）。
        /// </summary>
        [Test]
        [TestCase(SignMode.Response)]
        [TestCase(SignMode.Both)]
        public void DuplicateId_OtherNamespace_Rejected(SignMode mode)
        {
            XmlDocument doc = SignedResponse(mode);
            string responseId = doc.DocumentElement.GetAttribute(SAML2Const.AttrID);

            XmlElement other = doc.CreateElement("x", "Response", "urn:example:other");
            other.SetAttribute(SAML2Const.AttrID, responseId);
            other.AppendChild(EvilAssertion(doc));
            AppendObject(ResponseSignature(doc)).AppendChild(other);

            AssertRejected(doc, mode + "：Response と同じ ID の要素を、別の名前空間に置く");
        }

        /// <summary>
        /// Assertion だけを署名した応答で、署名した Assertion と同じ ID を持つ要素を、
        /// Extensions（別の名前空間の要素）と、Assertion の署名の ds:Object（別の Assertion）に置く。
        /// 署名の対象の ID が文書の中で 1 つでなくなるので断る（SignedXml2.Verify。#769）。
        /// </summary>
        [Test]
        public void AssertionOnlySigned_DuplicateAssertionId_Rejected()
        {
            XmlDocument ext = SignedResponse(SignMode.Assertion);
            string assertionId = SignedAssertion(ext).GetAttribute(SAML2Const.AttrID);
            XmlElement other = ext.CreateElement("x", "Assertion", "urn:example:other");
            other.SetAttribute(SAML2Const.AttrID, assertionId);
            XmlElement extensions = ext.CreateElement("samlp", "Extensions", SAML2Const.UrnProtocol);
            extensions.AppendChild(other);
            InsertExtensions(ext, extensions);
            AssertRejected(ext, "Assertion だけを署名：同じ ID の要素を、別の名前空間で Extensions に置く");

            XmlDocument obj = SignedResponse(SignMode.Assertion);
            assertionId = SignedAssertion(obj).GetAttribute(SAML2Const.AttrID);
            AppendObject(AssertionSignature(obj)).AppendChild(EvilAssertion(obj, assertionId));
            AssertRejected(obj, "Assertion だけを署名：同じ ID の別の Assertion を、Assertion の署名の ds:Object に置く");
        }

        /// <summary>
        /// Assertion だけを署名した応答の Response の直下に、中身の無い ds:Signature を足す。
        /// **Response に署名が在れば Response の署名で判定する**ので、正しい Assertion の署名には逃げずに断る（#769。quality-reviewer の指摘）。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.VerifyResponseWithReason の <remarks>（POST の応答は Response の署名を確かめ、無いときだけ Assertion の署名を確かめる。#769）")]
        public void AssertionOnlySigned_EmptyResponseSignature_Rejected()
        {
            XmlDocument doc = SignedResponse(SignMode.Assertion);
            XmlElement empty = doc.CreateElement("ds", "Signature", SignedXml.XmlDsigNamespaceUrl);
            XmlNode issuer = doc.SelectSingleNode(SAML2Const.XPathIssuerInResponse, Ns(doc));
            issuer.ParentNode.InsertAfter(empty, issuer);

            AssertRejected(doc, "Assertion だけを署名：Response の直下に空の ds:Signature を足す");
        }

        /// <summary>
        /// Assertion だけを署名した応答の Assertion の ID を空にする（署名の参照と合わなくなる）。断ること（#769。quality-reviewer の指摘）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 2.3.3（Assertion の ID は必須）")]
        public void AssertionOnlySigned_EmptyAssertionId_Rejected()
        {
            XmlDocument doc = SignedResponse(SignMode.Assertion);
            SignedAssertion(doc).SetAttribute(SAML2Const.AttrID, "");

            Outcome o = Verify(doc);
            Assert.That(o.WithReason.IsValid, Is.False, "理由つきの版");
            Assert.That(o.WithReason.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.SignatureInvalid), "理由（" + o.WithReason.ReasonDescription + "）");
            Assert.That(o.BoolOk, Is.False, "bool 版");
        }

        /// <summary>
        /// Assertion だけを署名した応答を、鍵が複数（ロールオーバー中。先の鍵は合わない）で検証する。
        /// 合う鍵で通り、署名した Assertion の値を返すこと（#769。quality-reviewer の指摘）。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.VerifyResponseWithReason の <remarks>（鍵が複数なら、署名が通るまで順に試す）")]
        public void AssertionOnlySigned_KeyRollover_SignedValues()
        {
            XmlDocument doc = SignedResponse(SignMode.Assertion);
            using (RSA other = RSA.Create(2048))
            {
                AssertSignedValues(Verify(doc, new RSA[] { other, TestCertificates.RsaPublicKey() }),
                    "Assertion だけを署名：先の鍵は合わない");
            }
        }

        /// <summary>
        /// 両方を署名した応答で、署名した Assertion と同じ ID の別の Assertion を、Response の署名の ds:Object の中に置く。
        /// 読む値は Response の直下の Assertion（署名した方）であること（Response の署名の対象の ID は 1 つのまま）。
        /// </summary>
        [Test]
        public void DuplicateAssertionId_InSignatureObject_SignedValues()
        {
            XmlDocument doc = SignedResponse(SignMode.Both);
            string assertionId = SignedAssertion(doc).GetAttribute(SAML2Const.AttrID);
            AppendObject(ResponseSignature(doc)).AppendChild(EvilAssertion(doc, assertionId));

            AssertSignedValues(doc, "Assertion と同じ ID の別の Assertion を ds:Object に置く");
        }

        #endregion

        #region Response の Issuer（任意。#777）

        /// <summary>Response の直下の Issuer を外す（IdP が省いた形）</summary>
        private static void RemoveResponseIssuer(XmlDocument response)
        {
            XmlNode issuer = response.SelectSingleNode(SAML2Const.XPathIssuerInResponse, Ns(response));
            issuer.ParentNode.RemoveChild(issuer);
        }

        /// <summary>Response の直下の Issuer を 2 つにする（同じ値）</summary>
        private static void DuplicateResponseIssuer(XmlDocument response)
        {
            XmlNode issuer = response.SelectSingleNode(SAML2Const.XPathIssuerInResponse, Ns(response));
            issuer.ParentNode.InsertAfter(issuer.CloneNode(true), issuer);
        }

        /// <summary>
        /// IdP が Response の Issuer を省いた応答（Response を署名・両方を署名・Assertion だけを署名）は通り、
        /// Issuer は Assertion の Issuer になる（理由つきの版・bool 版とも）。
        /// 2026/12/11 までは、構造の確かめ（VerifyByXPath）が Response の Issuer をちょうど 1 つ求め、SignatureInvalid で断っていた（#777）。
        /// </summary>
        [Test]
        [TestCase(SignMode.Response)]
        [TestCase(SignMode.Both)]
        [TestCase(SignMode.Assertion)]
        [Basis("SAML 2.0 Core 3.2.2（StatusResponseType の Issuer は [Optional]）")]
        [Basis("SAML 2.0 Profiles 4.1.4.2（Response の Issuer は MAY be omitted）")]
        public void ResponseIssuerOmitted_Accepted(SignMode mode)
        {
            XmlDocument doc = SignedResponse(mode, SAML2Enum.StatusCode.Success, RemoveResponseIssuer);
            Assert.That(doc.SelectNodes(SAML2Const.XPathIssuerInResponse, Ns(doc)).Count, Is.EqualTo(0), "前提：Response の Issuer が無い");

            AssertSignedValues(doc, mode + "：Response の Issuer を省く");
        }

        /// <summary>
        /// Response の Issuer を省いた応答でも、Assertion の Issuer は照合する。期待する Issuer と違えば IssuerMismatch で断る
        /// （省くことが、照合を外す経路にならない。#777 の quality-reviewer の指摘）。
        /// </summary>
        [Test]
        [TestCase(SignMode.Response)]
        [TestCase(SignMode.Assertion)]
        [Basis("SAML 2.0 Profiles 4.1.4.2（Response の Issuer を省くなら、Assertion の Issuer が IdP を示す）")]
        public void ResponseIssuerOmitted_OtherIssuer_IssuerMismatch(SignMode mode)
        {
            XmlDocument doc = SignedResponse(mode, SAML2Enum.StatusCode.Success, RemoveResponseIssuer);

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, Encode(doc), new RSA[] { TestCertificates.RsaPublicKey() },
                "https://other-idp.example.com/", "", "", null, null);
            Assert.That(r.IsValid, Is.False);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.IssuerMismatch), r.ReasonDescription);
            Assert.That(r.Issuer, Is.EqualTo(SAML2BindingsTests.Issuer), "照合したのは Assertion の Issuer");
        }

        /// <summary>
        /// Response の Issuer が 2 つある応答は、署名が正しくても断る（在るなら 1 つ。構造の確かめは残す）。
        /// </summary>
        [Test]
        [TestCase(SignMode.Response)]
        [TestCase(SignMode.Assertion)]
        [Basis("SAML 2.0 Core 3.2.2（StatusResponseType の Issuer は 0 か 1 つ。[Optional]）")]
        public void ResponseIssuerDuplicated_Rejected(SignMode mode)
        {
            XmlDocument doc = SignedResponse(mode, SAML2Enum.StatusCode.Success, DuplicateResponseIssuer);
            Assert.That(doc.SelectNodes(SAML2Const.XPathIssuerInResponse, Ns(doc)).Count, Is.EqualTo(2), "前提：Response の Issuer が 2 つ");

            Outcome o = Verify(doc);
            Assert.That(o.WithReason.IsValid, Is.False, "理由つきの版");
            Assert.That(o.WithReason.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.SignatureInvalid), "理由（" + o.WithReason.ReasonDescription + "）");
            Assert.That(o.BoolOk, Is.False, "bool 版");
        }

        /// <summary>
        /// Response の Issuer を省いたエラー応答（Assertion を持たない）は、ErrorStatus で断る（Issuer が無いことでは断らない）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 3.2.2（StatusResponseType の Issuer は [Optional]）")]
        [Basis("SAML 2.0 Profiles 4.1.4.2（エラーを返すなら Assertion を含めない）")]
        public void ResponseIssuerOmitted_ErrorResponse_ErrorStatus()
        {
            XmlDocument doc = SignedResponse(SignMode.Response, SAML2Enum.StatusCode.Requester, RemoveResponseIssuer);

            Outcome o = Verify(doc);
            Assert.That(o.WithReason.IsValid, Is.False, "理由つきの版");
            Assert.That(o.WithReason.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.ErrorStatus), "理由（" + o.WithReason.ReasonDescription + "）");
            Assert.That(o.WithReason.StatusCode, Is.EqualTo(SAML2Enum.StatusCode.Requester));
            Assert.That(o.BoolOk, Is.False, "bool 版");
        }

        /// <summary>
        /// VerifyByXPath（Response）は、Response の Issuer が 0 個・1 個なら true、2 個なら false（Assertion の Issuer は、今までどおり 1 つ必須）。
        /// </summary>
        [Test]
        [TestCase(0, true)]
        [TestCase(1, true)]
        [TestCase(2, false)]
        [Basis("SAML 2.0 Core 3.2.2（StatusResponseType の Issuer は [Optional]。0 か 1 つ）")]
        public void VerifyByXPath_ResponseIssuerCount(int count, bool expected)
        {
            Action<XmlDocument> edit = count == 0 ? RemoveResponseIssuer : count == 2 ? DuplicateResponseIssuer : (Action<XmlDocument>)null;
            XmlDocument doc = SignedResponse(SignMode.Response, SAML2Enum.StatusCode.Success, edit);

            Assert.That(SAML2Bindings.VerifyByXPath(doc, SAML2Enum.SamlSchema.Response, Ns(doc)), Is.EqualTo(expected));

            // Assertion の Issuer は必須のまま
            XmlNode assertionIssuer = doc.SelectSingleNode(SAML2Const.XPathIssuerInAssertion, Ns(doc));
            assertionIssuer.ParentNode.RemoveChild(assertionIssuer);
            Assert.That(SAML2Bindings.VerifyByXPath(doc, SAML2Enum.SamlSchema.Response, Ns(doc)), Is.False, "Assertion の Issuer が無い");
        }

        #endregion

        #region Destination（受けた場所との照合。#792）

        /// <summary>自分の ACS URL を期待値にして、理由つきの版で検証する</summary>
        private static SAML2VerifyResult VerifyWithAcsUrl(XmlDocument doc)
        {
            return SAML2Client.VerifyResponseWithReason(null, Encode(doc), new RSA[] { TestCertificates.RsaPublicKey() },
                SAML2BindingsTests.Issuer, SAML2BindingsTests.Recipient, "", null, null);
        }

        /// <summary>
        /// Response を署名した応答の Destination を、別の SP の ACS URL にして IdP の鍵で署名し直すと、
        /// DestinationMismatch で断る（Recipient・Audience は自分のまま）。2026/12/13 までは Valid で通していた（#792）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Bindings 3.5.5.2（署名したメッセージの Destination は、受けた側が受けた場所と一致することを確かめる）")]
        [Basis("#792")]
        public void Destination_OtherSp_ResponseSigned_Rejected()
        {
            foreach (SignMode mode in new SignMode[] { SignMode.Response, SignMode.Both })
            {
                XmlDocument doc = SignedResponse(mode, SAML2Enum.StatusCode.Success,
                    res => res.DocumentElement.SetAttribute(SAML2Const.AttrDestination, "https://other-sp.example.com/acs"));

                SAML2VerifyResult r = VerifyWithAcsUrl(doc);
                Assert.That(r.IsValid, Is.False, mode.ToString());
                Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.DestinationMismatch), mode + " : " + r.ReasonDescription);
                Assert.That(r.DestinationMatched, Is.False, mode.ToString());
                Assert.That(r.Destination, Is.EqualTo("https://other-sp.example.com/acs"), mode.ToString());
                Assert.That(r.RecipientMatched, Is.True, "Recipient は自分のまま（" + mode + "）");
            }
        }

        /// <summary>
        /// Response を署名した応答に Destination が無い・空なら、DestinationMismatch で断る（#792。施主の判断）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Bindings 3.5.5.2（署名したメッセージは、Destination を含めなければならない）")]
        [Basis("#792")]
        public void Destination_AbsentOrEmpty_ResponseSigned_Rejected()
        {
            foreach (Action<XmlDocument> edit in new Action<XmlDocument>[]
            {
                res => res.DocumentElement.RemoveAttribute(SAML2Const.AttrDestination),
                res => res.DocumentElement.SetAttribute(SAML2Const.AttrDestination, "")
            })
            {
                foreach (SignMode mode in new SignMode[] { SignMode.Response, SignMode.Both })
                {
                    SAML2VerifyResult r = VerifyWithAcsUrl(SignedResponse(mode, SAML2Enum.StatusCode.Success, edit));
                    Assert.That(r.IsValid, Is.False, mode.ToString());
                    Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.DestinationMismatch), mode + " : " + r.ReasonDescription);
                    Assert.That(r.ReasonDescription, Does.Contain("no Destination"), mode.ToString());
                    Assert.That(r.DestinationMatched, Is.False, mode.ToString());
                }
            }
        }

        /// <summary>
        /// Destination が自分の ACS URL なら通り、DestinationMatched が true になる（#792）。
        /// ACS URL を渡さなければ照合しない（DestinationMatched は null。ほかの項目と同じ）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Bindings 3.5.5.2（Destination は受けた場所と一致する）")]
        [Basis("設計：SAML2Client.VerifyResponseWithReason の <param name=\"expectedAcsUrl\">（空なら照合しない）")]
        public void Destination_Matches_Accepted()
        {
            foreach (SignMode mode in new SignMode[] { SignMode.Response, SignMode.Both })
            {
                SAML2VerifyResult r = VerifyWithAcsUrl(SignedResponse(mode));
                Assert.That(r.IsValid, Is.True, mode + " : " + r.ReasonDescription);
                Assert.That(r.DestinationMatched, Is.True, mode.ToString());
                Assert.That(r.Destination, Is.EqualTo(SAML2BindingsTests.Recipient), mode.ToString());
            }

            SAML2VerifyResult noAcs = SAML2Client.VerifyResponseWithReason(null, Encode(SignedResponse(SignMode.Response)),
                new RSA[] { TestCertificates.RsaPublicKey() }, SAML2BindingsTests.Issuer, "", "", null, null);
            Assert.That(noAcs.IsValid, Is.True, noAcs.ReasonDescription);
            Assert.That(noAcs.DestinationMatched, Is.Null, "ACS URL を渡さなければ照合しない");
        }

        /// <summary>
        /// Assertion だけを署名した応答では、Destination（署名の外）を照合しない。替えても・消しても通り、
        /// DestinationMatched は null（#792。施主の判断）。宛先の取り違えは、署名した Assertion の Recipient の照合が断る。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Bindings 3.5.5.2（Destination の照合は、メッセージが署名されているとき。Assertion だけを署名した Response は署名されていない）")]
        [Basis("#792")]
        public void Destination_AssertionOnlySigned_NotMatched()
        {
            foreach (Action<XmlDocument> edit in new Action<XmlDocument>[]
            {
                res => res.DocumentElement.SetAttribute(SAML2Const.AttrDestination, "https://other-sp.example.com/acs"),
                res => res.DocumentElement.RemoveAttribute(SAML2Const.AttrDestination)
            })
            {
                SAML2VerifyResult r = VerifyWithAcsUrl(SignedResponse(SignMode.Assertion, SAML2Enum.StatusCode.Success, edit));
                Assert.That(r.IsValid, Is.True, r.ReasonDescription);
                Assert.That(r.DestinationMatched, Is.Null);
                Assert.That(r.RecipientMatched, Is.True);
            }
        }

        #endregion

        #region 論文の型と解析の差（#875）

        /// <summary>
        /// **署名した元の Response を、攻撃者の Response の中に入れる**（On Breaking SAML 5.2 の図 9。Type 2：Response を署名した応答）。
        /// 根の Response（攻撃者の）には、攻撃者の Assertion を直下に置く。
        /// - 根に署名が無い：直下の Assertion（攻撃者の）の署名を確かめるが、署名が無いので断る
        /// - 元の Response の署名を、根の直下へ移す：署名の参照（元の Response の ID）が根の ID と違うので断る
        /// - 元の Response の署名を根の直下へ移し、元の Response（署名を外したもの）を、その署名の ds:Object に入れる
        ///   （図 9 の Guanxi・JOSSO の形）：署名の参照が根の ID と違うので断る
        /// </summary>
        [Test]
        [TestCase(SignMode.Response)]
        [TestCase(SignMode.Both)]
        [Basis("On Breaking SAML（USENIX Security 2012）5.2 の図 9（Type 2：署名した Response を、攻撃者の根の要素の中・その署名の ds:Object に入れる）")]
        public void Wrapping_SignedResponseInsideEvilResponse_Rejected(SignMode mode)
        {
            XmlDocument inner = EvilRootWithSignedResponse(mode);
            AssertRejected(inner, mode + "：署名した Response を、攻撃者の Response の中へ");

            XmlDocument moved = EvilRootWithSignedResponse(mode);
            XmlElement original = (XmlElement)moved.SelectSingleNode(SAML2Const.XPathResponse + "/samlp:Response", Ns(moved));
            XmlElement signature = original["Signature", SignedXml.XmlDsigNamespaceUrl];
            XmlNode issuer = moved.SelectSingleNode(SAML2Const.XPathIssuerInResponse, Ns(moved));
            moved.DocumentElement.InsertAfter(signature, issuer);
            moved = Load(moved.OuterXml);
            Assert.That(ResponseSignature(moved), Is.Not.Null, "根の直下に、元の Response の署名が在る");
            AssertRejected(moved, mode + "：元の Response の署名を、根の直下へ移す");

            XmlDocument signed = SignedResponse(mode);
            XmlElement signedSignature = ResponseSignature(signed);
            signed.DocumentElement.RemoveChild(signedSignature);
            string evilResponseId;
            XmlDocument inObject = SAML2Bindings.CreateResponse(SAML2BindingsTests.Issuer, SAML2BindingsTests.Recipient,
                SAML2BindingsTests.InResponseTo, SAML2Enum.StatusCode.Success, out evilResponseId);
            XmlElement evilSignature = (XmlElement)inObject.ImportNode(signedSignature, true);
            AppendObject(evilSignature).AppendChild(inObject.ImportNode(signed.DocumentElement, true));
            inObject.DocumentElement.InsertAfter(evilSignature, inObject.SelectSingleNode(SAML2Const.XPathIssuerInResponse, Ns(inObject)));
            inObject.DocumentElement.AppendChild(EvilAssertion(inObject));
            inObject = Load(inObject.OuterXml);
            Assert.That(ResponseSignature(inObject), Is.Not.Null, "根の直下に、元の Response の署名が在る");
            AssertRejected(inObject, mode + "：元の Response を、根の直下へ移した署名の ds:Object へ");
        }

        /// <summary>攻撃者の Response（直下に攻撃者の Assertion）の中に、署名した元の Response を入れる</summary>
        private static XmlDocument EvilRootWithSignedResponse(SignMode mode)
        {
            XmlDocument signed = SignedResponse(mode);

            string evilResponseId;
            XmlDocument evil = SAML2Bindings.CreateResponse(SAML2BindingsTests.Issuer, SAML2BindingsTests.Recipient,
                SAML2BindingsTests.InResponseTo, SAML2Enum.StatusCode.Success, out evilResponseId);
            evil.DocumentElement.AppendChild(EvilAssertion(evil));
            evil.DocumentElement.AppendChild(evil.ImportNode(signed.DocumentElement, true));

            return Load(evil.OuterXml);
        }

        /// <summary>
        /// **Assertion を入れ子にする**（On Breaking SAML 4.3 の図 7。Assertion だけを署名した応答）。
        /// - 攻撃者の Assertion の中に、署名した Assertion を入れる：直下の Assertion（攻撃者の）に署名が無いので断る
        /// - 署名した Assertion の中に、攻撃者の Assertion を入れる：署名の対象が変わるので断る
        /// - 署名を攻撃者の Assertion へ移し、署名した Assertion もその中へ入れる：署名の参照が直下の Assertion の ID と違うので断る
        /// </summary>
        [Test]
        [Basis("On Breaking SAML（USENIX Security 2012）4.3 の図 7（攻撃者の Assertion・元の Assertion・署名を、階層を変えて並べ替える）")]
        public void Wrapping_NestedAssertions_Rejected()
        {
            XmlDocument outer = SignedResponse(SignMode.Assertion);
            XmlElement signed = SignedAssertion(outer);
            XmlElement evil = EvilAssertion(outer);
            signed.ParentNode.ReplaceChild(evil, signed);
            evil.AppendChild(signed);
            AssertRejected(Load(outer.OuterXml), "攻撃者の Assertion の中に、署名した Assertion");

            XmlDocument innerEvil = SignedResponse(SignMode.Assertion);
            SignedAssertion(innerEvil).AppendChild(EvilAssertion(innerEvil));
            AssertRejected(Load(innerEvil.OuterXml), "署名した Assertion の中に、攻撃者の Assertion");

            XmlDocument movedSig = SignedResponse(SignMode.Assertion);
            signed = SignedAssertion(movedSig);
            XmlElement signature = AssertionSignature(movedSig);
            evil = EvilAssertion(movedSig);
            signed.ParentNode.ReplaceChild(evil, signed);
            evil.AppendChild(signature);
            evil.AppendChild(signed);
            AssertRejected(Load(movedSig.OuterXml), "署名を攻撃者の Assertion へ移し、署名した Assertion もその中へ");
        }

        /// <summary>
        /// **IdP が署名した別の文書（メタデータ）を使い回す**（On Breaking SAML 5.4：署名された中身が何かを見ず、
        /// IdP が署名したメタデータで作った応答を通した）。
        /// - 署名したメタデータを、そのまま応答として送る：根が Response でないので断る
        /// - 攻撃者の Response（直下に攻撃者の Assertion）の Extensions に、署名したメタデータを入れる：直下の Assertion に署名が無いので断る
        /// </summary>
        [Test]
        [Basis("On Breaking SAML（USENIX Security 2012）5.4（OneLogin：IdP が署名したメタデータを使い、応答を作る）")]
        public void SignedMetadataAsResponse_Rejected()
        {
            XmlDocument metadata = SAML2Bindings.CreateMetadata(SAML2BindingsTests.Issuer, IdpCertBase64(),
                new SAML2Enum.NameIDFormat[] { SAML2Enum.NameIDFormat.Unspecified },
                "https://idp.example.com/sso-redirect", "https://idp.example.com/sso-post");
            metadata.DocumentElement.SetAttribute(SAML2Const.AttrID, "_md875");
            XmlDocument signedMetadata = new SignedXml2(TestCertificates.RsaPrivateKey()).Create(metadata, "_md875");
            Assert.That(new SignedXml2(TestCertificates.RsaPublicKey()).Verify(signedMetadata.OuterXml, "_md875"), Is.True,
                "対照：メタデータの署名は正しい");

            AssertRejected(Load(signedMetadata.OuterXml), "署名したメタデータを、応答として送る");

            string evilResponseId;
            XmlDocument evil = SAML2Bindings.CreateResponse(SAML2BindingsTests.Issuer, SAML2BindingsTests.Recipient,
                SAML2BindingsTests.InResponseTo, SAML2Enum.StatusCode.Success, out evilResponseId);
            XmlElement extensions = evil.CreateElement("samlp", "Extensions", SAML2Const.UrnProtocol);
            extensions.AppendChild(evil.ImportNode(signedMetadata.DocumentElement, true));
            evil.DocumentElement.InsertAfter(extensions, evil.SelectSingleNode(SAML2Const.XPathIssuerInResponse, Ns(evil)));
            evil.DocumentElement.AppendChild(EvilAssertion(evil));
            AssertRejected(Load(evil.OuterXml), "攻撃者の Response の Extensions に、署名したメタデータ");
        }

        /// <summary>IdP の証明書（Base64。メタデータに入れる）</summary>
        private static string IdpCertBase64()
        {
#if NETCOREAPP
            return Convert.ToBase64String(System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificateFromFile(TestCertificates.RsaCer).RawData);
#else
            return Convert.ToBase64String(new System.Security.Cryptography.X509Certificates.X509Certificate2(TestCertificates.RsaCer).RawData);
#endif
        }

        /// <summary>
        /// **StatusDetail の中の、もう 1 つの署名を使わない**（GitHub Security Lab「Sign in as anyone」（2025-03-12）：
        /// ruby-saml は、署名を 2 つの読み手で読み、片方にだけ見える StatusDetail の中の署名で確かめていた。CVE-2025-25291・CVE-2025-25292）。
        /// 部品は、署名を確かめるのも値を読むのも同じ読み手（XmlDocument）で、署名は、確かめる要素の直下のものだけを使う。
        /// - 署名した Assertion はそのままで、StatusDetail に、DigestValue を書き換えた署名の写しを置く：写しの署名は使わない。
        ///   net10.0 は署名した値を返し、net48 は断る（.NET Framework の SignedXml は、署名した要素より前に別の ds:Signature が在ると、
        ///   正しい署名も false にする。#875 で、SignedXml だけを使って確かめた。.NET は true）。どちらでも、写しの署名で通すことはない
        /// - 署名した Assertion を、同じ ID の攻撃者の Assertion に替え、元の署名を StatusDetail へ移す：直下に署名が無いので断る
        /// - 同じく替え、署名した元の Assertion を StatusDetail へ移す：同じ ID が 2 つになるので断る
        /// - 記事の形：同じ ID の攻撃者の Assertion の直下に IdP の元の署名を置き、StatusDetail に、攻撃者の Assertion の中身に合う
        ///   ダイジェストを持つ署名を置く：部品（.NET の SignedXml）は、確かめた SignedInfo のダイジェストで比べるので断る
        /// </summary>
        [Test]
        [Basis("GitHub Security Lab「Sign in as anyone: Bypassing SAML SSO authentication with parser differentials」（2025-03-12。CVE-2025-25291・CVE-2025-25292：StatusDetail の中の、もう 1 つの署名のダイジェストで比べる）")]
        [Observation("写しを置いた応答を、net48 が断り net10.0 が通すのは、.NET Framework と .NET の SignedXml の違い（enveloped の変換が外す署名の数え方）を写した。部品は扱いを揃えていない")]
        public void SignatureInStatusDetail_NotUsed()
        {
            XmlDocument copy = SignedResponse(SignMode.Assertion);
            XmlElement stray = (XmlElement)AssertionSignature(copy).CloneNode(true);
            XmlNode digest = stray.GetElementsByTagName("DigestValue", SignedXml.XmlDsigNamespaceUrl)[0];
            digest.InnerText = Convert.ToBase64String(new byte[32]);
            StatusDetail(copy).AppendChild(stray);
#if NETCOREAPP
            AssertSignedValues(Load(copy.OuterXml), "StatusDetail に、書き換えた署名の写し（net10.0 は通し、署名した値を返す）");
#else
            AssertRejected(Load(copy.OuterXml), "StatusDetail に、書き換えた署名の写し（net48 は、前に在る別の署名のために断る）");
#endif

            XmlDocument movedSig = SignedResponse(SignMode.Assertion);
            XmlElement signed = SignedAssertion(movedSig);
            XmlElement signature = AssertionSignature(movedSig);
            signed.RemoveChild(signature);
            StatusDetail(movedSig).AppendChild(signature);
            signed.ParentNode.ReplaceChild(EvilAssertion(movedSig, signed.GetAttribute(SAML2Const.AttrID)), signed);
            AssertRejected(Load(movedSig.OuterXml), "攻撃者の Assertion に替え、元の署名を StatusDetail へ");

            XmlDocument movedAssertion = SignedResponse(SignMode.Assertion);
            signed = SignedAssertion(movedAssertion);
            signed.ParentNode.ReplaceChild(EvilAssertion(movedAssertion, signed.GetAttribute(SAML2Const.AttrID)), signed);
            StatusDetail(movedAssertion).AppendChild(signed);
            AssertRejected(Load(movedAssertion.OuterXml), "攻撃者の Assertion に替え、署名した元の Assertion を StatusDetail へ");

            // 記事の形：直下には、同じ ID の攻撃者の Assertion と、その直下に IdP の元の署名（SignedInfo・SignatureValue は正しい）。
            //   StatusDetail には、攻撃者の Assertion の中身に合うダイジェストを持つ、もう 1 つの署名（攻撃者の鍵）。
            //   確かめる SignedInfo とは別の署名のダイジェストで中身を比べる実装なら通る
            XmlDocument differential = SignedResponse(SignMode.Assertion);
            signed = SignedAssertion(differential);
            string assertionId = signed.GetAttribute(SAML2Const.AttrID);
            XmlElement idpSignature = AssertionSignature(differential);
            XmlElement evilAssertion = EvilAssertion(differential, assertionId);

            XmlDocument evilOnly = new XmlDocument();
            evilOnly.AppendChild(evilOnly.ImportNode(evilAssertion, true));
            XmlElement attackerSignature;
            using (RSA attacker = RSA.Create(2048))
            {
                XmlDocument attackerSigned = new SignedXml2(attacker).Create(evilOnly, assertionId);
                Assert.That(new SignedXml2(attacker).Verify(attackerSigned.OuterXml, assertionId), Is.True,
                    "対照：もう 1 つの署名のダイジェストは、攻撃者の Assertion の中身に合う");
                attackerSignature = attackerSigned.DocumentElement["Signature", SignedXml.XmlDsigNamespaceUrl];
            }

            signed.RemoveChild(idpSignature);
            evilAssertion.AppendChild(idpSignature);
            signed.ParentNode.ReplaceChild(evilAssertion, signed);
            StatusDetail(differential).AppendChild(differential.ImportNode(attackerSignature, true));
            AssertRejected(Load(differential.OuterXml), "攻撃者の Assertion に元の署名、StatusDetail に攻撃者の中身のダイジェストを持つ署名");
        }

        /// <summary>Response の Status に StatusDetail を足して返す（SAML 2.0 Core 3.2.2.1：StatusCode・StatusMessage の後）</summary>
        private static XmlElement StatusDetail(XmlDocument doc)
        {
            XmlElement status = (XmlElement)doc.SelectSingleNode(SAML2Const.XPathResponse + "/samlp:Status", Ns(doc));
            XmlElement detail = doc.CreateElement("samlp", "StatusDetail", SAML2Const.UrnProtocol);
            status.AppendChild(detail);
            return detail;
        }

        #endregion
    }
}
