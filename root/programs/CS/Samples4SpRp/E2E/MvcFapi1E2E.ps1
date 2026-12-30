<#
.SYNOPSIS
    SpRp_MVC（FAPI 1.0 のクライアント）の認可コード フローを、MPAS のスタブで通す E2E（#668）。

.DESCRIPTION
    ＜何を確かめるか＞
      **SpRp_MVC の Fapi1/Start から、IdP（スタブ）のログイン・同意を通り、戻り（Fapi1/Callback）の結果が OK になるまで**を、
      ブラウザの代わりに HTTP で辿る。

      | flow | response_mode | 正常 | 対照（書き換えると NG になること） |
      |---|---|---|---|
      | oauth2（PAR ＋ private_key_jwt ＋ PKCE ＋ mTLS の拘束） | query | access_token を得る（**スタブは、JARM でない認可要求を断る**（MPAS#381）ので、断ることを見る） | state を書き換える |
      | oidc（PAR ＋ private_key_jwt ＋ PKCE ＋ mTLS の拘束） | query | ＋ id_token の検証・UserInfo | state を書き換える |
      | oidc（PAR ＋ private_key_jwt ＋ PKCE ＋ mTLS の拘束） | query.jwt（JARM） | 同上 | 応答（JWT）の署名を書き換える / 素の応答に落とす |
      | pkce（平文のクエリ ＋ PKCE S256） | query | 同上（**どの IdP も、公開クライアントの認可要求を断る**（スタブは MPAS#498、Keycloak は realm の client policy。#771）ので、断ることを見る） | 無し（code まで進まない） |
      | pkce（平文のクエリ ＋ PKCE S256） | query.jwt（JARM） | 同上 | 同上 |

      **oauth2・oidc は、署名した Request Object を PAR に預け、認可要求は client_id と request_uri だけ**（MPAS#498。#767）。
      **トークンはクライアント証明書に縛られる**（mTLS。RFC 8705 §3。FAPI 1.0 Advanced §5.2.2 の 5。#859。それまでは DPoP）。
      アプリが、アクセス トークンの cnf.x5t#S256 を自分の証明書の指紋と比べて、違えば NG にする。このスクリプトは、OK の結果の画面に
      縛った証明書（id="cnf-x5t"）が出ていることも見る（アプリの確かめを外すと、ここで落ちる）。

      **対照が要るのは、確かめる処理を省いた実装でも、正常の側は通ってしまうため**（CliLoginE2E.ps1 と同じ考え方）。
      **戻り（IdP → アプリ）のリダイレクトの手前で止め、URL を書き換えてからアプリへ届ける。**

      **PKCE（#670）**
      - **pkce は、認可要求に code_challenge（S256）が付くことを見る。** oauth2・oidc は、code_challenge が署名した Request Object の中に入るので、
        **認可要求のパラメタが client_id・request_uri だけであることを見る**（MvcFapi2E2E.ps1 と同じ）
      - **対照（Challenge）は、アプリ → IdP の認可要求の code_challenge を書き換えて送る**（pkce だけ）。code は別の code_challenge に結び付くので、
        アプリが正しい code_verifier を送っても、IdP が検証していればトークン要求は invalid_grant で断られる。
        **oauth2・oidc では書き換えられない**（Request Object の署名が合わなくなる。#767 で外した）
      - **アプリが code_verifier を送らない（PKCE を落とす）と、正常の側が落ちる。** MPAS は、code_challenge を付けて求めた code の
        引き換えに code_verifier を求める（無ければ invalid_grant。private_key_jwt で認証しても同じ）

    ＜前提（このスクリプトは起動しない）＞
      | 前提 | 確かめ方 |
      |---|---|
      | MPAS のスタブ | **SpRp_MVC のクライアントを登録し、クライアント証明書を受け付けさせて起動する**（..\container\Stub\StubCompose.ps1 -Mtls。既定で Samples4SpRp.stub.json を渡す。#859） |
      | ビルド | CS\11_Build_SpRp_sample.bat（または DotNet\MVC\1_Build.bat） |
      | ポート 44336 | 空いている（SpRp_MVC は、IdP に登録した戻り先の URL で動かす） |

      **SQL Server は要らない。**

    ＜IdP を Keycloak にする（-Idp KCK）＞
      **ケースと対照は、response_mode=query のものを除いて同じ**（スタブは JARM でない認可要求を断るので、正常を対照 NonJarm に替える。
      Keycloak の realm の client policy は、response_mode=jwt でない要求を断る確かめを外してある（#771）。下の「ケース」。IdP ごとの違いの一覧は ..\README.md 2.5 節）。
      **pkce は、どちらの IdP も公開クライアントの認可要求を断る**（対照 PublicClient。断ったときのエラーは、スタブが invalid_request、Keycloak が invalid_client）。SpRp_MVC は、**環境変数（appSettings__SpRp_Issuer・appSettings__SpRp_DiscoveryUri）で issuer・Discovery だけを差し替えて**動かす
      （ASP.NET Core の構成は、環境変数が appsettings.json より優先する。差し替える値は Idp.ps1）。
      **Keycloak は ..\container\KCK\KckCompose.ps1 で起動する**（SpRp_MVC・SpRp_MVC_PKCE を、スタブと同じ client_id・鍵・戻り先で登録してある）。

    ＜ブラウザの代わり＞
      HttpClient（リダイレクトは自分で辿る。Cookie の入れ物は 1 つ。部品は ExternalLoginE2E.ps1 と同じ作り）。
      **1 件ごとに入れ物を作り直す**（アプリのセッション = state などを、前の件から持ち越さない）。

.PARAMETER Only
    ケース名の部分一致で絞る（複数可。例 "oidc"、"query.jwt"）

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
    .\MvcFapi1E2E.ps1

.EXAMPLE
    .\MvcFapi1E2E.ps1 -Only "pkce" -SkipControl

.EXAMPLE
    .\MvcFapi1E2E.ps1 -Idp KCK

.NOTES
    終了コード : 0 = すべて OK、1 = NG あり、2 = 前提が足りない

    作成者          ：玄人 幸道
    更新履歴        ：
     日時        更新者            内容
     ----------  ----------------  -------------------------------------------------
     2026/11/07  玄人 幸道         新規（#668）
     2026/11/07  玄人 幸道         どの flow も code_challenge（S256）が付くことを見る（private_key_jwt ＋ PKCE。#670）
     2026/11/07  玄人 幸道         認可要求の code_challenge を書き換える対照を足した（PKCE が効いていることを見る。#670）
     2026/11/07  玄人 幸道         MPAS の場所を、引数 ＞ 環境変数 OT_MPAS_PATH ＞ RepoPaths.csv（無ければ _RepoPaths.csv）の既定 で決める（#652）
     2026/11/13  玄人 幸道         RepoPath.ps1・SummaryTable.ps1 を root/files/tools/PowerShell の下（RepoPaths・Verify）から読む（#687）
     2026/11/13  玄人 幸道         -Idp KCK（Keycloak）を足した。IdP の違いは Idp.ps1 にまとめた（#690）
     2026/11/18  玄人 幸道         Linux の上でも回せるようにした（窓の指定・TEMP・C:/root のパスの読み替え。#703）
     2026/11/19  玄人 幸道         MPAS のスタブの同意画面の送信を、フォームの action へ送るようにした（MPAS#359 で、送信の口が <認可の口>/consent に移った。#710）
     2026/11/19  玄人 幸道         スタブでは、response_mode=query の正常を、JARM でない認可要求を IdP が断る対照（NonJarm）に替えた（MPAS#381。#710）
     2026/11/29  玄人 幸道         -Idp KCK の説明の「ケースと対照は同じ」を、response_mode=query の違いが分かるように直した（#726）
     2026/11/29  玄人 幸道         結果を -OutputDir の e2e_MvcFapi1E2E.json にも書くようにした（CompareIdpE2E.ps1 で IdP どうしを比べる。#726）
     2026/12/03  玄人 幸道         設定の環境変数を Remove-Item で消す（PowerShell 7 では SetEnvironmentVariable(<名前>, $null) で空の値が残る。#744）
     2026/12/07  玄人 幸道         フォルダを Sample4SpRp から Samples4SpRp に改名したのに合わせた（#750）
     2026/12/10  玄人 幸道         oauth2・oidc は PAR に預けるので、認可要求が client_id・request_uri だけであることを見て、code_challenge の書き換えの対照を外した。
                                   スタブでは、pkce の正常を、公開クライアントの認可要求を IdP が断る対照（PublicClient）に替え、
                                   Start が預けられずに結果の画面を出したときも、断った理由を照合するようにした（MultiPurposeAuthSite#498・#499・#500。#767）
     2026/12/19  玄人 幸道         Keycloak も realm の client policy で FAPI を強制するので、-Idp KCK でも pkce の正常を対照 PublicClient に替え、
                                   pkce の書き換えの対照を省いた（断ったときのエラーは invalid_client。#771）
     2026/12/30  玄人 幸道         oauth2・oidc の送信者の拘束を DPoP から mTLS にしたのに合わせ、スタブは -Mtls で起動する前提にし、
                                   OK の結果の画面に縛った証明書（cnf.x5t#S256）が出ていることを見るようにした（#859）
     2026/12/30  玄人 幸道         対照 NoCert（証明書を載せないトークン要求を IdP が断る）と、設定を替えてアプリを起こし直す仕組みを足した（#848）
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
$callback = "$appBase/Fapi1/Callback"
$appDll = Join-Path $here '..\DotNet\MVC\SpRp_MVC\bin\Debug\net10.0\SpRp_MVC.dll'

# ------------------------------------------------------------------
# ケース
# ------------------------------------------------------------------
#   Tamper : None（正常）/ State（state を書き換える）/ Signature（JARM の署名を書き換える）/ Plain（JARM を素の応答に落とす）
#            / Challenge（認可要求の code_challenge を書き換える。#670）
#            / NonJarm（**スタブだけ**。JARM でない認可要求（response_mode=query）を、IdP が断ること。#710。
#              oauth2・oidc は PAR に預けるときに断られる（Start が結果の画面を出す）。#767）
#            / PublicClient（**どの IdP も**。pkce（秘密も鍵も持たない公開クライアント）の認可要求を、IdP が断ること。
#              FAPI 1.0 Advanced §5.2.2 の 16 は公開クライアントを認めない。スタブは MPAS#498（署名した Request Object を伴わない。#767）、
#              Keycloak は realm の client policy の confidential-client（#771））
#            / NoCert（**どの IdP も**。クライアント証明書を載せずに起こし直し、oauth2・oidc のトークン要求を、IdP が断ること。
#              トークンを証明書に縛れない。FAPI 1.0 Advanced §5.2.2 の 5。スタブは登録の tls_client_certificate_bound_access_tokens（MPAS#346）、
#              Keycloak は client policy の holder-of-key-enforcer。#848）
#   Expect : 結果の画面の NG の理由に含まれるべき文言（対照が、狙った確認で落ちたことを見る）
#   AppConfig : アプリの設定を替えて、起こし直して回す（そのケースの間だけ。#848）
$cases = @(
    @{ Flow = 'oauth2'; Mode = '';          Tamper = 'None' }
    @{ Flow = 'oauth2'; Mode = '';          Tamper = 'State';     Expect = 'state が' }
    @{ Flow = 'oidc';   Mode = '';          Tamper = 'None' }
    @{ Flow = 'oidc';   Mode = '';          Tamper = 'State';     Expect = 'state が' }
    @{ Flow = 'oidc';   Mode = 'query.jwt'; Tamper = 'None' }
    @{ Flow = 'oidc';   Mode = 'query.jwt'; Tamper = 'Signature'; Expect = '応答（JARM）の検証に失敗' }
    @{ Flow = 'oidc';   Mode = 'query.jwt'; Tamper = 'Plain';     Expect = 'response がありません' }
    @{ Flow = 'pkce';   Mode = '';          Tamper = 'None' }
    @{ Flow = 'pkce';   Mode = '';          Tamper = 'State';     Expect = 'state が' }
    @{ Flow = 'pkce';   Mode = '';          Tamper = 'Challenge'; Expect = 'トークン要求が断られました : invalid_grant' }
    @{ Flow = 'pkce';   Mode = 'query.jwt'; Tamper = 'None' }
    @{ Flow = 'pkce';   Mode = 'query.jwt'; Tamper = 'Signature'; Expect = '応答（JARM）の検証に失敗' }
    # **証明書を載せない（#848）**：設定を替えて、アプリを起こし直して回す。**正常の後に回す**（替えるのは、ここだけ）
    #   断ったときのエラーは IdP ごとに違う（スタブ：invalid_request。Keycloak：holder-of-key-enforcer の invalid_grant）
    @{ Flow = 'oidc';   Mode = 'query.jwt'; Tamper = 'NoCert'
       Expect = $(if ($Idp -eq 'KCK') { 'トークン要求が断られました : invalid_grant Client Certification missing' } else { 'トークン要求が断られました : invalid_request A client certificate is required' })
       AppConfig = @{ SpRp_ClientCertPfxFilePath = '' } }
)

# **MPAS のスタブは、fapi1 の登録に JARM の認可要求だけを受ける**（MPAS#381。FAPI 1.0 Advanced §5.2.2 の 2）。
#   だから response_mode=query のケースは、正常（コードを受ける）にならない。**正常は「IdP が断る」対照（NonJarm）に替え、
#   query での state・code_challenge の書き換えは省く**（query では、そこまで進まないので意味が無い）。Keycloak は query も通すので、そのまま回す。
#   **oauth2・oidc は、PAR に預けるときに断られる**（MPAS は PAR の口でも認可要求と同じ確かめをする。RFC 9126 §2.1）。
#   **pkce は、どの IdP でも、公開クライアントの認可要求として /authorize で断られる**
#   （スタブは署名した Request Object を伴わない要求として。MPAS#498。JARM の確かめより先。#767。Keycloak は client policy の confidential-client。#771）。
#   **正常は「IdP が断る」対照（PublicClient）に替え、書き換えの対照は省く**（code まで進まない）。断ったときのエラーは IdP ごとに違う
$cases = @($cases | Where-Object { $_.Flow -ne 'pkce' -or $_.Tamper -eq 'None' })
foreach ($c in $cases)
{
    if ($c.Flow -eq 'pkce')
    {
        $c.Tamper = 'PublicClient'
        $c.Expect = if ($Idp -eq 'KCK') { 'IdP がエラーを返しました : invalid_client' } else { 'IdP がエラーを返しました : invalid_request' }
    }
}

if ($Idp -eq 'Stub')
{
    $cases = @($cases | Where-Object { $_.Mode -ne '' -or $_.Tamper -ne 'State' })
    foreach ($c in $cases)
    {
        if ($c.Flow -ne 'pkce' -and $c.Mode -eq '') { $c.Tamper = 'NonJarm'; $c.Expect = 'Request Object を預けられませんでした : invalid_request' }
    }
}

foreach ($c in $cases)
{
    $c.Name = $c.Flow + ' / ' + $(if ($c.Mode) { $c.Mode } else { 'query' })
    $c.Kind = if ($c.Tamper -eq 'None') { '正常' } else { '対照（' + $c.Tamper + '）' }
}

if ($SkipControl) { $cases = @($cases | Where-Object { $_.Tamper -eq 'None' }) }
if ($Only)
{
    $cases = @($cases | Where-Object { $c = $_; @($Only | Where-Object { $c.Name -like "*$_*" }).Count -gt 0 })
}

# ------------------------------------------------------------------
# HTTP（ブラウザの代わり。ExternalLoginE2E.ps1 と同じ作り）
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
function Invoke-UntilCallback($client, $res, [string]$password)
{
    for ($i = 0; $i -lt 20; $i++)
    {
        if ($res.Status -ge 300 -and $res.Status -lt 400 -and $res.Location)
        {
            if ($res.Location.StartsWith($callback)) { return @{ Callback = $res.Location } }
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
# 戻り先の URL を書き換える（対照）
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

function ConvertFrom-Base64Url([string]$s)
{
    $t = $s.Replace('-', '+').Replace('_', '/')
    switch ($t.Length % 4) { 2 { $t += '==' } 3 { $t += '=' } }
    return [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($t))
}

function Edit-Callback([string]$url, [string]$tamper)
{
    switch ($tamper)
    {
        'State'
        {
            $state = Get-QueryValue $url 'state'
            if (-not $state) { throw '戻りに state がありません' }
            return Set-QueryValue $url 'state' (Edit-Base64Url $state)
        }
        'Signature'
        {
            $jwt = Get-QueryValue $url 'response'
            if (-not $jwt) { throw '戻りに response（JARM）がありません' }
            $parts = $jwt.Split('.')
            $parts[$parts.Length - 1] = Edit-Base64Url $parts[$parts.Length - 1]
            return Set-QueryValue $url 'response' ($parts -join '.')
        }
        'Plain'
        {
            # **JARM の中身（code・state）を、署名の無い素の応答として届ける**（ダウングレード）
            $jwt = Get-QueryValue $url 'response'
            if (-not $jwt) { throw '戻りに response（JARM）がありません' }
            $payload = (ConvertFrom-Base64Url $jwt.Split('.')[1]) | ConvertFrom-Json
            return $callback + '?code=' + [Uri]::EscapeDataString($payload.code) + '&state=' + [Uri]::EscapeDataString($payload.state)
        }
    }
    return $url
}

# ------------------------------------------------------------------
# 1 件を通す（戻り値 : NG の理由。OK なら空）
# ------------------------------------------------------------------
function Invoke-Case($c, [string]$password)
{
    $client = New-Browser
    try
    {
        $start = "$appBase/Fapi1/Start?flow=$($c.Flow)&responseMode=$([Uri]::EscapeDataString($c.Mode))"
        $r = Send-Http $client 'GET' $start $null
        if ($r.Status -lt 300 -or $r.Status -ge 400 -or -not $r.Location.StartsWith($idpInfo.Authorize))
        {
            # **預けられなければ、Start が結果の画面を出す**（oauth2・oidc。IdP が PAR の口で断った。#767）
            $m = [regex]::Match($r.Body, 'id="result" data-result="(OK|NG)">([^<]*)<')
            $why = if ($m.Success) { [System.Net.WebUtility]::HtmlDecode($m.Groups[2].Value) } else { '' }
            if ($c.Tamper -eq 'NonJarm' -and $m.Success -and $m.Groups[1].Value -eq 'NG')
            {
                if (-not $why.Contains($c.Expect)) { return "NG だが、理由が違う（期待 : $($c.Expect)。実際 : $why）" }
                return ''
            }
            return "Start の後が $($r.Status)（$($idpInfo.Authorize) へのリダイレクトではない。$why）"
        }

        if ($c.Flow -eq 'pkce')
        {
            # **pkce は、平文のクエリに PKCE（S256）を付ける**（#670）
            if ((Get-QueryValue $r.Location 'code_challenge_method') -ne 'S256' -or -not (Get-QueryValue $r.Location 'code_challenge'))
            {
                return "認可要求に code_challenge（S256）が無い"
            }
        }
        else
        {
            # **oauth2・oidc の認可要求は client_id と request_uri だけ**（PKCE などの値は、PAR に預けた署名付きの Request Object の中にある。
            #   RFC 9126 §4。MPAS#498。#767）
            $names = (Get-QueryNames $r.Location) -join ','
            if ($names -ne 'client_id,request_uri') { return "認可要求のパラメタが client_id・request_uri だけではない（$names）" }
        }

        # **対照（Challenge）：IdP へ送る認可要求の code_challenge を書き換える**（#670）。
        #   code は別の code_challenge に結び付くので、アプリが正しい code_verifier を送っても、IdP が検証していれば断られる
        if ($c.Tamper -eq 'Challenge')
        {
            $tampered = Set-QueryValue $r.Location 'code_challenge' (Edit-Base64Url (Get-QueryValue $r.Location 'code_challenge'))
            $r = [pscustomobject]@{ Status = $r.Status; Url = $r.Url; Location = $tampered; Body = $r.Body }
        }

        $u = Invoke-UntilCallback $client $r $password
        if ($u.Error) { return $u.Error }

        $url = Edit-Callback $u.Callback $c.Tamper
        $res = Send-Http $client 'GET' $url $null
        if ($res.Status -ne 200) { return "戻りが $($res.Status)" }

        $m = [regex]::Match($res.Body, 'id="result" data-result="(OK|NG)">([^<]*)<')
        if (-not $m.Success) { return '結果の画面ではない' }

        $result = $m.Groups[1].Value
        $text = [System.Net.WebUtility]::HtmlDecode($m.Groups[2].Value)

        if ($c.Tamper -eq 'None')
        {
            if ($result -ne 'OK') { return $text }
            # **oauth2・oidc は、トークンが証明書に縛られたこと（cnf.x5t#S256）が結果に出ている**（RFC 8705 §3.1。#859）
            if ($c.Flow -ne 'pkce' -and -not ([regex]::IsMatch($res.Body, 'id="cnf-x5t">[A-Za-z0-9_-]{43}<')))
            {
                return 'OK だが、縛った証明書（cnf.x5t#S256）が結果に出ていない'
            }
            return ''
        }

        # **対照：NG になり、しかも狙った確認で落ちたこと**（別の理由で落ちたのなら、狙いは確かめられていない）
        if ($result -eq 'OK') { return "書き換えたのに OK になった（$($c.Tamper)）" }
        if (-not $text.Contains($c.Expect)) { return "NG だが、理由が違う（期待 : $($c.Expect)。実際 : $text）" }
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

#   **テスト利用者のパスワードは、スタブの土台の appsettings.json の TestUserPWD**（MPAS の container\Stub\README.md 3 節）。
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

if ($cases.Count -eq 0) { $lack += 'ケースがありません（-Only を確かめる）' }

if ($lack.Count -gt 0)
{
    foreach ($l in $lack) { Write-Output "  NG  $l" }
    exit 2
}
Write-Output "  OK  $($idpInfo.Name)（$($idpInfo.Issuer)）・ビルド・ポート・テスト利用者"

# **アプリを起こす**（設定を替えるケース（AppConfig）は、起こし直す。#848。MvcOidcE2E.ps1 の #845 と同じ形）
#   **IdP がスタブでなければ、issuer・Discovery を環境変数で差し替える**（appSettings__<キー>。appsettings.json より優先する）。
#   アプリは起動のときに環境変数を写し取るので、**起動したら、このプロセスからは消す**（後に動かすものへ残さない）
#   **Linux の上では、設定の C:/root/... も、このリポジトリの root/... に差し替える**（Idp.ps1 の Get-E2EPathConfig。#703）
#   **ケースで替える値は、コマンド ラインの引数（--appSettings:<キー>=<値>）で渡す**（環境変数より優先する。#848）。
#   空の値（証明書を載せない）も渡せる（5.1 の [Environment]::SetEnvironmentVariable は、空の値で変数を消してしまい、appsettings.json の値が残る）
function Start-SpRpApp([hashtable]$extra)
{
    # **コンテンツ ルートを合わせるため、出力フォルダを作業ディレクトリにする**（appsettings.json の Kestrel の節で 44336 を待ち受ける）
    $dllFull = (Resolve-Path $appDll).Path

    $envConfig = Get-E2EPathConfig (Join-Path (Split-Path $dllFull) 'appsettings.json') $here
    foreach ($k in $idpInfo.Config.Keys) { $envConfig[$k] = $idpInfo.Config[$k] }
    $argList = "`"$dllFull`""
    if ($extra) { foreach ($k in $extra.Keys) { $argList += " `"--appSettings:$k=$(Convert-E2EPath $extra[$k] $here)`"" } }
    foreach ($k in $envConfig.Keys) { [Environment]::SetEnvironmentVariable("appSettings__$k", $envConfig[$k]) }
    try
    {
        $hidden = Get-E2EHiddenWindow
        $p = Start-Process 'dotnet' -ArgumentList $argList `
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
        Stop-SpRpApp $p
        return $null
    }
    return $p
}

function Stop-SpRpApp($p)
{
    if ($p -and -not $p.HasExited)
    {
        $p.Kill()
        $p.WaitForExit(10000) | Out-Null
    }
}

# ------------------------------------------------------------------
# 実行
# ------------------------------------------------------------------
$results = @()
$log = Join-Path $OutputDir 'app_SpRp_MVC.log'
$proc = $null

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
    Write-Output "=== SpRp_MVC（$appBase） ==="

    foreach ($c in $cases)
    {
        try
        {
            # **設定を替えるケースは、アプリを起こし直す**（替えた設定は、そのケースの間だけ。#848）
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
            elseif ($c.Tamper -eq 'None') { if ($c.Flow -eq 'oauth2') { 'access_token を得た' } else { 'id_token を検証し、UserInfo を得た' } }
            elseif ($c.Tamper -in @('NonJarm', 'PublicClient', 'NoCert')) { "IdP が断った（$($c.Expect)…）" }
            else { "$($c.Tamper) を書き換えると NG（$($c.Expect)…）" }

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

# **結果を JSON で残す**（IdP どうしを CompareIdpE2E.ps1 で比べる。#726）
Write-Output ''
Write-E2EResult $results 'MvcFapi1E2E' $Idp $OutputDir $PSBoundParameters

$ngCount = @($results | Where-Object { $_.結果 -ne 'OK' }).Count
Write-Output ''
if ($ngCount -eq 0)
{
    Write-Output "  すべて OK（$($results.Count) 件）"
    exit 0
}
Write-Output "  NG $ngCount 件 / $($results.Count) 件（ログ : $OutputDir）"
exit 1
