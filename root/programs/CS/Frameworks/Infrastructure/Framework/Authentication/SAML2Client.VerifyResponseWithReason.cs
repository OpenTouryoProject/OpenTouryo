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
//* クラス名        ：SAML2Client（VerifyResponseWithReason）
//* クラス日本語名  ：SAML2Client（ライブラリ）の応答の検証（理由を返す版。#634）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（SAML2Client.cs から処理区分ごとに分割した）
//*  2026/10/22  玄人 幸道         NotOnOrAfter が読めなければ Expired で断るようにした（読めない方を無視して通していた）。
//*                                Pick を bool 版と共有するため、null を空文字にしない形にした
//*  2026/10/22  玄人 幸道         StringExtractor.GetParameterFromQueryString（Obsolete）を UriOperator に置き換えた
//*  2026/11/05  玄人 幸道         SigAlg を、VerifyRedirect と同じ読み方（SAML2Bindings.TryReadRedirectParameters）で読む（#649）
//*  2026/11/14  玄人 幸道         Audience を SP の entityID と照合する版を追加し、設定を読む版は SpRp_Saml2SpEntityId が在ればそれを使う。
//*                                Audience は、すべての AudienceRestriction に entityID が在ることを見る（SAML Profiles 4.1.4.2・Core 2.5.1.4）。
//*                                entityID を与えなければ、従来どおり Audience を ACS URL と照合する（振る舞いは変えていない。#693）
//*  2026/11/14  玄人 幸道         entityID との照合を、Audience の 1 つとの比較にした（構造の確かめが Audience を 1 つに限るので、
//*                                すべての AudienceRestriction を見る照合は届かなかった。#693 のレビュー）
//*  2026/12/01  玄人 幸道         NotBefore（Conditions と SubjectConfirmationData の遅い方）を、時計のずれの許容幅（CmnJwtToken.ClockSkewSeconds）を見て確かめるようにした（理由は NotYetValid。#733）
//*  2026/12/10  玄人 幸道         Response に署名が無ければ、Response の直下の Assertion の署名を確かめるようにした（SAML 2.0 Profiles 4.1.4.3・4.1.4.5）。
//*                                そのときは、Issuer・InResponseTo を署名した Assertion から採る（#769）
//*  2026/12/11  玄人 幸道         応答の XML を、DTD を処理せずに読むようにした（DTD を含む応答は Unreadable。#770）
//*  2026/12/11  玄人 幸道         Response の Issuer が無い応答を、Assertion の Issuer で照合して通すことを remarks に書いた（#777）
//*  2026/12/13  玄人 幸道         署名した応答（Response を署名した POST・Redirect）の Destination を、expectedAcsUrl と照合するようにした。
//*                                無い・空も断る（DestinationMismatch。SAML Bindings 3.5.5.2・3.4.5.2）。Assertion だけを署名した応答では照合しない（#792）
//*  2026/12/13  玄人 幸道         2 段目の状態コード（NoPassive など）を読み、結果に入れるようにした（判定は変えない。#794）
//*  2026/12/15  玄人 幸道         照合する SubjectConfirmation が bearer でなければ断り（NotBearer。SAML Profiles 4.1.4.2・4.1.4.3）、
//*                                Conditions に評価できない条件が在れば断る（ConditionIndeterminate。SAML Core 2.5.1.1。#798）
//*  2026/12/16  玄人 幸道         POST の応答の XML 署名も、sigAlgs（既定は rsa-sha256・384・512）で受ける方式を限るようにした（以前は rsa-sha1 も受けた。#822）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Xml;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Xml;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>SAML2Client（ライブラリ）の応答の検証（理由を返す版。#634）</summary>
    public partial class SAML2Client
    {
        #region 設定を読む版

        /// <summary>VerifyResponseWithReason（理由を返す応答の検証。相手と自分の値を設定から読む）</summary>
        /// <param name="queryString">string（Redirect Binding のときのクエリ文字列。POST なら null か空文字）</param>
        /// <param name="samlResponse">string（POST Binding のときの SAMLResponse）</param>
        /// <param name="expectedInResponseTo">string（送った AuthnRequest の ID。空なら照合しない）</param>
        /// <param name="relayState">string（受け取った RelayState）</param>
        /// <param name="expectedRelayState">string（送った state。空なら照合しない）</param>
        /// <returns>SAML2VerifyResult</returns>
        /// <remarks>
        /// 自由に利用できる。相手が 1 つの配備向け。設定から次を読む。
        ///
        /// | 引数 | 設定 |
        /// |---|---|
        /// | 署名を検証する鍵 | CmnClientParams.RsaCerFilePath（SpRp_RsaCerFilePath。VerifyResponse と同じ） |
        /// | 期待する Issuer | CmnClientParams.SpRp_Saml2EntityId |
        /// | 自分（SP）の entityID | CmnClientParams.SpRp_Saml2SpEntityId（**在れば Audience に照合する**。#693） |
        /// | 自分の ACS URL | CmnClientParams.SpRp_Saml2AcsUri（Recipient と、署名した応答の Destination に照合する（#792）。**SpRp_Saml2SpEntityId が空なら、Audience にも照合する**（従来）。空なら照合しない） |
        ///
        /// SpRp_RsaCerFilePath が空なら、鍵が無いものとして NoKey を返す。
        /// メタデータの鍵（ロールオーバー中は複数）で検証するなら、
        /// SAML2Metadata.GetAsync() の GetSigningKeys() を、鍵を受ける版に渡す。
        /// </remarks>
        public static SAML2VerifyResult VerifyResponseWithReason(
            string queryString, string samlResponse,
            string expectedInResponseTo, string relayState, string expectedRelayState)
        {
            List<RSA> keys = new List<RSA>();
            string cerFilePath = CmnClientParams.RsaCerFilePath;

            if (!string.IsNullOrEmpty(cerFilePath))
            {
                keys.Add(new DigitalSignX509(cerFilePath, "", HashAlgorithmName.SHA256).X509Certificate.GetRSAPublicKey());
            }

            // **SP の entityID が在れば、Audience はそれと照合する**（空なら従来どおり ACS URL と。#693）
            return SAML2Client.VerifyResponseWithReason(queryString, samlResponse, keys,
                CmnClientParams.SpRp_Saml2EntityId, CmnClientParams.SpRp_Saml2SpEntityId, CmnClientParams.SpRp_Saml2AcsUri,
                expectedInResponseTo, relayState, expectedRelayState, null);
        }

        #endregion

        #region 引数（鍵・期待値）で受ける版

        /// <summary>VerifyResponseWithReason（理由を返す応答の検証）</summary>
        /// <param name="queryString">string（Redirect Binding のときのクエリ文字列。POST なら null か空文字）</param>
        /// <param name="samlResponse">string（POST Binding のときの SAMLResponse）</param>
        /// <param name="rsaKeys">IEnumerable（署名を検証する相手の鍵。ロールオーバー中は複数。SAML2Metadata.GetSigningKeys）</param>
        /// <param name="expectedIssuer">string（期待する Issuer＝相手の entityID）</param>
        /// <param name="expectedAcsUrl">string（自分の ACS URL。Audience・Recipient・Destination に照合する。空なら照合しない）</param>
        /// <param name="expectedInResponseTo">string（送った AuthnRequest の ID。空なら照合しない）</param>
        /// <param name="relayState">string（受け取った RelayState）</param>
        /// <param name="expectedRelayState">string（送った state。空なら照合しない）</param>
        /// <param name="sigAlgs">string[]（受け入れる署名の方式。Redirect の SigAlg と、POST の XML 署名の SignatureMethod（#822）。null なら SHA256 / 384 / 512）</param>
        /// <returns>SAML2VerifyResult</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// VerifyResponse は bool しか返さず、落ちた理由が分からない（#634 の C-3）。
        /// こちらは確かめた項目ごとの結果と、判定の理由を返す。
        /// 判定の中身（署名・スキーマ・食い違い・期限・StatusCode）は VerifyResponse と同じで、
        /// それに Issuer / Audience / Recipient / InResponseTo / RelayState の照合を足している。
        ///
        /// - 鍵が複数なら、署名が通るまで順に試す（SAML2 の署名には kid に当たるものが無い）
        /// - **POST の応答は、Response の署名を確かめる。Response に署名が無ければ、Response の直下の Assertion の署名を確かめる**
        ///   （SAML 2.0 Profiles 4.1.4.3・4.1.4.5。2026/12/10 までは、Assertion だけを署名した応答を SignatureInvalid で断っていた。#769）。
        ///   Assertion だけを署名した応答では、Issuer・InResponseTo を Assertion から採る（Response の値は署名されていない）
        /// - **Response の Issuer は任意**（SAML 2.0 Core 3.2.2・Profiles 4.1.4.2）。無ければ Assertion の Issuer で照合する。
        ///   両方に在って食い違えば Conflicted（2026/12/11 までは、Response の Issuer が無い応答を SignatureInvalid で断っていた。#777）
        /// - Redirect の SigAlg は sigAlgs から選ぶ（SAML2Bindings.VerifyRedirect の RSA の版）
        /// - **POST の XML 署名の方式（SignatureMethod・DigestMethod）も sigAlgs で限る**（SAML2Bindings.VerifyPost。#822）。
        ///   2026/12/16 までは、POST の署名は方式を限らず、rsa-sha1・sha1 も受けていた
        /// - 外から来た値なので、読めなくても例外にせず、結果を返す
        /// - **DTD（&lt;!DOCTYPE ...&gt;）を含む応答は、読めないもの（Unreadable）として断る**（DTD を処理しない。
        ///   2026/12/11 までは処理し、実体を .NET の上限まで展開していた。#770）
        /// - **認証の判断には IsValid だけを使うこと**
        /// - **署名した応答（Response を署名した POST の応答・Redirect の応答）は、Destination を expectedAcsUrl と照合する。
        ///   Destination が無い・空でも断る**（DestinationMismatch。SAML Bindings 3.5.5.2・3.4.5.2：署名したメッセージは
        ///   Destination を含めなければならず、受けた側は受けた場所と一致することを確かめなければならない）。
        ///   **Assertion だけを署名した応答では照合しない**（Destination は署名の外にあり、替えも消しもできる。
        ///   宛先の取り違えは、署名した Assertion の Recipient の照合が断る）。expectedAcsUrl が空なら照合しない。
        ///   2026/12/13 までは Destination を読まず、別の SP の ACS URL にして署名し直した応答も通していた（#792）
        ///
        /// **Audience を ACS URL と照合する**（従来の照合。仕様は SP の entityID。SAML Profiles 4.1.4.2）。
        /// SP の entityID と照合するなら、expectedSpEntityId を受ける版を使う（#693）。
        /// </remarks>
        public static SAML2VerifyResult VerifyResponseWithReason(
            string queryString, string samlResponse, IEnumerable<RSA> rsaKeys,
            string expectedIssuer, string expectedAcsUrl, string expectedInResponseTo,
            string relayState, string expectedRelayState, string[] sigAlgs = null)
        {
            return SAML2Client.VerifyResponseWithReason(queryString, samlResponse, rsaKeys,
                expectedIssuer, null, expectedAcsUrl, expectedInResponseTo,
                relayState, expectedRelayState, sigAlgs);
        }

        /// <summary>VerifyResponseWithReason（理由を返す応答の検証。Audience を SP の entityID と照合する版）</summary>
        /// <param name="queryString">string（Redirect Binding のときのクエリ文字列。POST なら null か空文字）</param>
        /// <param name="samlResponse">string（POST Binding のときの SAMLResponse）</param>
        /// <param name="rsaKeys">IEnumerable（署名を検証する相手の鍵。ロールオーバー中は複数。SAML2Metadata.GetSigningKeys）</param>
        /// <param name="expectedIssuer">string（期待する Issuer＝相手の entityID）</param>
        /// <param name="expectedSpEntityId">
        /// string（自分（SP）の entityID。Audience に照合する。**null・空なら、従来どおり Audience を expectedAcsUrl と照合する**）
        /// </param>
        /// <param name="expectedAcsUrl">string（自分の ACS URL。Recipient・Destination（署名した応答のとき。#792）に照合する。空なら照合しない）</param>
        /// <param name="expectedInResponseTo">string（送った AuthnRequest の ID。空なら照合しない）</param>
        /// <param name="relayState">string（受け取った RelayState）</param>
        /// <param name="expectedRelayState">string（送った state。空なら照合しない）</param>
        /// <param name="sigAlgs">string[]（受け入れる署名の方式。Redirect の SigAlg と、POST の XML 署名の SignatureMethod（#822）。null なら SHA256 / 384 / 512）</param>
        /// <returns>SAML2VerifyResult</returns>
        /// <remarks>
        /// 自由に利用できる（#693）。判定は、expectedSpEntityId を受けない版と同じで、Audience の照合だけが違う。
        ///
        /// - **Audience には、SP の一意の識別子（entityID）が入る**（SAML Profiles 4.1.4.2）。
        ///   **Audience と entityID を、完全一致で比べる**（大文字・小文字を区別する。SAML Core 1.3.1 の文字列の比較に合わせる）。
        ///   **構造の確かめ（SAML2Bindings.VerifyByXPath）が Audience をちょうど 1 つに限るので、その 1 つと比べる。**
        ///   仕様は AudienceRestriction も Audience も複数を許す（SAML Core 2.5.1.4）。複数を受けるように広げるなら、
        ///   すべての AudienceRestriction に entityID が在ることを見る照合に替える（SAML2Bindings.GetAudiencesInAssertion で読める）
        /// - expectedSpEntityId が null・空なら、従来どおり（最初の Audience を expectedAcsUrl と照合する）。
        ///   ACS URL を Audience に入れる IdP（汎用認証サイト）と通るため
        /// - sigAlgs は省略できない（null を渡せば既定）。省略できる引数にすると、従来の版の呼び出しと区別できなくなるため
        /// </remarks>
        public static SAML2VerifyResult VerifyResponseWithReason(
            string queryString, string samlResponse, IEnumerable<RSA> rsaKeys,
            string expectedIssuer, string expectedSpEntityId, string expectedAcsUrl, string expectedInResponseTo,
            string relayState, string expectedRelayState, string[] sigAlgs)
        {
            SAML2VerifyResult ret = new SAML2VerifyResult();

            ret.IsRedirect = !string.IsNullOrEmpty(queryString);
            ret.RelayState = relayState ?? "";
            ret.RelayStateMatched = string.IsNullOrEmpty(expectedRelayState)
                ? (bool?)null : (relayState == expectedRelayState);

            if (!ret.IsRedirect && string.IsNullOrEmpty(samlResponse))
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.NoResponse, "There is no SAMLResponse.");
            }

            List<RSA> keys = new List<RSA>();
            if (rsaKeys != null)
            {
                foreach (RSA rsa in rsaKeys)
                {
                    if (rsa != null) keys.Add(rsa);
                }
            }

            if (keys.Count == 0)
            {
                // 鍵が無ければ検証できない。通してはならない。
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.NoKey, "There is no key to verify the signature.");
            }

            #region 準備（読めるところまで読む）

            string decodeSaml = "";
            XmlDocument samlResponse2 = null;
            XmlNamespaceManager samlNsMgr = null;

            try
            {
                if (ret.IsRedirect)
                {
                    // **VerifyRedirect・DecodeRedirect と同じ読み方で読む**（SAML2Bindings.TryReadRedirectParameters。#649）
                    Dictionary<string, string> raw;
                    string rawSigAlg = null;
                    if (SAML2Bindings.TryReadRedirectParameters(queryString, out raw))
                    {
                        raw.TryGetValue(SAML2Const.QueryParamSigAlg, out rawSigAlg);
                    }
                    ret.SigAlg = string.IsNullOrEmpty(rawSigAlg) ? "" : CustomEncode.UrlDecode(rawSigAlg);

                    if (string.IsNullOrEmpty(ret.SigAlg))
                    {
                        return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.NoSigAlg, "There is no SigAlg.");
                    }

                    decodeSaml = SAML2Bindings.DecodeRedirect(queryString);
                }
                else
                {
                    decodeSaml = SAML2Bindings.DecodePost(samlResponse);
                }

                // **DTD を処理しない**（実体の展開・外部の資源の解決をしない。DTD を含む応答は Unreadable。#770）。
                //   署名を確かめる前に読むので、誰でも ACS に送れる
                samlResponse2 = XmlLib.LoadXmlWithoutDtd(decodeSaml, false);

                samlNsMgr = SAML2Bindings.CreateNamespaceManager(samlResponse2);

                // StatusCode は検証より前に読む（エラー応答でも理由を出せるように。#598）。
                SAML2Enum.StatusCode? statusCode = null;
                SAML2Enum.StringToEnum(SAML2Bindings.GetStatusCodeInResponse(samlResponse2, samlNsMgr), out statusCode);
                ret.StatusCode = statusCode;

                // 2 段目の StatusCode（任意。SAML Core 2.0 §3.2.2.2）も読む。判定には使わない（#794）。
                XmlNode secondLevel = samlResponse2.SelectSingleNode(
                    SAML2Const.XPathSecondLevelStatusCodeInResponse, samlNsMgr);
                if (secondLevel != null && secondLevel.Attributes[SAML2Const.AttrValue] != null)
                {
                    ret.SecondLevelStatusCodeValue = secondLevel.Attributes[SAML2Const.AttrValue].Value;
                    SAML2Enum.SecondLevelStatusCode? secondLevelStatusCode = null;
                    SAML2Enum.StringToEnum(ret.SecondLevelStatusCodeValue, out secondLevelStatusCode);
                    ret.SecondLevelStatusCode = secondLevelStatusCode;
                }

                ret.Response = samlResponse2;
            }
            catch (Exception ex)
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.Unreadable,
                    "The response could not be read. (" + ex.GetType().Name + ")");
            }

            #endregion

            #region 署名と XML（スキーマ）

            bool verified = false;

            // **Response に署名が無ければ、Assertion の署名を確かめる**（SAML 2.0 Profiles 4.1.4.3・4.1.4.5。#769）。
            //   そのときは、Response の側の値（Issuer・InResponseTo）が署名されていないので、照合に使わない（下の「値」）
            bool assertionOnly = false;

            for (int i = 0; i < keys.Count && !verified; i++)
            {
                try
                {
                    bool signed = ret.IsRedirect
                        ? SAML2Bindings.VerifyRedirect(queryString, keys[i], sigAlgs)
                        : SAML2Client.VerifyPostSignature(decodeSaml, samlResponse2, samlNsMgr, keys[i], sigAlgs, out assertionOnly);

                    if (signed)
                    {
                        verified = SAML2Bindings.VerifyByXPath(samlResponse2, SAML2Enum.SamlSchema.Response, samlNsMgr);
                        if (verified) ret.VerifiedKeyIndex = i;
                    }
                }
                catch (Exception)
                {
                    // この鍵では検証できなかった。次の鍵を試す。
                }
            }

            #endregion

            #region 値（Assertion の中身）

            if (verified && ret.StatusCode != SAML2Enum.StatusCode.Success)
            {
                ret.SignatureVerified = false;
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.ErrorStatus,
                    "The response is an error response. (StatusCode=" + ret.StatusCode + ")");
            }

            if (!verified)
            {
                if (ret.StatusCode != null && ret.StatusCode != SAML2Enum.StatusCode.Success)
                {
                    return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.ErrorStatus,
                        "The response is an error response. (StatusCode=" + ret.StatusCode + ")");
                }

                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.SignatureInvalid,
                    "The signature or the XML schema could not be verified. (keys tried: " + keys.Count + ")");
            }

            bool conflicted = false;

            // Issuer・InResponseTo は、Response と Assertion の 2 か所に在りうる。食い違えば断る（Conflicted）。
            // **Assertion だけを署名した応答では、署名した Assertion の値を採る**（Response の値は署名されていない。#769）
            string issuerInAssertion = SAML2Bindings.GetIssuerInAssertion(samlResponse2, samlNsMgr);
            ret.Issuer = SAML2Client.Pick(
                SAML2Bindings.GetIssuerInResponse(samlResponse2, samlNsMgr), issuerInAssertion, ref conflicted) ?? "";
            if (assertionOnly) ret.Issuer = issuerInAssertion ?? "";

            string format = "";
            string nameId = "";
            SAML2Bindings.GetNameIDInAssertion(samlResponse2, samlNsMgr, out format, out nameId);
            ret.NameId = nameId ?? "";
            SAML2Enum.NameIDFormat? nameIDFormat = null;
            SAML2Enum.StringToEnum(format, out nameIDFormat);
            ret.NameIdFormat = nameIDFormat;

            string inResponseTo1 = "";
            string notOnOrAfter1 = "";
            string recipient = "";
            SAML2Bindings.GetSubjectConfirmationDataInAssertion(
                samlResponse2, samlNsMgr, out inResponseTo1, out notOnOrAfter1, out recipient);
            ret.Recipient = recipient ?? "";

            ret.InResponseTo = SAML2Client.Pick(inResponseTo1,
                SAML2Bindings.GetInResponseToInResponse(samlResponse2, samlNsMgr), ref conflicted) ?? "";
            if (assertionOnly) ret.InResponseTo = inResponseTo1 ?? "";

            ret.Audience = SAML2Bindings.GetAudienceInAssertion(samlResponse2, samlNsMgr) ?? "";

            // Destination（Response の属性。#792）。Assertion だけを署名した応答では、署名されていない（照合には使わない）
            XmlElement responseElement = samlResponse2.SelectSingleNode(SAML2Const.XPathResponse, samlNsMgr) as XmlElement;
            ret.Destination = (responseElement == null) ? "" : responseElement.GetAttribute(SAML2Const.AttrDestination);

            // NotOnOrAfter は 2 か所に在る。短い方を採る（VerifyResponse と同じ）。
            // 値が在るのに読めなければ、使わない（読めない方を無視して、もう片方で通さない）。
            DateTime? notOnOrAfter = null;
            bool notOnOrAfterReadable = SAML2Client.TryGetEarlier(notOnOrAfter1,
                SAML2Bindings.GetConditionsNotOnOrAfterInAssertion(samlResponse2, samlNsMgr), out notOnOrAfter);
            ret.NotOnOrAfter = notOnOrAfter;
            ret.NotExpired = (notOnOrAfter == null)
                ? (bool?)null : (DateTime.UtcNow.Ticks <= ((DateTime)notOnOrAfter).Ticks);

            // NotBefore も 2 か所に在りうる。遅い方を採る（#733。SAML Core 2.5.1.2・2.4.1.2）。
            // 値が在るのに読めなければ、使わない（NotOnOrAfter と同じ）。
            DateTime? notBefore = null;
            bool notBeforeReadable = SAML2Client.TryGetLater(
                SAML2Bindings.GetSubjectConfirmationDataNotBeforeInAssertion(samlResponse2, samlNsMgr),
                SAML2Bindings.GetConditionsNotBeforeInAssertion(samlResponse2, samlNsMgr), out notBefore);
            ret.NotBefore = notBefore;

            SAML2Enum.AuthnContextClassRef? authnContextClassRef = null;
            SAML2Enum.StringToEnum(
                SAML2Bindings.GetAuthnContextClassRefInAssertion(samlResponse2, samlNsMgr), out authnContextClassRef);
            ret.AuthnContextClassRef = authnContextClassRef;

            // 属性は、署名を確かめた応答からだけ読む。
            ret.Attributes = SAML2Attributes.Read(samlResponse2, samlNsMgr);

            if (conflicted)
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.Conflicted,
                    "The Issuer or InResponseTo conflicts between the Response and the Assertion.");
            }

            if (!notOnOrAfterReadable)
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.Expired,
                    "The NotOnOrAfter of the assertion could not be read.");
            }

            if (ret.NotExpired != true)
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.Expired,
                    "The assertion has no NotOnOrAfter, or it has expired.");
            }

            if (!notBeforeReadable)
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.NotYetValid,
                    "The NotBefore of the assertion could not be read.");
            }

            if (!SAML2Client.IsNotBeforeReached(notBefore, DateTime.UtcNow))
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.NotYetValid,
                    "The assertion is not yet valid (NotBefore).");
            }

            // bearer の確認と、評価できない条件（#798）
            if (!SAML2Client.IsBearerConfirmation(samlResponse2, samlNsMgr))
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.NotBearer,
                    "The SubjectConfirmation of the assertion is not bearer.");
            }

            if (!SAML2Client.HasOnlyKnownConditions(samlResponse2, samlNsMgr))
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.ConditionIndeterminate,
                    "The assertion has a condition that cannot be evaluated.");
            }

            ret.SignatureVerified = true;

            #endregion

            #region 照合（期待値との突き合わせ）

            ret.IssuerMatched = !string.IsNullOrEmpty(ret.Issuer) && ret.Issuer == expectedIssuer;

            if (!string.IsNullOrEmpty(expectedSpEntityId))
            {
                // **SP の entityID と照合する**（#693）。
                //   構造の確かめ（VerifyByXPath）が Audience をちょうど 1 つに限っているので、その 1 つと比べれば足りる。
                //   構造の確かめを広げて複数を受けるなら、ここも「すべての AudienceRestriction に在ること」の照合に替える（SAML Core 2.5.1.4）
                ret.AudienceMatched = (ret.Audience == expectedSpEntityId);
            }
            else if (!string.IsNullOrEmpty(expectedAcsUrl))
            {
                // 従来の照合（最初の Audience を ACS URL と）
                ret.AudienceMatched = (ret.Audience == expectedAcsUrl);
            }

            if (!string.IsNullOrEmpty(expectedAcsUrl))
            {
                ret.RecipientMatched = (ret.Recipient == expectedAcsUrl);
            }

            if (!string.IsNullOrEmpty(expectedAcsUrl) && !assertionOnly)
            {
                // **署名した応答（Response を署名した POST・Redirect）は、Destination を受けた場所と照合する。無い・空も断る**
                //   （SAML Bindings 3.5.5.2・3.4.5.2。#792）。Assertion だけを署名した応答では、Destination が署名の外にあるので照合しない
                ret.DestinationMatched = (ret.Destination == expectedAcsUrl);
            }

            if (!string.IsNullOrEmpty(expectedInResponseTo))
            {
                ret.InResponseToMatched = (ret.InResponseTo == expectedInResponseTo);
            }

            if (!ret.IssuerMatched)
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.IssuerMismatch,
                    "The Issuer does not match the expected issuer.");
            }

            if (ret.AudienceMatched == false)
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.AudienceMismatch,
                    string.IsNullOrEmpty(expectedSpEntityId)
                        ? "The Audience does not match the ACS URL."
                        : "The Audience does not match the SP entityID.");
            }

            if (ret.RecipientMatched == false)
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.RecipientMismatch,
                    "The Recipient does not match the ACS URL.");
            }

            if (ret.DestinationMatched == false)
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.DestinationMismatch,
                    string.IsNullOrEmpty(ret.Destination)
                        ? "The signed response has no Destination."
                        : "The Destination does not match the ACS URL.");
            }

            if (ret.InResponseToMatched == false)
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.InResponseToMismatch,
                    "The InResponseTo does not match the ID of the request.");
            }

            if (ret.RelayStateMatched == false)
            {
                return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.RelayStateMismatch,
                    "The RelayState does not match the state.");
            }

            #endregion

            ret.IsValid = true;
            return SAML2Client.SetReason(ret, SAML2VerifyResult.Reasons.Valid,
                "The signature, Issuer, Audience, Recipient, Destination, InResponseTo and RelayState were verified.");
        }

        #endregion

        #region private

        /// <summary>照合する SubjectConfirmation が bearer か（#798）</summary>
        /// <param name="samlResponse2">XmlDocument（応答）</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>SubjectConfirmationData を持つ SubjectConfirmation の Method が bearer なら true</returns>
        /// <remarks>
        /// - Web SSO の Assertion は bearer の SubjectConfirmation を持ち、SP は bearer の SubjectConfirmationData の
        ///   Recipient・NotOnOrAfter・InResponseTo を確かめる（SAML 2.0 Profiles 4.1.4.2・4.1.4.3）
        /// - 構造の確かめ（VerifyByXPath）が SubjectConfirmationData をちょうど 1 つに限るので、照合に使うのはその 1 つである。
        ///   その親の Method が bearer でなければ（holder-of-key など）、bearer の確認として照合しない
        /// - SubjectConfirmationData を持たない SubjectConfirmation（holder-of-key など）が並んでいてもよい
        /// </remarks>
        private static bool IsBearerConfirmation(XmlDocument samlResponse2, XmlNamespaceManager samlNsMgr)
        {
            XmlNode data = samlResponse2.SelectSingleNode(SAML2Const.XPathSubjectConfirmationDataInAssertion, samlNsMgr);
            XmlElement subjectConfirmation = (data == null) ? null : data.ParentNode as XmlElement;
            return subjectConfirmation != null
                && subjectConfirmation.GetAttribute(SAML2Const.AttrMethod) == SAML2Const.UrnMethodBearer;
        }

        /// <summary>名前空間の宣言（xmlns）の名前空間</summary>
        private const string XmlNamespaceUri = "http://www.w3.org/2000/xmlns/";

        /// <summary>xsi（XML Schema instance）の名前空間</summary>
        private const string XmlSchemaInstanceUri = "http://www.w3.org/2001/XMLSchema-instance";

        /// <summary>Conditions の条件を、すべて評価できるか（#798）</summary>
        /// <param name="samlResponse2">XmlDocument（応答）</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <returns>
        /// Conditions の子が、AudienceRestriction・OneTimeUse・ProxyRestriction だけで、
        /// Conditions の属性が NotBefore・NotOnOrAfter だけなら true（Conditions が無くても true）
        /// </returns>
        /// <remarks>
        /// - SAML Core 2.5.1 が定める条件のほかは、SP が理解できないので Indeterminate であり、その Assertion は拒否する（SAML Core 2.5.1.1。
        ///   Conditions の子の要素と属性のどちらも当たる）。saml:Condition（xsi:type で拡張した条件）・ほかの名前空間の要素・
        ///   xsi:type で型を替えた AudienceRestriction など・NotBefore と NotOnOrAfter のほかの属性（名前空間の宣言を除く）が当たる
        /// - OneTimeUse は受ける（部品は Assertion を保持しないので、2.5.1.5 の義務が掛からない）。
        ///   ProxyRestriction も受ける（部品は、受けた Assertion をもとに別の Assertion を出さない。2.5.1.6）
        /// - AudienceRestriction の中身（Audience）は、別に照合する
        /// </remarks>
        private static bool HasOnlyKnownConditions(XmlDocument samlResponse2, XmlNamespaceManager samlNsMgr)
        {
            foreach (XmlNode conditions in samlResponse2.SelectNodes(SAML2Const.XPathConditionsInAssertion, samlNsMgr))
            {
                foreach (XmlAttribute attr in conditions.Attributes)
                {
                    if (attr.NamespaceURI == XmlNamespaceUri) continue; // 名前空間の宣言
                    if (attr.NamespaceURI != "" ||
                        (attr.LocalName != SAML2Const.AttrNotBefore && attr.LocalName != SAML2Const.AttrNotOnOrAfter))
                    {
                        return false;
                    }
                }

                foreach (XmlNode child in conditions.ChildNodes)
                {
                    if (child.NodeType != XmlNodeType.Element) continue;
                    if (child.NamespaceURI != SAML2Const.UrnAssertion) return false;
                    if (child.LocalName != SAML2Const.ElementAudienceRestriction
                        && child.LocalName != SAML2Const.ElementOneTimeUse
                        && child.LocalName != SAML2Const.ElementProxyRestriction)
                    {
                        return false;
                    }
                    if (((XmlElement)child).HasAttribute("type", XmlSchemaInstanceUri)) return false; // 型を替えた条件
                }
            }
            return true;
        }

        /// <summary>HTTP-POST Binding の応答の署名を確かめる（Response か、Response の直下の Assertion。#769）</summary>
        /// <param name="decodeSaml">string（復号した応答の XML）</param>
        /// <param name="samlResponse2">XmlDocument（decodeSaml を読んだもの）</param>
        /// <param name="samlNsMgr">XmlNamespaceManager</param>
        /// <param name="rsa">RSA（IdP の鍵）</param>
        /// <param name="sigAlgs">string[]（受ける署名の方式。null なら rsa-sha256・384・512。SAML2Bindings.VerifyPost。#822）</param>
        /// <param name="assertionOnly">out bool（Response に署名が無く、Assertion の署名を確かめたら true）</param>
        /// <returns>署名が正しければ true</returns>
        /// <remarks>
        /// - **Response の直下に署名が在れば、Response の署名を確かめる**（従来）。失敗したら false で、Assertion の署名には逃げない
        /// - **Response に署名が無ければ、Response の直下の Assertion（ちょうど 1 つ）の署名を確かめる**。
        ///   SAML 2.0 Profiles 4.1.4.5 は、HTTP POST で届く応答の Assertion の署名を求め、Response の署名は求めない。
        ///   4.1.4.3 も、SP は Assertion か Response に在る署名を確かめる、としている
        /// - 署名した要素と値を読む要素は、同じ「Response の直下の Assertion」である（値は SAML2Const.XPathAssertionInResponse の下から読む）。
        ///   SignedXml2.Verify が、署名の対象の ID が文書の中で 1 つであること・署名が対象の直下に在ることを確かめるので、
        ///   別の場所に署名した Assertion を残して、直下を差し替えることはできない（XML 署名の付け替え。#753）
        /// - Response の側の値（Issuer・InResponseTo・StatusCode・Destination）は署名されていない。照合には Assertion の値を使うこと
        /// </remarks>
        private static bool VerifyPostSignature(string decodeSaml,
            XmlDocument samlResponse2, XmlNamespaceManager samlNsMgr, RSA rsa, string[] sigAlgs, out bool assertionOnly)
        {
            assertionOnly = false;

            XmlElement response = samlResponse2.SelectSingleNode(SAML2Const.XPathResponse, samlNsMgr) as XmlElement;
            if (response == null) return false;

            // Response の直下の署名（名前空間と局所名で探す。SignedXml2.Verify と同じ。#739）
            if (response["Signature", SAML2Const.UrnDSig] != null)
            {
                return SAML2Bindings.VerifyPost(decodeSaml, response.GetAttribute(SAML2Const.AttrID), rsa, sigAlgs);
            }

            XmlNodeList assertions = samlResponse2.SelectNodes(SAML2Const.XPathAssertionInResponse, samlNsMgr);
            if (assertions == null || assertions.Count != 1) return false;

            string assertionId = ((XmlElement)assertions[0]).GetAttribute(SAML2Const.AttrID);
            if (string.IsNullOrEmpty(assertionId)) return false;

            assertionOnly = true;
            return SAML2Bindings.VerifyPost(decodeSaml, assertionId, rsa, sigAlgs);
        }

        /// <summary>理由を設定する</summary>
        /// <param name="ret">SAML2VerifyResult</param>
        /// <param name="reason">SAML2VerifyResult.Reasons</param>
        /// <param name="description">string</param>
        /// <returns>SAML2VerifyResult</returns>
        private static SAML2VerifyResult SetReason(
            SAML2VerifyResult ret, SAML2VerifyResult.Reasons reason, string description)
        {
            ret.Reason = reason;
            ret.ReasonDescription = description;
            return ret;
        }

        /// <summary>2 か所に書かれた同じ値を 1 つに決める（Response と Assertion の Issuer / InResponseTo）</summary>
        /// <param name="value1">string</param>
        /// <param name="value2">string</param>
        /// <param name="conflicted">ref bool（両方に値が在って食い違っていたら true にする）</param>
        /// <returns>
        /// 採った値。同じなら value1（null なら null のまま）、片方だけ在ればその値、
        /// どちらも空（null と空文字の組を含む）なら空文字。食い違っていたら value1。
        /// </returns>
        /// <remarks>
        /// bool 版の VerifyResponse と、理由つきの版の両方が使う。
        /// null を空文字にしないのは、bool 版の out の値（従来どおり null になりうる）を変えないため。
        /// 理由つきの版は、受け取ったところで空文字にする。
        /// </remarks>
        private static string Pick(string value1, string value2, ref bool conflicted)
        {
            if (value1 == value2) return value1;
            if (string.IsNullOrEmpty(value1)) return string.IsNullOrEmpty(value2) ? "" : value2;
            if (string.IsNullOrEmpty(value2)) return value1;

            conflicted = true;
            return value1;
        }

        /// <summary>2 つの W3C タイムスタンプのうち、早い方を求める</summary>
        /// <param name="value1">string</param>
        /// <param name="value2">string</param>
        /// <param name="earlier">out DateTime?（早い方。どちらも空なら null）</param>
        /// <returns>読めたら true（値が在るのに読めないものが 1 つでも在れば false）</returns>
        /// <remarks>
        /// 読めない方を無視して、もう片方で通すことはしない（分からないものは通さない）。
        /// bool 版の VerifyResponse は、読めなければ例外を投げる従来の振る舞いのまま、これを使わない。
        /// </remarks>
        private static bool TryGetEarlier(string value1, string value2, out DateTime? earlier)
        {
            earlier = null;

            DateTime? time1;
            DateTime? time2;

            if (!SAML2Client.TryToTime(value1, out time1) || !SAML2Client.TryToTime(value2, out time2))
            {
                return false;
            }

            if (time1 == null) { earlier = time2; }
            else if (time2 == null) { earlier = time1; }
            else { earlier = (((DateTime)time1).Ticks <= ((DateTime)time2).Ticks) ? time1 : time2; }

            return true;
        }

        /// <summary>2 つの時刻の遅い方を返す（NotBefore 用。#733）</summary>
        /// <param name="value1">string（W3C 形式。空なら無いもの）</param>
        /// <param name="value2">string（同上）</param>
        /// <param name="later">遅い方（どちらも無ければ null）</param>
        /// <returns>どちらも読めれば true（空は読めるものとして扱う）。在るのに読めない値があれば false</returns>
        /// <remarks>読めない方を無視して、もう片方で通すことはしない（TryGetEarlier と同じ）。</remarks>
        private static bool TryGetLater(string value1, string value2, out DateTime? later)
        {
            later = null;
            DateTime? time1;
            DateTime? time2;
            if (!SAML2Client.TryToTime(value1, out time1) || !SAML2Client.TryToTime(value2, out time2))
            {
                return false;
            }

            if (time1 == null) { later = time2; }
            else if (time2 == null) { later = time1; }
            else { later = (((DateTime)time1).Ticks >= ((DateTime)time2).Ticks) ? time1 : time2; }
            return true;
        }

        /// <summary>NotBefore に達しているか（#733）</summary>
        /// <param name="notBefore">NotBefore（UTC。無ければ null）</param>
        /// <param name="utcNow">いまの時刻（UTC）</param>
        /// <returns>無いか、「いま＋時計のずれの許容幅」以前なら true</returns>
        /// <remarks>
        /// **未来の側だけ、時計のずれの許容幅（CmnJwtToken.ClockSkewSeconds。既定 10 秒）を許す**（JWT の nbf と同じ。#689）。
        /// IdP は NotBefore に発行した時刻を入れることが多く、SP の時計が少し遅れているだけで正しい応答を断らないため
        /// （SAML Profiles 4.1.4.3 も、プロバイダ間の時計のずれを見込む）。NotOnOrAfter（過去の側）は許容幅を取らない（従来どおり）。
        /// </remarks>
        private static bool IsNotBeforeReached(DateTime? notBefore, DateTime utcNow)
        {
            return notBefore == null
                || ((DateTime)notBefore).Ticks <= utcNow.AddSeconds(CmnJwtToken.ClockSkewSeconds).Ticks;
        }

        /// <summary>W3C タイムスタンプを読む</summary>
        /// <param name="value">string</param>
        /// <param name="time">out DateTime?（空なら null）</param>
        /// <returns>空か、読めたら true</returns>
        private static bool TryToTime(string value, out DateTime? time)
        {
            time = null;

            if (string.IsNullOrEmpty(value)) return true;

            try
            {
                time = FormatConverter.FromW3cTimestamp(value);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        #endregion
    }
}
