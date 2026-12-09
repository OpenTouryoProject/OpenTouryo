# IdP（スタブと Keycloak）で、回すケースが違うと決めているもの（#726）。
#
#   **CompareIdpE2E.ps1 が読む。** 2 つの回の結果（e2e_<E2E>.json）の差のうち、ここに無いものを警告する。
#   ここにあるのに差が出なかったものも警告する（違いが無くなったなら、ここと README.md 2.5 節の表から消す）。
#   **README.md 2.5 節の「スタブとの違い」「IdP ごとのケースの数」と合わせる。**
#
#   Pattern : ケースの名前（結果の表の「結果」「内容」以外の列を ' | ' でつないだもの。Idp.ps1 の Write-E2EResult）に -like で当てる
#   Reason  : 違う理由（警告・まとめに出す）
#
#   作成者 ：玄人 幸道（2026/11/29。#726）
@{
    MvcFapi1E2E = @{
        # **スタブは、fapi1 の登録に JARM の認可要求だけを受ける**（MultiPurposeAuthSite#381。FAPI 1.0 Advanced §5.2.2 の 2）。
        #   response_mode=query の正常を「IdP が断る」対照に替え、query での State・Challenge の対照は省く（MvcFapi1E2E.ps1 の「ケース」）
        StubOnly = @(
            @{ Pattern = '* / query | 対照（NonJarm）'; Reason = 'スタブは JARM でない認可要求を断る（MultiPurposeAuthSite#381）' }
        )
        KckOnly  = @(
            @{ Pattern = '* / query | 正常';             Reason = 'Keycloak は JARM でない認可要求（response_mode=query）も通す' }
            @{ Pattern = '* / query | 対照（State）';     Reason = '同上（スタブでは、query の対照まで進まない）' }
            @{ Pattern = '* / query | 対照（Challenge）'; Reason = '同上' }
        )
    }

    MvcFapi2E2E = @{
        StubOnly = @(
            @{ Pattern = 'ros / * | *'; Reason = '/ros は MPAS 独自（Keycloak の Discovery に request_object_endpoint が無い）' }
        )
        KckOnly  = @()
    }

    CliLoginE2E = @{
        StubOnly = @(
            @{ Pattern = '* | jwtbearer | *'; Reason = 'Keycloak に JWT Bearer の認可グラント（RFC 7523 §2.1）が無い' }
            #   **MPAS の既知の不適合を確かめるケース**（Keycloak は秘密を持たないクライアントの PAR を受けるので、断られることを見られない）
            @{ Pattern = 'SpRp_CLI2 (net10.0) | pkce | 既知の不適合'; Reason = 'MPAS が、秘密を持たないクライアントの PAR を断る（MultiPurposeAuthSite#507）' }
        )
        KckOnly  = @()
    }

    ExternalLoginE2E = @{
        StubOnly = @()
        KckOnly  = @()
    }
}
