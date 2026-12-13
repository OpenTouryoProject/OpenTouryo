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
//* クラス名        ：SAML2Enum
//* クラス日本語名  ：SAML2で使用する列挙型クラス
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2019/05/21  西野 大介         新規作成
//*  2019/12/25  西野 大介         PPID対応による見直し
//*  2026/12/13  玄人 幸道         2 段目の状態コード（SecondLevelStatusCode）を足し、最上位に置けない AuthnFailed・UnknownPrincipal を Obsolete にした（#794）
//**********************************************************************************

using System;

//using Touryo.Infrastructure.Public.FastReflection;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>SAML2で使用する列挙型クラス</summary>
    public class SAML2Enum
    {
        #region Enum
        /// <summary>RequestOrResponse</summary>
        public enum RequestOrResponse : int
        {
            /// <summary>Request</summary>
            Request,

            /// <summary>Response</summary>
            Response
        }

        /// <summary>SamlSchema</summary>
        public enum SamlSchema : int
        {
            /// <summary>Request</summary>
            Request,

            ///// <summary>Assertion</summary>
            //Assertion,

            /// <summary>Response</summary>
            Response
        }

        /// <summary>NameIDFormat</summary>
        public enum NameIDFormat : int
        {
            /// <summary>unspecified(UserName or E-Mail or UserID)</summary>
            Unspecified,

            /// <summary>emailAddress(E-Mail)</summary>
            EmailAddress,

            /// <summary>persistent(PPID)</summary>
            Persistent, // UserIDをPPID化

            /// <summary>transient</summary>
            Transient // 現状、サポート無し
        }

        /// <summary>ProtocolBinding</summary>
        public enum ProtocolBinding : int
        {
            /// <summary>HttpPost</summary>
            HttpPost,

            /// <summary>HttpRedirect</summary>
            HttpRedirect
        }

        /// <summary>AuthnContextClassRef</summary>
        public enum AuthnContextClassRef : int
        {
            /// <summary>unspecified</summary>
            Unspecified,

            /// <summary>Password</summary>
            Password,

            /// <summary>PasswordProtectedTransport</summary>
            PasswordProtectedTransport,

            /// <summary>PreviousSession</summary>
            PreviousSession,

            /// <summary>X509</summary>
            X509
        }

        /// <summary>StatusCode（最上位の状態コード）</summary>
        /// <remarks>
        /// **最上位に置けるのは Success・Requester・Responder・VersionMismatch だけ**（SAML Core 2.0 §3.2.2.2 の MUST）。
        /// AuthnFailed・UnknownPrincipal は 2 段目の値で、最上位に書くと仕様に合わない応答になる（#794）。
        /// 応答を作るときは、最上位を Requester か Responder にして、2 段目を <see cref="SecondLevelStatusCode"/> で渡す。
        /// 受けた応答を読むとき（SAML2VerifyResult.StatusCode）は、仕様に合わない応答の値として、今までどおり読む。
        /// </remarks>
        public enum StatusCode : int
        {
            /// <summary>Success</summary>
            Success,
            
            /// <summary>Requester</summary>
            Requester,

            /// <summary>Responder</summary>
            Responder,

            /// <summary>AuthnFailed（2 段目の値。最上位には置けない）</summary>
            [Obsolete("AuthnFailed は 2 段目の状態コードで、最上位には置けない（SAML Core 2.0 §3.2.2.2）。最上位を Requester か Responder にし、SecondLevelStatusCode.AuthnFailed を渡す（#794）。")]
            AuthnFailed,

            /// <summary>UnknownPrincipal（2 段目の値。最上位には置けない）</summary>
            [Obsolete("UnknownPrincipal は 2 段目の状態コードで、最上位には置けない（SAML Core 2.0 §3.2.2.2）。最上位を Requester か Responder にし、SecondLevelStatusCode.UnknownPrincipal を渡す（#794）。")]
            UnknownPrincipal,

            /// <summary>VersionMismatch</summary>
            VersionMismatch
        }

        /// <summary>SecondLevelStatusCode（2 段目の状態コード）</summary>
        /// <remarks>
        /// SAML Core 2.0 §3.2.2.2 が挙げる 2 段目の値（並びも同じ）。最上位の StatusCode の中に、入れ子の StatusCode として書く（#794）。
        /// 2 段目は任意で、エラーの詳しい理由を示す。**探りを入れる攻撃を避けるため、省いてもよい**（同節）。
        /// </remarks>
        public enum SecondLevelStatusCode : int
        {
            /// <summary>AuthnFailed（主体を認証できなかった）</summary>
            AuthnFailed,

            /// <summary>InvalidAttrNameOrValue（Attribute・AttributeValue の中身が不正）</summary>
            InvalidAttrNameOrValue,

            /// <summary>InvalidNameIDPolicy（求められた NameIDPolicy に応じられない）</summary>
            InvalidNameIDPolicy,

            /// <summary>NoAuthnContext（求められた認証の文脈に応じられない）</summary>
            NoAuthnContext,

            /// <summary>NoAvailableIDP（中継者が、IDPList のどの IdP も使えない）</summary>
            NoAvailableIDP,

            /// <summary>NoPassive（求められたとおり、画面を出さずに認証することができない）</summary>
            NoPassive,

            /// <summary>NoSupportedIDP（中継者が、IDPList のどの IdP も扱わない）</summary>
            NoSupportedIDP,

            /// <summary>PartialLogout（ログアウトを、ほかの参加者すべてには伝えられなかった）</summary>
            PartialLogout,

            /// <summary>ProxyCountExceeded（自分では認証できず、これ以上中継できない）</summary>
            ProxyCountExceeded,

            /// <summary>RequestDenied（処理できるが、応じないことにした）</summary>
            RequestDenied,

            /// <summary>RequestUnsupported（その要求を扱わない）</summary>
            RequestUnsupported,

            /// <summary>RequestVersionDeprecated（その版の要求は、どれも処理しない）</summary>
            RequestVersionDeprecated,

            /// <summary>RequestVersionTooHigh（要求の版が高すぎる）</summary>
            RequestVersionTooHigh,

            /// <summary>RequestVersionTooLow（要求の版が低すぎる）</summary>
            RequestVersionTooLow,

            /// <summary>ResourceNotRecognized（要求の資源の値が不正か、知らない）</summary>
            ResourceNotRecognized,

            /// <summary>TooManyResponses（返せる数より多くの要素になる）</summary>
            TooManyResponses,

            /// <summary>UnknownAttrProfile（知らない属性のプロファイル）</summary>
            UnknownAttrProfile,

            /// <summary>UnknownPrincipal（要求が示す主体を知らない）</summary>
            UnknownPrincipal,

            /// <summary>UnsupportedBinding（要求のプロトコル バインディングでは応じられない）</summary>
            UnsupportedBinding
        }
        #endregion

        #region Enum ⇔ String

        #region EnumToString
        /// <summary>EnumToString(NameIDFormat)</summary>
        /// <param name="nameIDFormat">NameIDFormat</param>
        /// <returns>string</returns>
        public static string EnumToString(NameIDFormat nameIDFormat)
        {
            string ret = "";
            switch (nameIDFormat)
            {
                case SAML2Enum.NameIDFormat.Unspecified:
                    ret = SAML2Const.UrnNameIDFormatUnspecified;
                    break;
                case SAML2Enum.NameIDFormat.EmailAddress:
                    ret = SAML2Const.UrnNameIDFormatEmailAddress;
                    break;
                case SAML2Enum.NameIDFormat.Persistent:
                    ret = SAML2Const.UrnNameIDFormatPersistent;
                    break;
                case SAML2Enum.NameIDFormat.Transient:
                    ret = SAML2Const.UrnNameIDFormatTransient;
                    break;
            }

            return ret;
        }

        /// <summary>EnumToString(NameIDFormat)</summary>
        /// <param name="protocolBinding">ProtocolBinding</param>
        /// <returns>string</returns>
        public static string EnumToString(ProtocolBinding protocolBinding)
        {
            string ret = "";
            switch (protocolBinding)
            {
                case SAML2Enum.ProtocolBinding.HttpPost:
                    ret = SAML2Const.UrnBindingsPost;
                    break;
                case SAML2Enum.ProtocolBinding.HttpRedirect:
                    ret = SAML2Const.UrnBindingsRedirect;
                    break;
            }

            return ret;
        }

        /// <summary>EnumToString(AuthnContextClassRef)</summary>
        /// <param name="authnContextClassRef">StatusCode</param>
        /// <returns>string</returns>
        public static string EnumToString(AuthnContextClassRef authnContextClassRef)
        {
            string ret = "";
            switch (authnContextClassRef)
            {
                case SAML2Enum.AuthnContextClassRef.Unspecified:
                    ret = SAML2Const.UrnAuthnContextClassRefUnspecified;
                    break;
                case SAML2Enum.AuthnContextClassRef.Password:
                    ret = SAML2Const.UrnAuthnContextClassRefPassword;
                    break;
                case SAML2Enum.AuthnContextClassRef.PasswordProtectedTransport:
                    ret = SAML2Const.UrnAuthnContextClassRefPasswordProtectedTransport;
                    break;
                case SAML2Enum.AuthnContextClassRef.PreviousSession:
                    ret = SAML2Const.UrnAuthnContextClassRefPreviousSession;
                    break;
                case SAML2Enum.AuthnContextClassRef.X509:
                    ret = SAML2Const.UrnAuthnContextClassRefX509;
                    break;
            }

            return ret;
        }

        /// <summary>EnumToString(StatusCode)</summary>
        /// <param name="statusCode">StatusCode</param>
        /// <returns>string</returns>
        public static string EnumToString(StatusCode statusCode)
        {
            string ret = "";
            switch (statusCode)
            {
                case SAML2Enum.StatusCode.Success:
                    ret = SAML2Const.UrnStatusCodeSuccess;
                    break;
                case SAML2Enum.StatusCode.Requester:
                    ret = SAML2Const.UrnStatusCodeRequester;
                    break;
                case SAML2Enum.StatusCode.Responder:
                    ret = SAML2Const.UrnStatusCodeResponder;
                    break;
#pragma warning disable CS0618 // 最上位に置けない値（#794）も、今までどおり文字列にする
                case SAML2Enum.StatusCode.AuthnFailed:
                    ret = SAML2Const.UrnStatusCodeAuthnFailed;
                    break;
                case SAML2Enum.StatusCode.UnknownPrincipal:
                    ret = SAML2Const.UrnStatusCodeUnknownPrincipal;
                    break;
#pragma warning restore CS0618
                case SAML2Enum.StatusCode.VersionMismatch:
                    ret = SAML2Const.UrnStatusCodeVersionMismatch;
                    break;
            }

            return ret;
        }

        /// <summary>EnumToString(SecondLevelStatusCode)</summary>
        /// <param name="secondLevelStatusCode">SecondLevelStatusCode</param>
        /// <returns>string（URI。SAML Core 2.0 §3.2.2.2）</returns>
        public static string EnumToString(SecondLevelStatusCode secondLevelStatusCode)
        {
            string ret = "";
            switch (secondLevelStatusCode)
            {
                case SAML2Enum.SecondLevelStatusCode.AuthnFailed:
                    ret = SAML2Const.UrnStatusCodeAuthnFailed;
                    break;
                case SAML2Enum.SecondLevelStatusCode.InvalidAttrNameOrValue:
                    ret = SAML2Const.UrnStatusCodeInvalidAttrNameOrValue;
                    break;
                case SAML2Enum.SecondLevelStatusCode.InvalidNameIDPolicy:
                    ret = SAML2Const.UrnStatusCodeInvalidNameIDPolicy;
                    break;
                case SAML2Enum.SecondLevelStatusCode.NoAuthnContext:
                    ret = SAML2Const.UrnStatusCodeNoAuthnContext;
                    break;
                case SAML2Enum.SecondLevelStatusCode.NoAvailableIDP:
                    ret = SAML2Const.UrnStatusCodeNoAvailableIDP;
                    break;
                case SAML2Enum.SecondLevelStatusCode.NoPassive:
                    ret = SAML2Const.UrnStatusCodeNoPassive;
                    break;
                case SAML2Enum.SecondLevelStatusCode.NoSupportedIDP:
                    ret = SAML2Const.UrnStatusCodeNoSupportedIDP;
                    break;
                case SAML2Enum.SecondLevelStatusCode.PartialLogout:
                    ret = SAML2Const.UrnStatusCodePartialLogout;
                    break;
                case SAML2Enum.SecondLevelStatusCode.ProxyCountExceeded:
                    ret = SAML2Const.UrnStatusCodeProxyCountExceeded;
                    break;
                case SAML2Enum.SecondLevelStatusCode.RequestDenied:
                    ret = SAML2Const.UrnStatusCodeRequestDenied;
                    break;
                case SAML2Enum.SecondLevelStatusCode.RequestUnsupported:
                    ret = SAML2Const.UrnStatusCodeRequestUnsupported;
                    break;
                case SAML2Enum.SecondLevelStatusCode.RequestVersionDeprecated:
                    ret = SAML2Const.UrnStatusCodeRequestVersionDeprecated;
                    break;
                case SAML2Enum.SecondLevelStatusCode.RequestVersionTooHigh:
                    ret = SAML2Const.UrnStatusCodeRequestVersionTooHigh;
                    break;
                case SAML2Enum.SecondLevelStatusCode.RequestVersionTooLow:
                    ret = SAML2Const.UrnStatusCodeRequestVersionTooLow;
                    break;
                case SAML2Enum.SecondLevelStatusCode.ResourceNotRecognized:
                    ret = SAML2Const.UrnStatusCodeResourceNotRecognized;
                    break;
                case SAML2Enum.SecondLevelStatusCode.TooManyResponses:
                    ret = SAML2Const.UrnStatusCodeTooManyResponses;
                    break;
                case SAML2Enum.SecondLevelStatusCode.UnknownAttrProfile:
                    ret = SAML2Const.UrnStatusCodeUnknownAttrProfile;
                    break;
                case SAML2Enum.SecondLevelStatusCode.UnknownPrincipal:
                    ret = SAML2Const.UrnStatusCodeUnknownPrincipal;
                    break;
                case SAML2Enum.SecondLevelStatusCode.UnsupportedBinding:
                    ret = SAML2Const.UrnStatusCodeUnsupportedBinding;
                    break;
            }

            return ret;
        }
        #endregion

        #region StringToEnum
        /// <summary>StringToEnum</summary>
        /// <param name="str">string</param>
        /// <param name="nameIDFormat">NameIDFormat?</param>
        public static void StringToEnum(string str, out NameIDFormat? nameIDFormat)
        {
            if (str == SAML2Const.UrnNameIDFormatUnspecified)
            {
                nameIDFormat = NameIDFormat.Unspecified;
            }
            else if (str == SAML2Const.UrnNameIDFormatEmailAddress)
            {
                nameIDFormat = NameIDFormat.EmailAddress;
            }
            else if (str == SAML2Const.UrnNameIDFormatPersistent)
            {
                nameIDFormat = NameIDFormat.Persistent;
            }
            else if (str == SAML2Const.UrnNameIDFormatTransient)
            {
                nameIDFormat = NameIDFormat.Transient;
            }
            else
            {
                nameIDFormat = null;
            }
        }

        /// <summary>StringToEnum</summary>
        /// <param name="str">string</param>
        /// <param name="protocolBinding">ProtocolBinding?</param>
        public static void StringToEnum(string str, out ProtocolBinding? protocolBinding)
        {
            if (str == SAML2Const.UrnBindingsRedirect)
            {
                protocolBinding = ProtocolBinding.HttpRedirect;
            }
            else if (str == SAML2Const.UrnBindingsPost)
            {
                protocolBinding = ProtocolBinding.HttpPost;
            }
            else
            {
                protocolBinding = null;
            }
        }

        /// <summary>StringToEnum</summary>
        /// <param name="str">string</param>
        /// <param name="authnContextClassRef">AuthnContextClassRef?</param>
        public static void StringToEnum(string str, out AuthnContextClassRef? authnContextClassRef)
        {
            if (str == SAML2Const.UrnAuthnContextClassRefUnspecified)
            {
                authnContextClassRef = AuthnContextClassRef.Unspecified;
            }
            else if (str == SAML2Const.UrnAuthnContextClassRefPassword)
            {
                authnContextClassRef = AuthnContextClassRef.Password;
            }
            else if (str == SAML2Const.UrnAuthnContextClassRefPasswordProtectedTransport)
            {
                authnContextClassRef = AuthnContextClassRef.PasswordProtectedTransport;
            }
            else if (str == SAML2Const.UrnAuthnContextClassRefPreviousSession)
            {
                authnContextClassRef = AuthnContextClassRef.PreviousSession;
            }
            else if (str == SAML2Const.UrnAuthnContextClassRefX509)
            {
                authnContextClassRef = AuthnContextClassRef.X509;
            }
            else
            {
                authnContextClassRef = null;
            }
        }

        /// <summary>StringToEnum</summary>
        /// <param name="str">string</param>
        /// <param name="statusCode">StatusCode?</param>
        public static void StringToEnum(string str, out StatusCode? statusCode)
        {
            if (str == SAML2Const.UrnStatusCodeSuccess)
            {
                statusCode = StatusCode.Success;
            }
            else if (str == SAML2Const.UrnStatusCodeRequester)
            {
                statusCode = StatusCode.Requester;
            }
            else if (str == SAML2Const.UrnStatusCodeResponder)
            {
                statusCode = StatusCode.Responder;
            }
#pragma warning disable CS0618 // 最上位に書いた、仕様に合わない応答（#794）も、今までどおり読む
            else if (str == SAML2Const.UrnStatusCodeAuthnFailed)
            {
                statusCode = StatusCode.AuthnFailed;
            }
            else if (str == SAML2Const.UrnStatusCodeUnknownPrincipal)
            {
                statusCode = StatusCode.UnknownPrincipal;
            }
#pragma warning restore CS0618
            else if (str == SAML2Const.UrnStatusCodeVersionMismatch)
            {
                statusCode = StatusCode.VersionMismatch;
            }
            else
            {
                statusCode = null;
            }
        }

        /// <summary>StringToEnum</summary>
        /// <param name="str">string（2 段目の状態コードの URI）</param>
        /// <param name="secondLevelStatusCode">SecondLevelStatusCode?（SAML Core 2.0 §3.2.2.2 に無い URI なら null）</param>
        public static void StringToEnum(string str, out SecondLevelStatusCode? secondLevelStatusCode)
        {
            secondLevelStatusCode = null;

            if (string.IsNullOrEmpty(str))
            {
                return;
            }

            foreach (SecondLevelStatusCode value in Enum.GetValues(typeof(SecondLevelStatusCode)))
            {
                if (str == SAML2Enum.EnumToString(value))
                {
                    secondLevelStatusCode = value;
                    return;
                }
            }
        }
        #endregion

        #endregion
    }
}
