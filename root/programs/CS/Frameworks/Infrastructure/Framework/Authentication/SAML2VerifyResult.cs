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
//* クラス名        ：SAML2VerifyResult
//* クラス日本語名  ：SAML2 の応答を検証した結果（理由つき）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（汎用認証サイトから移した。#634 の C-3）
//*  2026/10/22  玄人 幸道         Expired に「NotOnOrAfter が読めない」を含めた
//*  2026/11/14  玄人 幸道         AudienceMatched・AudienceMismatch の説明を、SP の entityID との照合（#693）に合わせた
//*  2026/12/01  玄人 幸道         NotBefore の理由（NotYetValid）と値（NotBefore）を足した（#733）
//*  2026/12/12  玄人 幸道         Valid・ErrorStatus・SignatureVerified の XML ドキュメントを振る舞いに合わせた（#787）
//*  2026/12/13  玄人 幸道         Destination の照合の理由（DestinationMismatch）と、結果（DestinationMatched・Destination）を足した（#792）
//*  2026/12/13  玄人 幸道         2 段目の状態コード（SecondLevelStatusCode・SecondLevelStatusCodeValue）を足した（#794）
//*  2026/12/15  玄人 幸道         bearer の確認が無いことの理由（NotBearer）と、評価できない条件の理由（ConditionIndeterminate）を足した（#798）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Xml;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>SAML2 の応答を検証した結果（理由つき）</summary>
    /// <remarks>
    /// SAML2Client.VerifyResponse は bool を返すので、落ちた理由が分からない。
    /// ID 連携は「繋がらない」としか分からず、切り分けられない（#634 の C-3）。
    /// こちらは、確かめた項目ごとの結果と、判定の理由を持つ（SAML2Client.VerifyResponseWithReason）。
    ///
    /// **認証の判断には IsValid だけを使うこと。**
    /// IsValid が false のときの各値は、検証されていない値を含みうる（表示・ログの切り分けにだけ使う）。
    /// </remarks>
    public class SAML2VerifyResult
    {
        /// <summary>判定の理由</summary>
        public enum Reasons : int
        {
            /// <summary>
            /// すべて照合できた。**期待値を渡さなかった（null・空の）項目は照合していない**
            /// （Audience・Recipient・InResponseTo・RelayState。その *Matched は null。#787）
            /// </summary>
            Valid,

            /// <summary>SAMLResponse が無い</summary>
            NoResponse,

            /// <summary>Redirect Binding なのに SigAlg が無い</summary>
            NoSigAlg,

            /// <summary>署名を検証する鍵が無い</summary>
            NoKey,

            /// <summary>応答を読めなかった（XML でない・展開できない）</summary>
            Unreadable,

            /// <summary>
            /// エラー応答である（StatusCode が Success でない）。
            /// **署名を確かめられなかった応答でも、StatusCode を読めて Success でなければ、この理由になる**
            /// （SignatureInvalid より先に判定する）。署名を確かめられたかは SignatureVerified では分からない
            /// （エラー応答では常に false）ので、VerifiedKeyIndex（確かめられなければ -1）で見る（#787）
            /// </summary>
            ErrorStatus,

            /// <summary>署名または XML（スキーマ）の検証で落ちた</summary>
            SignatureInvalid,

            /// <summary>Response と Assertion で、Issuer か InResponseTo が食い違っている</summary>
            Conflicted,

            /// <summary>NotOnOrAfter が無い・読めない、または過ぎている（ReasonDescription で書き分ける）</summary>
            Expired,

            /// <summary>Issuer が期待値と違う</summary>
            IssuerMismatch,

            /// <summary>Audience が自分と違う（SP の entityID を与えたら、それが無い。与えなければ、ACS URL と違う。#693）</summary>
            AudienceMismatch,

            /// <summary>Recipient が自分の ACS URL と違う</summary>
            RecipientMismatch,

            /// <summary>InResponseTo が、送った AuthnRequest の ID と違う</summary>
            InResponseToMismatch,

            /// <summary>RelayState が、送った state と違う</summary>
            RelayStateMismatch,

            /// <summary>
            /// NotBefore が読めない、または、まだ来ていない（時計のずれの許容幅を超えて未来。SAML Core 2.5.1.2。#733）。
            /// ReasonDescription で書き分ける。**末尾に足した**（既存の値の数値を変えないため）
            /// </summary>
            NotYetValid,

            /// <summary>
            /// 署名した応答（Response を署名した POST の応答・Redirect の応答）の Destination が、自分の ACS URL と違う、または無い
            /// （SAML Bindings 3.5.5.2・3.4.5.2。#792）。**末尾に足した**（既存の値の数値を変えないため）
            /// </summary>
            DestinationMismatch,

            /// <summary>
            /// 照合する SubjectConfirmation（SubjectConfirmationData を持つもの）の Method が bearer でない
            /// （SAML Profiles 4.1.4.2・4.1.4.3。Web SSO の Assertion は bearer の確認を持つ。#798）。**末尾に足した**（既存の値の数値を変えないため）
            /// </summary>
            NotBearer,

            /// <summary>
            /// Conditions に、評価できない条件（SAML Core 2.5.1 の AudienceRestriction・OneTimeUse・ProxyRestriction 以外）が在る
            /// （Indeterminate の Assertion は拒否する。SAML Core 2.5.1.1。#798）。**末尾に足した**（既存の値の数値を変えないため）
            /// </summary>
            ConditionIndeterminate
        }

        #region 判定

        /// <summary>使ってよい応答か（認証の判断には、これだけを使う）</summary>
        public bool IsValid { get; internal set; }

        /// <summary>判定の理由</summary>
        public Reasons Reason { get; internal set; }

        /// <summary>判定の理由（ログ向けの英文。値そのものは入れない）</summary>
        public string ReasonDescription { get; internal set; }

        #endregion

        #region 確かめた項目ごとの結果

        /// <summary>
        /// 署名と XML（スキーマ）と値の整合（食い違い・期限・bearer の確認・評価できない条件。#798）を確かめられたか。
        /// **エラー応答（ErrorStatus）では、署名が通っても false**（値の整合まで確かめないため。#787）
        /// </summary>
        public bool SignatureVerified { get; internal set; }

        /// <summary>何本目の鍵で署名を確かめたか（0 起点。確かめられなければ -1）</summary>
        public int VerifiedKeyIndex { get; internal set; }

        /// <summary>Issuer が期待値と一致したか</summary>
        public bool IssuerMatched { get; internal set; }

        /// <summary>
        /// Audience が自分と一致したか（期待値が無ければ null。SAML Core 2.5.1.4）。
        /// SP の entityID を与えたら、Audience がそれと同じか。与えなければ、Audience が ACS URL と同じか（#693）
        /// </summary>
        public bool? AudienceMatched { get; internal set; }

        /// <summary>Recipient が自分の ACS URL と一致したか（期待値が無ければ null）</summary>
        public bool? RecipientMatched { get; internal set; }

        /// <summary>
        /// Destination が自分の ACS URL と一致したか（#792。SAML Bindings 3.5.5.2・3.4.5.2）。
        /// **期待値（ACS URL）が無いか、Assertion だけを署名した応答（Destination が署名の外にある）なら null（照合していない）**
        /// </summary>
        public bool? DestinationMatched { get; internal set; }

        /// <summary>InResponseTo が送った AuthnRequest の ID と一致したか（期待値が無ければ null。Web SSO Profile 4.1.4.3）</summary>
        public bool? InResponseToMatched { get; internal set; }

        /// <summary>RelayState が送った state と一致したか（期待値が無ければ null）</summary>
        public bool? RelayStateMatched { get; internal set; }

        /// <summary>NotOnOrAfter を過ぎていないか（読めなければ null。SAML Core 2.5.1.2）</summary>
        public bool? NotExpired { get; internal set; }

        #endregion

        #region 読み取った値

        /// <summary>Redirect Binding（GET）で受けたか</summary>
        public bool IsRedirect { get; internal set; }

        /// <summary>SigAlg（Redirect Binding のときだけ）</summary>
        public string SigAlg { get; internal set; }

        /// <summary>RelayState</summary>
        public string RelayState { get; internal set; }

        /// <summary>StatusCode（読めなければ null）</summary>
        public SAML2Enum.StatusCode? StatusCode { get; internal set; }

        /// <summary>2 段目の StatusCode（無い・SAML Core 2.0 §3.2.2.2 に無い URI なら null。#794）</summary>
        /// <remarks>
        /// 最上位の StatusCode の中の、入れ子の StatusCode。**判定（IsValid・Reason）には使わない。** 理由の詳しさ（NoPassive なら画面付きで送り直す、など）を決める材料である。
        /// StatusCode と同じく Response の側の値で、**Assertion だけを署名した応答では、署名されていない。**
        /// </remarks>
        public SAML2Enum.SecondLevelStatusCode? SecondLevelStatusCode { get; internal set; }

        /// <summary>2 段目の StatusCode の URI（無ければ null。仕様に無い独自の URI も、そのまま入る。#794）</summary>
        /// <remarks>SecondLevelStatusCode と同じ値を、文字列で持つ。**相手が書いた値なので、ログに出すときは長さ・文字を確かめる。**</remarks>
        public string SecondLevelStatusCodeValue { get; internal set; }

        /// <summary>Issuer</summary>
        public string Issuer { get; internal set; }

        /// <summary>NameID</summary>
        public string NameId { get; internal set; }

        /// <summary>NameIDFormat</summary>
        public SAML2Enum.NameIDFormat? NameIdFormat { get; internal set; }

        /// <summary>Audience（最初の 1 つ。すべてを読むなら SAML2Bindings.GetAudiencesInAssertion）</summary>
        public string Audience { get; internal set; }

        /// <summary>InResponseTo</summary>
        public string InResponseTo { get; internal set; }

        /// <summary>Recipient（SubjectConfirmationData）</summary>
        public string Recipient { get; internal set; }

        /// <summary>
        /// Destination（Response の属性。無ければ空。#792）。
        /// **Assertion だけを署名した応答では、署名されていない値**（参考。照合には使っていない）
        /// </summary>
        public string Destination { get; internal set; }

        /// <summary>NotOnOrAfter（SubjectConfirmationData と Conditions の早い方。UTC）</summary>
        public DateTime? NotOnOrAfter { get; internal set; }

        /// <summary>NotBefore（SubjectConfirmationData と Conditions の遅い方。UTC。どちらにも無ければ null。#733）</summary>
        /// <remarks>
        /// 読んだままの値で、時計のずれの許容幅（CmnJwtToken.ClockSkewSeconds）は足していない。
        /// **判定（NotYetValid）は「いま＋許容幅」と比べる**ので、IsValid が true でも、この値がいまより少し未来のことがある。
        /// </remarks>
        public DateTime? NotBefore { get; internal set; }

        /// <summary>AuthnContextClassRef</summary>
        public SAML2Enum.AuthnContextClassRef? AuthnContextClassRef { get; internal set; }

        /// <summary>アサーションの属性（SAML2Attributes.Read。署名を確かめられたときだけ。無ければ空）</summary>
        public Dictionary<string, string> Attributes { get; internal set; }

        /// <summary>応答の XML（読めなければ null）</summary>
        public XmlDocument Response { get; internal set; }

        #endregion

        /// <summary>Constructor</summary>
        internal SAML2VerifyResult()
        {
            this.IsValid = false;
            this.Reason = Reasons.SignatureInvalid;
            this.ReasonDescription = "";
            this.VerifiedKeyIndex = -1;
            this.SigAlg = "";
            this.RelayState = "";
            this.Issuer = "";
            this.NameId = "";
            this.Audience = "";
            this.InResponseTo = "";
            this.Recipient = "";
            this.Destination = "";
            this.Attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
