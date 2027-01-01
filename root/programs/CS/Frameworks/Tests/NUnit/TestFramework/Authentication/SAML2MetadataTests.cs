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
//* クラス名        ：SAML2MetadataTests
//* クラス日本語名  ：SAML2Metadata・SAML2Attributes・VerifyResponseWithReason の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（#634）
//*  2026/10/22  玄人 幸道         メタデータの鍵の選び方・取り直しの失敗・属性の境界のテストを足した（カバレッジの拡充）
//*  2026/10/30  玄人 幸道         期待値の根拠（Basis）を付けた（#640）
//*  2026/11/20  玄人 幸道         GetAsync（HttpClient 引数）の、キャッシュが URL ごとに共有されることのテストを追加（#719 のレビュー）
//*  2026/12/17  玄人 幸道         メタデータの署名を確かめる ParseSigned・GetSignedAsync のテストを追加（#801）
//*  2026/12/17  玄人 幸道         validUntil・cacheDuration に従って保持し、validUntil の過ぎたメタデータを読まないことのテストを追加（#802）
//*  2027/01/01  玄人 幸道         属性の値に XML の記号を混ぜても、属性が足されないことのテストを足した（#879）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security;

namespace TestFramework.Authentication
{
    /// <summary>SAML2Metadata（相手のメタデータ）・SAML2Attributes（属性）・VerifyResponseWithReason（理由つきの検証）の単体テスト</summary>
    [TestFixture]
    public class SAML2MetadataTests
    {
        private const string MetadataUrl = "https://idp.example.com/samlmetadata";

        /// <summary>IdP の証明書（base64 の DER）</summary>
        private static string CertBase64()
        {
#if NETCOREAPP
            return Convert.ToBase64String(X509CertificateLoader.LoadCertificateFromFile(TestCertificates.RsaCer).RawData);
#else
            return Convert.ToBase64String(new X509Certificate2(TestCertificates.RsaCer).RawData);
#endif
        }

        /// <summary>IdP のメタデータ（SAML2Bindings.CreateMetadata で作る）</summary>
        private static string Metadata()
        {
            return SAML2Bindings.CreateMetadata(SAML2BindingsTests.Issuer, CertBase64(),
                new SAML2Enum.NameIDFormat[] { SAML2Enum.NameIDFormat.Unspecified },
                "https://idp.example.com/sso-redirect", "https://idp.example.com/sso-post").OuterXml;
        }

        #region SAML2Metadata

        /// <summary>Parse：entityID・SSO の口・署名用の証明書を読み、証明書から検証鍵を作れる。</summary>
        [Test]
        public void Parse()
        {
            SAML2Metadata md = SAML2Metadata.Parse(Metadata());

            Assert.That(md, Is.Not.Null);
            Assert.That(md.EntityId, Is.EqualTo(SAML2BindingsTests.Issuer));
            Assert.That(md.SsoRedirectLocation, Is.EqualTo("https://idp.example.com/sso-redirect"));
            Assert.That(md.SsoPostLocation, Is.EqualTo("https://idp.example.com/sso-post"));
            Assert.That(md.SigningCertificates, Has.Count.EqualTo(1));
            Assert.That(md.GetFirstSigningKey(), Is.Not.Null);
        }

        /// <summary>Parse：XML でない・EntityDescriptor でない・DTD を含むものは null（例外にしない）。</summary>
        [Test]
        [Basis("設計：SAML2Metadata.Parse の remarks（DTD は処理しない）・SAML2Metadata の remarks（引けなければ null を返し、例外にしない）")]
        public void Parse_Invalid()
        {
            Assert.That(SAML2Metadata.Parse(null), Is.Null);
            Assert.That(SAML2Metadata.Parse("not xml"), Is.Null);
            Assert.That(SAML2Metadata.Parse("<a/>"), Is.Null);
            Assert.That(SAML2Metadata.Parse("<!DOCTYPE x [<!ENTITY e \"v\">]><md:EntityDescriptor xmlns:md=\"urn:oasis:names:tc:SAML:2.0:metadata\" entityID=\"&e;\"/>"),
                Is.Null, "DTD は処理しない");
        }

        /// <summary>GetAsync：期待する entityID と一致すれば返し、キャッシュする。違えば null。</summary>
        [Test]
        [Basis("設計：SAML2Metadata の remarks（期待する entityID と違えば何も返さない。URL を鍵にしてキャッシュする）")]
        public void GetAsync_ChecksEntityId()
        {
            SAML2Metadata.Clear();

            try
            {
                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, Metadata())))
                {
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null);
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null);
                    Assert.That(http.Requests.Count, Is.EqualTo(1), "2 回目はキャッシュ");

                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, "https://other.example.com/").Result, Is.Null);
                }
            }
            finally
            {
                SAML2Metadata.Clear();
            }
        }

        /// <summary>要求を数え、通信の失敗を起こす HttpMessageHandler（引数の HttpClient が使われたかを見る）</summary>
        private sealed class RejectingHandler : System.Net.Http.HttpMessageHandler
        {
            /// <summary>受けた要求の数</summary>
            public int Count = 0;

            protected override System.Threading.Tasks.Task<System.Net.Http.HttpResponseMessage> SendAsync(
                System.Net.Http.HttpRequestMessage request, System.Threading.CancellationToken cancellationToken)
            {
                this.Count++;
                throw new System.Net.Http.HttpRequestException("rejected");
            }
        }

        /// <summary>
        /// GetAsync（HttpClient 引数）：キャッシュは URL ごとに共有する。共有の HttpClient で取れたメタデータを、
        /// 別の HttpClient を引数にした同じ URL の呼び出しも、取りに行かずに引ける（引数の HttpClient は使われない）。#719
        /// </summary>
        [Test]
        [Basis("設計：SAML2Metadata.GetAsync（HttpClient 引数）の remarks（キャッシュは URL ごとで、HttpClient が違っても共有する）")]
        public void GetAsync_HttpClientArgument_CacheIsSharedByUrl()
        {
            SAML2Metadata.Clear();

            try
            {
                using (StubHttp shared = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, Metadata())))
                {
                    // 共有の HttpClient（引数が null）で取る
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer, null).Result, Is.Not.Null);
                    Assert.That(shared.Requests.Count, Is.EqualTo(1));

                    // 必ず失敗する HttpClient を引数にしても、控えから引ける（取りに行かない）
                    RejectingHandler rejecting = new RejectingHandler();
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer,
                        new System.Net.Http.HttpClient(rejecting, false)).Result, Is.Not.Null);
                    Assert.That(rejecting.Count, Is.EqualTo(0), "控えから引けたので、引数の HttpClient は使われない");
                    Assert.That(shared.Requests.Count, Is.EqualTo(1));
                }
            }
            finally
            {
                SAML2Metadata.Clear();
            }
        }

        #endregion

        #region メタデータの署名（#801）

        /// <summary>署名するメタデータの根の ID</summary>
        private const string MetadataId = "_md801";

        /// <summary>メタデータの根に ID を付け、署名とダイジェストの方式・変換を指定して、enveloped で署名する</summary>
        /// <param name="xml">メタデータ</param>
        /// <param name="rsa">RSA（秘密鍵）</param>
        /// <param name="signatureMethod">SignatureMethod</param>
        /// <param name="digestMethod">DigestMethod</param>
        /// <param name="extraTransform">enveloped・Exclusive C14N に足す変換（null なら足さない）</param>
        /// <param name="preserveWhitespace">空白を保って読み、署名するか</param>
        /// <param name="standardTransforms">enveloped・Exclusive C14N の変換を付けるか（false なら付けない）</param>
        /// <returns>署名したメタデータ</returns>
        private static string SignMetadata(string xml, RSA rsa,
            string signatureMethod = SAML2Const.RSAwithSHA256,
            string digestMethod = System.Security.Cryptography.Xml.SignedXml.XmlDsigSHA256Url,
            System.Security.Cryptography.Xml.Transform extraTransform = null,
            bool preserveWhitespace = false,
            bool standardTransforms = true)
        {
            XmlDocument doc = new XmlDocument() { PreserveWhitespace = preserveWhitespace };
            doc.LoadXml(xml);
            doc.DocumentElement.SetAttribute("ID", MetadataId);

            System.Security.Cryptography.Xml.SignedXml signedXml = new System.Security.Cryptography.Xml.SignedXml(doc) { SigningKey = rsa };
            signedXml.SignedInfo.CanonicalizationMethod = System.Security.Cryptography.Xml.SignedXml.XmlDsigExcC14NTransformUrl;
            signedXml.SignedInfo.SignatureMethod = signatureMethod;
            System.Security.Cryptography.Xml.Reference reference = new System.Security.Cryptography.Xml.Reference("#" + MetadataId) { DigestMethod = digestMethod };
            if (standardTransforms)
            {
                reference.AddTransform(new System.Security.Cryptography.Xml.XmlDsigEnvelopedSignatureTransform());
                reference.AddTransform(new System.Security.Cryptography.Xml.XmlDsigExcC14NTransform());
            }
            if (extraTransform != null)
            {
                reference.AddTransform(extraTransform);
            }
            signedXml.AddReference(reference);
            signedXml.ComputeSignature();
            doc.DocumentElement.AppendChild(doc.ImportNode(signedXml.GetXml(), true));
            return doc.OuterXml;
        }

        /// <summary>ParseSigned：正しい署名なら、Parse と同じ値を読む。空白を保って署名したもの（整形したメタデータ）も読む。</summary>
        [Test]
        [Basis("SAML Metadata 2.0 4.3.3.2（Metadata consumers MUST validate signatures, when present）")]
        [Basis("SAML Metadata 2.0 3.1.1・3.1.2（enveloped の署名。Reference は署名した要素の ID を指す）")]
        [Basis("#801")]
        public void ParseSigned_Valid()
        {
            string signed = SignMetadata(Metadata(), TestCertificates.RsaPrivateKey());
            SAML2Metadata md = SAML2Metadata.ParseSigned(signed, TestCertificates.RsaPublicKey());

            Assert.That(md, Is.Not.Null);
            Assert.That(md.EntityId, Is.EqualTo(SAML2BindingsTests.Issuer));
            Assert.That(md.SsoPostLocation, Is.EqualTo("https://idp.example.com/sso-post"));
            Assert.That(md.SsoRedirectLocation, Is.EqualTo("https://idp.example.com/sso-redirect"));
            Assert.That(md.SigningCertificates, Has.Count.EqualTo(1));

            // 整形した（空白のテキストを含む）メタデータを、空白を保って署名したもの
            XmlDocument pretty = new XmlDocument();
            pretty.LoadXml(Metadata());
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            using (XmlWriter w = XmlWriter.Create(sb, new XmlWriterSettings() { Indent = true, OmitXmlDeclaration = true }))
            {
                pretty.Save(w);
            }
            string prettySigned = SignMetadata(sb.ToString(), TestCertificates.RsaPrivateKey(), preserveWhitespace: true);
            Assert.That(prettySigned, Does.Contain("\n"), "整形してある");
            Assert.That(SAML2Metadata.ParseSigned(prettySigned, TestCertificates.RsaPublicKey()), Is.Not.Null, "整形したもの");
        }

        /// <summary>
        /// 本文の再現：署名の後に SingleSignOnService の Location を書き換えたメタデータは、ParseSigned では null。
        /// 署名を確かめない Parse は、従来どおり書き換えた値のまま読む（振る舞いを変えていない）。
        /// </summary>
        [Test]
        [Basis("SAML Metadata 2.0 4.3.3.2（Metadata consumers MUST validate signatures, when present）")]
        [Basis("#801")]
        public void ParseSigned_TamperedAfterSigning()
        {
            string signed = SignMetadata(Metadata(), TestCertificates.RsaPrivateKey());
            string tampered = signed.Replace("https://idp.example.com/sso-post", "https://evil.example.com/sso-post");
            Assert.That(tampered, Is.Not.EqualTo(signed));

            Assert.That(SAML2Metadata.ParseSigned(tampered, TestCertificates.RsaPublicKey()), Is.Null);
            Assert.That(SAML2Metadata.Parse(tampered).SsoPostLocation, Is.EqualTo("https://evil.example.com/sso-post"),
                "署名を確かめない Parse は、従来どおり読む（設計：SAML2Metadata の remarks）");
        }

        /// <summary>
        /// ParseSigned：別の鍵・署名の無いもの・根に ID の無いもの・根でなく子を署名したもの・DTD を含むもの・鍵や XML が無いものは null。
        /// </summary>
        [Test]
        [Basis("SAML Metadata 2.0 3.1.2（Reference は、署名した要素の ID を指す）")]
        [Basis("設計：SAML2Metadata.ParseSigned の remarks（鍵を渡したら、署名の無いメタデータは null。根の署名だけを受ける）")]
        [Basis("#801")]
        public void ParseSigned_Rejects()
        {
            RSA key = TestCertificates.RsaPublicKey();
            string signed = SignMetadata(Metadata(), TestCertificates.RsaPrivateKey());

            using (RSA other = RSA.Create(2048))
            {
                Assert.That(SAML2Metadata.ParseSigned(signed, other), Is.Null, "別の鍵");
            }

            Assert.That(SAML2Metadata.ParseSigned(Metadata(), key), Is.Null, "署名が無い");

            XmlDocument withId = new XmlDocument();
            withId.LoadXml(Metadata());
            withId.DocumentElement.SetAttribute("ID", MetadataId);
            Assert.That(SAML2Metadata.ParseSigned(withId.OuterXml, key), Is.Null, "ID は在るが、署名が無い");

            XmlDocument noId = new XmlDocument();
            noId.LoadXml(signed);
            noId.DocumentElement.RemoveAttribute("ID");
            Assert.That(SAML2Metadata.ParseSigned(noId.OuterXml, key), Is.Null, "根に ID が無い");

            // 根ではなく、子（IDPSSODescriptor）を署名したもの
            XmlDocument child = new XmlDocument();
            child.LoadXml(Metadata());
            child.DocumentElement.SetAttribute("ID", MetadataId);
            XmlElement idpsso = (XmlElement)child.DocumentElement.FirstChild;
            idpsso.SetAttribute("ID", "_child");
            string childSigned = SAML2BindingsTests.SignWith(child, "_child", TestCertificates.RsaPrivateKey(),
                SAML2Const.RSAwithSHA256, System.Security.Cryptography.Xml.SignedXml.XmlDsigSHA256Url);
            Assert.That(SAML2Metadata.ParseSigned(childSigned, key), Is.Null, "根でなく、子を署名した");

            Assert.That(SAML2Metadata.ParseSigned("<!DOCTYPE x [<!ENTITY e \"v\">]>" + signed, key), Is.Null, "DTD");
            Assert.That(SAML2Metadata.ParseSigned(signed, null), Is.Null, "鍵が無い");
            Assert.That(SAML2Metadata.ParseSigned(null, key), Is.Null);
            Assert.That(SAML2Metadata.ParseSigned("not xml", key), Is.Null);
            Assert.That(SAML2Metadata.ParseSigned("<a ID=\"_x\"/>", key), Is.Null, "EntityDescriptor でない");
        }

        /// <summary>
        /// ParseSigned：rsa-sha1（ダイジェストも sha1）・2048 ビット未満の鍵・enveloped と Exclusive C14N 以外の変換は null。
        /// rsa-sha512（sha512）は受ける。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Metadata.ParseSigned の remarks（rsa-sha256・384・512 だけ。#822 の既定と同じ）")]
        [Basis("NIST SP 800-131A Rev. 2 3 節 Table 2（2048 ビット未満の RSA。#828）")]
        [Basis("SAML Metadata 2.0 3.1.4（enveloped・Exclusive C14N 以外の変換は、検証する側が断ってよい）")]
        [Basis("#801")]
        public void ParseSigned_MethodsKeyLengthAndTransforms()
        {
            RSA priv = TestCertificates.RsaPrivateKey();
            RSA key = TestCertificates.RsaPublicKey();

            Assert.That(SAML2Metadata.ParseSigned(SignMetadata(Metadata(), priv,
                SAML2Const.RSAwithSHA512, System.Security.Cryptography.Xml.SignedXml.XmlDsigSHA512Url), key), Is.Not.Null, "rsa-sha512");

            Assert.That(SAML2Metadata.ParseSigned(SignMetadata(Metadata(), priv,
                SAML2Const.RSAwithSHA1, System.Security.Cryptography.Xml.SignedXml.XmlDsigSHA1Url), key), Is.Null, "rsa-sha1");

            using (RSA shortKey = RSA.Create(1024))
            {
                Assert.That(SAML2Metadata.ParseSigned(SignMetadata(Metadata(), shortKey), shortKey), Is.Null, "1024 ビット");
            }

            Assert.That(SAML2Metadata.ParseSigned(SignMetadata(Metadata(), priv,
                extraTransform: new System.Security.Cryptography.Xml.XmlDsigC14NTransform()), key), Is.Null, "Inclusive C14N の変換");

            Assert.That(SAML2Metadata.ParseSigned(SignMetadata(Metadata(), priv,
                extraTransform: new System.Security.Cryptography.Xml.XmlDsigExcC14NWithCommentsTransform()), key), Is.Not.Null,
                "Exclusive C14N（コメント付き）の変換は受ける");

            Assert.That(SAML2Metadata.ParseSigned(SignMetadata(Metadata(), priv,
                standardTransforms: false, extraTransform: new System.Security.Cryptography.Xml.XmlDsigExcC14NTransform()), key), Is.Null,
                "enveloped の変換が無い（SAML Metadata 2.0 3.1.1）");
            Assert.That(SAML2Metadata.ParseSigned(SignMetadata(Metadata(), priv, standardTransforms: false), key), Is.Null, "変換が無い");
        }

        /// <summary>
        /// ParseSigned：署名から SingleSignOnService を外す XPath の変換は、署名が正しくても断る（外した要素を書き換えても、署名は崩れない）。
        /// </summary>
        [Test]
        [Basis("SAML Metadata 2.0 3.1.4（ほかの変換を断らないなら、署名から中身が外れていないことを確かめる必要がある）")]
        [Basis("#801")]
        public void ParseSigned_XPathTransformExcludingContent()
        {
            XmlDocument xpathDoc = new XmlDocument();
            xpathDoc.LoadXml("<XPath xmlns=\"http://www.w3.org/2000/09/xmldsig#\" xmlns:md=\"urn:oasis:names:tc:SAML:2.0:metadata\">"
                + "not(ancestor-or-self::md:SingleSignOnService)</XPath>");
            System.Security.Cryptography.Xml.XmlDsigXPathTransform xpath = new System.Security.Cryptography.Xml.XmlDsigXPathTransform();
            xpath.LoadInnerXml(xpathDoc.ChildNodes);

            string signed = SignMetadata(Metadata(), TestCertificates.RsaPrivateKey(), extraTransform: xpath);
            string tampered = signed.Replace("https://idp.example.com/sso-post", "https://evil.example.com/sso-post");

            Assert.That(SAML2Metadata.ParseSigned(signed, TestCertificates.RsaPublicKey()), Is.Null, "XPath の変換");
            Assert.That(SAML2Metadata.ParseSigned(tampered, TestCertificates.RsaPublicKey()), Is.Null, "外した要素を書き換えたもの");
        }

        /// <summary>
        /// ParseSigned：接頭辞の付いた署名（&lt;dsig:Signature&gt;）も受ける。署名の後に、別の署名を足したものは断る。
        /// </summary>
        [Test]
        [Basis("XML Signature 1.0 4.1（Signature は名前空間で決まる。接頭辞は問わない。#739）")]
        [Basis("SAML Metadata 2.0 4.3.3.2")]
        [Basis("#801")]
        public void ParseSigned_PrefixedAndAppendedSignature()
        {
            string signed = SignMetadata(Metadata(), TestCertificates.RsaPrivateKey());

            // Signature の要素だけを、接頭辞の付いた名前に替える（中の SignedInfo は既定の名前空間のまま。署名の値は変わらない）
            XmlDocument prefixed = new XmlDocument();
            prefixed.LoadXml(signed);
            XmlElement sig = prefixed.DocumentElement["Signature", "http://www.w3.org/2000/09/xmldsig#"];
            XmlElement renamed = prefixed.CreateElement("dsig", "Signature", "http://www.w3.org/2000/09/xmldsig#");
            renamed.SetAttribute("xmlns", "http://www.w3.org/2000/09/xmldsig#");
            while (sig.HasChildNodes)
            {
                renamed.AppendChild(sig.FirstChild);
            }
            prefixed.DocumentElement.ReplaceChild(renamed, sig);
            Assert.That(prefixed.OuterXml, Does.Contain("<dsig:Signature"));
            Assert.That(SAML2Metadata.ParseSigned(prefixed.OuterXml, TestCertificates.RsaPublicKey()), Is.Not.Null, "接頭辞の付いた署名");

            // 署名の後に、別の署名を足したもの（足した署名は、ダイジェストの対象に入る）
            XmlDocument appended = new XmlDocument();
            appended.LoadXml(signed);
            XmlNode extra = appended.DocumentElement["Signature", "http://www.w3.org/2000/09/xmldsig#"].CloneNode(true);
            appended.DocumentElement.AppendChild(extra);
            Assert.That(SAML2Metadata.ParseSigned(appended.OuterXml, TestCertificates.RsaPublicKey()), Is.Null, "署名を足した");
        }

        /// <summary>
        /// GetSignedAsync：署名を確かめて返し、URL と鍵の組でキャッシュする。
        /// 署名を確かめない GetAsync のキャッシュとは分ける（確かめずに取ったもの・別の鍵で確かめたものを返さない）。
        /// 鍵が無ければ、取りに行かずに null。
        /// </summary>
        [Test]
        [Basis("SAML Metadata 2.0 4.3.3.2（Metadata consumers MUST validate signatures, when present）")]
        [Basis("設計：SAML2Metadata.GetSignedAsync の remarks（キャッシュは URL と鍵の組ごと。GetAsync とは分ける）")]
        [Basis("#801")]
        public void GetSignedAsync_VerifiesAndSeparatesCache()
        {
            SAML2Metadata.Clear();
            string signed = SignMetadata(Metadata(), TestCertificates.RsaPrivateKey());
            string tampered = signed.Replace("https://idp.example.com/sso-post", "https://evil.example.com/sso-post");

            try
            {
                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, tampered)))
                {
                    // 署名を確かめない版が、書き換えたものを取ってキャッシュしても……
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null);
                    Assert.That(http.Requests.Count, Is.EqualTo(1));

                    // ……署名を確かめる版は、そのキャッシュを使わずに取り、署名で断る
                    Assert.That(SAML2Metadata.GetSignedAsync(MetadataUrl, SAML2BindingsTests.Issuer, TestCertificates.RsaPublicKey()).Result, Is.Null);
                    Assert.That(http.Requests.Count, Is.EqualTo(2), "キャッシュを分けている");

                    Assert.That(SAML2Metadata.GetSignedAsync(MetadataUrl, SAML2BindingsTests.Issuer, null).Result, Is.Null, "鍵が無い");
                    Assert.That(http.Requests.Count, Is.EqualTo(2), "鍵が無ければ取りに行かない");
                }

                SAML2Metadata.Clear();

                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, signed)))
                {
                    SAML2Metadata md = SAML2Metadata.GetSignedAsync(MetadataUrl, SAML2BindingsTests.Issuer, TestCertificates.RsaPublicKey()).Result;
                    Assert.That(md, Is.Not.Null);
                    Assert.That(md.SsoPostLocation, Is.EqualTo("https://idp.example.com/sso-post"));
                    Assert.That(SAML2Metadata.GetSignedAsync(MetadataUrl, SAML2BindingsTests.Issuer, TestCertificates.RsaPublicKey()).Result, Is.Not.Null);
                    Assert.That(http.Requests.Count, Is.EqualTo(1), "同じ URL・同じ鍵はキャッシュ");

                    using (RSA other = RSA.Create(2048))
                    {
                        Assert.That(SAML2Metadata.GetSignedAsync(MetadataUrl, SAML2BindingsTests.Issuer, other).Result, Is.Null,
                            "別の鍵では、確かめたキャッシュを使わず、取り直して断る");
                        Assert.That(http.Requests.Count, Is.EqualTo(2));
                    }

                    Assert.That(SAML2Metadata.GetSignedAsync(MetadataUrl, "https://other.example.com/", TestCertificates.RsaPublicKey()).Result, Is.Null,
                        "entityID が違う");
                }
            }
            finally
            {
                SAML2Metadata.Clear();
            }
        }

        /// <summary>GetSignedAsync（HttpClient を受ける版）：渡した HttpClient で取る。</summary>
        [Test]
        [Basis("設計：SAML2Metadata.GetSignedAsync の remarks（HttpClient を受ける版の動作は、受けない版と同じ）")]
        [Basis("#801")]
        public void GetSignedAsync_HttpClientArgument()
        {
            SAML2Metadata.Clear();
            string signed = SignMetadata(Metadata(), TestCertificates.RsaPrivateKey());

            try
            {
                using (StubHttp mine = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, signed)))
                using (StubHttp shared = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.NotFound, "")))
                using (System.Net.Http.HttpClient client = new System.Net.Http.HttpClient(mine, false))
                {
                    Assert.That(SAML2Metadata.GetSignedAsync(MetadataUrl, SAML2BindingsTests.Issuer, TestCertificates.RsaPublicKey(), client).Result,
                        Is.Not.Null);
                    Assert.That(mine.Requests.Count, Is.EqualTo(1));
                    Assert.That(shared.Requests.Count, Is.EqualTo(0));
                }
            }
            finally
            {
                SAML2Metadata.Clear();
            }
        }

        #endregion

        #region 保持の期間（validUntil・cacheDuration。#802）

        /// <summary>メタデータの根（と IDPSSODescriptor）の validUntil・cacheDuration を置き換える</summary>
        /// <param name="rootValidUntil">根の validUntil（null なら付けない）</param>
        /// <param name="rootCacheDuration">根の cacheDuration（null なら外す）</param>
        /// <param name="idpValidUntil">IDPSSODescriptor の validUntil（null なら付けない）</param>
        /// <param name="idpCacheDuration">IDPSSODescriptor の cacheDuration（null なら付けない）</param>
        /// <returns>メタデータ</returns>
        private static string MetadataWithPolicy(string rootValidUntil, string rootCacheDuration,
            string idpValidUntil = null, string idpCacheDuration = null)
        {
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(Metadata());
            XmlElement root = doc.DocumentElement;
            XmlElement idp = (XmlElement)root.FirstChild;
            Assert.That(idp.LocalName, Is.EqualTo("IDPSSODescriptor"));

            root.RemoveAttribute("cacheDuration");
            if (rootValidUntil != null) root.SetAttribute("validUntil", rootValidUntil);
            if (rootCacheDuration != null) root.SetAttribute("cacheDuration", rootCacheDuration);
            if (idpValidUntil != null) idp.SetAttribute("validUntil", idpValidUntil);
            if (idpCacheDuration != null) idp.SetAttribute("cacheDuration", idpCacheDuration);
            return doc.OuterXml;
        }

        /// <summary>UTC の時刻を xs:dateTime（Z 付き）にする</summary>
        private static string Xsd(DateTime utc)
        {
            return XmlConvert.ToString(utc, XmlDateTimeSerializationMode.Utc);
        }

        /// <summary>
        /// Parse：根と IDPSSODescriptor の validUntil・cacheDuration を読み、早い方・短い方を採る。
        /// 時差の付いた値は UTC に直し、時差の無い値は UTC として読む。どちらも無ければ null。
        /// </summary>
        [Test]
        [Basis("SAML Metadata 2.0 2.3.2・2.4.1（validUntil・cacheDuration は、その要素と中の要素に掛かる）")]
        [Basis("SAML Metadata 2.0 4.3.1（Document caching MUST NOT exceed the validUntil or cacheDuration attribute of the subject element(s)）")]
        [Basis("#802")]
        public void Parse_ReadsCachePolicy()
        {
            SAML2Metadata md = SAML2Metadata.Parse(Metadata());
            Assert.That(md.CacheDuration, Is.EqualTo(TimeSpan.FromHours(1)), "CreateMetadata の既定（PT1H。#793）");
            Assert.That(md.ValidUntil, Is.Null);

            DateTime later = DateTime.UtcNow.AddDays(10);
            DateTime sooner = DateTime.UtcNow.AddDays(2);

            md = SAML2Metadata.Parse(MetadataWithPolicy(Xsd(later), "PT2H", Xsd(sooner), "PT30M"));
            Assert.That(md.ValidUntil.Value.Kind, Is.EqualTo(DateTimeKind.Utc));
            Assert.That((md.ValidUntil.Value - sooner).Duration(), Is.LessThan(TimeSpan.FromSeconds(1)), "早い方（IDPSSODescriptor）");
            Assert.That(md.CacheDuration, Is.EqualTo(TimeSpan.FromMinutes(30)), "短い方（IDPSSODescriptor）");

            md = SAML2Metadata.Parse(MetadataWithPolicy(Xsd(sooner), "PT10M", Xsd(later), "PT2H"));
            Assert.That((md.ValidUntil.Value - sooner).Duration(), Is.LessThan(TimeSpan.FromSeconds(1)), "早い方（根）");
            Assert.That(md.CacheDuration, Is.EqualTo(TimeSpan.FromMinutes(10)), "短い方（根）");

            md = SAML2Metadata.Parse(MetadataWithPolicy("2999-01-01T09:00:00+09:00", null));
            Assert.That(md.ValidUntil, Is.EqualTo(new DateTime(2999, 1, 1, 0, 0, 0, DateTimeKind.Utc)), "時差は UTC に直す");
            Assert.That(md.CacheDuration, Is.Null);

            md = SAML2Metadata.Parse(MetadataWithPolicy("2999-01-01T00:00:00", null));
            Assert.That(md.ValidUntil, Is.EqualTo(new DateTime(2999, 1, 1, 0, 0, 0, DateTimeKind.Utc)), "時差の無い値は UTC");

            md = SAML2Metadata.Parse(MetadataWithPolicy(null, null));
            Assert.That(md, Is.Not.Null, "どちらも無いもの（2.3.2 に合わない）も、従来どおり読む");
            Assert.That(md.ValidUntil, Is.Null);
            Assert.That(md.CacheDuration, Is.Null);
        }

        /// <summary>
        /// Parse・ParseSigned：validUntil の過ぎたメタデータ（根でも IDPSSODescriptor でも）と、値が読めないものは null。
        /// </summary>
        [Test]
        [Basis("SAML Metadata 2.0 2.3.2（validUntil は、その要素と中の要素の期限）")]
        [Basis("SAML Metadata 2.0 4.3.1（期限の来たものは使わず、取り直す）")]
        [Basis("#802")]
        public void Parse_ExpiredOrInvalidPolicy_Null()
        {
            string past = Xsd(DateTime.UtcNow.AddSeconds(-1));
            string future = Xsd(DateTime.UtcNow.AddDays(1));

            Assert.That(SAML2Metadata.Parse(MetadataWithPolicy(past, "PT1H")), Is.Null, "根の validUntil が過ぎた");
            Assert.That(SAML2Metadata.Parse(MetadataWithPolicy(future, "PT1H", past)), Is.Null, "IDPSSODescriptor の validUntil が過ぎた");
            Assert.That(SAML2Metadata.Parse(MetadataWithPolicy(future, "PT1H")), Is.Not.Null);

            // 署名が正しくても、期限の過ぎたものは読まない
            Assert.That(SAML2Metadata.ParseSigned(SignMetadata(MetadataWithPolicy(past, "PT1H"), TestCertificates.RsaPrivateKey()),
                TestCertificates.RsaPublicKey()), Is.Null, "ParseSigned");
            Assert.That(SAML2Metadata.ParseSigned(SignMetadata(MetadataWithPolicy(future, "PT1H"), TestCertificates.RsaPrivateKey()),
                TestCertificates.RsaPublicKey()), Is.Not.Null, "ParseSigned（期限の内）");

            Assert.That(SAML2Metadata.Parse(MetadataWithPolicy("tomorrow", "PT1H")), Is.Null, "validUntil が xs:dateTime でない");
            Assert.That(SAML2Metadata.Parse(MetadataWithPolicy("", "PT1H")), Is.Null, "validUntil が空");
            Assert.That(SAML2Metadata.Parse(MetadataWithPolicy(null, "1 hour")), Is.Null, "cacheDuration が xs:duration でない");
            Assert.That(SAML2Metadata.Parse(MetadataWithPolicy(null, "")), Is.Null, "cacheDuration が空");
            Assert.That(SAML2Metadata.Parse(MetadataWithPolicy(null, "-PT1H")), Is.Null, "cacheDuration が負");
            Assert.That(SAML2Metadata.Parse(MetadataWithPolicy(null, "PT1H", null, "abc")), Is.Null, "IDPSSODescriptor の cacheDuration が読めない");
            Assert.That(SAML2Metadata.Parse(MetadataWithPolicy(null, "P10000Y")), Is.Not.Null, "長い cacheDuration は読む");
        }

        /// <summary>
        /// GetAsync：CacheLifetime の内でも、cacheDuration（取得した時刻から）が過ぎたら取り直す。
        /// 取り直しに失敗したら、cacheDuration が過ぎたものは使わない（null）。
        /// </summary>
        [Test]
        [Basis("SAML Metadata 2.0 4.3.1（caching MUST NOT exceed the cacheDuration。consumers MUST retain the date and time when the document was retrieved）")]
        [Basis("#802")]
        public void GetAsync_RespectsCacheDuration()
        {
            TimeSpan lifetime = SAML2Metadata.CacheLifetime;
            SAML2Metadata.Clear();

            try
            {
                SAML2Metadata.CacheLifetime = TimeSpan.FromHours(1);

                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, MetadataWithPolicy(null, "PT0S"))))
                {
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null);
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null);
                    Assert.That(http.Requests.Count, Is.EqualTo(2), "cacheDuration が 0 なので、毎回取り直す");
                }

                SAML2Metadata.Clear();

                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, MetadataWithPolicy(null, "PT2S"))))
                {
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null);
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null);
                    Assert.That(http.Requests.Count, Is.EqualTo(1), "cacheDuration の内はキャッシュ");
                }

                System.Threading.Thread.Sleep(2500);

                using (StubHttp http = new StubHttp((req, body) => { throw new System.Net.Http.HttpRequestException("down"); }))
                {
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Null,
                        "cacheDuration が過ぎ、取り直せなければ使わない");
                    Assert.That(http.Requests.Count, Is.EqualTo(1));
                }
            }
            finally
            {
                SAML2Metadata.CacheLifetime = lifetime;
                SAML2Metadata.Clear();
            }
        }

        /// <summary>
        /// GetAsync：validUntil が過ぎたら取り直し、取り直せなければ使わない（null）。
        /// cacheDuration も validUntil も無いメタデータは、取り直しに失敗しても使い続ける（従来どおり）。
        /// </summary>
        [Test]
        [Basis("SAML Metadata 2.0 4.3.1（caching MUST NOT exceed the validUntil。期限の来たものは取り直す）")]
        [Basis("設計：SAML2Metadata.CacheLifetime の remarks（どちらも無ければ、期限なく使い続ける。#802）")]
        [Basis("#802")]
        public void GetAsync_RespectsValidUntil_AndKeepsWithoutPolicy()
        {
            TimeSpan lifetime = SAML2Metadata.CacheLifetime;
            SAML2Metadata.Clear();

            try
            {
                SAML2Metadata.CacheLifetime = TimeSpan.FromHours(1);
                string soon = Xsd(DateTime.UtcNow.AddSeconds(3));

                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, MetadataWithPolicy(soon, "PT1H"))))
                {
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null);
                }

                System.Threading.Thread.Sleep(3500);

                using (StubHttp http = new StubHttp((req, body) => { throw new System.Net.Http.HttpRequestException("down"); }))
                {
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Null,
                        "validUntil が過ぎ、取り直せなければ使わない");
                    Assert.That(http.Requests.Count, Is.EqualTo(1), "validUntil が過ぎたので、取り直しに行った");
                }

                SAML2Metadata.Clear();

                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, MetadataWithPolicy(null, null))))
                {
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null);
                }

                SAML2Metadata.CacheLifetime = TimeSpan.Zero;
                System.Threading.Thread.Sleep(20);

                using (StubHttp http = new StubHttp((req, body) => { throw new System.Net.Http.HttpRequestException("down"); }))
                {
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null,
                        "どちらも無いメタデータは、取り直しに失敗しても使い続ける（従来どおり）");
                    Assert.That(http.Requests.Count, Is.EqualTo(1));
                }
            }
            finally
            {
                SAML2Metadata.CacheLifetime = lifetime;
                SAML2Metadata.Clear();
            }
        }

        /// <summary>
        /// GetAsync：取り直すのは、CacheLifetime と cacheDuration の短い方（どちらが短くても）。
        /// IDPSSODescriptor の cacheDuration も効く。期限の過ぎたキャッシュは、取り直しに成功すれば新しいものに置き換わる。
        /// </summary>
        [Test]
        [Basis("SAML Metadata 2.0 4.3.1（caching MUST NOT exceed the validUntil or cacheDuration attribute of the subject element(s)）")]
        [Basis("設計：SAML2Metadata.CacheLifetime の remarks（これと cacheDuration・validUntil の最も早いものに取り直す。#802）")]
        [Basis("#802")]
        public void GetAsync_ShorterOfLifetimeAndDuration_IdpElement_Replaced()
        {
            TimeSpan lifetime = SAML2Metadata.CacheLifetime;
            SAML2Metadata.Clear();

            try
            {
                // CacheLifetime の方が短い（cacheDuration は 1 時間）
                SAML2Metadata.CacheLifetime = TimeSpan.Zero;

                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, MetadataWithPolicy(null, "PT1H"))))
                {
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null);
                    System.Threading.Thread.Sleep(20);
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null);
                    Assert.That(http.Requests.Count, Is.EqualTo(2), "CacheLifetime が過ぎたので取り直す");
                }

                SAML2Metadata.Clear();
                SAML2Metadata.CacheLifetime = TimeSpan.FromHours(1);

                // IDPSSODescriptor の cacheDuration が短い（根は 1 時間）
                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, MetadataWithPolicy(null, "PT1H", null, "PT0S"))))
                {
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null);
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null);
                    Assert.That(http.Requests.Count, Is.EqualTo(2), "IDPSSODescriptor の cacheDuration が 0 なので、毎回取り直す");
                }

                // 期限の過ぎたキャッシュ（cacheDuration 0）は、取り直したものに置き換わる
                string replaced = MetadataWithPolicy(null, "PT1H").Replace("https://idp.example.com/sso-post", "https://idp.example.com/sso-post2");

                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, replaced)))
                {
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result.SsoPostLocation,
                        Is.EqualTo("https://idp.example.com/sso-post2"));
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result.SsoPostLocation,
                        Is.EqualTo("https://idp.example.com/sso-post2"));
                    Assert.That(http.Requests.Count, Is.EqualTo(1), "置き換わったもの（cacheDuration 1 時間）はキャッシュから引く");
                }
            }
            finally
            {
                SAML2Metadata.CacheLifetime = lifetime;
                SAML2Metadata.Clear();
            }
        }

        /// <summary>GetSignedAsync（署名を確かめる口）も、cacheDuration に従って取り直し、取り直せなければ過ぎたものを使わない。</summary>
        [Test]
        [Basis("SAML Metadata 2.0 4.3.1")]
        [Basis("#802")]
        public void GetSignedAsync_RespectsCacheDuration()
        {
            TimeSpan lifetime = SAML2Metadata.CacheLifetime;
            SAML2Metadata.Clear();
            string signed = SignMetadata(MetadataWithPolicy(null, "PT2S"), TestCertificates.RsaPrivateKey());

            try
            {
                SAML2Metadata.CacheLifetime = TimeSpan.FromHours(1);

                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, signed)))
                {
                    Assert.That(SAML2Metadata.GetSignedAsync(MetadataUrl, SAML2BindingsTests.Issuer, TestCertificates.RsaPublicKey()).Result, Is.Not.Null);
                    Assert.That(SAML2Metadata.GetSignedAsync(MetadataUrl, SAML2BindingsTests.Issuer, TestCertificates.RsaPublicKey()).Result, Is.Not.Null);
                    Assert.That(http.Requests.Count, Is.EqualTo(1), "cacheDuration の内はキャッシュ");
                }

                System.Threading.Thread.Sleep(2500);

                using (StubHttp http = new StubHttp((req, body) => { throw new System.Net.Http.HttpRequestException("down"); }))
                {
                    Assert.That(SAML2Metadata.GetSignedAsync(MetadataUrl, SAML2BindingsTests.Issuer, TestCertificates.RsaPublicKey()).Result, Is.Null,
                        "cacheDuration が過ぎ、取り直せなければ使わない");
                    Assert.That(http.Requests.Count, Is.EqualTo(1));
                }
            }
            finally
            {
                SAML2Metadata.CacheLifetime = lifetime;
                SAML2Metadata.Clear();
            }
        }

        /// <summary>
        /// Parse：年・月を含む cacheDuration は、月を 28 日、年を 365 日として数える（暦の長さを超えない）。
        /// </summary>
        [Test]
        [Basis("SAML Metadata 2.0 4.3.1（caching MUST NOT exceed the cacheDuration。暦の最も短い 1 か月・1 年を超えない）")]
        [Basis("設計：SAML2Metadata.CacheDuration の remarks（月は 28 日、年は 365 日）")]
        [Basis("#802")]
        public void Parse_CacheDurationWithYearsAndMonths()
        {
            Assert.That(SAML2Metadata.Parse(MetadataWithPolicy(null, "P1M")).CacheDuration, Is.EqualTo(TimeSpan.FromDays(28)));
            Assert.That(SAML2Metadata.Parse(MetadataWithPolicy(null, "P1Y")).CacheDuration, Is.EqualTo(TimeSpan.FromDays(365)));
            Assert.That(SAML2Metadata.Parse(MetadataWithPolicy(null, "P1Y2M3DT4H")).CacheDuration,
                Is.EqualTo(TimeSpan.FromDays(365 + 56 + 3) + TimeSpan.FromHours(4)));
            Assert.That(SAML2Metadata.Parse(MetadataWithPolicy(null, "PT5M")).CacheDuration, Is.EqualTo(TimeSpan.FromMinutes(5)), "時刻の M（分）は月でない");
        }

        #endregion

        #region SAML2Attributes

        /// <summary>属性を足した応答から、メアド・利用者名・email_verified を読み戻せる（値は DOM で入る）。</summary>
        [Test]
        [Basis("設計：SAML2Attributes の remarks（Name・FriendlyName の対応表）と AppendStatement の remarks（値は DOM で入れる）")]
        public void Attributes_RoundTrip()
        {
            XmlDocument res = CreateResponseWithAttributes("a&b@example.com", "user<01>", true);
            Dictionary<string, string> attrs = SAML2Attributes.Read(res, SAML2Bindings.CreateNamespaceManager(res));

            Assert.That(SAML2Attributes.GetEmail(attrs), Is.EqualTo("a&b@example.com"));
            Assert.That(SAML2Attributes.GetUserName(attrs), Is.EqualTo("user<01>"));
            Assert.That(SAML2Attributes.GetEmailVerified(attrs), Is.EqualTo("true"));
            Assert.That(attrs["mail"], Is.EqualTo("a&b@example.com"), "FriendlyName でも引ける");
        }

        /// <summary>別名でも読める。出す属性が無ければ AttributeStatement を足さない。</summary>
        [Test]
        [Basis("SAML 2.0 Core 2.7.3（AttributeStatement は Attribute を 1 つ以上持つ）")]
        [Basis("設計：SAML2Attributes の remarks（読む側は別名も見る）")]
        public void Attributes_AliasesAndEmpty()
        {
            Assert.That(SAML2Attributes.GetEmail(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                { { "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress", "x@example.com" } }), Is.EqualTo("x@example.com"));
            Assert.That(SAML2Attributes.GetUserName(null), Is.Empty);

            XmlDocument assertion = CreateAssertion();
            Assert.That(SAML2Attributes.AppendStatement(assertion, "", "", false), Is.False);
            Assert.That(assertion.GetElementsByTagName("AttributeStatement", SAML2Const.UrnAssertion).Count, Is.EqualTo(0));
            Assert.Throws<ArgumentNullException>(() => SAML2Attributes.AppendStatement(null, "a", "b", true));
        }

        /// <summary>
        /// **属性の値に XML の記号を混ぜても、新しい属性は足されない**（samlify の GHSA-34r5-q4jw-r36m：雛形の置換で、属性の値の中に
        /// &lt;saml:Attribute&gt; を挿し込み、IdP に署名させて、権限の属性を足す）。値は DOM の文字として入り、読み戻すと全体が 1 つの値になる。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Attributes の AppendStatement の remarks（値は DOM で入れる）")]
        [Basis("#879（GHSA-34r5-q4jw-r36m：属性の値への XML の挿し込みで、署名した Assertion に属性を足す）")]
        public void Attributes_XmlInjection_NotParsed()
        {
            string injected = "user01</saml:AttributeValue></saml:Attribute>"
                + "<saml:Attribute Name=\"role\"><saml:AttributeValue>admin</saml:AttributeValue></saml:Attribute>"
                + "<saml:Attribute Name=\"x\"><saml:AttributeValue>y";

            XmlDocument baseline = CreateResponseWithAttributes("a@example.com", "user01", true);
            XmlDocument res = CreateResponseWithAttributes("a@example.com", injected, true);

            Assert.That(res.GetElementsByTagName("Attribute", SAML2Const.UrnAssertion).Count,
                Is.EqualTo(baseline.GetElementsByTagName("Attribute", SAML2Const.UrnAssertion).Count), "属性の数は変わらない");

            Dictionary<string, string> attrs = SAML2Attributes.Read(res, SAML2Bindings.CreateNamespaceManager(res));
            Assert.That(attrs.ContainsKey("role"), Is.False);
            Assert.That(SAML2Attributes.GetUserName(attrs), Is.EqualTo(injected), "値の全体が 1 つの値");
        }

        #endregion

        #region VerifyResponseWithReason

        /// <summary>POST：すべて照合でき、属性も読める。鍵が複数なら、通るまで試す。</summary>
        [Test]
        [Basis("SAML 2.0 Profiles 4.1.4.3（Recipient は ACS URL と、InResponseTo は要求の ID と一致する）")]
        [Basis("設計：SAML2Client.VerifyResponseWithReason の remarks（鍵が複数なら、署名が通るまで順に試す）")]
        public void VerifyResponseWithReason_Valid()
        {
            string saml = SignPost(CreateResponseWithAttributes("u@example.com", "user01", false));

            using (RSA other = RSA.Create(2048))
            {
                SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, saml,
                    new RSA[] { other, TestCertificates.RsaPublicKey() },
                    SAML2BindingsTests.Issuer, SAML2BindingsTests.Recipient, SAML2BindingsTests.InResponseTo, "rs", "rs");

                Assert.That(r.IsValid, Is.True, r.ReasonDescription);
                Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.Valid));
                Assert.That(r.VerifiedKeyIndex, Is.EqualTo(1));
                Assert.That(r.NameId, Is.EqualTo(SAML2BindingsTests.NameID));
                Assert.That(r.AudienceMatched, Is.True);
                Assert.That(r.RecipientMatched, Is.True);
                Assert.That(r.InResponseToMatched, Is.True);
                Assert.That(r.RelayStateMatched, Is.True);
                Assert.That(SAML2Attributes.GetEmail(r.Attributes), Is.EqualTo("u@example.com"));
            }
        }

        /// <summary>Redirect でも検証できる。</summary>
        [Test]
        public void VerifyResponseWithReason_Redirect()
        {
            string saml = SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true).OuterXml;
            DigitalSignParam ds = new DigitalSignParam(
                TestCertificates.RsaPrivateKey().ExportParameters(true), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            string query = SAML2Bindings.EncodeAndSignRedirect(SAML2Enum.RequestOrResponse.Response, saml, "", ds);

            SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(query, null,
                new RSA[] { TestCertificates.RsaPublicKey() }, SAML2BindingsTests.Issuer, "", "", null, null);

            Assert.That(r.IsValid, Is.True, r.ReasonDescription);
            Assert.That(r.IsRedirect, Is.True);
            Assert.That(r.SigAlg, Is.EqualTo(SAML2Const.RSAwithSHA256));
            Assert.That(r.AudienceMatched, Is.Null, "期待値が無ければ照合しない");
        }

        /// <summary>落ちた理由を区別して返す。</summary>
        [Test]
        [Basis("設計：SAML2Client.VerifyResponseWithReason の remarks（確かめた項目ごとの結果と、判定の理由を返す。#634 の C-3）")]
        [Basis("設計：SAML2Attributes.Read の remarks（署名を検証した応答から読む）")]
        public void VerifyResponseWithReason_Reasons()
        {
            RSA idp = TestCertificates.RsaPublicKey();
            string ok = SignPost(SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Success, true));
            Func<string, string, string, string, string, SAML2VerifyResult.Reasons> reason =
                (saml, iss, acs, irt, rs) => SAML2Client.VerifyResponseWithReason(
                    null, saml, new RSA[] { idp }, iss, acs, irt, "rs", rs).Reason;

            Assert.That(reason(null, SAML2BindingsTests.Issuer, "", "", null), Is.EqualTo(SAML2VerifyResult.Reasons.NoResponse));
            Assert.That(SAML2Client.VerifyResponseWithReason(null, ok, new RSA[0], SAML2BindingsTests.Issuer, "", "", null, null).Reason,
                Is.EqualTo(SAML2VerifyResult.Reasons.NoKey));
            Assert.That(reason("!!!", SAML2BindingsTests.Issuer, "", "", null), Is.EqualTo(SAML2VerifyResult.Reasons.Unreadable));
            Assert.That(reason(SignPost(SAML2BindingsTests.CreateResponse(SAML2Enum.StatusCode.Requester, false)), SAML2BindingsTests.Issuer, "", "", null),
                Is.EqualTo(SAML2VerifyResult.Reasons.ErrorStatus));
            Assert.That(reason(ok, "https://other.example.com/", "", "", null), Is.EqualTo(SAML2VerifyResult.Reasons.IssuerMismatch));
            Assert.That(reason(ok, SAML2BindingsTests.Issuer, "https://other/acs", "", null), Is.EqualTo(SAML2VerifyResult.Reasons.AudienceMismatch));
            Assert.That(reason(ok, SAML2BindingsTests.Issuer, "", "other", null), Is.EqualTo(SAML2VerifyResult.Reasons.InResponseToMismatch));
            Assert.That(reason(ok, SAML2BindingsTests.Issuer, "", "", "other"), Is.EqualTo(SAML2VerifyResult.Reasons.RelayStateMismatch));

            using (RSA other = RSA.Create(2048))
            {
                SAML2VerifyResult r = SAML2Client.VerifyResponseWithReason(null, ok, new RSA[] { other },
                    SAML2BindingsTests.Issuer, "", "", null, null);
                Assert.That(r.Reason, Is.EqualTo(SAML2VerifyResult.Reasons.SignatureInvalid));
                Assert.That(r.IsValid, Is.False);
                Assert.That(r.StatusCode, Is.EqualTo(SAML2Enum.StatusCode.Success), "切り分けのために返る");
                Assert.That(r.Attributes, Is.Empty, "署名を確かめていない応答から属性を読まない");
            }
        }

        #endregion

        #region SAML2Metadata（境界）

        /// <summary>
        /// Parse：暗号化用（use="encryption"）の鍵と、証明書の無い KeyDescriptor は飛ばす。use の無いものは署名用とみなす。
        /// 証明書の改行・空白は落とす。SSO の口が無ければ空文字。
        /// GetSigningKeys：読めない証明書は飛ばす（例外にしない）。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Metadata 2.4.1.1（use は signing か encryption。Errata E62：use が無ければ、両方に使える）")]
        [Basis("設計：SAML2Metadata.SigningCertificates の remarks（use=\"signing\" と use の無い KeyDescriptor を採る）")]
        public void Parse_KeySelection()
        {
            string cert = CertBase64();
            string xml =
                "<md:EntityDescriptor xmlns:md=\"" + SAML2Const.UrnMetadata + "\" xmlns:ds=\"" + SAML2Const.UrnDSig + "\""
                + " entityID=\"https://idp.example.com/\">"
                + "<md:IDPSSODescriptor>"
                + KeyDescriptor("encryption", cert)
                + KeyDescriptor("signing", "")
                + KeyDescriptor("signing", "!!not base64!!")
                + KeyDescriptor(null, "\r\n  " + cert.Substring(0, 10) + "\n" + cert.Substring(10) + "\t ")
                + "</md:IDPSSODescriptor></md:EntityDescriptor>";

            SAML2Metadata md = SAML2Metadata.Parse(xml);

            Assert.That(md.EntityId, Is.EqualTo("https://idp.example.com/"));
            Assert.That(md.SsoRedirectLocation, Is.Empty);
            Assert.That(md.SsoPostLocation, Is.Empty);
            Assert.That(md.SigningCertificates, Is.EqualTo(new string[] { "!!notbase64!!", cert }), "暗号化用・空は飛ばし、空白は落とす");
            Assert.That(md.GetSigningKeys().Count, Is.EqualTo(1), "読めない証明書は飛ばす");
            Assert.That(md.GetFirstSigningKey(), Is.Not.Null);

            // entityID が無ければ null
            Assert.That(SAML2Metadata.Parse("<md:EntityDescriptor xmlns:md=\"" + SAML2Const.UrnMetadata + "\"/>"), Is.Null);

            // 鍵が 1 本も無ければ、GetFirstSigningKey は null
            SAML2Metadata noKey = SAML2Metadata.Parse(
                "<md:EntityDescriptor xmlns:md=\"" + SAML2Const.UrnMetadata + "\" entityID=\"x\"/>");
            Assert.That(noKey.GetSigningKeys(), Is.Empty);
            Assert.That(noKey.GetFirstSigningKey(), Is.Null);
        }

        /// <summary>
        /// GetAsync：期限が切れて取り直しに失敗したら、前に取れたものを使い続ける（entityID が合うときだけ）。
        /// キャッシュが無いまま失敗したら null。URL・entityID が空なら取りに行かずに null。
        /// </summary>
        [Test]
        [Basis("設計：SAML2Metadata.CacheLifetime の remarks（取り直しに失敗したら、メタデータ自身の期限までは、前に取れたものを使い続ける。#802）")]
        [Basis("設計：SAML2Metadata の remarks（期待する entityID と違えば何も返さない）")]
        public void GetAsync_FailedRefetch()
        {
            TimeSpan lifetime = SAML2Metadata.CacheLifetime;
            SAML2Metadata.Clear();

            try
            {
                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, Metadata())))
                {
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null);
                }

                SAML2Metadata.CacheLifetime = TimeSpan.Zero;
                System.Threading.Thread.Sleep(20);

                using (StubHttp http = new StubHttp((req, body) => { throw new System.Net.Http.HttpRequestException("down"); }))
                {
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Not.Null, "前のものを使い続ける");
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, "https://other.example.com/").Result, Is.Null, "entityID が違えば使わない");
                    Assert.That(http.Requests.Count, Is.EqualTo(2), "期限切れなので、毎回取りに行く");
                }

                SAML2Metadata.Clear();

                using (StubHttp http = new StubHttp((req, body) => StubHttp.Json(HttpStatusCode.OK, "not xml")))
                {
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, SAML2BindingsTests.Issuer).Result, Is.Null, "キャッシュが無い");
                    Assert.That(SAML2Metadata.GetAsync("", SAML2BindingsTests.Issuer).Result, Is.Null);
                    Assert.That(SAML2Metadata.GetAsync(MetadataUrl, "").Result, Is.Null);
                    Assert.That(http.Requests.Count, Is.EqualTo(1), "空なら取りに行かない");
                }
            }
            finally
            {
                SAML2Metadata.CacheLifetime = lifetime;
                SAML2Metadata.Clear();
            }
        }

        #endregion

        #region SAML2Attributes（境界）

        /// <summary>
        /// AppendStatement（並びを受ける版）：null の並び・Assertion が無い文書は false。
        /// 名前か値が空の属性は飛ばし、NameFormat / FriendlyName は空なら付けない。
        /// </summary>
        [Test]
        [Basis("SAML 2.0 Core 2.7.3（AttributeStatement は Attribute を 1 つ以上持つ）")]
        [Basis("設計：SAML2Attributes.AppendStatement の remarks（空の AttributeStatement は出さない）")]
        public void Attributes_AppendStatement_Boundaries()
        {
            Assert.That(SAML2Attributes.AppendStatement(CreateAssertion(), null), Is.False);

            XmlDocument notAssertion = new XmlDocument();
            notAssertion.LoadXml("<a/>");
            Assert.That(SAML2Attributes.AppendStatement(notAssertion, new Tuple<string, string, string, string>[]
            {
                Tuple.Create("n", "f", "", "v")
            }), Is.False);

            XmlDocument assertion = CreateAssertion();
            Assert.That(SAML2Attributes.AppendStatement(assertion, new Tuple<string, string, string, string>[]
            {
                Tuple.Create("", "f", "", "v"),       // 名前が空
                Tuple.Create("n0", "f", "", ""),      // 値が空
                Tuple.Create("n1", "", "", "v1")      // FriendlyName・NameFormat が空
            }), Is.True);

            XmlNodeList attributes = assertion.GetElementsByTagName(SAML2Const.ElementAttribute, SAML2Const.UrnAssertion);
            Assert.That(attributes.Count, Is.EqualTo(1));
            Assert.That(attributes[0].Attributes[SAML2Const.AttrName].Value, Is.EqualTo("n1"));
            Assert.That(attributes[0].Attributes[SAML2Const.AttrFriendlyName], Is.Null);
            Assert.That(attributes[0].Attributes[SAML2Const.AttrNameFormat], Is.Null);

            // 全部飛ばしたら、AttributeStatement を足さない
            XmlDocument empty = CreateAssertion();
            Assert.That(SAML2Attributes.AppendStatement(empty, new Tuple<string, string, string, string>[]
            {
                Tuple.Create("", "", "", "")
            }), Is.False);
            Assert.That(empty.GetElementsByTagName(SAML2Const.ElementAttributeStatement, SAML2Const.UrnAssertion).Count, Is.EqualTo(0));
        }

        /// <summary>Read：null は空の辞書。AttributeValue の無い属性は飛ばす。同じ名前は最初のものを採る。</summary>
        [Test]
        public void Attributes_Read_Boundaries()
        {
            Assert.That(SAML2Attributes.Read(null, null), Is.Empty);

            XmlDocument res = CreateResponseWithAttributes("a@example.com", "user01", false);
            XmlNamespaceManager ns = SAML2Bindings.CreateNamespaceManager(res);
            Assert.That(SAML2Attributes.Read(res, null), Is.Empty);

            // 値の無い属性と、同じ名前の 2 つめを足す
            XmlNode statement = res.GetElementsByTagName(SAML2Const.ElementAttributeStatement, SAML2Const.UrnAssertion)[0];
            XmlElement noValue = res.CreateElement(statement.Prefix, SAML2Const.ElementAttribute, SAML2Const.UrnAssertion);
            noValue.SetAttribute(SAML2Const.AttrName, "novalue");
            statement.AppendChild(noValue);

            XmlElement dup = (XmlElement)statement.FirstChild.CloneNode(true);
            dup.FirstChild.InnerText = "second@example.com";
            statement.AppendChild(dup);

            Dictionary<string, string> attrs = SAML2Attributes.Read(res, ns);
            Assert.That(attrs.ContainsKey("novalue"), Is.False);
            Assert.That(SAML2Attributes.GetEmail(attrs), Is.EqualTo("a@example.com"), "最初のものを採る");
            Assert.That(SAML2Attributes.GetEmailVerified(attrs), Is.EqualTo("false"));
            Assert.That(SAML2Attributes.GetEmailVerified(new Dictionary<string, string>()), Is.Empty, "言っていなければ空文字");
        }

        #endregion

        #region private

        /// <summary>KeyDescriptor（use が null なら付けない）</summary>
        private static string KeyDescriptor(string use, string cert)
        {
            return "<md:KeyDescriptor" + (use == null ? "" : " use=\"" + use + "\"") + ">"
                + "<ds:KeyInfo><ds:X509Data><ds:X509Certificate>" + cert + "</ds:X509Certificate></ds:X509Data></ds:KeyInfo>"
                + "</md:KeyDescriptor>";
        }

        /// <summary>アサーションだけを作る</summary>
        private static XmlDocument CreateAssertion()
        {
            string id;
            return SAML2Bindings.CreateAssertion(
                SAML2BindingsTests.InResponseTo, SAML2BindingsTests.Issuer, SAML2BindingsTests.NameID,
                SAML2Enum.NameIDFormat.Unspecified, SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport,
                3600, SAML2BindingsTests.Recipient, out id);
        }

        /// <summary>属性を足したアサーションを持つ応答を作る</summary>
        private static XmlDocument CreateResponseWithAttributes(string email, string userName, bool emailVerified)
        {
            string id;
            XmlDocument response = SAML2Bindings.CreateResponse(SAML2BindingsTests.Issuer, SAML2BindingsTests.Recipient,
                SAML2BindingsTests.InResponseTo, SAML2Enum.StatusCode.Success, out id);

            XmlDocument assertion = CreateAssertion();
            Assert.That(SAML2Attributes.AppendStatement(assertion, email, userName, emailVerified), Is.True);

            response.DocumentElement.AppendChild(response.ImportNode(assertion.DocumentElement, true));
            return response;
        }

        /// <summary>POST の応答に署名する（IdP の鍵）</summary>
        private static string SignPost(XmlDocument res)
        {
            string id = SAML2Bindings.GetIdInResponse(res, SAML2Bindings.CreateNamespaceManager(res));
            return SAML2Bindings.EncodeAndSignPost(res.OuterXml, id, TestCertificates.RsaPrivateKey());
        }

        #endregion
    }
}
