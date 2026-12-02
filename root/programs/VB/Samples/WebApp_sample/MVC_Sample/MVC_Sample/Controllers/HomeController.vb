'**********************************************************************************
'* サンプル アプリ・コントローラ
'**********************************************************************************

' テスト用クラスなので、必要に応じて流用 or 削除して下さい。

'**********************************************************************************
'* クラス名        ：HomeController
'* クラス日本語名  ：認証用サンプル アプリ・コントローラ
'*
'* 作成日時        ：－
'* 作成者          ：生技
'* 更新履歴        ：
'*
'*  日時        更新者            内容
'*  ----------  ----------------  -------------------------------------------------
'*  20xx/xx/xx  ＸＸ ＸＸ         ＸＸＸＸ
'*  2026/11/04  玄人 幸道         C# 版に合わせて、外部ログインを今のライブラリと MPAS のスタブに合わせた（#649）
'*                                （prompt=none を外す・トークン要求に redirect_uri・id_token を jwks_uri の鍵と iss / aud で検証・
'*                                  表示名を UserInfo の email に・SAML2 の外部ログインを追加・並びを Region でまとめた）
'*  2026/11/06  玄人 幸道         コメントの設定キーを、改名後の SpRp_Issuer にした（#666）
'*  2026/11/14  玄人 幸道         SAML2 の要求に送り先（Destination）を入れる版と、Audience を SP の entityID（SpRp_Saml2SpEntityId）と照合する版に替えた（#693）
'*  2026/12/02  玄人 幸道         C# 版に合わせて、SAML2 の応答を HTTP-POST で求め、ACS で POST と GET の両方を受けるようにした（SAML Profiles §4.1.2 の手順 5。MultiPurposeAuthSite#445 への追随。#737）
'*  2026/12/02  玄人 幸道         外部ログインの途中の状態（state・nonce・RelayState・要求の ID）を、セッションから SameSite=None の Cookie に移した（C# 版に合わせた。IdP が別のサイトでも戻りで読める。#738）
'*  2026/12/03  玄人 幸道         C# 版に合わせて、外部ログインの戻りの口（OIDC・SAML2）と、検証・サイン インを、画面の基底クラスを継がない ExternalLoginController に移した
'*                                （戻りで、セッション タイムアウトの検出が誤って働くため。URL は変えない。#738）
'**********************************************************************************

Imports MVC_Sample.Models.ViewModels

Imports System.Threading.Tasks

Imports Touryo.Infrastructure.Business.Presentation
Imports Touryo.Infrastructure.Business.Util
Imports Touryo.Infrastructure.Framework.Authentication
Imports Touryo.Infrastructure.Framework.Util
Imports Touryo.Infrastructure.Public.Security.Pwd

Namespace Controllers
    ''' <summary>HomeController</summary>
    ''' <remarks>
    ''' 並び順（C# 版の HomeController と同じ）
    ''' | Region | 内容 |
    ''' |---|---|
    ''' | 定数 | 外部ログインの状態のキー（ExternalLoginStateCookie） |
    ''' | 画面 | Index・Login（GET / POST）・Scroll・Logout |
    ''' | 外部ログイン（OIDC） | 要求（応答・検証は ExternalLoginController） |
    ''' | 外部ログイン（SAML2） | 要求（応答（ACS）は ExternalLoginController） |
    '''
    ''' **外部ログインの戻りの口は、ExternalLoginController に置く**（画面の基底クラスを継がない。URL は /Home/... のまま。#738）。
    ''' </remarks>
    <Authorize>
    Public Class HomeController
        Inherits MyBaseMVController

#Region "定数（外部ログインの状態のキー）"

        '  **外部ログインの途中の状態は、セッションではなく ExternalLoginStateCookie に入れる**（#738）。
        '  IdP が別のサイトにあると、戻りでセッションの Cookie が送られないため。
        '  戻りを受ける ExternalLoginController も、この鍵で読む。

        ''' <summary>OIDC の nonce</summary>
        Friend Const StateKeyNonce As String = "nonce"

        ''' <summary>OIDC の state</summary>
        Friend Const StateKeyState As String = "state"

        ''' <summary>SAML2 の RelayState</summary>
        Friend Const StateKeySaml2RelayState As String = "saml2_relay_state"

        ''' <summary>SAML2 の AuthnRequest の ID（応答の InResponseTo と照合する）</summary>
        Friend Const StateKeySaml2RequestId As String = "saml2_request_id"

#End Region

#Region "画面（Index・Login・Scroll・Logout）"

        ''' <summary>
        ''' GET: Home
        ''' </summary>
        ''' <returns>ActionResult</returns>
        <HttpGet>
        <AllowAnonymous>
        Public Function Index() As ActionResult
            Return View()
        End Function

        ''' <summary>
        ''' GET: /Home/Login
        ''' </summary>
        ''' <returns>ActionResult</returns>
        <HttpGet>
        <AllowAnonymous>
        Public Function Login() As ActionResult
            ' Session消去
            Me.FxSessionAbandon()

            Return Me.View()
        End Function

        ''' <summary>
        ''' POST: /Home/Login
        ''' </summary>
        ''' <param name="model">LoginViewModel</param>
        ''' <returns>ActionResultを非同期的に返す</returns>
        ''' <remarks>
        ''' 押されたボタンで分ける（saml2 → SAML2、external → OIDC、それ以外 → 通常ログイン）。
        ''' </remarks>
        <HttpPost>
        <AllowAnonymous>
        <ValidateAntiForgeryToken>
        Public Async Function Login(model As LoginViewModel) As Task(Of ActionResult)
            If Request.Form.AllKeys.Any(Function(x) x = "saml2") Then
                ' 外部ログイン（SAML2）
                Return Await Me.StartSaml2LoginAsync()
            End If

            If Request.Form.AllKeys.Any(Function(x) x = "external") Then
                ' 外部ログイン（OIDC）
                Return Me.StartOidcLogin()
            End If

            ' 通常ログイン
            If ModelState.IsValid Then
                If Not String.IsNullOrEmpty(model.UserName) Then
                    ' 認証か完了した場合、認証チケットを生成し、元のページにRedirectする。
                    ' 第２引数は、「クライアントがCookieを永続化（ファイルとして保存）するかどうか。」
                    ' を設定する引数であるが、セキュリティを考慮して、falseの設定を勧める。
                    FormsAuthentication.RedirectFromLoginPage(model.UserName, False)

                    ' 認証情報を保存する。
                    Dim ui As New MyUserInfo(model.UserName, Request.UserHostAddress)
                    UserInfoHandle.SetUserInformation(ui)

                    '基盤に任せるのでリダイレクトしない。
                    'return this.Redirect(ReturnUrl);
                    Return New EmptyResult()
                Else
                    ' ユーザー認証 失敗
                    Me.ModelState.AddModelError(String.Empty, "指定されたユーザー名またはパスワードが正しくありません。")
                End If
            Else
                ' LoginViewModelの検証に失敗
            End If

            ' Session消去
            Me.FxSessionAbandon()

            ' ポストバック的な
            Return Me.View(model)
        End Function

        ''' <summary>
        ''' Get: /Home/Scroll
        ''' </summary>
        ''' <returns></returns>
        <HttpGet>
        Public Function Scroll() As ActionResult
            Return Me.View()
        End Function

        ''' <summary>
        ''' Get: /Home/Logout
        ''' </summary>
        ''' <returns></returns>
        <HttpGet>
        Public Function Logout() As ActionResult
            FormsAuthentication.SignOut()
            Return Me.Redirect(Url.Action("Index", "Home"))
        End Function

#End Region

#Region "外部ログイン（OIDC）"

#Region "要求"

        ''' <summary>OIDC の外部ログインを始める（認可要求へリダイレクトする）</summary>
        ''' <returns>ActionResult</returns>
        ''' <remarks>
        ''' 認可コード フロー。応答は ExternalLoginController.OAuth2AuthorizationCodeGrantClient が受ける（#738）。
        ''' **prompt=none は付けない。** IdP にまだセッションが無いと、
        ''' ログイン画面を出さずに login_required で戻ってしまう（OpenID Connect Core 1.0 3.1.2.1）。
        ''' </remarks>
        Private Function StartOidcLogin() As ActionResult
            ' **state・nonce を控え、応答と照合する**（CSRF・リプレイ。IdP が別のサイトでも読めるよう、Cookie に入れる。#738）
            Dim newState As String = GetPassword.Base64UrlSecret(32)
            Dim newNonce As String = GetPassword.Base64UrlSecret(32)
            ExternalLoginStateCookie.Save(Me.HttpContext, New Dictionary(Of String, String)() From {
                {HomeController.StateKeyState, newState},
                {HomeController.StateKeyNonce, newNonce}
            })

            Return Redirect(CmnClientParams.SpRp_AuthRequestUri _
                & "?client_id=" & Uri.EscapeDataString(OAuth2AndOIDCParams.ClientID) _
                & "&response_type=code" _
                & "&scope=" & Uri.EscapeDataString("openid profile email phone address") _
                & "&state=" & Uri.EscapeDataString(newState) _
                & "&nonce=" & Uri.EscapeDataString(newNonce) _
                & "&redirect_uri=" & Uri.EscapeDataString(CmnClientParams.SpRp_RedirectUri))
        End Function

#End Region

#End Region

#Region "外部ログイン（SAML2）"

#Region "要求"

        ''' <summary>SAML2 の外部ログインを始める（AuthnRequest を IdP へ送る）</summary>
        ''' <returns>ActionResultを非同期的に返す</returns>
        ''' <remarks>
        ''' 応答は ExternalLoginController.Saml2AssertionConsumerService が受ける（#738）。
        ''' **IdP の SSO の口と署名鍵は、メタデータ（SpRp_Saml2MetadataUri）から引く**（entityID は SpRp_Saml2EntityId と照合する）。
        ''' **要求は HTTP-Redirect で送り、応答は HTTP-POST で求める**（要求の ProtocolBinding。#737）。
        ''' SAML Profiles §4.1.2 の手順 5 は、応答を HTTP-Redirect で返すことを禁じている（汎用認証サイトも、MultiPurposeAuthSite#445 から POST だけで返す）。
        ''' **NameID は Persistent を求める**（SP ごとに固定の値。識別子にする。SAML Core 8.3.7）。
        ''' 要求には SpRp_RsaPfxFilePath の鍵で署名する（IdP が WantAuthnRequestsSigned）。
        ''' **Issuer は "http://" ＋ client_id**（汎用認証サイトは、Issuer から client_id を引く）。
        ''' </remarks>
        Private Async Function StartSaml2LoginAsync() As Task(Of ActionResult)
            Dim metadata As SAML2Metadata = Await SAML2Metadata.GetAsync()
            If metadata Is Nothing OrElse String.IsNullOrEmpty(metadata.SsoRedirectLocation) Then
                ' メタデータが引けない（IdP が動いていない、entityID が違う）
                Return RedirectToAction("Login")
            End If

            ' **RelayState と要求の ID を控え、応答と照合する**（CSRF・応答の差し替え。IdP が別のサイトでも読めるよう、Cookie に入れる。#738）
            Dim relayState As String = GetPassword.Base64UrlSecret(32)
            Dim id As String = ""
            ' **送り先（Destination）は、メタデータの SSO の口**（署名した要求には要る。SAML Bindings 3.4.5.2。#693）
            ' **応答の Binding（ProtocolBinding）は HTTP-POST を求める**（要求そのものは Redirect で送る。#737）
            Dim queryString As String = SAML2Client.CreateRedirectRequest(
                SAML2Enum.RequestOrResponse.Request,
                SAML2Enum.ProtocolBinding.HttpPost,
                SAML2Enum.NameIDFormat.Persistent,
                "http://" & OAuth2AndOIDCParams.ClientID,
                CmnClientParams.SpRp_Saml2AcsUri, metadata.SsoRedirectLocation, relayState, id)

            ExternalLoginStateCookie.Save(Me.HttpContext, New Dictionary(Of String, String)() From {
                {HomeController.StateKeySaml2RelayState, relayState},
                {HomeController.StateKeySaml2RequestId, id}
            })

            Return Redirect(metadata.SsoRedirectLocation & "?" & queryString)
        End Function

#End Region

#End Region

    End Class
End Namespace
