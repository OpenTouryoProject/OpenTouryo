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
//* クラス名        ：SAML2ClientTests
//* クラス日本語名  ：SAML2Client（要求の作成・応答の検証）の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/19  玄人 幸道         新規作成
//*  2026/10/22  玄人 幸道         鍵を受ける版が null・空を受けないこと、鍵を受けない版が設定の鍵を使うことのテストを追加
//*  2026/10/22  玄人 幸道         NotOnOrAfter の比較・期限切れ・InResponseTo の食い違い・エラー応答・Recipient・SigAlg のテストを足した（カバレッジの拡充）
//*  2026/10/30  玄人 幸道         期待値の根拠（Basis）を付けた（#640）
//*  2026/11/05  玄人 幸道         SAML2Client.VerifyResponse の Obsolete の警告（CS0618）を抑えた
//*  2026/11/14  玄人 幸道         Destination を入れる版（鍵を受けない版）のテストを足した（#693 のレビュー）
//*  2026/12/01  玄人 幸道         NotBefore（未来・許容幅の内側・遅い方・読めない・無い）のテストを足した（#733）
//*  2026/12/01  玄人 幸道         SubjectConfirmationData の NotBefore だけが読めない場合のテストを足した（#733）
//*  2026/12/01  玄人 幸道         ASCII 以外の文字を含む NameID の POST・Redirect の応答を通すこと、
//*                                正しくない UTF-8 の応答・要求を読めないものとすることのテストを足した（#736）
//*  2026/12/12  玄人 幸道         CreatePostRequest2（鍵を受けない版）のテストを足した（#785）
//*  2026/12/13  玄人 幸道         Redirect の応答の Destination の照合のテストを足した（#792）
//*  2026/12/15  玄人 幸道         bearer の確認が無い Assertion・評価できない条件の付いた Assertion を断るテストを足した（#798）
//*  2026/12/16  玄人 幸道         POST の応答・要求の rsa-sha1 の署名を、既定で断り、sigAlgs に RSAwithSHA1 を並べれば受けることのテストを足した（#822）
//*  2026/12/17  玄人 幸道         要求に ForceAuthn を付けられる版のテストを足した（#823）
//*  2026/12/29  玄人 幸道         Redirect の応答・要求を展開した後の大きさが上限を超えれば、読めないものとして断ることのテストを足した（#863）
//**********************************************************************************

using System;
using System.Security.Cryptography;
using System.Xml;

using NUnit.Framework;

using TestCommon;

#if NETCOREAPP
using Microsoft.Extensions.Configuration;
#endif

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security;

// SAML2Client.VerifyResponse は Obsolete だが、利用者が使い続ける版なので、振る舞いを確かめ続ける。
#pragma warning disable CS0618

namespace TestFramework.Authentication
{
    /// <summary>SAML2Client（要求の作成・応答の検証）の単体テスト</summary>
    /// <remarks>
    /// **鍵・証明書を引数で受ける版だけを使う**（#600 / #606）。設定（CmnClientParams）を読む版は、配備の設定に依るので対象外。
    /// IdP の鍵は SHA256RSA.pfx、検証は SHA256RSA.cer（TestCertificates）。
    /// </remarks>
    [TestFixture]
    public class SAML2ClientTests
    {
        /// <summary>VerifyResponse の結果</summary>
        private class Result
        {
            public bool Ok;
            public string NameId, Iss, Aud, InResponseTo, Recipient;
            public DateTime? NotOnOrAfter;
            public SAML2Enum.StatusCode? StatusCode;
            public SAML2Enum.NameIDFormat? NameIDFormat;
            public SAML2Enum.AuthnContextClassRef? AuthnContextClassRef;
        }

        /// <summary>VerifyResponse（cerFilePath を受ける版）を呼ぶ</summary>
        private static Result Verify(string queryString, string samlResponse, string cerFilePath)
        {
            Result r = new Result();
            XmlDocument doc;
            r.Ok = SAML2Client.VerifyResponse(queryString, samlResponse, cerFilePath,
                out r.NameId, out r.Iss, out r.Aud, out r.InResponseTo, out r.Recipient, out r.NotOnOrAfter,
                out r.StatusCode, out r.NameIDFormat, out r.AuthnContextClassRef, out doc);
            return r;
        }

        /// <summary>POST の応答を作る（IdP の鍵で署名）</summary>
        private static string PostResponse(SAML2Enum.StatusCode statusCode, bool withAssertion)
        {
            XmlDocument res = SAML2BindingsTests.CreateResponse(statusCode, withAssertion);
            string id = SAML2Bindings.GetIdInResponse(res, SAML2Bindings.CreateNamespaceManager(res));
            return SAML2Bindings.EncodeAndSignPost(res.OuterXml, id, TestCertificates.RsaPrivateKey());
        }

        /// <summary>
        /// POST：IdP の証明書で検証でき、Assertion の値が返る。
        /// </summary>
        [Test]
        public void VerifyResponse_Post()
        {
            Result r = Verify(null, PostResponse(SAML2Enum.StatusCode.Success, true), TestCertificates.RsaCer);

            Assert.That(r.Ok, Is.True);
            Assert.That(r.StatusCode, Is.EqualTo(SAML2Enum.StatusCode.Success));
            Assert.That(r.NameId, Is.EqualTo(SAML2BindingsTests.NameID));
            Assert.That(r.Iss, Is.EqualTo(SAML2BindingsTests.Issuer));
            Assert.That(r.Aud, Is.EqualTo(SAML2BindingsTests.Recipient));
            Assert.That(r.InResponseTo, Is.EqualTo(SAML2BindingsTests.InResponseTo));
            Assert.That(r.Recipient, Is.EqualTo(SAML2BindingsTests.Recipient));
            Assert.That(r.NotOnOrAfter, Is.GreaterThan(DateTime.UtcNow));
            Assert.That(r.NameIDFormat, Is.EqualTo(SAML2Enum.NameIDFormat.Unspecified));
            Assert.That(r.AuthnContextClassRef, Is.EqualTo(SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport));
        }

        /// <summary>Redirect：IdP の証明書で検証できる。</summary>
        [Test]
        public void VerifyResponse_Redirect()
        {
            string saml = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true).OuterXml;
            DigitalSignParam ds = new DigitalSignParam(
                TestCertificates.RsaPrivateKey().ExportParameters(true), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            string query = SAML2Bindings.EncodeAndSignRedirect(SAML2Enum.RequestOrResponse.Response, saml, "", ds);

            Result r = Verify(query, null, TestCertificates.RsaCer);
            Assert.That(r.Ok, Is.True);
            Assert.That(r.NameId, Is.EqualTo(SAML2BindingsTests.NameID));
        }

        /// <summary>
        /// 別の鍵で署名した応答は通らない。エラー応答は、署名が正しくても false（Assertion は使えない）。
        /// 応答が無ければ false。statusCode は、検証に失敗しても切り分けのために返る（#598）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.3（応答・アサーションの署名を検証する）")]
        [Basis("SAML 2.0 Profiles 4.1.4.2（エラーを返すなら Assertion を含めない）")]
        [Basis("#598")]
        public void VerifyResponse_Rejected()
        {
            using (RSA other = RSA.Create(2048))
            {
                XmlDocument res = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true);
                string id = SAML2Bindings.GetIdInResponse(res, SAML2Bindings.CreateNamespaceManager(res));
                Result wrongKey = Verify(null, SAML2Bindings.EncodeAndSignPost(res.OuterXml, id, other), TestCertificates.RsaCer);
                Assert.That(wrongKey.Ok, Is.False, "別の鍵");
                Assert.That(wrongKey.StatusCode, Is.EqualTo(SAML2Enum.StatusCode.Success), "statusCode は返る");
            }

            Result error = Verify(null, PostResponse(SAML2Enum.StatusCode.Requester, false), TestCertificates.RsaCer);
            Assert.That(error.Ok, Is.False, "エラー応答");
            Assert.That(error.StatusCode, Is.EqualTo(SAML2Enum.StatusCode.Requester));

            Assert.That(Verify(null, null, TestCertificates.RsaCer).Ok, Is.False, "応答が無い");
        }

        /// <summary>
        /// CreateRedirectRequest（DigitalSign を受ける版）：署名した要求は、同じ鍵で検証できる。要求の id が返る。
        /// </summary>
        [Test]
        public void CreateRedirectRequest_Signed()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                DigitalSignParam ds = new DigitalSignParam(rsa.ExportParameters(true), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                string id;
                string query = SAML2Client.CreateRedirectRequest(
                    SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpRedirect, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, "relay01", ds, out id);

                Assert.That(query, Does.StartWith("SAMLRequest="));
                Assert.That(SAML2Bindings.VerifyRedirect(query, rsa), Is.True);

                XmlDocument req = new XmlDocument();
                req.LoadXml(SAML2Bindings.DecodeRedirect(query));
                Assert.That(SAML2Bindings.GetIdInRequest(req, SAML2Bindings.CreateNamespaceManager(req)), Is.EqualTo(id));
            }
        }

        /// <summary>CreatePostRequest（RSA を受ける版）：XML 署名した要求は、同じ鍵で検証できる。</summary>
        [Test]
        public void CreatePostRequest_Signed()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                string id;
                string encoded = SAML2Client.CreatePostRequest(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, "relay01", rsa, out id);

                Assert.That(SAML2Bindings.VerifyPost(SAML2Bindings.DecodePost(encoded), id, rsa), Is.True);
            }
        }

        #region 食い違いと期限（bool 版と理由つきの版）

        /// <summary>応答を組み立て、Assertion を書き換えてから IdP の鍵で署名する</summary>
        private static string SignedPostWith(Action<XmlDocument, XmlNamespaceManager> edit)
        {
            XmlDocument res = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true);
            XmlNamespaceManager ns = SAML2Bindings.CreateNamespaceManager(res);
            edit(res, ns);
            string id = SAML2Bindings.GetIdInResponse(res, ns);
            return SAML2Bindings.EncodeAndSignPost(res.OuterXml, id, TestCertificates.RsaPrivateKey());
        }

        /// <summary>
        /// POST：ASCII 以外の文字を含む NameID の応答も、署名を確かめて通し、NameID をそのまま返す（#736）。
        /// 2026/12/01 まで us_ascii で符号化・復号しており、署名の後に "?" に潰れて、検証で落ちていた。
        /// </summary>
        [Test]
        [Basis("W3C XML 1.0 4.3.3（BOM も符号化の宣言も無い実体は UTF-8）")]
        [Basis("#736")]
        public void VerifyResponse_Post_NonAsciiNameId()
        {
            const string nameId = "日本語の利用者";
            string saml = SignedPostWith((res, ns) =>
                res.SelectSingleNode(SAML2Const.XPathNameIDInAssertion, ns).InnerText = nameId);

            SAML2VerifyResult r = VerifyWithReason(saml);
            Assert.That(r.IsValid, Is.True, r.ReasonDescription);
            Assert.That(r.NameId, Is.EqualTo(nameId));

            Result b = Verify(null, saml, TestCertificates.RsaCer);
            Assert.That(b.Ok, Is.True, "bool 版");
            Assert.That(b.NameId, Is.EqualTo(nameId), "bool 版");
        }

        /// <summary>
        /// Redirect：ASCII 以外の文字を含む NameID の応答も、署名を確かめて通し、NameID をそのまま返す（#736）。
        /// 2026/12/01 まで、署名（クエリの文字列）は通り、その後に "?" に潰れた NameID が返っていた。
        /// </summary>
        [Test]
        [Basis("W3C XML 1.0 4.3.3（BOM も符号化の宣言も無い実体は UTF-8）")]
        [Basis("#736")]
        public void VerifyResponse_Redirect_NonAsciiNameId()
        {
            const string nameId = "日本語の利用者";
            string saml = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true, nameId).OuterXml;
            DigitalSignParam ds = new DigitalSignParam(
                TestCertificates.RsaPrivateKey().ExportParameters(true), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            string query = SAML2Bindings.EncodeAndSignRedirect(SAML2Enum.RequestOrResponse.Response, saml, "", ds);

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(query, null, new RSA[] { TestCertificates.RsaPublicKey() },
                SAML2BindingsTests.Issuer, "", "", null, null);
            Assert.That(r.IsValid, Is.True, r.ReasonDescription);
            Assert.That(r.NameId, Is.EqualTo(nameId));

            Result b = Verify(query, null, TestCertificates.RsaCer);
            Assert.That(b.Ok, Is.True, "bool 版");
            Assert.That(b.NameId, Is.EqualTo(nameId), "bool 版");
        }

        /// <summary>
        /// UTF-8 として正しくない応答・要求は、読めないものとして断る（理由つきの版は Unreadable、VerifyRequest は false。#736）。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.VerifyRequest の remarks（外から来た値なので、読めなくても例外にせず false を返す）")]
        [Basis("設計：SAML2Bindings.DecodePost の remarks（正しくない UTF-8 は DecoderFallbackException）")]
        [Basis("#736")]
        public void InvalidUtf8_Unreadable()
        {
            // 0xFF は UTF-8 に現れないバイト
            string post = Convert.ToBase64String(new byte[] { 0x3C, 0x61, 0x3E, 0xFF, 0x3C, 0x2F, 0x61, 0x3E });

            SAML2VerifyResult r = VerifyWithReason(post);
            Assert.That(r.IsValid, Is.False);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.Unreadable));

            string iss, id;
            XmlDocument req;
            Assert.That(SAML2Client.VerifyRequest(null, post, new RSA[] { TestCertificates.RsaPublicKey() },
                out iss, out id, out req), Is.False);
        }

        /// <summary>
        /// Redirect：展開した後の大きさが上限（既定 256 KB）を超える応答・要求は、署名を確かめる前に、読めないものとして断る
        /// （理由つきの版は Unreadable、VerifyRequest は false、bool 版の VerifyResponse は InvalidDataException。#863）。
        /// 同じ応答でも、上限を広げれば通る（断ったのは大きさのため）。
        /// </summary>
        [Test]
        [Basis("#863（HTTP-Redirect Binding のメッセージの展開に、展開した後の大きさの上限を持つ）")]
        [Basis("設計：SAML2Bindings.DecodeRedirect の remarks（上限を超えたら InvalidDataException）")]
        [Basis("設計：SAML2Client.VerifyRequest の remarks（外から来た値なので、読めなくても例外にせず false を返す）")]
        public void Redirect_InflatedOverLimit_Unreadable()
        {
            // 署名の対象（根の要素）の外に、300,000 文字の注釈を置く（縮めると 1 KB ほど。展開すると 256 KB を超える）
            string padding = "<!--" + new string('A', 300000) + "-->";
            string saml = padding + SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true).OuterXml;
            DigitalSignParam ds = new DigitalSignParam(
                TestCertificates.RsaPrivateKey().ExportParameters(true), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            string query = SAML2Bindings.EncodeAndSignRedirect(SAML2Enum.RequestOrResponse.Response, saml, "", ds);
            Assert.That(query.Length, Is.LessThan(4096), "小さなクエリ");

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(query, null, new RSA[] { TestCertificates.RsaPublicKey() },
                SAML2BindingsTests.Issuer, "", "", null, null);
            Assert.That(r.IsValid, Is.False);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.Unreadable));
            Assert.That(r.ReasonDescription, Does.Contain("InvalidDataException"));

            Assert.That(() => Verify(query, null, TestCertificates.RsaCer), Throws.TypeOf<System.IO.InvalidDataException>(), "bool 版");

            string reqId;
            string request = padding + SAML2Bindings.CreateRequest("https://sp.example.com/",
                SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.EmailAddress,
                "https://sp.example.com/acs", out reqId).OuterXml;
            string requestQuery = SAML2Bindings.EncodeAndSignRedirect(SAML2Enum.RequestOrResponse.Request, request, "", ds);
            string iss, id;
            XmlDocument req;
            Assert.That(SAML2Client.VerifyRequest(requestQuery, null, new RSA[] { TestCertificates.RsaPublicKey() },
                out iss, out id, out req), Is.False, "要求");

            long before = SAML2Bindings.MaxInflatedSize;
            try
            {
                SAML2Bindings.MaxInflatedSize = 1024 * 1024;
                SAML2VerifyResult wide = SAML2Client.VerifyResponseWithReason(query, null, new RSA[] { TestCertificates.RsaPublicKey() },
                    SAML2BindingsTests.Issuer, "", "", null, null);
                Assert.That(wide.IsValid, Is.True, "上限を広げれば通る : " + wide.ReasonDescription);
            }
            finally
            {
                SAML2Bindings.MaxInflatedSize = before;
            }
        }

        /// <summary>理由つきの版で検証する（IdP の証明書）</summary>
        private static SAML2VerifyResult VerifyWithReason(string saml)
        {
            return SAML2Client.VerifyResponseWithReason(null, saml, new RSA[] { TestCertificates.RsaPublicKey() },
                SAML2BindingsTests.Issuer, "", "", null, null);
        }

        /// <summary>
        /// NotOnOrAfter の片方（Conditions）が読めない応答。
        /// 理由つきの版は Expired で断る（読めない方を無視して、もう片方で通さない）。
        /// bool 版は従来どおり例外を投げる（振る舞いを変えていない）。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.TryGetEarlier の remarks（読めない方を無視して、もう片方で通すことはしない）")]
        public void NotOnOrAfter_Unreadable()
        {
            string saml = SignedPostWith((res, ns) =>
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathConditionsInAssertion, ns)).SetAttribute("NotOnOrAfter", "not-a-date"));

            SAML2VerifyResult r = VerifyWithReason(saml);
            Assert.That(r.IsValid, Is.False);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.Expired));
            Assert.That(r.ReasonDescription, Does.Contain("could not be read"));

            Assert.That(() => Verify(null, saml, TestCertificates.RsaCer), Throws.Exception, "bool 版は従来どおり例外");
        }

        /// <summary>
        /// Issuer が Response と Assertion で食い違う応答。
        /// bool 版は false（out の iss は空のまま）、理由つきの版は Conflicted。
        /// 片方だけに Issuer が在る応答は、どちらの版もその値を採る。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.2（Response の Issuer は省いてよいが、在れば IdP を示す。各 Assertion の Issuer も IdP を示す）")]
        public void Issuer_Conflicted()
        {
            string conflicted = SignedPostWith((res, ns) =>
                res.SelectSingleNode(SAML2Const.XPathIssuerInAssertion, ns).InnerText = "https://other.example.com/");

            Result r = Verify(null, conflicted, TestCertificates.RsaCer);
            Assert.That(r.Ok, Is.False);
            Assert.That(r.Iss, Is.Empty, "食い違ったら値を入れずに返す（従来どおり）");
            Assert.That(VerifyWithReason(conflicted).Reason, Is.EqualTo(SAML2VerifyResult.Reasons.Conflicted));

            string onlyAssertion = SignedPostWith((res, ns) =>
                res.SelectSingleNode(SAML2Const.XPathIssuerInResponse, ns).InnerText = "");

            Result r2 = Verify(null, onlyAssertion, TestCertificates.RsaCer);
            Assert.That(r2.Ok, Is.True);
            Assert.That(r2.Iss, Is.EqualTo(SAML2BindingsTests.Issuer));
            Assert.That(VerifyWithReason(onlyAssertion).Issuer, Is.EqualTo(SAML2BindingsTests.Issuer));
        }


        /// <summary>W3C 形式の時刻（今から minutes 分後）</summary>
        private static string W3c(int minutes)
        {
            return Touryo.Infrastructure.Public.Str.FormatConverter.ToW3cTimestamp(DateTime.UtcNow.AddMinutes(minutes));
        }

        /// <summary>
        /// NotOnOrAfter が SubjectConfirmationData と Conditions で違えば、短い方を採る（bool 版）。
        /// どちらが短くても、その値が out に返る。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.3（SubjectConfirmationData の NotOnOrAfter が過ぎていない）")]
        [Basis("SAML 2.0 Core 2.5.1.2（Conditions の NotOnOrAfter で、有効な期間が終わる）")]
        public void NotOnOrAfter_PicksShorter()
        {
            foreach (bool conditionsShorter in new bool[] { true, false })
            {
                string shorter = W3c(5);
                string longer = W3c(30);

                string saml = SignedPostWith((res, ns) =>
                {
                    ((XmlElement)res.SelectSingleNode(SAML2Const.XPathConditionsInAssertion, ns))
                        .SetAttribute("NotOnOrAfter", conditionsShorter ? shorter : longer);
                    ((XmlElement)res.SelectSingleNode(SAML2Const.XPathSubjectConfirmationDataInAssertion, ns))
                        .SetAttribute("NotOnOrAfter", conditionsShorter ? longer : shorter);
                });

                Result r = Verify(null, saml, TestCertificates.RsaCer);
                Assert.That(r.Ok, Is.True, "Conditions が短い : " + conditionsShorter);
                Assert.That(r.NotOnOrAfter,
                    Is.EqualTo(Touryo.Infrastructure.Public.Str.FormatConverter.FromW3cTimestamp(shorter)), "短い方");

                Assert.That(VerifyWithReason(saml).IsValid, Is.True, VerifyWithReason(saml).ReasonDescription);
            }
        }

        /// <summary>期限が切れた Assertion：bool 版は false、理由つきの版は Expired。</summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.3（SubjectConfirmationData の NotOnOrAfter が過ぎていない）")]
        [Basis("SAML 2.0 Core 2.5.1.2（Conditions の NotOnOrAfter で、有効な期間が終わる）")]
        public void NotOnOrAfter_Expired()
        {
            string expired = W3c(-5);
            string saml = SignedPostWith((res, ns) =>
            {
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathConditionsInAssertion, ns)).SetAttribute("NotOnOrAfter", expired);
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathSubjectConfirmationDataInAssertion, ns)).SetAttribute("NotOnOrAfter", expired);
            });

            Assert.That(Verify(null, saml, TestCertificates.RsaCer).Ok, Is.False);

            SAML2VerifyResult r = VerifyWithReason(saml);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.Expired));
            Assert.That(r.NotExpired, Is.False);
        }

        /// <summary>W3C 形式の時刻（今から seconds 秒後）</summary>
        private static string W3cSeconds(int seconds)
        {
            return Touryo.Infrastructure.Public.Str.FormatConverter.ToW3cTimestamp(DateTime.UtcNow.AddSeconds(seconds));
        }

        /// <summary>時計のずれの許容幅を一時的に替えて実行する（プロセス全体に効く static なので、必ず戻す）</summary>
        private static void WithClockSkew(int seconds, Action action)
        {
            int saved = CmnJwtToken.ClockSkewSeconds;
            try
            {
                CmnJwtToken.ClockSkewSeconds = seconds;
                action();
            }
            finally
            {
                CmnJwtToken.ClockSkewSeconds = saved;
            }
        }

        /// <summary>
        /// Conditions の NotBefore が未来（許容幅の外）の Assertion：bool 版は false、理由つきの版は NotYetValid（#733）。
        /// NotBefore の値は、断っても結果に入る（切り分けのため）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 2.5.1.2（NotBefore で、有効な期間が始まる）")]
        [Basis("SAML 2.0 Core 2.5.1.1（Invalid と判断した条件を持つアサーションは、拒否しなければならない）")]
        [Basis("#733")]
        public void NotBefore_Future_Rejected()
        {
            string future = W3c(5);
            string saml = SignedPostWith((res, ns) =>
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathConditionsInAssertion, ns)).SetAttribute("NotBefore", future));

            WithClockSkew(10, () =>
            {
                Assert.That(Verify(null, saml, TestCertificates.RsaCer).Ok, Is.False, "bool 版");

                SAML2VerifyResult r = VerifyWithReason(saml);
                Assert.That(r.IsValid, Is.False);
                Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.NotYetValid));
                Assert.That(r.ReasonDescription, Does.Contain("not yet valid"));
                Assert.That(r.NotBefore,
                    Is.EqualTo(Touryo.Infrastructure.Public.Str.FormatConverter.FromW3cTimestamp(future)));
            });
        }

        /// <summary>
        /// NotBefore が少し未来でも、時計のずれの許容幅（CmnJwtToken.ClockSkewSeconds）の内側なら通す。
        /// 許容幅を 0 にすれば、同じ応答を断る（#733）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.3（プロバイダ間の時計のずれを見込む）")]
        [Basis("設計：SAML2Client.IsNotBeforeReached の remarks（未来の側だけ、ClockSkewSeconds を許す。#689 の nbf と同じ）")]
        public void NotBefore_WithinClockSkew()
        {
            string soon = W3cSeconds(5);
            string saml = SignedPostWith((res, ns) =>
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathConditionsInAssertion, ns)).SetAttribute("NotBefore", soon));

            WithClockSkew(60, () =>
            {
                Assert.That(Verify(null, saml, TestCertificates.RsaCer).Ok, Is.True, "bool 版");
                SAML2VerifyResult r = VerifyWithReason(saml);
                Assert.That(r.IsValid, Is.True, r.ReasonDescription);
            });

            WithClockSkew(0, () =>
            {
                Assert.That(Verify(null, saml, TestCertificates.RsaCer).Ok, Is.False, "許容幅 0 の bool 版");
                Assert.That(VerifyWithReason(saml).Reason, Is.EqualTo(SAML2VerifyResult.Reasons.NotYetValid), "許容幅 0");
            });
        }

        /// <summary>
        /// NotBefore が SubjectConfirmationData と Conditions の両方に在れば、遅い方を採る（#733）。
        /// SubjectConfirmationData の方が未来なら、Conditions が「いま」でも断る。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 2.4.1.2（SubjectConfirmationData の NotBefore より前は、主体を確認できない）")]
        [Basis("SAML 2.0 Core 2.5.1.2（Conditions の NotBefore で、有効な期間が始まる）")]
        public void NotBefore_PicksLater()
        {
            string future = W3c(5);
            string saml = SignedPostWith((res, ns) =>
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathSubjectConfirmationDataInAssertion, ns)).SetAttribute("NotBefore", future));

            WithClockSkew(10, () =>
            {
                Assert.That(Verify(null, saml, TestCertificates.RsaCer).Ok, Is.False, "bool 版");

                SAML2VerifyResult r = VerifyWithReason(saml);
                Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.NotYetValid));
                Assert.That(r.NotBefore,
                    Is.EqualTo(Touryo.Infrastructure.Public.Str.FormatConverter.FromW3cTimestamp(future)), "遅い方");
            });
        }

        /// <summary>
        /// NotBefore が読めない Assertion：理由つきの版は NotYetValid、bool 版は false（例外にしない。#733）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 2.5.1.1（評価できない条件は Indeterminate で、拒否しなければならない）")]
        public void NotBefore_Unreadable()
        {
            string saml = SignedPostWith((res, ns) =>
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathConditionsInAssertion, ns)).SetAttribute("NotBefore", "not-a-date"));

            SAML2VerifyResult r = VerifyWithReason(saml);
            Assert.That(r.IsValid, Is.False);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.NotYetValid));
            Assert.That(r.ReasonDescription, Does.Contain("could not be read"));

            Assert.That(Verify(null, saml, TestCertificates.RsaCer).Ok, Is.False, "bool 版");
        }

        /// <summary>
        /// SubjectConfirmationData の NotBefore だけが読めない Assertion も、同じく断る（#733）。
        /// Conditions の NotBefore は読めても、読めない方を無視して通さない（SAML2Client.TryGetLater の remarks）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 2.5.1.1（評価できない条件は Indeterminate で、拒否しなければならない）")]
        public void NotBefore_SubjectConfirmationDataUnreadable()
        {
            string saml = SignedPostWith((res, ns) =>
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathSubjectConfirmationDataInAssertion, ns)).SetAttribute("NotBefore", "not-a-date"));

            SAML2VerifyResult r = VerifyWithReason(saml);
            Assert.That(r.IsValid, Is.False);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.NotYetValid));
            Assert.That(r.ReasonDescription, Does.Contain("could not be read"));

            Assert.That(Verify(null, saml, TestCertificates.RsaCer).Ok, Is.False, "bool 版");
        }

        /// <summary>NotBefore が無い Assertion は、従来どおり通す（SAML Core 2.5.1.2：無ければ開始の制限は無い。#733）。</summary>
        [Test]
        [Basis("SAML 2.0 Core 2.5.1.2（NotBefore を省けば、NotOnOrAfter より前ならいつでも有効）")]
        public void NotBefore_Absent_Accepted()
        {
            string saml = SignedPostWith((res, ns) =>
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathConditionsInAssertion, ns)).RemoveAttribute("NotBefore"));

            Assert.That(Verify(null, saml, TestCertificates.RsaCer).Ok, Is.True, "bool 版");
            SAML2VerifyResult r = VerifyWithReason(saml);
            Assert.That(r.IsValid, Is.True, r.ReasonDescription);
            Assert.That(r.NotBefore, Is.Null);
        }

        /// <summary>InResponseTo が SubjectConfirmationData と Response で食い違えば、bool 版は false、理由つきの版は Conflicted。</summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.3（SubjectConfirmationData の InResponseTo は、元の AuthnRequest の ID と等しい）")]
        [Basis("SAML 2.0 Core 3.2.2（Response の InResponseTo は、要求の ID と一致する）")]
        public void InResponseTo_Conflicted()
        {
            string saml = SignedPostWith((res, ns) =>
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathSubjectConfirmationDataInAssertion, ns)).SetAttribute("InResponseTo", "other"));

            Result r = Verify(null, saml, TestCertificates.RsaCer);
            Assert.That(r.Ok, Is.False);
            Assert.That(r.InResponseTo, Is.Null.Or.Empty, "食い違ったら値を入れずに返す");
            Assert.That(VerifyWithReason(saml).Reason, Is.EqualTo(SAML2VerifyResult.Reasons.Conflicted));
        }

        /// <summary>
        /// 署名もスキーマも正しいエラー応答（Assertion 付き）：理由つきの版は ErrorStatus で、SignatureVerified は false にする
        /// （エラー応答の中身を使わせない）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.2（エラーを返すなら Assertion を含めない）")]
        public void ErrorStatus_WithAssertion()
        {
            XmlDocument res = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Requester, true);
            string id = SAML2Bindings.GetIdInResponse(res, SAML2Bindings.CreateNamespaceManager(res));
            string saml = SAML2Bindings.EncodeAndSignPost(res.OuterXml, id, TestCertificates.RsaPrivateKey());

            SAML2VerifyResult r = VerifyWithReason(saml);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.ErrorStatus));
            Assert.That(r.SignatureVerified, Is.False);
            Assert.That(r.ReasonDescription, Does.Contain("Requester"));
        }

        /// <summary>Recipient だけが ACS URL と違えば RecipientMismatch（Audience は一致）。</summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.3（SubjectConfirmationData の Recipient は、届いた ACS URL と一致する）")]
        public void RecipientMismatch()
        {
            string saml = SignedPostWith((res, ns) =>
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathSubjectConfirmationDataInAssertion, ns))
                    .SetAttribute("Recipient", "https://other.example.com/acs"));

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, saml, new RSA[] { TestCertificates.RsaPublicKey() },
                SAML2BindingsTests.Issuer, SAML2BindingsTests.Recipient, "", null, null);

            Assert.That(r.AudienceMatched, Is.True);
            Assert.That(r.RecipientMatched, Is.False);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.RecipientMismatch));
        }

        /// <summary>
        /// Redirect の応答（クエリ文字列の全体を署名する）も、Destination を ACS URL と照合する。
        /// 別の SP の ACS URL・無い Destination は DestinationMismatch、自分の ACS URL なら通る（#792）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Bindings 3.4.5.2（署名したメッセージの Destination は、受けた側が受けた場所と一致することを確かめる）")]
        [Basis("#792")]
        public void Redirect_Destination()
        {
            DigitalSignParam ds = new DigitalSignParam(
                TestCertificates.RsaPrivateKey().ExportParameters(true), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

            Func<Action<XmlDocument>, SAML2VerifyResult> verify = edit =>
            {
                XmlDocument res = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true);
                if (edit != null) edit(res);
                string query = SAML2Bindings.EncodeAndSignRedirect(SAML2Enum.RequestOrResponse.Response, res.OuterXml, "", ds);
                return SAML2Client.VerifyResponseWithReason(query, null, new RSA[] { TestCertificates.RsaPublicKey() },
                    SAML2BindingsTests.Issuer, SAML2BindingsTests.Recipient, "", null, null);
            };

            SAML2VerifyResult ok = verify(null);
            Assert.That(ok.IsValid, Is.True, ok.ReasonDescription);
            Assert.That(ok.DestinationMatched, Is.True);

            SAML2VerifyResult other = verify(res => res.DocumentElement.SetAttribute(SAML2Const.AttrDestination, "https://other-sp.example.com/acs"));
            Assert.That(other.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.DestinationMismatch), other.ReasonDescription);
            Assert.That(other.DestinationMatched, Is.False);

            SAML2VerifyResult absent = verify(res => res.DocumentElement.RemoveAttribute(SAML2Const.AttrDestination));
            Assert.That(absent.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.DestinationMismatch), absent.ReasonDescription);
        }

        /// <summary>Redirect で SigAlg が無ければ NoSigAlg（署名を検証できない）。</summary>
        [Test]
        [Basis("SAML 2.0 Bindings 3.4.4.1（署名するなら SigAlg を含める）")]
        public void Redirect_NoSigAlg()
        {
            DigitalSign ds = new DigitalSignParam(
                TestCertificates.RsaPrivateKey().ExportParameters(true), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            string query = SAML2Bindings.EncodeAndSignRedirect(SAML2Enum.RequestOrResponse.Response,
                SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true).OuterXml, "relay01", ds);

            string noSigAlg = System.Text.RegularExpressions.Regex.Replace(query, "&?" + SAML2Const.QueryParamSigAlg + "=[^&]*", "");
            Assert.That(noSigAlg, Does.Not.Contain(SAML2Const.QueryParamSigAlg + "="));

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(noSigAlg, null, new RSA[] { TestCertificates.RsaPublicKey() },
                SAML2BindingsTests.Issuer, "", "", "relay01", "relay01");
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.NoSigAlg));
        }
        #endregion

        #region bearer の確認と、評価できない条件（#798）

        /// <summary>Assertion の SubjectConfirmation（応答の中）</summary>
        private static XmlElement SubjectConfirmation(XmlDocument res, XmlNamespaceManager ns)
        {
            return (XmlElement)res.SelectSingleNode(SAML2Const.XPathSubjectConfirmationInAssertion, ns);
        }

        /// <summary>Assertion の Conditions に、要素を足す</summary>
        private static void AppendCondition(XmlDocument res, XmlNamespaceManager ns, string prefix, string localName, string namespaceUri)
        {
            XmlElement conditions = (XmlElement)res.SelectSingleNode(SAML2Const.XPathConditionsInAssertion, ns);
            conditions.AppendChild(res.CreateElement(prefix, localName, namespaceUri));
        }

        /// <summary>
        /// 照合する SubjectConfirmation の Method が bearer でなければ、NotBearer で断る（bool 版は false）。
        /// 対照として、書き換えない応答は通る。
        /// </summary>
        [Test]
        [TestCase(SAML2Const.UrnMethodPoP)]
        [TestCase("urn:oasis:names:tc:SAML:2.0:cm:sender-vouches")]
        [TestCase("")]
        [Basis("SAML 2.0 Profiles 4.1.4.2（Web SSO の Assertion は、bearer の SubjectConfirmation を持たなければならない）")]
        [Basis("SAML 2.0 Profiles 4.1.4.3（SP は、bearer の SubjectConfirmationData の Recipient・NotOnOrAfter・InResponseTo を確かめる）")]
        [Basis("OTR-REQ-SAML-PROF-4.1.4.3-5")]
        [Basis("#798")]
        public void NotBearer_Rejected(string method)
        {
            Assert.That(VerifyWithReason(SignedPostWith((res, ns) => { })).Reason,
                Is.EqualTo(SAML2VerifyResult.Reasons.Valid), "対照");

            string saml = SignedPostWith((res, ns) => SubjectConfirmation(res, ns).SetAttribute(SAML2Const.AttrMethod, method));

            SAML2VerifyResult r = VerifyWithReason(saml);
            Assert.That(r.IsValid, Is.False);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.NotBearer));
            Assert.That(r.SignatureVerified, Is.False);

            Assert.That(Verify(null, saml, TestCertificates.RsaCer).Ok, Is.False, "bool 版");
        }

        /// <summary>
        /// bearer の SubjectConfirmation のほかに、SubjectConfirmationData を持たない SubjectConfirmation（holder-of-key）が並んでいても通る。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 2.4.1（Subject は SubjectConfirmation を複数持てる）")]
        [Basis("SAML 2.0 Profiles 4.1.4.2（bearer の SubjectConfirmation を、少なくとも 1 つ持つ）")]
        [Basis("#798")]
        public void Bearer_WithOtherConfirmationWithoutData_Valid()
        {
            string saml = SignedPostWith((res, ns) =>
            {
                XmlElement bearer = SubjectConfirmation(res, ns);
                XmlElement other = res.CreateElement("saml", "SubjectConfirmation", SAML2Const.UrnAssertion);
                other.SetAttribute(SAML2Const.AttrMethod, SAML2Const.UrnMethodPoP);
                bearer.ParentNode.InsertBefore(other, bearer);
            });

            Assert.That(VerifyWithReason(saml).Reason, Is.EqualTo(SAML2VerifyResult.Reasons.Valid));
            Assert.That(Verify(null, saml, TestCertificates.RsaCer).Ok, Is.True, "bool 版");
        }

        /// <summary>
        /// Conditions に、SAML Core 2.5.1 が定めない条件（saml:Condition・ほかの名前空間の要素）が在れば、ConditionIndeterminate で断る（bool 版は false）。
        /// </summary>
        [Test]
        [TestCase("saml", "Condition", SAML2Const.UrnAssertion)]
        [TestCase("x", "Unknown", "urn:example:x")]
        [TestCase("x", "AudienceRestriction", "urn:example:x")]
        [Basis("SAML 2.0 Core 2.5.1.1（評価できない条件は Indeterminate で、その Assertion は拒否しなければならない）")]
        [Basis("OTR-REQ-SAML-CORE-2.5.1.1-2")]
        [Basis("#798")]
        public void UnknownCondition_Rejected(string prefix, string localName, string namespaceUri)
        {
            string saml = SignedPostWith((res, ns) => AppendCondition(res, ns, prefix, localName, namespaceUri));

            SAML2VerifyResult r = VerifyWithReason(saml);
            Assert.That(r.IsValid, Is.False);
            Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.ConditionIndeterminate));

            Assert.That(Verify(null, saml, TestCertificates.RsaCer).Ok, Is.False, "bool 版");
        }

        /// <summary>
        /// Conditions の属性（NotBefore・NotOnOrAfter のほか）と、xsi:type で型を替えた AudienceRestriction も、評価できない条件として断る。
        /// 対照として、名前空間の宣言を足しただけの Conditions は通る。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 2.5.1.1（Conditions の子の要素か属性を評価できなければ Indeterminate で、その Assertion は拒否しなければならない）")]
        [Basis("OTR-REQ-SAML-CORE-2.5.1.1-2")]
        [Basis("#798")]
        public void UnknownConditionsAttributeOrTypedCondition_Rejected()
        {
            string withXmlns = SignedPostWith((res, ns) =>
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathConditionsInAssertion, ns)).SetAttribute("xmlns:x", "urn:example:x"));
            Assert.That(VerifyWithReason(withXmlns).Reason, Is.EqualTo(SAML2VerifyResult.Reasons.Valid), "対照：名前空間の宣言");

            string attr = SignedPostWith((res, ns) =>
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathConditionsInAssertion, ns)).SetAttribute("foo", "urn:example:x", "1"));
            Assert.That(VerifyWithReason(attr).Reason, Is.EqualTo(SAML2VerifyResult.Reasons.ConditionIndeterminate), "ほかの名前空間の属性");
            Assert.That(Verify(null, attr, TestCertificates.RsaCer).Ok, Is.False, "bool 版：属性");

            string typed = SignedPostWith((res, ns) =>
                ((XmlElement)res.SelectSingleNode(SAML2Const.XPathAudienceRestrictionInAssertion, ns))
                    .SetAttribute("type", "http://www.w3.org/2001/XMLSchema-instance", "x:MyRestriction"));
            Assert.That(VerifyWithReason(typed).Reason, Is.EqualTo(SAML2VerifyResult.Reasons.ConditionIndeterminate), "型を替えた AudienceRestriction");
        }

        /// <summary>
        /// OneTimeUse・ProxyRestriction は、評価できる条件として通す（部品は Assertion を保持せず、別の Assertion を出さない）。
        /// </summary>
        [Test]
        [TestCase("OneTimeUse")]
        [TestCase("ProxyRestriction")]
        [Basis("SAML 2.0 Core 2.5.1.5（OneTimeUse。義務は、Assertion を保持する側に掛かる）")]
        [Basis("SAML 2.0 Core 2.5.1.6（ProxyRestriction。義務は、受けた Assertion をもとに別の Assertion を出す側に掛かる）")]
        [Basis("設計：SAML2Client.HasOnlyKnownConditions の remarks")]
        public void KnownCondition_Valid(string localName)
        {
            string saml = SignedPostWith((res, ns) => AppendCondition(res, ns, "saml", localName, SAML2Const.UrnAssertion));

            Assert.That(VerifyWithReason(saml).Reason, Is.EqualTo(SAML2VerifyResult.Reasons.Valid));
            Assert.That(Verify(null, saml, TestCertificates.RsaCer).Ok, Is.True, "bool 版");
        }

        /// <summary>
        /// Redirect の応答と、Assertion だけを署名した POST の応答も、同じく断る。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.2（Web SSO の Assertion は、bearer の SubjectConfirmation を持たなければならない）")]
        [Basis("SAML 2.0 Core 2.5.1.1（評価できない条件は Indeterminate で、その Assertion は拒否しなければならない）")]
        [Basis("#798")]
        public void NotBearerAndUnknownCondition_RedirectAndAssertionOnly_Rejected()
        {
            RSA[] keys = new RSA[] { TestCertificates.RsaPublicKey() };
            DigitalSign ds = new DigitalSignParam(
                TestCertificates.RsaPrivateKey().ExportParameters(true), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

            // Redirect
            Action<XmlDocument, XmlNamespaceManager> notBearer = (res, ns) => SubjectConfirmation(res, ns).SetAttribute(SAML2Const.AttrMethod, SAML2Const.UrnMethodPoP);
            Action<XmlDocument, XmlNamespaceManager> unknown = (res, ns) => AppendCondition(res, ns, "saml", "Condition", SAML2Const.UrnAssertion);
            foreach (Tuple<Action<XmlDocument, XmlNamespaceManager>, SAML2VerifyResult.Reasons> c in new[] {
                Tuple.Create(notBearer, SAML2VerifyResult.Reasons.NotBearer),
                Tuple.Create(unknown, SAML2VerifyResult.Reasons.ConditionIndeterminate) })
            {
                XmlDocument res = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true);
                c.Item1(res, SAML2Bindings.CreateNamespaceManager(res));
                string query = SAML2Bindings.EncodeAndSignRedirect(SAML2Enum.RequestOrResponse.Response, res.OuterXml, "", ds);
                Assert.That(SAML2Client.VerifyResponseWithReason(query, null, keys, SAML2BindingsTests.Issuer, "", "", null, null).Reason,
                    Is.EqualTo(c.Item2), "Redirect：" + c.Item2);
            }

            // Assertion だけを署名した POST（#769）。対照・holder-of-key・知らない条件
            foreach (SAML2VerifyResult.Reasons expected in new[] {
                SAML2VerifyResult.Reasons.Valid, SAML2VerifyResult.Reasons.NotBearer, SAML2VerifyResult.Reasons.ConditionIndeterminate })
            {
                string responseId, assertionId;
                XmlDocument response = SAML2Bindings.CreateResponse(SAML2BindingsTests.Issuer, SAML2BindingsTests.Recipient,
                    SAML2BindingsTests.InResponseTo, SAML2Enum.StatusCode.Success, out responseId);
                XmlDocument assertion = SAML2Bindings.CreateAssertion(
                    SAML2BindingsTests.InResponseTo, SAML2BindingsTests.Issuer, SAML2BindingsTests.NameID,
                    SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                    3600, SAML2BindingsTests.Recipient, out assertionId);
                if (expected == SAML2VerifyResult.Reasons.NotBearer)
                {
                    ((XmlElement)assertion.GetElementsByTagName("SubjectConfirmation", SAML2Const.UrnAssertion)[0])
                        .SetAttribute(SAML2Const.AttrMethod, SAML2Const.UrnMethodPoP);
                }
                if (expected == SAML2VerifyResult.Reasons.ConditionIndeterminate)
                {
                    assertion.GetElementsByTagName("Conditions", SAML2Const.UrnAssertion)[0]
                        .AppendChild(assertion.CreateElement("saml", "Condition", SAML2Const.UrnAssertion));
                }
                assertion = new Touryo.Infrastructure.Public.Security.Xml.SignedXml2(TestCertificates.RsaPrivateKey()).Create(assertion, assertionId);
                response.DocumentElement.AppendChild(response.ImportNode(assertion.DocumentElement, true));
                string saml = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(response.OuterXml));

                Assert.That(SAML2Client.VerifyResponseWithReason(null, saml, keys, SAML2BindingsTests.Issuer, "", "", null, null).Reason,
                    Is.EqualTo(expected), "Assertion だけを署名：" + expected);
            }
        }

        #endregion

        #region 鍵を受ける版は設定へ倒さない

        /// <summary>
        /// 鍵・証明書を受ける版は、null・空を ArgumentNullException にする（設定へは倒さない）。
        /// 素通しにすると、SAML2Bindings.EncodeAndSign* が黙って無署名の要求を出すため。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.CreateRedirectRequest・CreatePostRequest（鍵を受ける版）の remarks（null を素通しにすると無署名の要求を出すので、例外にする。#606）")]
        public void KeyOverloads_RejectNull()
        {
            string id;

            Assert.Throws<ArgumentNullException>(() => SAML2Client.CreateRedirectRequest(
                SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpRedirect, SAML2Enum.NameIDFormat.Unspecified,
                "https://sp.example.com/", SAML2BindingsTests.Recipient, "relay01", (DigitalSign)null, out id));

            Assert.Throws<ArgumentNullException>(() => SAML2Client.CreatePostRequest(
                SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                "https://sp.example.com/", SAML2BindingsTests.Recipient, "relay01", (RSA)null, out id));

            string saml = PostResponse(SAML2Enum.StatusCode.Success, true);
            Assert.Throws<ArgumentNullException>(() => Verify(null, saml, null));
            Assert.Throws<ArgumentNullException>(() => Verify(null, saml, ""));
            Assert.Throws<ArgumentNullException>(() => Verify(null, null, null), "応答が無くても、引数の誤りは例外");
        }

#if NETCOREAPP
        /// <summary>
        /// 鍵を受けない版は、設定（SpRp_RsaPfxFilePath / SpRp_RsaPfxPassword / SpRp_RsaCerFilePath）の鍵を使う（net10.0 だけ。構成を差し替える）。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.CreateRedirectRequest・CreatePostRequest・VerifyResponse（鍵を受けない版）の remarks（CmnClientParams の鍵を使う）")]
        public void ConfigOverloads_UseConfiguredKeys()
        {
            System.Collections.Generic.Dictionary<string, string> values = new System.Collections.Generic.Dictionary<string, string>
            {
                { "appSettings:SpRp_RsaPfxFilePath", TestCertificates.RsaPfx },
                { "appSettings:SpRp_RsaPfxPassword", TestCertificates.Password },
                { "appSettings:SpRp_RsaCerFilePath", TestCertificates.RsaCer }
            };

            try
            {
                Touryo.Infrastructure.Public.Util.GetConfigParameter.InitConfiguration(
                    new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(values).Build());

                string id;
                RSA pub = TestCertificates.RsaPublicKey();

                // Redirect（設定の鍵で署名）
                string query = SAML2Client.CreateRedirectRequest(
                    SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpRedirect, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, "relay01", out id);
                Assert.That(SAML2Bindings.VerifyRedirect(query, pub), Is.True);

                // POST（設定の鍵で署名）
                string encoded = SAML2Client.CreatePostRequest(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, "relay01", out id);
                Assert.That(SAML2Bindings.VerifyPost(SAML2Bindings.DecodePost(encoded), id, pub), Is.True);

                // 検証（設定の証明書）
                string nameId, iss, aud, inResponseTo, recipient;
                DateTime? notOnOrAfter;
                SAML2Enum.StatusCode? statusCode;
                SAML2Enum.NameIDFormat? nameIDFormat;
                SAML2Enum.AuthnContextClassRef? authnContextClassRef;
                XmlDocument doc;
                Assert.That(SAML2Client.VerifyResponse(null, PostResponse(SAML2Enum.StatusCode.Success, true),
                    out nameId, out iss, out aud, out inResponseTo, out recipient, out notOnOrAfter,
                    out statusCode, out nameIDFormat, out authnContextClassRef, out doc), Is.True);
            }
            finally
            {
                Touryo.Infrastructure.Public.Util.GetConfigParameter.InitConfiguration(
                    new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                        .AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string>()).Build());
            }
        }

        /// <summary>
        /// Destination を入れる版（鍵を受けない版）も、設定の鍵で署名し、要求の Destination に送り先を入れる（#693）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Bindings 3.4.5.2（HTTP-Redirect。署名した要求の Destination には、送り先の URL を入れなければならない）")]
        [Basis("SAML 2.0 Bindings 3.5.5.2（HTTP-POST。同上）")]
        [Basis("設計：SAML2Client.CreateRedirectRequest・CreatePostRequest（Destination を入れる版・鍵を受けない版）の remarks（CmnClientParams の鍵を使う）")]
        public void ConfigOverloads_Destination()
        {
            const string sso = "https://idp.example.com/sso";
            System.Collections.Generic.Dictionary<string, string> values = new System.Collections.Generic.Dictionary<string, string>
            {
                { "appSettings:SpRp_RsaPfxFilePath", TestCertificates.RsaPfx },
                { "appSettings:SpRp_RsaPfxPassword", TestCertificates.Password }
            };

            try
            {
                Touryo.Infrastructure.Public.Util.GetConfigParameter.InitConfiguration(
                    new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(values).Build());

                string id;
                RSA pub = TestCertificates.RsaPublicKey();

                string query = SAML2Client.CreateRedirectRequest(
                    SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpRedirect, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, "relay01", out id);
                Assert.That(SAML2Bindings.VerifyRedirect(query, pub), Is.True);
                XmlDocument redirect = new XmlDocument();
                redirect.LoadXml(SAML2Bindings.DecodeRedirect(query));
                Assert.That(redirect.DocumentElement.GetAttribute(SAML2Const.AttrDestination), Is.EqualTo(sso));

                string encoded = SAML2Client.CreatePostRequest(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, "relay01", out id);
                string decoded = SAML2Bindings.DecodePost(encoded);
                Assert.That(SAML2Bindings.VerifyPost(decoded, id, pub), Is.True);
                XmlDocument posted = new XmlDocument();
                posted.LoadXml(decoded);
                Assert.That(posted.DocumentElement.GetAttribute(SAML2Const.AttrDestination), Is.EqualTo(sso));
            }
            finally
            {
                Touryo.Infrastructure.Public.Util.GetConfigParameter.InitConfiguration(
                    new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                        .AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string>()).Build());
            }
        }

        /// <summary>
        /// CreatePostRequest2（鍵を受けない版。relayState を受けない。#785）も、設定の鍵で署名し、要求の Destination に送り先を入れる。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Bindings 3.5.5.2（HTTP-POST。署名した要求の Destination には、送り先の URL を入れなければならない）")]
        [Basis("設計：SAML2Client.CreatePostRequest2（鍵を受けない版）の remarks（CmnClientParams の鍵を使う。destination の null・空は ArgumentNullException。#785）")]
        public void ConfigOverloads_CreatePostRequest2()
        {
            const string sso = "https://idp.example.com/sso";
            System.Collections.Generic.Dictionary<string, string> values = new System.Collections.Generic.Dictionary<string, string>
            {
                { "appSettings:SpRp_RsaPfxFilePath", TestCertificates.RsaPfx },
                { "appSettings:SpRp_RsaPfxPassword", TestCertificates.Password }
            };

            try
            {
                Touryo.Infrastructure.Public.Util.GetConfigParameter.InitConfiguration(
                    new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(values).Build());

                string id;
                RSA pub = TestCertificates.RsaPublicKey();

                string encoded = SAML2Client.CreatePostRequest2(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, out id);
                string decoded = SAML2Bindings.DecodePost(encoded);
                Assert.That(SAML2Bindings.VerifyPost(decoded, id, pub), Is.True);
                XmlDocument posted = new XmlDocument();
                posted.LoadXml(decoded);
                Assert.That(posted.DocumentElement.GetAttribute(SAML2Const.AttrDestination), Is.EqualTo(sso));

                // 送り先の null・空は ArgumentNullException（鍵を受ける版と同じ）
                Assert.That(Assert.Throws<ArgumentNullException>(() => SAML2Client.CreatePostRequest2(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, null, out id)).ParamName, Is.EqualTo("destination"));
                Assert.That(Assert.Throws<ArgumentNullException>(() => SAML2Client.CreatePostRequest2(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, "", out id)).ParamName, Is.EqualTo("destination"));
            }
            finally
            {
                Touryo.Infrastructure.Public.Util.GetConfigParameter.InitConfiguration(
                    new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                        .AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string>()).Build());
            }
        }
#endif

        #endregion

        #region 要求の ForceAuthn（#823）

        /// <summary>Redirect の要求を復号し、要求の要素を返す</summary>
        private static XmlElement RedirectRequestElement(string query)
        {
            XmlDocument req = new XmlDocument();
            req.LoadXml(SAML2Bindings.DecodeRedirect(query));
            return req.DocumentElement;
        }

        /// <summary>POST の要求を復号し、要求の要素を返す</summary>
        private static XmlElement PostRequestElement(string encoded)
        {
            XmlDocument req = new XmlDocument();
            req.LoadXml(SAML2Bindings.DecodePost(encoded));
            return req.DocumentElement;
        }

        /// <summary>
        /// 鍵を受ける版：forceAuthn が true なら、要求に ForceAuthn="true" を入れ、署名を確かめられる。
        /// false と、forceAuthn を受けない版は、ForceAuthn を入れない（従来どおり）。Redirect・POST の両方。
        /// </summary>
        [Test]
        [Basis("SAML Core 2.0 3.4.1（ForceAuthn：true なら、IdP は前の認証に頼らず、利用者を直接認証しなければならない。無ければ false）")]
        [Basis("#823")]
        public void ForceAuthn_KeyOverloads()
        {
            using (RSA rsa = RSA.Create(2048))
            {
                DigitalSignParam ds = new DigitalSignParam(rsa.ExportParameters(true), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                string id;
                const string sso = "https://idp.example.com/sso";

                // Redirect
                string query = SAML2Client.CreateRedirectRequest(
                    SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, "relay01", ds, out id, true);
                Assert.That(SAML2Bindings.VerifyRedirect(query, rsa), Is.True);
                XmlElement req = RedirectRequestElement(query);
                Assert.That(req.GetAttribute(SAML2Const.AttrForceAuthn), Is.EqualTo("true"));
                Assert.That(req.GetAttribute(SAML2Const.AttrDestination), Is.EqualTo(sso), "Destination も入る");
                Assert.That(req.GetAttribute("ID"), Is.EqualTo(id));

                query = SAML2Client.CreateRedirectRequest(
                    SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, "relay01", ds, out id, false);
                Assert.That(RedirectRequestElement(query).HasAttribute(SAML2Const.AttrForceAuthn), Is.False, "false は入れない");

                query = SAML2Client.CreateRedirectRequest(
                    SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, "relay01", ds, out id);
                Assert.That(RedirectRequestElement(query).HasAttribute(SAML2Const.AttrForceAuthn), Is.False, "受けない版は入れない");

                // POST
                string encoded = SAML2Client.CreatePostRequest2(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, rsa, out id, true);
                Assert.That(SAML2Bindings.VerifyPost(SAML2Bindings.DecodePost(encoded), id, rsa), Is.True);
                req = PostRequestElement(encoded);
                Assert.That(req.GetAttribute(SAML2Const.AttrForceAuthn), Is.EqualTo("true"));
                Assert.That(req.GetAttribute(SAML2Const.AttrDestination), Is.EqualTo(sso));

                encoded = SAML2Client.CreatePostRequest2(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, rsa, out id, false);
                Assert.That(PostRequestElement(encoded).HasAttribute(SAML2Const.AttrForceAuthn), Is.False, "false は入れない");

                encoded = SAML2Client.CreatePostRequest2(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, rsa, out id);
                Assert.That(PostRequestElement(encoded).HasAttribute(SAML2Const.AttrForceAuthn), Is.False, "受けない版は入れない");

                // 引数の確かめは、受けない版と同じ
                Assert.That(Assert.Throws<ArgumentNullException>(() => SAML2Client.CreateRedirectRequest(
                    SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, "", "relay01", ds, out id, true)).ParamName, Is.EqualTo("destination"));
                Assert.That(Assert.Throws<ArgumentNullException>(() => SAML2Client.CreateRedirectRequest(
                    SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, "relay01", null, out id, true)).ParamName, Is.EqualTo("digitalSign"));
                Assert.That(Assert.Throws<ArgumentNullException>(() => SAML2Client.CreatePostRequest2(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, null, rsa, out id, true)).ParamName, Is.EqualTo("destination"));
                Assert.That(Assert.Throws<ArgumentNullException>(() => SAML2Client.CreatePostRequest2(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, null, out id, true)).ParamName, Is.EqualTo("rsa"));
            }
        }

        /// <summary>SAML2Bindings.CreateRequest（forceAuthn を受ける版）：true なら ForceAuthn="true"、false なら入れない。</summary>
        [Test]
        [Basis("SAML Core 2.0 3.4.1（ForceAuthn は任意の属性で、無ければ false）")]
        [Basis("#823")]
        public void ForceAuthn_CreateRequest()
        {
            string id;
            XmlDocument req = SAML2Bindings.CreateRequest("https://sp.example.com/",
                SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified, SAML2BindingsTests.Recipient, null, out id, true);
            Assert.That(req.DocumentElement.GetAttribute(SAML2Const.AttrForceAuthn), Is.EqualTo("true"));
            Assert.That(req.DocumentElement.HasAttribute(SAML2Const.AttrDestination), Is.False, "destination が null なら入れない（従来どおり）");

            req = SAML2Bindings.CreateRequest("https://sp.example.com/",
                SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified, SAML2BindingsTests.Recipient, null, out id, false);
            Assert.That(req.DocumentElement.HasAttribute(SAML2Const.AttrForceAuthn), Is.False);
        }

#if NETCOREAPP
        /// <summary>設定の鍵を使う版：forceAuthn が true なら、要求に ForceAuthn="true" を入れ、設定の鍵で署名する（Redirect・POST）。</summary>
        [Test]
        [Basis("SAML Core 2.0 3.4.1（ForceAuthn）")]
        [Basis("設計：SAML2Client.CreateRedirectRequest・CreatePostRequest2（設定の鍵を使い、forceAuthn を受ける版）の remarks（forceAuthn のほかは、受けない版と同じ）")]
        [Basis("#823")]
        public void ForceAuthn_ConfigOverloads()
        {
            const string sso = "https://idp.example.com/sso";
            System.Collections.Generic.Dictionary<string, string> values = new System.Collections.Generic.Dictionary<string, string>
            {
                { "appSettings:SpRp_RsaPfxFilePath", TestCertificates.RsaPfx },
                { "appSettings:SpRp_RsaPfxPassword", TestCertificates.Password }
            };

            try
            {
                Touryo.Infrastructure.Public.Util.GetConfigParameter.InitConfiguration(
                    new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(values).Build());

                string id;
                RSA pub = TestCertificates.RsaPublicKey();

                string query = SAML2Client.CreateRedirectRequest(
                    SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, "relay01", out id, true);
                Assert.That(SAML2Bindings.VerifyRedirect(query, pub), Is.True);
                Assert.That(RedirectRequestElement(query).GetAttribute(SAML2Const.AttrForceAuthn), Is.EqualTo("true"));
                Assert.That(query, Does.Contain(System.Uri.EscapeDataString(SAML2Const.RSAwithSHA256)), "既定の SHA256");

                query = SAML2Client.CreateRedirectRequest(
                    SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, "relay01", out id, true, HashAlgorithmName.SHA512);
                Assert.That(SAML2Bindings.VerifyRedirect(query, pub), Is.True);
                Assert.That(query, Does.Contain(System.Uri.EscapeDataString(SAML2Const.RSAwithSHA512)), "hashAlgorithmName を渡せる");

                query = SAML2Client.CreateRedirectRequest(
                    SAML2Enum.RequestOrResponse.Request, SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, "relay01", out id, false);
                Assert.That(RedirectRequestElement(query).HasAttribute(SAML2Const.AttrForceAuthn), Is.False);

                string encoded = SAML2Client.CreatePostRequest2(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, out id, true);
                Assert.That(SAML2Bindings.VerifyPost(SAML2Bindings.DecodePost(encoded), id, pub), Is.True);
                Assert.That(PostRequestElement(encoded).GetAttribute(SAML2Const.AttrForceAuthn), Is.EqualTo("true"));

                encoded = SAML2Client.CreatePostRequest2(
                    SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified,
                    "https://sp.example.com/", SAML2BindingsTests.Recipient, sso, out id, false);
                Assert.That(PostRequestElement(encoded).HasAttribute(SAML2Const.AttrForceAuthn), Is.False);
            }
            finally
            {
                Touryo.Infrastructure.Public.Util.GetConfigParameter.InitConfiguration(
                    new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                        .AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string>()).Build());
            }
        }
#endif

        #endregion

        #region POST の署名の方式（#822）

        /// <summary>
        /// **POST の応答：rsa-sha1（ダイジェストも sha1）の署名は、既定で SignatureInvalid。sigAlgs に RSAwithSHA1 を並べれば通る**（#822）。
        /// bool 版（VerifyResponse）も、既定で断る。2026/12/16 までは、POST の署名は方式を限らずに受けていた。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.VerifyResponseWithReason の remarks（POST の XML 署名の方式も sigAlgs で限る）")]
        [Basis("#822")]
        public void VerifyResponse_Post_Sha1Signature()
        {
            XmlDocument res = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true);
            string id = SAML2Bindings.GetIdInResponse(res, SAML2Bindings.CreateNamespaceManager(res));
            string signed = SAML2BindingsTests.SignWith(res, id, TestCertificates.RsaPrivateKey(),
                System.Security.Cryptography.Xml.SignedXml.XmlDsigRSASHA1Url, System.Security.Cryptography.Xml.SignedXml.XmlDsigSHA1Url);
            string saml = SAML2Bindings.EncodeAndSignPost(signed); // 符号化だけ（鍵を渡さない）

            Assert.That(VerifyWithReason(saml).Reason, Is.EqualTo(SAML2VerifyResult.Reasons.SignatureInvalid), "既定");
            Assert.That(Verify(null, saml, TestCertificates.RsaCer).Ok, Is.False, "bool 版");

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, saml, new RSA[] { TestCertificates.RsaPublicKey() },
                SAML2BindingsTests.Issuer, "", "", null, null, new string[] { SAML2Const.RSAwithSHA1 });
            Assert.That(r.IsValid, Is.True, r.ReasonDescription);
        }

        /// <summary>
        /// **POST の要求：rsa-sha1 の署名は、既定で false。sigAlgs に RSAwithSHA1 を並べれば true**（IdP の役。#822）。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Client.VerifyRequest の sigAlgs（POST の XML 署名の SignatureMethod も限る）")]
        [Basis("#822")]
        public void VerifyRequest_Post_Sha1Signature()
        {
            string id;
            XmlDocument req = SAML2Bindings.CreateRequest(SAML2BindingsTests.Issuer,
                SAML2Enum.ProtocolBinding.HttpPost, SAML2Enum.NameIDFormat.Unspecified, SAML2BindingsTests.Recipient, out id);

            using (RSA sp = RSA.Create(2048))
            {
                string signed = SAML2BindingsTests.SignWith(req, id, sp,
                    System.Security.Cryptography.Xml.SignedXml.XmlDsigRSASHA1Url, System.Security.Cryptography.Xml.SignedXml.XmlDsigSHA1Url);
                string post = SAML2Bindings.EncodeAndSignPost(signed); // 符号化だけ（鍵を渡さない）

                string iss, id2;
                XmlDocument req2;
                Assert.That(SAML2Client.VerifyRequest(null, post, new RSA[] { sp }, out iss, out id2, out req2), Is.False, "既定");
                Assert.That(SAML2Client.VerifyRequest(null, post, new RSA[] { sp }, out iss, out id2, out req2,
                    new string[] { SAML2Const.RSAwithSHA1 }), Is.True, "RSAwithSHA1 を並べる");
            }
        }

        #endregion
    }
}
