<#
.SYNOPSIS
    WebApp のサンプル（C#・VB の MVC・WebForms）の外部ログイン（OIDC・SAML2）を、MPAS のスタブで通す E2E（#649）。

.DESCRIPTION
    ＜何を確かめるか＞
      **外部ログインのボタンを押してから、ログインして認証が要る画面に届くまで**を、ブラウザの代わりに HTTP で辿る。
        1. アプリのログイン画面で、外部ログインのボタンを押す（OIDC : external / btnButton2、SAML2 : saml2 / btnButton3）
        2. スタブへのリダイレクトを確かめる（OIDC : /authorize、SAML2 : /saml2request）
        3. スタブのログイン画面・同意画面を、テスト利用者で通す
        4. アプリの戻り先（OIDC : OAuth2AuthorizationCodeGrantClient、SAML2 : Saml2AssertionConsumerService）へ戻り、
           **認証が要る画面が 200 を返す**ことを確かめる（MVC : /Crud1/Index、WebForms : Aspx/start/menu.aspx）
           **SAML2 は、応答が HTTP-POST Binding（IdP が返す自動送信のフォーム）で返ること**も確かめ、そのフォームを ACS へ POST する
           （サンプルは要求で POST を求める。SAML Profiles §4.1.2 の手順 5 は、応答の HTTP-Redirect を禁じる。#737）
      **IdP が別のサイトにある形も作る**（#738）。
        - ボタンの応答で、途中の状態の Cookie（exlogin_state）が SameSite=None; Secure で出ることを確かめる
        - ボタンの後に、アプリのセッションの Cookie を捨てる（IdP が別のサイトなら、戻りでは SameSite=Strict・Lax の Cookie は送られない）。
          **途中の状態をセッションに置いていると、ここで戻りに失敗する**
        - SameSite そのものは確かめられない（HttpClient は SameSite を見ない）。ブラウザでの確かめは Samples4SpRp/README.md

      **疎通テスト（3_SmokeTest.ps1）はフォーム ログインしか見ない。** 外部ログインはここで見る。

    ＜前提（このスクリプトは起動しない）＞
      | 前提 | 確かめ方 |
      |---|---|
      | MPAS のスタブ | https://localhost:44310 の Discovery が 200（..\README.md の 2 節。StubCompose.ps1） |
      | ASP.NET 状態サービス | aspnet_state が動いている（WebForms のセッション） |
      | ビルド | 1_BuildAll.ps1（C#・VB の WebApp_sample、WebAppCore_sample） |
      | SAML2 | **MPAS の雛形のクライアントに redirect_uri_saml が要る**（無いと IdP は応答を返さない） |

    ＜アプリの待ち受け＞
      **戻り先は MPAS の雛形に登録された URL なので、その URL で動かす**（MVC 44334、WebForms 44333。どれも https）。
      net48 は IIS Express（生成した applicationhost.config）、net10.0 は Kestrel。**1 つずつ起動して止める。**
      **そのポートを他のプロセス（Visual Studio など）が使っていれば、その対象は NG にする**（止めはしない）。

    ＜IdP を Keycloak にする（-Idp KCK）＞
      **アプリの設定（issuer・Discovery と、口：認可・トークン・UserInfo・JWK）を差し替えて動かす**（値は Idp.ps1 の WebConfig。ソースは変えない）。
      | ホスト | 差し替え方 |
      |---|---|
      | IIS Express（net48） | サイトのフォルダ（obj を除く）を -OutputDir に写し、写しの app.config の値を書き換える |
      | Kestrel（net10.0） | 環境変数 appSettings__<キー>（Host.CreateDefaultBuilder が、appsettings.json より優先する） |
      **SAML2 は、SpRp_Saml2SpEntityId（自分（SP）の entityID）も差し替える**（対象ごと。要求の Issuer と同じ http:// ＋ client_id。#693）。
        - Keycloak も MPAS のスタブも、応答の Audience に SP の entityID を入れる（SAML 2.0 Profiles §4.1.4.2。スタブは MPAS#389 から）。
          **サンプルの既定値も同じ値**にしてあるので、スタブでは差し替えず、その値で通る（差し替えは -Idp KCK のときだけ）
        - 要求の Destination（SAML 2.0 Bindings §3.4.5.2）は、サンプルが常に入れる（Keycloak は、無いと missing_required_destination で断る）

    ＜鍵の入れ替え（-KeyRotation。#752）＞
      **MPAS が id_token の署名の鍵を入れ替えた後も、Open棟梁 の部品で id_token を検証する RP が受けるか**を確かめる。
      対象は MVC_Sample（net10.0）の OIDC だけ（長く動き、部品の RemoteJwkSetStore が jwks_uri の鍵をキャッシュする）。
        1. アプリを起動し、OIDC でログインする（入れ替えの前。RP が元の鍵の JWK Set を持つ）
        2. アプリは動かしたまま、スタブを新しい署名の鍵で起こし直す（StubKeyRotation.ps1）
        3. もう一度ログインする。**断られたら、前のログインの後の取得から 65 秒たつまで待って、もう 1 回だけ試す**
           （RemoteJwkSetStore は、同じ URL の取り直しを MinRefetchInterval（既定 1 分）に 1 回までに抑える。その振る舞いを記録する）
        4. 終わったら、スタブを元の鍵で起こし直す
      -Idp Stub だけ。結果の「内容」に、どちらで通ったかを書く。

    ＜書き換えた SAML の応答（-Tamper。#753）＞
      **IdP が正しく署名した応答を書き換えて ACS へ届け、別の利用者でサインインさせないか**を確かめる（SAML2 だけ）。
      IdP が返す自動送信のフォームを ACS へ POST する手前で、SAMLResponse を書き換える（スタブ・Keycloak は変えない）。
        1. 書き換えない応答でサインインし（基準）、画面の「You has signed-in as "…"」から利用者の名前を控える
        2. 型ごとに、書き換えた応答でサインインを試す（型は $tamperTypes。部品の単体テスト SAML2AttackTests・SAML2XmlParsingTests と同じ型）
           - 署名が合わなくなる型（Assertion の差し込み・署名を外す・XML 爆弾・XXE）と、DTD を足す型（署名は合うが、部品が DTD を含む応答を読まない。#770）は、サインインしない
           - 署名が通る型（署名の ds:Object への差し込み・コメントの挿入）は、基準と同じ利用者でサインインする
           - どの型も、ACS と戻った先が 500 番台でない。XXE は、スクリプトの中で待ち受け、接続が来ない（外へ取りに行かない）
      詳しくは ..\README.md の 4.8 節。

    ＜Assertion だけを署名した応答（-AssertionSigned。#769）＞
      **Response を署名せず、Assertion だけを署名した応答**（SAML 2.0 Profiles 4.1.4.5 が求める形）で、サインインできるかを確かめる（SAML2 だけ。-Idp KCK だけ）。
      realm の「Assertion だけを署名する」SAML のクライアント（http://SpRp_Saml2_AssertionSigned_MVC・…_WebForms）に、
      サンプルの OAuth2AndOidcClientID と SpRp_Saml2SpEntityId を差し替える（サンプルは、要求の Issuer に http:// ＋ OAuth2AndOidcClientID を入れる）。
      **IdP が返した応答が、本当に Assertion だけを署名した形か**（Response の直下に署名が無く、Assertion の直下に在る）も確かめる。そうでなければ NG
      （設定が効かずに Response を署名していたら、この E2E は何も確かめていない）。

    ＜ブラウザの代わり＞
      HttpClient（リダイレクトは自分で辿る。Cookie の入れ物は 1 つ）。
      **スタブとアプリは同じ localhost なので、Cookie はポートを問わず共有される**（ブラウザと同じ）。

.PARAMETER Lang
    CS / VB / Both（既定）

.PARAMETER Flow
    OIDC / SAML2 / Both（既定）

.PARAMETER Only
    対象名の部分一致で絞る（複数可）

.PARAMETER Idp
    Stub（MPAS のスタブ。既定）/ KCK（Keycloak。..\container\KCK）

.PARAMETER MpasRoot
    MultiPurposeAuthSite のリポジトリの場所。**省けば、環境変数 OT_MPAS_PATH ＞ RepoPaths.csv（無ければ _RepoPaths.csv）の既定**
    （root\files\tools\PowerShell\RepoPaths\RepoPath.ps1。#652）。どれを使ったかを表示する。-Idp KCK では使わない。

.PARAMETER StubAppSettings
    スタブの土台にした appsettings.json（テスト利用者のパスワード TestUserPWD を読む）。
    省けば MPAS の既定（MpasRoot\root\programs\MultiPurposeAuthSiteCore\MultiPurposeAuthSiteCore\appsettings.json）。-Idp KCK では使わない。

.PARAMETER OutputDir
    アプリのログと、生成した IIS Express の構成を置く場所（-Idp KCK では、net48 のサイトの写しも）

.PARAMETER Tamper
    書き換えた SAML の応答を ACS へ届ける（#753）。SAML2 だけを、対象ごとに基準 1 件 ＋ 書き換えの型 7 件で回す（説明の「書き換えた SAML の応答」）。-KeyRotation とは一緒に使えない

.PARAMETER AssertionSigned
    Assertion だけを署名した応答でサインインする（#769）。-Idp KCK だけ。SAML2 だけを、対象ごとに 1 件で回す（説明の「Assertion だけを署名した応答」）。
    -Tamper・-KeyRotation とは一緒に使えない

.PARAMETER KeyRotation
    鍵の入れ替え（#752）。MVC_Sample（net10.0）の OIDC を、スタブを新しい署名の鍵で起こし直す前と後で回す（説明の「鍵の入れ替え」）。-Idp Stub だけ

.EXAMPLE
    .\ExternalLoginE2E.ps1

.EXAMPLE
    .\ExternalLoginE2E.ps1 -Lang CS -Flow OIDC -Only "net10.0"

.EXAMPLE
    .\ExternalLoginE2E.ps1 -Idp KCK

.EXAMPLE
    .\ExternalLoginE2E.ps1 -KeyRotation

.EXAMPLE
    .\ExternalLoginE2E.ps1 -Tamper -Idp KCK

.EXAMPLE
    .\ExternalLoginE2E.ps1 -AssertionSigned -Idp KCK

.NOTES
    終了コード : 0 = すべて OK、1 = NG あり、2 = 前提が足りない

    作成者          ：玄人 幸道
    更新履歴        ：
     日時        更新者            内容
     ----------  ----------------  -------------------------------------------------
     2026/11/04  玄人 幸道         新規（#649）
     2026/11/07  玄人 幸道         MPAS の場所を、引数 ＞ 環境変数 OT_MPAS_PATH ＞ RepoPaths.csv（無ければ _RepoPaths.csv）の既定 で決める（#652）
     2026/11/13  玄人 幸道         RepoPath.ps1・SummaryTable.ps1 を root/files/tools/PowerShell の下（RepoPaths・Verify）から読む（#687）
     2026/11/13  玄人 幸道         -Idp KCK（Keycloak）を足した。IdP の違いは Idp.ps1 にまとめた（#692）
     2026/11/14  玄人 幸道         Keycloak でも SAML2 を回す。対象ごとの SP の entityID（SpRp_Saml2SpEntityId）を差し替える（#693）
     2026/11/18  玄人 幸道         Linux の上で net10.0 の対象を回せるようにした。前提から SQL Server を外した（辿る画面は DB を読まない。#703）
     2026/11/19  玄人 幸道         スタブの SAML2 の Audience が entityID になった（MPAS#389）ので、サンプルの既定値を entityID にし、スタブでは差し替えない旨を直した
     2026/11/19  玄人 幸道         MPAS のスタブの同意画面の送信を、フォームの action へ送るようにした（MPAS#359 で、送信の口が <認可の口>/consent に移った。#710）
     2026/11/29  玄人 幸道         結果を -OutputDir の e2e_ExternalLoginE2E.json にも書くようにした（CompareIdpE2E.ps1 で IdP どうしを比べる。#726）
     2026/12/02  玄人 幸道         SAML2 の応答を、IdP が返す自動送信のフォーム（HTTP-POST Binding）から ACS へ POST する。POST で返らなければ NG（SAML Profiles §4.1.2 の手順 5。#737）
     2026/12/02  玄人 幸道         途中の状態の Cookie（exlogin_state）の SameSite=None; Secure を確かめ、ボタンの後にアプリのセッションの Cookie を捨てる（IdP が別のサイトの形。#738）
     2026/12/03  玄人 幸道         設定の環境変数を Remove-Item で消す（PowerShell 7 では SetEnvironmentVariable(<名前>, $null) で空の値が残る。#744）
     2026/12/07  玄人 幸道         フォルダを Sample4SpRp から Samples4SpRp に改名したのに合わせた（#750）
     2026/12/10  玄人 幸道         鍵の入れ替え（-KeyRotation。MVC_Sample net10.0 の OIDC）を足した（#752）
     2026/12/10  玄人 幸道         書き換えた SAML の応答を ACS へ届ける -Tamper を足した（署名の付け替え・コメントの挿入・DTD・XML 爆弾・XXE。#753）
     2026/12/10  玄人 幸道         Assertion だけを署名した応答でサインインする -AssertionSigned を足した（Keycloak の別のクライアント。#769）
     2026/12/11  玄人 幸道         -Tamper の DTD の追加を、サインインしない型にした（部品が DTD を含む応答を読まなくなった。#770）
#>
[CmdletBinding()]
param(
    [ValidateSet('CS', 'VB', 'Both')]
    [string] $Lang = 'Both',

    [ValidateSet('OIDC', 'SAML2', 'Both')]
    [string] $Flow = 'Both',

    [string[]] $Only,

    [ValidateSet('Stub', 'KCK')]
    [string] $Idp = 'Stub',

    [string] $MpasRoot = '',

    [string] $StubAppSettings = '',

    # Linux には TEMP が無い（#703）
    [string] $OutputDir = (Join-Path $(if ($env:TEMP) { $env:TEMP } else { [IO.Path]::GetTempPath() }) 'OpenTouryoE2E'),

    [switch] $KeyRotation,

    [switch] $Tamper,

    [switch] $AssertionSigned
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
. (Join-Path $here 'StubKeyRotation.ps1')
$idpInfo = Get-E2EIdp $Idp $here
$stubBase = $idpInfo.Base   # IdP の画面の URL の頭（KCK でも、この名前のまま使う）
$testUser = $idpInfo.User

# ------------------------------------------------------------------
# 対象
# ------------------------------------------------------------------
$mvcCs   = Join-Path $progRoot 'CS\Samples\WebApp_sample\MVC_Sample\MVC_Sample'
$wfCs    = Join-Path $progRoot 'CS\Samples\WebApp_sample\WebForms_Sample\WebForms_Sample'
$mvcCore = Join-Path $progRoot 'CS\Samples4NetCore\Backend\MVC_Sample\MVC_Sample\bin\Debug\net10.0\MVC_Sample.dll'
$mvcVb   = Join-Path $progRoot 'VB\Samples\WebApp_sample\MVC_Sample\MVC_Sample'
$wfVb    = Join-Path $progRoot 'VB\Samples\WebApp_sample\WebForms_Sample\WebForms_Sample'

# SP の entityID（SAML2）は、要求の Issuer と同じ http:// ＋ client_id（MPAS の雛形・realm のクライアント。サンプルが Issuer に入れる値）
$spMvc = 'http://f53469c17c5a432f86ce563b7805ab89'
$spWf  = 'http://b6b393fe861b430eb4ee061006826b03'

# **-AssertionSigned で差し替える client_id**（realm の「Assertion だけを署名する」SAML のクライアント。entityID は http:// ＋ これ。#769）
$assertionSignedClient = @{ MVC = 'SpRp_Saml2_AssertionSigned_MVC'; WebForms = 'SpRp_Saml2_AssertionSigned_WebForms' }

$targets = @(
    @{ Name = 'MVC_Sample (net48)';          Lang = 'CS'; Kind = 'MVC';      Host = 'IISExpress'; Path = $mvcCs;   Port = 44334; SpEntityId = $spMvc }
    @{ Name = 'MVC_Sample (net10.0)';        Lang = 'CS'; Kind = 'MVC';      Host = 'Kestrel';    Path = $mvcCore; Port = 44334; SpEntityId = $spMvc }
    @{ Name = 'WebForms_Sample (net48)';     Lang = 'CS'; Kind = 'WebForms'; Host = 'IISExpress'; Path = $wfCs;    Port = 44333; SpEntityId = $spWf }
    @{ Name = 'MVC_Sample (VB net48)';       Lang = 'VB'; Kind = 'MVC';      Host = 'IISExpress'; Path = $mvcVb;   Port = 44334; SpEntityId = $spMvc }
    @{ Name = 'WebForms_Sample (VB net48)';  Lang = 'VB'; Kind = 'WebForms'; Host = 'IISExpress'; Path = $wfVb;    Port = 44333; SpEntityId = $spWf }
)

$targets = @($targets | Where-Object { $Lang -eq 'Both' -or $_.Lang -eq $Lang })
# **Linux の上では、net10.0（Kestrel）だけ**（IIS Express は Windows でしか動かない。#703）
if (Test-E2EOnLinux) { $targets = @($targets | Where-Object { $_.Host -eq 'Kestrel' }) }
if ($Only)
{
    $targets = @($targets | Where-Object { $t = $_; @($Only | Where-Object { $t.Name -like "*$_*" }).Count -gt 0 })
}

$flows = @(if ($Flow -eq 'Both') { 'OIDC', 'SAML2' } else { $Flow })

# **-KeyRotation は、MVC_Sample（net10.0）の OIDC だけ**（#752。クラスの説明の「鍵の入れ替え」）
if ($KeyRotation)
{
    $targets = @($targets | Where-Object { $_.Name -eq 'MVC_Sample (net10.0)' })
    $flows = @('OIDC')
}

# **-Tamper は、SAML2 だけ**（#753。クラスの説明の「書き換えた SAML の応答」）
if ($Tamper) { $flows = @('SAML2') }

# **-AssertionSigned も、SAML2 だけ**（#769。クラスの説明の「Assertion だけを署名した応答」）
if ($AssertionSigned) { $flows = @('SAML2') }

# アプリの設定の差し替え（IdP がスタブなら空）。**SP の entityID は対象ごと**なので、ここで足す（#693）
function Get-AppConfig($t)
{
    $config = @{}
    foreach ($k in $idpInfo.WebConfig.Keys) { $config[$k] = $idpInfo.WebConfig[$k] }
    if ($config.Count -gt 0) { $config['SpRp_Saml2SpEntityId'] = $t.SpEntityId }

    # **-AssertionSigned：Assertion だけを署名する SAML のクライアントに替える**（要求の Issuer・Audience の照合の entityID。#769）
    if ($AssertionSigned)
    {
        $cid = $assertionSignedClient[$t.Kind]
        $config['OAuth2AndOidcClientID'] = $cid
        $config['SpRp_Saml2SpEntityId'] = "http://$cid"
    }
    return $config
}

# ------------------------------------------------------------------
# HTTP（ブラウザの代わり）
# ------------------------------------------------------------------
# **リダイレクトは自分で辿る**（どこへ飛んだかを確かめるため）。**Cookie の入れ物は 1 つ**（ブラウザと同じ）。
function New-Browser
{
    $handler = New-Object System.Net.Http.HttpClientHandler
    $handler.AllowAutoRedirect = $false
    $handler.UseCookies = $true
    $handler.CookieContainer = New-Object System.Net.CookieContainer
    # **Cookie を捨てるために、入れ物を控える**（#738。Remove-AppCookie）
    $script:CookieJar = $handler.CookieContainer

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
        return [pscustomobject]@{ Status = -1; Url = $url; Location = ''; SetCookie = @(); Body = $_.Exception.GetBaseException().Message }
    }

    $location = ''
    if ($res.Headers.Location)
    {
        $location = (New-Object Uri((New-Object Uri($url)), $res.Headers.Location)).AbsoluteUri
    }

    # Set-Cookie の行（#738。属性を確かめる）
    $setCookie = @()
    $values = $null
    if ($res.Headers.TryGetValues('Set-Cookie', [ref]$values)) { $setCookie = @($values) }

    return [pscustomobject]@{
        Status    = [int]$res.StatusCode
        Url       = $url
        Location  = $location
        SetCookie = $setCookie
        Body      = $res.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    }
}

# **アプリの Cookie を捨てる**（#738）。IdP が別のサイトなら、戻りでは SameSite=Strict・Lax の Cookie が送られない。その形を作る。
#   **スタブ・Keycloak の Cookie は名前が違う**（MultiPurposeAuthSiteCoreSession・KEYCLOAK_* など）ので、捨てない。
function Remove-AppCookie([string]$base, [string]$name)
{
    foreach ($c in $script:CookieJar.GetCookies((New-Object Uri($base))))
    {
        if ($c.Name -eq $name) { $c.Expired = $true }
    }
}

# 3xx を辿る（GET で）
function Invoke-Follow($client, $res)
{
    for ($i = 0; $i -lt 15 -and $res.Status -ge 300 -and $res.Status -lt 400 -and $res.Location; $i++)
    {
        $res = Send-Http $client 'GET' $res.Location $null
    }
    return $res
}

# **SAML2 の HTTP-POST Binding の応答**（IdP が返す、自動で送信するフォーム）を読む（#737）。
#   **ブラウザなら onload で送られる**ので、フォームの action へ、hidden の値（SAMLResponse・RelayState）を POST する。
#   **MPAS は小文字、Keycloak は大文字**（<FORM METHOD="POST" ACTION=...>）でタグを書くので、大文字小文字を区別しない。
#   SAMLResponse を含むフォームでなければ $null。
function Get-SamlPostForm($res)
{
    if ($res.Body -notmatch '(?i)name="SAMLResponse"') { return $null }

    $m = [regex]::Match($res.Body, '(?is)<form[^>]*action="([^"]*)"[^>]*>(.*?)</form>')
    if (-not $m.Success) { return $null }

    $form = @{}
    foreach ($tag in [regex]::Matches($m.Groups[2].Value, '(?is)<input[^>]*>'))
    {
        $n = [regex]::Match($tag.Value, '(?i)name="([^"]*)"')
        $v = [regex]::Match($tag.Value, '(?i)value="([^"]*)"')
        if ($n.Success) { $form[$n.Groups[1].Value] = $(if ($v.Success) { [System.Net.WebUtility]::HtmlDecode($v.Groups[1].Value) } else { '' }) }
    }

    return @{
        Url  = (New-Object Uri((New-Object Uri($res.Url)), [System.Net.WebUtility]::HtmlDecode($m.Groups[1].Value))).AbsoluteUri
        Form = $form
    }
}

function Get-Field([string]$html, [string]$name)
{
    $m = [regex]::Match($html, 'name="' + [regex]::Escape($name) + '"[^>]*value="([^"]*)"')
    if (-not $m.Success)
    {
        # 属性の順が逆（value が先）の書き方
        $m = [regex]::Match($html, 'value="([^"]*)"[^>]*name="' + [regex]::Escape($name) + '"')
    }
    if ($m.Success) { return [System.Net.WebUtility]::HtmlDecode($m.Groups[1].Value) }
    return $null
}

# ------------------------------------------------------------------
# スタブ（IdP）の画面を通す
# ------------------------------------------------------------------
# **ログイン画面 → 同意画面**の順に出る（同意は、覚えていれば出ない）。出たものだけを通す。
# **SAML2 の応答が HTTP-POST Binding で返ったら、ACS へ POST し、$script:SamlPosted を立てる**（#737）。
function Invoke-IdpScreens($client, $res, [string]$password)
{
    for ($i = 0; $i -lt 6; $i++)
    {
        $res = Invoke-Follow $client $res

        if ($res.Status -ne 200 -or -not $res.Url.StartsWith($stubBase)) { return $res }

        $samlPost = Get-SamlPostForm $res
        if ($samlPost)
        {
            # **IdP の画面ではなく、応答を ACS へ送るフォーム**（ブラウザなら onload で送られる）
            $script:SamlPosted = $true
            # **どの要素を署名した応答か**を控える（書き換える前。-AssertionSigned が確かめる。#769）
            $script:SamlSignedShape = Get-SamlSignedShape $samlPost.Form['SAMLResponse']

            # **-Tamper：ACS へ送る前に、SAMLResponse を書き換える**（#753。攻撃する側が、IdP が署名した応答を持っている形）
            if ($script:TamperSaml)
            {
                $samlPost.Form['SAMLResponse'] = & $script:TamperSaml $samlPost.Form['SAMLResponse']
            }

            $res = Send-Http $client 'POST' $samlPost.Url $samlPost.Form
            $script:AcsStatus = $res.Status
            continue
        }

        if ($Idp -eq 'KCK')
        {
            # **Keycloak の画面**（ログイン・同意。Idp.ps1）。それ以外の画面（エラー画面など）で戻る
            $post = Get-KckFormPost $res $testUser $password 'accept'
            if (-not $post) { return $res }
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
            # スタブのログイン画面でも同意画面でもない（エラー画面など）
            return $res
        }
    }
    return $res
}

# ------------------------------------------------------------------
# アプリ側：外部ログインのボタンを押す
# ------------------------------------------------------------------
function Invoke-ExternalLoginButton($client, $t, [string]$base, [string]$flow)
{
    if ($t.Kind -eq 'MVC')
    {
        $r = Send-Http $client 'GET' "$base/Home/Login" $null
        if ($r.Status -ne 200) { return $r }

        $button = if ($flow -eq 'OIDC') { 'external' } else { 'saml2' }
        return Send-Http $client 'POST' "$base/Home/Login" @{
            UserName = ''; Password = ''; $button = 'x'
            __RequestVerificationToken = (Get-Field $r.Body '__RequestVerificationToken')
        }
    }
    else
    {
        $r = Send-Http $client 'GET' "$base/Aspx/start/login.aspx" $null
        if ($r.Status -ne 200) { return $r }

        # マスタ ページ配下のため、コントロール名に ctl00$ContentPlaceHolder_A$ が付く（st_Flow.ps1 と同じ）
        $button = if ($flow -eq 'OIDC') { 'btnButton2' } else { 'btnButton3' }
        $form = @{
            'ctl00$ContentPlaceHolder_A$txtUserID' = ''
            'ctl00$ContentPlaceHolder_A$txtPassword' = ''
        }
        $form['ctl00$ContentPlaceHolder_A$' + $button] = 'x'
        foreach ($n in @('__VIEWSTATE', '__VIEWSTATEGENERATOR', '__EVENTVALIDATION'))
        {
            $v = Get-Field $r.Body $n
            if ($null -ne $v) { $form[$n] = $v }
        }
        return Send-Http $client 'POST' "$base/Aspx/start/login.aspx" $form
    }
}

# ------------------------------------------------------------------
# 1 件を通す
# ------------------------------------------------------------------
function Invoke-Case($t, [string]$flow, [string]$password)
{
    $base = "https://localhost:$($t.Port)"
    $client = New-Browser

    try
    {
        # 0. **対照：ログインの前は、認証が要る画面に届かない**（届くなら、この E2E は何も確かめていない）
        $protected = if ($t.Kind -eq 'MVC') { "$base/Crud1/Index" } else { "$base/Aspx/start/menu.aspx" }
        $before = Send-Http $client 'GET' $protected $null
        if ($before.Status -eq 200)
        {
            return "ログインの前から $protected = 200（認証が効いていない）"
        }

        # 1. 外部ログインのボタン → スタブへリダイレクトするか
        $r = Invoke-ExternalLoginButton $client $t $base $flow
        $expected = if ($flow -eq 'OIDC') { $idpInfo.Authorize } else { $idpInfo.Saml2Path }

        if ($r.Status -lt 300 -or $r.Status -ge 400 -or -not $r.Location.StartsWith($expected))
        {
            return "ボタンの後が $($r.Status)（$expected へのリダイレクトではない。$(($r.Location -split '\?')[0])）"
        }

        # **途中の状態は、SameSite=None; Secure の Cookie に置く**（IdP が別のサイトでも、戻りで送られる。#738）
        $stateCookie = @($r.SetCookie | Where-Object { $_ -like 'exlogin_state=*' })
        if ($stateCookie.Count -ne 1 -or $stateCookie[0] -notmatch '(?i);\s*samesite=none' -or $stateCookie[0] -notmatch '(?i);\s*secure(;|$)')
        {
            return "途中の状態の Cookie（exlogin_state）が SameSite=None; Secure で出ていない（$(@($r.SetCookie | ForEach-Object { ($_ -split '=')[0] }) -join ', ')）"
        }

        # **IdP が別のサイトの形を作る：アプリのセッションの Cookie を捨てる**（戻りでは送られない。#738）
        Remove-AppCookie $base $(if ($t.Kind -eq 'MVC') { 'mvc_session' } else { 'ASP.NET_SessionId' })

        # 2. スタブの画面を通し、アプリへ戻る
        $script:SamlPosted = $false
        $script:SamlSignedShape = ''
        $script:AcsStatus = 0
        $r = Invoke-IdpScreens $client $r $password
        if ($r.Url.StartsWith($stubBase))
        {
            $hint = if ($flow -eq 'SAML2') { '。MPAS の雛形の redirect_uri_saml は在るか' } else { '' }
            # クエリ（SAMLRequest など）は長いので、パスまでを出す
            return "$($idpInfo.Name) から戻らない（$($r.Status) $(($r.Url -split '\?')[0])$hint）"
        }

        # **SAML2 の応答は、HTTP-POST Binding で返る**（サンプルは要求で POST を求める。SAML Profiles §4.1.2 の手順 5 は、応答の HTTP-Redirect を禁じる。#737）
        if ($flow -eq 'SAML2' -and -not $script:SamlPosted)
        {
            return "SAML2 の応答が HTTP-POST Binding で返らない（戻った先 $($r.Status) $(($r.Url -split '\?')[0])）"
        }

        # **-AssertionSigned：IdP の応答が、本当に Assertion だけを署名した形か**（でなければ、この E2E は何も確かめていない。#769）
        if ($AssertionSigned -and $script:SamlSignedShape -ne 'Assertion')
        {
            return "IdP の応答が、Assertion だけを署名した形ではない（署名した要素 : $($script:SamlSignedShape)。realm のクライアントの saml.server.signature・saml.assertion.signature を確かめる）"
        }

        # 3. 認証が要る画面に届くか（未認証ならログイン画面へ 302 される）
        $p = Send-Http $client 'GET' $protected $null

        # **-Tamper の改ざんした応答は、ここでは判定しない**（結果を控え、Invoke-TamperCases が型ごとの期待と比べる。#753）
        $script:CaseOutcome = [pscustomobject]@{
            AcsStatus   = $script:AcsStatus
            ReturnStatus = $r.Status
            SignedIn    = ($p.Status -eq 200)
            UserName    = $(if ($p.Status -eq 200) { Get-SignedInUser $p.Body } else { $null })
        }
        if ($script:TamperSaml) { return '' }

        if ($p.Status -ne 200)
        {
            return "ログインできていない（戻った先 $($r.Status) $(($r.Url -split '\?')[0]) → $protected = $($p.Status) $(($p.Location -split '\?')[0])）"
        }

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

function Start-App($t)
{
    $safe = ($t.Name -replace '[^A-Za-z0-9.]', '_')
    $log = Join-Path $OutputDir "app_$safe.log"

    # 差し替える設定（IdP がスタブなら空。Get-AppConfig）
    $appSettings = Get-AppConfig $t

    if ($t.Host -eq 'Kestrel')
    {
        if (-not (Test-Path $t.Path)) { throw "ビルドされていません : $($t.Path)" }

        # **IdP がスタブでなければ、設定を環境変数で差し替える**（appSettings__<キー>。起動したら、このプロセスからは消す）
        #   **Linux の上では、設定の C:/root/... も、このリポジトリの root/... に差し替える**（Idp.ps1 の Get-E2EPathConfig。#703）
        $pathConfig = Get-E2EPathConfig (Join-Path (Split-Path $t.Path) 'appsettings.json') $here
        foreach ($k in $pathConfig.Keys) { if (-not $appSettings.ContainsKey($k)) { $appSettings[$k] = $pathConfig[$k] } }
        foreach ($k in $appSettings.Keys) { [Environment]::SetEnvironmentVariable("appSettings__$k", $appSettings[$k]) }
        try
        {
            # コンテンツ ルートを合わせるため、出力フォルダを作業ディレクトリにする（st_Server.ps1 と同じ）
            $hidden = Get-E2EHiddenWindow
            return Start-Process 'dotnet' -ArgumentList "`"$($t.Path)`"", '--urls', "https://localhost:$($t.Port)" `
                -PassThru @hidden -WorkingDirectory (Split-Path $t.Path) `
                -RedirectStandardOutput $log -RedirectStandardError "$log.err"
        }
        finally
        {
            # **Remove-Item で消す。** [Environment]::SetEnvironmentVariable(<名前>, $null) は、PowerShell 7 では $null が空文字列になって
            #   空の値で残り、同じセッションで後から起動するアプリの設定を空で上書きする（5.1 では消える。#744）
            foreach ($k in $appSettings.Keys) { Remove-Item "Env:appSettings__$k" -ErrorAction SilentlyContinue }
        }
    }

    $iis = Join-Path $env:ProgramFiles 'IIS Express\iisexpress.exe'
    $template = Join-Path $env:ProgramFiles 'IIS Express\config\templates\PersonalWebServer\applicationhost.config'
    if (-not (Test-Path $iis) -or -not (Test-Path $template)) { throw 'IIS Express が見つかりません。' }
    if (-not (Test-Path (Join-Path $t.Path 'bin'))) { throw "ビルドされていません : $($t.Path)" }

    # **IdP がスタブでなければ、サイトを写し、写しの app.config の値を書き換える**（ソースのフォルダは変えない）
    $physical = $t.Path
    if ($appSettings.Count -gt 0)
    {
        $physical = Join-Path $OutputDir "site_$safe"
        Remove-Item -Recurse -Force $physical -ErrorAction SilentlyContinue
        & robocopy $t.Path $physical /E /XD obj /NFL /NDL /NJH /NJS /NP | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "サイトを写せません（robocopy の終了コード $LASTEXITCODE）: $($t.Path)" }

        $appConfig = Join-Path $physical 'app.config'
        $text = [IO.File]::ReadAllText($appConfig)
        foreach ($k in $appSettings.Keys)
        {
            $v = [string]$appSettings[$k]
            $pattern = '(key="' + [regex]::Escape($k) + '"\s+value=")[^"]*(")'
            if (-not [regex]::IsMatch($text, $pattern)) { throw "設定に $k がありません : $appConfig" }
            $text = [regex]::Replace($text, $pattern, { param($m) $m.Groups[1].Value + $v + $m.Groups[2].Value })
        }
        [IO.File]::WriteAllText($appConfig, $text, (New-Object Text.UTF8Encoding $true))
    }

    # **https で待ち受けるには構成ファイルが要る**（/path:・/port: は http だけ）。
    #   雛形の既定のサイトを、この対象のサイトに差し替える。証明書は IIS Express の開発用（44300〜44399 に登録済み）。
    $site = '<site name="E2E" id="1" serverAutoStart="true">' +
        '<application path="/" applicationPool="Clr4IntegratedAppPool">' +
        '<virtualDirectory path="/" physicalPath="' + $physical + '" /></application>' +
        '<bindings><binding protocol="https" bindingInformation="*:' + $t.Port + ':localhost" /></bindings></site>'
    $xml = [IO.File]::ReadAllText($template)
    $xml = [regex]::Replace($xml, '<site name="WebSite1"[\s\S]*?</site>', $site.Replace('$', '$$'))
    $config = Join-Path $OutputDir "applicationhost_$safe.config"
    [IO.File]::WriteAllText($config, $xml, (New-Object Text.UTF8Encoding $false))

    return Start-Process $iis -ArgumentList "/config:`"$config`"", '/site:E2E', '/systray:false' `
        -PassThru -WindowStyle Hidden -RedirectStandardOutput $log -RedirectStandardError "$log.err"
}

function Wait-App($t)
{
    # **TCP で繋がるか**を待ち、**最初の要求（コンパイル）**が返るまで待つ
    for ($i = 0; $i -lt 60 -and -not (Test-PortInUse $t.Port); $i++) { Start-Sleep -Milliseconds 500 }
    if (-not (Test-PortInUse $t.Port)) { return $false }

    $path = if ($t.Kind -eq 'MVC') { '/Home/Login' } else { '/Aspx/start/login.aspx' }
    $client = New-Browser
    try
    {
        for ($i = 0; $i -lt 10; $i++)
        {
            $r = Send-Http $client 'GET' "https://localhost:$($t.Port)$path" $null
            if ($r.Status -eq 200) { return $true }
            Start-Sleep -Seconds 2
        }
    }
    finally { $client.Dispose() }
    return $false
}

function Stop-App($proc)
{
    if ($proc -and -not $proc.HasExited)
    {
        $proc.Kill()
        $proc.WaitForExit(10000) | Out-Null
    }
}

# ------------------------------------------------------------------
# 鍵の入れ替え（-KeyRotation。#752）
# ------------------------------------------------------------------
# 入れ替えの前に 1 回ログインし、スタブを新しい鍵で起こし直して、もう一度ログインする（アプリは動かしたまま）。
#   **入れ替えの後の 1 回目で通らなければ、前のログインから 65 秒たつまで待って、もう 1 回だけ試す**
#   （RemoteJwkSetStore の取り直しの下限 MinRefetchInterval（既定 1 分）を越える）。どちらで通ったかを、結果に書く
function Invoke-KeyRotationCase($t, [string]$password)
{
    $add = {
        param($name, $ok, $detail)
        $script:krRows += [pscustomobject]@{ 対象 = $t.Name; フロー = $name; 結果 = $(if ($ok) { 'OK' } else { 'NG' }); 内容 = $detail }
        Write-Output ("  {0,-4}{1,-24}{2}" -f $(if ($ok) { 'OK' } else { 'NG' }), $name, $detail) | Out-Host
    }
    $script:krRows = @()

    $ng = Invoke-Case $t 'OIDC' $password
    $firstAt = Get-Date
    if ($ng) { & $add 'OIDC / 入れ替えの前' $false $ng; return $script:krRows }
    & $add 'OIDC / 入れ替えの前' $true 'ログイン後、認証が要る画面 = 200'

    $rotated = Join-Path $OutputDir 'rotated-resource'
    try
    {
        $newKids = @(New-RotatedResource $resourceSource $rotated)
        if (-not (Restart-Stub $here $idpInfo.Discovery $rotated (Join-Path $OutputDir 'stub_KeyRotation_rotated')))
        {
            & $add 'OIDC / 入れ替えの後' $false "スタブが新しい鍵で起動しない（ログ : $OutputDir\stub_KeyRotation_rotated.*）"
            return $script:krRows
        }
        $elapsed1 = [int]((Get-Date) - $firstAt).TotalSeconds
        $ng1 = Invoke-Case $t 'OIDC' $password
        if (-not $ng1)
        {
            & $add 'OIDC / 入れ替えの後' $true "1 回目で通った（前のログインから $elapsed1 秒。新しい JWK Set の kid : $($newKids -join '・')）"
        }
        else
        {
            $wait = 65 - [int]((Get-Date) - $firstAt).TotalSeconds
            if ($wait -gt 0) { Start-Sleep -Seconds $wait }
            $elapsed2 = [int]((Get-Date) - $firstAt).TotalSeconds
            $ng2 = Invoke-Case $t 'OIDC' $password
            if ($ng2) { & $add 'OIDC / 入れ替えの後' $false "2 回とも通らない（1 回目（$elapsed1 秒）: $ng1。2 回目（$elapsed2 秒）: $ng2）" }
            else { & $add 'OIDC / 入れ替えの後' $true "1 回目（前のログインから $elapsed1 秒）は断り、2 回目（$elapsed2 秒）で通った（1 回目 : $ng1）" }
        }
    }
    finally
    {
        # **元の鍵で起こし直す**（後の E2E が、元の鍵の前提で動くため）
        if (-not (Restart-Stub $here $idpInfo.Discovery '' (Join-Path $OutputDir 'stub_KeyRotation_restored')))
        {
            & $add 'スタブを元の鍵に戻す' $false "スタブが起動しない（ログ : $OutputDir\stub_KeyRotation_restored.*）"
        }
    }
    return $script:krRows
}

# ------------------------------------------------------------------
# 書き換えた SAML の応答を届ける（-Tamper。#753）
# ------------------------------------------------------------------
# 画面の「You has signed-in as "<名前>".」から、サインインした利用者の名前を読む（MVC・WebForms の共通の表示）
function Get-SignedInUser([string]$html)
{
    $m = [regex]::Match($html, 'signed-in as "([^"]*)"')
    if ($m.Success) { return [System.Net.WebUtility]::HtmlDecode($m.Groups[1].Value) }
    return $null
}

# 結果の表に出す利用者の名前（MPAS の persistent の NameID は長いので、先頭 16 文字にする）
function Format-UserName([string]$name)
{
    if ($name.Length -le 16) { return $name }
    return $name.Substring(0, 16) + '…'
}

$samlNs = @{
    samlp = 'urn:oasis:names:tc:SAML:2.0:protocol'
    saml  = 'urn:oasis:names:tc:SAML:2.0:assertion'
    ds    = 'http://www.w3.org/2000/09/xmldsig#'
}

# **空白を保って読み、書き戻す**（署名の対象の空白を変えない。署名を通したまま書き換える型があるため）
function Read-SamlResponse([string]$b64)
{
    $doc = New-Object System.Xml.XmlDocument
    $doc.PreserveWhitespace = $true
    $doc.XmlResolver = $null
    $doc.LoadXml([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($b64)))

    $ns = New-Object System.Xml.XmlNamespaceManager($doc.NameTable)
    foreach ($k in $samlNs.Keys) { $ns.AddNamespace($k, $samlNs[$k]) }
    return @{ Doc = $doc; Ns = $ns }
}

# **応答のどの要素に署名が在るか**（Response・Assertion の直下の ds:Signature。'Response'・'Assertion'・'Both'・'None'。#769）
function Get-SamlSignedShape([string]$b64)
{
    try
    {
        $s = Read-SamlResponse $b64
        $onResponse = $null -ne $s.Doc.SelectSingleNode('/samlp:Response/ds:Signature', $s.Ns)
        $onAssertion = $null -ne $s.Doc.SelectSingleNode('/samlp:Response/saml:Assertion/ds:Signature', $s.Ns)
        if ($onResponse -and $onAssertion) { return 'Both' }
        if ($onResponse) { return 'Response' }
        if ($onAssertion) { return 'Assertion' }
        return 'None'
    }
    catch { return "読めない（$($_.Exception.Message)）" }
}

function Write-SamlResponse([string]$xml)
{
    return [Convert]::ToBase64String((New-Object Text.UTF8Encoding $false).GetBytes($xml))
}

# 署名していない別の Assertion（利用者 evil-753）を、署名した Assertion から作る（署名を外し、ID を替える）
function New-EvilAssertion($s)
{
    $evil = $s.Doc.SelectSingleNode('/samlp:Response/saml:Assertion', $s.Ns).CloneNode($true)
    foreach ($sig in @($evil.SelectNodes('ds:Signature', $s.Ns))) { [void]$evil.RemoveChild($sig) }
    $evil.SetAttribute('ID', '_evil' + [Guid]::NewGuid().ToString('N'))
    foreach ($n in @($evil.SelectNodes('saml:Subject/saml:NameID | saml:AttributeStatement/saml:Attribute/saml:AttributeValue', $s.Ns)))
    {
        $n.InnerText = 'evil-753@example.com'
    }
    return $evil
}

# DOCTYPE を、文書の先頭の要素の前に入れる（XML 宣言があればその後ろ）
function Add-SamlDoctype([string]$xml, [string]$internalSubset)
{
    $root = [regex]::Match($xml, '<([A-Za-z_][\w.:-]*)').Groups[1].Value
    $doctype = "<!DOCTYPE $root [$internalSubset]>"
    $m = [regex]::Match($xml, '^\s*<\?xml[^>]*\?>')
    if ($m.Success) { return $xml.Substring(0, $m.Length) + $doctype + $xml.Substring($m.Length) }
    return $doctype + $xml
}

# NameID の値を、実体の参照に置き換えた XML（署名は合わなくなる。XML を読むところまで届けばよい）
function Set-NameIdText([string]$b64, [string]$entityRef)
{
    $s = Read-SamlResponse $b64
    $nameId = $s.Doc.SelectSingleNode('/samlp:Response/saml:Assertion/saml:Subject/saml:NameID', $s.Ns)
    $nameId.InnerText = '{ENTITY}'
    return $s.Doc.OuterXml.Replace('{ENTITY}', $entityRef)
}

# **書き換えの型**（SAML2AttackTests・SAML2XmlParsingTests と同じ型。#753）
#   Expect：Reject = サインインさせない / SameUser = 署名は通るので、正しい応答と同じ利用者でサインインする
$tamperTypes = @(
    @{ Name = '署名の付け替え：署名した Assertion の前に、別の Assertion'; Expect = 'Reject'; Fn = {
        param($b64)
        $s = Read-SamlResponse $b64
        $signed = $s.Doc.SelectSingleNode('/samlp:Response/saml:Assertion', $s.Ns)
        [void]$signed.ParentNode.InsertBefore((New-EvilAssertion $s), $signed)
        Write-SamlResponse $s.Doc.OuterXml } }
    @{ Name = '署名の付け替え：Response の署名を外し、Assertion を差し替える'; Expect = 'Reject'; Fn = {
        param($b64)
        $s = Read-SamlResponse $b64
        $sig = $s.Doc.SelectSingleNode('/samlp:Response/ds:Signature', $s.Ns)
        if ($sig) { [void]$sig.ParentNode.RemoveChild($sig) }
        $signed = $s.Doc.SelectSingleNode('/samlp:Response/saml:Assertion', $s.Ns)
        [void]$signed.ParentNode.ReplaceChild((New-EvilAssertion $s), $signed)
        Write-SamlResponse $s.Doc.OuterXml } }
    @{ Name = '署名の付け替え：Response の署名の ds:Object に、別の Assertion'; Expect = 'SameUser'; Fn = {
        param($b64)
        $s = Read-SamlResponse $b64
        $sig = $s.Doc.SelectSingleNode('/samlp:Response/ds:Signature', $s.Ns)
        $obj = $s.Doc.CreateElement($sig.Prefix, 'Object', $samlNs.ds)
        [void]$obj.AppendChild((New-EvilAssertion $s))
        [void]$sig.AppendChild($obj)
        Write-SamlResponse $s.Doc.OuterXml } }
    @{ Name = 'コメントの挿入：NameID・属性の値の途中'; Expect = 'SameUser'; Fn = {
        param($b64)
        $s = Read-SamlResponse $b64
        foreach ($n in @($s.Doc.SelectNodes('/samlp:Response/saml:Assertion/saml:Subject/saml:NameID | /samlp:Response/saml:Assertion/saml:AttributeStatement/saml:Attribute/saml:AttributeValue', $s.Ns)))
        {
            $text = $n.FirstChild
            if ($text -is [System.Xml.XmlText] -and $text.Value.Length -ge 2)
            {
                $rest = $text.SplitText([int]($text.Value.Length / 2))
                [void]$n.InsertBefore($s.Doc.CreateComment(''), $rest)
            }
        }
        Write-SamlResponse $s.Doc.OuterXml } }
    @{ Name = 'DTD の追加：使わない内部の実体（#770）'; Expect = 'Reject'; Fn = {
        param($b64)
        $xml = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($b64))
        Write-SamlResponse (Add-SamlDoctype $xml '<!ENTITY unused "x">') } }
    @{ Name = 'XML 爆弾：Billion Laughs（10 倍を 9 段）'; Expect = 'Reject'; Fn = {
        param($b64)
        $subset = '<!ENTITY lol0 "lollollollol">'
        for ($i = 1; $i -le 9; $i++) { $subset += "<!ENTITY lol$i `"" + ("&lol$($i - 1);" * 10) + '">' }
        Write-SamlResponse (Add-SamlDoctype (Set-NameIdText $b64 '&lol9;') $subset) } }
    @{ Name = 'XXE：外部の一般実体（URL）'; Expect = 'Reject'; Xxe = $true; Fn = {
        param($b64)
        Write-SamlResponse (Add-SamlDoctype (Set-NameIdText $b64 '&xxe;') "<!ENTITY xxe SYSTEM `"$($script:XxeUrl)`">") } }
)

# 1 つの対象で、正しい応答（基準）と、書き換えの型を回す
#   **判定**：Reject は、認証が要る画面に届かない。SameUser は、届き、基準と同じ利用者の名前である。
#   どちらも、ACS と戻った先が 500 でないこと。XXE は、テストの中のリスナに接続が来ないこと（外へ取りに行かない）
function Invoke-TamperCases($t, [string]$password)
{
    $add = {
        param($name, $ok, $detail)
        $script:tamperRows += [pscustomobject]@{ 対象 = $t.Name; フロー = $name; 結果 = $(if ($ok) { 'OK' } else { 'NG' }); 内容 = $detail }
        Write-Output ("  {0,-4}{1}  {2}" -f $(if ($ok) { 'OK' } else { 'NG' }), $name, $detail) | Out-Host
    }
    $script:tamperRows = @()

    # 基準（書き換えない）
    $script:TamperSaml = $null
    $ng = Invoke-Case $t 'SAML2' $password
    $baseUser = $script:CaseOutcome.UserName
    if ($ng) { & $add 'SAML2 / 基準（書き換えない）' $false $ng; return $script:tamperRows }
    if (-not $baseUser) { & $add 'SAML2 / 基準（書き換えない）' $false 'サインインした利用者の名前を画面から読めない（You has signed-in as）'; return $script:tamperRows }
    & $add 'SAML2 / 基準（書き換えない）' $true "サインインした利用者 : $(Format-UserName $baseUser)"

    foreach ($type in $tamperTypes)
    {
        $listener = $null
        if ($type.Xxe)
        {
            # **接続を受け付けずに待つ**（来れば Pending が立つ。受け付けないので、取りに来た側は応答を待つ）
            $listener = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
            $listener.Start()
            $script:XxeUrl = "http://127.0.0.1:$($listener.LocalEndpoint.Port)/xxe"
        }

        try
        {
            $script:TamperSaml = $type.Fn
            $ng = Invoke-Case $t 'SAML2' $password
            $o = $script:CaseOutcome
            $name = "SAML2 / $($type.Name)"

            if ($ng) { & $add $name $false $ng; continue }

            $problems = @()
            if ($o.AcsStatus -ge 500 -or $o.ReturnStatus -ge 500) { $problems += "500 番台（ACS $($o.AcsStatus)・戻った先 $($o.ReturnStatus)）" }
            if ($listener -and $listener.Pending()) { $problems += '外へ取りに行った（テストの中のリスナに接続が来た）' }

            if ($type.Expect -eq 'Reject')
            {
                if ($o.SignedIn) { $problems += "サインインした（利用者 : $($o.UserName)）" }
                $detail = "サインインしない（ACS $($o.AcsStatus)・戻った先 $($o.ReturnStatus)）"
            }
            else
            {
                if (-not $o.SignedIn) { $problems += "サインインしない（ACS $($o.AcsStatus)・戻った先 $($o.ReturnStatus)。部品の単体テストでは通る型）" }
                elseif ($o.UserName -ne $baseUser) { $problems += "別の利用者でサインインした（$($o.UserName)。基準は $baseUser）" }
                $detail = "署名は通り、基準と同じ利用者でサインインした（$(Format-UserName $o.UserName)）"
            }

            if ($problems.Count -gt 0) { & $add $name $false ($problems -join '。') }
            else { & $add $name $true $detail }
        }
        finally
        {
            $script:TamperSaml = $null
            if ($listener) { $listener.Stop() }
        }
    }

    return $script:tamperRows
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

#   **SQL Server は要らない**（#703）。辿る画面（ログイン・戻り先・/Crud1/Index の GET・menu.aspx）は DB を読まない

if (@($targets | Where-Object { $_.Kind -eq 'WebForms' }).Count -gt 0)
{
    $svc = Get-Service aspnet_state -ErrorAction SilentlyContinue
    if (-not $svc -or $svc.Status -ne 'Running') { $lack += 'ASP.NET 状態サービス（aspnet_state）が動いていません' }
}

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
elseif (Test-Path $appSettings)
{
    $m = [regex]::Match([IO.File]::ReadAllText($appSettings), '"TestUserPWD"\s*:\s*"([^"]*)"')
    if ($m.Success) { $password = $m.Groups[1].Value }
}
if (-not $password) { $lack += "テスト利用者のパスワードを読めません（$appSettings。-Idp Stub なら TestUserPWD。-MpasRoot か -StubAppSettings で場所を指定する）" }

if ($targets.Count -eq 0) { $lack += '対象がありません（-Lang / -Only を確かめる）' }

if ($KeyRotation -and $Tamper) { $lack += '-KeyRotation と -Tamper は、一緒には使えない' }
if ($AssertionSigned -and ($Tamper -or $KeyRotation)) { $lack += '-AssertionSigned は、-Tamper・-KeyRotation とは一緒には使えない' }
if ($AssertionSigned -and $Idp -ne 'KCK') { $lack += '-AssertionSigned は、-Idp KCK だけ（Assertion だけを署名するクライアントは realm に在る）' }

if ($KeyRotation)
{
    if ($Idp -ne 'Stub') { $lack += '-KeyRotation は、-Idp Stub だけ（スタブを起こし直す）' }
    $resourceSource = Get-StubResourceSource $MpasRoot
    $lack += @(Test-StubRotationResource $resourceSource)
}

if ($lack.Count -gt 0)
{
    foreach ($l in $lack) { Write-Output "  NG  $l" }
    exit 2
}
Write-Output "  OK  $($idpInfo.Name)（$($idpInfo.Issuer)）・状態サービス・テスト利用者"
if ($Idp -eq 'KCK') { Write-Output "      （アプリの設定（SAML2 の SP の entityID を含む）を差し替えて動かす。net48 はサイトの写し（$OutputDir\site_*）、net10.0 は環境変数）" }

# ------------------------------------------------------------------
# 実行
# ------------------------------------------------------------------
$results = @()

foreach ($t in $targets)
{
    Write-Output ''
    Write-Output "=== $($t.Name)（https://localhost:$($t.Port)） ==="

    if (Test-PortInUse $t.Port)
    {
        # **他のプロセスが使っている**（Visual Studio で動かしている、など）。止めはしない。
        foreach ($f in $flows)
        {
            $results += [pscustomobject]@{ 対象 = $t.Name; フロー = $f; 結果 = 'NG'; 内容 = "ポート $($t.Port) が使用中（他で動かしていないか）" }
        }
        Write-Output "  NG  ポート $($t.Port) が使用中"
        continue
    }

    $proc = $null
    try
    {
        $proc = Start-App $t
        if (-not (Wait-App $t))
        {
            foreach ($f in $flows)
            {
                $results += [pscustomobject]@{ 対象 = $t.Name; フロー = $f; 結果 = 'NG'; 内容 = "起動しない（ログ : $OutputDir）" }
            }
            Write-Output '  NG  起動しない'
            continue
        }

        if ($KeyRotation)
        {
            $results += Invoke-KeyRotationCase $t $password
            continue
        }

        if ($Tamper)
        {
            $results += Invoke-TamperCases $t $password
            continue
        }

        foreach ($f in $flows)
        {
            $ng = Invoke-Case $t $f $password
            $ok = [string]::IsNullOrEmpty($ng)
            $detail = if ($ok) { 'ログイン後、認証が要る画面 = 200' + $(if ($AssertionSigned) { '（応答は Assertion だけを署名）' } else { '' }) } else { $ng }
            $results += [pscustomobject]@{ 対象 = $t.Name; フロー = $f; 結果 = $(if ($ok) { 'OK' } else { 'NG' }); 内容 = $detail }
            Write-Output ("  {0,-4}{1,-6}{2}" -f $(if ($ok) { 'OK' } else { 'NG' }), $f, $detail)
        }
    }
    catch
    {
        foreach ($f in $flows)
        {
            $results += [pscustomobject]@{ 対象 = $t.Name; フロー = $f; 結果 = 'NG'; 内容 = $_.Exception.Message }
        }
        Write-Output "  NG  $($_.Exception.Message)"
    }
    finally
    {
        Stop-App $proc
    }
}

Write-Output ''
Write-Output '================ サマリ ================'
Write-Output ''
Write-SummaryTable $results

# **結果を JSON で残す**（IdP どうしを CompareIdpE2E.ps1 で比べる。#726）
Write-Output ''
Write-E2EResult $results 'ExternalLoginE2E' $Idp $OutputDir $PSBoundParameters

$ngCount = @($results | Where-Object { $_.結果 -ne 'OK' }).Count
Write-Output ''
if ($ngCount -eq 0)
{
    Write-Output "  すべて OK（$($results.Count) 件）"
    exit 0
}
Write-Output "  NG $ngCount 件 / $($results.Count) 件（ログ : $OutputDir）"
exit 1
