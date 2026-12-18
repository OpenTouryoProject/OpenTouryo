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
//* クラス名        ：SAML2Client（CreateResponse）
//* クラス日本語名  ：SAML2Client（ライブラリ）の応答の作成（IdP 側。IdP → SP）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（汎用認証サイトから移した。#634）
//*  2026/10/22  玄人 幸道         issuer・有効期間・鍵を設定（CmnServerParams）から読む版を追加
//*  2026/10/30  玄人 幸道         remarks の節番号を直した（ACS URL は Core 3.4.1・Profiles 4.1.4.1。#640）
//*  2026/11/14  玄人 幸道         CreateRedirectResponse / CreatePostResponse（鍵を受ける版）に、Audience（SP の entityID）を指定する版を追加。
//*                                受けない版は従来どおり、Audience に ACS URL を入れる（#693）
//*  2026/11/20  玄人 幸道         inResponseTo が空なら InResponseTo 属性を省くこと、値のエスケープを、説明に書いた（#700）
//*  2026/12/02  玄人 幸道         Web SSO の応答は HTTP-POST で返すこと（CreateRedirectResponse は使わない。SAML Profiles §4.1.2 の手順 5）を、説明に書いた（#737）
//*  2026/12/13  玄人 幸道         2 段目の状態コード（NoPassive など）を受ける版を足した（設定を読む版と Audience を指定する版。SAML Core 2.0 §3.2.2.2。#794）
//*  2026/12/16  玄人 幸道         Assertion の有効期間（expiresInSeconds）が 1 秒未満なら、SAML2Bindings.CreateAssertion が
//*                                ArgumentOutOfRangeException を投げることを書いた（設定の 1 秒未満は FrameworkException。CmnServerParams。#800）
//*  2026/12/18  玄人 幸道         CreatePostResponse（鍵・Audience・2 段目の状態コードを受ける版）に、AuthnInstant に認証した時刻を渡せる版を追加（SAML Core 2.7.2。#824）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Xml;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Touryo.Infrastructure.Public.Security;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>SAML2Client（ライブラリ）の応答の作成（IdP 側。IdP → SP）</summary>
    /// <remarks>
    /// SP 側の要求の作成（CreateRedirectRequest / CreatePostRequest）と対になる処理なので、
    /// IdP 側の処理だが、例外として同じクラスに置いている。
    ///
    /// 配備の決めは、引数で受ける（呼び出し側で持つ）。
    ///
    /// | 決め | 呼び出し側で行うこと |
    /// |---|---|
    /// | 応答を返す先（ACS URL） | **事前登録の値を使う。** 要求に書かれた値は、登録値との照合にだけ使う（SAML Core 3.4.1・Profiles 4.1.4.1） |
    /// | NameID | 要求の NameIDPolicy の Format に合わせて決める（PPID など） |
    /// | 属性 | 何を出すか（SAML2Attributes.AppendStatement の形で渡す） |
    /// | Binding | **Web SSO の応答は、HTTP-POST（CreatePostResponse）で返す。** 要求の ProtocolBinding が HTTP-Redirect でも POST で返す（SAML Profiles §4.1.2 の手順 5 は、応答の HTTP-Redirect を禁じる。#737） |
    /// | 署名の鍵 | IdP 自身の秘密鍵 |
    ///
    /// 応答・アサーションに入れる値（issuer・応答先・要求の ID・NameID など）は、特殊な文字（引用符・&lt;・&amp;）を含んでも、構造を変えずにエスケープされて入る（#700）。
    /// </remarks>
    public partial class SAML2Client
    {
        #region 設定を読む版

        /// <summary>CreateRedirectResponse（HTTP-Redirect で返す応答を作る。設定を読む版）</summary>
        /// <param name="acsUrl">string（応答を返す先。事前登録の ACS URL）</param>
        /// <param name="inResponseTo">string（要求の ID。null・空なら、InResponseTo 属性ごと省く。SAML 2.0 Core 3.2.2。#700）</param>
        /// <param name="statusCode">SAML2Enum.StatusCode</param>
        /// <param name="nameId">string（Assertion の NameID）</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="attributes">属性の並び（SAML2Attributes.AppendStatement と同じ形）。null なら出さない</param>
        /// <param name="relayState">string（要求の RelayState をそのまま返す）</param>
        /// <param name="hashAlgorithmName">HashAlgorithmName（既定は SHA256）</param>
        /// <returns>queryString（SAMLResponse・RelayState・SigAlg・Signature）</returns>
        /// <remarks>
        /// **Web SSO（AuthnRequest への応答）には使わない。CreatePostResponse を使う。**
        /// SAML Profiles §4.1.2 の手順 5 は、`&lt;Response&gt;` を HTTP-Redirect Binding で返すことを禁じている（MUST NOT。応答はブラウザの URL の長さの上限を超えやすい）。
        /// 要求の ProtocolBinding が HTTP-Redirect でも、HTTP-POST で返す（汎用認証サイトの MultiPurposeAuthSite#445 と同じ。#737）。
        ///
        /// 振る舞いは変えていない（互換のために残している）。
        ///
        /// 自由に利用できる。issuer は CmnServerParams.IssuerId、
        /// 有効期間は CmnServerParams.Saml2AssertionExpireTimeSpanFromMinutes、
        /// 鍵は CmnServerParams.RsaPfxFilePath / RsaPfxPassword。どれかが無ければ FrameworkException。
        /// </remarks>
        public static string CreateRedirectResponse(
            string acsUrl, string inResponseTo, SAML2Enum.StatusCode statusCode,
            string nameId, SAML2Enum.NameIDFormat nameIDFormat, SAML2Enum.AuthnContextClassRef authnContextClassRef,
            IEnumerable<Tuple<string, string, string, string>> attributes, string relayState,
            HashAlgorithmName? hashAlgorithmName = null)
        {
            return SAML2Client.CreateRedirectResponse(acsUrl, inResponseTo, statusCode, null,
                nameId, nameIDFormat, authnContextClassRef, attributes, relayState, hashAlgorithmName);
        }

        /// <summary>CreateRedirectResponse（HTTP-Redirect で返す応答を作る。設定を読む版。2 段目の状態コードを受ける）</summary>
        /// <param name="acsUrl">string（応答を返す先。事前登録の ACS URL）</param>
        /// <param name="inResponseTo">string（要求の ID。null・空なら、InResponseTo 属性ごと省く。SAML 2.0 Core 3.2.2。#700）</param>
        /// <param name="statusCode">SAML2Enum.StatusCode（最上位）</param>
        /// <param name="secondLevelStatusCode">SAML2Enum.SecondLevelStatusCode?（2 段目。null なら書かない。Success には渡せない）</param>
        /// <param name="nameId">string（Assertion の NameID）</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="attributes">属性の並び（SAML2Attributes.AppendStatement と同じ形）。null なら出さない</param>
        /// <param name="relayState">string（要求の RelayState をそのまま返す）</param>
        /// <param name="hashAlgorithmName">HashAlgorithmName（既定は SHA256）</param>
        /// <returns>queryString（SAMLResponse・RelayState・SigAlg・Signature）</returns>
        /// <remarks>
        /// **Web SSO（AuthnRequest への応答）には使わない。CreatePostResponse を使う**（SAML Profiles §4.1.2 の手順 5。#737）。
        /// 2 段目の扱いは SAML2Bindings.CreateResponse（2 段目の状態コードを受ける版）と同じ（#794）。
        /// 読む設定は、2 段目を受けない版と同じ。
        /// </remarks>
        public static string CreateRedirectResponse(
            string acsUrl, string inResponseTo, SAML2Enum.StatusCode statusCode, SAML2Enum.SecondLevelStatusCode? secondLevelStatusCode,
            string nameId, SAML2Enum.NameIDFormat nameIDFormat, SAML2Enum.AuthnContextClassRef authnContextClassRef,
            IEnumerable<Tuple<string, string, string, string>> attributes, string relayState,
            HashAlgorithmName? hashAlgorithmName = null)
        {
            string issuer = CmnServerParams.IssuerId;
            double expiresInSeconds = CmnServerParams.Saml2AssertionExpireTimeSpanFromMinutes * 60;

            DigitalSignX509 dsX509 = new DigitalSignX509(
                CmnServerParams.RsaPfxFilePath,
                CmnServerParams.RsaPfxPassword, hashAlgorithmName ?? HashAlgorithmName.SHA256);

            return SAML2Client.CreateRedirectResponse(issuer, acsUrl, null, inResponseTo, statusCode, secondLevelStatusCode,
                nameId, nameIDFormat, authnContextClassRef, expiresInSeconds, attributes, relayState, dsX509);
        }

        /// <summary>CreatePostResponse（HTTP-POST で返す応答を作る。設定を読む版）</summary>
        /// <param name="acsUrl">string（応答を返す先。事前登録の ACS URL）</param>
        /// <param name="inResponseTo">string（要求の ID。null・空なら、InResponseTo 属性ごと省く。SAML 2.0 Core 3.2.2。#700）</param>
        /// <param name="statusCode">SAML2Enum.StatusCode</param>
        /// <param name="nameId">string（Assertion の NameID）</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="attributes">属性の並び（SAML2Attributes.AppendStatement と同じ形）。null なら出さない</param>
        /// <returns>SAMLResponse（XML 署名して Base64 にしたもの）</returns>
        /// <remarks>
        /// 自由に利用できる。読む設定は CreateRedirectResponse（設定を読む版）と同じ。
        /// </remarks>
        public static string CreatePostResponse(
            string acsUrl, string inResponseTo, SAML2Enum.StatusCode statusCode,
            string nameId, SAML2Enum.NameIDFormat nameIDFormat, SAML2Enum.AuthnContextClassRef authnContextClassRef,
            IEnumerable<Tuple<string, string, string, string>> attributes)
        {
            return SAML2Client.CreatePostResponse(acsUrl, inResponseTo, statusCode, null,
                nameId, nameIDFormat, authnContextClassRef, attributes);
        }

        /// <summary>CreatePostResponse（HTTP-POST で返す応答を作る。設定を読む版。2 段目の状態コードを受ける）</summary>
        /// <param name="acsUrl">string（応答を返す先。事前登録の ACS URL）</param>
        /// <param name="inResponseTo">string（要求の ID。null・空なら、InResponseTo 属性ごと省く。SAML 2.0 Core 3.2.2。#700）</param>
        /// <param name="statusCode">SAML2Enum.StatusCode（最上位）</param>
        /// <param name="secondLevelStatusCode">SAML2Enum.SecondLevelStatusCode?（2 段目。null なら書かない。Success には渡せない）</param>
        /// <param name="nameId">string（Assertion の NameID）</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="attributes">属性の並び（SAML2Attributes.AppendStatement と同じ形）。null なら出さない</param>
        /// <returns>SAMLResponse（XML 署名して Base64 にしたもの）</returns>
        /// <remarks>
        /// 2 段目の扱いは SAML2Bindings.CreateResponse（2 段目の状態コードを受ける版）と同じ（#794）。
        /// 例：IsPassive="true" の要求に、画面を出さずに応えられないときは、Responder と NoPassive（SAML Core 2.0 §3.2.2.2）。
        /// 読む設定は CreateRedirectResponse（設定を読む版）と同じ。
        /// </remarks>
        public static string CreatePostResponse(
            string acsUrl, string inResponseTo, SAML2Enum.StatusCode statusCode, SAML2Enum.SecondLevelStatusCode? secondLevelStatusCode,
            string nameId, SAML2Enum.NameIDFormat nameIDFormat, SAML2Enum.AuthnContextClassRef authnContextClassRef,
            IEnumerable<Tuple<string, string, string, string>> attributes)
        {
            string issuer = CmnServerParams.IssuerId;
            double expiresInSeconds = CmnServerParams.Saml2AssertionExpireTimeSpanFromMinutes * 60;
            string pfxFilePath = CmnServerParams.RsaPfxFilePath;

#if NETSTD
            X509Certificate2 x509 = X509CertificateLoader.LoadPkcs12FromFile(pfxFilePath, CmnServerParams.RsaPfxPassword);
#else
            X509Certificate2 x509 = new X509Certificate2(pfxFilePath, CmnServerParams.RsaPfxPassword);
#endif
            return SAML2Client.CreatePostResponse(issuer, acsUrl, null, inResponseTo, statusCode, secondLevelStatusCode,
                nameId, nameIDFormat, authnContextClassRef, expiresInSeconds, attributes, x509.GetRSAPrivateKey());
        }

        #endregion

        #region 引数（鍵）で受ける版

        /// <summary>CreateRedirectResponse（HTTP-Redirect で返す応答を作る）</summary>
        /// <param name="issuer">string（IdP の entityID）</param>
        /// <param name="acsUrl">string（応答を返す先。事前登録の ACS URL。Destination・Recipient・Audience になる）</param>
        /// <param name="inResponseTo">string（要求の ID。null・空なら、InResponseTo 属性ごと省く。SAML 2.0 Core 3.2.2。#700）</param>
        /// <param name="statusCode">SAML2Enum.StatusCode（Success 以外なら Assertion を組み込まない）</param>
        /// <param name="nameId">string（Assertion の NameID）</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="expiresInSeconds">double（Assertion の有効期間（秒）。**1 未満は ArgumentOutOfRangeException**（Assertion を作る Success のとき。エラーの応答は Assertion を作らないので見ない）。#800）</param>
        /// <param name="attributes">
        /// 属性の並び（Name, FriendlyName, NameFormat, 値。SAML2Attributes.AppendStatement と同じ形）。null なら出さない
        /// </param>
        /// <param name="relayState">string（要求の RelayState をそのまま返す）</param>
        /// <param name="digitalSign">DigitalSign（IdP の秘密鍵。SigAlg もこのアルゴリズムから決まる。null は受けない）</param>
        /// <returns>queryString（SAMLResponse・RelayState・SigAlg・Signature）</returns>
        /// <remarks>
        /// **Web SSO（AuthnRequest への応答）には使わない。CreatePostResponse を使う。**
        /// SAML Profiles §4.1.2 の手順 5 は、`&lt;Response&gt;` を HTTP-Redirect Binding で返すことを禁じている（MUST NOT。応答はブラウザの URL の長さの上限を超えやすい）。
        /// 要求の ProtocolBinding が HTTP-Redirect でも、HTTP-POST で返す（汎用認証サイトの MultiPurposeAuthSite#445 と同じ。#737）。
        /// 振る舞いは変えていない（互換のために残している）。
        ///
        /// 自由に利用できる。
        /// </remarks>
        public static string CreateRedirectResponse(
            string issuer, string acsUrl, string inResponseTo, SAML2Enum.StatusCode statusCode,
            string nameId, SAML2Enum.NameIDFormat nameIDFormat, SAML2Enum.AuthnContextClassRef authnContextClassRef,
            double expiresInSeconds, IEnumerable<Tuple<string, string, string, string>> attributes,
            string relayState, DigitalSign digitalSign)
        {
            return SAML2Client.CreateRedirectResponse(issuer, acsUrl, null, inResponseTo, statusCode,
                nameId, nameIDFormat, authnContextClassRef, expiresInSeconds, attributes, relayState, digitalSign);
        }

        /// <summary>CreateRedirectResponse（HTTP-Redirect で返す応答を作る。Audience を指定する版）</summary>
        /// <param name="issuer">string（IdP の entityID）</param>
        /// <param name="acsUrl">string（応答を返す先。事前登録の ACS URL。Destination・Recipient になる）</param>
        /// <param name="audience">string（Audience に入れる SP の entityID。null・空なら、従来どおり acsUrl）</param>
        /// <param name="inResponseTo">string（要求の ID。null・空なら、InResponseTo 属性ごと省く。SAML 2.0 Core 3.2.2。#700）</param>
        /// <param name="statusCode">SAML2Enum.StatusCode（Success 以外なら Assertion を組み込まない）</param>
        /// <param name="nameId">string（Assertion の NameID）</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="expiresInSeconds">double（Assertion の有効期間（秒）。**1 未満は ArgumentOutOfRangeException**（Assertion を作る Success のとき。エラーの応答は Assertion を作らないので見ない）。#800）</param>
        /// <param name="attributes">属性の並び（SAML2Attributes.AppendStatement と同じ形）。null なら出さない</param>
        /// <param name="relayState">string（要求の RelayState をそのまま返す）</param>
        /// <param name="digitalSign">DigitalSign（IdP の秘密鍵。SigAlg もこのアルゴリズムから決まる。null は受けない）</param>
        /// <returns>queryString（SAMLResponse・RelayState・SigAlg・Signature）</returns>
        /// <remarks>
        /// **Web SSO（AuthnRequest への応答）には使わない。CreatePostResponse を使う。**
        /// SAML Profiles §4.1.2 の手順 5 は、`&lt;Response&gt;` を HTTP-Redirect Binding で返すことを禁じている（MUST NOT。応答はブラウザの URL の長さの上限を超えやすい）。
        /// 要求の ProtocolBinding が HTTP-Redirect でも、HTTP-POST で返す（汎用認証サイトの MultiPurposeAuthSite#445 と同じ。#737）。
        /// 振る舞いは変えていない（互換のために残している）。
        ///
        /// 自由に利用できる（#693）。
        /// **Audience には、SP の一意の識別子（entityID）を入れる**（SAML Profiles 4.1.4.2）。
        /// audience を受けない版は、Audience に acsUrl を入れる（従来の振る舞い）。
        /// SP の entityID は、要求の Issuer の値を、登録と照合してから渡す。
        /// </remarks>
        public static string CreateRedirectResponse(
            string issuer, string acsUrl, string audience, string inResponseTo, SAML2Enum.StatusCode statusCode,
            string nameId, SAML2Enum.NameIDFormat nameIDFormat, SAML2Enum.AuthnContextClassRef authnContextClassRef,
            double expiresInSeconds, IEnumerable<Tuple<string, string, string, string>> attributes,
            string relayState, DigitalSign digitalSign)
        {
            return SAML2Client.CreateRedirectResponse(issuer, acsUrl, audience, inResponseTo, statusCode, null,
                nameId, nameIDFormat, authnContextClassRef, expiresInSeconds, attributes, relayState, digitalSign);
        }

        /// <summary>CreateRedirectResponse（HTTP-Redirect で返す応答を作る。Audience を指定する版。2 段目の状態コードを受ける）</summary>
        /// <param name="issuer">string（IdP の entityID）</param>
        /// <param name="acsUrl">string（応答を返す先。事前登録の ACS URL。Destination・Recipient になる）</param>
        /// <param name="audience">string（Audience に入れる SP の entityID。null・空なら、従来どおり acsUrl）</param>
        /// <param name="inResponseTo">string（要求の ID。null・空なら、InResponseTo 属性ごと省く。SAML 2.0 Core 3.2.2。#700）</param>
        /// <param name="statusCode">SAML2Enum.StatusCode（最上位。Success 以外なら Assertion を組み込まない）</param>
        /// <param name="secondLevelStatusCode">SAML2Enum.SecondLevelStatusCode?（2 段目。null なら書かない。Success には渡せない）</param>
        /// <param name="nameId">string（Assertion の NameID）</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="expiresInSeconds">double（Assertion の有効期間（秒）。**1 未満は ArgumentOutOfRangeException**（Assertion を作る Success のとき。エラーの応答は Assertion を作らないので見ない）。#800）</param>
        /// <param name="attributes">属性の並び（SAML2Attributes.AppendStatement と同じ形）。null なら出さない</param>
        /// <param name="relayState">string（要求の RelayState をそのまま返す）</param>
        /// <param name="digitalSign">DigitalSign（IdP の秘密鍵。SigAlg もこのアルゴリズムから決まる。null は受けない）</param>
        /// <returns>queryString（SAMLResponse・RelayState・SigAlg・Signature）</returns>
        /// <remarks>
        /// **Web SSO（AuthnRequest への応答）には使わない。CreatePostResponse を使う**（SAML Profiles §4.1.2 の手順 5。#737）。
        /// 2 段目の扱いは SAML2Bindings.CreateResponse（2 段目の状態コードを受ける版）と同じ（#794）。
        /// Audience の扱いは、2 段目を受けない版と同じ。
        /// </remarks>
        public static string CreateRedirectResponse(
            string issuer, string acsUrl, string audience, string inResponseTo,
            SAML2Enum.StatusCode statusCode, SAML2Enum.SecondLevelStatusCode? secondLevelStatusCode,
            string nameId, SAML2Enum.NameIDFormat nameIDFormat, SAML2Enum.AuthnContextClassRef authnContextClassRef,
            double expiresInSeconds, IEnumerable<Tuple<string, string, string, string>> attributes,
            string relayState, DigitalSign digitalSign)
        {
            if (digitalSign == null)
            {
                throw new ArgumentNullException(nameof(digitalSign));
            }

            string id;
            XmlDocument response = SAML2Client.BuildResponse(issuer, acsUrl, audience, inResponseTo, statusCode, secondLevelStatusCode,
                nameId, nameIDFormat, authnContextClassRef, expiresInSeconds, attributes, null, out id);

            return SAML2Bindings.EncodeAndSignRedirect(
                SAML2Enum.RequestOrResponse.Response, response.OuterXml, relayState, digitalSign);
        }

        /// <summary>CreatePostResponse（HTTP-POST で返す応答を作る）</summary>
        /// <param name="issuer">string（IdP の entityID）</param>
        /// <param name="acsUrl">string（応答を返す先。事前登録の ACS URL）</param>
        /// <param name="inResponseTo">string（要求の ID。null・空なら、InResponseTo 属性ごと省く。SAML 2.0 Core 3.2.2。#700）</param>
        /// <param name="statusCode">SAML2Enum.StatusCode（Success 以外なら Assertion を組み込まない）</param>
        /// <param name="nameId">string（Assertion の NameID）</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="expiresInSeconds">double（Assertion の有効期間（秒）。**1 未満は ArgumentOutOfRangeException**（Assertion を作る Success のとき。エラーの応答は Assertion を作らないので見ない）。#800）</param>
        /// <param name="attributes">属性の並び（SAML2Attributes.AppendStatement と同じ形）。null なら出さない</param>
        /// <param name="rsa">RSA（IdP の秘密鍵。null は受けない）</param>
        /// <returns>SAMLResponse（XML 署名して Base64 にしたもの。RelayState は呼び出し側でフォームに載せる）</returns>
        /// <remarks>自由に利用できる。</remarks>
        public static string CreatePostResponse(
            string issuer, string acsUrl, string inResponseTo, SAML2Enum.StatusCode statusCode,
            string nameId, SAML2Enum.NameIDFormat nameIDFormat, SAML2Enum.AuthnContextClassRef authnContextClassRef,
            double expiresInSeconds, IEnumerable<Tuple<string, string, string, string>> attributes,
            RSA rsa)
        {
            return SAML2Client.CreatePostResponse(issuer, acsUrl, null, inResponseTo, statusCode,
                nameId, nameIDFormat, authnContextClassRef, expiresInSeconds, attributes, rsa);
        }

        /// <summary>CreatePostResponse（HTTP-POST で返す応答を作る。Audience を指定する版）</summary>
        /// <param name="issuer">string（IdP の entityID）</param>
        /// <param name="acsUrl">string（応答を返す先。事前登録の ACS URL）</param>
        /// <param name="audience">string（Audience に入れる SP の entityID。null・空なら、従来どおり acsUrl）</param>
        /// <param name="inResponseTo">string（要求の ID。null・空なら、InResponseTo 属性ごと省く。SAML 2.0 Core 3.2.2。#700）</param>
        /// <param name="statusCode">SAML2Enum.StatusCode（Success 以外なら Assertion を組み込まない）</param>
        /// <param name="nameId">string（Assertion の NameID）</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="expiresInSeconds">double（Assertion の有効期間（秒）。**1 未満は ArgumentOutOfRangeException**（Assertion を作る Success のとき。エラーの応答は Assertion を作らないので見ない）。#800）</param>
        /// <param name="attributes">属性の並び（SAML2Attributes.AppendStatement と同じ形）。null なら出さない</param>
        /// <param name="rsa">RSA（IdP の秘密鍵。null は受けない）</param>
        /// <returns>SAMLResponse（XML 署名して Base64 にしたもの。RelayState は呼び出し側でフォームに載せる）</returns>
        /// <remarks>
        /// 自由に利用できる（#693）。Audience の扱いは、CreateRedirectResponse（Audience を指定する版）と同じ。
        /// </remarks>
        public static string CreatePostResponse(
            string issuer, string acsUrl, string audience, string inResponseTo, SAML2Enum.StatusCode statusCode,
            string nameId, SAML2Enum.NameIDFormat nameIDFormat, SAML2Enum.AuthnContextClassRef authnContextClassRef,
            double expiresInSeconds, IEnumerable<Tuple<string, string, string, string>> attributes,
            RSA rsa)
        {
            return SAML2Client.CreatePostResponse(issuer, acsUrl, audience, inResponseTo, statusCode, null,
                nameId, nameIDFormat, authnContextClassRef, expiresInSeconds, attributes, rsa);
        }

        /// <summary>CreatePostResponse（HTTP-POST で返す応答を作る。Audience を指定する版。2 段目の状態コードを受ける）</summary>
        /// <param name="issuer">string（IdP の entityID）</param>
        /// <param name="acsUrl">string（応答を返す先。事前登録の ACS URL）</param>
        /// <param name="audience">string（Audience に入れる SP の entityID。null・空なら、従来どおり acsUrl）</param>
        /// <param name="inResponseTo">string（要求の ID。null・空なら、InResponseTo 属性ごと省く。SAML 2.0 Core 3.2.2。#700）</param>
        /// <param name="statusCode">SAML2Enum.StatusCode（最上位。Success 以外なら Assertion を組み込まない）</param>
        /// <param name="secondLevelStatusCode">SAML2Enum.SecondLevelStatusCode?（2 段目。null なら書かない。Success には渡せない）</param>
        /// <param name="nameId">string（Assertion の NameID）</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="expiresInSeconds">double（Assertion の有効期間（秒）。**1 未満は ArgumentOutOfRangeException**（Assertion を作る Success のとき。エラーの応答は Assertion を作らないので見ない）。#800）</param>
        /// <param name="attributes">属性の並び（SAML2Attributes.AppendStatement と同じ形）。null なら出さない</param>
        /// <param name="rsa">RSA（IdP の秘密鍵。null は受けない）</param>
        /// <returns>SAMLResponse（XML 署名して Base64 にしたもの。RelayState は呼び出し側でフォームに載せる）</returns>
        /// <remarks>
        /// 2 段目の扱いは SAML2Bindings.CreateResponse（2 段目の状態コードを受ける版）と同じ（#794）。
        /// 例：IsPassive="true" の要求に、画面を出さずに応えられないときは、Responder と NoPassive（SAML Core 2.0 §3.2.2.2）。
        /// Audience の扱いは、CreateRedirectResponse（Audience を指定する版）と同じ。
        /// </remarks>
        public static string CreatePostResponse(
            string issuer, string acsUrl, string audience, string inResponseTo,
            SAML2Enum.StatusCode statusCode, SAML2Enum.SecondLevelStatusCode? secondLevelStatusCode,
            string nameId, SAML2Enum.NameIDFormat nameIDFormat, SAML2Enum.AuthnContextClassRef authnContextClassRef,
            double expiresInSeconds, IEnumerable<Tuple<string, string, string, string>> attributes,
            RSA rsa)
        {
            return SAML2Client.CreatePostResponseCore(issuer, acsUrl, audience, inResponseTo, statusCode, secondLevelStatusCode,
                nameId, nameIDFormat, authnContextClassRef, expiresInSeconds, attributes, null, rsa);
        }

        /// <summary>CreatePostResponse（Audience・2 段目の状態コードを受け、AuthnInstant に認証した時刻を渡す版。#824）</summary>
        /// <param name="issuer">string（IdP の entityID）</param>
        /// <param name="acsUrl">string（応答を返す先。事前登録の ACS URL）</param>
        /// <param name="audience">string（Audience に入れる SP の entityID。null・空なら、従来どおり acsUrl）</param>
        /// <param name="inResponseTo">string（要求の ID。null・空なら、InResponseTo 属性ごと省く。SAML 2.0 Core 3.2.2。#700）</param>
        /// <param name="statusCode">SAML2Enum.StatusCode（最上位。Success 以外なら Assertion を組み込まない）</param>
        /// <param name="secondLevelStatusCode">SAML2Enum.SecondLevelStatusCode?（2 段目。null なら書かない。Success には渡せない）</param>
        /// <param name="nameId">string（Assertion の NameID）</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="expiresInSeconds">double（Assertion の有効期間（秒）。**1 未満は ArgumentOutOfRangeException**（Success のとき）。#800）</param>
        /// <param name="attributes">属性の並び（SAML2Attributes.AppendStatement と同じ形）。null なら出さない</param>
        /// <param name="authnInstant">
        /// DateTime（利用者を認証した時刻。Assertion の AuthnInstant になる。SAML Core 2.0 2.7.2）。
        /// DateTimeKind.Local は UTC に直し、Unspecified は UTC として扱う。**今より後の時刻は ArgumentOutOfRangeException**（Success のとき）
        /// </param>
        /// <param name="rsa">RSA（IdP の秘密鍵。null は受けない）</param>
        /// <returns>SAMLResponse（XML 署名して Base64 にしたもの。RelayState は呼び出し側でフォームに載せる）</returns>
        /// <remarks>
        /// 自由に利用できる。authnInstant のほかは、受けない版と同じ（remarks を参照）。
        /// **受けない版は、AuthnInstant に今の時刻を入れる**ので、IdP のセッションが古くても、SP には「今、認証した」と伝わる。
        /// SP が認証の古さで再認証を求めるなら、この版で、IdP のセッションを作った時刻を渡す（SAML2Bindings.CreateAssertion の同じ版を参照）。
        /// エラーの応答（Success 以外）は Assertion を作らないので、authnInstant を使わない。
        /// **authnInstant を受けるのは、応答を作る版のうち、この版だけ**（設定を読む版・Audience を受けない版・CreateRedirectResponse には無い。#824）。
        /// **今より後の時刻は断る**（時計のずれの猶予は無い）。IdP を複数台で動かし、別の台の時計で記録した時刻を渡すなら、台の時計を合わせるか、今より後なら今に丸めてから渡す。
        /// </remarks>
        public static string CreatePostResponse(
            string issuer, string acsUrl, string audience, string inResponseTo,
            SAML2Enum.StatusCode statusCode, SAML2Enum.SecondLevelStatusCode? secondLevelStatusCode,
            string nameId, SAML2Enum.NameIDFormat nameIDFormat, SAML2Enum.AuthnContextClassRef authnContextClassRef,
            double expiresInSeconds, IEnumerable<Tuple<string, string, string, string>> attributes,
            DateTime authnInstant, RSA rsa)
        {
            return SAML2Client.CreatePostResponseCore(issuer, acsUrl, audience, inResponseTo, statusCode, secondLevelStatusCode,
                nameId, nameIDFormat, authnContextClassRef, expiresInSeconds, attributes, authnInstant, rsa);
        }

        #endregion

        #region private

        /// <summary>CreatePostResponse の本体（authnInstant が null なら、AuthnInstant は今の時刻。#824）</summary>
        private static string CreatePostResponseCore(
            string issuer, string acsUrl, string audience, string inResponseTo,
            SAML2Enum.StatusCode statusCode, SAML2Enum.SecondLevelStatusCode? secondLevelStatusCode,
            string nameId, SAML2Enum.NameIDFormat nameIDFormat, SAML2Enum.AuthnContextClassRef authnContextClassRef,
            double expiresInSeconds, IEnumerable<Tuple<string, string, string, string>> attributes,
            DateTime? authnInstant, RSA rsa)
        {
            if (rsa == null)
            {
                throw new ArgumentNullException(nameof(rsa));
            }

            string id;
            XmlDocument response = SAML2Client.BuildResponse(issuer, acsUrl, audience, inResponseTo, statusCode, secondLevelStatusCode,
                nameId, nameIDFormat, authnContextClassRef, expiresInSeconds, attributes, authnInstant, out id);

            return SAML2Bindings.EncodeAndSignPost(response.OuterXml, id, rsa);
        }

        /// <summary>応答（署名前）を組み立てる</summary>
        /// <param name="issuer">string</param>
        /// <param name="acsUrl">string</param>
        /// <param name="audience">string（Audience に入れる SP の entityID。null・空なら acsUrl）</param>
        /// <param name="inResponseTo">string</param>
        /// <param name="statusCode">SAML2Enum.StatusCode</param>
        /// <param name="secondLevelStatusCode">SAML2Enum.SecondLevelStatusCode?（null なら書かない。#794）</param>
        /// <param name="nameId">string</param>
        /// <param name="nameIDFormat">SAML2Enum.NameIDFormat</param>
        /// <param name="authnContextClassRef">SAML2Enum.AuthnContextClassRef</param>
        /// <param name="expiresInSeconds">double（Assertion の有効期間（秒）。**1 未満は ArgumentOutOfRangeException**（Assertion を作る Success のとき。エラーの応答は Assertion を作らないので見ない）。#800）</param>
        /// <param name="attributes">IEnumerable</param>
        /// <param name="authnInstant">DateTime?（認証した時刻。null なら今の時刻。#824）</param>
        /// <param name="id">out string（Response の ID）</param>
        /// <returns>XmlDocument（Response）</returns>
        /// <remarks>
        /// Assertion は、成功のときだけ組み込む（エラー応答は Status だけで正当。SAML Core 3.2.2・Profiles 4.1.4.2）。
        /// 属性は、署名の前に Assertion へ足す（後から足すと署名が合わなくなる）。
        /// </remarks>
        private static XmlDocument BuildResponse(
            string issuer, string acsUrl, string audience, string inResponseTo,
            SAML2Enum.StatusCode statusCode, SAML2Enum.SecondLevelStatusCode? secondLevelStatusCode,
            string nameId, SAML2Enum.NameIDFormat nameIDFormat, SAML2Enum.AuthnContextClassRef authnContextClassRef,
            double expiresInSeconds, IEnumerable<Tuple<string, string, string, string>> attributes,
            DateTime? authnInstant, out string id)
        {
            if (string.IsNullOrEmpty(issuer))
            {
                throw new ArgumentNullException(nameof(issuer));
            }

            if (string.IsNullOrEmpty(acsUrl))
            {
                throw new ArgumentNullException(nameof(acsUrl));
            }

            XmlDocument response = SAML2Bindings.CreateResponse(issuer, acsUrl, inResponseTo, statusCode, secondLevelStatusCode, out id);

            if (statusCode == SAML2Enum.StatusCode.Success)
            {
                string assertionId;
                // Audience は、与えられれば SP の entityID、無ければ従来どおり ACS URL（#693）
                // AuthnInstant は、渡されれば認証した時刻、無ければ今の時刻（#824）
                XmlDocument assertion = authnInstant.HasValue
                    ? SAML2Bindings.CreateAssertion(
                        inResponseTo, issuer, nameId, nameIDFormat, authnContextClassRef,
                        expiresInSeconds, acsUrl, audience, authnInstant.Value, out assertionId)
                    : SAML2Bindings.CreateAssertion(
                        inResponseTo, issuer, nameId, nameIDFormat, authnContextClassRef,
                        expiresInSeconds, acsUrl, audience, out assertionId);

                if (attributes != null)
                {
                    SAML2Attributes.AppendStatement(assertion, attributes);
                }

                response.DocumentElement.AppendChild(response.ImportNode(assertion.DocumentElement, true));
            }

            return response;
        }

        #endregion
    }
}
