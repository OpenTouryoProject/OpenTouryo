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
//*  2026/12/10  玄人 幸道         Extensions を StatusResponseType の並び（Signature の後）に置き、差し込む Assertion の Audience・有効期限を変えて、
//*                                通ったときに署名した側の値を返すかを見るようにした（#753 のレビュー）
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
    /// **SAML2Client は Response の署名を求める**（Response の ID を署名の対象にする。SAML2Client.VerifyResponseWithReason）。
    /// Assertion だけを署名した応答は、正しくても断る（観測。下の AssertionOnlySigned_Legitimate_Rejected）。
    /// **どの型も、断るのは署名の検証（SAML2Bindings.VerifyPost）で**あることも確かめる（構造の確かめで偶然に断っているのではない）。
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
            string responseId;
            XmlDocument response = SAML2Bindings.CreateResponse(SAML2BindingsTests.Issuer, SAML2BindingsTests.Recipient,
                SAML2BindingsTests.InResponseTo, SAML2Enum.StatusCode.Success, out responseId);

            string assertionId;
            XmlDocument assertion = CreateAssertion(SAML2BindingsTests.NameID, out assertionId);

            if ((mode & SignMode.Assertion) != 0)
            {
                assertion = new SignedXml2(TestCertificates.RsaPrivateKey()).Create(assertion, assertionId);
            }

            response.DocumentElement.AppendChild(response.ImportNode(assertion.DocumentElement, true));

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
        }

        /// <summary>理由つきの版と bool 版で検証する（IdP の証明書）</summary>
        private static Outcome Verify(XmlDocument doc)
        {
            string saml = Encode(doc);
            Outcome o = new Outcome();

            o.WithReason = SAML2Client.VerifyResponseWithReason(null, saml, new RSA[] { TestCertificates.RsaPublicKey() },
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

            return o;
        }

        /// <summary>断ること（理由つきの版は SignatureInvalid、bool 版は false）</summary>
        private static void AssertRejected(XmlDocument doc, string label)
        {
            string responseId = doc.DocumentElement.GetAttribute(SAML2Const.AttrID);
            Assert.That(SAML2Bindings.VerifyPost(doc.OuterXml, responseId, TestCertificates.RsaPublicKey()), Is.False,
                label + "：署名の検証で断る");

            Outcome o = Verify(doc);
            Assert.That(o.WithReason.IsValid, Is.False, label + "：理由つきの版");
            Assert.That(o.WithReason.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.SignatureInvalid), label + "：理由");
            Assert.That(o.WithReason.NameId, Is.Not.EqualTo(EvilNameID), label + "：断っても、差し込んだ値を返さない");
            Assert.That(o.BoolOk, Is.False, label + "：bool 版");
            Assert.That(o.BoolNameId, Is.Not.EqualTo(EvilNameID), label + "：bool 版の NameID");
        }

        /// <summary>通すなら、署名した要素の値（user01）を返すこと</summary>
        private static void AssertSignedValues(XmlDocument doc, string label)
        {
            Outcome o = Verify(doc);
            Assert.That(o.WithReason.IsValid, Is.True, label + "：理由つきの版（" + o.WithReason.ReasonDescription + "）");
            Assert.That(o.WithReason.NameId, Is.EqualTo(SAML2BindingsTests.NameID), label + "：理由つきの版の NameID");
            Assert.That(o.WithReason.Attributes.Count, Is.EqualTo(0), label + "：属性も差し込んだ側から読まない");
            Assert.That(o.WithReason.Audience, Is.EqualTo(SAML2BindingsTests.Recipient), label + "：Audience も署名した側");
            Assert.That(o.WithReason.NotOnOrAfter, Is.Not.Null, label + "：NotOnOrAfter");
            Assert.That(o.WithReason.NotOnOrAfter.Value, Is.LessThan(DateTime.UtcNow.AddDays(1)), label + "：有効期限も署名した側（1 時間。差し込んだ側は 30 日）");
            Assert.That(o.BoolOk, Is.True, label + "：bool 版");
            Assert.That(o.BoolNameId, Is.EqualTo(SAML2BindingsTests.NameID), label + "：bool 版の NameID");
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
        /// Assertion だけを署名した応答は、正しくても断る（SAML2Client は Response の署名を求める）。
        /// 仕様は、HTTP POST で届く応答の Assertion を署名することを求める（SAML 2.0 Profiles 4.1.4.5）ので、
        /// **仕様どおりの応答を断る、厳しい側の振る舞い**である（安全の側には倒れている。相互運用の差）。
        /// </summary>
        [Test]
        [Observation("Response の署名を求めるのは SAML2Client の今の振る舞い（仕様は POST の応答の Assertion の署名を求める。SAML 2.0 Profiles 4.1.4.5。#769）")]
        public void AssertionOnlySigned_Legitimate_Rejected()
        {
            AssertRejected(SignedResponse(SignMode.Assertion), "Assertion だけを署名");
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
        /// </summary>
        [Test]
        [TestCase(SignMode.Response)]
        [TestCase(SignMode.Both)]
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
        /// Assertion だけを署名した応答で、署名していない Response の側（Issuer・StatusCode）を差し替える、
        /// または署名した Assertion を残して別の Assertion を足す。Response の署名が無いので断る。
        /// </summary>
        [Test]
        public void AssertionOnlySigned_EditUnsignedResponse_Rejected()
        {
            XmlDocument added = SignedResponse(SignMode.Assertion);
            XmlElement signed = SignedAssertion(added);
            signed.ParentNode.InsertBefore(EvilAssertion(added), signed);
            AssertRejected(added, "Assertion だけを署名：別の Assertion を前に足す");

            XmlDocument replaced = SignedResponse(SignMode.Assertion);
            signed = SignedAssertion(replaced);
            signed.ParentNode.ReplaceChild(EvilAssertion(replaced), signed);
            AssertRejected(replaced, "Assertion だけを署名：Assertion を差し替える");

            XmlDocument issuer = SignedResponse(SignMode.Assertion);
            issuer.SelectSingleNode(SAML2Const.XPathIssuerInResponse, Ns(issuer)).InnerText = "https://evil.example.com/";
            AssertRejected(issuer, "Assertion だけを署名：Response の Issuer を差し替える");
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
    }
}
