//**********************************************************************************
//* サンプル画面（Ｐ層）
//**********************************************************************************

// サンプル画面なので、必要に応じて流用 or 削除して下さい。

//**********************************************************************************
//* クラス名        ：login
//* クラス日本語名  ：ログイン画面（Forms認証対応）
//*
//* 作成日時        ：－
//* 作成者          ：－
//* 更新履歴        ：－
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  20xx/xx/xx  ＸＸ ＸＸ         ＸＸＸＸ
//*  2026/11/04  玄人 幸道         外部ログインの要求を、MPAS のスタブに合わせた（prompt=none を外す・値をエンコード。#649）
//*  2026/11/04  玄人 幸道         SAML2 の外部ログイン（btnButton3）を追加した（#649）
//*  2026/11/05  玄人 幸道         外部ログインの IdP へは、基盤の画面遷移を通さずに送る（ウィンドウ GUID を付け足さない。#649）
//*  2026/11/14  玄人 幸道         SAML2 の要求に送り先（Destination）を入れる版に替えた（#693）
//*  2026/12/02  玄人 幸道         SAML2 の応答を HTTP-POST で求めるようにした（SAML Profiles §4.1.2 の手順 5。MultiPurposeAuthSite#445 への追随。#737）
//*  2026/12/02  玄人 幸道         外部ログインの途中の状態を、セッションから SameSite=None の Cookie（ExternalLoginStateCookie）に移した（IdP が別のサイトでも戻りで読める。#738）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web.Security;

using Touryo.Infrastructure.Business.Presentation;
using Touryo.Infrastructure.Business.Util;
using Touryo.Infrastructure.Framework.Presentation;
using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Framework.Util;
using Touryo.Infrastructure.Public.Security.Pwd;

namespace WebForms_Sample.Aspx.Start
{
    /// <summary>ログイン画面（Forms認証対応）</summary>
    public partial class login : MyBaseController
    {
        #region 定数（外部ログインの状態のキー）

        //  **外部ログインの途中の状態は、セッションではなく ExternalLoginStateCookie に入れる**（#738）。
        //  IdP が別のサイトにあると、戻りでセッションの Cookie が送られないため。
        //  **鍵は、戻りの画面（OAuth2AuthorizationCodeGrantClient.aspx・Saml2AssertionConsumerService.aspx）と同じ値にする。**

        /// <summary>OIDC の nonce</summary>
        internal const string StateKeyNonce = "nonce";

        /// <summary>OIDC の state</summary>
        internal const string StateKeyState = "state";

        /// <summary>SAML2 の RelayState</summary>
        internal const string StateKeySaml2RelayState = "saml2_relay_state";

        /// <summary>SAML2 の AuthnRequest の ID（応答の InResponseTo と照合する）</summary>
        internal const string StateKeySaml2RequestId = "saml2_request_id";

        #endregion

        #region コンストラクタ

        /// <summary>constructor</summary>
        public login()
        {
            this.IsNoSession = true;
        }

        #endregion

        #region Page LoadのUOCメソッド

        /// <summary>
        /// Page LoadのUOCメソッド（個別：初回Load）
        /// </summary>
        /// <remarks>
        /// 実装必須
        /// </remarks>
        protected override void UOC_FormInit()
        {
            // Form初期化（初回Load）時に実行する処理を実装する

            // TODO:
            // ここでは何もしない

            // Session消去
            this.FxSessionAbandon();
        }

        /// <summary>
        /// Page LoadのUOCメソッド（個別：Post Back）
        /// </summary>
        /// <remarks>
        /// 実装必須
        /// </remarks>
        protected override void UOC_FormInit_PostBack()
        {
            // Form初期化（Post Back）時に実行する処理を実装する

            // TODO:
            // ここでは何もしない

            // btnButton1, 2, 3のイベントであれば、Session消去しない
            if (Request.Form["ctl00$ContentPlaceHolder_A$btnButton1"] == null
                && Request.Form["ctl00$ContentPlaceHolder_A$btnButton2"] == null
                && Request.Form["ctl00$ContentPlaceHolder_A$btnButton3"] == null)
            {
                // Session消去
                this.FxSessionAbandon();
            }
        }

        #endregion

        #region Event Handler

        /// <summary>ログイン</summary>
        /// <param name="fxEventArgs">Event Handlerの共通引数</param>
        /// <returns>URL</returns>
        protected string UOC_btnButton1_Click(FxEventArgs fxEventArgs)
        {
            // ここで、入力されたユーザIDと、パスワードをチェックし、ユーザ認証する。

            if (!string.IsNullOrEmpty(this.txtUserID.Text))  // 現時点では、全て(空文字以外)認証する。
            {
                // 認証か完了した場合、認証チケットを生成し、元のページにRedirectする。
                // 第２引数は、「クライアントがCookieを永続化（ファイルとして保存）するかどうか。」
                // を設定する引数であるが、セキュリティを考慮して、falseの設定を勧める。
                FormsAuthentication.RedirectFromLoginPage(this.txtUserID.Text, false);

                // 認証情報を保存する。
                MyUserInfo ui = new MyUserInfo(this.txtUserID.Text, Request.UserHostAddress);
                UserInfoHandle.SetUserInformation(ui);
            }
            else
            {
                // 認証に失敗した場合は、Messageを表示する
                this.lblMessage.Text = "認証に失敗しました。ユーザIDか、パスワードが間違っています。";

                // Session消去
                this.FxSessionAbandon();
            }

            // 画面遷移はしない（基盤に任せるため）。
            return string.Empty;
        }

        /// <summary>外部ログイン</summary>
        /// <param name="fxEventArgs">Event Handlerの共通引数</param>
        /// <returns>URL</returns>
        /// <remarks>
        /// OIDC の認可コード フロー。応答は OAuth2/OAuth2AuthorizationCodeGrantClient.aspx が受ける。
        /// **prompt=none は付けない。** IdP にまだセッションが無いと、
        /// ログイン画面を出さずに login_required で戻ってしまう（OpenID Connect Core 1.0 3.1.2.1）。
        /// **IdP へは Response.Redirect で直接送る**（RedirectToIdP。基盤の画面遷移はウィンドウ GUID を付け足すため）。
        /// </remarks>
        protected string UOC_btnButton2_Click(FxEventArgs fxEventArgs)
        {
            // **state・nonce を控え、応答と照合する**（CSRF・リプレイ。IdP が別のサイトでも読めるよう、Cookie に入れる。#738）
            string state = GetPassword.Base64UrlSecret(32);
            string nonce = GetPassword.Base64UrlSecret(32);
            ExternalLoginStateCookie.Save(this.Context, new Dictionary<string, string>()
            {
                { login.StateKeyState, state },
                { login.StateKeyNonce, nonce }
            });

            return this.RedirectToIdP(CmnClientParams.SpRp_AuthRequestUri
                + "?client_id=" + Uri.EscapeDataString(OAuth2AndOIDCParams.ClientID)
                + "&response_type=code"
                + "&scope=" + Uri.EscapeDataString("openid profile email phone address roles")
                + "&state=" + Uri.EscapeDataString(state)
                + "&nonce=" + Uri.EscapeDataString(nonce)
                + "&redirect_uri=" + Uri.EscapeDataString(CmnClientParams.SpRp_RedirectUri));
        }

        /// <summary>外部ログイン（SAML2）</summary>
        /// <param name="fxEventArgs">Event Handlerの共通引数</param>
        /// <returns>URL</returns>
        /// <remarks>
        /// 応答は Saml2/Saml2AssertionConsumerService.aspx が受ける。
        /// **IdP の SSO の口は、メタデータ（SpRp_Saml2MetadataUri）から引く**（entityID は SpRp_Saml2EntityId と照合する）。
        /// **要求は HTTP-Redirect で送り、応答は HTTP-POST で求める**（要求の ProtocolBinding。#737）。
        /// SAML Profiles §4.1.2 の手順 5 は、応答を HTTP-Redirect で返すことを禁じている（汎用認証サイトも、MultiPurposeAuthSite#445 から POST だけで返す）。
        /// **NameID は Persistent を求める**（SP ごとに固定の値。識別子にする。SAML Core 8.3.7）。
        /// 要求には SpRp_RsaPfxFilePath の鍵で署名する（IdP が WantAuthnRequestsSigned）。
        /// **Issuer は "http://" ＋ client_id**（汎用認証サイトは、Issuer から client_id を引く）。
        /// **IdP へは Response.Redirect で直接送る**（RedirectToIdP）。基盤の画面遷移は、署名した URL の後ろに
        /// ウィンドウ GUID（BrowserWindowGUID）を付け足し、IdP が全体を署名の対象として扱うと検証に失敗するため（#649）。
        /// </remarks>
        protected string UOC_btnButton3_Click(FxEventArgs fxEventArgs)
        {
            // **イベント ハンドラは同期なので、別スレッドで待つ**（同期コンテキストでの .Result はデッドロックしうる）
            SAML2Metadata metadata = Task.Run(() => SAML2Metadata.GetAsync()).Result;
            if (metadata == null || string.IsNullOrEmpty(metadata.SsoRedirectLocation))
            {
                // メタデータが引けない（IdP が動いていない、entityID が違う）
                this.lblMessage.Text = "SAML2 の IdP のメタデータを取得できませんでした。";
                return string.Empty;
            }

            // **RelayState と要求の ID を控え、応答と照合する**（CSRF・応答の差し替え。IdP が別のサイトでも読めるよう、Cookie に入れる。#738）
            string relayState = GetPassword.Base64UrlSecret(32);
            string id = "";
            // **送り先（Destination）は、メタデータの SSO の口**（署名した要求には要る。SAML Bindings 3.4.5.2。#693）
            // **応答の Binding（ProtocolBinding）は HTTP-POST を求める**（要求そのものは Redirect で送る。#737）
            string queryString = SAML2Client.CreateRedirectRequest(
                SAML2Enum.RequestOrResponse.Request,
                SAML2Enum.ProtocolBinding.HttpPost,
                SAML2Enum.NameIDFormat.Persistent,
                "http://" + OAuth2AndOIDCParams.ClientID,
                CmnClientParams.SpRp_Saml2AcsUri, metadata.SsoRedirectLocation, relayState, out id);

            ExternalLoginStateCookie.Save(this.Context, new Dictionary<string, string>()
            {
                { login.StateKeySaml2RelayState, relayState },
                { login.StateKeySaml2RequestId, id }
            });

            return this.RedirectToIdP(metadata.SsoRedirectLocation + "?" + queryString);
        }

        /// <summary>外部の IdP へ、URL をそのまま送る（基盤の画面遷移を通さない）</summary>
        /// <param name="url">IdP の URL（クエリ文字列を含む）</param>
        /// <returns>空文字（基盤の画面遷移はしない）</returns>
        /// <remarks>
        /// 基盤の画面遷移（FxRedirect）は、遷移先の URL にウィンドウ GUID（BrowserWindowGUID）を付け足す。
        /// 外部の IdP には要らない値で、**SAML2 の Redirect Binding の要求では、署名した URL を変えてしまう**（#649）。
        /// **例外を使わない形で送る**（Redirect(url, false) と CompleteRequest）。イベント ハンドラはレイトバインドで呼ばれるので、
        /// Response.Redirect(url) の ThreadAbortException が別の例外に包まれないようにする。
        /// </remarks>
        private string RedirectToIdP(string url)
        {
            this.Response.Redirect(url, false);
            this.Context.ApplicationInstance.CompleteRequest();
            return string.Empty;
        }

        #endregion
    } 
}
