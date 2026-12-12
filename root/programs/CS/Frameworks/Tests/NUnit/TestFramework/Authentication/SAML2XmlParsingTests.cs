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
//* クラス名        ：SAML2XmlParsingTests
//* クラス日本語名  ：SAML2 の SP の役が XML を読むところに、XXE・XML 爆弾・コメントの挿入を当てる単体テスト（#753）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/10  玄人 幸道         新規作成（#753）
//*  2026/12/10  玄人 幸道         リスナが接続を数えることの対照を足した。外部の DTD・パラメタ実体で false になる理由を書いた（#753 のレビュー）
//*  2026/12/11  玄人 幸道         SP の部品が DTD を処理しなくなったので、XXE・XML 爆弾・DTD を付けた応答の期待値を替え、根拠を付けた（#770）
//*  2026/12/11  玄人 幸道         SignatureValue を Base64 でない値にした応答を、どの版も例外を投げずに断るテストを足した（#770 のレビュー）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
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
    /// <summary>SAML2 の SP の役が XML を読むところに、XXE・XML 爆弾・コメントの挿入を当てる単体テスト（#753）</summary>
    /// <remarks>
    /// 当てる先は、SP が外から受けた XML を読む口（SAML2Client の応答の検証の 2 つの版・SAML2Bindings.VerifyPost・SAML2Metadata.Parse）。
    /// **外へ取りに行かないこと**は、テストの中のリスナ（LoopbackListener）への接続の数で確かめる。
    /// SignedXml2.Verify そのものは TestPublic の SignedXml2Tests で確かめる。
    /// IdP の鍵は SHA256RSA.pfx、検証は SHA256RSA.cer（TestCertificates）。
    /// </remarks>
    [TestFixture]
    public class SAML2XmlParsingTests
    {
        #region 応答を組み立てる・検証する

        /// <summary>
        /// IdP が Response を署名した応答の XML（NameID と、属性の email を指定する）。
        /// NameID の値の所に Placeholder を置いた版も返す（署名した後の文字列を置き換えるので、署名は合わなくなる）。
        /// </summary>
        private static string SignedResponseXml(string nameId, string email)
        {
            string responseId;
            XmlDocument response = SAML2Bindings.CreateResponse(SAML2BindingsTests.Issuer, SAML2BindingsTests.Recipient,
                SAML2BindingsTests.InResponseTo, SAML2Enum.StatusCode.Success, out responseId);

            string assertionId;
            XmlDocument assertion = SAML2Bindings.CreateAssertion(
                SAML2BindingsTests.InResponseTo, SAML2BindingsTests.Issuer, nameId,
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, SAML2BindingsTests.Recipient, out assertionId);

            if (email != null)
            {
                SAML2Attributes.AppendStatement(assertion, email, null, false);
            }

            response.DocumentElement.AppendChild(response.ImportNode(assertion.DocumentElement, true));
            return new SignedXml2(TestCertificates.RsaPrivateKey()).Create(response, responseId).OuterXml;
        }

        /// <summary>NameID の値を Placeholder にした応答（署名は合わない。XML を読む所まで届けばよい）</summary>
        private static string ResponseWithPlaceholder()
        {
            string xml = SignedResponseXml(SAML2BindingsTests.NameID, null);
            string target = ">" + SAML2BindingsTests.NameID + "<";
            Assert.That(xml, Does.Contain(target), "前提：NameID の値が文字列に在る");
            return xml.Replace(target, ">" + XmlAttackPayloads.Placeholder + "<");
        }

        /// <summary>HTTP-POST Binding の SAMLResponse にする（署名し直さない）</summary>
        private static string Encode(string xml)
        {
            return Convert.ToBase64String(new UTF8Encoding(false).GetBytes(xml));
        }

        /// <summary>理由つきの版で検証する（IdP の証明書）</summary>
        private static SAML2VerifyResult VerifyWithReason(string xml)
        {
            return SAML2Client.VerifyResponseWithReason(null, Encode(xml), new RSA[] { TestCertificates.RsaPublicKey() },
                SAML2BindingsTests.Issuer, "", "", null, null);
        }

        /// <summary>bool 版で検証する（IdP の証明書）。NameID を返す</summary>
        private static bool VerifyBool(string xml, out string nameId)
        {
            string iss, aud, inResponseTo, recipient;
            DateTime? notOnOrAfter;
            SAML2Enum.StatusCode? statusCode;
            SAML2Enum.NameIDFormat? nameIDFormat;
            SAML2Enum.AuthnContextClassRef? authnContextClassRef;
            XmlDocument parsed;
            return SAML2Client.VerifyResponse(null, Encode(xml), TestCertificates.RsaCer,
                out nameId, out iss, out aud, out inResponseTo, out recipient, out notOnOrAfter,
                out statusCode, out nameIDFormat, out authnContextClassRef, out parsed);
        }

        /// <summary>Response の ID</summary>
        private static string ResponseId(string xml)
        {
            XmlDocument doc = new XmlDocument();
            doc.XmlResolver = null;
            doc.LoadXml(xml.Replace(XmlAttackPayloads.Placeholder, ""));
            return doc.DocumentElement.GetAttribute(SAML2Const.AttrID);
        }

        #endregion

        #region XXE（外部の実体・外部の DTD・パラメタの実体）

        /// <summary>XXE の型（名前と、XML を作る関数）</summary>
        private static IEnumerable<TestCaseData> XxeCases()
        {
            yield return new TestCaseData("外部の一般実体（URL）", (Func<string, string, string>)XmlAttackPayloads.ExternalEntity);
            yield return new TestCaseData("外部の DTD（URL）", (Func<string, string, string>)XmlAttackPayloads.ExternalDtd);
            yield return new TestCaseData("外部のパラメタ実体（URL）", (Func<string, string, string>)XmlAttackPayloads.ExternalParameterEntity);
        }

        /// <summary>false を返したか、XmlException を投げたか（それ以外の例外・true はそのまま失敗にする）</summary>
        private static string FalseOrXmlException(Func<bool> verify)
        {
            try
            {
                return verify() ? "true" : "false";
            }
            catch (XmlException)
            {
                return "XmlException";
            }
        }

        /// <summary>
        /// **対照**：外部の実体を解決する設定（XmlUrlResolver）の XmlDocument に同じ XXE を読ませると、リスナに接続が来る。
        /// 「外へ取りに行かない」（Hits が 0）の判定が、リスナや URL の誤りで素通りしていないことを確かめる。
        /// </summary>
        [Test]
        [TestCaseSource(nameof(XxeCases))]
        [Basis("別実装：.NET の XmlUrlResolver（解決する設定なら、外部の実体・DTD を取りに来る。テストの対照）")]
        public void Xxe_Listener_CountsFetch_Control(string name, Func<string, string, string> payload)
        {
            using (LoopbackListener listener = new LoopbackListener())
            {
                string xml = payload(ResponseWithPlaceholder(), listener.Url + "xxe");

                XmlDocument doc = new XmlDocument();
                doc.XmlResolver = new XmlUrlResolver();
                try
                {
                    doc.LoadXml(xml);
                }
                catch (Exception)
                {
                    // 取りに来た後の読み込みの成否は問わない（接続が来たかだけを見る）
                }

                Assert.That(listener.Hits, Is.GreaterThan(0), name + "：解決する設定なら、取りに来る");
            }
        }

        /// <summary>
        /// 応答に XXE を入れても、SP の部品（理由つきの版・bool 版・VerifyPost）は外へ取りに行かない。
        /// 理由つきの版は、例外を投げずに断る。
        /// </summary>
        [Test]
        [TestCaseSource(nameof(XxeCases))]
        [Basis("CWE-611（XML 外部実体参照の不適切な制限）")]
        [Basis("設計：SAML2Client.VerifyResponseWithReason の remarks（外から来た値なので、読めなくても例外にせず、結果を返す）")]
        public void Xxe_Url_NotFetched(string name, Func<string, string, string> payload)
        {
            using (LoopbackListener listener = new LoopbackListener())
            {
                string xml = payload(ResponseWithPlaceholder(), listener.Url + "xxe");

                SAML2VerifyResult r = null;
                Assert.That(() => r = VerifyWithReason(xml), Throws.Nothing, name + "：理由つきの版");
                Assert.That(r.IsValid, Is.False, name + "：理由つきの版");

                string nameId;
                Assert.That(FalseOrXmlException(() => VerifyBool(xml, out nameId)), Is.Not.EqualTo("true"), name + "：bool 版");
                Assert.That(FalseOrXmlException(() => SAML2Bindings.VerifyPost(xml, ResponseId(xml), TestCertificates.RsaPublicKey())),
                    Is.Not.EqualTo("true"), name + "：VerifyPost");

                Assert.That(listener.Hits, Is.EqualTo(0), name + "：外へ取りに行かない");
            }
        }

        /// <summary>
        /// XXE を入れた応答で、bool 版の VerifyResponse は XmlException を投げ（DTD を含む応答は読めない応答。従来どおり例外）、
        /// SAML2Bindings.VerifyPost は false を返す（SignedXml2.Verify が、DTD を含む XML で false を返す）。
        /// 2026/12/11 までは DTD を処理しており、外部の一般実体だけが XmlException、外部の DTD・パラメタ実体は（署名が合わないので）false だった（#770）。
        /// </summary>
        [Test]
        [TestCase("外部の一般実体（URL）", "XmlException", "false")]
        [TestCase("外部の DTD（URL）", "XmlException", "false")]
        [TestCase("外部のパラメタ実体（URL）", "XmlException", "false")]
        [Basis("設計：SAML2Client.VerifyResponse（bool 版）の remarks（DTD を含む応答も、読めない応答として XmlException。#770）")]
        [Basis("設計：SAML2Bindings.VerifyPost の remarks（DTD を含む XML・読めない XML は false。#770）")]
        public void Xxe_BoolAndVerifyPost_Outcome(string name, string expectedBool, string expectedVerifyPost)
        {
            Func<string, string, string> payload = null;
            foreach (TestCaseData c in XxeCases())
            {
                if ((string)c.Arguments[0] == name) payload = (Func<string, string, string>)c.Arguments[1];
            }

            using (LoopbackListener listener = new LoopbackListener())
            {
                string xml = payload(ResponseWithPlaceholder(), listener.Url + "xxe");
                string nameId;
                Assert.That(FalseOrXmlException(() => VerifyBool(xml, out nameId)), Is.EqualTo(expectedBool), name + "：bool 版");
                Assert.That(FalseOrXmlException(() => SAML2Bindings.VerifyPost(xml, ResponseId(xml), TestCertificates.RsaPublicKey())),
                    Is.EqualTo(expectedVerifyPost), name + "：VerifyPost");
            }
        }

        /// <summary>
        /// NameID に、ローカルのファイルを指す外部の実体を入れても、そのファイルの中身を読まない（返す値にも入らない）。
        /// </summary>
        [Test]
        [Basis("CWE-611（XML 外部実体参照の不適切な制限）")]
        public void Xxe_LocalFile_NotRead()
        {
            const string secret = "XXE-SECRET-753";
            string path;
            string url = XmlAttackPayloads.SecretFileUrl(secret, out path);

            try
            {
                string xml = XmlAttackPayloads.ExternalEntity(ResponseWithPlaceholder(), url);

                SAML2VerifyResult r = VerifyWithReason(xml);
                Assert.That(r.IsValid, Is.False);
                Assert.That(r.NameId ?? "", Does.Not.Contain(secret), "理由つきの版の NameID");
                Assert.That(r.Response == null ? "" : r.Response.OuterXml, Does.Not.Contain(secret), "理由つきの版が読んだ文書");

                // bool 版は、宣言されていない実体への参照で XmlException を投げる（Xxe_BoolAndVerifyPost_Outcome）。中身は返さない
                string nameId = null;
                Assert.That(FalseOrXmlException(() => VerifyBool(xml, out nameId)), Is.Not.EqualTo("true"), "bool 版");
                Assert.That(nameId ?? "", Does.Not.Contain(secret), "bool 版の NameID");
            }
            finally
            {
                File.Delete(path);
            }
        }

        /// <summary>
        /// SAML2Metadata.Parse は DTD を処理しない（DtdProcessing.Prohibit）ので、XXE を入れたメタデータは読めない（null）。外へ取りに行かない。
        /// </summary>
        [Test]
        [TestCaseSource(nameof(XxeCases))]
        [Basis("設計：SAML2Metadata.Parse の remarks（DTD は処理しない。外から来た XML を読むため）")]
        [Basis("CWE-611（XML 外部実体参照の不適切な制限）")]
        public void Xxe_Metadata_Null(string name, Func<string, string, string> payload)
        {
            using (LoopbackListener listener = new LoopbackListener())
            {
                string metadata = MetadataWithPlaceholder();
                Assert.That(SAML2Metadata.Parse(metadata.Replace(XmlAttackPayloads.Placeholder, "")), Is.Not.Null, "前提：DTD が無ければ読める");

                SAML2Metadata m = null;
                Assert.That(() => m = SAML2Metadata.Parse(payload(metadata, listener.Url + "xxe")), Throws.Nothing, name);
                Assert.That(m, Is.Null, name);
                Assert.That(listener.Hits, Is.EqualTo(0), name + "：外へ取りに行かない");
            }
        }

        /// <summary>IdP のメタデータ（署名の証明書の値を Placeholder にしたもの）</summary>
        private static string MetadataWithPlaceholder()
        {
            XmlDocument md = SAML2Bindings.CreateMetadata(SAML2BindingsTests.Issuer, XmlAttackPayloads.Placeholder,
                new SAML2Enum.NameIDFormat[] { SAML2Enum.NameIDFormat.Unspecified },
                "https://idp.example.com/sso", "https://idp.example.com/sso");
            string xml = md.OuterXml;
            Assert.That(xml, Does.Contain(XmlAttackPayloads.Placeholder), "前提：証明書の値が文字列に在る");
            return xml;
        }

        #endregion

        #region XML 爆弾（実体の展開）

        /// <summary>XML 爆弾の型（名前と、XML を作る関数）</summary>
        private static IEnumerable<TestCaseData> BombCases()
        {
            yield return new TestCaseData("Billion Laughs（10 倍を 9 段）", (Func<string, string>)XmlAttackPayloads.BillionLaughs);
            yield return new TestCaseData("Quadratic Blowup（50,000 文字 × 2,000 回）", (Func<string, string>)XmlAttackPayloads.QuadraticBlowup);
        }

        /// <summary>
        /// 理由つきの版は、実体を展開しすぎる応答を、読めないもの（Unreadable）として断る。
        /// **DTD を処理しないので、展開を始める前に断る**（#770）。
        /// 2026/12/11 までは、.NET の上限（MaxCharactersFromEntities。既定 1,000 万文字）に届くまで展開していた（手元で約 0.5〜1 秒の CPU）。所要の時間を出力に残す。
        /// </summary>
        [Test]
        [TestCaseSource(nameof(BombCases))]
        [Basis("CWE-776（DTD の再帰的な実体参照の不適切な制限）")]
        [Basis("設計：SAML2Client.VerifyResponseWithReason の remarks（外から来た値なので、読めなくても例外にせず、結果を返す。DTD を含む応答は Unreadable。#770）")]
        public void Bomb_WithReason_Unreadable(string name, Func<string, string> payload)
        {
            string xml = payload(ResponseWithPlaceholder());

            Stopwatch sw = Stopwatch.StartNew();
            SAML2VerifyResult r = VerifyWithReason(xml);
            sw.Stop();
            TestContext.Out.WriteLine(name + "：" + sw.ElapsedMilliseconds + " ms（" + r.ReasonDescription + "）");

            Assert.That(r.IsValid, Is.False, name);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.Unreadable), name);
        }

        /// <summary>
        /// 実体を展開しすぎる応答で、bool 版の VerifyResponse は XmlException を投げ（読めない応答。従来どおり例外）、
        /// SAML2Bindings.VerifyPost は false を返す。どちらも DTD を処理しないので、展開を始める前に断る。
        /// 2026/12/11 までは、どちらも .NET の上限に届くまで展開してから XmlException を投げていた（#770）。
        /// </summary>
        [Test]
        [TestCaseSource(nameof(BombCases))]
        [Basis("設計：SAML2Client.VerifyResponse（bool 版）の remarks（DTD を含む応答も、読めない応答として XmlException。#770）")]
        [Basis("設計：SAML2Bindings.VerifyPost の remarks（DTD を含む XML・読めない XML は false。#770）")]
        public void Bomb_BoolThrows_VerifyPostFalse(string name, Func<string, string> payload)
        {
            string original = ResponseWithPlaceholder();
            string xml = payload(original);
            string nameId;

            // Response の ID は、爆弾を入れる前の XML から採る（ResponseId は LoadXml で読むので、爆弾を展開して例外になる）
            string responseId = ResponseId(original);

            Assert.That(() => VerifyBool(xml, out nameId), Throws.InstanceOf<XmlException>(), name + "：bool 版");
            Assert.That(FalseOrXmlException(() => SAML2Bindings.VerifyPost(xml, responseId, TestCertificates.RsaPublicKey())),
                Is.EqualTo("false"), name + "：VerifyPost");
        }

        /// <summary>SAML2Metadata.Parse は DTD を処理しないので、XML 爆弾も読まない（null）。</summary>
        [Test]
        [TestCaseSource(nameof(BombCases))]
        [Basis("設計：SAML2Metadata.Parse の remarks（DTD は処理しない。外から来た XML を読むため）")]
        [Basis("CWE-776（DTD の再帰的な実体参照の不適切な制限）")]
        public void Bomb_Metadata_Null(string name, Func<string, string> payload)
        {
            SAML2Metadata m = null;
            Assert.That(() => m = SAML2Metadata.Parse(payload(MetadataWithPlaceholder())), Throws.Nothing, name);
            Assert.That(m, Is.Null, name);
        }

        /// <summary>
        /// 正しく署名した応答の前に、DTD（使わない内部の実体）を足すと、署名は合っていても断る（DTD を含む応答は読まない）。
        /// 理由つきの版は Unreadable、bool 版は XmlException、VerifyPost は false。対照として、DTD を足す前は通る。
        /// 2026/12/11 までは、正規化が DTD を含めないので、署名がそのまま通り、応答も通っていた（#770）。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.VerifyResponseWithReason の remarks（DTD を含む応答は Unreadable。#770）")]
        [Basis("設計：SAML2Client.VerifyResponse（bool 版）の remarks（DTD を含む応答も、読めない応答として XmlException。#770）")]
        [Basis("設計：SAML2Bindings.VerifyPost の remarks（DTD を含む XML・読めない XML は false。#770）")]
        public void Doctype_SignedResponse_Rejected()
        {
            string xml = SignedResponseXml(SAML2BindingsTests.NameID, null);
            string nameId;

            SAML2VerifyResult ok = VerifyWithReason(xml);
            Assert.That(ok.IsValid, Is.True, "前提：DTD が無ければ通る（" + ok.ReasonDescription + "）");
            Assert.That(VerifyBool(xml, out nameId), Is.True, "前提：bool 版");
            Assert.That(SAML2Bindings.VerifyPost(xml, ResponseId(xml), TestCertificates.RsaPublicKey()), Is.True, "前提：VerifyPost");

            string withDtd = "<!DOCTYPE samlp:Response [<!ENTITY unused \"x\">]>" + xml;

            SAML2VerifyResult r = VerifyWithReason(withDtd);
            Assert.That(r.IsValid, Is.False);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.Unreadable), r.ReasonDescription);
            Assert.That(r.NameId, Is.Null.Or.Empty, "読めなかったので値を返さない");

            Assert.That(() => VerifyBool(withDtd, out nameId), Throws.InstanceOf<XmlException>(), "bool 版");
            Assert.That(FalseOrXmlException(() => SAML2Bindings.VerifyPost(withDtd, ResponseId(xml), TestCertificates.RsaPublicKey())),
                Is.EqualTo("false"), "VerifyPost");
        }

        #endregion

        /// <summary>
        /// 正しく署名した応答の SignatureValue を Base64 でない値にすると、どの版も例外を投げずに断る
        /// （理由つきの版は SignatureInvalid、bool 版と VerifyPost は false）。
        /// 2026/12/11 までは、SignedXml2.Verify が FormatException を投げ、bool 版と VerifyPost からそのまま出ていた（#770 のレビュー）。
        /// </summary>
        [Test]
        [Basis("設計：SignedXml2.Verify の remarks（署名の要素の中身が壊れている・解釈できないときも false）")]
        [Basis("設計：SAML2Client.VerifyResponseWithReason の remarks（外から来た値なので、読めなくても例外にせず、結果を返す）")]
        public void BrokenSignatureValue_Rejected()
        {
            string xml = SignedResponseXml(SAML2BindingsTests.NameID, null);
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(xml);
            XmlNamespaceManager ns = new XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("ds", "http://www.w3.org/2000/09/xmldsig#");
            doc.SelectSingleNode("//ds:SignatureValue", ns).InnerText = "!!!not-base64!!!";
            string broken = doc.OuterXml;

            SAML2VerifyResult r = null;
            Assert.That(() => r = VerifyWithReason(broken), Throws.Nothing, "理由つきの版");
            Assert.That(r.IsValid, Is.False);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.SignatureInvalid), r.ReasonDescription);

            string nameId;
            bool boolResult = true;
            Assert.That(() => boolResult = VerifyBool(broken, out nameId), Throws.Nothing, "bool 版");
            Assert.That(boolResult, Is.False, "bool 版");
            Assert.That(FalseOrXmlException(() => SAML2Bindings.VerifyPost(broken, ResponseId(xml), TestCertificates.RsaPublicKey())),
                Is.EqualTo("false"), "VerifyPost");
        }

        #region コメントの挿入

        /// <summary>
        /// IdP が署名した NameID・属性の値の途中に、コメントを入れる。正規化（Exclusive C14N。コメントを含めない）はコメントを外すので、署名は通る。
        /// 読む値は、コメントで切れた前の部分（user01）ではなく、全体（user01.evil.example）であること。
        /// </summary>
        [Test]
        [Basis("CERT/CC VU#475445（SAML の実装が、コメントで切れたテキストの一部だけを読む）")]
        public void CommentInjection_ReadsWholeValue()
        {
            const string nameId = "user01.evil.example";
            const string email = "user01@example.com.evil.example";
            string xml = SignedResponseXml(nameId, email);

            Assert.That(xml, Does.Contain(">" + nameId + "<"), "前提：NameID の値が文字列に在る");
            Assert.That(xml, Does.Contain(">" + email + "<"), "前提：email の値が文字列に在る");
            string injected = xml
                .Replace(">" + nameId + "<", ">user01<!---->.evil.example<")
                .Replace(">" + email + "<", ">user01@example.com<!---->.evil.example<");

            Assert.That(SAML2Bindings.VerifyPost(injected, ResponseId(injected), TestCertificates.RsaPublicKey()), Is.True,
                "前提：コメントを入れても、署名は通る");

            SAML2VerifyResult r = VerifyWithReason(injected);
            Assert.That(r.IsValid, Is.True, r.ReasonDescription);
            Assert.That(r.NameId, Is.EqualTo(nameId), "理由つきの版の NameID");
            Assert.That(SAML2Attributes.GetEmail(r.Attributes), Is.EqualTo(email), "理由つきの版の属性（email）");

            string boolNameId;
            Assert.That(VerifyBool(injected, out boolNameId), Is.True, "bool 版");
            Assert.That(boolNameId, Is.EqualTo(nameId), "bool 版の NameID");
        }

        #endregion
    }
}
