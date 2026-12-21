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
#            玄人 幸道（2026/12/19。Keycloak も client policy で FAPI1 の公開クライアントを断るので、pkce の違いを消した。#771）
#            玄人 幸道（2026/12/20。SpRp_MVC の一般の OIDC（MvcOidcE2E）を足した。違いは無い。#772）
#            玄人 幸道（2026/12/20。ヘッドレス ブラウザの E2E（Spa2E2E・BrowserLoginE2E）を足した。違いは無い。#764）
@{
    MvcFapi1E2E = @{
        # **スタブは、fapi1 の登録に JARM の認可要求だけを受ける**（MultiPurposeAuthSite#381。FAPI 1.0 Advanced §5.2.2 の 2）。
        #   response_mode=query の正常を「IdP が断る」対照に替え、query での State・Challenge の対照は省く（MvcFapi1E2E.ps1 の「ケース」）。
        #   pkce（公開クライアント）は、どの IdP も断る（対照 PublicClient。スタブは MultiPurposeAuthSite#498、Keycloak は realm の client policy。#771）ので、違いに挙げない
        StubOnly = @(
            @{ Pattern = '* / query | 対照（NonJarm）';     Reason = 'スタブは JARM でない認可要求を断る（MultiPurposeAuthSite#381）' }
        )
        KckOnly  = @(
            @{ Pattern = '* / query | 正常';             Reason = 'Keycloak は JARM でない認可要求（response_mode=query）も通す（client policy から、response_mode=jwt だけを受ける確かめを外した。#771）' }
            @{ Pattern = '* / query | 対照（State）';     Reason = '同上（スタブでは、query の対照まで進まない）' }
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

    # **SpRp_MVC の一般の OIDC は、IdP によらず同じケース**（Mvc2E2E の OIDC のケースと対。#772）
    MvcOidcE2E = @{
        StubOnly = @()
        KckOnly  = @()
    }

    ExternalLoginE2E = @{
        StubOnly = @()
        KckOnly  = @()
    }

    # **ヘッドレス ブラウザの E2E は、IdP によらず同じケース**（CI は chromium・net10.0 だけ。#764）
    Spa2E2E = @{
        StubOnly = @()
        KckOnly  = @()
    }

    BrowserLoginE2E = @{
        StubOnly = @()
        KckOnly  = @()
    }
}
