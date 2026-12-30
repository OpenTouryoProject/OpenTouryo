<#
.SYNOPSIS
    SPA のサインインを、MPAS のスタブ（か Keycloak）とヘッドレス ブラウザで通す E2E。
    Open棟梁 の部品を使わない SpRp_React2・SpRp_Blazor2（#762）と、Open棟梁 の形の SpRp_React・SpRp_Blazor（#752）。

.DESCRIPTION
    ＜何を確かめるか＞
      **Open棟梁 の部品を使わない実装を相手に、MPAS が相互運用できるか**を、ブラウザ（Playwright）で確かめる。
      SPA はトークンをブラウザの中で扱うので、HttpClient の E2E では辿れない（CORS・sessionStorage・画面のスクリプト）。
      **ライブラリの既定のまま**（認可コード ＋ PKCE（S256）、id_token の検証）で通す。

      | SPA | ライブラリ | URL |
      |---|---|---|
      | SpRp_React2 | oidc-client-ts | http://localhost:5177 |
      | SpRp_Blazor2 | Blazor 標準の認証（Microsoft.AspNetCore.Components.WebAssembly.Authentication） | http://localhost:5178 |
      | SpRp_React | Open棟梁 の形の部品（サンプルの中の src/touryo。#752） | http://localhost:5173 |
      | SpRp_Blazor | Open棟梁 の形の部品（サンプルの中の Touryo/。#752） | http://localhost:5173（SpRp_React と同じ戻り先なので、順に動かす） |

      | ケース | 確かめること |
      |---|---|
      | 対照：サインインの前 | SIGNED_OUT |
      | 対照：トークン無しで API を呼ぶ | リソース サーバの UserName が「未認証」（#843） |
      | サインイン（認可コード ＋ PKCE） | IdP の画面を通って戻り、SIGNED_IN。クレームに sub・email（UserInfo）、access_token がある |
      | 再読み込み | SIGNED_IN のまま（利用者を sessionStorage に持つ） |
      | API を Bearer で呼ぶ | 下の SpRp_React・SpRp_Blazor と同じ（#843） |
      | トークンの更新（refresh_token） | 公開クライアントの更新（RFC 6749 6。クライアント認証を求めない）を、IdP が受ける（MPAS は MultiPurposeAuthSite#506 で受けるようになった）。access_token が入れ替わる。**SpRp_Blazor2 は回さない**（更新をアプリから明示する口が無い。OK と数えない。#843） |
      | API を Bearer で呼ぶ（更新した access_token） | 新しい access_token を送り、受け付けられる（SpRp_React2 だけ。#843） |
      | ログアウト（RP-Initiated Logout） | end_session から戻り SIGNED_OUT。もう一度サインインすると、IdP がログインを求める |
      | 対照：認可要求の state を書き換える | ライブラリが断り、トークン要求を送らない（SpRp_Blazor2 は、戻り先に留まって何もしない） |
      | 対照：認可要求の code_challenge を書き換える | トークン要求を IdP が断る（400。code_verifier と合わない。ブラウザが受けた応答で見る） |

      **SpRp_React・SpRp_Blazor（#752）は、確かめることが違う**（サンプルの部品は Hybrid を持つ。RP-Initiated Logout は #843 で足した）：

      | ケース | 確かめること |
      |---|---|
      | 対照：サインインの前 | SIGNED_OUT |
      | 対照：トークン無しで API を呼ぶ | リソース サーバの UserName が「未認証」 |
      | サインイン（認可コード ＋ PKCE） | IdP の画面を通って戻り、SIGNED_IN。sub・email（UserInfo）、access_token がある |
      | 再読み込み | SIGNED_IN のまま |
      | API を Bearer で呼ぶ | リソース サーバ（ASPNETWebService の api/json/claims）が Bearer を受け付け、UserName が sub と同じ。送った Bearer の指紋が画面の access_token と同じ |
      | トークンの更新（refresh_token） | 秘密を持たないクライアントの更新（RFC 6749 6）で、access_token が入れ替わる（指紋が変わる）。更新の応答の id_token は、sub がサインインのときと同じか（OpenID Connect Core 1.0 12.2） |
      | API を Bearer で呼ぶ（更新した access_token） | 新しい access_token を送り、受け付けられる |
      | サインアウト（アプリだけ） | SIGNED_OUT。再読み込みしても SIGNED_OUT（IdP のセッションは残る） |
      | サインイン（Hybrid : code id_token） | SIGNED_IN（認可応答の id_token の署名・c_hash を部品が確かめる。IdP のセッションが残るので、ログインは求められない） |
      | API を Bearer で呼ぶ（Hybrid） | 同上（client_id は SPA_Hybrid） |
      | トークンの更新（Hybrid）・その後の呼び出し | 同上（更新に使う client_id は、サインインに使った SPA_Hybrid） |
      | ログアウト（RP-Initiated Logout） | 上と同じ（logout のボタン。id_token_hint・client_id（SPA_Hybrid）・post_logout_redirect_uri を送る。#843） |
      | 対照（state・code_challenge） | 上と同じ |

      **リソース サーバ（CS\Samples4NetCore\Backend\ASPNETWebService）は、このスクリプトが起動し、終わったら止める**（SpRp_React・SpRp_Blazor を回すとき）。
      -Idp KCK なら、Bearer を確かめる発行者と鍵（appSettings の SpRp_Issuer・SpRp_JwkSetUri）を、環境変数で Keycloak に替える。

      **IdP を Keycloak にする（-Idp KCK）**：SPA の IdP の URL を、ビルド・起動のときに差し替える（SpRp_React2 は npm run build -- --mode kck で .env.kck、
      SpRp_Blazor2 は環境名 KCK でビルドして wwwroot/appsettings.KCK.json。.NET 10 は環境名をビルドで決める）。クライアントは ..\container\KCK\realm\sprp-realm.json
      SpRp_React・SpRp_Blazor も同じ形（.env.kck・wwwroot/appsettings.KCK.json。口の URL ごとに替える）

      ケースの中身とブラウザの操作は BrowserE2E の SpaRunner.cs（spa のコマンド）。このスクリプトは、SPA のビルド・起動・停止と、結果の表を受け持つ。

    ＜前提（このスクリプトは起動しない）＞
      | 前提 | 確かめ方 |
      |---|---|
      | MPAS のスタブ | **SpRp_React2・SpRp_Blazor2・SPA_Hybrid のクライアントを登録して起動する**（..\container\Stub\StubCompose.ps1。既定で Samples4SpRp.stub.json を渡す）。-Idp KCK なら Keycloak（..\container\KCK\KckCompose.ps1） |
      | node_modules（SpRp_React2・SpRp_React） | JS\Samples4SpRp\SpRp_React2・SpRp_React で npm ci（StartUp.bat が行う） |
      | ポート 5177・5178・5173 | 空いている（IdP に登録した戻り先の URL で動かす） |
      | リソース サーバ（SpRp_React・SpRp_Blazor） | **ポート 44335 が空いている**（このスクリプトが起動する）。参照する DLL があること（root\programs で 1_BuildAll.ps1。基盤と WSServer_sample）。開発用の HTTPS の証明書（dotnet dev-certs https） |

    ＜Linux の上で回す（#764。CI の linux-stub・linux-kck）＞
      **リソース サーバの設定の C:/root/... を、このリポジトリの root/... に読み替える**（ほかの E2E と同じく、Idp.ps1 の Get-E2EPathConfig で環境変数に渡す）。
      **外部のコマンド（dotnet・node）に渡すパスは / で区切る。**
      CI は、リソース サーバをビルドのジョブ（Windows）で作って渡すので、-UseBuiltResourceServer でビルドを省く（基盤の DLL を Linux に渡さない）。
      結果は -OutputDir の e2e_Spa2E2E.json にも書く（CompareIdpE2E.ps1 で IdP どうしを比べる。#726）。

.PARAMETER App
    React2 / Blazor2 / React / Blazor / All（既定。4 つとも）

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

.PARAMETER KeyRotation
    鍵の入れ替え（#752）。SpRp_React のケースを、スタブを新しい署名の鍵で起こし直す前と後で回し（リソース サーバは動かしたまま）、
    後の access_token の kid が新しい JWK Set のものに替わったかを見る。-Idp Stub だけ。終われば元の鍵で起こし直す（..\README.md 4.7 節）

.PARAMETER UseBuiltResourceServer
    リソース サーバをビルドせず、ビルドしてある出力（CS\Samples4NetCore\Backend\ASPNETWebService\ASPNETWebService\bin\Debug\net10.0）を使う（#764。CI の Linux のジョブ）。
    参照する DLL（基盤・WSServer_sample）の確かめも省く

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
     2026/12/10  玄人 幸道         Open棟梁 の形の SpRp_React・SpRp_Blazor を足した。リソース サーバを起動・停止する（#752）
     2026/12/10  玄人 幸道         SpRp_React・SpRp_Blazor のトークンの更新と、更新した access_token での呼び出しを足した（#752）
     2026/12/10  玄人 幸道         鍵の入れ替え（-KeyRotation。リソース サーバを動かしたまま、SpRp_React で前後を見る）を足した（#752）
     2026/12/20  玄人 幸道         Linux の上で回せるようにした（パスの区切り・リソース サーバの設定の読み替え・静的 Web 資産の目録を読ませない）。-UseBuiltResourceServer と、結果の JSON を足した（#764）
     2026/12/20  玄人 幸道         SpRp_React2・SpRp_Blazor2 も、リソース サーバを呼ぶ（Api を true に）。SpRp_Blazor2 は更新のケースを回さない（#843）
     2026/12/20  玄人 幸道         SpRp_React・SpRp_Blazor の、ログアウト（RP-Initiated Logout）のケースを、説明の表に足した（#843）
     2026/12/30  玄人 幸道         リソース サーバに渡した環境変数のうち、無かったものを Remove-Item で消す（PowerShell 7 で空の値が残り、後に起動する SPA に引き継がれた。#869）
#>
param(
    [ValidateSet('React2', 'Blazor2', 'React', 'Blazor', 'All')]
    [string]$App = 'All',
    [ValidateSet('chromium', 'firefox', 'all')]
    [string]$Browser = 'chromium',
    [ValidateSet('Stub', 'KCK')]
    [string]$Idp = 'Stub',
    [string]$MpasRoot,
    [string]$StubAppSettings,
    [string]$OutputDir = (Join-Path ([IO.Path]::GetTempPath()) 'OpenTouryoSpRpSpa2E2E'),
    [switch]$Headed,
    [switch]$KeyRotation,
    [switch]$UseBuiltResourceServer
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
. (Join-Path $here 'StubKeyRotation.ps1')
$idpInfo = Get-E2EIdp $Idp $here

# **外部のコマンド（dotnet・node）に渡すパスは、Linux の上では / で区切る**（PowerShell の Join-Path は \ をそのまま残す。#764）
function ConvertTo-NativePath([string]$path)
{
    if (Test-E2EOnLinux) { return $path -replace '\\', '/' }
    return $path
}

$e2eProj = ConvertTo-NativePath (Join-Path $here 'BrowserE2E\BrowserE2E.csproj')
$e2eDll = ConvertTo-NativePath (Join-Path $here 'BrowserE2E\bin\Debug\net10.0\BrowserE2E.dll')
$npm = $(if (Test-E2EOnLinux) { 'npm' } else { 'npm.cmd' })

# 対象（Kind は BrowserE2E の --kind。Callback は IdP に登録した戻り先。Node は React（npm でビルドし、vite preview で配る）。
#   Api はリソース サーバを呼ぶか（#752）。**SpRp_React と SpRp_Blazor は同じポート（5173）なので、順に動かす**）
$allTargets = @(
    @{ Name = 'React2';  Kind = 'react2';  Port = 5177; Dir = (Join-Path $progRoot 'JS\Samples4SpRp\SpRp_React2');  Callback = '/callback'; Node = $true; Api = $true }
    @{ Name = 'Blazor2'; Kind = 'blazor2'; Port = 5178; Dir = (Join-Path $progRoot 'JS\Samples4SpRp\SpRp_Blazor2'); Callback = '/authentication/login-callback'; Node = $false; Api = $true }
    @{ Name = 'React';   Kind = 'react';   Port = 5173; Dir = (Join-Path $progRoot 'JS\Samples4SpRp\SpRp_React');   Callback = '/RedirectEndpoint'; Node = $true; Api = $true }
    @{ Name = 'Blazor';  Kind = 'blazor';  Port = 5173; Dir = (Join-Path $progRoot 'JS\Samples4SpRp\SpRp_Blazor');  Callback = '/RedirectEndpoint'; Node = $false; Api = $true }
)
foreach ($t in $allTargets) { $t.Dir = ConvertTo-NativePath $t.Dir }
$targets = @($allTargets | Where-Object { $App -eq 'All' -or $_.Name -eq $App })
# **-KeyRotation は SpRp_React だけ**（リソース サーバを動かしたまま、スタブの鍵を入れ替える。#752）
if ($KeyRotation -and $App -eq 'All') { $targets = @($allTargets | Where-Object { $_.Name -eq 'React' }) }
$needApi = @($targets | Where-Object { $_.Api }).Count -gt 0

# リソース サーバ（#752。SpRp_React・SpRp_Blazor が Bearer で呼ぶ）
$rsUrl = 'https://localhost:44335'
$rsPort = 44335
$rsDir = ConvertTo-NativePath (Join-Path $progRoot 'CS\Samples4NetCore\Backend\ASPNETWebService\ASPNETWebService')
$rsDll = ConvertTo-NativePath (Join-Path $rsDir 'bin\Debug\net10.0\ASPNETWebService.dll')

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
        if ($t.Node)
        {
            # 型の検査（tsc -b）と、vite build。**Keycloak なら mode kck**（.env.kck。SpRp_React2 は VITE_SPRP_AUTHORITY、SpRp_React は口の URL）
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
    if ($t.Node)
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

# リソース サーバの起動（#752。プロセスを返す）。**Keycloak なら、Bearer を確かめる発行者と鍵を環境変数で替える**
#   （ASP.NET Core の設定は、環境変数（appSettings__キー）が appsettings.json より優先する）。
#   5.1 の Start-Process には -Environment が無いので、このプロセスの環境変数に置いて引き継がせ、起動したら戻す
function Start-ResourceServer
{
    $log = Join-Path $OutputDir 'app_ResourceServer.log'
    $hidden = Get-E2EHiddenWindow
    $vars = @{ ASPNETCORE_ENVIRONMENT = 'Development' }
    #   **Linux の上では、設定の C:/root/... も、このリポジトリの root/... に差し替える**（Idp.ps1 の Get-E2EPathConfig。#764）
    $pathConfig = Get-E2EPathConfig (Join-Path $rsDir 'appsettings.json') $here
    foreach ($k in $pathConfig.Keys) { $vars["appSettings__$k"] = $pathConfig[$k] }
    #   **Linux の上では、静的 Web 資産の目録（ASPNETWebService.staticwebassets.runtime.json）を読ませない**（#764）。
    #   Development では ASP.NET Core が目録を読み、Windows でビルドした目録の C:\... は Linux で絶対パスにならず、起動で落ちる
    #   （ArgumentException：The path must be absolute）。無いファイルを指せば、目録が無いものとして読まない（リソース サーバは静的な資産を配らない）
    if (Test-E2EOnLinux) { $vars['ASPNETCORE_STATICWEBASSETS'] = Join-Path $OutputDir 'no-staticwebassets.runtime.json' }
    if ($Idp -eq 'KCK')
    {
        $vars['appSettings__SpRp_Issuer'] = $idpInfo.Issuer
        $vars['appSettings__SpRp_JwkSetUri'] = $idpInfo.WebConfig['SpRp_JwkSetUri']
    }
    $saved = @{}
    foreach ($k in $vars.Keys) { $saved[$k] = [Environment]::GetEnvironmentVariable($k); [Environment]::SetEnvironmentVariable($k, $vars[$k]) }
    try
    {
        return Start-Process 'dotnet' -ArgumentList "`"$rsDll`" --urls $rsUrl" -PassThru @hidden `
            -WorkingDirectory $rsDir -RedirectStandardOutput $log -RedirectStandardError "$log.err"
    }
    finally
    {
        #   **無かった変数は Remove-Item で消す**（PowerShell 7 は SetEnvironmentVariable(<名前>, $null) の $null を空の文字列にして渡し、
        #   変数が空の値で残る。後から起動する SPA に、資源サーバ用の変数が空の値で引き継がれる。5.1 では消える。#744・#869）
        foreach ($k in $saved.Keys)
        {
            if ($null -eq $saved[$k]) { Remove-Item "Env:$k" -ErrorAction SilentlyContinue }
            else { [Environment]::SetEnvironmentVariable($k, $saved[$k]) }
        }
    }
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
    if ($t.Node -and -not (Test-Path (Join-Path $t.Dir 'node_modules\vite\bin\vite.js'))) { $lack += "node_modules がありません（$($t.Dir) で npm ci。StartUp.bat が行う）" }
}

# リソース サーバ（#752）：ポートが空いていて、参照する DLL がある（ビルドはこのスクリプトが行う）
if ($needApi)
{
    if (Test-PortInUse $rsPort) { $lack += "ポート $rsPort が使用中（リソース サーバを別に動かしていないか。このスクリプトが起動する）" }
    if ($UseBuiltResourceServer)
    {
        # **ビルドしてある出力を使う**（#764。CI の Linux のジョブは、ビルドのジョブから受け取る）
        if (-not (Test-Path $rsDll)) { $lack += "リソース サーバがビルドされていません（$rsDll。-UseBuiltResourceServer を外せば、このスクリプトがビルドする）" }
    }
    else
    {
        $fxDll = Join-Path $progRoot 'CS\Frameworks\Infrastructure\Build_netcore100\net10.0\OpenTouryo.Framework.dll'
        $wsDll = Join-Path $progRoot 'CS\Samples4NetCore\Legacy\WS_sample\Build\net10.0\WSServer_sample.dll'
        if (-not (Test-Path $fxDll) -or -not (Test-Path $wsDll)) { $lack += "リソース サーバが参照する DLL がありません（root\programs で 1_BuildAll.ps1。基盤と WSServer_sample）" }
    }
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

if ($KeyRotation)
{
    if ($Idp -ne 'Stub') { $lack += '-KeyRotation は、-Idp Stub だけ（スタブを起こし直す）' }
    # **Open棟梁 の形の SPA だけ**（#752 で確かめた形。SpRp_React2・SpRp_Blazor2 もリソース サーバを呼ぶようになったが（#843）、入れ替えの前後は回していない）
    if (@($targets | Where-Object { $_.Kind -notin @('react', 'blazor') }).Count -gt 0) { $lack += '-KeyRotation は、-App React か Blazor（Open棟梁 の形の SPA）' }
    $resourceSource = Get-StubResourceSource $MpasRoot
    $lack += @(Test-StubRotationResource $resourceSource)
}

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
# リソース サーバ（#752。どの SPA も呼ぶ。SpRp_React2・SpRp_Blazor2 は #843）
# ------------------------------------------------------------------
$rsProc = $null
if ($needApi)
{
    Write-Output ''
    Write-Output "=== リソース サーバ（$rsUrl。Bearer の発行者は $($idpInfo.Name)） ==="
    if (-not $UseBuiltResourceServer)
    {
        & dotnet build $rsDir -c Debug --nologo -v q *> (Join-Path $OutputDir 'build_ResourceServer.log')
        if ($LASTEXITCODE -ne 0) { Write-Output "  NG  ビルドできません（$(Join-Path $OutputDir 'build_ResourceServer.log')）"; exit 2 }
    }
    $rsProc = Start-ResourceServer
    $up = $false
    for ($i = 0; $i -lt 60; $i++)
    {
        if ((Get-Status "$rsUrl/api/json/claims") -eq 200) { $up = $true; break }
        Start-Sleep -Seconds 1
    }
    if (-not $up)
    {
        Stop-Spa $rsProc
        Write-Output "  NG  起動しない（ログ : $(Join-Path $OutputDir 'app_ResourceServer.log')）"
        exit 2
    }
    Write-Output '  OK  起動した'
}

# ------------------------------------------------------------------
# 実行
# ------------------------------------------------------------------
$rows = @()
# **-KeyRotation なら、同じケースを、鍵の入れ替えの前と後で 2 回回す**（#752。リソース サーバは動かしたまま）
$phases = $(if ($KeyRotation) { @('前', '後') } else { @('') })
$rotatedStub = $false
$newKids = @()
try {
foreach ($phase in $phases)
{
if ($phase -eq '後')
{
    Write-Output ''
    Write-Output '=== 鍵の入れ替え（スタブを新しい署名の鍵で起こし直す。リソース サーバは動かしたまま） ==='
    $rotated = Join-Path $OutputDir 'rotated-resource'
    $newKids = @(New-RotatedResource $resourceSource $rotated)
    $rotatedStub = $true
    if (-not (Restart-Stub $here $idpInfo.Discovery $rotated (Join-Path $OutputDir 'stub_KeyRotation_rotated')))
    {
        $rows += [pscustomobject]@{ 対象 = '鍵の入れ替え'; ブラウザ = '-'; ケース = '-'; 結果 = 'NG'; 内容 = "スタブが新しい鍵で起動しない（ログ : $OutputDir\stub_KeyRotation_rotated.*）" }
        Write-Output '  NG  スタブが新しい鍵で起動しない'
        break
    }
    Write-Output "  OK  新しい JWK Set の kid : $($newKids -join '・')"
}
foreach ($t in $targets)
{
    $appBase = Get-AppBase $t
    $label = $(if ($phase) { "$($t.Name)（入れ替えの$phase）" } else { $t.Name })
    Write-Output ''
    Write-Output "=== SpRp_$label（$appBase。IdP は $($idpInfo.Base)） ==="

    $problem = Invoke-Build $t
    if ($problem)
    {
        $rows += [pscustomobject]@{ 対象 = $label; ブラウザ = '-'; ケース = '-'; 結果 = 'NG'; 内容 = $problem }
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
            $rows += [pscustomobject]@{ 対象 = $label; ブラウザ = '-'; ケース = '-'; 結果 = 'NG'; 内容 = "起動しない（ログ : $OutputDir）" }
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
                $rows += [pscustomobject]@{ 対象 = $label; ブラウザ = $f[1]; ケース = $f[2]; 結果 = $f[3]; 内容 = $f[4] }
                Write-Output ("  {0,-4}{1,-10}{2}  {3}" -f $f[3], $f[1], $f[2], $f[4])
            }
            else
            {
                Write-Output "  $line"
            }
        }
        if ($count -eq 0)
        {
            $rows += [pscustomobject]@{ 対象 = $label; ブラウザ = '-'; ケース = '-'; 結果 = 'NG'; 内容 = "BrowserE2E が結果を返さない（終了コード $e2eExit）" }
            Write-Output "  NG  BrowserE2E が結果を返さない（終了コード $e2eExit）"
        }
    }
    catch
    {
        $rows += [pscustomobject]@{ 対象 = $label; ブラウザ = '-'; ケース = '-'; 結果 = 'NG'; 内容 = $_.Exception.Message }
        Write-Output "  NG  $($_.Exception.Message)"
    }
    finally
    {
        Stop-Spa $proc
    }
}
}
}
finally
{
    # リソース サーバを止める（#752）
    Stop-Spa $rsProc
    # **スタブを元の鍵で起こし直す**（後の E2E が、元の鍵の前提で動くため）
    if ($rotatedStub)
    {
        if (-not (Restart-Stub $here $idpInfo.Discovery '' (Join-Path $OutputDir 'stub_KeyRotation_restored')))
        {
            $rows += [pscustomobject]@{ 対象 = '鍵の入れ替え'; ブラウザ = '-'; ケース = 'スタブを元の鍵に戻す'; 結果 = 'NG'; 内容 = "スタブが起動しない（ログ : $OutputDir\stub_KeyRotation_restored.*）" }
        }
    }
}

# **入れ替えの後の access_token が、新しい鍵で署名されていたこと**（リソース サーバが jwks_uri を読み直して受けた。#752）
if ($KeyRotation -and $newKids.Count -gt 0)
{
    $kidOf = {
        param($ph)
        $r = @($rows | Where-Object { $_.対象 -like "*（入れ替えの$ph）" -and $_.ケース -eq 'API を Bearer で呼ぶ' -and $_.結果 -eq 'OK' } | Select-Object -First 1)
        if ($r.Count -eq 0) { return $null }
        $m = [regex]::Match([string]$r[0].内容, 'kid ([^）\s]+)')
        if ($m.Success) { return $m.Groups[1].Value }
        return $null
    }
    $kidBefore = & $kidOf '前'
    $kidAfter = & $kidOf '後'
    $detail = "前 $kidBefore → 後 $kidAfter"
    $ok = $kidBefore -and $kidAfter -and $kidBefore -ne $kidAfter -and ($newKids -contains $kidAfter)
    if (-not $ok) { $detail += "（入れ替わっていないか、新しい JWK Set に無い。新しい kid : $($newKids -join '・')）" }
    $rows += [pscustomobject]@{ 対象 = '鍵の入れ替え'; ブラウザ = '-'; ケース = 'access_token の kid'; 結果 = $(if ($ok) { 'OK' } else { 'NG' }); 内容 = $detail }
    Write-Output ''
    Write-Output ("  {0,-4}鍵の入れ替え  access_token の kid  {1}" -f $(if ($ok) { 'OK' } else { 'NG' }), $detail)
}


Write-Output ''
Write-Output '================ サマリ ================'
Write-Output ''
Write-SummaryTable $rows

# **結果を JSON で残す**（IdP どうしを CompareIdpE2E.ps1 で比べる。#764）
Write-Output ''
Write-E2EResult $rows 'Spa2E2E' $Idp $OutputDir $PSBoundParameters

$ngCount = @($rows | Where-Object { $_.結果 -ne 'OK' }).Count
Write-Output ''
if ($ngCount -eq 0 -and $rows.Count -gt 0)
{
    Write-Output "  すべて OK（$($rows.Count) 件）"
    exit 0
}
Write-Output "  NG $ngCount 件 / $($rows.Count) 件（ログ・画面 : $OutputDir）"
exit 1
