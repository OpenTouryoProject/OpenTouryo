//**********************************************************************************
//* Copyright (C) 2007,2016 Hitachi Solutions,Ltd.
//**********************************************************************************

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
//* クラス名        ：XmlLib
//* クラス日本語名  ：XmlLib
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//* 
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2019/05/29  西野 大介         新規作成（分割
//*  2026/08/18  玄人 幸道         index引数が使われていなかったので実装した（#563）。
//*                                GetAttributeFromXmlNodeのindexは、属性名が一意で
//*                                意味を持たないため、引数なしのオーバーロードを
//*                                追加し、引数ありをObsoleteとした。
//*  2026/10/19  玄人 幸道         GetXmlNodeByIdがidをXPathに連結していたのを直し、
//*                                GetElementsById（id で要素を数える）を追加した。
//*  2026/12/11  玄人 幸道         LoadXmlWithoutDtd（外から受けた XML を、DTD を処理せずに読む）を追加した（#770）。
//*  2026/12/11  玄人 幸道         GetXmlElementById（ID 属性で、入れ子も、ただ 1 つのときだけ）と GetXmlNodeByName（名前で）を追加し、
//*                                GetXmlNodeById の remarks を実際の振る舞い（名前で探す。振る舞いは変えていない）に直した（#776）。
//*  2026/12/12  玄人 幸道         ValidateByEmbeddedXsd：ルートの要素がスキーマに無い（検証されなかった）XML を false にした（#787）。
//*                                スキーマの情報が無い要素は .NET が警告にとどめるので、無関係な XML でも true になっていた。
//**********************************************************************************

using System;
using System.IO;
using System.Xml;
using System.Xml.Schema;
using System.Text;
using System.Collections.Generic;

using Touryo.Infrastructure.Public.IO;
using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Util;

namespace Touryo.Infrastructure.Public.Xml
{
    /// <summary>XmlLib</summary>
    /// <remarks>自由に利用できる。</remarks>
    public static class XmlLib
    {
        #region 読み込み

        /// <summary>LoadXmlWithoutDtd（外から受けた XML を、DTD を処理せずに読む）</summary>
        /// <param name="xml">XML の文字列</param>
        /// <param name="preserveWhitespace">空白・改行を保持する(true)・しない(false)</param>
        /// <returns>XmlDocument</returns>
        /// <remarks>
        /// **DTD（&lt;!DOCTYPE ...&gt;）を含む XML は読まず、XmlException を投げる**（DtdProcessing.Prohibit）。
        /// 実体を重ねて展開する入力（XML 爆弾。CWE-776）を展開し始める前に断り、外部の資源も解決しない（XmlResolver = null。CWE-611）。
        /// XmlDocument.LoadXml は DTD を処理し、.NET の上限（MaxCharactersFromEntities）に届くまで実体を展開する（#770）。
        ///
        /// DTD のほかは、XmlDocument.LoadXml と同じ読み方（XmlTextReader）にしている。
        /// 署名の検証で、改行・属性の値の扱いが変わり、以前に通った署名が通らなくなるのを避けるため。
        /// 整形式でない XML も XmlException（LoadXml と同じ）。xml が null なら ArgumentNullException。
        /// </remarks>
        public static XmlDocument LoadXmlWithoutDtd(string xml, bool preserveWhitespace = false)
        {
            XmlDocument xmlDoc = new XmlDocument();
            xmlDoc.PreserveWhitespace = preserveWhitespace;
            xmlDoc.XmlResolver = null;

            using (XmlTextReader reader = new XmlTextReader(new StringReader(xml), xmlDoc.NameTable))
            {
                reader.DtdProcessing = DtdProcessing.Prohibit;
                reader.XmlResolver = null;
                xmlDoc.Load(reader);
            }

            return xmlDoc;
        }

        #endregion

        #region 検索

        /// <summary>GetAttributeByXPath</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="xPath">string</param>
        /// <param name="attrName">string</param>
        /// <param name="xmlnsManager">XmlNamespaceManager</param>
        /// <param name="index">
        /// XPath に一致するノードのうち、何番目を見るか（0 始まり、既定は 0）
        /// </param>
        /// <returns>attr string</returns>
        /// <remarks>
        /// 見つからない場合は空文字列を返します（例外にはなりません）。
        /// index が一致件数の範囲外の場合も同様です。
        ///
        /// index を効かせるため SelectNodes を使っていますが、
        /// index が 0（既定）のときの結果は SelectSingleNode と同じです。
        /// </remarks>
        public static string GetAttributeByXPath(
            XmlDocument xmlDoc, string xPath, string attrName,
            XmlNamespaceManager xmlnsManager = null, int index = 0)
        {
            XmlNodeList xmlNodeList = xmlDoc.SelectNodes(xPath, xmlnsManager);

            // 範囲外は「見つからない」として扱う（例外にしない）。
            if (xmlNodeList != null && 0 <= index && index < xmlNodeList.Count)
            {
                return XmlLib.GetAttributeFromXmlNode(xmlNodeList[index], attrName);
            }

            return "";
        }

        /// <summary>GetAttributeByTagName</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="tagName">string</param>
        /// <param name="attrName">string</param>
        /// <param name="index">
        /// タグ名が一致する要素のうち、何番目を見るか（0 始まり、既定は 0）
        /// </param>
        /// <returns>attr string</returns>
        /// <remarks>
        /// 見つからない場合は空文字列を返します（例外にはなりません）。
        /// index が要素数の範囲外の場合も同様です。
        /// </remarks>
        public static string GetAttributeByTagName(XmlDocument xmlDoc, string tagName, string attrName, int index = 0)
        {
            XmlNodeList xmlNodeList = xmlDoc.GetElementsByTagName(tagName);

            // 範囲外は「見つからない」として扱う（例外にしない）。
            if (0 <= index && index < xmlNodeList.Count)
            {
                return XmlLib.GetAttributeFromXmlNode(xmlNodeList[index], attrName);
            }

            return "";
        }

        /// <summary>GetXmlNodeById（名前で探し、無ければルート要素の id 属性で探す）</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="referenceId">string</param>
        /// <returns>見つかったノード（無ければ null）</returns>
        /// <remarks>
        /// **名前に反して、入れ子の要素を ID 属性では探さない**（#776）。次の 2 段で探す。
        /// 1. **referenceId と同じ名前の要素**（GetXmlNodeByName と同じ。XPath の「//＜referenceId＞」）
        /// 2. 1 で無ければ、**ルート要素の** id 属性（属性名の大文字・小文字を問わない）が referenceId に一致すれば、ルート要素
        ///
        /// そのため、入れ子の要素は、ID 属性が一致しても見つからない（`&lt;R ID="r1"&gt;&lt;A ID="a1"/&gt;&lt;/R&gt;` の a1 は null）。
        /// 逆に、ID 属性に関係なく、referenceId と同じ名前の要素が見つかる。
        /// **2019 年からこの振る舞いなので、変えていない。**
        /// **ID 属性で探すなら GetXmlElementById**（入れ子も。ただ 1 つのときだけ返す）、**名前で探すなら GetXmlNodeByName** を使う。
        ///
        /// 経緯：xmlDoc.GetElementById(referenceId) は、DTD で ID 型を宣言していないと使えないので、
        /// SelectSingleNode(XPath) を使った。対象ノードがルートかルート以下かで探し方を分けている。
        /// </remarks>
        public static XmlNode GetXmlNodeById(XmlDocument xmlDoc, string referenceId)
        {
            // ルート以下を検索（名前で）
            XmlNode targetNode = XmlLib.SelectSingleNodeByName(xmlDoc, referenceId);

            // ルートを検索（XML宣言 + ルートノード）
            if (targetNode == null)
            {
                foreach (XmlNode tempNode in xmlDoc.ChildNodes)
                {
                    if (tempNode.Attributes == null) continue; // XML宣言対策
                    foreach (XmlAttribute tempAttr in tempNode.Attributes)
                    {
                        if (tempAttr.Name.ToLower() == "id")
                        {
                            if (tempAttr.Value == referenceId)
                            {
                                targetNode = tempNode;
                            }
                        }
                    }
                }
            }

            return targetNode;
        }

        /// <summary>GetXmlNodeByName（名前が一致する最初の要素を、XPath で探す）</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="nodeName">要素の名前</param>
        /// <returns>見つかった要素（無ければ null）</returns>
        /// <remarks>
        /// XPath の「//＜nodeName＞」で探す（ルート要素を含む。文書の順で最初のもの）。#776 で GetXmlNodeById の 1 段目を分けた。
        /// - **ノード名として妥当でない値（XPath の式の文字を含むなど）は、XPath に使わず、null を返す**（XPath インジェクションを防ぐ）
        /// - **名前空間は見ない**（XmlNamespaceManager を渡さない）。接頭辞の無い名前は、名前空間に属さない要素にだけ当たる。
        ///   接頭辞の付いた名前（`saml:Assertion` など）は、接頭辞を解決できず XPathException になる。名前空間の要素は GetAttributeByXPath などで探す
        /// - ID 属性で探すなら GetXmlElementById を使う
        /// </remarks>
        public static XmlNode GetXmlNodeByName(XmlDocument xmlDoc, string nodeName)
        {
            if (xmlDoc == null) throw new ArgumentNullException(nameof(xmlDoc));
            return XmlLib.SelectSingleNodeByName(xmlDoc, nodeName);
        }

        /// <summary>GetXmlElementById（ID 属性が一致する要素を、文書の中でただ 1 つのときだけ返す）</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="id">ID 属性の値（「#」は含まない）</param>
        /// <returns>一致する要素（0 個か 2 個以上なら null）</returns>
        /// <remarks>
        /// **ルート以下の入れ子も含めて、ID 属性で探す**（#776）。属性の見方は GetElementsById と同じ
        /// （ローカル名が "id" の属性。大文字・小文字を問わない。Id / ID / id / wsu:Id など）。
        /// **一致する要素がただ 1 つのときだけ返す。** 2 個以上なら、どれを指すか決まらないので null（署名の参照などで、別の要素を掴まないため）。
        /// 何個あるかを知りたいときは GetElementsById を使う。id が空なら null。
        /// （署名の参照を .NET の SignedXml が解決するのは、接頭辞の無い Id・id・ID の属性だけ。このメソッドで見つかっても、署名できるとは限らない）
        /// </remarks>
        public static XmlElement GetXmlElementById(XmlDocument xmlDoc, string id)
        {
            if (xmlDoc == null) throw new ArgumentNullException(nameof(xmlDoc));
            if (string.IsNullOrEmpty(id)) return null;

            XmlElement[] found = XmlLib.GetElementsById(xmlDoc, id);
            return (found.Length == 1) ? found[0] : null;
        }

        /// <summary>名前が一致する最初の要素を、XPath で探す（引数の検査をしない。GetXmlNodeById の振る舞いを変えないため）</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="nodeName">要素の名前</param>
        /// <returns>見つかった要素（無ければ null）</returns>
        private static XmlNode SelectSingleNodeByName(XmlDocument xmlDoc, string nodeName)
        {
            // **素の値を XPath に連結しない。**
            //   名前は外部入力のことがあり（SAML の応答の ID 等を GetXmlNodeById に渡す場合）、
            //   そのまま "//" に足すと式として解釈される（XPath インジェクション）か、
            //   不正な式で例外になる。ノード名として妥当なときだけ XPath に使う。
            if (!XmlLib.IsSafeNodeName(nodeName)) return null;
            return xmlDoc.SelectSingleNode("//" + nodeName);
        }

        /// <summary>IsSafeNodeName（XPath に素で連結してよい、ノード名として妥当なトークンか）</summary>
        /// <param name="s">string</param>
        /// <returns>bool</returns>
        /// <remarks>
        /// XPath のメタ文字（* [ ] | ( ) / @ = 空白 引用符 等）を含まない、
        /// XML 名の規則に沿ったトークンだけを許す。
        /// </remarks>
        private static bool IsSafeNodeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;

            // 先頭は英字か '_'（XML 名の規則）
            char head = s[0];
            if (!(char.IsLetter(head) || head == '_')) return false;

            foreach (char c in s)
            {
                if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.' || c == ':'))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>GetElementsById（id 属性の値が一致する要素を、文書内から全て返す）</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="id">string</param>
        /// <returns>一致した要素（0 件なら空配列）</returns>
        /// <remarks>
        /// 属性名は大文字小文字を無視して "id"（ローカル名）を見る（Id / ID / id / wsu:Id 等）。
        /// 「その id の要素が文書内でちょうど 1 つか」を数え、署名の付け替えを防ぐのに使う。
        /// GetXmlNodeById と違い、ルート以下の入れ子も含めて走査する。
        /// </remarks>
        public static XmlElement[] GetElementsById(XmlDocument xmlDoc, string id)
        {
            List<XmlElement> result = new List<XmlElement>();
            if (xmlDoc == null || id == null) { return result.ToArray(); }

            foreach (XmlNode node in xmlDoc.GetElementsByTagName("*"))
            {
                XmlElement elem = node as XmlElement;
                if (elem == null || elem.Attributes == null) continue;

                foreach (XmlAttribute attr in elem.Attributes)
                {
                    if (string.Equals(attr.LocalName, "id", StringComparison.OrdinalIgnoreCase)
                        && attr.Value == id)
                    {
                        result.Add(elem);
                        break;
                    }
                }
            }

            return result.ToArray();
        }
        #endregion

        #region　値取得
        /// <summary>GetAttributeFromXmlNode</summary>
        /// <param name="xmlNode">XmlNode</param>
        /// <param name="attrName">string</param>
        /// <param name="index">使用しません。</param>
        /// <returns>attrValue</returns>
        /// <remarks>
        /// ＜index を使わない理由＞
        ///   １つの XmlNode の中で属性名は一意なので、
        ///   「何番目の属性か」という指定が成り立ちません。
        ///   「何番目のノードか」を指定したい場合は、
        ///   GetAttributeByTagName / GetAttributeByXPath の index を使ってください。
        ///
        ///   長らく未使用のまま公開されていたため、
        ///   引数の無いオーバーロードへ移行してください（#563）。
        /// </remarks>
        [Obsolete("This method is deprecated, please use another overload instead.")]
        public static string GetAttributeFromXmlNode(
            XmlNode xmlNode, string attrName, int index)
        {
            return XmlLib.GetAttributeFromXmlNode(xmlNode, attrName);
        }

        /// <summary>GetAttributeFromXmlNode</summary>
        /// <param name="xmlNode">XmlNode</param>
        /// <param name="attrName">string</param>
        /// <returns>attrValue</returns>
        /// <remarks>
        /// 見つからない場合は空文字列を返します（xmlNode が null でも例外になりません）。
        /// </remarks>
        public static string GetAttributeFromXmlNode(
            XmlNode xmlNode, string attrName)
        {
            if (xmlNode != null)
            {
                if (xmlNode.Attributes != null)
                {
                    if (xmlNode.Attributes[attrName] != null)
                    {
                        return xmlNode.Attributes[attrName].Value;
                    }
                }
            }

            return "";
        }

        /// <summary>XML宣言のエンコーディングを返す</summary>
        /// <param name="xmlDeclaration">string</param>
        /// <returns>Encoding</returns>
        public static Encoding GetEncodingFromXmlDeclaration(string xmlDeclaration)
        {
            try
            {
                // エンコーディング オブジェクトに変換
                return Encoding.GetEncoding(
                    StringExtractor.GetAttributeFromXml(xmlDeclaration, "encoding"));
            }
            catch (Exception)
            {
                // ここでエラーとなった場合、
                throw new ArgumentException(String.Format(
                    PublicExceptionMessage.XML_DECLARATION_ERROR, xmlDeclaration));
            }
        }

        #endregion

        #region XmlSchema
        /// <summary>ValidateByEmbeddedXsd</summary>
        /// <param name="xml">string</param>
        /// <param name="assemblyName">string</param>
        /// <param name="embeddedXsdFileName">string</param>
        /// <param name="targetNamespace">string</param>
        /// <returns>bool</returns>
        /// <remarks>
        /// **ルートの要素がスキーマに無い（別の名前空間・名前空間が無い・宣言の無い名前）なら false**（#787）。
        /// .NET の検証は、スキーマの情報が無い要素を警告にとどめ（ReportValidationWarnings を付けなければ報告もしない）、
        /// 何も検証せずに読み終える。#787 の前は、そのため無関係な XML でも true を返していた。
        /// ルートより下の、スキーマが xs:any（processContents="lax"）で許した要素は、今までどおり通す（警告をすべて失敗にはしない）。
        /// </remarks>
        public static bool ValidateByEmbeddedXsd(string xml, string assemblyName, string embeddedXsdFileName, string targetNamespace)
        {
            #region samlSchemaSet
            Stream stream = EmbeddedResourceLoader.LoadAsStream(
                assemblyName, embeddedXsdFileName);
            stream.Position = 0; // ...コレがいるらしい。
            XmlReader schemaDocument = XmlReader.Create(new StreamReader(stream));
            schemaDocument.Read(); // None対策
            XmlSchemaSet samlSchemaSet = new XmlSchemaSet();

            // 非常に遅くなる（恐らくWeb Access）のでXmlResolverをnullクリアする。
            samlSchemaSet.XmlResolver = null;
            samlSchemaSet.Add(targetNamespace, schemaDocument);
            #endregion

            #region samlDocument
            XmlReaderSettings xmlReaderSettings = new XmlReaderSettings();
            xmlReaderSettings.ValidationType = ValidationType.Schema;
            xmlReaderSettings.Schemas = samlSchemaSet;

            XmlReader samlDocument = XmlReader.Create(
                new StringReader(xml), xmlReaderSettings); // ココでエラー
            // System.Xml.Schema.XmlSchemaValidationException: 型
            // 'urn:oasis:names:tc:SAML:2.0:assertion:EncryptedElementType' は宣言されていません。

            #endregion

            // ルートの要素が、スキーマで検証されたか（#787）
            bool? rootValidated = null;

            try
            {
                while (samlDocument.Read())
                {
                    if (rootValidated == null && samlDocument.NodeType == XmlNodeType.Element)
                    {
                        // スキーマの情報が無い要素は、SchemaElement が null（.NET は警告にとどめる）
                        rootValidated = (samlDocument.SchemaInfo != null && samlDocument.SchemaInfo.SchemaElement != null);
                    }
                }
            }
            catch (Exception)
            {
                return false;
            }

            return rootValidated == true;
        }
        #endregion
    }
}
