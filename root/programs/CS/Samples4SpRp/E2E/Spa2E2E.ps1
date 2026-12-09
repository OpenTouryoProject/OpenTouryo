<#
.SYNOPSIS
    Open棟梁 の部品を使わない SPA（SpRp_React2・SpRp_Blazor2）のサインインを、MPAS のスタブ（か Keycloak）とヘッドレス ブラウザで通す E2E（#762）。

.DESCRIPTION
    ＜何を確かめるか＞
      **Open棟梁 の部品を使わない実装を相手に、MPAS が相互運用できるか**を、ブラウザ（Playwright）で確かめる。
      SPA はトークンをブラウザの中で扱うので、HttpClient の E2E では辿れない（CORS・sessionStorage・画面のスクリプト）。
      **ライブラリの既定のまま**（認可コード ＋ PKCE（S256）、id_token の検証）で通す。

      | SPA | ライブラリ | URL |
      |---|---|---|
      | SpRp_React2 | oidc-client-ts | http://localhost:5177 |
      | SpRp_Blazor2 | Blazor 標準の認証（Microsoft.AspNetCore.Components.WebAssembly.Authentication） | http://localhost:5178 |

      | ケース | 確かめること |
      |---|---|
      | 対照：サインインの前 | SIGNED_OUT |
      | サインイン（認可コード ＋ PKCE） | IdP の画面を通って戻り、SIGNED_IN。クレームに sub・email（UserInfo）、access_token がある |
      | 再読み込み | SIGNED_IN のまま（利用者を sessionStorage に持つ） |
      | トークンの更新（refresh_token） | 公開クライアントの更新（RFC 6749 6。クライアント認証を求めない）を、IdP が受ける（MPAS は MultiPurposeAuthSite#506 で受けるようになった）。**SpRp_Blazor2 は対象外**（更新をアプリから明示する口が無い） |
      | ログアウト（RP-Initiated Logout） | end_session から戻り SIGNED_OUT。もう一度サインインすると、IdP がログインを求める |
      | 対照：認可要求の state を書き換える | ライブラリが断り、トークン要求を送らない（SpRp_Blazor2 は、戻り先に留まって何もしない） |
      | 対照：認可要求の code_challenge を書き換える | トークン要求を IdP が断る（400。code_verifier と合わない。ブラウザが受けた応答で見る） |

      **IdP を Keycloak にする（-Idp KCK）**：SPA の IdP の URL を、ビルド・起動のときに差し替える（SpRp_React2 は npm run build -- --mode kck で .env.kck、
      SpRp_Blazor2 は環境名 KCK でビルドして wwwroot/appsettings.KCK.json。.NET 10 は環境名をビルドで決める）。クライアントは ..\container\KCK\realm\sprp-realm.json

      ケースの中身とブラウザの操作は BrowserE2E の SpaRunner.cs（spa のコマンド）。このスクリプトは、SPA のビルド・起動・停止と、結果の表を受け持つ。

    ＜前提（このスクリプトは起動しない）＞
      | 前提 | 確かめ方 |
      |---|---|
      | MPAS のスタブ | **SpRp_React2・SpRp_Blazor2 のクライアントを登録して起動する**（..\container\Stub\StubCompose.ps1。既定で Samples4SpRp.stub.json を渡す）。-Idp KCK なら Keycloak（..\container\KCK\KckCompose.ps1） |
      | node_modules（SpRp_React2） | JS\Samples4SpRp\SpRp_React2 で npm ci（StartUp.bat が行う） |
      | ポート 5177・5178 | 空いている（IdP に登録した戻り先の URL で動かす） |
      | リソース サーバ | 要らない（呼び出しのボタンは、手で確かめるときのもの） |

.PARAMETER App
    React2 / Blazor2 / All（既定）

.PARAMETER Browser
    chromium（既定）/ firefox / all

.PARAMETER Idp
    Stub（MPAS のスタブ。既定）/ KCK（Keycloak。..\container\KCK）

.PARAMETER MpasRoot
    MultiPurposeAuthSite のリポジトリの場所（テスト利用者のパスワードを読む）。**省けば、環境変数 OT_MPAS_PATH ＞ RepoPaths.csv（無ければ _RepoPaths.csv）の既定**（#652）

.PARAMETER StubAppSettings
    スタブの土台にした appsettings.json（テスト利用者のパスワード TestUserPWD を読む）。省けば MPAS の既定

.PARAMETER OutputDir
    SPA のログと、NG の画面を置く場所

.PARAMETER Headed
    ブラウザの窓を出す（見ながら確かめる）

.EXAMPLE
    .\Spa2E2E.ps1

.EXAMPLE
    .\Spa2E2E.ps1 -App Blazor2 -Browser all

.EXAMPLE
    .\Spa2E2E.ps1 -Idp KCK

.NOTES
    終了コード : 0 = すべて OK、1 = NG あり、2 = 前提が足りない

    作成者          ：玄人 幸道
    更新履歴        ：
     2026/12/09  玄人 幸道         新規作成（#762）
     2026/12/09  玄人 幸道         SpRp_Blazor2 を足した（-App。#762）
     2026/12/09  玄人 幸道         Keycloak を IdP にできるようにした（-Idp。#762）
     2026/12/10  玄人 幸道         トークンの更新を、スタブでも更新できて正常にした（MultiPurposeAuthSite#506 が直った。#762）
#>
param(
    [ValidateSet('React2', 'Blazor2', 'All')]
    [string]$App = 'All',
    [ValidateSet('chromium', 'firefox', 'all')]
    [string]$Browser = 'chromium',
    [ValidateSet('Stub', 'KCK')]
    [string]$Idp = 'Stub',
    [string]$MpasRoot,
    [string]$StubAppSettings,
    [string]$OutputDir = (Join-Path ([IO.Path]::GetTempPath()) 'OpenTouryoSpRpSpa2E2E'),
    [switch]$Headed
)

$ErrorActionPreference = 'Stop'

# パスの既定値は param() に書かない（5.1 の -File で $PSScriptRoot が空になる。11_CODING.md 5 節）
$here = Split-Path -Parent $PSCommandPath
$progRoot = (Resolve-Path (Join-Path $here '..\..\..')).Path   # root\programs（E2E → Samples4SpRp → CS → programs）
. (Join-Path $progRoot '..\files\tools\PowerShell\Verify\SummaryTable.ps1')

# コンソールの出力を UTF-8 に（11_CODING.md 5 節。BrowserE2E の出力も UTF-8 で読む）
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false

New-Item -ItemType Directory -Force $OutputDir | Out-Null

. (Join-Path $here 'Idp.ps1')
$idpInfo = Get-E2EIdp $Idp $here

$e2eProj = Join-Path $here 'BrowserE2E\BrowserE2E.csproj'
$e2eDll = Join-Path $here 'BrowserE2E\bin\Debug\net10.0\BrowserE2E.dll'
$npm = $(if (Test-E2EOnLinux) { 'npm' } else { 'npm.cmd' })

# 対象（Kind は BrowserE2E の --kind。Callback は IdP に登録した戻り先）
$allTargets = @(
    @{ Name = 'React2';  Kind = 'react2';  Port = 5177; Dir = (Join-Path $progRoot 'JS\Samples4SpRp\SpRp_React2');  Callback = '/callback' }
    @{ Name = 'Blazor2'; Kind = 'blazor2'; Port = 5178; Dir = (Join-Path $progRoot 'JS\Samples4SpRp\SpRp_Blazor2'); Callback = '/authentication/login-callback' }
)
$targets = @($allTargets | Where-Object { $App -eq 'All' -or $_.Name -eq $App })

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

# HTTP の状態コード（つながらなければ 0）。スタブの証明書は開発用なので、curl の -k で受ける
function Get-Status([string]$url)
{
    $curl = $(if (Test-E2EOnLinux) { 'curl' } else { 'curl.exe' })
    $code = & $curl -sk -o (Join-Path $OutputDir 'curl.out') -w '%{http_code}' --max-time 60 $url
    if ($LASTEXITCODE -ne 0) { return 0 }
    return [int]$code
}

function Get-AppBase($t) { return "http://localhost:$($t.Port)" }

# ビルド（失敗なら理由、成功なら $null）
function Invoke-Build($t)
{
    $log = Join-Path $OutputDir "build_$($t.Name).log"
    Push-Location $t.Dir
    try
    {
        if ($t.Kind -eq 'react2')
        {
            # 型の検査（tsc -b）と、vite build。**Keycloak なら mode kck**（.env.kck の VITE_SPRP_AUTHORITY）
            #   '--' は引用する（5.1 は、引用しない -- を取り除くことがある）
            if ($Idp -eq 'KCK') { & $npm run build '--' --mode kck *> $log } else { & $npm run build *> $log }
        }
        else
        {
            # **環境名はビルドで決まる**（.NET 10 の Blazor WebAssembly。開発サーバの環境変数は効かない。既定は Development）。
            #   Keycloak なら KCK にして、wwwroot/appsettings.KCK.json を読ませる
            $envName = $(if ($Idp -eq 'KCK') { 'KCK' } else { 'Development' })
            & dotnet build -c Debug --nologo -v q "-p:WasmApplicationEnvironmentName=$envName" *> $log
        }
        $code = $LASTEXITCODE
    }
    finally { Pop-Location }
    if ($code -ne 0) { return "ビルドできません（$log）" }
    return $null
}

# 起動（プロセスを返す）。**止めるときに子のプロセスが残らないよう、node・dotnet を直に起こす**（npm.cmd・dotnet run を経ない）
function Start-Spa($t)
{
    $log = Join-Path $OutputDir "app_$($t.Name).log"
    $hidden = Get-E2EHiddenWindow
    if ($t.Kind -eq 'react2')
    {
        # ビルドした dist を vite preview で配る（ポートは vite.config.ts の strictPort）
        return Start-Process 'node' -ArgumentList 'node_modules/vite/bin/vite.js', 'preview' -PassThru @hidden `
            -WorkingDirectory $t.Dir -RedirectStandardOutput $log -RedirectStandardError "$log.err"
    }

    # **Blazor WebAssembly の開発サーバ**（dotnet run が起こすもの。RunArguments は、開発サーバの dll とアプリの dll を指す）
    Push-Location $t.Dir
    #   **-getProperty に 1 つだけ渡すと、JSON ではなく値がそのまま出る**
    try { $runArgs = (@(& dotnet msbuild -nologo -getProperty:RunArguments) -join ' ') }
    finally { Pop-Location }
    #   IdP は、ビルドで決めた環境名で選ぶ（Invoke-Build）
    return Start-Process 'dotnet' -ArgumentList ($runArgs.Trim() + " --urls $(Get-AppBase $t)") -PassThru @hidden `
        -WorkingDirectory $t.Dir -RedirectStandardOutput $log -RedirectStandardError "$log.err"
}

function Stop-Spa($proc)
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

# **戻り先の登録はファイルを見るだけ**（動いている IdP が、その設定で起動したかは見ない）。Keycloak は realm の定義
$regFile = $(if ($Idp -eq 'KCK') { $idpInfo.RealmFile } else { Join-Path $here '..\container\Stub\Samples4SpRp.stub.json' })
$regText = $(if (Test-Path $regFile) { [IO.File]::ReadAllText($regFile) } else { '' })
foreach ($t in $targets)
{
    $u = (Get-AppBase $t) + $t.Callback
    if (-not $regText.Contains($u)) { $lack += "$u の戻り先が登録されていません（$regFile）" }
    if (Test-PortInUse $t.Port) { $lack += "ポート $($t.Port) が使用中（StartUp.bat で動かしていないか）" }
    if ($t.Kind -eq 'react2' -and -not (Test-Path (Join-Path $t.Dir 'node_modules\vite\bin\vite.js'))) { $lack += "node_modules がありません（$($t.Dir) で npm ci。StartUp.bat が行う）" }
}

# **テスト利用者のパスワード**：スタブの土台の appsettings.json の TestUserPWD（BrowserLoginE2E.ps1 と同じ）。Keycloak は realm の定義の値
$password = $null
$pwdFile = $StubAppSettings
if ($Idp -eq 'KCK')
{
    $password = Get-KckPassword $idpInfo 'tanaka'
    $pwdFile = $idpInfo.RealmFile
}
elseif ([string]::IsNullOrEmpty($pwdFile))
{
    . (Join-Path $progRoot '..\files\tools\PowerShell\RepoPaths\RepoPath.ps1')
    $MpasRoot = Resolve-RepoPath -Variable OT_MPAS_PATH -Argument $MpasRoot -ArgumentName '-MpasRoot'
    $pwdFile = $(if ($MpasRoot) { Join-Path $MpasRoot 'root\programs\MultiPurposeAuthSiteCore\MultiPurposeAuthSiteCore\appsettings.json' } else { '' })
}
if (-not $password -and $pwdFile -and (Test-Path $pwdFile))
{
    $m = [regex]::Match([IO.File]::ReadAllText($pwdFile), '"TestUserPWD"\s*:\s*"([^"]*)"')
    if ($m.Success) { $password = $m.Groups[1].Value }
}
if (-not $password) { $lack += "テスト利用者のパスワードを読めません（$pwdFile。-MpasRoot か -StubAppSettings で場所を指定する）" }

if ($lack.Count -gt 0)
{
    foreach ($l in $lack) { Write-Output "  NG  $l" }
    exit 2
}
Write-Output "  OK  $($idpInfo.Name)・登録・パスワード・ポート"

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
    Write-Output "=== SpRp_$($t.Name)（$appBase。IdP は $($idpInfo.Base)） ==="

    $problem = Invoke-Build $t
    if ($problem)
    {
        $rows += [pscustomobject]@{ 対象 = $t.Name; ブラウザ = '-'; ケース = '-'; 結果 = 'NG'; 内容 = $problem }
        Write-Output "  NG  $problem"
        continue
    }

    $proc = $null
    try
    {
        $proc = Start-Spa $t
        $up = $false
        for ($i = 0; $i -lt 60; $i++)
        {
            if ((Get-Status "$appBase/") -eq 200) { $up = $true; break }
            Start-Sleep -Seconds 1
        }

        if (-not $up)
        {
            $rows += [pscustomobject]@{ 対象 = $t.Name; ブラウザ = '-'; ケース = '-'; 結果 = 'NG'; 内容 = "起動しない（ログ : $OutputDir）" }
            Write-Output '  NG  起動しない'
            continue
        }

        $e2eArgs = @($e2eDll, 'spa', '--kind', $t.Kind, '--app', $appBase, '--idp', $idpInfo.Base,
            '--authorize', $idpInfo.Authorize, '--token', $idpInfo.Token, '--idp-kind', $Idp.ToLower(),
            '--user', $idpInfo.User, '--password', $password, '--browser', $Browser, '--out', $OutputDir)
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
        Stop-Spa $proc
    }
}

Write-Output ''
Write-Output '================ サマリ ================'
Write-Output ''
Write-SummaryTable $rows

$ngCount = @($rows | Where-Object { $_.結果 -ne 'OK' }).Count
Write-Output ''
if ($ngCount -eq 0 -and $rows.Count -gt 0)
{
    Write-Output "  すべて OK（$($rows.Count) 件）"
    exit 0
}
Write-Output "  NG $ngCount 件 / $($rows.Count) 件（ログ・画面 : $OutputDir）"
exit 1
