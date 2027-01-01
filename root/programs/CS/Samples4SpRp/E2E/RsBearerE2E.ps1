<#
.SYNOPSIS
    資源サーバ（ASPNETWebService）を、IdP（MPAS のスタブか Keycloak）が出したトークンを Bearer に付けて呼ぶ E2E（SpRp → IdP → RS。#844）。

.DESCRIPTION
    ＜何を確かめるか＞
      **資源サーバ（基盤の Web API。MyBaseAsyncApiController の Bearer）が、IdP の実際のトークンで、受けるものを受け、断るものを断るか。**
      断る側は、単体テスト（Framework.Authentication の AccessToken.Verify）が受け持つ確かめを、通しで見る。
      ブラウザは使わない（HttpClient）。**トークンは、テストのために IdP から直に取る**（ROPC・client credentials。サンプルの書き方としては勧めない）。

      | ケース | トークン | 確かめること |
      |---|---|---|
      | 対照：トークン無し | 付けない | UserName が「未認証」 |
      | 正常：アクセス トークン | SpRp_CLI_Batch の ROPC（利用者 tanaka。scope は openid profile email） | UserName がアクセス トークンの sub、Scopes に要求した範囲（profile・email）がある（RFC 9068 2.2.3 の scope を読む。#838） |
      | 正常：クライアントだけのトークン | SpRp_CLI_Batch の client credentials | UserName が「未認証」（確かめには通るが、sub はクライアントを表すので、利用者の名前にしない。RFC 9700 4.15.1。見分け方は設定 OAuth2AndOidcTokenKindRule。#851） |
      | 対照：署名を書き換える | 上のアクセス トークンの署名の 1 文字を替える | UserName が「未認証」（RFC 7515 5.2） |
      | 対照：ID トークンを送る | 上の ROPC の応答の id_token（aud は同じ client_id。typ は JWT） | UserName が「未認証」（typ が at+jwt でない。RFC 9068 4。設定 OAuth2AndOidcRequireAtJwt。#805） |
      | 対照：一覧に無いクライアント | SpRp_RS_Outsider の client credentials（aud はその client_id） | UserName が「未認証」（aud が OAuth2AndOidcClientIDs に無い。RFC 9068 4。#655） |

      **資源サーバは、確かめに通らないトークンも通し、UserName を「未認証」にする**（コントローラの属性が None | Bearer。#844 で、このままにすると決めた）。
      なので、断ったかは状態コードではなく UserName で見る。**期限の切れたトークンは見ない**（待つか IdP の設定を替えることになる。単体テストが受け持つ。#803）。

      **部品を直に使う口（api/resource/claims。Controllers/ResourceController.cs。#846）にも、同じトークンを当てる**（対象「ASPNETWebService（直に）」）。
      こちらは、断ると 401 と WWW-Authenticate: Bearer error="invalid_token"（RFC 6750 3.1）を返し、本文の reason に理由（AccessTokenVerifyResult.Reasons）を入れる。
      トークンの種類（利用者か、クライアントだけか）を見分けるので、**クライアントだけのトークンが通るケース**を足した。

      | ケース（直に） | トークン | 確かめること |
      |---|---|---|
      | 対照：トークン無し | 付けない | 401、WWW-Authenticate が Bearer（error を付けない。RFC 6750 3.1） |
      | 正常：アクセス トークン | 上の ROPC のアクセス トークン | 200、Kind が User、userName が sub、Scopes に profile・email |
      | 正常：クライアントだけのトークン | SpRp_CLI_Batch の client credentials | 200、Kind が Client、clientId が SpRp_CLI_Batch（RFC 9700 4.15.1。見分け方は設定 OAuth2AndOidcTokenKindRule） |
      | 対照：署名を書き換える | 上と同じ | 401 invalid_token、reason が InvalidSignature |
      | 対照：ID トークンを送る | 上と同じ | 401 invalid_token、reason が InvalidTyp |
      | 対照：一覧に無いクライアント | 上と同じ | 401 invalid_token、reason が InvalidAudience |

      **資源サーバ（CS\Samples4NetCore\Backend\ASPNETWebService）は、このスクリプトが起動し、終わったら止める**（Spa2E2E.ps1 と同じ形）。
      -Idp KCK なら、Bearer を確かめる発行者と鍵（appSettings の SpRp_Issuer・SpRp_JwkSetUri）を、環境変数で Keycloak に替える。
      トークンの種類の見分け方（OAuth2AndOidcTokenKindRule。基盤の Web API と直に使う口の両方が読む）も、PresenceClaim:client_id に替える
      （Keycloak は client credentials のトークンに client_id を書く。#846・#851）。

      **-TrustedIssuers なら、資源サーバの確かめを、設定 OAuth2AndOidcTrustedIssuers（信頼する認可サーバの組の一覧）に替える**（#855）。
      **組は 2 つ**（#866）：この IdP の組（audiences は SpRp_CLI_Batch だけ）と、**もう一方の IdP の組**（スタブなら Keycloak、Keycloak ならスタブ。
      audiences は SpRp_CLI_Batch と SpRp_RS_Outsider）。値は環境変数で渡す。**もう一方の IdP は動いていなくてよい**
      （部品は、トークンの iss で組を 1 つ選び、その組の jwks_uri からだけ鍵を引く。一覧に無い iss・選ばれない組の鍵は取りに行かない）。
      **組の一覧だけで確かめることを見るため、OAuth2AndOidcClientIDs にも SpRp_RS_Outsider を足す**。
      直に使う口も、設定が在れば、設定を読む AccessToken.Verify（2 引数）で確かめる（#866）。
      **トークンの種類の見分け方は IdP ごとに違う**（スタブは BooleanClaim:urn:mpas:client_token、Keycloak は PresenceClaim:client_id）ので、
      直に使う口には、iss ごとの規則（設定 ResourceTokenKindRules。サンプルだけが読む）を、組ごとに渡す
      （部品は iss で組を選んで基本の確かめをし、iss ごとの追加の判断は呼び出し側が足す。#866）。

      | ケース（-TrustedIssuers で変わる・足すもの） | 確かめること |
      |---|---|
      | 対照：組の取り違え（この IdP の SpRp_RS_Outsider） | もう一方の IdP の組の audiences と OAuth2AndOidcClientIDs には在るが、この IdP の組に無いので、「未認証」・401 InvalidAudience（RFC 7519 4.1.3） |
      | 正常：typ を求めない組 | この IdP の組だけ require_at_jwt を false にして起動し直し（もう一方の組と OAuth2AndOidcRequireAtJwt は true）、この IdP の ID トークンが通る（UserName が sub・200）。typ を求めるかが、iss で選んだ組の値で決まることの対照（この形を勧めるのではない） |
      | 対照：一覧に無い IdP | 組をもう一方の IdP だけにして資源サーバを起動し直し、この IdP のアクセス トークンは「未認証」・401 InvalidIssuer |
    ＜前提＞
      | 前提 | 中身 |
      |---|---|
      | MPAS のスタブ | **Samples4SpRp.stub.json を渡して起動する**（..\container\Stub\StubCompose.ps1 の既定。SpRp_CLI_Batch・SpRp_RS_Outsider と、ROPC を開ける設定） |
      | Keycloak（-Idp KCK） | ..\container\KCK\KckCompose.ps1（realm の SpRp_CLI_Batch・SpRp_RS_Outsider。アクセス トークンの typ を at+jwt にする属性） |
      | テスト利用者のパスワード | スタブは MPAS の appsettings.json の TestUserPWD（-MpasRoot か環境変数 OT_MPAS_PATH）、Keycloak は realm の定義 |
      | 資源サーバ | **ポート 44335 が空いている**。参照する DLL があること（root\programs で 1_BuildAll.ps1） |

.PARAMETER Idp
    Stub（既定。MPAS のスタブ）/ KCK（Keycloak）

.PARAMETER MpasRoot
    MPAS のリポジトリの場所（テスト利用者のパスワードを読む）。省けば環境変数 OT_MPAS_PATH ＞ RepoPaths.csv

.PARAMETER StubAppSettings
    テスト利用者のパスワードを読む appsettings.json（省けば -MpasRoot の下の MultiPurposeAuthSiteCore の appsettings.json）

.PARAMETER OutputDir
    ログと結果の JSON の置き場所

.PARAMETER TrustedIssuers
    資源サーバの確かめを、設定 OAuth2AndOidcTrustedIssuers（組を 2 つ。この IdP と、もう一方の IdP）に替える（#855・#866）

.PARAMETER UseBuiltResourceServer
    資源サーバをビルドせず、ビルドしてある出力（bin\Debug\net10.0）を使う（CI のように、ビルドのジョブが作ったものを使うとき）

.EXAMPLE
    .\RsBearerE2E.ps1

.EXAMPLE
    .\RsBearerE2E.ps1 -Idp KCK

.EXAMPLE
    .\RsBearerE2E.ps1 -Idp KCK -TrustedIssuers

.NOTES
    終了コード : 0 = すべて OK、1 = NG あり、2 = 前提が足りない

    作成者          ：玄人 幸道
    更新履歴        ：
     2026/12/20  玄人 幸道         新規作成（#844）
     2026/12/21  玄人 幸道         部品を直に使う口（api/resource/claims）のケースを足した（#846）
     2026/12/29  玄人 幸道         -TrustedIssuers（資源サーバの確かめを、設定 OAuth2AndOidcTrustedIssuers に替える）を足した（#855）
     2026/12/30  玄人 幸道         -TrustedIssuers の組を 2 つ（この IdP と、もう一方の IdP）にし、組の取り違えと一覧に無い IdP の対照を足した。
                                   typ を求めない組の対照も足した。直に使う口の「一覧に無いクライアント」も回す。
                                   資源サーバを起動し直すため、戻す環境変数の消し方を直した（#866）
     2026/12/30  玄人 幸道         戻す環境変数の消し方を、ほかの E2E（#744）と同じ Remove-Item にそろえた（#869）
#>
param(
    [ValidateSet('Stub', 'KCK')]
    [string]$Idp = 'Stub',
    [string]$MpasRoot,
    [string]$StubAppSettings,
    [string]$OutputDir = (Join-Path ([IO.Path]::GetTempPath()) 'OpenTouryoSpRpRsBearerE2E'),
    [switch]$UseBuiltResourceServer,
    [switch]$TrustedIssuers
)

$ErrorActionPreference = 'Stop'

# パスの既定値は param() に書かない（5.1 の -File で $PSScriptRoot が空になる。11_CODING.md 5 節）
$here = Split-Path -Parent $PSCommandPath
$progRoot = (Resolve-Path (Join-Path $here '..\..\..')).Path   # root\programs（E2E → Samples4SpRp → CS → programs）
. (Join-Path $progRoot '..\files\tools\PowerShell\Verify\SummaryTable.ps1')

# コンソールの出力を UTF-8 に（11_CODING.md 5 節）
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false

New-Item -ItemType Directory -Force $OutputDir | Out-Null

# 5.1（.NET Framework）は既定で TLS 1.2 を使わないことがある
[Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
Add-Type -AssemblyName System.Net.Http

. (Join-Path $here 'Idp.ps1')
$idpInfo = Get-E2EIdp $Idp $here
#   -TrustedIssuers の、もう一方の IdP（動いていなくてよい。#866）
$otherInfo = Get-E2EIdp $(if ($Idp -eq 'KCK') { 'Stub' } else { 'KCK' }) $here

# **外部のコマンド（dotnet）に渡すパスは、Linux の上では / で区切る**（Spa2E2E.ps1 と同じ。#764）
function ConvertTo-NativePath([string]$path)
{
    if (Test-E2EOnLinux) { return $path -replace '\\', '/' }
    return $path
}

# クライアント（スタブは Samples4SpRp.stub.json、Keycloak は realm に、同じ client_id と秘密で登録した。**値はテスト専用**）
$batch = @{ Id = 'b9582fe575bf4ba9984f3fc81147408c'; Secret = 'RLVKAIIrbMO9pRCPBbv899IZtJ87EajfVWR9AhfD5a4' }      # SpRp_CLI_Batch（資源サーバの一覧に在る）
$outsider = @{ Id = 'f0b591fa93d4be65c87d292c8a515090'; Secret = 'KwviDU2It_fESApn404RMy-nsfgxdHcLxARrISVXKiM' }   # SpRp_RS_Outsider（一覧に無い）
$ropcUser = 'tanaka'            # **ROPC の利用者は、利用者名**（ログイン画面で入れるメール アドレスではない。CliLoginE2E.ps1 と同じ）
$scope = 'openid profile email'
$unauth = '未認証'

# 資源サーバ（Spa2E2E.ps1 と同じ）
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

$client = New-Object System.Net.Http.HttpClient
$client.Timeout = [TimeSpan]::FromSeconds(60)

# 要求を送り、状態コードと本文を返す。$form があれば POST（application/x-www-form-urlencoded）
function Send-Http([string]$method, [string]$url, [hashtable]$form, [string]$authorization)
{
    $req = New-Object System.Net.Http.HttpRequestMessage((New-Object System.Net.Http.HttpMethod($method)), $url)
    if ($authorization) { $req.Headers.TryAddWithoutValidation('Authorization', $authorization) | Out-Null }
    if ($form)
    {
        $dic = New-Object 'System.Collections.Generic.Dictionary[string,string]'
        foreach ($k in $form.Keys) { $dic[$k] = [string]$form[$k] }
        $req.Content = New-Object System.Net.Http.FormUrlEncodedContent($dic)
    }
    try
    {
        $res = $client.SendAsync($req).GetAwaiter().GetResult()
        $www = (@($res.Headers.WwwAuthenticate | ForEach-Object { $_.ToString() }) -join ', ')
        return [pscustomobject]@{ Status = [int]$res.StatusCode; Body = $res.Content.ReadAsStringAsync().GetAwaiter().GetResult(); WwwAuthenticate = $www }
    }
    catch
    {
        return [pscustomobject]@{ Status = -1; Body = $_.Exception.GetBaseException().Message; WwwAuthenticate = '' }
    }
}

# トークン要求（client_secret_basic。RFC 6749 2.3.1 の符号化をしてから Basic にする）
function Request-Token($c, [hashtable]$form)
{
    $basic = [Uri]::EscapeDataString($c.Id) + ':' + [Uri]::EscapeDataString($c.Secret)
    $auth = 'Basic ' + [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($basic))
    $r = Send-Http 'POST' $idpInfo.Token $form $auth
    if ($r.Status -ne 200) { throw "トークン要求が断られた（$($r.Status) $($r.Body)）" }
    return ($r.Body | ConvertFrom-Json)
}

# JWT の部分（ヘッダかペイロード）を読む。$i : 0 = ヘッダ、1 = ペイロード
function Read-JwtPart([string]$jwt, [int]$i)
{
    $s = $jwt.Split('.')[$i].Replace('-', '+').Replace('_', '/')
    switch ($s.Length % 4) { 2 { $s += '==' } 3 { $s += '=' } }
    return ([Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($s)) | ConvertFrom-Json)
}

# 資源サーバの api/json/claims を呼び、{ userName, roles, scopes } を返す（$token が空なら Authorization を付けない）
function Invoke-Claims([string]$token)
{
    $auth = $(if ($token) { "Bearer $token" } else { '' })
    $r = Send-Http 'GET' "$rsUrl/api/json/claims" $null $auth
    if ($r.Status -ne 200) { throw "資源サーバが $($r.Status) を返した（$($r.Body)）" }
    return ($r.Body | ConvertFrom-Json)
}

# 断る側：UserName が「未認証」であること
function Test-Rejected([string]$token, [string]$why)
{
    $c = Invoke-Claims $token
    if ($c.userName -eq $unauth) { return "OK：UserName は「$unauth」（$why）" }
    return "受け付けた（UserName $($c.userName)。$why のはず）"
}

# 部品を直に使う口（api/resource/claims。#846）を呼ぶ（$token が空なら Authorization を付けない）
function Invoke-Direct([string]$token)
{
    $auth = $(if ($token) { "Bearer $token" } else { '' })
    $r = Send-Http 'GET' "$rsUrl/api/resource/claims" $null $auth
    $json = $null
    if ($r.Body) { try { $json = $r.Body | ConvertFrom-Json } catch { } }
    return [pscustomobject]@{ Status = $r.Status; WwwAuthenticate = $r.WwwAuthenticate; Json = $json; Body = $r.Body }
}

# 直に：断る側。401・WWW-Authenticate の error が invalid_token・reason が期待どおり（RFC 6750 3.1）
function Test-DirectRejected([string]$token, [string]$reason, [string]$why)
{
    $r = Invoke-Direct $token
    if ($r.Status -ne 401) { return "受け付けた（$($r.Status) $($r.Body)。$why のはず）" }
    if ($r.WwwAuthenticate -notmatch 'error="invalid_token"') { return "WWW-Authenticate に invalid_token が無い（$($r.WwwAuthenticate)）" }
    if (-not $r.Json -or $r.Json.reason -ne $reason) { return "理由が $reason でない（$($r.Body)。$why のはず）" }
    return "OK：401 invalid_token、reason $reason（$why）"
}

# IdP の jwks_uri（スタブは appsettings.json の SpRp_JwkSetUri の値、Keycloak は WebConfig の値）
function Get-JwksUri($info)
{
    if ($info.Kind -eq 'KCK') { return $info.WebConfig['SpRp_JwkSetUri'] }
    return "$($info.Issuer)/jwkcerts"
}

# IdP のトークンの種類の見分け方（OAuth2AndOidcTokenKindRule の形。#846・#851）
function Get-KindRule($info)
{
    if ($info.Kind -eq 'KCK') { return 'PresenceClaim:client_id' }
    return 'BooleanClaim:urn:mpas:client_token'
}

# リソース サーバの起動（Spa2E2E.ps1 の Start-ResourceServer と同じ。プロセスを返す）
#   $groups : 設定 OAuth2AndOidcTrustedIssuers に書く組（@{ Info; Audiences; RequireAtJwt }。空なら書かない。#855・#866）。
#             RequireAtJwt が無ければ require_at_jwt を書かない（OAuth2AndOidcRequireAtJwt を使う）。
#             組ごとに、トークンの種類の見分け方（設定 ResourceTokenKindRules。直に使う口だけが読む）も書く
$script:rsStarts = 0
function Start-ResourceServer($groups)
{
    $log = Join-Path $OutputDir ('app_ResourceServer' + $(if ($script:rsStarts) { "_$($script:rsStarts)" } else { '' }) + '.log')
    $script:rsStarts++
    $hidden = Get-E2EHiddenWindow
    $vars = @{ ASPNETCORE_ENVIRONMENT = 'Development' }
    $pathConfig = Get-E2EPathConfig (Join-Path $rsDir 'appsettings.json') $here
    foreach ($k in $pathConfig.Keys) { $vars["appSettings__$k"] = $pathConfig[$k] }
    if (Test-E2EOnLinux) { $vars['ASPNETCORE_STATICWEBASSETS'] = Join-Path $OutputDir 'no-staticwebassets.runtime.json' }
    if ($Idp -eq 'KCK')
    {
        $vars['appSettings__SpRp_Issuer'] = $idpInfo.Issuer
        $vars['appSettings__SpRp_JwkSetUri'] = $idpInfo.WebConfig['SpRp_JwkSetUri']
        #   Keycloak は、client credentials のトークンに client_id を書き、利用者のトークンには書かない（#846）
        $vars['appSettings__OAuth2AndOidcTokenKindRule'] = 'PresenceClaim:client_id'
    }
    $groups = @($groups | Where-Object { $_ })
    for ($i = 0; $i -lt $groups.Count; $i++)
    {
        # 設定 OAuth2AndOidcTrustedIssuers の組（#855）。jwks_uri は、その IdP の SpRp_JwkSetUri
        $g = $groups[$i]
        $prefix = "appSettings__OAuth2AndOidcTrustedIssuers__$($i)__"
        $vars["$($prefix)issuer"] = $g.Info.Issuer
        $vars["$($prefix)jwks_uri"] = Get-JwksUri $g.Info
        $a = @($g.Audiences)
        for ($j = 0; $j -lt $a.Count; $j++) { $vars["$($prefix)audiences__$j"] = $a[$j] }
        if ($g.RequireAtJwt) { $vars["$($prefix)require_at_jwt"] = $g.RequireAtJwt }
        # iss ごとの、トークンの種類の見分け方（直に使う口だけが読む。#866）
        $vars["appSettings__ResourceTokenKindRules__$($i)__issuer"] = $g.Info.Issuer
        $vars["appSettings__ResourceTokenKindRules__$($i)__rule"] = Get-KindRule $g.Info
    }
    if ($groups.Count -gt 0)
    {
        # OAuth2AndOidcClientIDs（appsettings.json は 0〜8）に、SpRp_RS_Outsider を足す。組だけで確かめていれば、どちらの口も、この IdP の組に無いものは断る
        $vars['appSettings__OAuth2AndOidcClientIDs__20'] = $outsider.Id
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
        #   変数が空の値で残る。資源サーバを起こし直すと、前の回の組の要素を空の値で読む。5.1 では消える。#744・#866・#869）
        foreach ($k in $saved.Keys)
        {
            if ($null -eq $saved[$k]) { Remove-Item "Env:$k" -ErrorAction SilentlyContinue }
            else { [Environment]::SetEnvironmentVariable($k, $saved[$k]) }
        }
    }
}

function Stop-ResourceServer($proc)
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

$d = Send-Http 'GET' $idpInfo.Discovery $null ''
if ($d.Status -ne 200) { $lack += "$($idpInfo.Name) が応答しません（$($idpInfo.Discovery)。$($idpInfo.StartHint)）" }

# テスト利用者のパスワード（CliLoginE2E.ps1 と同じ読み方）
$password = $null
if ($Idp -eq 'KCK')
{
    $password = Get-KckPassword $idpInfo $ropcUser
}
else
{
    if ([string]::IsNullOrEmpty($StubAppSettings))
    {
        . (Join-Path $progRoot '..\files\tools\PowerShell\RepoPaths\RepoPath.ps1')
        $MpasRoot = Resolve-RepoPath -Variable OT_MPAS_PATH -Argument $MpasRoot -ArgumentName '-MpasRoot'
        $StubAppSettings = $(if ($MpasRoot) { Join-Path $MpasRoot 'root\programs\MultiPurposeAuthSiteCore\MultiPurposeAuthSiteCore\appsettings.json' } else { '' })
    }
    if ($StubAppSettings -and (Test-Path $StubAppSettings))
    {
        $m = [regex]::Match([IO.File]::ReadAllText($StubAppSettings), '"TestUserPWD"\s*:\s*"([^"]*)"')
        if ($m.Success) { $password = $m.Groups[1].Value }
    }
}
if (-not $password) { $lack += "テスト利用者のパスワードを読めません（-Idp Stub なら MPAS の appsettings.json の TestUserPWD。-MpasRoot か -StubAppSettings で場所を指定する）" }

#   **スタブは、アカウントの画面を初めて開いたときにテスト利用者を作る**ので、ログイン画面を一度開く（CliLoginE2E.ps1 と同じ）
if ($Idp -eq 'Stub' -and $d.Status -eq 200)
{
    $l = Send-Http 'GET' "$($idpInfo.Base)/Account/Login" $null ''
    if ($l.Status -ne 200) { $lack += "スタブのログイン画面が開けません（$($l.Status)。テスト利用者を作れない）" }
}

if (Test-PortInUse $rsPort) { $lack += "ポート $rsPort が使用中（資源サーバを別に動かしていないか。このスクリプトが起動する）" }
if ($UseBuiltResourceServer -and -not (Test-Path $rsDll)) { $lack += "資源サーバがビルドされていません（$rsDll。-UseBuiltResourceServer を外せば、このスクリプトがビルドする）" }

if ($lack.Count -gt 0)
{
    foreach ($l in $lack) { Write-Output "  NG  $l" }
    exit 2
}
Write-Output "  OK  $($idpInfo.Name)（$($idpInfo.Issuer)）・テスト利用者・ポート $rsPort"

# ------------------------------------------------------------------
# 資源サーバ
# ------------------------------------------------------------------
Write-Output ''
Write-Output "=== 資源サーバ（$rsUrl。Bearer の発行者は $($idpInfo.Name)） ==="
if (-not $UseBuiltResourceServer)
{
    & dotnet build $rsDir -c Debug --nologo -v q *> (Join-Path $OutputDir 'build_ResourceServer.log')
    if ($LASTEXITCODE -ne 0) { Write-Output "  NG  ビルドできません（$(Join-Path $OutputDir 'build_ResourceServer.log')）"; exit 2 }
}
# 資源サーバを起動し、応答するまで待つ（応答しなければ止めて $null）
function Start-ResourceServerAndWait($groups)
{
    $p = Start-ResourceServer $groups
    for ($i = 0; $i -lt 60; $i++)
    {
        if ((Send-Http 'GET' "$rsUrl/api/json/claims" $null '').Status -eq 200) { return $p }
        Start-Sleep -Seconds 1
    }
    Stop-ResourceServer $p
    return $null
}

# -TrustedIssuers の組（#855・#866）：この IdP（audiences は SpRp_CLI_Batch だけ）と、もう一方の IdP（SpRp_CLI_Batch と SpRp_RS_Outsider）
$thisGroup = @{ Info = $idpInfo; Audiences = @($batch.Id) }
$otherGroup = @{ Info = $otherInfo; Audiences = @($batch.Id, $outsider.Id) }
$groups = $(if ($TrustedIssuers) { @($thisGroup, $otherGroup) } else { @() })

$rsProc = Start-ResourceServerAndWait $groups
if (-not $rsProc)
{
    Write-Output "  NG  起動しない（ログ : $(Join-Path $OutputDir 'app_ResourceServer.log')）"
    exit 2
}
Write-Output '  OK  起動した'

# ------------------------------------------------------------------
# 実行
# ------------------------------------------------------------------
$rows = @()
function Add-Case([string]$name, [scriptblock]$check, [string]$target = 'ASPNETWebService')
{
    try { $detail = & $check } catch { $detail = 'NG：' + $_.Exception.Message }
    $ok = ([string]$detail).StartsWith('OK')
    $detail = [string]$detail -replace '^OK：?', ''
    $script:rows += [pscustomobject]@{ 対象 = $target; ケース = $name; 結果 = $(if ($ok) { 'OK' } else { 'NG' }); 内容 = $detail }
    Write-Output ("  {0,-4}{1}{2}  {3}" -f $(if ($ok) { 'OK' } else { 'NG' }), $(if ($target -ne 'ASPNETWebService') { '（直に）' } else { '' }), $name, $detail)
}

Write-Output ''
Write-Output '=== ケース ==='
try
{
    # テストのトークン（ROPC：利用者のアクセス トークンと id_token。client credentials：一覧に無いクライアント）
    $ropc = $null
    $ropcError = ''
    try { $ropc = Request-Token $batch @{ grant_type = 'password'; username = $ropcUser; password = $password; scope = $scope } }
    catch { $ropcError = $_.Exception.Message }

    # client credentials：一覧に在るクライアントの、クライアントだけのトークン（#846・#851）
    $clientToken = $null
    $clientError = ''
    try { $clientToken = (Request-Token $batch @{ grant_type = 'client_credentials'; scope = 'profile' }).access_token }
    catch { $clientError = $_.Exception.Message }

    Add-Case '対照：トークン無し' { Test-Rejected '' 'Authorization が無い' }

    Add-Case '正常：アクセス トークン' {
        if (-not $ropc) { return "ROPC でトークンを取れない（$ropcError）" }
        $h = Read-JwtPart $ropc.access_token 0
        $p = Read-JwtPart $ropc.access_token 1
        $c = Invoke-Claims $ropc.access_token
        if ($c.userName -ne $p.sub) { return "UserName が sub と違う（UserName $($c.userName)・sub $($p.sub)・typ $($h.typ)）" }
        $have = @(([string]$c.scopes) -split '[\s,]+' | Where-Object { $_ })
        $miss = @(@('profile', 'email') | Where-Object { $have -notcontains $_ })
        if ($miss.Count -gt 0) { return "Scopes に $($miss -join '・') が無い（Scopes $($c.scopes)）" }
        return "OK：UserName が sub、Scopes に profile・email（typ $($h.typ)・Scopes $($c.scopes)）"
    }

    Add-Case '正常：クライアントだけのトークン' {
        if (-not $clientToken) { return "client credentials でトークンを取れない（$clientError）" }
        $p = Read-JwtPart $clientToken 1
        $c = Invoke-Claims $clientToken
        if ($c.userName -ne $unauth) { return "利用者として扱った（UserName $($c.userName)・sub $($p.sub)。Kind が Client なら「$unauth」のはず）" }
        return "OK：UserName は「$unauth」（Kind が Client。sub $($p.sub) を利用者の名前にしない。RFC 9700 4.15.1）"
    }

    Add-Case '対照：署名を書き換える' {
        if (-not $ropc) { return "ROPC でトークンを取れない（$ropcError）" }
        $parts = $ropc.access_token.Split('.')
        #   **署名の先頭の 1 文字を替える**（末尾の文字は、base64url の端数のビットだけが変わり、同じバイト列に戻ることがある）
        $first = $parts[2].Substring(0, 1)
        $parts[2] = $(if ($first -eq 'A') { 'B' } else { 'A' }) + $parts[2].Substring(1)
        Test-Rejected ($parts -join '.') '署名が合わない'
    }

    Add-Case '対照：ID トークンを送る' {
        if (-not $ropc) { return "ROPC でトークンを取れない（$ropcError）" }
        if (-not $ropc.id_token) { return 'ROPC の応答に id_token が無い' }
        $h = Read-JwtPart $ropc.id_token 0
        Test-Rejected $ropc.id_token "typ が at+jwt でない（typ $($h.typ)）"
    }

    $outsiderToken = $null
    $outsiderError = ''
    try { $outsiderToken = (Request-Token $outsider @{ grant_type = 'client_credentials'; scope = 'profile' }).access_token }
    catch { $outsiderError = $_.Exception.Message }

    $outsiderCase = $(if ($TrustedIssuers) { '対照：組の取り違え（もう一方の IdP の組の audiences と OAuth2AndOidcClientIDs には在る。この IdP の組に無い）' } else { '対照：一覧に無いクライアント' })
    Add-Case $outsiderCase {
        if (-not $outsiderToken) { return "client credentials でトークンを取れない（$outsiderError）" }
        $p = Read-JwtPart $outsiderToken 1
        Test-Rejected $outsiderToken "aud が一覧に無い（aud $(@($p.aud) -join '・')）"
    }

    # ---- 部品を直に使う口（api/resource/claims。#846） ----
    $direct = 'ASPNETWebService（直に）'

    Add-Case '対照：トークン無し' {
        $r = Invoke-Direct ''
        if ($r.Status -ne 401) { return "受け付けた（$($r.Status) $($r.Body)）" }
        if ($r.WwwAuthenticate -ne 'Bearer') { return "WWW-Authenticate が Bearer だけでない（$($r.WwwAuthenticate)。トークンが無いときは error を付けない）" }
        return 'OK：401、WWW-Authenticate は Bearer（error を付けない。RFC 6750 3.1）'
    } $direct

    Add-Case '正常：アクセス トークン' {
        if (-not $ropc) { return "ROPC でトークンを取れない（$ropcError）" }
        $p = Read-JwtPart $ropc.access_token 1
        $r = Invoke-Direct $ropc.access_token
        if ($r.Status -ne 200 -or -not $r.Json) { return "受け付けない（$($r.Status) $($r.Body)）" }
        if ($r.Json.kind -ne 'User') { return "Kind が User でない（$($r.Body)）" }
        if ($r.Json.userName -ne $p.sub) { return "userName が sub と違う（userName $($r.Json.userName)・sub $($p.sub)）" }
        $have = @($r.Json.scopes)
        $miss = @(@('profile', 'email') | Where-Object { $have -notcontains $_ })
        if ($miss.Count -gt 0) { return "Scopes に $($miss -join '・') が無い（Scopes $($have -join ' ')）" }
        return "OK：Kind が User、userName が sub、Scopes に profile・email（Scopes $($have -join ' ')）"
    } $direct

    Add-Case '正常：クライアントだけのトークン' {
        if (-not $clientToken) { return "client credentials でトークンを取れない（$clientError）" }
        $r = Invoke-Direct $clientToken
        if ($r.Status -ne 200 -or -not $r.Json) { return "受け付けない（$($r.Status) $($r.Body)）" }
        if ($r.Json.kind -ne 'Client') { return "Kind が Client でない（$($r.Body)）" }
        if ($r.Json.userName) { return "利用者として扱った（userName $($r.Json.userName)）" }
        if ($r.Json.clientId -ne $batch.Id) { return "clientId が SpRp_CLI_Batch でない（$($r.Body)）" }
        return 'OK：Kind が Client、userName は無く、clientId が SpRp_CLI_Batch（RFC 9700 4.15.1）'
    } $direct

    Add-Case '対照：署名を書き換える' {
        if (-not $ropc) { return "ROPC でトークンを取れない（$ropcError）" }
        $parts = $ropc.access_token.Split('.')
        $first = $parts[2].Substring(0, 1)
        $parts[2] = $(if ($first -eq 'A') { 'B' } else { 'A' }) + $parts[2].Substring(1)
        Test-DirectRejected ($parts -join '.') 'InvalidSignature' '署名が合わない'
    } $direct

    Add-Case '対照：ID トークンを送る' {
        if (-not $ropc) { return "ROPC でトークンを取れない（$ropcError）" }
        if (-not $ropc.id_token) { return 'ROPC の応答に id_token が無い' }
        Test-DirectRejected $ropc.id_token 'InvalidTyp' 'typ が at+jwt でない'
    } $direct

    # -TrustedIssuers なら、直に使う口も組の一覧で確かめる（#866）ので、OAuth2AndOidcClientIDs に足した SpRp_RS_Outsider も断る
    Add-Case $outsiderCase {
        if (-not $outsiderToken) { return "client credentials でトークンを取れない（$outsiderError）" }
        Test-DirectRejected $outsiderToken 'InvalidAudience' 'aud が一覧に無い'
    } $direct

    # ---- typ を求めない組（-TrustedIssuers。#866）：この IdP の組だけ require_at_jwt を false にして起動し直す ----
    #   もう一方の組と、全体の設定 OAuth2AndOidcRequireAtJwt は true のまま。この IdP の ID トークンが通れば、
    #   typ を求めるかは、iss で選んだ組の値で決まる（上の「ID トークンを送る」は、同じ組が true のときに断る側）
    if ($TrustedIssuers)
    {
        $typCase = '正常：typ を求めない組（この IdP の組は require_at_jwt が false。もう一方の組と OAuth2AndOidcRequireAtJwt は true）'
        Stop-ResourceServer $rsProc
        $rsProc = Start-ResourceServerAndWait @(
            @{ Info = $idpInfo; Audiences = $thisGroup.Audiences; RequireAtJwt = 'false' },
            @{ Info = $otherInfo; Audiences = $otherGroup.Audiences; RequireAtJwt = 'true' })
        if (-not $rsProc)
        {
            Add-Case $typCase { 'NG：資源サーバを起動し直せない' }
        }
        else
        {
            Add-Case $typCase {
                if (-not $ropc -or -not $ropc.id_token) { return "ID トークンを取れない（$ropcError）" }
                $h = Read-JwtPart $ropc.id_token 0
                $p = Read-JwtPart $ropc.id_token 1
                $c = Invoke-Claims $ropc.id_token
                if ($c.userName -ne $p.sub) { return "通らない（UserName $($c.userName)・sub $($p.sub)・typ $($h.typ)。この IdP の組は typ を求めない）" }
                return "OK：UserName が sub（typ $($h.typ)。組の require_at_jwt が false なので通る。組ごとに効くことの対照で、この形を勧めるのではない）"
            }
            Add-Case $typCase {
                if (-not $ropc -or -not $ropc.id_token) { return "ID トークンを取れない（$ropcError）" }
                $r = Invoke-Direct $ropc.id_token
                if ($r.Status -ne 200) { return "通らない（$($r.Status) $($r.Body)。この IdP の組は typ を求めない）" }
                return 'OK：200（組の require_at_jwt が false なので通る。組ごとに効くことの対照）'
            } $direct
        }
    }

    # ---- 一覧に無い IdP（-TrustedIssuers。#866）：組をもう一方の IdP だけにして起動し直す ----
    if ($TrustedIssuers)
    {
        Stop-ResourceServer $rsProc
        $rsProc = Start-ResourceServerAndWait @($otherGroup)
        if (-not $rsProc)
        {
            Add-Case '対照：一覧に無い IdP（組はもう一方の IdP だけ）' { 'NG：資源サーバを起動し直せない' }
        }
        else
        {
            Add-Case '対照：一覧に無い IdP（組はもう一方の IdP だけ）' {
                if (-not $ropc) { return "ROPC でトークンを取れない（$ropcError）" }
                Test-Rejected $ropc.access_token 'iss が組の一覧に無い'
            }
            Add-Case '対照：一覧に無い IdP（組はもう一方の IdP だけ）' {
                if (-not $ropc) { return "ROPC でトークンを取れない（$ropcError）" }
                Test-DirectRejected $ropc.access_token 'InvalidIssuer' 'iss が組の一覧に無い'
            } $direct
        }
    }
}
finally
{
    Stop-ResourceServer $rsProc
    $client.Dispose()
}

Write-Output ''
Write-Output '================ サマリ ================'
Write-Output ''
Write-SummaryTable $rows

# **結果を JSON で残す**（IdP どうしを CompareIdpE2E.ps1 で比べる）
Write-Output ''
Write-E2EResult $rows 'RsBearerE2E' $Idp $OutputDir $PSBoundParameters

$ngCount = @($rows | Where-Object { $_.結果 -ne 'OK' }).Count
Write-Output ''
if ($ngCount -eq 0 -and $rows.Count -gt 0)
{
    Write-Output "  すべて OK（$($rows.Count) 件）"
    exit 0
}
Write-Output "  NG $ngCount 件 / $($rows.Count) 件（ログ : $OutputDir）"
exit 1
