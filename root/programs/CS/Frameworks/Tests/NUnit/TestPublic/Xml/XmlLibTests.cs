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
//* クラス名        ：XmlLibTests
//* クラス日本語名  ：XmlLib の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/15  玄人 幸道         新規作成（#610）
//*  2026/12/11  玄人 幸道         LoadXmlWithoutDtd（DTD を処理せずに読む）のテストを足した（#770）
//*  2026/12/11  玄人 幸道         GetXmlElementById・GetXmlNodeByName のテストを足し、GetXmlNodeById に根拠を付けた（#776）
//*  2026/12/12  玄人 幸道         ValidateByEmbeddedXsd が、ルートの要素がスキーマに無い XML を通さず、
//*                                ルートより下の xs:any（lax）の要素は今までどおり通すことのテストを足した（#787）
//**********************************************************************************

using System;
using System.Text;
using System.Xml;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Xml;

namespace TestPublic.Xml
{
    /// <summary>XmlLib の単体テスト</summary>
    [TestFixture]
    public class XmlLibTests
    {
        /// <summary>検証用の XML（名前空間なし）</summary>
        private const string Xml =
            "<root id=\"r1\">" +
            "<item id=\"i1\" name=\"first\" />" +
            "<item id=\"i2\" name=\"second\" />" +
            "</root>";

        /// <summary>OpenTouryo.Public に埋め込まれている XSD と、それに沿う XML</summary>
        private const string PublicAssembly = "OpenTouryo.Public";
        private const string EmbeddedXsd = "Touryo.Infrastructure.Public.Xml.TestXsd.xsd";
        private const string BookstoreNs = "urn:bookstore-schema";

        private static XmlDocument Load()
        {
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(Xml);
            return doc;
        }

        #region 読み込み（#770）

        /// <summary>DTD の無い XML は、XmlDocument.LoadXml と同じ文書に読む（改行・属性の値の空白も同じ。preserveWhitespace も効く）。</summary>
        [Test]
        [TestCase(false)]
        [TestCase(true)]
        [Basis("設計：XmlLib.LoadXmlWithoutDtd の remarks（DTD のほかは、XmlDocument.LoadXml と同じ読み方）")]
        public void LoadXmlWithoutDtd_SameAsLoadXml(bool preserveWhitespace)
        {
            string xml = "<root a=\"x\ty\r\nz\">\r\n  <item>l1\r\nl2&#13;&amp;</item>\r\n</root>";

            XmlDocument expected = new XmlDocument();
            expected.PreserveWhitespace = preserveWhitespace;
            expected.LoadXml(xml);

            XmlDocument actual = XmlLib.LoadXmlWithoutDtd(xml, preserveWhitespace);

            Assert.That(actual.PreserveWhitespace, Is.EqualTo(preserveWhitespace));
            Assert.That(actual.OuterXml, Is.EqualTo(expected.OuterXml));
            Assert.That(actual.DocumentElement.GetAttribute("a"), Is.EqualTo(expected.DocumentElement.GetAttribute("a")));
            Assert.That(actual.DocumentElement.InnerText, Is.EqualTo(expected.DocumentElement.InnerText));
        }

        /// <summary>DTD（内部の実体・XML 爆弾・外部の DTD）を含む XML は、読まずに XmlException。</summary>
        [Test]
        [TestCase("<!DOCTYPE root [<!ENTITY e \"x\">]><root>&e;</root>")]
        [TestCase("<!DOCTYPE root [<!ENTITY e \"x\">]><root/>")]
        [TestCase("<!DOCTYPE root SYSTEM \"http://127.0.0.1:9/none.dtd\"><root/>")]
        [TestCase("<?xml version=\"1.0\"?><!DOCTYPE root><root/>")]
        [Basis("設計：XmlLib.LoadXmlWithoutDtd の remarks（DTD を含む XML は読まず、XmlException）")]
        [Basis("CWE-776（DTD の再帰的な実体参照の不適切な制限）")]
        public void LoadXmlWithoutDtd_Doctype_Throws(string xml)
        {
            Assert.That(() => XmlLib.LoadXmlWithoutDtd(xml), Throws.InstanceOf<XmlException>());
        }

        /// <summary>整形式でない XML は XmlException、null は ArgumentNullException（LoadXml と同じ）。</summary>
        [Test]
        [Basis("設計：XmlLib.LoadXmlWithoutDtd の remarks（整形式でない XML も XmlException。xml が null なら ArgumentNullException）")]
        public void LoadXmlWithoutDtd_Malformed_Throws()
        {
            Assert.That(() => XmlLib.LoadXmlWithoutDtd("<root>"), Throws.InstanceOf<XmlException>());
            Assert.That(() => XmlLib.LoadXmlWithoutDtd(""), Throws.InstanceOf<XmlException>());
            Assert.That(() => XmlLib.LoadXmlWithoutDtd(null), Throws.InstanceOf<ArgumentNullException>());
        }

        #endregion

        #region ノードと属性

        /// <summary>XPath・タグ名で、index 番目のノードの属性を取る。</summary>
        [Test]
        public void GetAttributeByXPathAndTagName()
        {
            XmlDocument doc = Load();

            Assert.That(XmlLib.GetAttributeByXPath(doc, "/root/item", "name"), Is.EqualTo("first"));
            Assert.That(XmlLib.GetAttributeByXPath(doc, "/root/item", "name", null, 1), Is.EqualTo("second"));
            Assert.That(XmlLib.GetAttributeByTagName(doc, "item", "id", 1), Is.EqualTo("i2"));
        }

        /// <summary>**見つからないときは例外にせず空文字**（範囲外の index、無い属性、無いノード）。</summary>
        [Test]
        public void NotFound_ReturnsEmpty()
        {
            XmlDocument doc = Load();

            Assert.That(XmlLib.GetAttributeByXPath(doc, "/root/item", "name", null, 2), Is.EqualTo(""));
            Assert.That(XmlLib.GetAttributeByXPath(doc, "/root/item", "name", null, -1), Is.EqualTo(""));
            Assert.That(XmlLib.GetAttributeByTagName(doc, "item", "none"), Is.EqualTo(""));
            Assert.That(XmlLib.GetAttributeByTagName(doc, "none", "id"), Is.EqualTo(""));
            Assert.That(XmlLib.GetAttributeFromXmlNode(null, "id"), Is.EqualTo(""));
        }

        /// <summary>名前空間付きの XML は XmlNamespaceManager を渡して引く。</summary>
        [Test]
        public void GetAttributeByXPath_WithNamespace()
        {
            XmlDocument doc = new XmlDocument();
            doc.LoadXml("<b:bookstore xmlns:b=\"" + BookstoreNs + "\"><b:book genre=\"novel\" /></b:bookstore>");

            XmlNamespaceManager ns = new XmlNamespaceManager(doc.NameTable);
            ns.AddNamespace("x", BookstoreNs);

            Assert.That(XmlLib.GetAttributeByXPath(doc, "/x:bookstore/x:book", "genre", ns), Is.EqualTo("novel"));
        }

        /// <summary>
        /// **GetXmlNodeById の引数は、まず「ノード名」として使われる。**
        /// //＜引数＞ の XPath で当たらなければ、ルート要素の id 属性を見る。
        /// 子要素の id 属性は見ない。
        /// </summary>
        [Test]
        [Basis("設計：XmlLib.GetXmlNodeById の remarks（名前で探し、無ければルート要素の id 属性。入れ子の ID 属性は見ない。#776）")]
        public void GetXmlNodeById()
        {
            XmlDocument doc = Load();

            Assert.That(XmlLib.GetXmlNodeById(doc, "item").Name, Is.EqualTo("item"));
            Assert.That(XmlLib.GetXmlNodeById(doc, "r1").Name, Is.EqualTo("root"));
            Assert.That(XmlLib.GetXmlNodeById(doc, "i1"), Is.Null);
        }

        /// <summary>
        /// GetXmlElementById は、入れ子も含めて ID 属性で探す（#776）。属性名の大文字・小文字と接頭辞（wsu:Id）を問わない。
        /// 名前が同じ要素は、ID 属性が一致しなければ当たらない（GetXmlNodeById との違い）。
        /// </summary>
        [Test]
        [Basis("設計：XmlLib.GetXmlElementById の remarks（入れ子も ID 属性で探す。属性の見方は GetElementsById と同じ）")]
        public void GetXmlElementById_FindsNestedById()
        {
            XmlDocument doc = Load();

            Assert.That(XmlLib.GetXmlElementById(doc, "i1").GetAttribute("name"), Is.EqualTo("first"));
            Assert.That(XmlLib.GetXmlElementById(doc, "i2").GetAttribute("name"), Is.EqualTo("second"));
            Assert.That(XmlLib.GetXmlElementById(doc, "r1").Name, Is.EqualTo("root"));
            Assert.That(XmlLib.GetXmlElementById(doc, "item"), Is.Null, "名前では探さない");
            Assert.That(XmlLib.GetXmlElementById(doc, "none"), Is.Null);

            XmlDocument ns = new XmlDocument();
            ns.LoadXml("<R xmlns:wsu=\"urn:wsu\"><A ID=\"a1\"><B wsu:Id=\"b1\" /></A></R>");
            Assert.That(XmlLib.GetXmlElementById(ns, "a1").Name, Is.EqualTo("A"));
            Assert.That(XmlLib.GetXmlElementById(ns, "b1").Name, Is.EqualTo("B"), "接頭辞の付いた属性（wsu:Id）");
        }

        /// <summary>ID 属性の一致する要素が 2 つ以上なら、どれを指すか決まらないので null（#776）。空の ID も null。xmlDoc が null なら ArgumentNullException。</summary>
        [Test]
        [Basis("設計：XmlLib.GetXmlElementById の remarks（ただ 1 つのときだけ返す。id が空なら null）")]
        public void GetXmlElementById_DuplicateOrEmpty_Null()
        {
            XmlDocument doc = new XmlDocument();
            doc.LoadXml("<R><A ID=\"x\" /><B id=\"x\" /><C ID=\"y\" /></R>");

            Assert.That(XmlLib.GetElementsById(doc, "x").Length, Is.EqualTo(2));
            Assert.That(XmlLib.GetXmlElementById(doc, "x"), Is.Null, "2 つある");
            Assert.That(XmlLib.GetXmlElementById(doc, "y").Name, Is.EqualTo("C"));
            Assert.That(XmlLib.GetXmlElementById(doc, ""), Is.Null);
            Assert.That(XmlLib.GetXmlElementById(doc, null), Is.Null);
            Assert.That(() => XmlLib.GetXmlElementById(null, "y"), Throws.InstanceOf<ArgumentNullException>());
        }

        /// <summary>
        /// GetXmlNodeByName は、名前が一致する最初の要素を返す（ルートも。#776）。ID 属性では探さない。
        /// ノード名として妥当でない値は、XPath に使わずに null（XPath インジェクションを防ぐ）。接頭辞の付いた名前は XPathException。
        /// </summary>
        [Test]
        [Basis("設計：XmlLib.GetXmlNodeByName の remarks（名前で探す。妥当でない名前は null）")]
        public void GetXmlNodeByName()
        {
            XmlDocument doc = Load();

            Assert.That(XmlLib.GetXmlNodeByName(doc, "item").Attributes["id"].Value, Is.EqualTo("i1"), "文書の順で最初のもの");
            Assert.That(XmlLib.GetXmlNodeByName(doc, "root").Name, Is.EqualTo("root"));
            Assert.That(XmlLib.GetXmlNodeByName(doc, "r1"), Is.Null, "ID 属性では探さない");
            Assert.That(XmlLib.GetXmlNodeByName(doc, "none"), Is.Null);
            Assert.That(XmlLib.GetXmlNodeByName(doc, "item[@id='i2']"), Is.Null, "XPath の式は使わない");
            Assert.That(XmlLib.GetXmlNodeByName(doc, "*"), Is.Null);
            Assert.That(XmlLib.GetXmlNodeByName(doc, ""), Is.Null);
            Assert.That(XmlLib.GetXmlNodeByName(doc, null), Is.Null);
            Assert.That(() => XmlLib.GetXmlNodeByName(null, "item"), Throws.InstanceOf<ArgumentNullException>());
            Assert.That(() => XmlLib.GetXmlNodeByName(doc, "a:item"), Throws.InstanceOf<System.Xml.XPath.XPathException>(),
                "接頭辞の付いた名前は、接頭辞を解決できない（remarks。quality-reviewer の指摘）");
        }

        #endregion

        #region XML 宣言

        /// <summary>XML 宣言の encoding から Encoding を得る。</summary>
        [Test]
        public void GetEncodingFromXmlDeclaration()
        {
            Assert.That(XmlLib.GetEncodingFromXmlDeclaration("<?xml version=\"1.0\" encoding=\"utf-8\"?>").WebName,
                Is.EqualTo("utf-8"));
        }

        /// <summary>encoding が無い・解釈できない宣言は ArgumentException。</summary>
        [TestCase("<?xml version=\"1.0\"?>")]
        [TestCase("<?xml version=\"1.0\" encoding=\"no-such-encoding\"?>")]
        public void GetEncodingFromXmlDeclaration_Invalid(string decl)
        {
            Assert.Throws<ArgumentException>(() => XmlLib.GetEncodingFromXmlDeclaration(decl));
        }

        #endregion

        #region XSD 検証

        /// <summary>埋め込みの XSD で検証する。</summary>
        [Test]
        public void ValidateByEmbeddedXsd()
        {
            string valid =
                "<bookstore xmlns=\"" + BookstoreNs + "\"><book genre=\"novel\">" +
                "<title>T</title><author><first-name>F</first-name><last-name>L</last-name></author>" +
                "<price>10.00</price></book></bookstore>";

            // price が decimal でない
            string invalid = valid.Replace("<price>10.00</price>", "<price>abc</price>");

            Assert.That(XmlLib.ValidateByEmbeddedXsd(valid, PublicAssembly, EmbeddedXsd, BookstoreNs), Is.True);
            Assert.That(XmlLib.ValidateByEmbeddedXsd(invalid, PublicAssembly, EmbeddedXsd, BookstoreNs), Is.False);
        }

        /// <summary>
        /// ルートの要素がスキーマに無い（別の名前空間・名前空間が無い・名前が違う）XML は、検証されていないので false（#787）。
        /// #787 の前は、.NET が「スキーマの情報が無い」を警告にとどめるので、何も検証せずに true を返していた。
        /// </summary>
        [TestCase("<bookstore xmlns=\"urn:other\"><anything /></bookstore>")]
        [TestCase("<bookstore><anything /></bookstore>")]
        [TestCase("<other xmlns=\"urn:bookstore-schema\"><anything /></other>")]
        [Basis("#787")]
        public void ValidateByEmbeddedXsd_RootNotInSchema(string xml)
        {
            Assert.That(XmlLib.ValidateByEmbeddedXsd(xml, PublicAssembly, EmbeddedXsd, BookstoreNs), Is.False);
        }

        /// <summary>
        /// ルートより下の、スキーマが xs:any（processContents="lax"）で許した別の名前空間の要素は、今までどおり通る（#787）。
        /// 判定はルートの要素だけを見る（警告をすべて失敗にはしない）。XSD はテストの側に埋め込んだもの（LaxTestXsd.xsd）。
        /// </summary>
        [Test]
        [Basis("#787")]
        public void ValidateByEmbeddedXsd_LaxChildPasses()
        {
            const string assembly = "TestPublic";
            const string xsd = "TestPublic.Xml.LaxTestXsd.xsd";
            const string ns = "urn:lax-test-schema";

            Assert.That(XmlLib.ValidateByEmbeddedXsd(
                "<root xmlns=\"" + ns + "\"><price>1.0</price><x:any xmlns:x=\"urn:x\" /></root>", assembly, xsd, ns), Is.True, "lax の子");
            Assert.That(XmlLib.ValidateByEmbeddedXsd(
                "<root xmlns=\"" + ns + "\"><price>1.0</price></root>", assembly, xsd, ns), Is.True, "子が無い");
            Assert.That(XmlLib.ValidateByEmbeddedXsd(
                "<root xmlns=\"urn:x\"><price>1.0</price></root>", assembly, xsd, ns), Is.False, "ルートが別の名前空間");
        }

        #endregion
    }
}
