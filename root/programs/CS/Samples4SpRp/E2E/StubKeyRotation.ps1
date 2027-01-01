<#
.SYNOPSIS
    MPAS のスタブを、新しい署名の鍵で起こし直す（鍵の入れ替えの E2E。-KeyRotation）。E2E から dot-source する（#752）。

.DESCRIPTION
    ＜何をするか＞
      **MPAS が id_token・access_token の署名の鍵を入れ替えたとき、RP が jwks_uri を読み直して受けるか**を確かめるための手順。
      Mvc2E2E.ps1（#762）から切り出し、Spa2E2E.ps1・ExternalLoginE2E.ps1 も使う（#752）。

      **新しい鍵の作り方**（MPAS のファイルは変えない）：スタブが読むリソース（STUB_RESOURCE_DIR。既定は C:/root/files/resource）の
      X509 と MultiPurposeAuthSite（Log を除く）を写し、

      | 差し替えるファイル | 差し替える元 |
      |---|---|
      | X509\SHA256RSA_Server.pfx・.cer（署名の鍵） | X509\SHA256RSA_Upstream.pfx・.cer |
      | MultiPurposeAuthSite\JwkSet.json（jwks_uri の中身） | MultiPurposeAuthSite\JwkSet_Upstream.json（新しい鍵と、元の鍵を並べたもの） |

      その写しを STUB_RESOURCE_DIR にして、スタブを起こし直す。**利用者などの状態は、起こし直すと消える**（スタブはメモリに持つ）。
      **終わったら、元の鍵で起こし直す**（後の E2E が、元の鍵の前提で動くため）。

      | 関数 | 何をするか |
      |---|---|
      | Get-JwtKid | JWT のヘッダの kid |
      | Get-StubResourceSource | 元のリソースの場所 |
      | Test-StubRotationResource | 新しい鍵のファイルが在るか（足りないものの一覧） |
      | New-RotatedResource | 新しい鍵のリソースを作る（作った JWK Set の kid の一覧を返す） |
      | Restart-Stub | スタブを、指定したリソース（空なら元のまま）で起こし直し、Discovery が応答するまで待つ |

    ＜前提＞
      Idp.ps1 を先に dot-source しておく（Test-E2EOnLinux・Get-E2EHiddenWindow を使う）。

.NOTES
    作成者          ：玄人 幸道
    更新履歴        ：
     日時        更新者            内容
     ----------  ----------------  -------------------------------------------------
     2026/12/10  玄人 幸道         新規（Mvc2E2E.ps1 の -KeyRotation から切り出した。Discovery の待ちは curl で見る。#752）
     2026/12/31  玄人 幸道         元のリソースの場所で、引数の MPAS の場所が空なら環境変数 OT_MPAS_PATH を使う（Linux の CI で C:/ を探して落ちた。#870）
#>

# JWT のヘッダの kid（読めなければ $null）
function Get-JwtKid([string]$jwt)
{
    if (-not $jwt) { return $null }
    $h = ($jwt -split '\.')[0].Replace('-', '+').Replace('_', '/')
    switch ($h.Length % 4) { 2 { $h += '==' } 3 { $h += '=' } }
    try { $json = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($h)) } catch { return $null }
    $m = [regex]::Match($json, '"kid"\s*:\s*"([^"]*)"')
    if ($m.Success) { return $m.Groups[1].Value }
    return $null
}

# **元のリソース**：スタブに渡しているもの（STUB_RESOURCE_DIR）。無ければ、Linux の上は MPAS の root/files/resource、Windows は C:/root/files/resource
#   MPAS の場所は、引数 ＞ 環境変数 OT_MPAS_PATH（StubCompose.ps1 がスタブを起動するときと同じ。CI は OT_MPAS_PATH だけを設定する。#870）
function Get-StubResourceSource([string]$mpasRoot)
{
    if ($env:STUB_RESOURCE_DIR) { return $env:STUB_RESOURCE_DIR }
    if (-not $mpasRoot) { $mpasRoot = $env:OT_MPAS_PATH }
    if ((Test-E2EOnLinux) -and $mpasRoot) { return (Join-Path $mpasRoot 'root/files/resource') }
    return 'C:/root/files/resource'
}

# 新しい鍵のファイルが在るか（足りないものの一覧。在れば空）
function Test-StubRotationResource([string]$source)
{
    $lack = @()
    foreach ($f in 'X509\SHA256RSA_Upstream.pfx', 'X509\SHA256RSA_Upstream.cer', 'MultiPurposeAuthSite\JwkSet_Upstream.json')
    {
        if (-not (Test-Path (Join-Path $source $f))) { $lack += "新しい鍵がありません : $(Join-Path $source $f)" }
    }
    return $lack
}

# 新しい鍵のリソースを作る（元のリソースから、スタブが読むフォルダだけを写し、RSA の署名の鍵と JWK Set を差し替える）。
#   作った JWK Set の kid の一覧を返す
function New-RotatedResource([string]$source, [string]$dest)
{
    if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
    New-Item -ItemType Directory -Force (Join-Path $dest 'X509') | Out-Null
    Copy-Item (Join-Path $source 'X509\*') (Join-Path $dest 'X509') -Force
    # MultiPurposeAuthSite の下は、Log（大きい）を除いて写す
    $mpas = Join-Path $dest 'MultiPurposeAuthSite'
    New-Item -ItemType Directory -Force (Join-Path $mpas 'Log') | Out-Null
    Get-ChildItem (Join-Path $source 'MultiPurposeAuthSite') | Where-Object { $_.Name -ne 'Log' } |
        ForEach-Object { Copy-Item $_.FullName $mpas -Recurse -Force }

    Copy-Item (Join-Path $source 'X509\SHA256RSA_Upstream.pfx') (Join-Path $dest 'X509\SHA256RSA_Server.pfx') -Force
    Copy-Item (Join-Path $source 'X509\SHA256RSA_Upstream.cer') (Join-Path $dest 'X509\SHA256RSA_Server.cer') -Force
    Copy-Item (Join-Path $source 'MultiPurposeAuthSite\JwkSet_Upstream.json') (Join-Path $mpas 'JwkSet.json') -Force

    return @([regex]::Matches([IO.File]::ReadAllText((Join-Path $mpas 'JwkSet.json')), '"kid"\s*:\s*"([^"]*)"') | ForEach-Object { $_.Groups[1].Value })
}

# スタブを、指定したリソース（空なら元のまま）で起こし直し、Discovery が応答するまで待つ（起きれば $true）
#   $e2eDir : E2E フォルダ（..\container\Stub の場所を決める）。$log : 出力を受けるファイルの頭
function Restart-Stub([string]$e2eDir, [string]$discovery, [string]$resourceDir, [string]$log)
{
    $compose = (Resolve-Path (Join-Path $e2eDir '..\container\Stub\StubCompose.ps1')).Path
    # **別のプロセスで動かし、出力はファイルに受ける**（このスクリプトの中で & で呼ぶと、5.1 では ErrorActionPreference = Stop の下で、
    #   docker が標準エラーに書く進み具合がエラーとして扱われ、止まる）。PowerShell は、呼んだスクリプトと同じもの（5.1 か 7）
    $shell = (Get-Process -Id $PID).Path
    $hidden = Get-E2EHiddenWindow
    $saved = $env:STUB_RESOURCE_DIR
    try
    {
        foreach ($action in 'Down', 'Up')
        {
            if ($action -eq 'Up' -and $resourceDir) { $env:STUB_RESOURCE_DIR = $resourceDir }
            $p = Start-Process $shell -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$compose`"", '-Action', $action `
                -PassThru -Wait @hidden -RedirectStandardOutput "$log.$action.txt" -RedirectStandardError "$log.$action.err.txt"
            if ($p.ExitCode -ne 0) { return $false }
        }
    }
    finally
    {
        # Remove-Item で消す（PowerShell 7 で $null を設定すると空の値で残る。#744）
        if ($saved) { $env:STUB_RESOURCE_DIR = $saved } else { Remove-Item Env:\STUB_RESOURCE_DIR -ErrorAction SilentlyContinue }
    }

    # スタブの証明書は開発用なので、curl の -k で受ける
    $curl = $(if (Test-E2EOnLinux) { 'curl' } else { 'curl.exe' })
    for ($i = 0; $i -lt 120; $i++)
    {
        Start-Sleep -Seconds 1
        $code = & $curl -sk -o "$log.probe.txt" -w '%{http_code}' --max-time 10 $discovery
        if ($LASTEXITCODE -eq 0 -and $code -eq '200') { return $true }
    }
    return $false
}
