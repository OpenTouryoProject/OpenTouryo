<#
.SYNOPSIS
    App_Flutter を、前提を確かめてから起動する（#573）。

.DESCRIPTION
    1. SQL Server（localhost:1433）が待ち受けているかを確かめる（起動はしない）
    2. リソース サーバ（CS\Samples4NetCore\Backend\ASPNETWebService）が https://localhost:44335 で動いていなければ、
       別のウィンドウで起動し、応答するまで待つ
    3. App_Flutter を http://localhost:5176 で起動する（flutter run -d web-server --release。このウィンドウ。止めるのは q か Ctrl+C）
       Flutter の SDK（flutter コマンド）が要る。初回はビルドに 1、2 分かかる

    **StartUp.bat から呼ぶ。** bat は ASCII しか書けない（11_CODING.md 4 節）ので、日本語の表示はこちらで行う。
    PowerShell 5.1 と 7 の両方で動く（11_CODING.md 5 節）。

.PARAMETER NoResourceServer
    リソース サーバを起動しない（自分で起動する・別の場所のものを使うとき）。

.EXAMPLE
    .\StartUp.ps1
#>
param(
    [switch]$NoResourceServer
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$appUrl = 'http://localhost:5176'
$rsUrl = 'https://localhost:44335'
$rsDir = Join-Path $PSScriptRoot '..\..\..\CS\Samples4NetCore\Backend\ASPNETWebService\ASPNETWebService'
$rsDir = [IO.Path]::GetFullPath($rsDir)

function Write-Step([string]$text) { Write-Host ''; Write-Host "=== $text ===" -ForegroundColor Cyan }
function Write-Ok([string]$text) { Write-Host "  OK  $text" -ForegroundColor Green }
function Write-Ng([string]$text) { Write-Host "  NG  $text" -ForegroundColor Red }
function Write-Info([string]$text) { Write-Host "      $text" }

# ポートが待ち受けているか（接続できるか）
function Test-Port([string]$hostName, [int]$port)
{
    $client = New-Object Net.Sockets.TcpClient
    try
    {
        $task = $client.ConnectAsync($hostName, $port)
        return ($task.Wait(1000) -and $client.Connected)
    }
    catch { return $false }
    finally { $client.Close() }
}

# GET して、本文が "test" か（疎通確認の口）
function Test-Api([string]$url)
{
    try
    {
        $r = Invoke-WebRequest -Uri $url -UseBasicParsing -TimeoutSec 5
        return ($r.Content -eq 'test')
    }
    catch { return $false }
}

# 1. SQL Server ---------------------------------------------------------------
Write-Step '1. SQL Server（Northwind）'
if (Test-Port 'localhost' 1433)
{
    Write-Ok 'localhost:1433 が待ち受けています。'
}
else
{
    Write-Ng 'localhost:1433 が待ち受けていません。'
    Write-Info 'SQL Server のコンテナを起動してから、やり直して下さい（LocalServicesOnDocker の CHEATSHEET.md）。'
    exit 1
}

# 2. リソース サーバ ----------------------------------------------------------
Write-Step "2. リソース サーバ（$rsUrl）"
if (Test-Api "$rsUrl/api/products/test")
{
    Write-Ok '既に動いています。'
}
elseif (Test-Api "$rsUrl/api/batchupdate/test")
{
    Write-Ng '動いていますが、古い版です（api/products がありません）。'
    Write-Info 'リソース サーバのウィンドウを Ctrl+C で止めてから、やり直して下さい。'
    exit 1
}
elseif ($NoResourceServer)
{
    Write-Ng '動いていません（-NoResourceServer なので、起動しません）。'
    exit 1
}
else
{
    $dll = Join-Path $rsDir '..\..\..\..\Frameworks\Infrastructure\Build_netcore100\net10.0\OpenTouryo.Framework.dll'
    $ws = Join-Path $rsDir '..\..\..\Legacy\WS_sample\Build\net10.0\WSServer_sample.dll'
    if (-not (Test-Path $dll) -or -not (Test-Path $ws))
    {
        Write-Ng 'リソース サーバが参照する DLL がありません。'
        Write-Info '先に root\programs で 1_BuildAll.ps1 を実行して下さい（基盤と WSServer_sample を建てる）。'
        exit 1
    }

    Write-Info '別のウィンドウで起動します（止めるのは、そのウィンドウで Ctrl+C）。'
    Write-Info $rsDir
    Start-Process -FilePath 'dotnet' -WorkingDirectory $rsDir `
        -ArgumentList @('run', '--no-launch-profile', '--urls', $rsUrl)

    Write-Info '応答するまで待ちます（初回はビルドで 1 分ほどかかります）...'
    $ready = $false
    for ($i = 0; $i -lt 90; $i++)
    {
        Start-Sleep -Seconds 2
        if (Test-Api "$rsUrl/api/products/test") { $ready = $true; break }
    }

    if ($ready)
    {
        Write-Ok '起動しました。'
    }
    else
    {
        Write-Ng '3 分待っても応答しません。リソース サーバのウィンドウのエラーを見て下さい。'
        Write-Info '開発用の証明書を信頼していないと、https に接続できません（dotnet dev-certs https --trust）。'
        exit 1
    }
}

# 3. App_Flutter --------------------------------------------------------------
Write-Step "3. App_Flutter（$appUrl）"
if (Test-Port 'localhost' 5176)
{
    Write-Ng '5176 番は既に使われています。もう一方の App_Flutter を止めてから、やり直して下さい。'
    exit 1
}

Write-Info "起動します（初回はビルドに 1、2 分）。「is being served at $appUrl」と出たら、ブラウザで開いて下さい。"
Write-Info '  Suppliers : 表編集（読み込む → 編集・行を追加・削除 → 更新する）'
Write-Info '  Shippers  : CRUD（新規・編集・削除。2 つのタブで同じ行を開くと、楽観排他を確かめられる）'
Write-Info '  Products  : 表編集（SupplierID・CategoryID をドロップダウンで選ぶ。選択肢のマスタは更新しない）'
Write-Info '確かめ方の詳細は README.md の 3 節です。DB を書き換えるので、足した行は最後に削除して下さい。'
Write-Info '止めるのは q か Ctrl+C です（リソース サーバは別のウィンドウなので、そちらも止めて下さい）。'
Write-Host ''

if (-not (Get-Command flutter -ErrorAction SilentlyContinue))
{
    Write-Ng 'flutter コマンドがありません。Flutter の SDK を入れ、bin を PATH に足して下さい（README.md 1 節）。'
    exit 1
}

Push-Location $PSScriptRoot
try
{
    # release で動かす：debug（DDC）は、読み込むファイルが多く、画面が出るまで遅い
    # flutter は flutter.bat なので、& で呼ぶ（終了コードも受けられる）
    & flutter pub get
    if ($LASTEXITCODE -ne 0)
    {
        Write-Ng 'flutter pub get に失敗しました。'
        exit 1
    }

    & flutter run -d web-server --release --web-port 5176 --web-hostname localhost
    exit $LASTEXITCODE
}
finally
{
    Pop-Location
}