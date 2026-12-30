<#
.SYNOPSIS
    SpRp_MVC2（Open棟梁 の部品を使わない RP。ASP.NET Core の OIDC）のサインインを、MPAS のスタブで通す E2E（#762）。

.DESCRIPTION
    ＜何を確かめるか＞
      **Open棟梁 の部品を使わない実装（ASP.NET Core の Microsoft.AspNetCore.Authentication.OpenIdConnect）を相手に、MPAS が相互運用できるか**を、
      ブラウザの代わりに HTTP で辿って確かめる。**ライブラリの既定のまま**（認可コード ＋ PKCE、応答は form_post、id_token の検証）で通す。

      | スキーム | 正常 | 対照（書き換えると NG になること） |
      |---|---|---|
      | oidc（client_secret_post。PAR） | PAR（request_uri）で認可要求し、id_token を検証し、UserInfo を得て、サインインする | state を書き換える / request_uri を書き換える |
      | oidc-pkjwt（private_key_jwt。PAR） | 同上（PAR の要求・トークン要求の両方を private_key_jwt で認証する） | — |
      | oidc-nopar（client_secret_post。PAR なし） | 認可要求に code_challenge（S256）が載り、サインインする | code_challenge を書き換える |
      | oidc のログアウト | RP-Initiated Logout（end_session）で IdP から戻り、アプリの Cookie が消える | — |
      | oidc・oidc-pkjwt の取り消し | サインインの後、結果の画面の「取り消し」で、サインインと同じ方法で認証して refresh_token を取り消し、**その後の「更新」を IdP が断る**（RFC 7009 §2.1。取り消しの応答は、無効なトークンでも 200 なので、更新で確かめる。§2.2。#847。MvcOidcE2E.ps1 と対） | — |
      | saml2（ITfoxtec。SP 起点） | 署名した AuthnRequest（HTTP-Redirect）を送り、HTTP-POST の応答を検証して、サインインする。NameIDPolicy の無い要求でもサインインする（SAML 2.0 Core 3.4.1 では任意） | 署名しない要求（IdP が断る）/ 応答の改ざん / 要求の ID の Cookie を消す（InResponseTo） |

      **PAR はライブラリの既定である**（.NET 9 以降の PushedAuthorizationBehavior.UseIfAvailable。MPAS の Discovery に PAR の口があるので使う）。
      PAR では PKCE は PAR の要求（裏の通信）に載るので、ブラウザ側から code_challenge を書き換えられない。**書き換えの対照は、PAR を止めた版（oidc-nopar）で行う。**

      **鍵の入れ替え（-KeyRotation）**：SpRp_MVC2 を動かしたまま、スタブを**新しい署名の鍵**で起こし直し、もう一度サインインできるか
      （jwks_uri を読み直して、新しい kid の id_token を受けるか）を見る。**このときだけ、スタブを止めて起こし直す**（終われば元の鍵で起こし直す）。
      新しい鍵は、リソース（STUB_RESOURCE_DIR）を OutputDir に写し、SHA256RSA_Server.pfx・.cer と JwkSet.json を、
      SHA256RSA_Upstream.pfx・.cer と JwkSet_Upstream.json（新旧の鍵を並べた JWK Set）に差し替えて渡す（MPAS のファイルは変えない）。

      **対照が要るのは、確かめる処理を省いた実装でも、正常の側は通ってしまうため**（MvcFapi1E2E.ps1 と同じ考え方）。
      **戻り（IdP → アプリ。form_post）の手前で止め、値を書き換えてからアプリへ届ける。**
      **誤った秘密・鍵の対照（WrongSecret・WrongKey。#845）は、設定を環境変数で替えてアプリを起こし直す**（MvcOidcE2E.ps1 と対。
      oidc-nopar のトークン要求・oidc-pkjwt の PAR の要求のクライアント認証を、IdP が invalid_client で断る。RFC 6749 §5.2・RFC 9126 §2.3。
      Keycloak は、トークン要求では unauthorized_client、PAR の要求では invalid_request（Authentication failed.）を返すので、それも受ける）。

    ＜前提（このスクリプトは起動しない）＞
      | 前提 | 確かめ方 |
      |---|---|
      | MPAS のスタブ | **SpRp_MVC2 のクライアントを登録して起動する**（..\container\Stub\StubCompose.ps1。既定で Samples4SpRp.stub.json を渡す） |
      | ビルド | CS\11_Build_SpRp_sample.bat（または DotNet\MVC2\1_Build.bat） |
      | ポート 44337 | 空いている（SpRp_MVC2 は、IdP に登録した戻り先の URL で動かす） |

    ＜ブラウザの代わり＞
      HttpClient（リダイレクトは自分で辿る。Cookie の入れ物は 1 つ。部品は MvcFapi1E2E.ps1 と同じ作り）。
      **1 件ごとに入れ物を作り直す**（アプリの Cookie・相関の Cookie を、前の件から持ち越さない）。

.PARAMETER Only
    ケース名の部分一致で絞る（複数可。例 "pkjwt"、"logout"）

.PARAMETER SkipControl
    対照のケースを省く

.PARAMETER KeyRotation
    鍵の入れ替えのケースだけを回す（スタブを止めて起こし直す。上の「鍵の入れ替え」。-Idp Stub だけ）

.PARAMETER Idp
    Stub（MPAS のスタブ。既定）/ KCK（Keycloak。..\container\KCK）。
    KCK では、SpRp_MVC2 の Authority を環境変数（SpRp__Authority）で差し替える（ASP.NET Core の構成は、環境変数が appsettings.json より優先する）

.PARAMETER MpasRoot
    MultiPurposeAuthSite のリポジトリの場所。**省けば、環境変数 OT_MPAS_PATH ＞ RepoPaths.csv（無ければ _RepoPaths.csv）の既定**（#652）。-Idp KCK では使わない

.PARAMETER StubAppSettings
    スタブの土台にした appsettings.json（テスト利用者のパスワード TestUserPWD を読む）。省けば MPAS の既定。-Idp KCK では使わない

.PARAMETER OutputDir
    アプリのログを置く場所

.EXAMPLE
    .\Mvc2E2E.ps1

.EXAMPLE
    .\Mvc2E2E.ps1 -Only "pkjwt" -SkipControl

.EXAMPLE
    .\Mvc2E2E.ps1 -KeyRotation

.NOTES
    終了コード : 0 = すべて OK、1 = NG あり、2 = 前提が足りない

    作成者          ：玄人 幸道
    更新履歴        ：
     2026/12/09  玄人 幸道         新規作成（#762）
     2026/12/09  玄人 幸道         鍵の入れ替え（-KeyRotation）を足した（#762）
     2026/12/09  玄人 幸道         Linux の上で、SAML2 の署名の鍵のパスも差し替えるようにした（CI の linux-stub に載せた。#762）
     2026/12/09  玄人 幸道         form_post の画面を、大文字・小文字を区別せずに読むようにした（Keycloak。#762）
     2026/12/09  玄人 幸道         SAML2 の既知の不適合（C14N・NameIDPolicy）を正常のケースに戻し、応答の改ざん・InResponseTo の対照を戻した（#763 の直しで作ったスタブ。#762）
     2026/12/20  玄人 幸道         誤った秘密・鍵の対照（WrongSecret・WrongKey）を足した。設定を替えてアプリを起こし直す（#845）
     2026/12/20  玄人 幸道         refresh_token での更新（oidc / refresh・oidc-pkjwt / refresh。クライアント認証あり）を足した（#845）
     2026/12/30  玄人 幸道         refresh_token の取り消し（oidc / revoke・oidc-pkjwt / revoke。クライアント認証あり。RFC 7009）を足した（#847）
     2026/12/10  玄人 幸道         鍵の入れ替えの部品を StubKeyRotation.ps1 に切り出した（Spa2E2E・ExternalLoginE2E も使う。#752）
#>
param(
    [string[]]$Only,
    [switch]$SkipControl,
    [switch]$KeyRotation,
    [ValidateSet('Stub', 'KCK')]
    [string]$Idp = 'Stub',
    [string]$MpasRoot,
    [string]$StubAppSettings,
    [string]$OutputDir = (Join-Path ([IO.Path]::GetTempPath()) 'OpenTouryoSpRpMvc2E2E')
)

$ErrorActionPreference = 'Stop'

# パスの既定値は param() に書かない（5.1 の -File で $PSScriptRoot が空になる。11_CODING.md 5 節）
$here = Split-Path -Parent $PSCommandPath
$progRoot = (Resolve-Path (Join-Path $here '..\..\..')).Path   # root\programs（E2E → Samples4SpRp → CS → programs）
. (Join-Path $progRoot '..\files\tools\PowerShell\Verify\SummaryTable.ps1')

New-Item -ItemType Directory -Force $OutputDir | Out-Null

# 5.1（.NET Framework）は既定で TLS 1.2 を使わないことがある
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.Net.Http

# **IdP の違い（URL・画面）は Idp.ps1 にまとめてある**
. (Join-Path $here 'Idp.ps1')
. (Join-Path $here 'StubKeyRotation.ps1')
$idpInfo = Get-E2EIdp $Idp $here
$stubBase = $idpInfo.Base
$testUser = $idpInfo.User

$appPort = 44337
$appBase = "https://localhost:$appPort"
$appDll = Join-Path $here '..\DotNet\MVC2\SpRp_MVC2\bin\Debug\net10.0\SpRp_MVC2.dll'

# スキームごとの戻り先（IdP の登録と同じ。appsettings.json の CallbackPath）
$callbacks = @{
    'oidc'       = "$appBase/signin-oidc"
    'oidc-pkjwt' = "$appBase/signin-oidc-pkjwt"
    'oidc-nopar' = "$appBase/signin-oidc-nopar"
    'saml2'      = "$appBase/Saml2/Acs"
}
$signedOutCallbacks = @{
    'oidc'       = "$appBase/signout-callback-oidc"
    'oidc-pkjwt' = "$appBase/signout-callback-oidc-pkjwt"
}

# ------------------------------------------------------------------
# ケース
# ------------------------------------------------------------------
#   Par    : 認可要求が PAR（request_uri）か / 素の要求（code_challenge が載る）か
#   Tamper : None（正常）/ State（戻りの state を書き換える）/ Challenge（認可要求の code_challenge を書き換える。PAR なし）
#            / RequestUri（認可要求の request_uri を書き換える。PAR。IdP が断ること）/ Logout（正常にサインインしてから、RP-Initiated Logout）
#   Expect : 失敗の画面の理由に含まれるべき文言（対照が、狙った確認で落ちたことを見る）
$cases = @(
    @{ Scheme = 'oidc';       Par = $true;  Tamper = 'None' }
    @{ Scheme = 'oidc';       Par = $true;  Tamper = 'State';      Expect = 'State' }
    @{ Scheme = 'oidc';       Par = $true;  Tamper = 'RequestUri'; Expect = 'IdP' }
    @{ Scheme = 'oidc';       Par = $true;  Tamper = 'Logout' }
    @{ Scheme = 'oidc-pkjwt'; Par = $true;  Tamper = 'None' }
    #   Refresh（正常にサインインしてから、結果の画面の「更新」で refresh_token を使う。秘密を持つクライアントは、更新でもサインインと同じ方法で認証する。
    #   RFC 6749 §6。#845。MvcOidcE2E.ps1 と対）。**更新の対照は回さない**（..\README.md の「クライアントの種別ごとの確かめ」）
    @{ Scheme = 'oidc';       Par = $true;  Tamper = 'Refresh' }
    @{ Scheme = 'oidc-pkjwt'; Par = $true;  Tamper = 'Refresh' }
    #   Revoke（取り消した後の更新が断られることで、取り消しが効いたことを見る。RFC 7009 §2.1・§2.2。#847。MvcOidcE2E.ps1 と対）
    @{ Scheme = 'oidc';       Par = $true;  Tamper = 'Revoke' }
    @{ Scheme = 'oidc-pkjwt'; Par = $true;  Tamper = 'Revoke' }
    @{ Scheme = 'oidc-nopar'; Par = $false; Tamper = 'None' }
    @{ Scheme = 'oidc-nopar'; Par = $false; Tamper = 'Challenge';  Expect = 'invalid_grant' }
    #   誤った秘密・鍵（#845。MvcOidcE2E.ps1 と対）。AppConfig の環境変数でアプリを起こし直して回す。**正常の後に回す**（MPAS は、連続した認証の失敗を数える。#305）
    @{ Scheme = 'oidc-nopar'; Par = $false; Tamper = 'WrongSecret'; Expect = 'invalid_client|unauthorized_client'
       AppConfig = @{ SpRp__Oidc__ClientSecret = 'WrongSecretForE2E-WrongSecretForE2E-1234567' } }
    @{ Scheme = 'oidc-pkjwt'; Par = $true;  Tamper = 'WrongKey';    Expect = "invalid_client|invalid_request.{0,40}Authentication failed"
       AppConfig = @{ SpRp__OidcPrivateKeyJwt__RsaPfxFilePath = 'C:/root/files/resource/X509/SHA256RSAClientCert.pfx'; SpRp__OidcPrivateKeyJwt__RsaPfxPassword = 'test' } }
    #   SAML2（ITfoxtec）。Unsigned（署名しない要求。MPAS はメタデータで WantAuthnRequestsSigned="true" を広告し、断る）
    #   / Response（応答の属性の値を書き換える。署名の検証で落ちる）/ InResponseTo（要求の ID を控えた Cookie を消す。アプリの照合で落ちる）
    #   / NoNameIdPolicy（NameIDPolicy の無い要求。SAML 2.0 Core 3.4.1 では任意なので、通るのが正常）
    #
    #   **#763 より前の部品で作ったスタブでは、正常のサインインが通らなかった**（応答の署名の正規化が Inclusive C14N で、ITfoxtec が断った。
    #   NameIDPolicy の無い要求も、MPAS が断った）。#763 の直しで作ったスタブで、どちらも通ることを確かめる（README の 4.3 節）
    @{ Scheme = 'saml2';      Tamper = 'None' }
    @{ Scheme = 'saml2';      Tamper = 'NoNameIdPolicy' }
    @{ Scheme = 'saml2';      Tamper = 'Unsigned';     Expect = 'Requester' }
    @{ Scheme = 'saml2';      Tamper = 'Response';     Expect = 'ignature' }
    @{ Scheme = 'saml2';      Tamper = 'InResponseTo'; Expect = 'InResponseTo' }
)

foreach ($c in $cases)
{
    $c.Name = $c.Scheme + $(if ($c.Tamper -eq 'Logout') { ' / logout' } elseif ($c.Tamper -eq 'Refresh') { ' / refresh' } elseif ($c.Tamper -eq 'Revoke') { ' / revoke' } elseif ($c.Tamper -eq 'NoNameIdPolicy') { ' / NameIDPolicy なし' } else { '' })
    $c.Kind = if ($c.Tamper -eq 'None' -or $c.Tamper -eq 'Logout' -or $c.Tamper -eq 'Refresh' -or $c.Tamper -eq 'Revoke' -or $c.Tamper -eq 'NoNameIdPolicy') { '正常' }
        else { '対照（' + $c.Tamper + '）' }
}

# **SAML2 のケースは、スタブだけ**（Keycloak の realm に、SpRp_MVC2 の SAML2 の client を登録していない。IdpCaseDiff.psd1）
if ($Idp -eq 'KCK') { $cases = @($cases | Where-Object { $_.Scheme -ne 'saml2' }) }

if ($SkipControl) { $cases = @($cases | Where-Object { $_.Kind -eq '正常' }) }
if ($Only)
{
    $cases = @($cases | Where-Object { $c = $_; @($Only | Where-Object { $c.Name -like "*$_*" }).Count -gt 0 })
}

# ------------------------------------------------------------------
# HTTP（ブラウザの代わり。MvcFapi1E2E.ps1 と同じ作り）
# ------------------------------------------------------------------
function New-Browser
{
    $handler = New-Object System.Net.Http.HttpClientHandler
    $handler.AllowAutoRedirect = $false
    $handler.UseCookies = $true
    $handler.CookieContainer = New-Object System.Net.CookieContainer

    $client = New-Object System.Net.Http.HttpClient($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(120)
    # Cookie の入れ物を、Send-Http から使えるようにする（Add-CookieByHeader）
    $client | Add-Member -NotePropertyName Cookies -NotePropertyValue $handler.CookieContainer -Force
    return $client
}

# **Set-Cookie を読み、入れ物に足す**（5.1 のため）。
#   .NET Framework（5.1）の CookieContainer は、Path が要求の URL の頭と一致しない Cookie を捨てる。
#   ASP.NET Core の相関・nonce の Cookie は Path が戻り先（/signin-oidc など）で、/Home/Login の応答で受けるので、5.1 では捨てられ、
#   戻りで「Correlation failed.」になる。**アプリの既定は変えず、E2E の側で足す**（.NET 10 の pwsh では既に入っているので、上書きになるだけ）
function Add-CookieByHeader($client, [string]$url, $res)
{
    if (-not $client.Cookies) { return }
    $values = $null
    if (-not $res.Headers.TryGetValues('Set-Cookie', [ref]$values)) { return }

    $host_ = (New-Object Uri($url)).Host
    foreach ($v in $values)
    {
        $parts = $v -split ';'
        $nv = $parts[0].Trim()
        $eq = $nv.IndexOf('=')
        if ($eq -le 0) { continue }

        $cookie = New-Object System.Net.Cookie($nv.Substring(0, $eq), $nv.Substring($eq + 1), '/', $host_)
        foreach ($a in $parts | Select-Object -Skip 1)
        {
            $kv = $a.Trim() -split '=', 2
            switch ($kv[0].ToLowerInvariant())
            {
                'path'    { $cookie.Path = $kv[1] }
                'secure'  { $cookie.Secure = $true }
                'expires' { $e = [DateTime]::MinValue; if ([DateTime]::TryParse($kv[1], [ref]$e) -and $e -lt [DateTime]::Now) { $cookie.Expired = $true } }
            }
        }
        try { $client.Cookies.Add($cookie) } catch { }
    }
}

function Send-Http($client, [string]$method, [string]$url, [hashtable]$form)
{
    $req = New-Object System.Net.Http.HttpRequestMessage((New-Object System.Net.Http.HttpMethod($method)), $url)

    if ($form)
    {
        $dic = New-Object 'System.Collections.Generic.Dictionary[string,string]'
        foreach ($k in $form.Keys) { $dic[$k] = [string]$form[$k] }
        $req.Content = New-Object System.Net.Http.FormUrlEncodedContent($dic)
    }

    try
    {
        $res = $client.SendAsync($req).GetAwaiter().GetResult()
        Add-CookieByHeader $client $url $res
    }
    catch
    {
        return [pscustomobject]@{ Status = -1; Url = $url; Location = ''; Body = $_.Exception.GetBaseException().Message }
    }

    $location = ''
    if ($res.Headers.Location)
    {
        $location = (New-Object Uri((New-Object Uri($url)), $res.Headers.Location)).AbsoluteUri
    }

    return [pscustomobject]@{
        Status   = [int]$res.StatusCode
        Url      = $url
        Location = $location
        Body     = $res.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    }
}

function Get-Field([string]$html, [string]$name)
{
    $m = [regex]::Match($html, 'name="' + [regex]::Escape($name) + '"[^>]*value="([^"]*)"')
    if (-not $m.Success)
    {
        $m = [regex]::Match($html, 'value="([^"]*)"[^>]*name="' + [regex]::Escape($name) + '"')
    }
    if ($m.Success) { return [System.Net.WebUtility]::HtmlDecode($m.Groups[1].Value) }
    return $null
}

function Get-QueryValue([string]$url, [string]$name)
{
    $m = [regex]::Match($url, '[?&]' + [regex]::Escape($name) + '=([^&#]*)')
    if ($m.Success) { return [Uri]::UnescapeDataString($m.Groups[1].Value) }
    return $null
}

function Set-QueryValue([string]$url, [string]$name, [string]$value)
{
    return [regex]::Replace($url, '([?&]' + [regex]::Escape($name) + '=)[^&#]*',
        { param($m) $m.Groups[1].Value + [Uri]::EscapeDataString($value) })
}

# base64url の 1 文字目を別の文字にする（長さと文字種は変えない）
function Edit-Base64Url([string]$s)
{
    $first = if ($s[0] -eq 'A') { 'B' } else { 'A' }
    return $first + $s.Substring(1)
}

# ------------------------------------------------------------------
# IdP の画面を通し、アプリへ戻る手前で止める
# ------------------------------------------------------------------
# **IdP の中のリダイレクトだけを辿る。** アプリへ戻る応答（リダイレクトか、form_post の自動送信の画面）が来たら、それを返す（届けない）。
# 戻り値 : @{ Url = <アプリの URL>; Form = <form_post の値（リダイレクトなら $null）> } か @{ Error = <止まった理由> }
function Invoke-UntilApp($client, $res, [string]$password)
{
    for ($i = 0; $i -lt 20; $i++)
    {
        if ($res.Status -ge 300 -and $res.Status -lt 400 -and $res.Location)
        {
            if ($res.Location.StartsWith($appBase)) { return @{ Url = $res.Location; Form = $null } }
            if (-not $res.Location.StartsWith($stubBase))
            {
                return @{ Error = "IdP からアプリ以外へリダイレクトした（$(($res.Location -split '\?')[0])）" }
            }
            $res = Send-Http $client 'GET' $res.Location $null
            continue
        }

        if ($res.Status -ne 200 -or -not $res.Url.StartsWith($stubBase))
        {
            return @{ Error = "IdP で止まった（$($res.Status) $(($res.Url -split '\?')[0])）" }
        }

        # **form_post**（OAuth 2.0 Form Post Response Mode）：アプリへ POST する自動送信の画面
        #   **大文字・小文字を区別しない**（Keycloak は <FORM METHOD="POST" ACTION="…">・<INPUT TYPE="HIDDEN" …> と書く）
        $action = [regex]::Match($res.Body, '(?i)<form[^>]*method="post"[^>]*action="([^"]*)"')
        if ($action.Success -and ([System.Net.WebUtility]::HtmlDecode($action.Groups[1].Value)).StartsWith($appBase))
        {
            $form = @{}
            foreach ($m in [regex]::Matches($res.Body, '(?i)<input type="hidden" name="([^"]*)" value="([^"]*)"'))
            {
                $form[$m.Groups[1].Value] = [System.Net.WebUtility]::HtmlDecode($m.Groups[2].Value)
            }
            return @{ Url = [System.Net.WebUtility]::HtmlDecode($action.Groups[1].Value); Form = $form }
        }

        if ($Idp -eq 'KCK')
        {
            $post = Get-KckFormPost $res $testUser $password 'accept'
            if (-not $post)
            {
                return @{ Error = "Keycloak のエラー画面（$(($res.Url -split '\?')[0])）" }
            }
            $res = Send-Http $client 'POST' $post.Url $post.Form
        }
        elseif ($res.Body -match 'id="LoginForm"')
        {
            $res = Send-Http $client 'POST' "$stubBase/Account/Login" @{
                ReturnUrl = (Get-Field $res.Body 'ReturnUrl')
                Email = $testUser; Password = $password
                RememberMe = 'false'; SequenceNo = '0'; Fido2Data = ''; IdpKey = ''
                submitButtonName = 'normal_signin'; submitButton = 'normal_signin'
                __RequestVerificationToken = (Get-Field $res.Body '__RequestVerificationToken')
            }
        }
        elseif ($res.Body -match 'name="submit.Grant"')
        {
            $res = Send-Http $client 'POST' (Get-StubConsentUrl $res) @{
                'submit.Grant' = 'Grant'
                __RequestVerificationToken = (Get-Field $res.Body '__RequestVerificationToken')
            }
        }
        else
        {
            $err = [regex]::Match($res.Body, '(?s)<h[12][^>]*>(.*?)</h[12]>')
            return @{ Error = "IdP のエラー画面（$(($res.Url -split '\?')[0])。$(if ($err.Success) { $err.Groups[1].Value.Trim() })。スタブを StubCompose.ps1 で起動したか）" }
        }
    }
    return @{ Error = 'IdP の画面が終わらない' }
}

# アプリの中のリダイレクトを辿り、最後の画面を返す
function Invoke-AppFollow($client, $res)
{
    for ($i = 0; $i -lt 10 -and $res.Status -ge 300 -and $res.Status -lt 400 -and $res.Location.StartsWith($appBase); $i++)
    {
        $res = Send-Http $client 'GET' $res.Location $null
    }
    return $res
}

# 結果の画面（Result・Error・SignedOut）を読む
function Read-AppResult($res)
{
    $m = [regex]::Match($res.Body, 'id="result">([^<]*)<')
    if (-not $m.Success) { return $null }
    $msg = [regex]::Match($res.Body, 'id="message">([^<]*)<')
    return @{
        Result  = $m.Groups[1].Value
        Message = $(if ($msg.Success) { [System.Net.WebUtility]::HtmlDecode($msg.Groups[1].Value) } else { '' })
        Body    = $res.Body
    }
}

# 表（id="claims"・id="tokens"）の 1 行の値
function Get-TableValue([string]$body, [string]$tableId, [string]$key)
{
    $t = [regex]::Match($body, '(?s)<table id="' + $tableId + '"[^>]*>(.*?)</table>')
    if (-not $t.Success) { return $null }
    $m = [regex]::Match($t.Groups[1].Value, '<th>' + [regex]::Escape($key) + '</th><td[^>]*>([^<]*)</td>')
    if ($m.Success) { return [System.Net.WebUtility]::HtmlDecode($m.Groups[1].Value) }
    return $null
}

# ------------------------------------------------------------------
# 1 件（SAML2）
# ------------------------------------------------------------------
# SAMLResponse（base64）の中の 1 文字を変える（XML の構造は壊さず、署名の対象だけを変える）
function Edit-SamlResponse([string]$b64)
{
    $xml = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($b64))
    $m = [regex]::Match($xml, '(<(?:saml2?:)?AttributeValue[^>]*>)([^<])')
    if (-not $m.Success) { $m = [regex]::Match($xml, '(<(?:saml2?:)?NameID[^>]*>)([^<])') }
    if (-not $m.Success) { return $null }
    $c = if ($m.Groups[2].Value -eq 'x') { 'y' } else { 'x' }
    $xml = $xml.Substring(0, $m.Groups[2].Index) + $c + $xml.Substring($m.Groups[2].Index + 1)
    return [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($xml))
}

function Invoke-Saml2Case($c, [string]$password)
{
    $client = New-Browser
    try
    {
        $signed = if ($c.Tamper -eq 'Unsigned') { 'false' } else { 'true' }
        $nameIdPolicy = if ($c.Tamper -eq 'NoNameIdPolicy') { 'false' } else { 'true' }
        $r = Send-Http $client 'GET' "$appBase/Saml2/Login?signed=$signed&nameIdPolicy=$nameIdPolicy" $null
        if ($r.Status -lt 300 -or $r.Status -ge 400 -or -not $r.Location.StartsWith($idpInfo.Saml2Path))
        {
            return @{ Ng = "Login の後が $($r.Status)（$($idpInfo.Saml2Path) へのリダイレクトではない : $(($r.Location -split '\?')[0])）" }
        }
        $hasSig = [bool](Get-QueryValue $r.Location 'Signature')
        if ($hasSig -ne ($signed -eq 'true')) { return @{ Ng = "AuthnRequest の署名（Signature）が$(if ($hasSig) { 'ある' } else { '無い' })" } }

        $u = Invoke-UntilApp $client $r $password
        if ($u.ContainsKey('Error'))
        {
            if ($c.Tamper -eq 'Unsigned') { return @{ Ng = ''; Detail = "$($c.Tamper) の AuthnRequest を、IdP が断る（$($u.Error.Substring(0, [Math]::Min(50, $u.Error.Length)))…）" } }
            return @{ Ng = $u.Error }
        }
        if (-not $u.Url.StartsWith($callbacks['saml2']) -or -not $u.Form -or -not $u.Form['SAMLResponse'])
        {
            return @{ Ng = "ACS への HTTP-POST ではない（$(($u.Url -split '\?')[0])）" }
        }

        if ($c.Tamper -eq 'Response')
        {
            $edited = Edit-SamlResponse $u.Form['SAMLResponse']
            if (-not $edited) { return @{ Ng = '応答に、書き換える値（AttributeValue・NameID）が無い' } }
            $u.Form['SAMLResponse'] = $edited
        }
        if ($c.Tamper -eq 'InResponseTo')
        {
            # 要求の ID を控えた Cookie を消す（別のブラウザから応答だけを届けた・応答を使い回したのと同じ）
            foreach ($ck in $client.Cookies.GetCookies((New-Object Uri("$appBase/Saml2/Acs")))) { $ck.Expired = $true }
        }

        $res = Invoke-AppFollow $client (Send-Http $client 'POST' $u.Url $u.Form)
        $a = Read-AppResult $res
        if (-not $a) { return @{ Ng = "結果の画面ではない（$($res.Status) $(($res.Url -split '\?')[0])）" } }

        if ($c.Kind -ne '正常')
        {
            if ($a.Result -eq 'OK')
            {
                return @{ Ng = "書き換えたのに OK になった（$($c.Tamper)）" }
            }
            if (-not $a.Message.Contains($c.Expect)) { return @{ Ng = "NG だが、理由が違う（期待 : $($c.Expect)。実際 : $($a.Message)）" } }
            return @{ Ng = ''; Detail = "$($c.Tamper) で NG（$($a.Message.Substring(0, [Math]::Min(60, $a.Message.Length)))…）" }
        }

        if ($a.Result -ne 'OK') { return @{ Ng = "サインインできない : $($a.Message)" } }
        $nameId = Get-TableValue $a.Body 'claims' 'http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier'
        if (-not $nameId) { return @{ Ng = 'クレームに NameID が無い' } }
        $count = ([regex]::Matches(([regex]::Match($a.Body, '(?s)<table id="claims"[^>]*>(.*?)</table>')).Groups[1].Value, '<tr>')).Count
        return @{ Ng = ''; Detail = "NameID $nameId、クレーム $count 個（署名・Issuer・Audience・有効期限・Destination はライブラリ、InResponseTo はアプリが確かめた）" }
    }
    finally
    {
        $client.Dispose()
    }
}

# ------------------------------------------------------------------
# 1 件
# ------------------------------------------------------------------
# 戻り値 : @{ Ng = <NG の理由（OK なら空）>; Detail = <OK のときの内容> }
function Invoke-Case($c, [string]$password)
{
    if ($c.Scheme -eq 'saml2') { return Invoke-Saml2Case $c $password }

    $client = New-Browser
    try
    {
        $r = Send-Http $client 'GET' "$appBase/Home/Login?scheme=$($c.Scheme)" $null

        # **対照（WrongKey）は、PAR の要求のクライアント認証で断られる**（認可要求まで進まない。#845）。
        #   ASP.NET Core の OIDC は、PAR が断られると例外にする（OnRemoteFailure を通らない）。理由の文言は、エラーの画面か、アプリのログに出る
        if ($c.Tamper -eq 'WrongKey')
        {
            if ($r.Status -ge 300 -and $r.Status -lt 400 -and $r.Location.StartsWith($idpInfo.Authorize)) { return @{ Ng = '別の鍵で署名したのに、PAR が通った' } }
            $why = "$($r.Body) $(Get-Content -Raw "$log.err" -ErrorAction SilentlyContinue) $(Get-Content -Raw $log -ErrorAction SilentlyContinue)"
            if ($why -match $c.Expect)
            {
                $code = if ($Matches[0].StartsWith('invalid_request')) { 'invalid_request（Authentication failed）' } else { $Matches[0] }
                return @{ Ng = ''; Detail = "PAR が $code で断られた（Login が $($r.Status)）" }
            }
            return @{ Ng = "PAR は通らなかったが、理由が分からない（Login が $($r.Status)）" }
        }

        if ($r.Status -lt 300 -or $r.Status -ge 400 -or -not $r.Location.StartsWith($idpInfo.Authorize))
        {
            return @{ Ng = "Login の後が $($r.Status)（$($idpInfo.Authorize) へのリダイレクトではない）" }
        }

        # **ライブラリの既定**：PAR（request_uri だけを載せる）。PAR を止めた版は、PKCE（S256）が載る
        if ($c.Par)
        {
            if (-not (Get-QueryValue $r.Location 'request_uri')) { return @{ Ng = '認可要求に request_uri が無い（PAR を使っていない）' } }
            $mode = 'PAR'
        }
        else
        {
            if ((Get-QueryValue $r.Location 'code_challenge_method') -ne 'S256' -or -not (Get-QueryValue $r.Location 'code_challenge'))
            {
                return @{ Ng = '認可要求に code_challenge（S256）が無い' }
            }
            $mode = Get-QueryValue $r.Location 'response_mode'
        }

        $param = @{ Challenge = 'code_challenge'; RequestUri = 'request_uri' }[$c.Tamper]
        if ($param)
        {
            $tampered = Set-QueryValue $r.Location $param (Edit-Base64Url (Get-QueryValue $r.Location $param))
            $r = [pscustomobject]@{ Status = $r.Status; Url = $r.Url; Location = $tampered; Body = $r.Body }
        }

        $u = Invoke-UntilApp $client $r $password
        if ($u.ContainsKey('Error'))
        {
            # **対照（RequestUri）：IdP が断ること**（エラー画面で止まるか、アプリへエラーを返す）
            if ($c.Tamper -eq 'RequestUri') { return @{ Ng = ''; Detail = "request_uri を書き換えると、IdP が断る（$($u.Error.Substring(0, [Math]::Min(50, $u.Error.Length)))…）" } }
            return @{ Ng = $u.Error }
        }
        if (-not $u.Url.StartsWith($callbacks[$c.Scheme])) { return @{ Ng = "戻り先が違う（$(($u.Url -split '\?')[0])）" } }

        if ($u.Form)
        {
            if ($c.Tamper -eq 'State') { $u.Form['state'] = Edit-Base64Url $u.Form['state'] }
            $res = Send-Http $client 'POST' $u.Url $u.Form
        }
        else
        {
            $url = $u.Url
            if ($c.Tamper -eq 'State') { $url = Set-QueryValue $url 'state' (Edit-Base64Url (Get-QueryValue $url 'state')) }
            $res = Send-Http $client 'GET' $url $null
        }

        $res = Invoke-AppFollow $client $res
        $a = Read-AppResult $res
        if (-not $a) { return @{ Ng = "結果の画面ではない（$($res.Status) $(($res.Url -split '\?')[0])）" } }

        if ($c.Tamper -eq 'RequestUri')
        {
            if ($a.Result -eq 'OK') { return @{ Ng = 'request_uri を書き換えたのに OK になった' } }
            return @{ Ng = ''; Detail = "request_uri を書き換えると NG（$($a.Message.Substring(0, [Math]::Min(60, $a.Message.Length)))…）" }
        }

        if ($c.Tamper -eq 'WrongSecret')
        {
            if ($a.Result -eq 'OK') { return @{ Ng = '秘密を書き換えたのに OK になった' } }
            if ($a.Message -notmatch $c.Expect) { return @{ Ng = "NG だが、理由が違う（期待 : $($c.Expect)。実際 : $($a.Message)）" } }
            return @{ Ng = ''; Detail = "トークン要求が $($Matches[0]) で断られた" }
        }

        if ($c.Tamper -eq 'State' -or $c.Tamper -eq 'Challenge')
        {
            # **対照：NG になり、しかも狙った確認で落ちたこと**
            if ($a.Result -eq 'OK') { return @{ Ng = "書き換えたのに OK になった（$($c.Tamper)）" } }
            if (-not $a.Message.Contains($c.Expect)) { return @{ Ng = "NG だが、理由が違う（期待 : $($c.Expect)。実際 : $($a.Message)）" } }
            return @{ Ng = ''; Detail = "$($c.Tamper) を書き換えると NG（$($a.Message.Substring(0, [Math]::Min(60, $a.Message.Length)))…）" }
        }

        if ($a.Result -ne 'OK') { return @{ Ng = "サインインできない : $($a.Message)" } }

        # id_token の sub と、UserInfo で得たクレーム（email）が在ること
        $sub = Get-TableValue $a.Body 'claims' 'sub'
        $email = Get-TableValue $a.Body 'claims' 'email'
        if (-not $sub) { return @{ Ng = 'クレームに sub が無い' } }
        if (-not $email) { return @{ Ng = 'クレームに email が無い（UserInfo を得ていない）' } }
        $refresh = Get-TableValue $a.Body 'tokens' 'refresh_token'
        $detail = "response_mode=$mode、sub・email を得た、refresh_token $(if ($refresh) { 'あり' } else { 'なし' })"

        if ($c.Tamper -eq 'Refresh')
        {
            # ---- 更新（#845）：結果の画面の「更新」（POST /Home/Refresh）→ 結果の画面。access_token が入れ替わり、印（refreshed）が出る
            #   アプリは、更新でもクライアント認証をし、新しい access_token で UserInfo を呼んで sub を照合する（失敗は Error の画面）
            if (-not $refresh) { return @{ Ng = "$($idpInfo.Name) が refresh_token を返さない（scope に offline_access）" } }
            $old = Get-TableValue $a.Body 'tokens' 'access_token'
            $r = Send-Http $client 'POST' "$appBase/Home/Refresh" @{ __RequestVerificationToken = (Get-Field $a.Body '__RequestVerificationToken') }
            $r = Invoke-AppFollow $client $r
            $b = Read-AppResult $r
            if (-not $b) { return @{ Ng = "更新の後が結果の画面ではない（$($r.Status) $(($r.Url -split '\?')[0])）" } }
            if ($b.Result -ne 'OK') { return @{ Ng = "更新できない : $($b.Message)" } }
            if ($b.Body -notmatch 'id="refreshed"') { return @{ Ng = '更新した印（refreshed）が無い' } }
            $new = Get-TableValue $b.Body 'tokens' 'access_token'
            if (-not $new -or $new -eq $old) { return @{ Ng = '更新しても access_token が入れ替わらない' } }
            $how = if ($c.Scheme -eq 'oidc-pkjwt') { 'private_key_jwt' } else { 'client_secret_post' }
            return @{ Ng = ''; Detail = "refresh_token で更新した（$how で認証）。access_token が入れ替わり、UserInfo の sub が同じ" }
        }

        if ($c.Tamper -eq 'Revoke')
        {
            # ---- 取り消し（#847）：結果の画面の「取り消し」（POST /Home/Revoke）→ 結果の画面（印 revoked）→「更新」（POST /Home/Refresh）が断られる
            #   アプリは、取り消しでもクライアント認証をし、取り消した refresh_token を Cookie にわざと残す（HomeController.Revoke の remarks）
            if (-not $refresh) { return @{ Ng = "$($idpInfo.Name) が refresh_token を返さない（scope に offline_access）" } }
            $r = Send-Http $client 'POST' "$appBase/Home/Revoke" @{ __RequestVerificationToken = (Get-Field $a.Body '__RequestVerificationToken') }
            $r = Invoke-AppFollow $client $r
            $b = Read-AppResult $r
            if (-not $b) { return @{ Ng = "取り消しの後が結果の画面ではない（$($r.Status) $(($r.Url -split '\?')[0])）" } }
            if ($b.Result -ne 'OK') { return @{ Ng = "取り消せない : $($b.Message)" } }
            if ($b.Body -notmatch 'id="revoked"') { return @{ Ng = '取り消した印（revoked）が無い' } }
            $r = Send-Http $client 'POST' "$appBase/Home/Refresh" @{ __RequestVerificationToken = (Get-Field $b.Body '__RequestVerificationToken') }
            $r = Invoke-AppFollow $client $r
            $d = Read-AppResult $r
            if (-not $d) { return @{ Ng = "取り消した後の更新が、結果・失敗の画面ではない（$($r.Status) $(($r.Url -split '\?')[0])）" } }
            if ($d.Result -eq 'OK') { return @{ Ng = '取り消したのに、更新できた（取り消しが効いていない）' } }
            if (-not $d.Message.Contains('更新が断られました : invalid_grant')) { return @{ Ng = "取り消した後の更新が、別の理由で NG（$($d.Message)）" } }
            $how = if ($c.Scheme -eq 'oidc-pkjwt') { 'private_key_jwt' } else { 'client_secret_post' }
            return @{ Ng = ''; Detail = "refresh_token を取り消した（$how で認証）。その後の更新を IdP が invalid_grant で断った" }
        }

        if ($c.Tamper -ne 'Logout') { return @{ Ng = ''; Detail = $detail; IdToken = (Get-TableValue $a.Body 'tokens' 'id_token') } }

        # ---- RP-Initiated Logout：アプリ → IdP の end_session → アプリ（SignedOutCallbackPath）→ SignedOut
        $r = Send-Http $client 'GET' "$appBase/Home/Logout" $null
        if ($r.Status -lt 300 -or $r.Status -ge 400 -or -not $r.Location.StartsWith($stubBase))
        {
            return @{ Ng = "Logout の後が $($r.Status)（IdP の end_session へのリダイレクトではない : $(($r.Location -split '\?')[0])）" }
        }
        if (-not (Get-QueryValue $r.Location 'id_token_hint') -or -not (Get-QueryValue $r.Location 'post_logout_redirect_uri'))
        {
            return @{ Ng = 'end_session に id_token_hint・post_logout_redirect_uri が無い' }
        }
        $u = Invoke-UntilApp $client $r $password
        if ($u.ContainsKey('Error')) { return @{ Ng = "ログアウト : $($u.Error)" } }
        if (-not $u.Url.StartsWith($signedOutCallbacks[$c.Scheme])) { return @{ Ng = "ログアウトの戻り先が違う（$(($u.Url -split '\?')[0])）" } }
        $res = Invoke-AppFollow $client (Send-Http $client 'GET' $u.Url $null)
        $a = Read-AppResult $res
        if (-not $a -or $a.Result -ne 'SIGNED_OUT') { return @{ Ng = "ログアウトの後の画面ではない（$($res.Status) $(($res.Url -split '\?')[0])）" } }

        # アプリの Cookie が消えたこと（結果の画面は、サインインを求めてリダイレクトする）
        $r = Send-Http $client 'GET' "$appBase/Home/Result" $null
        if ($r.Status -lt 300 -or $r.Status -ge 400) { return @{ Ng = 'ログアウトの後も、結果の画面が開ける（アプリの Cookie が残っている）' } }
        return @{ Ng = ''; Detail = 'end_session（id_token_hint・post_logout_redirect_uri）から戻り、アプリの Cookie が消えた' }
    }
    finally
    {
        $client.Dispose()
    }
}

# ------------------------------------------------------------------
# 鍵の入れ替え（-KeyRotation）
# ------------------------------------------------------------------
# 鍵の入れ替えの部品（Get-JwtKid・New-RotatedResource・Restart-Stub など）は StubKeyRotation.ps1（#752 で切り出した）

# 入れ替えの前に 1 回サインインし（RP が古い鍵の JWK Set を持つ）、スタブを新しい鍵で起こし直して、もう一度サインインする
#   **入れ替えの後の 1 回目で通らなければ、もう 1 回だけ試す**（RP が、知らない kid で JWK Set の読み直しを頼み、その回は断る作りもある）。
#   どちらで通ったかを、結果に書く
function Invoke-KeyRotation([string]$password)
{
    $c = @{ Scheme = 'oidc'; Par = $true; Tamper = 'None' }
    $stubLog = Join-Path $OutputDir 'stub_KeyRotation_rotated'
    $rotated = Join-Path $OutputDir 'rotated-resource'

    $add = {
        param($name, $ok, $detail)
        $script:krOut += [pscustomobject]@{ ケース = $name; 種別 = '正常'; 結果 = $(if ($ok) { 'OK' } else { 'NG' }); 内容 = $detail }
        Write-Output ("  {0,-4}{1,-16}{2,-20}{3}" -f $(if ($ok) { 'OK' } else { 'NG' }), '正常', $name, $detail) | Out-Host
    }
    $script:krOut = @()

    $r = try { Invoke-Case $c $password } catch { @{ Ng = $_.Exception.Message } }
    $kid1 = Get-JwtKid $r.IdToken
    if ($r.Ng) { & $add 'oidc / 鍵の入れ替えの前' $false $r.Ng; return $script:krOut }
    & $add 'oidc / 鍵の入れ替えの前' $true "kid $kid1"

    try
    {
        $newKids = New-RotatedResource $resourceSource $rotated
        if (-not (Restart-Stub $here $idpInfo.Discovery $rotated $stubLog))
        {
            & $add 'oidc / 鍵の入れ替えの後' $false "スタブが新しい鍵で起動しない（ログ : $stubLog.*.txt）"
            return $script:krOut
        }

        $try = 0
        $first = $null
        do
        {
            $try++
            $r = try { Invoke-Case $c $password } catch { @{ Ng = $_.Exception.Message } }
            if ($try -eq 1) { $first = $r }
        } while ($r.Ng -and $try -lt 2)

        $kid2 = Get-JwtKid $r.IdToken
        if ($r.Ng) { & $add 'oidc / 鍵の入れ替えの後' $false "2 回とも通らない（1 回目 : $($first.Ng)。2 回目 : $($r.Ng)）" }
        elseif ($kid2 -eq $kid1) { & $add 'oidc / 鍵の入れ替えの後' $false "id_token の kid が変わっていない（$kid2。スタブが新しい鍵で署名していない）" }
        elseif ($newKids -notcontains $kid2) { & $add 'oidc / 鍵の入れ替えの後' $false "id_token の kid（$kid2）が、新しい JWK Set に無い" }
        elseif ($try -eq 1) { & $add 'oidc / 鍵の入れ替えの後' $true "kid $kid2。JWK Set を読み直し、1 回目で通った" }
        else
        {
            # 断りの理由は、IdentityModel のエラーの番号（IDX10503 など）だけを出す（本文は長く、PII を伏せた文言が続く）
            $idx = @([regex]::Matches([string]$first.Ng, 'IDX\d+') | ForEach-Object { $_.Value } | Select-Object -Unique) -join '・'
            $why = if ($idx) { $idx } else { ([string]$first.Ng).Substring(0, [Math]::Min(60, ([string]$first.Ng).Length)) }
            & $add 'oidc / 鍵の入れ替えの後' $true "kid $kid2。1 回目は断り（$why）、JWK Set を読み直して 2 回目で通った"
        }
    }
    finally
    {
        # **元の鍵で起こし直す**（後の E2E が、元の鍵の前提で動くため）
        $stubLog = Join-Path $OutputDir 'stub_KeyRotation_restored'
        if (-not (Restart-Stub $here $idpInfo.Discovery '' $stubLog)) { & $add 'スタブを元の鍵に戻す' $false "スタブが起動しない（ログ : $stubLog.*.txt）" }
    }
    return $script:krOut
}

function Test-PortInUse([int]$port)
{
    try
    {
        $c = New-Object System.Net.Sockets.TcpClient
        $c.Connect('localhost', $port)
        $c.Close()
        return $true
    }
    catch { return $false }
}

# ------------------------------------------------------------------
# 前提
# ------------------------------------------------------------------
Write-Output '=== 前提 ==='
$lack = @()

$probe = New-Browser
$d = Send-Http $probe 'GET' $idpInfo.Discovery $null
$probe.Dispose()
if ($d.Status -ne 200) { $lack += "$($idpInfo.Name) が応答しません（$($idpInfo.Discovery)。$($idpInfo.StartHint)）" }

if (-not (Test-Path $appDll)) { $lack += "ビルドされていません : $appDll（CS\11_Build_SpRp_sample.bat）" }
if (Test-PortInUse $appPort) { $lack += "ポート $appPort が使用中です（SpRp_MVC2 を別に動かしていないか）" }

#   **テスト利用者のパスワードは、スタブの土台の appsettings.json の TestUserPWD**。Keycloak は realm の定義の値
$appSettings = $StubAppSettings
$password = $null
if ($Idp -eq 'KCK')
{
    $password = Get-KckPassword $idpInfo 'tanaka'
}
else
{
    if ([string]::IsNullOrEmpty($appSettings))
    {
        . (Join-Path $progRoot '..\files\tools\PowerShell\RepoPaths\RepoPath.ps1')
        $MpasRoot = Resolve-RepoPath -Variable OT_MPAS_PATH -Argument $MpasRoot -ArgumentName '-MpasRoot'
        $appSettings = $(if ($MpasRoot) { Join-Path $MpasRoot 'root\programs\MultiPurposeAuthSiteCore\MultiPurposeAuthSiteCore\appsettings.json' } else { '' })
    }
    if ($appSettings -and (Test-Path $appSettings))
    {
        $m = [regex]::Match([IO.File]::ReadAllText($appSettings), '"TestUserPWD"\s*:\s*"([^"]*)"')
        if ($m.Success) { $password = $m.Groups[1].Value }
    }
}
if (-not $password) { $lack += "テスト利用者のパスワードを読めません（$appSettings。-MpasRoot か -StubAppSettings で場所を指定する）" }

if ($KeyRotation)
{
    #   **元のリソース**：スタブに渡しているもの（STUB_RESOURCE_DIR。StubKeyRotation.ps1）
    $resourceSource = Get-StubResourceSource $MpasRoot
    if ($Idp -ne 'Stub') { $lack += '-KeyRotation は、-Idp Stub だけ（スタブを起こし直す）' }
    $lack += @(Test-StubRotationResource $resourceSource)
}
elseif ($cases.Count -eq 0) { $lack += 'ケースがありません（-Only を確かめる）' }

if ($lack.Count -gt 0)
{
    foreach ($l in $lack) { Write-Output "  NG  $l" }
    exit 2
}
Write-Output "  OK  $($idpInfo.Name)（$($idpInfo.Issuer)）・ビルド・ポート・テスト利用者"

# ------------------------------------------------------------------
# 実行
# ------------------------------------------------------------------
$results = @()
$log = Join-Path $OutputDir 'app_SpRp_MVC2.log'
$proc = $null

# **アプリを起こす**（$extra：ケースが替える設定。誤った秘密・鍵の対照。#845）。起きなければ $null
function Start-SpRpApp([hashtable]$extra)
{
    # **コンテンツ ルートを合わせるため、出力フォルダを作業ディレクトリにする**（appsettings.json の Kestrel の節で 44337 を待ち受ける）
    $dllFull = (Resolve-Path $appDll).Path

    # **IdP がスタブでなければ、Authority を環境変数で差し替える**（SpRp__Authority。起動したら、このプロセスからは消す）
    #   **Linux の上では、設定の C:/root/... も、このリポジトリの root/... に差し替える**（Idp.ps1。SpRp:OidcPrivateKeyJwt:RsaPfxFilePath）
    $envConfig = @{}
    if ($Idp -ne 'Stub') { $envConfig['SpRp__Authority'] = $idpInfo.Issuer }
    if (Test-E2EOnLinux)
    {
        $envConfig['SpRp__OidcPrivateKeyJwt__RsaPfxFilePath'] = Convert-E2EPath 'C:/root/files/resource/X509/SHA256RSA_Client.pfx' $here
        $envConfig['SpRp__Saml2__SigningPfxFilePath'] = Convert-E2EPath 'C:/root/files/resource/X509/SHA256RSA_Client.pfx' $here
    }
    if ($extra) { foreach ($k in $extra.Keys) { $envConfig[$k] = Convert-E2EPath $extra[$k] $here } }
    foreach ($k in $envConfig.Keys) { [Environment]::SetEnvironmentVariable($k, $envConfig[$k]) }
    try
    {
        $hidden = Get-E2EHiddenWindow
        $proc = Start-Process 'dotnet' -ArgumentList "`"$dllFull`"" `
            -PassThru @hidden -WorkingDirectory (Split-Path $dllFull) `
            -RedirectStandardOutput $log -RedirectStandardError "$log.err"
    }
    finally
    {
        # Remove-Item で消す（PowerShell 7 で $null を設定すると空の値で残る。#744）
        foreach ($k in $envConfig.Keys) { Remove-Item "Env:$k" -ErrorAction SilentlyContinue }
    }

    $up = $false
    $probe = New-Browser
    try
    {
        for ($i = 0; $i -lt 60 -and -not $up; $i++)
        {
            Start-Sleep -Milliseconds 500
            $up = (Send-Http $probe 'GET' "$appBase/" $null).Status -eq 200
        }
    }
    finally { $probe.Dispose() }

    if (-not $up)
    {
        Stop-SpRpApp $proc
        return $null
    }
    return $proc
}

function Stop-SpRpApp($p)
{
    if ($p -and -not $p.HasExited)
    {
        $p.Kill()
        $p.WaitForExit(10000) | Out-Null
    }
}

try
{
    $proc = Start-SpRpApp $null
    if (-not $proc)
    {
        Write-Output "  NG  SpRp_MVC2 が起動しない（ログ : $log）"
        exit 1
    }
    $current = $null

    Write-Output ''
    Write-Output "=== SpRp_MVC2（$appBase） ==="

    if ($KeyRotation)
    {
        $results += Invoke-KeyRotation $password
        $cases = @()
    }

    foreach ($c in $cases)
    {
        try
        {
            # **設定を替えるケースは、アプリを起こし直す**（替えた設定は、そのケースの間だけ。#845）
            if ($c.AppConfig -ne $current)
            {
                Stop-SpRpApp $proc
                $proc = Start-SpRpApp $c.AppConfig
                $current = $c.AppConfig
                if (-not $proc) { throw "設定を替えた SpRp_MVC2 が起動しない（ログ : $log）" }
            }
            $r = Invoke-Case $c $password
        }
        catch
        {
            $r = @{ Ng = $_.Exception.Message }
        }

        $ok = [string]::IsNullOrEmpty($r.Ng)
        $detail = if ($ok) { $r.Detail } else { $r.Ng }
        $results += [pscustomobject]@{ ケース = $c.Name; 種別 = $c.Kind; 結果 = $(if ($ok) { 'OK' } else { 'NG' }); 内容 = $detail }
        Write-Output ("  {0,-4}{1,-16}{2,-20}{3}" -f $(if ($ok) { 'OK' } else { 'NG' }), $c.Kind, $c.Name, $detail)
    }
}
finally
{
    Stop-SpRpApp $proc
}

Write-Output ''
Write-Output '================ サマリ ================'
Write-Output ''
Write-SummaryTable $results

Write-Output ''
Write-E2EResult $results 'Mvc2E2E' $Idp $OutputDir $PSBoundParameters

$ngCount = @($results | Where-Object { $_.結果 -ne 'OK' }).Count
Write-Output ''
if ($ngCount -eq 0)
{
    Write-Output "  すべて OK（$($results.Count) 件）"
    exit 0
}
Write-Output "  NG $ngCount 件 / $($results.Count) 件（ログ : $OutputDir）"
exit 1
