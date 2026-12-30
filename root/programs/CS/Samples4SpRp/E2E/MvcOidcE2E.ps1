<#
.SYNOPSIS
    SpRp_MVC の一般の OIDC（OidcController。コンフィデンシャル クライアント ＋ PKCE ＋ PAR）の認可コード フローを、MPAS のスタブで通す E2E（#772）。

.DESCRIPTION
    ＜何を確かめるか＞
      **SpRp_MVC の Oidc/Start から、IdP のログイン・同意を通り、戻り（Oidc/Callback）の結果が OK になるまで**を、ブラウザの代わりに HTTP で辿る。

      **ケースは、Open棟梁 の部品を使わない SpRp_MVC2 の E2E（Mvc2E2E.ps1）の OIDC のケースと対にする**（ライブラリ 2 つ × IdP 2 つの 2 × 2 で対称にする。#772）。
      | flow（SpRp_MVC2 のスキーム） | 正常 | 対照（書き換えると NG になること） |
      |---|---|---|
      | secret（oidc。PAR ＋ client_secret_post） | id_token の検証・UserInfo | state を書き換える / request_uri を書き換える |
      | pkjwt（oidc-pkjwt。PAR ＋ private_key_jwt） | 同上 | 別の鍵で client_assertion に署名する（PAR が断られる。#845） |
      | secret_nopar（oidc-nopar。PAR なし ＋ client_secret_post） | 同上（認可要求に code_challenge（S256）が載る） | code_challenge を書き換える / 秘密を書き換える（トークン要求が断られる。#845） |

      | secret / refresh・pkjwt / refresh（oidc / refresh・oidc-pkjwt / refresh） | サインインの後、結果の画面の「更新」で、サインインと同じ方法で認証して更新する（access_token が入れ替わる。RFC 6749 §6。#845） | —（下の「更新の対照」） |
      | secret / logout（oidc / logout） | サインインの後、結果の画面の「ログアウト」で、IdP の end_session（id_token_hint・post_logout_redirect_uri・state）へ行き、戻ると、**アプリのセッションが消えている**（その後の「更新」が断られる。OpenID Connect RP-Initiated Logout 1.0 §2・§3。#849） | ログアウトの戻りの state を書き換える（LogoutState。アプリが断る） |
      | secret / revoke・pkjwt / revoke（oidc / revoke・oidc-pkjwt / revoke） | サインインの後、結果の画面の「取り消し」で、サインインと同じ方法で認証して refresh_token を取り消し、**その後の「更新」を IdP が断る**（RFC 7009 §2.1。取り消しの応答は、無効なトークンでも 200 なので、更新で確かめる。§2.2。#847） | — |

      **対にしないもの**：SAML2（SpRp_MVC には無い）。**ログアウトは #849 で対にした**（SpRp_MVC2 には、ログアウトの state の対照は無い。ライブラリが確かめる）。
      **更新の対照は回さない**（誤った秘密で起こし直すと、SpRp_MVC はサーバのセッションごと refresh_token が消える。..\README.md の「クライアントの種別ごとの確かめ」）。

      **対照が要るのは、確かめる処理を省いた実装でも、正常の側は通ってしまうため**（MvcFapi1E2E.ps1 と同じ考え方）。
      - State       : 戻りの state を書き換える。**アプリが断る**（RFC 6749 §10.12）
      - RequestUri  : 認可要求の request_uri を書き換える。**IdP が断る**（RFC 9126 §4。code を持った戻りがアプリに届かなければ OK）
      - Challenge   : 認可要求（PAR なし）の code_challenge を書き換える。**IdP がトークン要求を invalid_grant で断る**（RFC 7636 §4.6）
                      PAR では PKCE は PAR の要求（裏の通信）に載るので、ブラウザ側から書き換えられない（Mvc2E2E.ps1 と同じ理由で、PAR なしの版で行う）
      - WrongSecret : 秘密を書き換えた設定でアプリを起こし直す（PAR なしの版。トークン要求のクライアント認証。**IdP が断る**。RFC 6749 §2.3.1・§5.2。#845）
      - WrongKey    : client_assertion を署名する鍵を、登録と違う鍵（SHA256RSAClientCert.pfx）にして起こし直す（PAR の要求のクライアント認証。**IdP が断る**。RFC 7523 §3。#845）
                      **秘密を持つクライアントの対照**（クライアントの種別の軸。..\README.md の「クライアントの種別ごとの確かめ」）。
                      理由は invalid_client（RFC 6749 §5.2・RFC 9126 §2.3）。**Keycloak は、トークン要求では unauthorized_client、
                      PAR の要求では invalid_request（Authentication failed.）を返す**ので、それも受ける（IdP の違い。..\README.md 2.5 節）

    ＜前提（このスクリプトは起動しない）＞
      | 前提 | 確かめ方 |
      |---|---|
      | MPAS のスタブ | **SpRp_MVC のクライアントを登録して起動する**（..\container\Stub\StubCompose.ps1。既定で Samples4SpRp.stub.json を渡す） |
      | ビルド | CS\11_Build_SpRp_sample.bat（または DotNet\MVC\1_Build.bat） |
      | ポート 44336 | 空いている（SpRp_MVC は、IdP に登録した戻り先の URL で動かす） |

      **SQL Server は要らない。**

    ＜IdP を Keycloak にする（-Idp KCK）＞
      **ケースと対照は、スタブと同じ**（MvcFapi2E2E.ps1 と同じく、SpRp_MVC の issuer・Discovery だけを環境変数で差し替える。Idp.ps1）。
      **Keycloak は ..\container\KCK\KckCompose.ps1 で起動する。** クライアントは ..\container\KCK\realm\sprp-realm.json に、スタブと同じ値で登録してある。

    ＜ブラウザの代わり＞
      HttpClient（リダイレクトは自分で辿る。Cookie の入れ物は 1 つ。部品は MvcFapi2E2E.ps1 と同じ作り）。
      **1 件ごとに入れ物を作り直す**（アプリのセッション = state などを、前の件から持ち越さない）。

.PARAMETER Only
    ケース名の部分一致で絞る（複数可。例 "pkjwt"、"nopar"）

.PARAMETER SkipControl
    対照のケースを省く

.PARAMETER Idp
    Stub（MPAS のスタブ。既定）/ KCK（Keycloak。..\container\KCK）

.PARAMETER MpasRoot
    MultiPurposeAuthSite のリポジトリの場所。**省けば、環境変数 OT_MPAS_PATH ＞ RepoPaths.csv（無ければ _RepoPaths.csv）の既定**
    （root\files\tools\PowerShell\RepoPaths\RepoPath.ps1。#652）。どれを使ったかを表示する。-Idp KCK では使わない。

.PARAMETER StubAppSettings
    スタブの土台にした appsettings.json（テスト利用者のパスワード TestUserPWD を読む）。
    省けば MPAS の既定（MpasRoot\root\programs\MultiPurposeAuthSiteCore\MultiPurposeAuthSiteCore\appsettings.json）。-Idp KCK では使わない。

.PARAMETER OutputDir
    アプリのログを置く場所

.EXAMPLE
    .\MvcOidcE2E.ps1

.EXAMPLE
    .\MvcOidcE2E.ps1 -Only "pkjwt" -SkipControl

.EXAMPLE
    .\MvcOidcE2E.ps1 -Idp KCK

.NOTES
    終了コード : 0 = すべて OK、1 = NG あり、2 = 前提が足りない

    作成者          ：玄人 幸道
    更新履歴        ：
     日時        更新者            内容
     ----------  ----------------  -------------------------------------------------
     2026/12/20  玄人 幸道         新規（#772。MvcFapi2E2E.ps1 と同じ作り。ケースは Mvc2E2E.ps1 の OIDC と対）
     2026/12/20  玄人 幸道         誤った秘密・鍵の対照（WrongSecret・WrongKey）を足した。設定を替えてアプリを起こし直す（#845）
     2026/12/20  玄人 幸道         refresh_token での更新（secret / refresh・pkjwt / refresh。クライアント認証あり）を足した（#845）
     2026/12/30  玄人 幸道         refresh_token の取り消し（secret / revoke・pkjwt / revoke。クライアント認証あり。RFC 7009）を足した（#847）
     2026/12/30  玄人 幸道         ログアウト（secret / logout。RP-Initiated Logout）と、その戻りの state の対照（LogoutState）を足した（Mvc2E2E.ps1 の oidc / logout と対。#849）
#>
[CmdletBinding()]
param(
    [string[]] $Only,

    [switch] $SkipControl,

    [ValidateSet('Stub', 'KCK')]
    [string] $Idp = 'Stub',

    [string] $MpasRoot = '',

    [string] $StubAppSettings = '',

    # Linux には TEMP が無い（#703）
    [string] $OutputDir = (Join-Path $(if ($env:TEMP) { $env:TEMP } else { [IO.Path]::GetTempPath() }) 'OpenTouryoE2E')
)

$ErrorActionPreference = 'Stop'

# コンソールの出力を UTF-8 に（11_CODING.md 5 節）
if ([Console]::OutputEncoding.CodePage -ne 65001)
{
    [Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
}

# パスの既定値は param() に書かない（5.1 の -File で $PSScriptRoot が空になる。11_CODING.md 5 節）
$here = Split-Path -Parent $PSCommandPath
$progRoot = (Resolve-Path (Join-Path $here '..\..\..')).Path   # root\programs（E2E → Samples4SpRp → CS → programs）
. (Join-Path $progRoot '..\files\tools\PowerShell\Verify\SummaryTable.ps1')  # #687 で移した

New-Item -ItemType Directory -Force $OutputDir | Out-Null

# 5.1（.NET Framework）は既定で TLS 1.2 を使わないことがある
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.Net.Http

# **IdP の違い（URL・画面・サンプルの設定の差し替え）は Idp.ps1 にまとめてある**
. (Join-Path $here 'Idp.ps1')
$idpInfo = Get-E2EIdp $Idp $here
$stubBase = $idpInfo.Base   # IdP の画面の URL の頭（KCK でも、この名前のまま使う）
$testUser = $idpInfo.User

$appPort = 44336
$appBase = "https://localhost:$appPort"
$callback = "$appBase/Oidc/Callback"
$signedOut = "$appBase/Oidc/SignedOut"   # ログアウトの後の戻り先（SpRp_OidcPostLogoutRedirectUri。#849）
$appDll = Join-Path $here '..\DotNet\MVC\SpRp_MVC\bin\Debug\net10.0\SpRp_MVC.dll'

# ------------------------------------------------------------------
# ケース（Mvc2E2E.ps1 の OIDC のケースと対。#772）
# ------------------------------------------------------------------
#   Tamper : None（正常）/ State（戻りの state を書き換える）/ RequestUri（認可要求の request_uri を書き換える。IdP が断る）
#            / Challenge（PAR なしの認可要求の code_challenge を書き換える。トークン要求が invalid_grant で断られる）
#            / Logout（正常にサインインしてから、RP-Initiated Logout。#849）/ LogoutState（ログアウトの戻りの state を書き換える。アプリが断る）
#   Par    : 認可要求が client_id・request_uri だけか（PAR）、パラメタがクエリに載るか（PAR なし）
#   Expect : 結果の画面の NG の理由に含まれるべき文言（アプリが断る対照。IdP が断る対照は、code が届かないことを見る）
$cases = @(
    @{ Flow = 'secret';       Par = $true;  Tamper = 'None' }
    @{ Flow = 'secret';       Par = $true;  Tamper = 'State';      Expect = 'state が' }
    @{ Flow = 'secret';       Par = $true;  Tamper = 'RequestUri' }
    @{ Flow = 'pkjwt';        Par = $true;  Tamper = 'None' }
    @{ Flow = 'secret';       Par = $true;  Tamper = 'Refresh' }
    @{ Flow = 'pkjwt';        Par = $true;  Tamper = 'Refresh' }
    # **取り消し（#847）**：取り消した後の更新が断られることで、取り消しが効いたことを見る（RFC 7009 §2.1・§2.2）
    @{ Flow = 'secret';       Par = $true;  Tamper = 'Revoke' }
    @{ Flow = 'pkjwt';        Par = $true;  Tamper = 'Revoke' }
    # **ログアウト（#849。Mvc2E2E.ps1 の oidc / logout と対）**：戻ると、アプリのセッションが消えている
    @{ Flow = 'secret';       Par = $true;  Tamper = 'Logout' }
    @{ Flow = 'secret';       Par = $true;  Tamper = 'LogoutState'; Expect = 'state が、ログアウトで送った値と違います' }
    @{ Flow = 'secret_nopar'; Par = $false; Tamper = 'None' }
    @{ Flow = 'secret_nopar'; Par = $false; Tamper = 'Challenge';  Expect = 'invalid_grant' }
    # **誤った秘密・鍵（#845）**：設定（AppConfig）を替えて、アプリを起こし直して回す。**正常の後に回す**（MPAS は、連続した認証の失敗を数え、成功で消す。#305）
    @{ Flow = 'secret_nopar'; Par = $false; Tamper = 'WrongSecret'; Expect = 'invalid_client|unauthorized_client'
       AppConfig = @{ SpRp_OidcClientSecret = 'WrongSecretForE2E-WrongSecretForE2E-1234567' } }
    @{ Flow = 'pkjwt';        Par = $true;  Tamper = 'WrongKey';    Expect = "invalid_client|invalid_request.{0,40}Authentication failed"
       AppConfig = @{ SpRp_RsaPfxFilePath = 'C:/root/files/resource/X509/SHA256RSAClientCert.pfx'; SpRp_RsaPfxPassword = 'test' } }
)

foreach ($c in $cases)
{
    $c.Name = $c.Flow + $(if ($c.Tamper -eq 'Refresh') { ' / refresh' } elseif ($c.Tamper -eq 'Revoke') { ' / revoke' } elseif ($c.Tamper -in 'Logout', 'LogoutState') { ' / logout' } else { '' })
    $c.Kind = if ($c.Tamper -in 'None', 'Refresh', 'Revoke', 'Logout') { '正常' } else { '対照（' + $c.Tamper + '）' }
}

if ($SkipControl) { $cases = @($cases | Where-Object { $_.Tamper -eq 'None' }) }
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
    return $client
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

# ------------------------------------------------------------------
# スタブ（IdP）の画面を通し、アプリへ戻る手前で止める
# ------------------------------------------------------------------
# **スタブの中のリダイレクトだけを辿る。** アプリの戻り先へのリダイレクトが来たら、その URL を返す（届けない）。
# 戻り値 : @{ Callback = <戻り先の URL>; Error = <止まった理由> }
function Invoke-UntilCallback($client, $res, [string]$password, [string]$target = $callback)
{
    # $target : 辿り着けば止めるアプリの URL（既定は認可応答の戻り先。ログアウトでは post_logout_redirect_uri。#849）
    for ($i = 0; $i -lt 20; $i++)
    {
        if ($res.Status -ge 300 -and $res.Status -lt 400 -and $res.Location)
        {
            if ($res.Location.StartsWith($target)) { return @{ Callback = $res.Location } }
            if (-not $res.Location.StartsWith($stubBase))
            {
                return @{ Error = "スタブからアプリ以外へリダイレクトした（$(($res.Location -split '\?')[0])）" }
            }
            $res = Send-Http $client 'GET' $res.Location $null
            continue
        }

        if ($res.Status -ne 200 -or -not $res.Url.StartsWith($stubBase))
        {
            return @{ Error = "スタブで止まった（$($res.Status) $(($res.Url -split '\?')[0])）" }
        }

        if ($Idp -eq 'KCK')
        {
            # **Keycloak の画面**（ログイン・同意。Idp.ps1）。それ以外の画面は、エラー画面として止める
            $post = Get-KckFormPost $res $testUser $password 'accept'
            if (-not $post)
            {
                $msg = [regex]::Match($res.Body, 'class="[^"]*kc-feedback-text[^"]*"[^>]*>([^<]*)<')
                return @{ Error = "Keycloak のエラー画面（$(($res.Url -split '\?')[0])。$($msg.Groups[1].Value.Trim())）" }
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
            # ログイン画面でも同意画面でもない（エラー画面など。クライアントが登録されていないと、ここになる）
            return @{ Error = "スタブのエラー画面（$(($res.Url -split '\?')[0])。スタブを StubCompose.ps1（既定で Samples4SpRp.stub.json を渡す）で起動したか）" }
        }
    }
    return @{ Error = 'スタブの画面が終わらない' }
}

# ------------------------------------------------------------------
# URL の読み書き・戻り先の書き換え（対照）
# ------------------------------------------------------------------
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

function Get-QueryNames([string]$url)
{
    $q = ($url -split '\?', 2)[1]
    if (-not $q) { return @() }
    return @($q.Split('&') | ForEach-Object { [Uri]::UnescapeDataString(($_ -split '=', 2)[0]) } | Sort-Object)
}

# base64url の 1 文字目を別の文字にする（長さと文字種は変えない）
function Edit-Base64Url([string]$s)
{
    $first = if ($s[0] -eq 'A') { 'B' } else { 'A' }
    return $first + $s.Substring(1)
}

# IdP が断るべき認可要求を送り、**code を持った戻りがアプリに届かない**ことを見る（戻り値 : NG の理由。OK なら空）
function Test-Refused($client, [string]$authorizeUrl, [string]$password, [string]$what)
{
    $r = Send-Http $client 'GET' $authorizeUrl $null
    $u = Invoke-UntilCallback $client $r $password
    if ($u.Error) { return '' }                                   # IdP のエラー画面などで止まった（断られた）
    if (Get-QueryValue $u.Callback 'code') { return "$what のに、code を持った戻りになった" }
    return ''                                                     # error を持った戻り（断られた）
}

# ------------------------------------------------------------------
# 1 件を通す（戻り値 : NG の理由。OK なら空）
# ------------------------------------------------------------------
function Invoke-Case($c, [string]$password)
{
    $client = New-Browser
    try
    {
        $r = Send-Http $client 'GET' "$appBase/Oidc/Start?flow=$($c.Flow)" $null
        if ($r.Status -lt 300 -or $r.Status -ge 400 -or -not $r.Location.StartsWith($idpInfo.Authorize))
        {
            $m = [regex]::Match($r.Body, 'id="result" data-result="(OK|NG)">([^<]*)<')
            $why = if ($m.Success) { [System.Net.WebUtility]::HtmlDecode($m.Groups[2].Value) } else { "$($r.Status)" }
            # **対照（WrongKey）は、PAR の要求のクライアント認証で断られる**（認可要求まで進まない。#845）
            if ($c.Tamper -eq 'WrongKey' -and $m.Success -and $m.Groups[1].Value -eq 'NG')
            {
                if ($why -match $c.Expect)
                {
                    $code = if ($Matches[0].StartsWith('invalid_request')) { 'invalid_request（Authentication failed）' } else { $Matches[0] }
                    $script:caseDetail = "PAR が $code で断られた"; return ''
                }
                return "NG だが、理由が違う（期待 : $($c.Expect)。実際 : $why）"
            }
            return "Start の後が $($idpInfo.Authorize) へのリダイレクトではない（$why）"
        }
        if ($c.Tamper -eq 'WrongKey') { return '別の鍵で署名したのに、PAR が通った' }

        # **PAR なら、認可要求は client_id と request_uri だけ**（RFC 9126 §4）。**PAR なしなら、code_challenge（S256）が載る**（RFC 7636 §4.3）
        $authorizeUrl = $r.Location
        $names = (Get-QueryNames $authorizeUrl) -join ','
        if ($c.Par)
        {
            if ($names -ne 'client_id,request_uri') { return "認可要求のパラメタが client_id・request_uri だけではない（$names）" }
        }
        elseif ((Get-QueryValue $authorizeUrl 'code_challenge_method') -ne 'S256' -or -not (Get-QueryValue $authorizeUrl 'code_challenge'))
        {
            return "PAR なしの認可要求に、code_challenge（S256）が無い（$names）"
        }

        # **対照（RequestUri）：認可要求の request_uri を書き換える**（預けていない request_uri。IdP が断る）
        if ($c.Tamper -eq 'RequestUri')
        {
            $ru = Get-QueryValue $authorizeUrl 'request_uri'
            return Test-Refused $client (Set-QueryValue $authorizeUrl 'request_uri' ($ru.Substring(0, $ru.Length - 1) + $(if ($ru.EndsWith('A')) { 'B' } else { 'A' }))) $password 'request_uri を書き換えた'
        }

        # **対照（Challenge）：認可要求の code_challenge を書き換える**（code_verifier と合わなくなる）
        if ($c.Tamper -eq 'Challenge')
        {
            $r = Send-Http $client 'GET' (Set-QueryValue $authorizeUrl 'code_challenge' (Edit-Base64Url (Get-QueryValue $authorizeUrl 'code_challenge'))) $null
        }

        $u = Invoke-UntilCallback $client $r $password
        if ($u.Error) { return $u.Error }

        $url = $u.Callback
        if ($c.Tamper -eq 'State')
        {
            $state = Get-QueryValue $url 'state'
            if (-not $state) { throw '戻りに state がありません' }
            $url = Set-QueryValue $url 'state' (Edit-Base64Url $state)
        }

        $res = Send-Http $client 'GET' $url $null
        if ($res.Status -ne 200) { return "戻りが $($res.Status)" }

        $m = [regex]::Match($res.Body, 'id="result" data-result="(OK|NG)">([^<]*)<')
        if (-not $m.Success) { return '結果の画面ではない' }

        $result = $m.Groups[1].Value
        $text = [System.Net.WebUtility]::HtmlDecode($m.Groups[2].Value)

        if ($c.Tamper -eq 'None')
        {
            if ($result -ne 'OK') { return $text }
            return ''
        }

        if ($c.Tamper -eq 'Refresh')
        {
            # ---- 更新（#845）：結果の画面の「更新」（POST /Oidc/Refresh）→ 結果の画面。access_token の指紋が変わり、印（refreshed）が出る
            #   アプリは、更新でもクライアント認証をし、新しい access_token で UserInfo を呼んで sub を照合する（失敗は NG の結果）
            if ($result -ne 'OK') { return "サインインできない : $text" }
            if ($res.Body -notmatch 'id="refresh-token" data-has="true"') { return "$($idpInfo.Name) が refresh_token を返さない（scope に offline_access）" }
            $old = [regex]::Match($res.Body, 'id="access-token-hash">([^<]*)<').Groups[1].Value
            $r2 = Send-Http $client 'POST' "$appBase/Oidc/Refresh" @{ __RequestVerificationToken = (Get-Field $res.Body '__RequestVerificationToken') }
            if ($r2.Status -ne 200) { return "更新が $($r2.Status)" }
            $m2 = [regex]::Match($r2.Body, 'id="result" data-result="(OK|NG)">([^<]*)<')
            if (-not $m2.Success) { return '更新の後が結果の画面ではない' }
            if ($m2.Groups[1].Value -ne 'OK') { return "更新できない : $([System.Net.WebUtility]::HtmlDecode($m2.Groups[2].Value))" }
            if ($r2.Body -notmatch 'id="refreshed"') { return '更新した印（refreshed）が無い' }
            $new = [regex]::Match($r2.Body, 'id="access-token-hash">([^<]*)<').Groups[1].Value
            if (-not $new -or $new -eq $old) { return '更新しても access_token（の指紋）が入れ替わらない' }
            $how = if ($c.Flow -eq 'pkjwt') { 'private_key_jwt' } else { 'client_secret_post' }
            $script:caseDetail = "refresh_token で更新した（$how で認証）。access_token が入れ替わり、UserInfo の sub が同じ"
            return ''
        }

        if ($c.Tamper -eq 'Revoke')
        {
            # ---- 取り消し（#847）：結果の画面の「取り消し」（POST /Oidc/Revoke）→ 結果の画面（印 revoked）→「更新」（POST /Oidc/Refresh）が断られる
            #   アプリは、取り消しでもクライアント認証をし、取り消した refresh_token をセッションにわざと残す（OidcController.Revoke の remarks）
            if ($result -ne 'OK') { return "サインインできない : $text" }
            if ($res.Body -notmatch 'id="refresh-token" data-has="true"') { return "$($idpInfo.Name) が refresh_token を返さない（scope に offline_access）" }
            $r2 = Send-Http $client 'POST' "$appBase/Oidc/Revoke" @{ __RequestVerificationToken = (Get-Field $res.Body '__RequestVerificationToken') }
            if ($r2.Status -ne 200) { return "取り消しが $($r2.Status)" }
            $m2 = [regex]::Match($r2.Body, 'id="result" data-result="(OK|NG)">([^<]*)<')
            if (-not $m2.Success) { return '取り消しの後が結果の画面ではない' }
            if ($m2.Groups[1].Value -ne 'OK') { return "取り消せない : $([System.Net.WebUtility]::HtmlDecode($m2.Groups[2].Value))" }
            if ($r2.Body -notmatch 'id="revoked"') { return '取り消した印（revoked）が無い' }
            $r3 = Send-Http $client 'POST' "$appBase/Oidc/Refresh" @{ __RequestVerificationToken = (Get-Field $r2.Body '__RequestVerificationToken') }
            if ($r3.Status -ne 200) { return "取り消した後の更新が $($r3.Status)" }
            $m3 = [regex]::Match($r3.Body, 'id="result" data-result="(OK|NG)">([^<]*)<')
            if (-not $m3.Success) { return '取り消した後の更新が、結果の画面ではない' }
            $why = [System.Net.WebUtility]::HtmlDecode($m3.Groups[2].Value)
            if ($m3.Groups[1].Value -eq 'OK') { return '取り消したのに、更新できた（取り消しが効いていない）' }
            if (-not $why.Contains('更新が断られました : invalid_grant')) { return "取り消した後の更新が、別の理由で NG（$why）" }
            $how = if ($c.Flow -eq 'pkjwt') { 'private_key_jwt' } else { 'client_secret_post' }
            $script:caseDetail = "refresh_token を取り消した（$how で認証）。その後の更新を IdP が invalid_grant で断った"
            return ''
        }

        if ($c.Tamper -in 'Logout', 'LogoutState')
        {
            # ---- ログアウト（#849）：結果の画面の「ログアウト」（POST /Oidc/Logout）→ IdP の end_session → アプリ（/Oidc/SignedOut）
            #   アプリは、リダイレクトの前にセッション（refresh_token・id_token）を消し、戻りの state を確かめる（OidcController.Logout の remarks）
            if ($result -ne 'OK') { return "サインインできない : $text" }
            if ($res.Body -notmatch 'id="logout"') { return 'ログアウトのボタンが無い' }
            $token = Get-Field $res.Body '__RequestVerificationToken'
            $r = Send-Http $client 'POST' "$appBase/Oidc/Logout" @{ __RequestVerificationToken = $token }
            if ($r.Status -lt 300 -or $r.Status -ge 400 -or -not $r.Location.StartsWith($stubBase))
            {
                return "Logout の後が $($r.Status)（IdP の end_session へのリダイレクトではない : $(($r.Location -split '\?')[0])）"
            }
            if (-not (Get-QueryValue $r.Location 'id_token_hint') -or (Get-QueryValue $r.Location 'post_logout_redirect_uri') -ne $signedOut -or -not (Get-QueryValue $r.Location 'state'))
            {
                return 'end_session に id_token_hint・post_logout_redirect_uri・state が無い（か、戻り先が違う）'
            }
            $u = Invoke-UntilCallback $client $r $password $signedOut
            if ($u.Error) { return "ログアウト : $($u.Error)" }
            $back = $u.Callback
            if ((Get-QueryValue $back 'state') -ne (Get-QueryValue $r.Location 'state')) { return 'IdP が、ログアウトの戻りに、送った state をそのまま返さない' }
            if ($c.Tamper -eq 'LogoutState') { $back = Set-QueryValue $back 'state' (Edit-Base64Url (Get-QueryValue $back 'state')) }
            $r2 = Send-Http $client 'GET' $back $null
            $m2 = [regex]::Match($r2.Body, 'id="result" data-result="(OK|NG)">([^<]*)<')
            if (-not $m2.Success) { return "ログアウトの戻りが、結果の画面ではない（$($r2.Status)）" }
            $why = [System.Net.WebUtility]::HtmlDecode($m2.Groups[2].Value)
            if ($c.Tamper -eq 'LogoutState')
            {
                if ($m2.Groups[1].Value -eq 'OK') { return 'state を書き換えたのに、ログアウトの戻りが OK になった' }
                if (-not $why.Contains($c.Expect)) { return "NG だが、理由が違う（期待 : $($c.Expect)。実際 : $why）" }
                $script:caseDetail = 'ログアウトの戻りの state を書き換えると、アプリが断る'
                return ''
            }
            if ($m2.Groups[1].Value -ne 'OK') { return "ログアウトの戻りが NG : $why" }
            if ($r2.Body -notmatch 'id="signed-out"') { return 'ログアウトした印（signed-out）が無い' }
            # アプリのセッションが消えたこと（サインインのときの画面から「更新」を押しても、refresh_token が無い）
            $r3 = Send-Http $client 'POST' "$appBase/Oidc/Refresh" @{ __RequestVerificationToken = $token }
            $m3 = [regex]::Match($r3.Body, 'id="result" data-result="(OK|NG)">([^<]*)<')
            if (-not $m3.Success) { return "ログアウトの後の更新が、結果の画面ではない（$($r3.Status)）" }
            if ($m3.Groups[1].Value -eq 'OK') { return 'ログアウトの後も、更新できた（アプリのセッションが残っている）' }
            if (-not ([System.Net.WebUtility]::HtmlDecode($m3.Groups[2].Value)).Contains('refresh_token がありません（サインインしていないか')) { return "ログアウトの後の更新が、別の理由で NG（$([System.Net.WebUtility]::HtmlDecode($m3.Groups[2].Value))）" }
            $script:caseDetail = 'end_session（id_token_hint・post_logout_redirect_uri・state）から戻り、アプリのセッションが消えた'
            return ''
        }

        # **対照：NG になり、しかも狙った確認で落ちたこと**（別の理由で落ちたのなら、狙いは確かめられていない）
        if ($result -eq 'OK') { return "書き換えたのに OK になった（$($c.Tamper)）" }
        if ($text -notmatch $c.Expect) { return "NG だが、理由が違う（期待 : $($c.Expect)。実際 : $text）" }
        if ($c.Tamper -eq 'WrongSecret') { $script:caseDetail = "トークン要求が $($Matches[0]) で断られた" }
        return ''
    }
    finally
    {
        $client.Dispose()
    }
}

# ------------------------------------------------------------------
# アプリの起動と停止
# ------------------------------------------------------------------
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

if (Test-PortInUse $appPort) { $lack += "ポート $appPort が使用中です（Visual Studio などで SpRp_MVC を動かしていないか）" }

#   **テスト利用者のパスワードは、スタブの土台の appsettings.json の TestUserPWD**（MPAS の container\Stub\README.md 3 節）
#   **Keycloak は、realm の定義（container\KCK\realm\sprp-realm.json）の値**
$appSettings = $StubAppSettings
if ($Idp -eq 'KCK')
{
    $appSettings = $idpInfo.RealmFile
}
elseif ([string]::IsNullOrEmpty($appSettings))
{
    # **MPAS の場所は、引数 ＞ 環境変数 OT_MPAS_PATH ＞ RepoPaths.csv（無ければ _RepoPaths.csv）の既定**（#652）
    . (Join-Path $progRoot '..\files\tools\PowerShell\RepoPaths\RepoPath.ps1')
    $MpasRoot = Resolve-RepoPath -Variable OT_MPAS_PATH -Argument $MpasRoot -ArgumentName '-MpasRoot'
    $appSettings = $(if ($MpasRoot) { Join-Path $MpasRoot 'root\programs\MultiPurposeAuthSiteCore\MultiPurposeAuthSiteCore\appsettings.json' } else { '' })
}
$password = $null
if ($Idp -eq 'KCK')
{
    $password = Get-KckPassword $idpInfo 'tanaka'
}
elseif ($appSettings -and (Test-Path $appSettings))
{
    $m = [regex]::Match([IO.File]::ReadAllText($appSettings), '"TestUserPWD"\s*:\s*"([^"]*)"')
    if ($m.Success) { $password = $m.Groups[1].Value }
}
if (-not $password) { $lack += "テスト利用者のパスワードを読めません（$appSettings。-Idp Stub なら TestUserPWD。-MpasRoot か -StubAppSettings で場所を指定する）" }

if ($cases.Count -eq 0) { $lack += 'ケースがありません（-Only を確かめる）' }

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
$log = Join-Path $OutputDir 'app_SpRp_MVC_Oidc.log'
$proc = $null

# **アプリを起こす**（$extra：ケースが替える設定。誤った秘密・鍵の対照。#845）。起きなければ $null
function Start-SpRpApp([hashtable]$extra)
{
    # **コンテンツ ルートを合わせるため、出力フォルダを作業ディレクトリにする**（appsettings.json の Kestrel の節で 44336 を待ち受ける）
    $dllFull = (Resolve-Path $appDll).Path

    # **IdP がスタブでなければ、issuer・Discovery を環境変数で差し替える**（MvcFapi1E2E.ps1 と同じ。起動したら、このプロセスからは消す）
    #   **Linux の上では、設定の C:/root/... も、このリポジトリの root/... に差し替える**（Idp.ps1 の Get-E2EPathConfig。#703）
    $envConfig = Get-E2EPathConfig (Join-Path (Split-Path $dllFull) 'appsettings.json') $here
    foreach ($k in $idpInfo.Config.Keys) { $envConfig[$k] = $idpInfo.Config[$k] }
    if ($extra) { foreach ($k in $extra.Keys) { $envConfig[$k] = Convert-E2EPath $extra[$k] $here } }
    foreach ($k in $envConfig.Keys) { [Environment]::SetEnvironmentVariable("appSettings__$k", $envConfig[$k]) }
    try
    {
        $hidden = Get-E2EHiddenWindow
        $proc = Start-Process 'dotnet' -ArgumentList "`"$dllFull`"" `
            -PassThru @hidden -WorkingDirectory (Split-Path $dllFull) `
            -RedirectStandardOutput $log -RedirectStandardError "$log.err"
    }
    finally
    {
        # **Remove-Item で消す。** [Environment]::SetEnvironmentVariable(<名前>, $null) は、PowerShell 7 では $null が空文字列になって
        #   空の値で残り、同じセッションで後から起動するアプリの設定を空で上書きする（5.1 では消える。#744）
        foreach ($k in $envConfig.Keys) { Remove-Item "Env:appSettings__$k" -ErrorAction SilentlyContinue }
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
        Write-Output "  NG  SpRp_MVC が起動しない（ログ : $log）"
        exit 1
    }
    $current = $null

    Write-Output ''
    Write-Output "=== SpRp_MVC（$appBase）の一般の OIDC ==="

    foreach ($c in $cases)
    {
        $script:caseDetail = ''
        try
        {
            # **設定を替えるケースは、アプリを起こし直す**（替えた設定は、そのケースの間だけ。#845）
            if ($c.AppConfig -ne $current)
            {
                Stop-SpRpApp $proc
                $proc = Start-SpRpApp $c.AppConfig
                $current = $c.AppConfig
                if (-not $proc) { throw "設定を替えた SpRp_MVC が起動しない（ログ : $log）" }
            }
            $ng = Invoke-Case $c $password
        }
        catch
        {
            $ng = $_.Exception.Message
        }

        $ok = [string]::IsNullOrEmpty($ng)
        $detail = if (-not $ok) { $ng }
            elseif ($script:caseDetail) { $script:caseDetail }
            elseif ($c.Tamper -eq 'None') { 'id_token を検証し、UserInfo を得た' }
            elseif ($c.Tamper -eq 'RequestUri') { 'request_uri を書き換えると、IdP が断る（code が届かない）' }
            else { "$($c.Tamper) を書き換えると NG（$($c.Expect)…）" }

        $results += [pscustomobject]@{ ケース = $c.Name; 種別 = $c.Kind; 結果 = $(if ($ok) { 'OK' } else { 'NG' }); 内容 = $detail }
        Write-Output ("  {0,-4}{1,-16}{2,-16}{3}" -f $(if ($ok) { 'OK' } else { 'NG' }), $c.Kind, $c.Name, $detail)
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

# **結果を JSON で残す**（IdP どうしを CompareIdpE2E.ps1 で比べる。#726）
Write-Output ''
Write-E2EResult $results 'MvcOidcE2E' $Idp $OutputDir $PSBoundParameters

$ngCount = @($results | Where-Object { $_.結果 -ne 'OK' }).Count
Write-Output ''
if ($ngCount -eq 0)
{
    Write-Output "  すべて OK（$($results.Count) 件）"
    exit 0
}
Write-Output "  NG $ngCount 件 / $($results.Count) 件（ログ : $OutputDir）"
exit 1
