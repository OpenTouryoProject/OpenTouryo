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
//* クラス名        ：SAML2Bindings（IdP）
//* クラス日本語名  ：SAML2Bindings（ライブラリ）のIdP 側（応答・アサーション・メタデータを作る・要求を読む）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（SAML2Bindings.cs から処理区分ごとに分割した）
//*  2026/10/22  玄人 幸道         属性名・XPath・要素名・ID の接頭辞の直書きを SAML2Const に寄せた
//*  2026/10/22  玄人 幸道         メタデータに署名用の証明書を書き足す AppendSigningCertificates を追加（汎用認証サイトから移した。#634）
//*  2026/10/22  玄人 幸道         AppendSigningCertificates に、証明書を設定（CmnServerParams.PreviousSigningCerFilePaths）から読む版を追加
//*  2026/11/14  玄人 幸道         CreateAssertion に、Audience（SP の entityID）を指定する版を追加（受けない版は従来どおり recipient。#693）
//*  2026/11/20  玄人 幸道         CreateResponse・CreateAssertion の値を、文字列の置換ではなく DOM の API で入れるようにした（特殊な文字のエスケープ。inResponseTo が空なら属性ごと省く。#700）
//*  2026/12/12  玄人 幸道         CreateMetadata の値（entityID・証明書・SSO の口の URL）も、DOM の API で入れるようにした（#787）
//*  2026/12/13  玄人 幸道         CreateMetadata が、根の EntityDescriptor に cacheDuration（既定 PT1H）を入れるようにし、cacheDuration を受ける版を足した
//*                                （SAML Metadata 2.0 2.3.2。#793）
//*  2026/12/13  玄人 幸道         CreateResponse に、2 段目の状態コード（NoPassive など）を受ける版を足した（SAML Core 2.0 §3.2.2.2。#794）
//*  2026/12/16  玄人 幸道         CreateAssertion の XML ドキュメントに、RSA の鍵が 2048 ビットより短ければ ArgumentException になることを書いた（#828）
//*  2026/12/16  玄人 幸道         CreateAssertion が、有効期間（expiresFromSecond）が 1 秒未満なら ArgumentOutOfRangeException を投げるようにした
//*                                （以前は NotBefore と NotOnOrAfter が同じ・逆の Assertion を作っていた。SAML Core 2.0 §2.5.1.2。#800）
//*  2026/12/16  玄人 幸道         CreateResponse・CreateAssertion の ID を、Guid（乱数 122 ビット）から暗号論的な乱数 160 ビットにした（SAML Core 2.0 §1.3.4。#799）
//*  2026/12/17  玄人 幸道         CreateMetadata の remarks を、SP の側（SAML2Metadata）が cacheDuration を読むようになったことに合わせた（#802）
//*  2026/12/18  玄人 幸道         CreateAssertion に、AuthnInstant に認証した時刻を渡せる版を追加（SAML Core 2.7.2。#824）
//**********************************************************************************

using System;
using System.Xml;
using System.Collections.Generic;
using System.Security.Cryptography;

using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Xml;
using Touryo.Infrastructure.Public.Util;
using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Xml;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>SAML2Bindings（ライブラリ）のIdP 側（応答・アサーション・メタデータを作る・要求を読む）</summary>
    /// <remarks>
    /// SAML の署名・検証（SAML2Bindings.Encoding.cs）は SP と IdP の双方が使うため、
    /// IdP 側の処理も、例外として同じクラスに置いている。
    /// </remarks>
    public partial class SAML2Bindings
    {
        #region 応答・アサーション・メタデータを作る

        /// <summary>CreateResponse</summary>
        /// <param name="issuer">string</param>
        /// <param name="destination">string</param>
        /// <param name="inResponseTo">string</param>
        /// <param name="statusCode">SAML2Enum.StatusCode</param>
        /// <param name="id">string（作った ID。s2 ＋暗号論的な乱数 160 ビットの 16 進の小文字 40 文字。2026/12/16 までは s2 ＋ 32 文字。#799）</param>
        /// <returns>SAMLResponse</returns>
        /// <remarks>
        /// issuer・destination・inResponseTo の値は、文字列の置換ではなく、読み込んだ後に DOM の API で入れる（#700）。
        /// **特殊な文字（引用符・&lt;・&amp;）を含む値も、構造を変えず、エスケープされて入る。**
        /// inResponseTo が null・空なら、InResponseTo 属性ごと省く（SAML 2.0 Core 3.2.2 で任意）。
        /// </remarks>
        public static XmlDocument CreateResponse(
            string issuer, string destination, string inResponseTo,
            SAML2Enum.StatusCode statusCode, out string id)
        {
            return SAML2Bindings.CreateResponse(issuer, destination, inResponseTo, statusCode, null, out id);
        }

        /// <summary>CreateResponse（2 段目の状態コードを受ける版）</summary>
        /// <param name="issuer">string</param>
        /// <param name="destination">string</param>
        /// <param name="inResponseTo">string</param>
        /// <param name="statusCode">SAML2Enum.StatusCode（最上位。Success・Requester・Responder・VersionMismatch）</param>
        /// <param name="secondLevelStatusCode">SAML2Enum.SecondLevelStatusCode?（2 段目。null なら書かない）</param>
        /// <param name="id">string（作った ID。s2 ＋暗号論的な乱数 160 ビットの 16 進の小文字 40 文字。2026/12/16 までは s2 ＋ 32 文字。#799）</param>
        /// <returns>SAMLResponse</returns>
        /// <remarks>
        /// 2 段目を渡されたときだけ、最上位の StatusCode の中に、入れ子の StatusCode を書く（SAML Core 2.0 §3.2.2.2。#794）。
        /// 2 段目は、エラーの詳しい理由を示すもので、**statusCode が Success のときは渡せない**（ArgumentException）。
        /// **2 段目を渡すときは、statusCode も最上位に置ける値（Requester・Responder・VersionMismatch）に限る**
        /// （Obsolete の AuthnFailed・UnknownPrincipal は ArgumentException。2 段目を渡さなければ、今までどおり書く）。
        /// 値の入れ方は、2 段目を受けない版と同じ。
        /// </remarks>
        public static XmlDocument CreateResponse(
            string issuer, string destination, string inResponseTo,
            SAML2Enum.StatusCode statusCode, SAML2Enum.SecondLevelStatusCode? secondLevelStatusCode, out string id)
        {
            if (secondLevelStatusCode.HasValue)
            {
                if (statusCode == SAML2Enum.StatusCode.Success)
                {
                    // 2 段目は、エラーの詳しい理由である
                    throw new ArgumentException(PublicExceptionMessage.ARGUMENT_INCORRECT, nameof(secondLevelStatusCode));
                }

                if (statusCode != SAML2Enum.StatusCode.Requester
                    && statusCode != SAML2Enum.StatusCode.Responder
                    && statusCode != SAML2Enum.StatusCode.VersionMismatch)
                {
                    // 最上位に置けない値（SAML Core 2.0 §3.2.2.2）を、新しい版では作らない
                    throw new ArgumentException(PublicExceptionMessage.ARGUMENT_INCORRECT, nameof(statusCode));
                }
            }

            // ID は s2 ＋暗号論的な乱数 160 ビット（SAML Core 2.0 §1.3.4。#799）
            id = SAML2Bindings.NewId();
            string xmlString = SAML2Const.ResponseTemplate;

            #region enum 2 string
            string urnStatusCodeString = SAML2Enum.EnumToString(statusCode);
            #endregion

            #region Replace
            // 固定値
            xmlString = xmlString.Replace("{UrnProtocol}", SAML2Const.UrnProtocol);
            xmlString = xmlString.Replace("{UrnAssertion}", SAML2Const.UrnAssertion);

            // 可変値
            // - 共通
            xmlString = xmlString.Replace("{ID}", id);
            xmlString = xmlString.Replace("{IssueInstant}", FormatConverter.ToW3cTimestamp(DateTime.UtcNow));

            // - Response固有
            xmlString = xmlString.Replace("{UrnStatusCode}", urnStatusCodeString);

            // 呼び出し側の値（issuer・destination・inResponseTo）は、文字列の置換では入れない（#700）。
            // 特殊な文字（引用符・<・&）で、署名する前の応答の構造が変わるため、読み込んだ後に DOM の API で入れる。
            xmlString = xmlString.Replace("{Issuer}", "");
            xmlString = xmlString.Replace("{Destination}", "");
            xmlString = xmlString.Replace("{InResponseTo}", "");

            // XmlDocument化
            XmlDocument xmlDoc = new XmlDocument();
            xmlDoc.PreserveWhitespace = false;
            xmlDoc.LoadXml(xmlString);

            // - 呼び出し側の値（DOM の API。特殊な文字もエスケープされる）
            SAML2Bindings.SetElementText(xmlDoc, SAML2Const.ElementIssuer, issuer);
            SAML2Bindings.SetAttributeValue(xmlDoc.DocumentElement, SAML2Const.AttrDestination, destination, false);
            SAML2Bindings.SetAttributeValue(xmlDoc.DocumentElement, SAML2Const.AttrInResponseTo, inResponseTo, true);

            // - 2 段目の状態コード（渡されたときだけ。最上位の StatusCode の中に入れ子で書く。#794）
            if (secondLevelStatusCode.HasValue)
            {
                XmlNode topLevel = xmlDoc.GetElementsByTagName(SAML2Const.ElementStatusCode, SAML2Const.UrnProtocol)[0];
                XmlElement secondLevel = xmlDoc.CreateElement(topLevel.Prefix, SAML2Const.ElementStatusCode, SAML2Const.UrnProtocol);
                secondLevel.SetAttribute(SAML2Const.AttrValue, SAML2Enum.EnumToString(secondLevelStatusCode.Value));
                topLevel.AppendChild(secondLevel);
            }
            #endregion

            return xmlDoc;
        }

        /// <summary>CreateAssertion</summary>
        /// <param name="inResponseTo">string</param>
        /// <param name="issuer">string</param>
        /// <param name="nameID">string</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="expiresFromSecond">double（Assertion の有効期間（秒）。**1 未満は ArgumentOutOfRangeException**。#800）</param>
        /// <param name="recipient">string</param>
        /// <param name="id">string（作った ID。s2 ＋暗号論的な乱数 160 ビットの 16 進の小文字 40 文字。2026/12/16 までは s2 ＋ 32 文字。#799）</param>
        /// <param name="rsa">RSA</param>
        /// <returns>SAMLAssertion</returns>
        /// <remarks>
        /// issuer・nameID・inResponseTo・recipient・Audience の値は、文字列の置換ではなく、読み込んだ後に DOM の API で入れる（#700）。
        /// **特殊な文字（引用符・&lt;・&amp;）を含む値も、構造を変えず、エスケープされて入る。**
        /// inResponseTo が null・空なら、InResponseTo 属性ごと省く（SAML 2.0 Core 3.2.2 で任意）。
        /// **RSA の鍵が 2048 ビットより短ければ ArgumentException**（SignedXml2.Create。NIST SP 800-131A Rev. 2 3 節 Table 2。#828）。
        /// </remarks>
        public static XmlDocument CreateAssertion(
            string inResponseTo, string issuer, string nameID,
            SAML2Enum.NameIDFormat nameIDFormat,
            SAML2Enum.AuthnContextClassRef authnContextClassRef,
            double expiresFromSecond, string recipient,
            out string id, RSA rsa = null)
        {
            return SAML2Bindings.CreateAssertionCore(inResponseTo, issuer, nameID, nameIDFormat,
                authnContextClassRef, expiresFromSecond, recipient, null, null, out id, rsa);
        }

        /// <summary>CreateAssertion（Audience を指定する版）</summary>
        /// <param name="inResponseTo">string</param>
        /// <param name="issuer">string</param>
        /// <param name="nameID">string</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="expiresFromSecond">double（Assertion の有効期間（秒）。**1 未満は ArgumentOutOfRangeException**。#800）</param>
        /// <param name="recipient">string（ACS URL。Recipient になる）</param>
        /// <param name="audience">string（Audience に入れる値。SP の entityID。null・空なら、従来どおり recipient）</param>
        /// <param name="id">string（作った ID。s2 ＋暗号論的な乱数 160 ビットの 16 進の小文字 40 文字。2026/12/16 までは s2 ＋ 32 文字。#799）</param>
        /// <param name="rsa">RSA</param>
        /// <returns>SAMLAssertion</returns>
        /// <remarks>
        /// 自由に利用できる（#693）。
        /// **Audience には、SP の一意の識別子（entityID）を入れる**（SAML Profiles 4.1.4.2）。
        /// 受けない版は、Audience に recipient（ACS URL）を入れる（従来の振る舞い）。
        /// 値は、XML を組み立てた後に要素の値として入れる（文字列の置換ではないので、特殊な文字もエスケープされる）。
        /// issuer・nameID・inResponseTo・recipient の値も同じ（#700。引用符・&lt;・&amp;を含む値も、構造を変えずに入る）。
        /// inResponseTo が null・空なら、InResponseTo 属性ごと省く（SAML 2.0 Core 3.2.2 で任意）。
        /// **RSA の鍵が 2048 ビットより短ければ ArgumentException**（SignedXml2.Create。NIST SP 800-131A Rev. 2 3 節 Table 2。#828）。
        /// </remarks>
        public static XmlDocument CreateAssertion(
            string inResponseTo, string issuer, string nameID,
            SAML2Enum.NameIDFormat nameIDFormat,
            SAML2Enum.AuthnContextClassRef authnContextClassRef,
            double expiresFromSecond, string recipient, string audience,
            out string id, RSA rsa = null)
        {
            return SAML2Bindings.CreateAssertionCore(inResponseTo, issuer, nameID, nameIDFormat,
                authnContextClassRef, expiresFromSecond, recipient, audience, null, out id, rsa);
        }

        /// <summary>CreateAssertion（Audience を指定し、AuthnInstant に認証した時刻を渡す版。#824）</summary>
        /// <param name="inResponseTo">string</param>
        /// <param name="issuer">string</param>
        /// <param name="nameID">string</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="expiresFromSecond">double（Assertion の有効期間（秒）。**1 未満は ArgumentOutOfRangeException**。#800）</param>
        /// <param name="recipient">string（ACS URL。Recipient になる）</param>
        /// <param name="audience">string（Audience に入れる値。SP の entityID。null・空なら、従来どおり recipient）</param>
        /// <param name="authnInstant">
        /// DateTime（利用者を認証した時刻。AuthnStatement の AuthnInstant になる。SAML Core 2.0 2.7.2）。
        /// DateTimeKind.Local は UTC に直し、Unspecified は UTC として扱う。**今より後の時刻は ArgumentOutOfRangeException**
        /// </param>
        /// <param name="id">string（作った ID。s2 ＋暗号論的な乱数 160 ビットの 16 進の小文字 40 文字。#799）</param>
        /// <param name="rsa">RSA</param>
        /// <returns>SAMLAssertion</returns>
        /// <remarks>
        /// 自由に利用できる。authnInstant のほかは、受けない版と同じ（remarks を参照）。
        /// **受けない版は、AuthnInstant に今の時刻（IssueInstant と同じ）を入れる**ので、IdP のセッションが古くても、SP には「今、認証した」と伝わる。
        /// SP が認証の古さで再認証を求める（OIDC の auth_time・max_age に当たる判定）なら、この版で、IdP のセッションを作った時刻を渡す。
        /// IssueInstant・NotBefore・NotOnOrAfter は、受けない版と同じく今の時刻から作る。
        /// **今より後の時刻は断る**（時計のずれの猶予は無い。SAML Core 2.7.2 が求めるものではなく、この部品の設計）。
        /// IdP を複数台で動かし、別の台の時計で記録した時刻を渡すなら、台の時計を合わせるか、今より後なら今に丸めてから渡す。
        /// 時刻は、ほかの時刻と同じく秒で切り捨てて書く。
        /// 既定値付きの引数ではなく版を足したのは、受けない版に対してビルドした DLL を壊さないため（#823 と同じ）。
        /// </remarks>
        public static XmlDocument CreateAssertion(
            string inResponseTo, string issuer, string nameID,
            SAML2Enum.NameIDFormat nameIDFormat,
            SAML2Enum.AuthnContextClassRef authnContextClassRef,
            double expiresFromSecond, string recipient, string audience,
            DateTime authnInstant, out string id, RSA rsa = null)
        {
            return SAML2Bindings.CreateAssertionCore(inResponseTo, issuer, nameID, nameIDFormat,
                authnContextClassRef, expiresFromSecond, recipient, audience, authnInstant, out id, rsa);
        }

        /// <summary>CreateAssertion の本体</summary>
        /// <param name="inResponseTo">string</param>
        /// <param name="issuer">string</param>
        /// <param name="nameID">string</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="expiresFromSecond">double（Assertion の有効期間（秒）。**1 未満は ArgumentOutOfRangeException**。#800）</param>
        /// <param name="recipient">string</param>
        /// <param name="audience">string（null・空なら recipient）</param>
        /// <param name="authnInstant">DateTime?（認証した時刻。null なら今の時刻。今より後は ArgumentOutOfRangeException。#824）</param>
        /// <param name="id">string（作った ID。s2 ＋暗号論的な乱数 160 ビットの 16 進の小文字 40 文字。2026/12/16 までは s2 ＋ 32 文字。#799）</param>
        /// <param name="rsa">RSA</param>
        /// <returns>SAMLAssertion</returns>
        /// <remarks>
        /// issuer・nameID・inResponseTo・recipient・Audience の値は、文字列の置換ではなく、読み込んだ後に DOM の API で入れる（#700）。
        /// **特殊な文字（引用符・&lt;・&amp;）を含む値も、構造を変えず、エスケープされて入る。**
        /// inResponseTo が null・空なら、InResponseTo 属性ごと省く（SAML 2.0 Core 3.2.2 で任意）。
        /// </remarks>
        private static XmlDocument CreateAssertionCore(
            string inResponseTo, string issuer, string nameID,
            SAML2Enum.NameIDFormat nameIDFormat,
            SAML2Enum.AuthnContextClassRef authnContextClassRef,
            double expiresFromSecond, string recipient, string audience,
            DateTime? authnInstant, out string id, RSA rsa)
        {
            // **有効期間は 1 秒以上**（SAML Core 2.0 §2.5.1.2：NotBefore は NotOnOrAfter より前でなければならない。#800）。
            //   時刻は秒で切り捨てて書くので、1 秒未満なら同じ時刻、負なら NotOnOrAfter が前になる。NaN も断る（比べると false）
            if (!(expiresFromSecond >= 1))
            {
                throw new ArgumentOutOfRangeException(nameof(expiresFromSecond), expiresFromSecond, PublicExceptionMessage.ARGUMENT_INCORRECT);
            }

            DateTime now = DateTime.UtcNow;
            DateTime authnInstantUtc = now;

            if (authnInstant.HasValue)
            {
                // Local は UTC に直し、Unspecified は UTC として扱う（#824）
                authnInstantUtc = (authnInstant.Value.Kind == DateTimeKind.Local)
                    ? authnInstant.Value.ToUniversalTime() : DateTime.SpecifyKind(authnInstant.Value, DateTimeKind.Utc);

                // 認証は済んだもの。今より後の時刻は、SP の認証の古さの判定を狂わせる（SAML Core 2.0 2.7.2。#824）
                if (authnInstantUtc > now)
                {
                    throw new ArgumentOutOfRangeException(nameof(authnInstant), authnInstant.Value, PublicExceptionMessage.ARGUMENT_INCORRECT);
                }
            }

            // ID は s2 ＋暗号論的な乱数 160 ビット（SAML Core 2.0 §1.3.4。#799）
            id = SAML2Bindings.NewId();
            string xmlString = SAML2Const.AssertionTemplate;

            #region enum 2 string
            string urnNameIDFormatString = SAML2Enum.EnumToString(nameIDFormat);
            string urnAuthnContextClassRefString = SAML2Enum.EnumToString(authnContextClassRef);
            #endregion

            #region Replace
            // 固定値
            xmlString = xmlString.Replace("{UrnProtocol}", SAML2Const.UrnProtocol);
            xmlString = xmlString.Replace("{UrnAssertion}", SAML2Const.UrnAssertion);
            xmlString = xmlString.Replace("{UrnMethod}", SAML2Const.UrnMethodBearer);

            // 可変値
            // - ID
            xmlString = xmlString.Replace("{ID}", id);

            // - 認証関連
            xmlString = xmlString.Replace("{UrnNameIDFormat}", urnNameIDFormatString);
            xmlString = xmlString.Replace("{UrnAuthnContextClassRef}", urnAuthnContextClassRefString);

            // - 時間関連
            string utcNow = FormatConverter.ToW3cTimestamp(now);
            xmlString = xmlString.Replace("{IssueInstant}", utcNow);
            // AuthnInstant は認証した時刻（渡されなければ今の時刻。SAML Core 2.0 2.7.2。#824）
            xmlString = xmlString.Replace("{AuthnInstant}", FormatConverter.ToW3cTimestamp(authnInstantUtc));
            xmlString = xmlString.Replace("{NotBefore}", utcNow);

            string utcExpires = FormatConverter.ToW3cTimestamp(now.AddSeconds(expiresFromSecond));
            xmlString = xmlString.Replace("{NotOnOrAfter}", utcExpires);

            // 呼び出し側の値（inResponseTo・issuer・nameID・recipient・audience）は、文字列の置換では入れない（#700）。
            // 特殊な文字（引用符・<・&）で、署名する前のアサーションの構造が変わるため、読み込んだ後に DOM の API で入れる。
            xmlString = xmlString.Replace("{InResponseTo}", "");
            xmlString = xmlString.Replace("{Issuer}", "");
            xmlString = xmlString.Replace("{NameID}", "");
            xmlString = xmlString.Replace("{Recipient}", "");
            xmlString = xmlString.Replace("{Audience}", "");

            // XmlDocument化
            XmlDocument xmlDoc = new XmlDocument();
            xmlDoc.PreserveWhitespace = false;
            xmlDoc.LoadXml(xmlString);

            // - 呼び出し側の値（DOM の API。特殊な文字もエスケープされる）。署名の前に入れる
            SAML2Bindings.SetElementText(xmlDoc, SAML2Const.ElementIssuer, issuer);
            SAML2Bindings.SetElementText(xmlDoc, SAML2Const.ElementNameID, nameID);

            XmlNode confirmationData = xmlDoc.GetElementsByTagName(
                SAML2Const.ElementSubjectConfirmationData, SAML2Const.UrnAssertion)[0];
            SAML2Bindings.SetAttributeValue(confirmationData, SAML2Const.AttrInResponseTo, inResponseTo, true);
            SAML2Bindings.SetAttributeValue(confirmationData, SAML2Const.AttrRecipient, recipient, false);

            // - Audience（SP の entityID。SAML Profiles 4.1.4.2。#693）
            //   audience を指定しなければ、従来どおり recipient（recipientのFQDNまでらしい）
            SAML2Bindings.SetElementText(xmlDoc, SAML2Const.ElementAudience,
                string.IsNullOrEmpty(audience) ? recipient : audience);
            #endregion

            #region Sign
            if (rsa != null)
            {
                SignedXml2 signedXml2 = new SignedXml2(rsa);
                xmlDoc = signedXml2.Create(xmlDoc, id);
            }
            #endregion

            return xmlDoc;
        }

        /// <summary>要素の値として入れる（特殊な文字もエスケープされる。#700）</summary>
        /// <param name="xmlDoc">XmlDocument（SAML の名前空間の要素を 1 つ持つ）</param>
        /// <param name="elementName">string（要素名。saml の名前空間）</param>
        /// <param name="value">string（null は空として扱う）</param>
        private static void SetElementText(XmlDocument xmlDoc, string elementName, string value)
        {
            xmlDoc.GetElementsByTagName(elementName, SAML2Const.UrnAssertion)[0].InnerText = value ?? "";
        }

        /// <summary>属性の値として入れる（特殊な文字もエスケープされる。#700）</summary>
        /// <param name="node">XmlNode（要素）</param>
        /// <param name="attributeName">string</param>
        /// <param name="value">string（null は空として扱う）</param>
        /// <param name="omitIfEmpty">bool（true なら、null・空のとき、属性ごと省く）</param>
        private static void SetAttributeValue(XmlNode node, string attributeName, string value, bool omitIfEmpty)
        {
            XmlElement element = (XmlElement)node;
            if (omitIfEmpty && string.IsNullOrEmpty(value))
            {
                element.RemoveAttribute(attributeName);
            }
            else
            {
                element.SetAttribute(attributeName, value ?? "");
            }
        }

        /// <summary>メタデータの cacheDuration の既定（1 時間。#793）</summary>
        /// <remarks>SAML2Metadata.CacheLifetime（SP の側のキャッシュ）の既定と同じ長さ。**既定値どうしが同じだけで、連動はしない**（CacheLifetime を変えても、この値は変わらない。SP の側は、この値と CacheLifetime の短い方で取り直す。#802）。</remarks>
        public static readonly TimeSpan DefaultMetadataCacheDuration = TimeSpan.FromHours(1);

        /// <summary>CreateMetadata</summary>
        /// <param name="entityID">string</param>
        /// <param name="pemString">string</param>
        /// <param name="nameIDFormats">SAML2Enum.NameIDFormat[]</param>
        /// <param name="saml2RequestEndpoint_Redirect">string</param>
        /// <param name="saml2RequestEndpoint_Post">string</param>
        /// <returns>SAMLMetadata</returns>
        /// <remarks>
        /// entityID・pemString・SSO の口の URL は、文字列の置換ではなく、読み込んだ後に DOM の API で入れる（#787）。
        /// **特殊な文字（&amp;・&lt;・引用符）を含む値も、構造を変えず、エスケープされて入る。**
        /// #787 の前は文字列の置換で入れたので、クエリ文字列の &amp; を含む URL で XmlException になった。
        ///
        /// **根の EntityDescriptor に cacheDuration="PT1H"（DefaultMetadataCacheDuration）を入れる**
        /// （SAML Metadata 2.0 2.3.2：根の要素は validUntil か cacheDuration を持たなければならない）。
        /// 2026/12/13 までは、どちらも入れていなかった（#793）。長さを変えるなら、cacheDuration を受ける版を使う。
        /// </remarks>
        public static XmlDocument CreateMetadata(
            string entityID, string pemString,
            SAML2Enum.NameIDFormat[] nameIDFormats,
            string saml2RequestEndpoint_Redirect,
            string saml2RequestEndpoint_Post)
        {
            return SAML2Bindings.CreateMetadata(entityID, pemString, nameIDFormats,
                saml2RequestEndpoint_Redirect, saml2RequestEndpoint_Post, SAML2Bindings.DefaultMetadataCacheDuration);
        }

        /// <summary>CreateMetadata（cacheDuration を受ける版）</summary>
        /// <param name="entityID">string</param>
        /// <param name="pemString">string</param>
        /// <param name="nameIDFormats">SAML2Enum.NameIDFormat[]</param>
        /// <param name="saml2RequestEndpoint_Redirect">string</param>
        /// <param name="saml2RequestEndpoint_Post">string</param>
        /// <param name="cacheDuration">
        /// TimeSpan（読んだ側がメタデータを保持してよい期間。根の EntityDescriptor の cacheDuration（xs:duration）になる。
        /// **0 以下は ArgumentOutOfRangeException**）
        /// </param>
        /// <returns>SAMLMetadata</returns>
        /// <remarks>
        /// 自由に利用できる（#793）。cacheDuration のほかは、受けない版と同じ。
        ///
        /// - SAML Metadata 2.0 2.3.2：根の要素は validUntil か cacheDuration を持たなければならない。こちらは cacheDuration を入れる
        /// - **鍵の入れ替え（AppendSigningCertificates）の間は、短くするとよい**。読む側が長く保持するほど、新しい鍵を読むのが遅れる
        /// - Open棟梁 の SP の側（SAML2Metadata）は、cacheDuration と SAML2Metadata.CacheLifetime（既定 1 時間）の短い方で取り直す（#802）
        /// </remarks>
        public static XmlDocument CreateMetadata(
            string entityID, string pemString,
            SAML2Enum.NameIDFormat[] nameIDFormats,
            string saml2RequestEndpoint_Redirect,
            string saml2RequestEndpoint_Post,
            TimeSpan cacheDuration)
        {
            if (cacheDuration <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(cacheDuration), cacheDuration, PublicExceptionMessage.ARGUMENT_INCORRECT);
            }

            string xmlString = SAML2Const.MetadataTemplate;

            #region enum 2 string
            List<string> urnNameIDFormatsString = new List<string>();
            foreach (SAML2Enum.NameIDFormat nameIDFormat in nameIDFormats)
            {
                urnNameIDFormatsString.Add(SAML2Enum.EnumToString(nameIDFormat));
            }
            #endregion

            #region Replace
            // 固定値
            xmlString = xmlString.Replace("{UrnMetadata}", SAML2Const.UrnMetadata);
            xmlString = xmlString.Replace("{UrnProtocolSupportEnumeration}", SAML2Const.UrnProtocol);
            xmlString = xmlString.Replace("{SingleSignOnServiceRedirect}", SAML2Const.UrnBindingsRedirect);
            xmlString = xmlString.Replace("{SingleSignOnServicePost}", SAML2Const.UrnBindingsPost);

            // 可変値
            xmlString = xmlString.Replace("{WantAuthnRequestsSigned}", "true");
            //xmlString = xmlString.Replace("{UrnNameIDFormat}", urnNameIDFormatString);

            // 呼び出し側の値（entityID・証明書・SSO の口の URL）は、文字列の置換では入れない（#787）。
            // 読み込んだ後に DOM の API で入れる（特殊な文字もエスケープされる）。
            xmlString = xmlString.Replace("{EntityID}", "");
            xmlString = xmlString.Replace("{X509CertificatePemString}", "");
            xmlString = xmlString.Replace("{SingleSignOnServiceRedirectLocation}", "");
            xmlString = xmlString.Replace("{SingleSignOnServicePostLocation}", "");

            // XmlDocument化
            XmlDocument xmlDoc = new XmlDocument();
            xmlDoc.PreserveWhitespace = false;
            xmlDoc.LoadXml(xmlString);

            // - 呼び出し側の値（DOM の API。#787）
            SAML2Bindings.SetAttributeValue(xmlDoc.DocumentElement, SAML2Const.AttrEntityID, entityID, false);
            // 根の要素の cacheDuration（Metadata 2.3.2。xs:duration の形。1 時間なら PT1H。#793）
            SAML2Bindings.SetAttributeValue(xmlDoc.DocumentElement, SAML2Const.AttrCacheDuration, XmlConvert.ToString(cacheDuration), false);
            xmlDoc.GetElementsByTagName("X509Certificate", SAML2Const.UrnDSig)[0].InnerText = pemString ?? "";
            XmlNodeList ssoNodes = xmlDoc.GetElementsByTagName("SingleSignOnService", SAML2Const.UrnMetadata);
            // テンプレートの順：Redirect、POST
            SAML2Bindings.SetAttributeValue(ssoNodes[0], SAML2Const.AttrLocation, saml2RequestEndpoint_Redirect, false);
            SAML2Bindings.SetAttributeValue(ssoNodes[1], SAML2Const.AttrLocation, saml2RequestEndpoint_Post, false);

            #endregion

            #region Append
            // 以下は可変要素
            XmlNode newNode = null;
            XmlNode rootNode = xmlDoc.GetElementsByTagName(SAML2Const.PrefixMetadata + ":" + SAML2Const.ElementIDPSSODescriptor)[0];
            // NameIDFormat
            foreach (string text in urnNameIDFormatsString)
            {
                newNode = xmlDoc.CreateNode(
                    XmlNodeType.Element,
                    SAML2Const.PrefixMetadata, SAML2Const.ElementNameIDFormat,
                    SAML2Const.UrnMetadata);
                // 空のxmlns属性 出力問題の抑止

                newNode.InnerText = text;
                rootNode.AppendChild(newNode);
            }
            #endregion

            return xmlDoc;
        }

        /// <summary>メタデータに、署名用の証明書（KeyDescriptor use="signing"）を書き足す（設定を読む版）</summary>
        /// <param name="metadata">XmlDocument（CreateMetadata の戻り）</param>
        /// <returns>書き足した本数</returns>
        /// <remarks>
        /// 自由に利用できる。CmnServerParams.PreviousSigningCerFilePaths（*.cer。空白・カンマ・タブ区切り）を、書いた順に並べる。
        /// 設定が空なら何もしない（0 を返す）。
        ///
        /// 読めないファイルは飛ばす（汎用認証サイトの従来の扱い。退役させる途中の証明書のために、
        /// メタデータそのものが出せなくなる方が困るため）。並べた本数は戻り値で確かめられる。
        /// </remarks>
        public static int AppendSigningCertificates(XmlDocument metadata)
        {
            if (metadata == null)
            {
                throw new ArgumentNullException(nameof(metadata));
            }

            string paths = CmnServerParams.PreviousSigningCerFilePaths;

            if (string.IsNullOrEmpty(paths))
            {
                return 0;
            }

            List<string> certificates = new List<string>();

            foreach (string path in paths.Split(
                new char[] { ' ', ',', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    certificates.Add(PrivacyEnhancedMail.GetBase64StringFromPemFilePath(
                        path, PrivacyEnhancedMail.RFC7468Label.Certificate));
                }
                catch (Exception)
                {
                    // 読めないものは飛ばす（remarks）。
                }
            }

            return SAML2Bindings.AppendSigningCertificates(metadata, certificates);
        }

        /// <summary>メタデータに、署名用の証明書（KeyDescriptor use="signing"）を書き足す</summary>
        /// <param name="metadata">XmlDocument（CreateMetadata の戻り）</param>
        /// <param name="certificates">証明書（base64 の DER）の並び。空のものは飛ばす</param>
        /// <returns>書き足した本数</returns>
        /// <remarks>
        /// 自由に利用できる。SAML2Metadata.GetSigningKeys（複数の署名用の証明書を読む）の対である
        /// （汎用認証サイトから移した。#634）。
        ///
        /// CreateMetadata は証明書を 1 本しか受けない。鍵を入れ替える（ロールオーバーする）とき、
        /// 1 本しか広告していないと、メタデータをキャッシュしている SP が、入れ替えた瞬間に検証できなくなる。
        /// そこで、新旧の証明書を並べて広告する。
        ///
        /// 1 本目（CreateMetadata で入れた、いまの鍵）の KeyDescriptor を複製し、証明書だけを差し替えて、
        /// 渡された順に、1 本目の後ろへ並べる。どの証明書を並べるか（ファイルの場所など）は、呼び出し側で決める。
        /// </remarks>
        public static int AppendSigningCertificates(XmlDocument metadata, IEnumerable<string> certificates)
        {
            if (metadata == null)
            {
                throw new ArgumentNullException(nameof(metadata));
            }

            if (certificates == null)
            {
                return 0;
            }

            XmlNamespaceManager ns = new XmlNamespaceManager(metadata.NameTable);
            ns.AddNamespace(SAML2Const.PrefixMetadata, SAML2Const.UrnMetadata);
            ns.AddNamespace(SAML2Const.PrefixDSig, SAML2Const.UrnDSig);

            // 1 本目の署名用の KeyDescriptor を複製元にする。
            XmlNode signing = null;

            foreach (XmlNode key in metadata.SelectNodes(SAML2Const.XPathKeyDescriptorInMetadata, ns))
            {
                XmlAttribute use = key.Attributes[SAML2Const.AttrUse];

                if (use != null && use.Value == SAML2Const.KeyUseSigning)
                {
                    signing = key;
                    break;
                }
            }

            if (signing == null || signing.ParentNode == null)
            {
                throw new ArgumentException(PublicExceptionMessage.ARGUMENT_INCORRECT, nameof(metadata));
            }

            int added = 0;
            XmlNode last = signing;

            foreach (string certificate in certificates)
            {
                if (string.IsNullOrEmpty(certificate))
                {
                    continue;
                }

                XmlNode clone = signing.CloneNode(true);
                XmlNode cer = clone.SelectSingleNode(SAML2Const.XPathX509CertificateInKeyDescriptor, ns);
                cer.InnerText = certificate;

                signing.ParentNode.InsertAfter(clone, last);
                last = clone;
                added++;
            }

            return added;
        }

        #endregion

        #region 要求を読む

        /// <summary>GetIssuerInRequest</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>Issuer</returns>
        public static string GetIssuerInRequest(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            XmlNode iss = xmlDoc.SelectSingleNode(
                SAML2Const.XPathIssuerInRequest, samlNsMgr);

            if (iss == null)
            {
                return "";
            }
            else
            {
                return iss.InnerText.Trim();
            }
        }

        /// <summary>GetNameIDPolicyFormatInRequest</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>NameIDPolicy - Format</returns>
        public static string GetNameIDPolicyFormatInRequest(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            return XmlLib.GetAttributeByXPath(
                xmlDoc, SAML2Const.XPathNameIDPolicyInRequest, SAML2Const.AttrFormat, samlNsMgr);
        }

        /// <summary>GetProtocolBindingInRequest</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>ProtocolBinding</returns>
        public static string GetProtocolBindingInRequest(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            return XmlLib.GetAttributeByXPath(
                xmlDoc, SAML2Const.XPathRequest, SAML2Const.AttrProtocolBinding, samlNsMgr);
        }

        /// <summary>GetAssertionConsumerServiceURLInRequest</summary>
        /// <param name="xmlDoc">XmlDocument</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>AssertionConsumerServiceURL</returns>
        public static string GetAssertionConsumerServiceURLInRequest(
            XmlDocument xmlDoc, XmlNamespaceManager samlNsMgr)
        {
            return XmlLib.GetAttributeByXPath(
                xmlDoc, SAML2Const.XPathRequest, SAML2Const.AttrAssertionConsumerServiceURL, samlNsMgr);
        }

        #endregion
    }
}
