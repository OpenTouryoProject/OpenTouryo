<#
.SYNOPSIS
    外部ログイン（OIDC・SAML2）の戻りの直後の画面を、ヘッドレス ブラウザ（Playwright）で確かめる E2E（#743）。

.DESCRIPTION
    ＜何を確かめるか＞
      **Cookie の SameSite による振る舞い**を、実際のブラウザで見る。ExternalLoginE2E.ps1（HttpClient）は SameSite を見ない。
      **IdP が別のサイトにある形で回す**：アプリを https://127.0.0.1:<ポート>、IdP を https://localhost:<ポート> で開く
      （-Idp Stub：MPAS のスタブ https://localhost:44310。-Idp KCK：Keycloak https://localhost:44320）。
      SameSite の「サイト」はポートを含まないので、localhost どうしでは、ブラウザでも問題が出ない。
      **アプリとスタブが Cookie を共有しなくなる**ので、スタブでだけ隠れる（MPAS が同じ名前の Cookie を空にする。#738）ことも無い（#745）。
        1. 対照：ログインの前は、認証が要る画面でログイン済みに見えない
        2. 外部ログインのボタンから IdP を通って戻った**直後の画面で**、ログイン済みに見える（認証の Cookie が届いている。#741）。
           MVC は Sign-out のボタンが出ること、WebForms はログインの画面へ戻されないこと
        3. 次の画面（認証が要る画面）でも同じ
        4. 2・3 の画面の要求で、アプリのアクセス ログの利用者の欄が email である（戻りの口で作ったセッションの表示名が残っている。#741）。
           表示名はセッションの MyUserInfo にあり、画面には出ない（MVC のヘッダは認証の Cookie の Name＝識別子）
      ケース：OIDC（初回）・OIDC（IdP にログイン済み）・SAML2（HTTP-POST Binding）。ブラウザの操作は BrowserE2E（net10.0）。

    ＜対象＞
      | 対象 | 待ち受け | ホスト |
      |---|---|---|
      | MVC_Sample (net10.0) | https://127.0.0.1:44334 | Kestrel（localhost で待ち受け、127.0.0.1 も受ける） |
      | MVC_Sample (net48) | https://127.0.0.1:44334 | IIS Express（バインドを *:44334:127.0.0.1 にする。管理者は要らない） |
      | WebForms_Sample (net48) | https://127.0.0.1:44333 | IIS Express（同上） |
      **VB は扱わない**（Cookie の構成は C# と同じ）。**1 つずつ起動して止める。** Linux の上では net10.0 だけ。

    ＜前提（このスクリプトは起動しない）＞
      | 前提 | 確かめ方 |
      |---|---|
      | MPAS のスタブ（-Idp Stub。既定） | ..\container\Stub\StubCompose.ps1 で起動する（既定の Samples4SpRp.stub.json で）。**127.0.0.1 の戻り先（redirect_uri_code）が要る**（#745 で足した） |
      | Keycloak（-Idp KCK） | ..\container\KCK\KckCompose.ps1 で起動する。**realm に 127.0.0.1 の戻り先が要る**（sprp-realm.json。#743 で足した） |
      | テスト利用者のパスワード | スタブは、土台の appsettings.json の TestUserPWD（-MpasRoot・-StubAppSettings。ExternalLoginE2E.ps1 と同じ）。Keycloak は sprp-realm.json |
      | ASP.NET 状態サービス | aspnet_state が動いている（WebForms のセッション） |
      | ビルド | 1_BuildAll.ps1（WebApp_sample、WebAppCore_sample）。BrowserE2E は、このスクリプトがビルドする |
      | ブラウザ本体 | このスクリプトが取得する（%LOCALAPPDATA%\ms-playwright。初回は数百 MB を取りに行く） |

    ＜スタブの SAML2＞
      **スタブでも SAML2 を回す**（MPAS が ACS（redirect_uri_saml）を空白区切りで複数持てるようになった。MultiPurposeAuthSite#463）。
      Samples4SpRp.stub.json に、localhost（既存の E2E）と 127.0.0.1 の両方を登録してある。
      #738（MVC の戻りの口が画面の基底クラスの中にあると、タイムアウトと誤って判定される）は、net48 の MVC の SAML2 の戻りで出て、
      OIDC では出ない（戻して確かめた。#745。..\README.md 2.6 節）。

    ＜アプリの設定の差し替え＞（ExternalLoginE2E.ps1 -Idp KCK と同じ作り。ソースのフォルダは変えない）
      戻り先（SpRp_RedirectUri・SpRp_Saml2AcsUri）を 127.0.0.1 にする。-Idp KCK なら、IdP（口）も Keycloak にする（スタブはサンプルの既定のまま）。
      | ホスト | 差し替え方 |
      |---|---|
      | Kestrel（net10.0） | 環境変数 appSettings__<キー>（起動したら、このプロセスからは Remove-Item で消す） |
      | IIS Express（net48） | サイトのフォルダ（obj を除く）を -OutputDir に写し、写しの app.config の値を書き換える |

    ＜ブラウザ＞
      **Chromium を合否に使う。** Firefox（-Browser firefox / all）は参考：Playwright の Firefox は手を入れたビルドで、市販の Firefox と判定が同じとは限らない。

.PARAMETER Idp
    Stub（MPAS のスタブ。既定）/ KCK（Keycloak。..\container\KCK）

.PARAMETER MpasRoot
    MultiPurposeAuthSite のリポジトリの場所（-Idp Stub で、テスト利用者のパスワードを読む）。
    省けば、環境変数 OT_MPAS_PATH ＞ RepoPaths.csv（無ければ _RepoPaths.csv）の既定。

.PARAMETER StubAppSettings
    スタブの土台にした appsettings.json（テスト利用者のパスワード TestUserPWD を読む）。
    省けば MpasRoot\root\programs\MultiPurposeAuthSiteCore\MultiPurposeAuthSiteCore\appsettings.json。-Idp KCK では使わない。

.PARAMETER Browser
    chromium（既定）/ firefox / all

.PARAMETER Flow
    OIDC / SAML2 / All（既定）

.PARAMETER Only
    対象名の部分一致で絞る（複数可）

.PARAMETER Headed
    画面を出して動かす（見ながら確かめるとき）

.PARAMETER OutputDir
    アプリのログ、生成した IIS Express の構成とサイトの写し、NG の画面（browser_*.png）を置く場所

.EXAMPLE
    .\BrowserLoginE2E.ps1

.EXAMPLE
    .\BrowserLoginE2E.ps1 -Idp KCK

.EXAMPLE
    .\BrowserLoginE2E.ps1 -Browser all -Flow OIDC -Only "net10.0"

.NOTES
    終了コード : 0 = すべて OK、1 = NG あり、2 = 前提が足りない

    作成者          ：玄人 幸道
    更新履歴        ：
     日時        更新者            内容
     ----------  ----------------  -------------------------------------------------
     2026/12/03  玄人 幸道         新規（#743）
     2026/12/03  玄人 幸道         net48 の MVC_Sample・WebForms_Sample（IIS Express を 127.0.0.1 で）を足した（#743）
     2026/12/04  玄人 幸道         -Idp Stub|KCK（既定は Stub）・-MpasRoot・-StubAppSettings を足した。スタブでは SAML2 を回さない（MultiPurposeAuthSite#463。#745）
     2026/12/04  玄人 幸道         スタブでも SAML2 を回す（MPAS が ACS を複数持てるようになった。MultiPurposeAuthSite#463。#745）
     2026/12/07  玄人 幸道         フォルダを Sample4SpRp から Samples4SpRp に改名したのに合わせた（#750）
     2026/12/20  玄人 幸道         Linux の上で、dotnet に渡すパスを / で区切る。結果を -OutputDir の e2e_BrowserLoginE2E.json にも書く（#764）
     2026/12/20  玄人 幸道         Linux の上で、log4net の構成の C:\root\... を読み替えた写しを使う（アクセス ログを読む場所に書かせる。#764）
#>
[CmdletBinding()]
param(
    [ValidateSet('Stub', 'KCK')]
    [string] $Idp = 'Stub',

    [string] $MpasRoot = '',

    [string] $StubAppSettings = '',

    [ValidateSet('chromium', 'firefox', 'all')]
    [string] $Browser = 'chromium',

    [ValidateSet('OIDC', 'SAML2', 'All')]
    [string] $Flow = 'All',

    [string[]] $Only,

    [switch] $Headed,

    # Linux には TEMP が無い（#703）
    [string] $OutputDir = (Join-Path $(if ($env:TEMP) { $env:TEMP } else { [IO.Path]::GetTempPath() }) 'OpenTouryoE2E')
)

$ErrorActionPreference = 'Stop'

# コンソールの出力を UTF-8 に（11_CODING.md 5 節。BrowserE2E の出力も UTF-8 で読む）
if ([Console]::OutputEncoding.CodePage -ne 65001)
{
    [Console]::OutputEncoding = New-Object Text.UTF8Encoding $false
}

# パスの既定値は param() に書かない（5.1 の -File で $PSScriptRoot が空になる。11_CODING.md 5 節）
$here = Split-Path -Parent $PSCommandPath
$progRoot = (Resolve-Path (Join-Path $here '..\..\..')).Path   # root\programs（E2E → Samples4SpRp → CS → programs）
. (Join-Path $progRoot '..\files\tools\PowerShell\Verify\SummaryTable.ps1')

New-Item -ItemType Directory -Force $OutputDir | Out-Null

. (Join-Path $here 'Idp.ps1')
$idpInfo = Get-E2EIdp $Idp $here

# **外部のコマンド（dotnet）に渡すパスは、Linux の上では / で区切る**（PowerShell の Join-Path は \ をそのまま残す。#764）
function ConvertTo-NativePath([string]$path)
{
    if (Test-E2EOnLinux) { return $path -replace '\\', '/' }
    return $path
}

$e2eProj = ConvertTo-NativePath (Join-Path $here 'BrowserE2E\BrowserE2E.csproj')
$e2eDll = ConvertTo-NativePath (Join-Path $here 'BrowserE2E\bin\Debug\net10.0\BrowserE2E.dll')

# ------------------------------------------------------------------
# 対象
# ------------------------------------------------------------------
# SP の entityID（SAML2）は、ExternalLoginE2E.ps1 の $spMvc・$spWf と同じ
$spMvc = 'http://f53469c17c5a432f86ce563b7805ab89'
$spWf  = 'http://b6b393fe861b430eb4ee061006826b03'
$mvcReturn = @{ Redirect = '/Home/OAuth2AuthorizationCodeGrantClient'; Acs = '/Home/Saml2AssertionConsumerService' }
$wfReturn  = @{ Redirect = '/Aspx/OAuth2/OAuth2AuthorizationCodeGrantClient.aspx'; Acs = '/Aspx/Saml2/Saml2AssertionConsumerService.aspx' }

$targets = @(
    @{ Name = 'MVC_Sample (net10.0)'; Kind = 'mvc'; Host = 'Kestrel'; Port = 44334; SpEntityId = $spMvc; Return = $mvcReturn; Login = '/Home/Login'
       Path = Join-Path $progRoot 'CS\Samples4NetCore\Backend\MVC_Sample\MVC_Sample' }
    @{ Name = 'MVC_Sample (net48)'; Kind = 'mvc'; Host = 'IISExpress'; Port = 44334; SpEntityId = $spMvc; Return = $mvcReturn; Login = '/Home/Login'
       Path = Join-Path $progRoot 'CS\Samples\WebApp_sample\MVC_Sample\MVC_Sample' }
    @{ Name = 'WebForms_Sample (net48)'; Kind = 'webforms'; Host = 'IISExpress'; Port = 44333; SpEntityId = $spWf; Return = $wfReturn; Login = '/Aspx/start/login.aspx'
       Path = Join-Path $progRoot 'CS\Samples\WebApp_sample\WebForms_Sample\WebForms_Sample' }
)

# **Linux の上では、net10.0（Kestrel）だけ**（IIS Express は Windows でしか動かない。#703）
if (Test-E2EOnLinux) { $targets = @($targets | Where-Object { $_.Host -eq 'Kestrel' }) }
if ($Only)
{
    $targets = @($targets | Where-Object { $t = $_; @($Only | Where-Object { $t.Name -like "*$_*" }).Count -gt 0 })
}

# ------------------------------------------------------------------
# 小物
# ------------------------------------------------------------------
function Test-PortInUse([int]$p)
{
    try
    {
        $c = New-Object System.Net.Sockets.TcpClient
        $c.Connect('127.0.0.1', $p)
        $c.Close()
        return $true
    }
    catch { return $false }
}

# **HTTP の状態コードを返す（つながらなければ 0）。** 127.0.0.1 は開発用の証明書の名前と合わないので、curl の -k で受ける
#   （HttpClient で証明書の誤りを受ける書き方は、5.1 と 7 で違う）
function Get-Status([string]$url)
{
    $curl = $(if (Test-E2EOnLinux) { 'curl' } else { 'curl.exe' })
    $code = & $curl -sk -o (Join-Path $OutputDir 'curl.out') -w '%{http_code}' --max-time 60 $url
    if ($LASTEXITCODE -ne 0) { return 0 }
    return [int]$code
}

function Get-AppBase($t) { return "https://127.0.0.1:$($t.Port)" }

# アプリの設定の差し替え：戻り先を 127.0.0.1 にする（-Idp KCK なら、IdP の口も。スタブの WebConfig は空）
function Get-AppConfig($t)
{
    $config = @{}
    foreach ($k in $idpInfo.WebConfig.Keys) { $config[$k] = $idpInfo.WebConfig[$k] }
    $config['SpRp_Saml2SpEntityId'] = $t.SpEntityId
    $config['SpRp_RedirectUri'] = (Get-AppBase $t) + $t.Return.Redirect
    $config['SpRp_Saml2AcsUri'] = (Get-AppBase $t) + $t.Return.Acs
    return $config
}

# **アプリのアクセス ログ（ACCESS）の、今日のファイル**を返す（読めなければ $null）。
#   **表示名（email）はセッションの MyUserInfo にあり、画面には出ない**ので、アクセス ログの利用者の欄で見る（#741）。
#   設定の FxLog4NetConfFile（net10.0 は appsettings.json、net48 は app.config）→ log4net の構成の ACCESS の File ＋ DatePattern（"."yyyy-MM-dd".log"）
function Get-AccessLogPath($t)
{
    if ($t.Host -eq 'Kestrel')
    {
        $m = [regex]::Match([IO.File]::ReadAllText((Join-Path $t.Path 'appsettings.json')), '"FxLog4NetConfFile"\s*:\s*"([^"]*)"')
    }
    else
    {
        $m = [regex]::Match([IO.File]::ReadAllText((Join-Path $t.Path 'app.config')), '<add key="FxLog4NetConfFile" value="([^"]*)"')
    }
    if (-not $m.Success) { return $null }
    $conf = Convert-E2EPath $m.Groups[1].Value $here
    if (-not (Test-Path $conf)) { return $null }
    $f = [regex]::Match([IO.File]::ReadAllText($conf), '<appender name="ACCESS"[\s\S]*?<param name="File" value="([^"]*)"')
    if (-not $f.Success) { return $null }
    return (Convert-E2EPath $f.Groups[1].Value $here) + '.' + (Get-Date -Format 'yyyy-MM-dd') + '.log'
}

# **Linux の上では、log4net の構成（XML）の中の C:\root\... も読み替えた写しを、-OutputDir に作る**（#764）。
#   appsettings.json の値は Get-E2EPathConfig で読み替えるが、構成の中の出力先（ACCESS の File など）はそのままなので、
#   ログが作業フォルダの下に「C:\root\...」という名前で書かれ、Get-AccessLogPath の場所にできない。**元の構成は変えない**
function New-E2ELog4NetConf([string]$conf, [string]$name)
{
    $text = [regex]::Replace([IO.File]::ReadAllText($conf), '(value=")(C:[\\/]+root[\\/][^"]*)(")',
        { param($m) $m.Groups[1].Value + (Convert-E2EPath $m.Groups[2].Value $here) + $m.Groups[3].Value })
    $copy = Join-Path $OutputDir "log4net_$name.xml"
    [IO.File]::WriteAllText($copy, $text, (New-Object Text.UTF8Encoding $false))
    return $copy
}

function Start-App($t)
{
    $safe = ($t.Name -replace '[^A-Za-z0-9.]', '_')
    $log = Join-Path $OutputDir "app_browser_$safe.log"
    $appSettings = Get-AppConfig $t

    if ($t.Host -eq 'Kestrel')
    {
        $dll = ConvertTo-NativePath (Join-Path $t.Path 'bin\Debug\net10.0\MVC_Sample.dll')
        # **Linux の上では、設定の C:/root/... も、このリポジトリの root/... に差し替える**（Idp.ps1 の Get-E2EPathConfig。#703）
        $pathConfig = Get-E2EPathConfig (Join-Path $t.Path 'appsettings.json') $here
        foreach ($k in $pathConfig.Keys) { if (-not $appSettings.ContainsKey($k)) { $appSettings[$k] = $pathConfig[$k] } }
        if ((Test-E2EOnLinux) -and $appSettings.ContainsKey('FxLog4NetConfFile') -and (Test-Path $appSettings['FxLog4NetConfFile']))
        {
            $appSettings['FxLog4NetConfFile'] = New-E2ELog4NetConf $appSettings['FxLog4NetConfFile'] $safe
        }
        foreach ($k in $appSettings.Keys) { [Environment]::SetEnvironmentVariable("appSettings__$k", $appSettings[$k]) }
        try
        {
            # **コンテンツ ルートは、プロジェクトのフォルダ**（wwwroot がある。画面を見て確かめるときに表示が崩れない）
            $hidden = Get-E2EHiddenWindow
            return Start-Process 'dotnet' -ArgumentList "`"$dll`"", '--urls', "https://localhost:$($t.Port)" `
                -PassThru @hidden -WorkingDirectory $t.Path -RedirectStandardOutput $log -RedirectStandardError "$log.err"
        }
        finally
        {
            # **Remove-Item で消す。** [Environment]::SetEnvironmentVariable(<名前>, $null) は、PowerShell 7 では $null が空文字列になって
            #   空の値で残り、同じセッションで後から起動するアプリの設定を空で上書きする（5.1 では消える）
            foreach ($k in $appSettings.Keys) { Remove-Item "Env:appSettings__$k" -ErrorAction SilentlyContinue }
        }
    }

    $iis = Join-Path $env:ProgramFiles 'IIS Express\iisexpress.exe'
    $template = Join-Path $env:ProgramFiles 'IIS Express\config\templates\PersonalWebServer\applicationhost.config'
    if (-not (Test-Path $iis) -or -not (Test-Path $template)) { throw 'IIS Express が見つかりません。' }

    # **サイトを写し、写しの app.config の値を書き換える**（ソースのフォルダは変えない。ExternalLoginE2E.ps1 と同じ）
    $physical = Join-Path $OutputDir "browser_site_$safe"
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

    # **バインドのホスト名を 127.0.0.1 にする**（localhost のままだと、127.0.0.1 への要求は 400（Invalid Hostname）。管理者は要らない）。
    #   証明書は IIS Express の開発用（44300〜44399 に登録済み）
    $site = '<site name="E2E" id="1" serverAutoStart="true">' +
        '<application path="/" applicationPool="Clr4IntegratedAppPool">' +
        '<virtualDirectory path="/" physicalPath="' + $physical + '" /></application>' +
        '<bindings><binding protocol="https" bindingInformation="*:' + $t.Port + ':127.0.0.1" /></bindings></site>'
    $xml = [IO.File]::ReadAllText($template)
    $xml = [regex]::Replace($xml, '<site name="WebSite1"[\s\S]*?</site>', $site.Replace('$', '$$'))
    $config = Join-Path $OutputDir "applicationhost_browser_$safe.config"
    [IO.File]::WriteAllText($config, $xml, (New-Object Text.UTF8Encoding $false))

    return Start-Process $iis -ArgumentList "/config:`"$config`"", '/site:E2E', '/systray:false' `
        -PassThru -WindowStyle Hidden -RedirectStandardOutput $log -RedirectStandardError "$log.err"
}

function Wait-App($t)
{
    # **TCP で繋がるか**を待ち、**最初の要求（コンパイル）**が返るまで待つ
    for ($i = 0; $i -lt 60 -and -not (Test-PortInUse $t.Port); $i++) { Start-Sleep -Milliseconds 500 }
    for ($i = 0; $i -lt 30; $i++)
    {
        if ((Get-Status ((Get-AppBase $t) + $t.Login)) -eq 200) { return $true }
        Start-Sleep -Seconds 2
    }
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
# 前提
# ------------------------------------------------------------------
Write-Output '=== 前提 ==='
$lack = @()

if ((Get-Status $idpInfo.Discovery) -ne 200) { $lack += "$($idpInfo.Name) が応答しません（$($idpInfo.Discovery)。$($idpInfo.StartHint)）" }

# **戻り先の登録**：Keycloak は realm の定義、スタブは渡す設定（Samples4SpRp.stub.json）。**ファイルを見るだけ**（動いている IdP が、その設定で起動したかは見ない）
$regFile = $(if ($Idp -eq 'KCK') { $idpInfo.RealmFile } else { Join-Path $here '..\container\Stub\Samples4SpRp.stub.json' })
$regText = $(if (Test-Path $regFile) { [IO.File]::ReadAllText($regFile) } else { '' })
foreach ($t in $targets)
{
    foreach ($k in @('Redirect', 'Acs'))
    {
        $u = (Get-AppBase $t) + $t.Return[$k]
        if (-not $regText.Contains($u)) { $lack += "$u の戻り先が登録されていません（$regFile）" }
    }
}

# **テスト利用者のパスワード**：Keycloak は realm の定義、スタブは土台の appsettings.json の TestUserPWD（ExternalLoginE2E.ps1 と同じ）
$password = $null
if ($Idp -eq 'KCK')
{
    $pwdFile = $idpInfo.RealmFile
    $password = Get-KckPassword $idpInfo 'tanaka'
}
else
{
    $pwdFile = $StubAppSettings
    if ([string]::IsNullOrEmpty($pwdFile))
    {
        # **MPAS の場所は、引数 ＞ 環境変数 OT_MPAS_PATH ＞ RepoPaths.csv（無ければ _RepoPaths.csv）の既定**（#652）
        . (Join-Path $progRoot '..\files\tools\PowerShell\RepoPaths\RepoPath.ps1')
        $MpasRoot = Resolve-RepoPath -Variable OT_MPAS_PATH -Argument $MpasRoot -ArgumentName '-MpasRoot'
        $pwdFile = $(if ($MpasRoot) { Join-Path $MpasRoot 'root\programs\MultiPurposeAuthSiteCore\MultiPurposeAuthSiteCore\appsettings.json' } else { '' })
    }
    if ($pwdFile -and (Test-Path $pwdFile))
    {
        $m = [regex]::Match([IO.File]::ReadAllText($pwdFile), '"TestUserPWD"\s*:\s*"([^"]*)"')
        if ($m.Success) { $password = $m.Groups[1].Value }
    }
}
if (-not $password) { $lack += "テスト利用者のパスワードを読めません（$pwdFile。-Idp Stub なら TestUserPWD。-MpasRoot か -StubAppSettings で場所を指定する）" }

foreach ($t in $targets)
{
    $built = $(if ($t.Host -eq 'Kestrel') { Join-Path $t.Path 'bin\Debug\net10.0\MVC_Sample.dll' } else { Join-Path $t.Path 'bin' })
    if (-not (Test-Path $built)) { $lack += "ビルドされていません : $($t.Name)（$built。1_BuildAll.ps1）" }
}

if (@($targets | Where-Object { $_.Kind -eq 'webforms' }).Count -gt 0)
{
    $svc = Get-Service aspnet_state -ErrorAction SilentlyContinue
    if (-not $svc -or $svc.Status -ne 'Running') { $lack += 'ASP.NET 状態サービス（aspnet_state）が動いていません' }
}

if ($targets.Count -eq 0) { $lack += '対象がありません（-Only を確かめる）' }

if ($lack.Count -gt 0)
{
    foreach ($l in $lack) { Write-Output "  NG  $l" }
    exit 2
}
Write-Output "  OK  $($idpInfo.Name)（$($idpInfo.Issuer)）・戻り先の登録・テスト利用者・ビルド"

# ------------------------------------------------------------------
# BrowserE2E のビルドと、ブラウザ本体
# ------------------------------------------------------------------
Write-Output ''
Write-Output '=== BrowserE2E ==='
& dotnet build $e2eProj -c Debug --nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Output "  NG  ビルドできません（dotnet build $e2eProj）"; exit 2 }
Write-Output '  OK  ビルド'

# **在れば何もしない。** 初回は数百 MB を取りに行く
& dotnet $e2eDll install --browser $Browser | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Output "  NG  ブラウザ本体を取得できません（dotnet $e2eDll install --browser $Browser）"; exit 2 }
Write-Output "  OK  ブラウザ本体（$Browser）"

# ------------------------------------------------------------------
# 実行
# ------------------------------------------------------------------
$rows = @()

foreach ($t in $targets)
{
    $appBase = Get-AppBase $t
    Write-Output ''
    Write-Output "=== $($t.Name)（$appBase。IdP は $($idpInfo.Base)） ==="

    if (Test-PortInUse $t.Port)
    {
        # **他のプロセスが使っている**（Visual Studio で動かしている、など）。止めはしない。
        $rows += [pscustomobject]@{ 対象 = $t.Name; ブラウザ = '-'; ケース = '-'; 結果 = 'NG'; 内容 = "ポート $($t.Port) が使用中（他で動かしていないか）" }
        Write-Output "  NG  ポート $($t.Port) が使用中"
        continue
    }

    $proc = $null
    try
    {
        $proc = Start-App $t
        if (-not (Wait-App $t))
        {
            $rows += [pscustomobject]@{ 対象 = $t.Name; ブラウザ = '-'; ケース = '-'; 結果 = 'NG'; 内容 = "起動しない（ログ : $OutputDir）" }
            Write-Output '  NG  起動しない'
            continue
        }

        $e2eArgs = @($e2eDll, 'run', '--kind', $t.Kind, '--app', $appBase, '--idp', $idpInfo.Base, '--user', $idpInfo.User, '--password', $password,
            '--browser', $Browser, '--flow', $Flow, '--out', $OutputDir)
        $accessLog = Get-AccessLogPath $t
        if ($accessLog) { $e2eArgs += @('--access-log', $accessLog) } else { Write-Output '  （アクセス ログの場所を読めないので、表示名は見ない）' }
        if ($Headed) { $e2eArgs += '--headed' }

        # **標準エラーは受けない**（5.1 で 2>&1 にすると、ネイティブの標準エラーが例外になる）
        $lines = @(& dotnet @e2eArgs)
        $e2eExit = $LASTEXITCODE
        $count = 0
        foreach ($line in $lines)
        {
            $f = ([string]$line) -split "`t"
            if ($f.Count -ge 5 -and $f[0] -eq 'RESULT')
            {
                $count++
                $rows += [pscustomobject]@{ 対象 = $t.Name; ブラウザ = $f[1]; ケース = $f[2]; 結果 = $f[3]; 内容 = $f[4] }
                Write-Output ("  {0,-4}{1,-10}{2}  {3}" -f $f[3], $f[1], $f[2], $f[4])
            }
            else
            {
                Write-Output "  $line"
            }
        }
        if ($count -eq 0)
        {
            $rows += [pscustomobject]@{ 対象 = $t.Name; ブラウザ = '-'; ケース = '-'; 結果 = 'NG'; 内容 = "BrowserE2E が結果を返さない（終了コード $e2eExit）" }
            Write-Output "  NG  BrowserE2E が結果を返さない（終了コード $e2eExit）"
        }
    }
    catch
    {
        $rows += [pscustomobject]@{ 対象 = $t.Name; ブラウザ = '-'; ケース = '-'; 結果 = 'NG'; 内容 = $_.Exception.Message }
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
Write-SummaryTable $rows

# **結果を JSON で残す**（IdP どうしを CompareIdpE2E.ps1 で比べる。#764）
Write-Output ''
Write-E2EResult $rows 'BrowserLoginE2E' $Idp $OutputDir $PSBoundParameters

$ngCount = @($rows | Where-Object { $_.結果 -ne 'OK' }).Count
Write-Output ''
if ($ngCount -eq 0)
{
    Write-Output "  すべて OK（$($rows.Count) 件）"
    exit 0
}
Write-Output "  NG $ngCount 件 / $($rows.Count) 件（ログ・画面 : $OutputDir）"
exit 1
