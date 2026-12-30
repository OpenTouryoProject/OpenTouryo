<#
.SYNOPSIS
    Samples4SpRp の E2E を、IdP（MPAS のスタブと Keycloak）で回した結果を比べ、決めていない違いを警告する（#726）。

.DESCRIPTION
    ＜何を比べるか＞
      各 E2E が -OutputDir に書く e2e_<E2E>.json（Idp.ps1 の Write-E2EResult）を、スタブの回と Keycloak の回で突き合わせる。
      **比べるのは、ケースの名前（回したケースの顔ぶれ）と、両方で回したケースの結果**である。内容（NG の理由など）は比べない。

      | 見つけたもの | 扱い |
      |---|---|
      | 片方の回にしか無いケースで、IdpCaseDiff.psd1 に決めてあるもの | 想定どおり（まとめに数える） |
      | 片方の回にしか無いケースで、IdpCaseDiff.psd1 に無いもの | **警告**（違いが増えた。理由を調べ、決めるなら IdpCaseDiff.psd1 と README.md 2.5 節に足す） |
      | IdpCaseDiff.psd1 にあるのに、当たるケースが無いもの | **警告**（違いが無くなった。IdpCaseDiff.psd1 と README.md 2.5 節から消す） |
      | 両方で回したのに、結果（OK / NG）が違うケース | **警告**（NG の側の E2E は、それ自体で落ちている） |
      | 片方の回の結果が無い・絞り込み（-Only など）や OS が違う | **警告**（比べられない） |

      **E2E が見るのは、サンプルが IdP と連携できるかであって、IdP どうしが揃っているかではない**（README.md 2.5 節）。
      ここで見つけるのは、**回すケースの顔ぶれの違いが、決めたものから変わったこと**である。

    ＜終了コード＞
      0（警告があっても 0）。-Strict を付けると、警告があれば 1。CI（linux-idp-compare）は -Strict で回し、警告があればジョブを落とす（#870）。

    ＜CI（build-and-test.yml の linux-idp-compare）＞
      linux-stub・linux-kck の E2E のログ（artifact）を受け取って回す。
      **GITHUB_ACTIONS があれば、警告を ::warning:: で出し、GITHUB_STEP_SUMMARY にまとめを書く。**

.PARAMETER StubDir
    スタブの回の -OutputDir（下の階層も探す。CI では E2E ごとに fapi1・fapi2・cli・external に分かれている）

.PARAMETER KckDir
    Keycloak の回の -OutputDir（同上）

.PARAMETER DiffFile
    違うと決めているケースの定義。省けば、このスクリプトの隣の IdpCaseDiff.psd1

.PARAMETER Strict
    警告があれば、終了コード 1 にする

.EXAMPLE
    .\CompareIdpE2E.ps1 -StubDir "$env:TEMP\e2e_stub" -KckDir "$env:TEMP\e2e_kck"

.NOTES
    作成者          ：玄人 幸道
    更新履歴        ：
     日時        更新者            内容
     ----------  ----------------  -------------------------------------------------
     2026/11/29  玄人 幸道         新規（#726）
     2026/12/07  玄人 幸道         フォルダを Sample4SpRp から Samples4SpRp に改名したのに合わせた（#750）
     2026/12/31  玄人 幸道         CI が -Strict で回すようになったことを、終了コードの説明に書いた（#870）
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $StubDir,

    [Parameter(Mandatory = $true)]
    [string] $KckDir,

    [string] $DiffFile = '',

    [switch] $Strict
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
. (Join-Path $progRoot '..\files\tools\PowerShell\Verify\SummaryTable.ps1')
if (-not $DiffFile) { $DiffFile = Join-Path $here 'IdpCaseDiff.psd1' }

$onGha = [bool]$env:GITHUB_ACTIONS
$warnings = New-Object System.Collections.Generic.List[string]

# 警告を 1 件足す（GitHub Actions では、注釈にも出す）
function Add-CompareWarning([string]$message)
{
    $warnings.Add($message)
    # **Write-Output にしない**（Read-E2EResults の中から呼ぶので、戻り値に混ざる）
    Write-Host "  !!  $message"
    if ($onGha) { Write-Host "::warning title=IdP の比較（#726）::$message" }
}

# フォルダの下の e2e_*.json を読む。戻り値 : E2E の名前 → 中身
function Read-E2EResults([string]$dir, [string]$label)
{
    $map = @{}
    if (-not (Test-Path $dir))
    {
        Add-CompareWarning "$label の結果のフォルダがありません（$dir）"
        return $map
    }

    foreach ($f in @(Get-ChildItem -Path $dir -Recurse -File -Filter 'e2e_*.json' | Sort-Object FullName))
    {
        # **BOM 無しの UTF-8 で書いてある**（Write-E2EResult）。5.1 の Get-Content は既定で ANSI として読むので使わない
        $doc = [IO.File]::ReadAllText($f.FullName, [Text.Encoding]::UTF8) | ConvertFrom-Json
        if ($map.ContainsKey($doc.E2E))
        {
            Add-CompareWarning "$label に $($doc.E2E) の結果が 2 つあります（後の $($f.FullName) を使う）"
        }
        $map[$doc.E2E] = $doc
    }
    return $map
}

$stub = Read-E2EResults $StubDir 'スタブ'
$kck = Read-E2EResults $KckDir 'Keycloak'
$diff = Import-PowerShellDataFile $DiffFile

Write-Output ''
Write-Output '=== IdP（スタブと Keycloak）の E2E の比較（#726） ==='
Write-Output "  スタブ   : $StubDir"
Write-Output "  Keycloak : $KckDir"
Write-Output "  決めた違い : $DiffFile"
Write-Output ''

$rows = @()
$names = @(@($stub.Keys) + @($kck.Keys) | Sort-Object -Unique)
if ($names.Count -eq 0) { Add-CompareWarning '比べる結果がありません（e2e_*.json が、どちらにも無い）' }

foreach ($e2e in $names)
{
    $s = $stub[$e2e]
    $k = $kck[$e2e]
    if (-not $s -or -not $k)
    {
        $missing = if (-not $s) { 'スタブ' } else { 'Keycloak' }
        Add-CompareWarning "${e2e}: $missing の回の結果がありません（前提で止まったか、回していない）"
        $rows += [pscustomobject]@{ E2E = $e2e; スタブ = $(if ($s) { @($s.Cases).Count } else { '-' }); Keycloak = $(if ($k) { @($k.Cases).Count } else { '-' }); 決めた差 = '-'; 判定 = '比べられない' }
        continue
    }

    # **同じ条件で回した結果どうしでなければ、差に意味が無い**
    $sFilter = ConvertTo-Json -InputObject $s.Filter -Compress
    $kFilter = ConvertTo-Json -InputObject $k.Filter -Compress
    if ($s.Platform -ne $k.Platform -or $sFilter -ne $kFilter)
    {
        Add-CompareWarning "${e2e}: 回した条件が違います（スタブ $($s.Platform) $sFilter / Keycloak $($k.Platform) $kFilter）"
        $rows += [pscustomobject]@{ E2E = $e2e; スタブ = @($s.Cases).Count; Keycloak = @($k.Cases).Count; 決めた差 = '-'; 判定 = '比べられない' }
        continue
    }

    $sCases = @{}; foreach ($c in @($s.Cases)) { $sCases[$c.Name] = $c.Result }
    $kCases = @{}; foreach ($c in @($k.Cases)) { $kCases[$c.Name] = $c.Result }
    $before = $warnings.Count
    $expected = 0

    $rule = $diff[$e2e]
    if (-not $rule) { $rule = @{ StubOnly = @(); KckOnly = @() } }

    # 片方にしか無いケースを、決めた違いに当てる
    foreach ($side in @(
        @{ Label = 'スタブ'; Mine = $sCases; Other = $kCases; Rules = @($rule.StubOnly) },
        @{ Label = 'Keycloak'; Mine = $kCases; Other = $sCases; Rules = @($rule.KckOnly) }))
    {
        $hit = @{}
        foreach ($name in @($side.Mine.Keys | Sort-Object))
        {
            if ($side.Other.ContainsKey($name)) { continue }
            $matched = @($side.Rules | Where-Object { $name -like $_.Pattern })
            if ($matched.Count -gt 0)
            {
                $expected++
                foreach ($m in $matched) { $hit[$m.Pattern] = $true }
            }
            else
            {
                Add-CompareWarning "${e2e}: $($side.Label) の回にだけ、決めていないケースがあります : $name"
            }
        }
        foreach ($r in $side.Rules)
        {
            if (-not $hit.ContainsKey($r.Pattern))
            {
                Add-CompareWarning "${e2e}: $($side.Label) の回にだけあるはずのケースが出ませんでした : $($r.Pattern)（$($r.Reason)。違いが無くなったなら IdpCaseDiff.psd1 と README.md 2.5 節から消す）"
            }
        }
    }

    # 両方で回したケースの結果
    foreach ($name in @($sCases.Keys | Sort-Object))
    {
        if ($kCases.ContainsKey($name) -and $sCases[$name] -ne $kCases[$name])
        {
            Add-CompareWarning "${e2e}: 結果が違います : $name（スタブ $($sCases[$name]) / Keycloak $($kCases[$name])）"
        }
    }

    $judge = if ($warnings.Count -eq $before) { 'OK' } else { '警告 ' + ($warnings.Count - $before) + ' 件' }
    $rows += [pscustomobject]@{ E2E = $e2e; スタブ = $sCases.Count; Keycloak = $kCases.Count; 決めた差 = $expected; 判定 = $judge }
}

Write-Output ''
Write-SummaryTable $rows
Write-Output ''
Write-Output '  （件数は、結果の表の件数。決めた差 = 片方の回にだけあり、IdpCaseDiff.psd1 に決めてあるケースの数）'

if ($onGha -and $env:GITHUB_STEP_SUMMARY)
{
    $md = New-Object System.Collections.Generic.List[string]
    $md.Add('## IdP（スタブと Keycloak）の E2E の比較（#726）')
    $md.Add('')
    $md.Add('| E2E | スタブ | Keycloak | 決めた差 | 判定 |')
    $md.Add('|---|---|---|---|---|')
    foreach ($r in $rows) { $md.Add("| $($r.E2E) | $($r.スタブ) | $($r.Keycloak) | $($r.決めた差) | $($r.判定) |") }
    if ($warnings.Count -gt 0)
    {
        $md.Add('')
        $md.Add('**警告**')
        $md.Add('')
        foreach ($w in $warnings) { $md.Add("- $w") }
    }
    [IO.File]::AppendAllText($env:GITHUB_STEP_SUMMARY, (($md -join "`n") + "`n"), (New-Object Text.UTF8Encoding $false))
}

Write-Output ''
if ($warnings.Count -eq 0)
{
    Write-Output '  決めた違いのほかに、差はありません'
    exit 0
}
Write-Output "  警告 $($warnings.Count) 件"
if ($Strict) { exit 1 }
exit 0
