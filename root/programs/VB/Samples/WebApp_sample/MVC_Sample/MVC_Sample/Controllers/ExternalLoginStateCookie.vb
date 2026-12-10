'**********************************************************************************
'* サンプル アプリ・コントローラ
'**********************************************************************************

' テスト用クラスなので、必要に応じて流用 or 削除して下さい。

'**********************************************************************************
'* クラス名        ：ExternalLoginStateCookie
'* クラス日本語名  ：外部ログインの途中の状態を、改ざんできない形で Cookie に入れる
'*
'* 作成日時        ：－
'* 作成者          ：－
'* 更新履歴        ：
'*
'*  日時        更新者            内容
'*  ----------  ----------------  -------------------------------------------------
'*  2026/12/02  玄人 幸道         新規（#738。C# 版から移植。MultiPurposeAuthSite#449 の IdFederationStateCookie と同じ考え方）
'**********************************************************************************

Imports System.Security.Cryptography

Imports Newtonsoft.Json

Namespace Controllers
    ''' <summary>
    ''' 外部ログイン（OIDC・SAML2）の途中の状態を、改ざんできない形で Cookie に入れる（#738）。
    ''' </summary>
    ''' <remarks>
    ''' **以前は、セッションに入れていた。** IdP からの戻りは、IdP のサイトから始まる移動
    ''' （OIDC の認可応答の GET・SAML2 の HTTP-POST Binding の POST）なので、
    ''' **IdP が別のサイトにあると、セッションの Cookie が戻りで送られず、状態を読めなかった。**
    ''' セッションの Cookie は `SameSite=Lax`（.NET Framework の既定。sessionState の cookieSameSite）で、
    ''' **別のサイトからの POST（SAML2）では送られない**（`Strict` にすれば、GET（OIDC）でも送られない）。
    '''
    ''' **状態だけを、`SameSite=None; Secure` の別の Cookie に移す**（セッションの Cookie の `SameSite` は変えない）。
    ''' C# 版（MVC_Sample（net48））と同じ形である。
    '''
    ''' | | |
    ''' |---|---|
    ''' | 包み方 | `MachineKey.Protect`（認証 Cookie と同じ鍵。**用途を分ける**） |
    ''' | 期限 | **中に書いた期限で判定する**（`Lifetime`）。Cookie の期限は目安でしかない |
    ''' | 使い方 | 開始で 1 回書き、**戻りで 1 回だけ読み、消す** |
    ''' | 開けないとき | **無いものとして扱う**（書き換え・壊れ・鍵の交換・期限切れ）。**呼び出し側は、状態が無ければ断る** |
    '''
    ''' **同時に進められる外部ログインは 1 つ**（開始のたびに上書きする。セッションのときと同じ）。
    ''' **複数台にするなら machineKey を揃える**（Web.config。認証 Cookie と同じ）。
    ''' </remarks>
    Public NotInheritable Class ExternalLoginStateCookie

        ''' <summary>Cookie の名前</summary>
        Public Const CookieName As String = "exlogin_state"

        ''' <summary>用途（包む鍵を分ける）</summary>
        Private Const Purpose As String = "MVC_Sample.ExternalLoginState.v1"

        ''' <summary>期限を入れる鍵（状態の鍵と重ならない名前）</summary>
        Private Const ExpiresKey As String = "__exp"

        ''' <summary>状態の寿命（IdP でサインインし、戻るまでの時間）</summary>
        Public Shared ReadOnly Lifetime As TimeSpan = TimeSpan.FromMinutes(20)

        ''' <summary>読み書きの設定（**日付に読み替えない**）</summary>
        Private Shared ReadOnly Settings As New JsonSerializerSettings() With {
            .DateParseHandling = DateParseHandling.None
        }

        ''' <summary>インスタンスを作らない</summary>
        Private Sub New()
        End Sub

        ''' <summary>状態を包んで、Cookie に書く（IdP へ送る直前に 1 回）</summary>
        ''' <param name="context">HttpContextBase</param>
        ''' <param name="values">状態（鍵と値）</param>
        Public Shared Sub Save(context As HttpContextBase, values As IDictionary(Of String, String))
            Dim expires As DateTimeOffset = DateTimeOffset.UtcNow.Add(Lifetime)

            Dim payload As New Dictionary(Of String, String)(values)
            payload(ExpiresKey) = expires.ToUnixTimeSeconds().ToString()

            Dim protectedBytes As Byte() = MachineKey.Protect(
                Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(payload, Settings)), Purpose)

            context.Response.Cookies.Add(ExternalLoginStateCookie.CreateCookie(
                HttpServerUtility.UrlTokenEncode(protectedBytes), expires.UtcDateTime))
        End Sub

        ''' <summary>戻りで、状態を読み、Cookie を消す（1 回だけ使う）</summary>
        ''' <param name="context">HttpContextBase</param>
        ''' <returns>状態（**Cookie が無い・開けない・期限切れなら空**。Nothing にはしない）</returns>
        Public Shared Function Load(context As HttpContextBase) As Dictionary(Of String, String)
            ' **先に読む**（Response.Cookies に足すと、Request.Cookies も書き換わる）
            Dim cookie As HttpCookie = context.Request.Cookies(CookieName)
            Dim cookieValue As String = If(cookie Is Nothing, Nothing, cookie.Value)

            ' 消す（期限を過去にする。属性は書いたときと同じ）
            context.Response.Cookies.Add(ExternalLoginStateCookie.CreateCookie("", DateTime.UtcNow.AddYears(-1)))

            Return If(ExternalLoginStateCookie.Unprotect(cookieValue), New Dictionary(Of String, String)())
        End Function

        ''' <summary>状態を開く</summary>
        ''' <param name="cookieValue">Cookie の値</param>
        ''' <returns>状態（**開けない・期限切れなら Nothing**）</returns>
        Private Shared Function Unprotect(cookieValue As String) As Dictionary(Of String, String)
            If String.IsNullOrEmpty(cookieValue) Then Return Nothing

            Dim payload As Dictionary(Of String, String) = Nothing
            Try
                Dim protectedBytes As Byte() = HttpServerUtility.UrlTokenDecode(cookieValue)
                If protectedBytes Is Nothing Then Return Nothing

                payload = JsonConvert.DeserializeObject(Of Dictionary(Of String, String))(
                    Encoding.UTF8.GetString(MachineKey.Unprotect(protectedBytes, Purpose)), Settings)
            Catch ex As FormatException
                ' 壊れ（Base64 として読めない）
                Return Nothing
            Catch ex As CryptographicException
                ' 書き換え・壊れ・鍵の交換
                Return Nothing
            Catch ex As JsonException
                Return Nothing
            End Try

            Dim exp As Long
            If payload Is Nothing _
                OrElse Not payload.ContainsKey(ExpiresKey) _
                OrElse Not Long.TryParse(payload(ExpiresKey), exp) _
                OrElse exp <= DateTimeOffset.UtcNow.ToUnixTimeSeconds() Then
                '  **期限の無いもの・期限切れは、無いものとして扱う。**
                Return Nothing
            End If

            payload.Remove(ExpiresKey)
            Return payload
        End Function

        ''' <summary>Cookie を作る（属性を揃える）</summary>
        ''' <param name="value">値</param>
        ''' <param name="expires">期限（UTC）</param>
        ''' <returns>HttpCookie</returns>
        ''' <remarks>
        ''' **`SameSite=None` には `Secure` が要る**（無いと、ブラウザが Cookie を捨てる）。
        ''' サンプルの口（`SpRp_RedirectUri`・`SpRp_Saml2AcsUri`）は https である。
        ''' </remarks>
        Private Shared Function CreateCookie(value As String, expires As DateTime) As HttpCookie
            Return New HttpCookie(CookieName, value) With {
                .HttpOnly = True,
                .Secure = True,
                .SameSite = SameSiteMode.None,
                .Path = "/",
                .Expires = expires
            }
        End Function

    End Class
End Namespace
