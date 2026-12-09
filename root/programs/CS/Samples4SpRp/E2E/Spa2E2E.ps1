<#
.SYNOPSIS
    SpRp_React2（Open棟梁 の部品を使わない SPA。oidc-client-ts）のサインインを、MPAS のスタブとヘッドレス ブラウザで通す E2E（#762）。

.DESCRIPTION
    ＜何を確かめるか＞
      **Open棟梁 の部品を使わない実装（oidc-client-ts）を相手に、MPAS が相互運用できるか**を、ブラウザ（Playwright）で確かめる。
      SPA はトークンをブラウザの中で扱うので、HttpClient の E2E では辿れない（CORS・sessionStorage・画面のスクリプト）。
      **ライブラリの既定のまま**（認可コード ＋ PKCE（S256）、応答は query、id_token の検証）で通す。

      | ケース | 確かめること |
      |---|---|
      | 対照：サインインの前 | SIGNED_OUT |
      | サインイン（認可コード ＋ PKCE） | IdP の画面を通って戻り、SIGNED_IN。クレームに sub・email（UserInfo）、access_token がある |
      | 再読み込み | SIGNED_IN のまま（利用者を sessionStorage に持つ） |
      | トークンの更新（既知の不適合） | **MPAS が断る**（refresh_token のグラントにクライアント認証を求める。公開クライアントは更新できない。MultiPurposeAuthSite#506）。受けるようになれば NG になって気付ける |
      | ログアウト（RP-Initiated Logout） | end_session から戻り SIGNED_OUT。もう一度サインインすると、IdP がログインを求める |
      | 対照：認可要求の state を書き換える | ライブラリが断る（保存した state と合わない） |
      | 対照：認可要求の code_challenge を書き換える | トークン要求を MPAS が断る（code_verifier と合わない） |

      ケースの中身とブラウザの操作は BrowserE2E の SpaRunner.cs（spa のコマンド）。このスクリプトは、SPA のビルド・起動・停止と、結果の表を受け持つ。

    ＜前提（このスクリプトは起動しない）＞
      | 前提 | 確かめ方 |
      |---|---|
      | MPAS のスタブ | **SpRp_React2 のクライアントを登録して起動する**（..\container\Stub\StubCompose.ps1。既定で Samples4SpRp.stub.json を渡す） |
      | node_modules | JS\Samples4SpRp\SpRp_React2 で npm ci（StartUp.bat が行う） |
      | ポート 5177 | 空いている（IdP に登録した戻り先の URL で動かす） |
      | リソース サーバ | 要らない（呼び出しのボタンは、手で確かめるときのもの） |

.PARAMETER Browser
    chromium（既定）/ firefox / all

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
    .\Spa2E2E.ps1 -Browser all

.NOTES
    終了コード : 0 = すべて OK、1 = NG あり、2 = 前提が足りない

    作成者          ：玄人 幸道
    更新履歴        ：
     2026/12/09  玄人 幸道         新規作成（#762）
#>
param(
    [ValidateSet('chromium', 'firefox', 'all')]
    [string]$Browser = 'chromium',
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
$idpInfo = Get-E2EIdp 'Stub' $here

$appPort = 5177
$appBase = "http://localhost:$appPort"
$appDir = (Resolve-Path (Join-Path $progRoot 'JS\Samples4SpRp\SpRp_React2')).Path
$e2eProj = Join-Path $here 'BrowserE2E\BrowserE2E.csproj'
$e2eDll = Join-Path $here 'BrowserE2E\bin\Debug\net10.0\BrowserE2E.dll'
$npm = $(if (Test-E2EOnLinux) { 'npm' } else { 'npm.cmd' })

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

# ------------------------------------------------------------------
# 前提
# ------------------------------------------------------------------
Write-Output '=== 前提 ==='
$lack = @()

if ((Get-Status $idpInfo.Discovery) -ne 200) { $lack += "$($idpInfo.Name) が応答しません（$($idpInfo.Discovery)。$($idpInfo.StartHint)）" }

# **戻り先の登録はファイルを見るだけ**（動いているスタブが、その設定で起動したかは見ない）
$regFile = Join-Path $here '..\container\Stub\Samples4SpRp.stub.json'
$regText = $(if (Test-Path $regFile) { [IO.File]::ReadAllText($regFile) } else { '' })
if (-not $regText.Contains("$appBase/callback")) { $lack += "$appBase/callback の戻り先が登録されていません（$regFile）" }

# **テスト利用者のパスワード**：スタブの土台の appsettings.json の TestUserPWD（BrowserLoginE2E.ps1 と同じ）
$password = $null
$pwdFile = $StubAppSettings
if ([string]::IsNullOrEmpty($pwdFile))
{
    . (Join-Path $progRoot '..\files\tools\PowerShell\RepoPaths\RepoPath.ps1')
    $MpasRoot = Resolve-RepoPath -Variable OT_MPAS_PATH -Argument $MpasRoot -ArgumentName '-MpasRoot'
    $pwdFile = $(if ($MpasRoot) { Join-Path $MpasRoot 'root\programs\MultiPurposeAuthSiteCore\MultiPurposeAuthSiteCore\appsettings.json' } else { '' })
}
if ($pwdFile -and (Test-Path $pwdFile))
{
    $m = [regex]::Match([IO.File]::ReadAllText($pwdFile), '"TestUserPWD"\s*:\s*"([^"]*)"')
    if ($m.Success) { $password = $m.Groups[1].Value }
}
if (-not $password) { $lack += "テスト利用者のパスワードを読めません（$pwdFile。-MpasRoot か -StubAppSettings で場所を指定する）" }

if (-not (Test-Path (Join-Path $appDir 'node_modules\vite\bin\vite.js'))) { $lack += "node_modules がありません（$appDir で npm ci。StartUp.bat が行う）" }
if (Test-PortInUse $appPort) { $lack += "ポート $appPort が使用中（StartUp.bat で動かしていないか）" }

if ($lack.Count -gt 0)
{
    foreach ($l in $lack) { Write-Output "  NG  $l" }
    exit 2
}
Write-Output '  OK  スタブ・登録・パスワード・node_modules・ポート'

# ------------------------------------------------------------------
# SPA と BrowserE2E のビルド、ブラウザ本体
# ------------------------------------------------------------------
Write-Output ''
Write-Output '=== ビルド ==='
Push-Location $appDir
try
{
    # 型の検査（tsc -b）と、vite build
    & $npm run build *> (Join-Path $OutputDir 'build.log')
    $buildExit = $LASTEXITCODE
}
finally { Pop-Location }
if ($buildExit -ne 0) { Write-Output "  NG  SpRp_React2 をビルドできません（$(Join-Path $OutputDir 'build.log')）"; exit 2 }
Write-Output '  OK  SpRp_React2'

& dotnet build $e2eProj -c Debug --nologo -v q | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Output "  NG  ビルドできません（dotnet build $e2eProj）"; exit 2 }
Write-Output '  OK  BrowserE2E'

# **在れば何もしない。** 初回は数百 MB を取りに行く
& dotnet $e2eDll install --browser $Browser | Out-Null
if ($LASTEXITCODE -ne 0) { Write-Output "  NG  ブラウザ本体を取得できません（dotnet $e2eDll install --browser $Browser）"; exit 2 }
Write-Output "  OK  ブラウザ本体（$Browser）"

# ------------------------------------------------------------------
# 実行
# ------------------------------------------------------------------
$rows = @()
$proc = $null
Write-Output ''
Write-Output "=== SpRp_React2（$appBase。IdP は $($idpInfo.Base)） ==="
try
{
    # **ビルドした dist を vite preview で配る**（開発サーバより速く、ビルドの結果を確かめられる）。
    #   **node を直に起こす**（npm.cmd を経ると、止めるときに子の node が残る）。ポートは vite.config.ts（strictPort）
    $log = Join-Path $OutputDir 'preview.log'
    $hidden = Get-E2EHiddenWindow
    $proc = Start-Process 'node' -ArgumentList 'node_modules/vite/bin/vite.js', 'preview' -PassThru @hidden `
        -WorkingDirectory $appDir -RedirectStandardOutput $log -RedirectStandardError "$log.err"
    $up = $false
    for ($i = 0; $i -lt 30; $i++)
    {
        if ((Get-Status "$appBase/") -eq 200) { $up = $true; break }
        Start-Sleep -Seconds 1
    }

    if (-not $up)
    {
        $rows += [pscustomobject]@{ ブラウザ = '-'; ケース = '-'; 結果 = 'NG'; 内容 = "起動しない（ログ : $log）" }
        Write-Output '  NG  起動しない'
    }
    else
    {
        $e2eArgs = @($e2eDll, 'spa', '--app', $appBase, '--idp', $idpInfo.Base, '--user', $idpInfo.User, '--password', $password,
            '--browser', $Browser, '--out', $OutputDir)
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
                $rows += [pscustomobject]@{ ブラウザ = $f[1]; ケース = $f[2]; 結果 = $f[3]; 内容 = $f[4] }
                Write-Output ("  {0,-4}{1,-10}{2}  {3}" -f $f[3], $f[1], $f[2], $f[4])
            }
            else
            {
                Write-Output "  $line"
            }
        }
        if ($count -eq 0)
        {
            $rows += [pscustomobject]@{ ブラウザ = '-'; ケース = '-'; 結果 = 'NG'; 内容 = "BrowserE2E が結果を返さない（終了コード $e2eExit）" }
            Write-Output "  NG  BrowserE2E が結果を返さない（終了コード $e2eExit）"
        }
    }
}
catch
{
    $rows += [pscustomobject]@{ ブラウザ = '-'; ケース = '-'; 結果 = 'NG'; 内容 = $_.Exception.Message }
    Write-Output "  NG  $($_.Exception.Message)"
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
