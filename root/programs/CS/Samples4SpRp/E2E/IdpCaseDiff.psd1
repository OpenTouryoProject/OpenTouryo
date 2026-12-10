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
#   更新   ：玄人 幸道（2026/12/10。FAPI1 の pkce の PublicClient、FAPI2 の ros の Ros。#767）
@{
    MvcFapi1E2E = @{
        # **スタブは、fapi1 の登録に JARM の認可要求だけを受ける**（MultiPurposeAuthSite#381。FAPI 1.0 Advanced §5.2.2 の 2）。
        #   response_mode=query の正常を「IdP が断る」対照に替え、query での State・Challenge の対照は省く（MvcFapi1E2E.ps1 の「ケース」）。
        #   **スタブは、fapi1 の登録に署名した Request Object を求める**（MultiPurposeAuthSite#498）ので、
        #   pkce（公開クライアント。鍵を持たない）の正常を「IdP が断る」対照（PublicClient）に替え、pkce の書き換えの対照は省く（#767）
        StubOnly = @(
            @{ Pattern = '* / query | 対照（NonJarm）';     Reason = 'スタブは JARM でない認可要求を断る（MultiPurposeAuthSite#381）' }
            @{ Pattern = 'pkce / * | 対照（PublicClient）'; Reason = 'スタブは署名した Request Object を伴わない fapi1 の認可要求を断る（MultiPurposeAuthSite#498。公開クライアントは鍵を持たない）' }
        )
        KckOnly  = @(
            @{ Pattern = '* / query | 正常';             Reason = 'Keycloak は JARM でない認可要求（response_mode=query）も通す' }
            @{ Pattern = '* / query | 対照（State）';     Reason = '同上（スタブでは、query の対照まで進まない）' }
            @{ Pattern = '* / query | 対照（Challenge）'; Reason = '同上' }
            @{ Pattern = 'pkce / query.jwt | *';          Reason = 'Keycloak は FAPI を強制せず、公開クライアントの平文のクエリも通す（スタブでは対照 PublicClient。#767）' }
        )
    }

    MvcFapi2E2E = @{
        StubOnly = @(
            @{ Pattern = 'ros / * | *'; Reason = '/ros は MPAS 独自（Keycloak の Discovery に request_object_endpoint が無い）。スタブでは、PAR を使わない認可要求を断る対照（Ros。MultiPurposeAuthSite#497。#767）' }
        )
        KckOnly  = @()
    }

    CliLoginE2E = @{
        StubOnly = @(
            @{ Pattern = '* | jwtbearer | *'; Reason = 'Keycloak に JWT Bearer の認可グラント（RFC 7523 §2.1）が無い' }
        )
        KckOnly  = @()
    }

    Mvc2E2E = @{
        # **SAML2 のケースは、スタブだけ**（Keycloak の realm に、SpRp_MVC2 の SAML2 の client を登録していない。#762）
        StubOnly = @(
            @{ Pattern = 'saml2* | *'; Reason = 'Keycloak の realm に、SpRp_MVC2 の SAML2 の client が無い' }
        )
        KckOnly  = @()
    }

    ExternalLoginE2E = @{
        StubOnly = @()
        KckOnly  = @()
    }
}
