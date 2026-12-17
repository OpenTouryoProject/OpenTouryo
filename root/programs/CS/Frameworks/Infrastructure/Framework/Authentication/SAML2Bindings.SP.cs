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
//* クラス名        ：SAML2Bindings（SP）
//* クラス日本語名  ：SAML2Bindings（ライブラリ）のSP 側（要求を作る・応答を読む）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（SAML2Bindings.cs から処理区分ごとに分割した）
//*  2026/10/22  玄人 幸道         属性名・XPath・要素名・ID の接頭辞の直書きを SAML2Const に寄せた
//*  2026/11/14  玄人 幸道         CreateRequest に、Destination（送り先）を入れる版を追加。AudienceRestriction ごとの Audience を読む
//*                                GetAudiencesInAssertion を追加（#693）
//*  2026/12/01  玄人 幸道         Conditions と SubjectConfirmationData の NotBefore を読む GetConditionsNotBeforeInAssertion・GetSubjectConfirmationDataNotBeforeInAssertion を追加（#733）
//*  2026/12/12  玄人 幸道         CreateRequest の issuer を、文字列の置換ではなく DOM の API で入れるようにした（特殊な文字のエスケープ。#787）
//*  2026/12/15  玄人 幸道         GetSubjectConfirmationMethodInAssertion の remarks に、最初の SubjectConfirmation を返すことを書いた（#798）
//*  2026/12/16  玄人 幸道         CreateRequest の ID を、Guid（乱数 122 ビット）から暗号論的な乱数 160 ビットにした（SAML Core 2.0 §1.3.4。#799）
//*  2026/12/17  玄人 幸道         CreateRequest に、ForceAuthn を付けられる版を追加（SAML Core 3.4.1。#823）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Xml;

using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Xml;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>SAML2Bindings（ライブラリ）のSP 側（要求を作る・応答を読む）</summary>
    public partial class SAML2Bindings
    {
        #region 要求を作る

        /// <summary>CreateRequest</summary>
        /// <param name="issuer">string</param>
        /// <param name="protocolBinding">SAML2Enum.ProtocolBinding</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="assertionConsumerServiceURL">string</param>
        /// <param name="id">string（作った ID。s2 ＋暗号論的な乱数 160 ビットの 16 進の小文字 40 文字。2026/12/16 までは s2 ＋ 32 文字。#799）</param>
        /// <returns>SAMLRequest</returns>
        public static XmlDocument CreateRequest(string issuer,
            SAML2Enum.ProtocolBinding protocolBinding,
            SAML2Enum.NameIDFormat nameIDFormat,
            string assertionConsumerServiceURL, out string id)
        {
            return SAML2Bindings.CreateRequest(issuer, protocolBinding, nameIDFormat,
                assertionConsumerServiceURL, null, out id);
        }

        /// <summary>CreateRequest（Destination を入れる版）</summary>
        /// <param name="issuer">string</param>
        /// <param name="protocolBinding">SAML2Enum.ProtocolBinding</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="assertionConsumerServiceURL">string</param>
        /// <param name="destination">string（送り先。IdP の SSO の口。null・空なら Destination を入れない）</param>
        /// <param name="id">string（作った ID。s2 ＋暗号論的な乱数 160 ビットの 16 進の小文字 40 文字。2026/12/16 までは s2 ＋ 32 文字。#799）</param>
        /// <returns>SAMLRequest</returns>
        /// <remarks>
        /// **署名した要求には、Destination に送り先の URL を入れなければならない**
        /// （SAML Bindings 3.4.5.2（HTTP-Redirect）・3.5.5.2（HTTP-POST）。#693）。
        /// 値は、XML を組み立てた後に属性として入れる（文字列の置換ではないので、特殊な文字もエスケープされる）。
        ///
        /// **issuer も、XML を組み立てた後に要素の値として入れる**（#787）。特殊な文字（&lt;・&amp;・引用符）を含む値も、構造を変えず、
        /// エスケープされて入る。#787 の前は文字列の置換で入れたので、&amp; で XML が壊れ（XmlException）、要素を閉じる文字列なら
        /// 別の要素を差し込めた（値は SP 自身の entityID で、外からは入らない）。
        /// </remarks>
        public static XmlDocument CreateRequest(string issuer,
            SAML2Enum.ProtocolBinding protocolBinding,
            SAML2Enum.NameIDFormat nameIDFormat,
            string assertionConsumerServiceURL, string destination, out string id)
        {
            return SAML2Bindings.CreateRequest(issuer, protocolBinding, nameIDFormat,
                assertionConsumerServiceURL, destination, out id, false);
        }

        /// <summary>CreateRequest（Destination を入れ、ForceAuthn を付けられる版。#823）</summary>
        /// <param name="issuer">string</param>
        /// <param name="protocolBinding">SAML2Enum.ProtocolBinding</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="assertionConsumerServiceURL">string</param>
        /// <param name="destination">string（送り先。IdP の SSO の口。null・空なら Destination を入れない）</param>
        /// <param name="id">string（作った ID。s2 ＋暗号論的な乱数 160 ビットの 16 進の小文字 40 文字。#799）</param>
        /// <param name="forceAuthn">
        /// bool（true なら ForceAuthn="true" を入れ、IdP に、前の認証（セッション）に頼らず利用者を認証し直させる。
        /// false なら入れない（既定の false と同じ意味。SAML Core 3.4.1）
        /// </param>
        /// <returns>SAMLRequest</returns>
        /// <remarks>
        /// 自由に利用できる。forceAuthn のほかは、受けない版と同じ（remarks を参照）。
        /// 再認証を求めるのは、RP が OIDC の prompt=login・max_age で求めたときなど（ID 連携の上流に伝える）。
        /// </remarks>
        public static XmlDocument CreateRequest(string issuer,
            SAML2Enum.ProtocolBinding protocolBinding,
            SAML2Enum.NameIDFormat nameIDFormat,
            string assertionConsumerServiceURL, string destination, out string id, bool forceAuthn)
        {
            // ID は s2 ＋暗号論的な乱数 160 ビット（SAML Core 2.0 §1.3.4。#799）
            id = SAML2Bindings.NewId();
            string xmlString = SAML2Const.RequestTemplate;

            #region enum 2 string
            string urnNameIDFormatString = SAML2Enum.EnumToString(nameIDFormat);
            string protocolBindingString = SAML2Enum.EnumToString(protocolBinding);
            #endregion

            #region Replace
            // 固定値
            xmlString = xmlString.Replace("{UrnProtocol}", SAML2Const.UrnProtocol);
            xmlString = xmlString.Replace("{UrnAssertion}", SAML2Const.UrnAssertion);

            // 可変値
            // - 共通
            xmlString = xmlString.Replace("{ID}", id);
            // issuer は、文字列の置換では入れない（#787）。読み込んだ後に DOM の API で入れる。
            xmlString = xmlString.Replace("{Issuer}", "");
            xmlString = xmlString.Replace("{IssueInstant}", FormatConverter.ToW3cTimestamp(DateTime.UtcNow));

            // - ...
            xmlString = xmlString.Replace("{UrnNameIDFormat}", urnNameIDFormatString);            

            // XmlDocument化
            XmlDocument xmlDoc = new XmlDocument();
            xmlDoc.PreserveWhitespace = false;
            xmlDoc.LoadXml(xmlString);

            // - 呼び出し側の値（DOM の API。特殊な文字もエスケープされる。#787）
            SAML2Bindings.SetElementText(xmlDoc, SAML2Const.ElementIssuer, issuer);
            #endregion

            #region Append
            // 以下はオプション属性
            XmlNode node = xmlDoc.GetElementsByTagName(SAML2Const.PrefixProtocol + ":" + SAML2Const.ElementAuthnRequest)[0];
            XmlAttribute attr = null;
            // - ProtocolBinding属性
            if (!string.IsNullOrEmpty(protocolBindingString))
            {
                attr = xmlDoc.CreateAttribute(SAML2Const.AttrProtocolBinding);
                attr.Value = protocolBindingString;
                node.Attributes.Append(attr);
            }
            // - AssertionConsumerServiceURL属性
            if (!string.IsNullOrEmpty(assertionConsumerServiceURL))
            {
                attr = xmlDoc.CreateAttribute(SAML2Const.AttrAssertionConsumerServiceURL);
                attr.Value = assertionConsumerServiceURL;
                node.Attributes.Append(attr);
            }
            // - Destination属性（#693）
            if (!string.IsNullOrEmpty(destination))
            {
                attr = xmlDoc.CreateAttribute(SAML2Const.AttrDestination);
                attr.Value = destination;
                node.Attributes.Append(attr);
            }
            // - ForceAuthn属性（SAML Core 3.4.1。false は既定と同じなので入れない。#823）
            if (forceAuthn)
            {
                attr = xmlDoc.CreateAttribute(SAML2Const.AttrForceAuthn);
                attr.Value = "true";
                node.Attributes.Append(attr);
            }
            #endregion

            return xmlDoc;
        }

        #endregion

        #region 応答を読む（Response）

        /// <summary>GetInResponseToInResponse</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>InResponseTo</returns>
        public static string GetInResponseToInResponse(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            return XmlLib.GetAttributeFromXmlNode(
                xmlDoc.SelectSingleNode(SAML2Const.XPathResponse, samlNsMgr), SAML2Const.AttrInResponseTo);
        }

        /// <summary>GetIssuerInResponse</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>Issuer</returns>
        public static string GetIssuerInResponse(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            XmlNode iss = xmlDoc.SelectSingleNode(
                SAML2Const.XPathIssuerInResponse, samlNsMgr);

            if (iss == null)
            {
                return ""; 
            }
            else
            {
                return iss.InnerText.Trim();
            }
        }

        /// <summary>GetStatusCodeInResponse</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>StatusCode</returns>
        public static string GetStatusCodeInResponse(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            return XmlLib.GetAttributeByXPath(
                xmlDoc, SAML2Const.XPathStatusCodeInResponse, SAML2Const.AttrValue, samlNsMgr);
        }

        #endregion

        #region 応答を読む（Assertion）

        /// <summary>GetIssuerInAssertion</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>Issuer</returns>
        public static string GetIssuerInAssertion(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            XmlNode iss = xmlDoc.SelectSingleNode(
                SAML2Const.XPathIssuerInAssertion, samlNsMgr);

            if (iss == null)
            {
                return "";
            }
            else
            {
                return iss.InnerText.Trim();
            }
        }

        /// <summary>GetNameIDInAssertion</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <param name="format">out string</param>
        /// <param name="innerText">out string</param>
        /// <returns>NameID</returns>
        public static XmlNode GetNameIDInAssertion(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr,
            out string format, out string innerText)
        {
            format = "";
            innerText = "";

            XmlNode nameID = xmlDoc.SelectSingleNode(
                SAML2Const.XPathNameIDInAssertion, samlNsMgr);

            if (nameID != null)
            {
                format = XmlLib.GetAttributeFromXmlNode(nameID, SAML2Const.AttrFormat);
                innerText = nameID.InnerText;
            }

            return nameID;
        }

        /// <summary>GetSubjectConfirmationMethodInAssertion</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>SubjectConfirmation - Method</returns>
        /// <remarks>
        /// 最初の SubjectConfirmation の Method を返す。SubjectConfirmation が複数並ぶとき、
        /// SAML2Client が照合する SubjectConfirmation（SubjectConfirmationData を持つもの。bearer でなければ断る。#798）とは限らない
        /// </remarks>
        public static string GetSubjectConfirmationMethodInAssertion(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            return XmlLib.GetAttributeByXPath(
                xmlDoc, SAML2Const.XPathSubjectConfirmationInAssertion, SAML2Const.AttrMethod, samlNsMgr);
        }

        /// <summary>GetSubjectConfirmationDataInAssertion</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <param name="inResponseTo">out string</param>
        /// <param name="notOnOrAfter">out string</param>
        /// <param name="recipient">out string</param>
        /// <returns>SubjectConfirmationData</returns>
        public static XmlNode GetSubjectConfirmationDataInAssertion(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr,
            out string inResponseTo, out string notOnOrAfter, out string recipient)
        {
            XmlNode subjectConfirmationData  = xmlDoc.SelectSingleNode(
                SAML2Const.XPathSubjectConfirmationDataInAssertion, samlNsMgr);

            inResponseTo = "";
            notOnOrAfter = "";
            recipient = "";

            if (subjectConfirmationData.Attributes != null)
            {
                if (subjectConfirmationData.Attributes[SAML2Const.AttrInResponseTo] != null)
                {
                    inResponseTo = subjectConfirmationData.Attributes[SAML2Const.AttrInResponseTo].Value;
                }

                if (subjectConfirmationData.Attributes[SAML2Const.AttrNotOnOrAfter] != null)
                {
                    notOnOrAfter = subjectConfirmationData.Attributes[SAML2Const.AttrNotOnOrAfter].Value;
                }

                if (subjectConfirmationData.Attributes[SAML2Const.AttrRecipient] != null)
                {
                    recipient = subjectConfirmationData.Attributes[SAML2Const.AttrRecipient].Value;
                }
            }

            return subjectConfirmationData;
        }

        /// <summary>GetConditionsNotOnOrAfterInAssertion</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>Conditions - NotOnOrAfter</returns>
        public static string GetConditionsNotOnOrAfterInAssertion(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            return XmlLib.GetAttributeByXPath(
                xmlDoc, SAML2Const.XPathConditionsInAssertion, SAML2Const.AttrNotOnOrAfter, samlNsMgr);
        }

        /// <summary>GetConditionsNotBeforeInAssertion</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>Conditions - NotBefore（無ければ空文字。#733）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// アサーションが有効になる最も早い時刻（SAML Core 2.5.1・2.5.1.2）。
        /// </remarks>
        public static string GetConditionsNotBeforeInAssertion(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            return XmlLib.GetAttributeByXPath(
                xmlDoc, SAML2Const.XPathConditionsInAssertion, SAML2Const.AttrNotBefore, samlNsMgr);
        }

        /// <summary>GetSubjectConfirmationDataNotBeforeInAssertion</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>SubjectConfirmationData - NotBefore（無ければ空文字。#733）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// 主体を確認できるようになる時刻（SAML Core 2.4.1.2）。
        /// Web SSO の bearer の SubjectConfirmationData は、NotBefore を持ってはならない（SAML Profiles 4.1.4.2）が、
        /// 在れば検証で使う（SAML2Client.VerifyResponseWithReason）。
        /// </remarks>
        public static string GetSubjectConfirmationDataNotBeforeInAssertion(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            return XmlLib.GetAttributeByXPath(
                xmlDoc, SAML2Const.XPathSubjectConfirmationDataInAssertion, SAML2Const.AttrNotBefore, samlNsMgr);
        }

        /// <summary>GetAudienceInAssertion</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>Audience</returns>
        public static string GetAudienceInAssertion(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            XmlNode aud = xmlDoc.SelectSingleNode(
                SAML2Const.XPathAudienceInAssertion, samlNsMgr);

            if (aud == null)
            {
                return "";
            }
            else
            {
                return aud.InnerText.Trim();
            }
        }

        /// <summary>GetAudiencesInAssertion（AudienceRestriction ごとの Audience を、すべて読む）</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>AudienceRestriction ごとの Audience の並び（AudienceRestriction が無ければ、空の並び）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// **AudienceRestriction も Audience も、複数あり得る**（SAML Core 2.5.1.4）。
        /// 受け手は、**すべての AudienceRestriction に、自分を指す Audience が 1 つ以上あるとき**だけ、宛先が自分だと言える。
        /// GetAudienceInAssertion は、最初の Audience だけを返す（従来の版）。
        /// </remarks>
        public static List<List<string>> GetAudiencesInAssertion(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            List<List<string>> ret = new List<List<string>>();

            XmlNodeList restrictions = xmlDoc.SelectNodes(
                SAML2Const.XPathAudienceRestrictionInAssertion, samlNsMgr);

            if (restrictions == null)
            {
                return ret;
            }

            foreach (XmlNode restriction in restrictions)
            {
                List<string> audiences = new List<string>();
                XmlNodeList nodes = restriction.SelectNodes(
                    SAML2Const.XPathAudienceInAudienceRestriction, samlNsMgr);

                if (nodes != null)
                {
                    foreach (XmlNode node in nodes)
                    {
                        audiences.Add(node.InnerText.Trim());
                    }
                }

                ret.Add(audiences);
            }

            return ret;
        }

        /// <summary>GetAuthnContextClassRefInAssertion</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>AuthnContextClassRef</returns>
        public static string GetAuthnContextClassRefInAssertion(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            XmlNode accr = xmlDoc.SelectSingleNode(
                SAML2Const.XPathAuthnContextClassRefInAssertion, samlNsMgr);

            if (accr == null)
            {
                return "";
            }
            else
            {
                return accr.InnerText.Trim();
            }
        }

        #endregion
    }
}
