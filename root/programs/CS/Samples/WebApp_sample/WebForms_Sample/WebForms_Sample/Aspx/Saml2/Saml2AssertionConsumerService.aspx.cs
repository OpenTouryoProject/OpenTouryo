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
//* クラス名        ：Saml2AssertionConsumerService
//* クラス日本語名  ：SAML2 の応答を受ける画面（ACS。HTTP-POST。HTTP-Redirect も受ける）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/11/04  玄人 幸道         新規作成（#649）
//*  2026/11/14  玄人 幸道         Audience を SP の entityID（SpRp_Saml2SpEntityId）と照合する版に替えた（空なら従来どおり ACS の URL。#693）
//*  2026/12/02  玄人 幸道         HTTP-POST の応答を受けるようにした（HTTP-Redirect も受ける。SAML Profiles §4.1.2 の手順 5。MultiPurposeAuthSite#445 への追随。#737）
//*  2026/12/02  玄人 幸道         外部ログインの途中の状態を、セッションから SameSite=None の Cookie（ExternalLoginStateCookie）に移した（IdP が別のサイトでも戻りで読める。#738）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;

using System.Web.Security;

using Touryo.Infrastructure.Business.Util;
using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Framework.Util;

namespace WebForms_Sample.Aspx.Saml2
{
    /// <summary>SAML2 の応答を受ける画面（ACS。HTTP-POST。HTTP-Redirect も受ける）</summary>
    /// <remarks>
    /// 要求は Start/login.aspx（btnButton3）が出す。
    /// **検証は SAML2Client.VerifyResponseWithReason**（署名・Issuer・Audience・Recipient・InResponseTo・RelayState・期限）。
    /// **使ってよいかの判断は IsValid だけで行う。**
    /// **Forms 認証の対象外にする**（Web.config の location。未認証で受けるため）。
    /// </remarks>
    public partial class Saml2AssertionConsumerService : System.Web.UI.Page
    {
        #region 応答（ACS）

        /// <summary>Page_Load</summary>
        /// <param name="sender">object</param>
        /// <param name="e">EventArgs</param>
        protected async void Page_Load(object sender, EventArgs e)
        {
            //  **POST Binding**（要求で求めた形。#737）：署名は XML の中。本文の SAMLResponse・RelayState を使う。
            //  **Redirect Binding**（Redirect で返す IdP のために残す。仕様には反する）：クエリ文字列そのものが署名の対象。受け取ったままの値（RawUrl）を使う。
            //  **CSRF のトークンは確かめない**（IdP からの POST には付かない）。自分が送った要求への応答かは、RelayState と要求の ID で確かめる。
            string queryString = "";
            string samlResponse = null;
            string relayState = null;
            if (Request.HttpMethod == "POST")
            {
                samlResponse = Request.Form["SAMLResponse"];
                relayState = Request.Form["RelayState"];
            }
            else
            {
                string rawUrl = Request.RawUrl ?? "";
                int q = rawUrl.IndexOf('?');
                queryString = (q < 0) ? "" : rawUrl.Substring(q + 1);
                relayState = Request.QueryString["RelayState"];
            }

            // 控えた RelayState・要求の ID を読む（**1 度しか使わない。読んだら Cookie を消す**。#738）
            //   鍵は、要求を出す画面（Start/login.aspx）の定数。
            Dictionary<string, string> saved = ExternalLoginStateCookie.Load(this.Context);
            string expectedRelayState, expectedRequestId;
            saved.TryGetValue(Start.login.StateKeySaml2RelayState, out expectedRelayState);
            saved.TryGetValue(Start.login.StateKeySaml2RequestId, out expectedRequestId);

            if (string.IsNullOrEmpty(expectedRelayState) || string.IsNullOrEmpty(expectedRequestId))
            {
                // 自分が送った要求への応答ではない
                return;
            }

            // **署名を検証する鍵は、メタデータの署名鍵**（ロールオーバー中は複数。順に試す）
            SAML2Metadata metadata = await SAML2Metadata.GetAsync();
            List<RSA> keys = (metadata == null) ? new List<RSA>() : metadata.GetSigningKeys();

            // **Audience は、自分（SP）の entityID（SpRp_Saml2SpEntityId）と照合する**（SAML Profiles 4.1.4.2。空なら、従来どおり ACS の URL と。#693）
            SAML2VerifyResult result = SAML2Client.VerifyResponseWithReason(
                queryString, samlResponse, keys,
                CmnClientParams.SpRp_Saml2EntityId, CmnClientParams.SpRp_Saml2SpEntityId, CmnClientParams.SpRp_Saml2AcsUri,
                expectedRequestId, relayState, expectedRelayState, null);

            //  **識別子は NameID**（IdP の entityID と組で使う）。**Transient は受けない**（毎回変わる。SAML Core 8.3.8）。
            if (!result.IsValid
                || string.IsNullOrEmpty(result.NameId)
                || result.NameIdFormat == SAML2Enum.NameIDFormat.Transient)
            {
                // ログインに失敗（OAuth2/OAuth2AuthorizationCodeGrantClient.aspx と同じく、何も出さない）
                return;
            }

            // ログインに成功
            //   **識別子は NameID**（Forms 認証の名前）。**表示名は属性の mail**（MyUserInfo。無ければ NameID）。
            string email = SAML2Attributes.GetEmail(result.Attributes);
            FormsAuthentication.RedirectFromLoginPage(result.NameId, false);
            MyUserInfo ui = new MyUserInfo(string.IsNullOrEmpty(email) ? result.NameId : email, Request.UserHostAddress);
            UserInfoHandle.SetUserInformation(ui);
        }

        #endregion
    }
}
