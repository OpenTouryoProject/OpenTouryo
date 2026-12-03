<#
.SYNOPSIS
    外部ログイン（OIDC・SAML2）の戻りの直後の画面を、ヘッドレス ブラウザ（Playwright）で確かめる E2E（#743）。

.DESCRIPTION
    ＜何を確かめるか＞
      **Cookie の SameSite による振る舞い**を、実際のブラウザで見る。ExternalLoginE2E.ps1（HttpClient）は SameSite を見ない。
      **IdP が別のサイトにある形で回す**：アプリを https://127.0.0.1:44334、IdP（Keycloak）を https://localhost:44320 で開く。
      SameSite の「サイト」はポートを含まないので、localhost どうしでは、ブラウザでも問題が出ない。
        1. 対照：ログインの前は、Sign-out のボタンが出ない
        2. 外部ログインのボタンから IdP を通って戻った**直後の画面で**、Sign-out のボタンが出る（認証の Cookie が届いている。#741）
        3. 次の画面（/Crud1/Index）でも同じ
        4. 2・3 の画面の要求で、アプリのアクセス ログの利用者の欄が email である（戻りの口で作ったセッションの表示名が残っている。#741）。
           表示名はセッションの MyUserInfo にあり、画面のヘッダには出ない（ヘッダは認証の Cookie の Name＝識別子）
      ケース：OIDC（初回）・OIDC（IdP にログイン済み）・SAML2（HTTP-POST Binding）。ブラウザの操作は BrowserE2E（net10.0）。

    ＜対象＞
      **net10.0 の MVC_Sample だけ。** net48（IIS Express）は、127.0.0.1 で受けるのに管理者の登録が要るため、扱わない（Sample4SpRp/README.md）。

    ＜前提（このスクリプトは起動しない）＞
      | 前提 | 確かめ方 |
      |---|---|
      | Keycloak | ..\container\KCK\KckCompose.ps1 で起動する。**realm に 127.0.0.1 の戻り先が要る**（sprp-realm.json。#743 で足した） |
      | ビルド | 1_BuildAll.ps1（WebAppCore_sample）。BrowserE2E は、このスクリプトがビルドする |
      | ブラウザ本体 | このスクリプトが取得する（%LOCALAPPDATA%\ms-playwright。初回は数百 MB を取りに行く） |
      **MPAS のスタブでは回さない**（戻り先は MPAS の DB にあり、127.0.0.1 を足せない）。

    ＜ブラウザ＞
      **Chromium を合否に使う。** Firefox（-Browser firefox / all）は参考：Playwright の Firefox は手を入れたビルドで、市販の Firefox と判定が同じとは限らない。

.PARAMETER Browser
    chromium（既定）/ firefox / all

.PARAMETER Flow
    OIDC / SAML2 / All（既定）

.PARAMETER Headed
    画面を出して動かす（見ながら確かめるとき）

.PARAMETER OutputDir
    アプリのログと、NG の画面（browser_*.png）を置く場所

.EXAMPLE
    .\BrowserLoginE2E.ps1

.EXAMPLE
    .\BrowserLoginE2E.ps1 -Browser all -Flow OIDC

.NOTES
    終了コード : 0 = すべて OK、1 = NG あり、2 = 前提が足りない

    作成者          ：玄人 幸道
    更新履歴        ：
     日時        更新者            内容
     ----------  ----------------  -------------------------------------------------
     2026/12/03  玄人 幸道         新規（#743）
#>
[CmdletBinding()]
param(
    [ValidateSet('chromium', 'firefox', 'all')]
    [string] $Browser = 'chromium',

    [ValidateSet('OIDC', 'SAML2', 'All')]
    [string] $Flow = 'All',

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
$progRoot = (Resolve-Path (Join-Path $here '..\..\..')).Path   # root\programs（E2E → Sample4SpRp → CS → programs）
. (Join-Path $progRoot '..\files\tools\PowerShell\Verify\SummaryTable.ps1')

New-Item -ItemType Directory -Force $OutputDir | Out-Null

# 5.1（.NET Framework）は既定で TLS 1.2 を使わないことがある
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.Net.Http

. (Join-Path $here 'Idp.ps1')
$idpInfo = Get-E2EIdp 'KCK' $here

# **アプリは 127.0.0.1 で開く**（IdP の localhost と別のサイトにする）。Kestrel は localhost で待ち受ける（127.0.0.1 も受ける）
$port = 44334
$appBase = "https://127.0.0.1:$port"
$appDll = Join-Path $progRoot 'CS\Samples4NetCore\Backend\MVC_Sample\MVC_Sample\bin\Debug\net10.0\MVC_Sample.dll'
$appDir = Join-Path $progRoot 'CS\Samples4NetCore\Backend\MVC_Sample\MVC_Sample'
$e2eProj = Join-Path $here 'BrowserE2E\BrowserE2E.csproj'
$e2eDll = Join-Path $here 'BrowserE2E\bin\Debug\net10.0\BrowserE2E.dll'
$spEntityId = 'http://f53469c17c5a432f86ce563b7805ab89'   # ExternalLoginE2E.ps1 の $spMvc と同じ

# ------------------------------------------------------------------
# 小物
# ------------------------------------------------------------------
function Test-PortInUse([int]$p)
{
    try
    {
        $c = New-Object System.Net.Sockets.TcpClient
        $c.Connect('localhost', $p)
        $c.Close()
        return $true
    }
    catch { return $false }
}

# **アプリのアクセス ログ（ACCESS）の、今日のファイル**を返す（読めなければ $null）。
#   **表示名（email）はセッションの MyUserInfo にあり、画面には出ない**ので、アクセス ログの利用者の欄で見る（#741）。
#   appsettings.json の FxLog4NetConfFile → log4net の構成の ACCESS の File ＋ DatePattern（"."yyyy-MM-dd".log"）
function Get-AccessLogPath
{
    $m = [regex]::Match([IO.File]::ReadAllText((Join-Path $appDir 'appsettings.json')), '"FxLog4NetConfFile"\s*:\s*"([^"]*)"')
    if (-not $m.Success) { return $null }
    $conf = Convert-E2EPath $m.Groups[1].Value $here
    if (-not (Test-Path $conf)) { return $null }
    $f = [regex]::Match([IO.File]::ReadAllText($conf), '<appender name="ACCESS"[\s\S]*?<param name="File" value="([^"]*)"')
    if (-not $f.Success) { return $null }
    return (Convert-E2EPath $f.Groups[1].Value $here) + '.' + (Get-Date -Format 'yyyy-MM-dd') + '.log'
}

function Get-Status([string]$url)
{
    $handler = New-Object System.Net.Http.HttpClientHandler
    $handler.AllowAutoRedirect = $false
    $client = New-Object System.Net.Http.HttpClient($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(30)
    try { return [int]$client.GetAsync($url).GetAwaiter().GetResult().StatusCode }
    catch { return 0 }
    finally { $client.Dispose() }
}

# ------------------------------------------------------------------
# 前提
# ------------------------------------------------------------------
Write-Output '=== 前提 ==='
$lack = @()

if ((Get-Status $idpInfo.Discovery) -ne 200) { $lack += "$($idpInfo.Name) が応答しません（$($idpInfo.Discovery)。$($idpInfo.StartHint)）" }

$realmText = $(if (Test-Path $idpInfo.RealmFile) { [IO.File]::ReadAllText($idpInfo.RealmFile) } else { '' })
if (-not $realmText.Contains("$appBase/Home/OAuth2AuthorizationCodeGrantClient"))
{
    $lack += "realm に $appBase の戻り先がありません（$($idpInfo.RealmFile)）"
}

$password = Get-KckPassword $idpInfo 'tanaka'
if (-not $password) { $lack += "テスト利用者のパスワードを読めません（$($idpInfo.RealmFile)）" }

if (-not (Test-Path $appDll)) { $lack += "ビルドされていません : $appDll（1_BuildAll.ps1 の WebAppCore_sample）" }
if (Test-PortInUse $port) { $lack += "ポート $port が使用中（Visual Studio などで動かしていないか）" }

if ($lack.Count -gt 0)
{
    foreach ($l in $lack) { Write-Output "  NG  $l" }
    exit 2
}
Write-Output "  OK  $($idpInfo.Name)（$($idpInfo.Issuer)）・realm の戻り先・テスト利用者・ビルド・ポート $port"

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
# アプリを起動して回す
# ------------------------------------------------------------------
Write-Output ''
Write-Output "=== MVC_Sample (net10.0)（$appBase。IdP は $($idpInfo.Base)） ==="

# **設定は環境変数で差し替える**（appSettings__<キー>。起動したら、このプロセスからは消す。ExternalLoginE2E.ps1 と同じ）。
#   IdP を Keycloak に、戻り先を 127.0.0.1 にする
$settings = @{}
foreach ($k in $idpInfo.WebConfig.Keys) { $settings[$k] = $idpInfo.WebConfig[$k] }
$settings['SpRp_Saml2SpEntityId'] = $spEntityId
$settings['SpRp_RedirectUri'] = "$appBase/Home/OAuth2AuthorizationCodeGrantClient"
$settings['SpRp_Saml2AcsUri'] = "$appBase/Home/Saml2AssertionConsumerService"
$pathConfig = Get-E2EPathConfig (Join-Path $appDir 'appsettings.json') $here
foreach ($k in $pathConfig.Keys) { if (-not $settings.ContainsKey($k)) { $settings[$k] = $pathConfig[$k] } }

$accessLog = Get-AccessLogPath
$log = Join-Path $OutputDir 'app_BrowserLoginE2E.log'
$proc = $null
$rows = @()
$exitCode = 1
foreach ($k in $settings.Keys) { [Environment]::SetEnvironmentVariable("appSettings__$k", $settings[$k]) }
try
{
    # **コンテンツ ルートは、プロジェクトのフォルダ**（wwwroot がある。画面を見て確かめるときに表示が崩れない）
    $hidden = Get-E2EHiddenWindow
    $proc = Start-Process 'dotnet' -ArgumentList "`"$appDll`"", '--urls', "https://localhost:$port" `
        -PassThru @hidden -WorkingDirectory $appDir -RedirectStandardOutput $log -RedirectStandardError "$log.err"
}
finally
{
    # **Remove-Item で消す。** [Environment]::SetEnvironmentVariable(<名前>, $null) は、PowerShell 7 では $null が空文字列になって
    #   空の値で残り、同じセッションで後から起動するアプリの設定を空で上書きする（5.1 では消える）
    foreach ($k in $settings.Keys) { Remove-Item "Env:appSettings__$k" -ErrorAction SilentlyContinue }
}

try
{
    $up = $false
    for ($i = 0; $i -lt 60 -and -not $up; $i++)
    {
        if ((Test-PortInUse $port) -and (Get-Status "https://localhost:$port/Home/Login") -eq 200) { $up = $true } else { Start-Sleep -Milliseconds 500 }
    }
    if (-not $up)
    {
        Write-Output "  NG  起動しない（ログ : $log）"
        exit 1
    }

    $e2eArgs = @($e2eDll, 'run', '--app', $appBase, '--idp', $idpInfo.Base, '--user', $idpInfo.User, '--password', $password,
        '--browser', $Browser, '--flow', $Flow, '--out', $OutputDir)
    if ($accessLog) { $e2eArgs += @('--access-log', $accessLog) } else { Write-Output '  （アクセス ログの場所を読めないので、表示名は見ない）' }
    if ($Headed) { $e2eArgs += '--headed' }

    # **標準エラーは受けない**（5.1 で 2>&1 にすると、ネイティブの標準エラーが例外になる）
    $lines = @(& dotnet @e2eArgs)
    $e2eExit = $LASTEXITCODE
    foreach ($line in $lines)
    {
        $f = ([string]$line) -split "`t"
        if ($f.Count -ge 5 -and $f[0] -eq 'RESULT')
        {
            $rows += [pscustomobject]@{ ブラウザ = $f[1]; ケース = $f[2]; 結果 = $f[3]; 内容 = $f[4] }
            Write-Output ("  {0,-4}{1,-10}{2}  {3}" -f $f[3], $f[1], $f[2], $f[4])
        }
        else
        {
            Write-Output "  $line"
        }
    }
    if ($rows.Count -eq 0) { Write-Output "  NG  BrowserE2E が結果を返さない（終了コード $e2eExit）" }
}
finally
{
    if ($proc -and -not $proc.HasExited)
    {
        $proc.Kill()
        $proc.WaitForExit(10000) | Out-Null
    }
}

Write-Output ''
Write-Output '================ サマリ ================'
Write-Output ''
if ($rows.Count -gt 0) { Write-SummaryTable $rows }

$ngCount = @($rows | Where-Object { $_.結果 -ne 'OK' }).Count
Write-Output ''
if ($rows.Count -gt 0 -and $ngCount -eq 0)
{
    Write-Output "  すべて OK（$($rows.Count) 件）"
    exit 0
}
Write-Output "  NG $ngCount 件 / $($rows.Count) 件（ログ・画面 : $OutputDir）"
exit 1
