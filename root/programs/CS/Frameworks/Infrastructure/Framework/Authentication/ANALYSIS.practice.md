# ANALYSIS.practice.md — 品質確保のプラクティスの一覧（認証の部品の確かめ方の一覧）

対象: 認証の部品。`Touryo.Infrastructure.Public.Security`（`Public/Security/`。JOSE の `Jwt` と、XML 署名の `Xml`）と `Touryo.Infrastructure.Framework.Authentication`（`Framework/Authentication/`。JWT の検証・OAuth 2.0・OIDC・SAML 2.0）、それと、その確かめ方（テスト・CI・文書） / 最終更新: 2027-01-02（#852 で作成し、出典の拾い漏れを別のモデルでレビューして 10 行を足し、2 行の状態を直した。一部・未の 35 行を #872〜#882 に起票した。#878・#879 で、6 節の 4 行を当てた。#875 で、4 節・5 節の 4 行を当てた。#873 で、2 節・4 節の 2 行を当てた。#872 で、1 節・4 節の 4 行を当てた）

上位: [`Framework/ANALYSIS.md`](../ANALYSIS.md)（8 節 認証）・[`Public/Security/ANALYSIS.md`](../../Public/Security/ANALYSIS.md) / 品質の羅針盤: [`QUALITY.md`](../../../../../../../QUALITY.md) 1 節（リスク「高」）
要求の一覧: [`ANALYSIS.requirement.md`](ANALYSIS.requirement.md)（JWT の検証・OAuth 2.0・OIDC・SAML 2.0）・[`Public/Security/ANALYSIS.requirement.md`](../../Public/Security/ANALYSIS.requirement.md)（JOSE） /
脅威の一覧: [`ANALYSIS.threat.md`](ANALYSIS.threat.md)（RFC 9700・OIDC Core 16・RFC 9449 11・SAML 2.0・RFC 6819・FAPI 2.0 の攻撃者モデル・形式的な分析・NIST SP 800-63C-4）・[`Public/Security/ANALYSIS.threat.md`](../../Public/Security/ANALYSIS.threat.md)（RFC 8725）

**認証の部品の品質を確かめるプラクティスを、外の出典（規格・RFC・論文・ツールの文書）から 1 行ずつ起こし、それぞれを「当てた」か「当てないと決めた（理由つき）」かで閉じる。**
要求の一覧と脅威の一覧は、仕様の文面から行を起こす。本書は、どの出典をどの一覧で当てたかの一段上の表である。

- **一覧の出どころを、AI の内側でなく外の出典に置く。** 形は、汎用認証サイト（MultiPurposeAuthSite）の一覧（`root/programs/ANALYSIS-IdP/ANALYSIS-IdP.practice.md`。MultiPurposeAuthSite#557）に揃える
- **部品の判定の基準は、汎用認証サイトから独立に持つ**（#756 と同じ理由）。部品は、汎用認証サイト（OP・IdP の側）と `Samples4SpRp`・利用者のアプリ（RP・SP の側）の両方で使われ、使う側で確かめると、同じ部品どうしで仕様の読み違いを共有しうる
- **要件・脅威の 1 つずつは、本書に写さない。** 本書の 1 行は「出典 × 章」で、当否の細目は、当て方の列が指す一覧（`OTR-REQ-…`・`OTR-THR-…`）が持つ
- **本書は公開ファイルである。** 未修正のセキュリティの弱点は書かない（[`AGENTS.md`](../../../../../../../AGENTS.md)「セキュリティの指摘は、公開される前に確認を取る」）。当てて弱点が見つかったら、行を書く前に人に報告する

## 書き方

- **ID**：`PRC-<出典>-<章>`（例 `PRC-ASVS-V9`）。**ID は変えない**（起票の本文から引くため）。行を足すときは、出典の章で新しい ID を作る。
  汎用認証サイトの一覧と同じ出典の行は、同じ ID にする（2 つの一覧を突き合わせやすくするため。どちらの一覧の行かは、ファイルで分かる）
- **出典**：一次情報（規格・RFC・論文・ツールの文書）と版・節。**二次情報だけの行は作らない。** 版と節は、作った日（2026-12-31）に原典で確かめた（各節の冒頭に URL）
- **当て方**：部品のどこに、何で当てたか（一覧の ID・NUnit のクラス・Golden・CI のワークフロー・文書）
- **状態**
  - **当てた**：出典の章の項目ごとに当否を付けた一覧があり、全項目に判定がある（判定が「不適合」の項目は、その一覧が Issue を持つ）。または、道具を CI で回している
  - **一部**：章の一部の項目だけを当てたか、個々の Issue で直しただけで、章の項目ごとの一覧が無い
  - **未**：当てていない
  - **当てない（理由）**：当てないと決めた。理由と、当てるなら要るものを括弧に書く
  - **人が決める**：AI だけでは閉じない（費用・外部との契約・公開の方針・目標の水準が絡む）
- **起票**：当てる作業の Issue と、当てて見つかった不具合の Issue。「（未起票）」は、起票の文面を用意する前のもの
- **一部・未の行は起票する。** 当てる手順が同じ行は 1 つの Issue にまとめてよい（MultiPurposeAuthSite#557 と同じ）。**起票の本文には、元の行の ID（`PRC-…`）を全部書く**

---

## 1. 仕様の MUST（要求の一覧）

原典：各一覧の節の冒頭に、版と URL を書いた（#756 で確かめた）。ここでは、一覧に節が無い仕様の版だけを書く。
FAPI 2.0 Security Profile（Final。2025-02-22）<https://openid.net/specs/fapi-security-profile-2_0-final.html>、
RFC 8705 OAuth 2.0 Mutual-TLS Client Authentication and Certificate-Bound Access Tokens <https://www.rfc-editor.org/rfc/rfc8705>、
Conformance Requirements for the OASIS SAML V2.0（`saml-conformance-2.0-os`。OASIS Standard。2005-03-15）<https://docs.oasis-open.org/security/saml/v2.0/saml-conformance-2.0-os.pdf>。

| ID | プラクティス | 出典 | 当て方 | 状態 | 起票 |
|---|---|---|---|---|---|
| PRC-SPEC-JOSE | JOSE（JWS・JWE・JWK・JWA・JWK Thumbprint）の MUST を 1 行 1 要求で抜き出し、要求ごとに測る単体テストを持つ | RFC 7515・RFC 7516・RFC 7517・RFC 7518・RFC 7638 | [`Public/Security/ANALYSIS.requirement.md`](../../Public/Security/ANALYSIS.requirement.md) の 1〜3 節（`OTR-REQ-…`。80 行。要確認・無い・不適合は 0）、`TestPublic/Security/Jwt/` の `*RequirementTests` | 当てた | #756 |
| PRC-SPEC-JWT | 受ける JWT（ID トークン・アクセス トークン・JARM・クライアントの assertion・要求オブジェクト）の MUST を抜き出し、測る | RFC 7519・RFC 7523・RFC 10070・RFC 9101・RFC 9068、OpenID Connect Core 1.0・JARM | [`ANALYSIS.requirement.md`](ANALYSIS.requirement.md) の 2 節（53 行。要確認・無い・不適合は 0） | 当てた | #756 |
| PRC-SPEC-OAUTH | OAuth 2.0 のクライアントが送る要求と、認可サーバ・リソース サーバを助ける関数の MUST を抜き出し、測る | RFC 6749・RFC 6750・RFC 7617・RFC 7636・RFC 7009・RFC 7662（`OTR-REQ-RFC7662-*` の行は無く、RFC 7009・RFC 6749 の行が兼ねる）・RFC 9126・RFC 9207 | 同 3 節（33 行。同上） | 当てた | #756 |
| PRC-SPEC-GRANT | DPoP・CIBA・デバイス グラントの MUST を抜き出し、測る | RFC 9449、CIBA Core 1.0、RFC 8628 | 同 4 節（66 行。同上） | 当てた | #756 |
| PRC-SPEC-META | 動的登録・メタデータ・鍵の取得の MUST を抜き出し、測る | RFC 7591・RFC 7592・RFC 8414、OpenID Connect Discovery 1.0 | 同 5 節（19 行。同上） | 当てた | #756 |
| PRC-SPEC-SAML | SAML 2.0 の Web Browser SSO（HTTP-Redirect・HTTP-POST）の MUST を、SP・IdP の役ごとに抜き出し、測る | SAML 2.0 Core・Bindings・Profiles・Metadata（Errata 05 の文面） | 同 1 節（60 行。同上）、署名の組の表（1.7 節） | 当てた | #756 |
| PRC-SPEC-MUST-OTHER | 部品が実装しているが、要求の一覧に節の無い仕様の MUST を抜き出す | RFC 8705（`AccessToken` が `cnf` の `x5t#S256` を読んで返す） | 要求の一覧の 7 節（11 行。測る 1・一部 1・測らない 9。不適合は無い。接続・証明書の照合・縛りの強制は、使う側と認可サーバの役） | 当てた | #872 |
| PRC-SPEC-FAPI2 | FAPI 2.0 のクライアント・リソース サーバの要件と、暗号と鍵の要件に照らす | FAPI 2.0 Security Profile §5.3.3（Requirements for clients）・§5.3.4（Requirements for resource servers）・§5.4（Cryptography and secrets） | 要求の一覧の 8 節（5.2.1・5.3.3・5.3.4・5.4 の 35 行。測る 10・一部 8・測らない 17。不適合は無い。方式を選ぶ要件は使う側とし、部品の口の行（3〜7 節と JOSE の一覧）を指す） | 当てた | #872 |
| PRC-SAML-CONF | SAML の適合の要件（実装の型ごとの機能の表・識別子・暗号化した要素・署名と暗号の alg）に照らす | saml-conformance-2.0-os §3（Conformance Matrix。3.2 Feature Matrix ほか）・§4（XML Digital Signature and Encryption Conformance） | 要求の一覧の 10 節（17 行。測る 3・一部 3・測らない 11。不適合は無い。部品は適合の要件のどの型にも当たらない。SHA-1 を既定で受けないのは 2005 年の版と違い、理由を書いた：#822） | 当てた | #872 |

## 2. 脅威モデル（脅威の一覧）

原典：各一覧の節の冒頭に、版と URL を書いた（#756 で確かめた）。ここでは、一覧に節が無い原典の版だけを書く。
RFC 7515〜RFC 7519（2015-05。RFC 7518 は RFC 9864 が、RFC 7519 は RFC 7797・RFC 8725 が更新した）の Security Considerations、
RFC 6819 <https://www.rfc-editor.org/rfc/rfc6819>（Informational。2013-01。RFC 9700 が更新した）、
STRIDE（Microsoft Threat Modeling Tool）<https://learn.microsoft.com/en-us/azure/security/develop/threat-modeling-tool-threats>。

| ID | プラクティス | 出典 | 当て方 | 状態 | 起票 |
|---|---|---|---|---|---|
| PRC-RFC8725 | JWT の攻撃ごとに、対策と測るテストを持つ | RFC 8725 §2・§3 | [`Public/Security/ANALYSIS.threat.md`](../../Public/Security/ANALYSIS.threat.md) の 1 節（`OTR-THR-RFC8725-*`。18 行。要確認・無い・不適合は 0） | 当てた | #756・#813〜#820 |
| PRC-RFC9700-4 | OAuth 2.0 の攻撃ごとに、部品の役（クライアント・認可サーバとリソース サーバを助ける関数）で対策と測るテストを持つ | RFC 9700 §4 | [`ANALYSIS.threat.md`](ANALYSIS.threat.md) の 1 節（21 行。同上） | 当てた | #756 |
| PRC-OIDC-16 | OIDC の攻撃ごとに、対策と測るテストを持つ | OpenID Connect Core 1.0 §16 | 同 2 節（22 行。同上） | 当てた | #756 |
| PRC-RFC9449-11 | DPoP の攻撃ごとに、対策と測るテストを持つ | RFC 9449 §11 | 同 3 節（11 行。同上） | 当てた | #756 |
| PRC-SAMLSEC | SAML の脅威（Assertion とプロトコル・HTTP-Redirect と HTTP-POST の Binding）ごとに、対策と測るテストを持つ | saml-sec-consider-2.0-os | 同 4.1 節（14 行。同上。Artifact・SOAP・PAOS の Binding は、部品が持たないので行が無い）。XML への攻撃の型は 4.2 節（9 行） | 当てた | #756 |
| PRC-JOSE-SEC | JOSE の各仕様の Security Considerations の節ごとに、対策と測るテストを持つ | RFC 7515 §10（10.1〜10.13）・RFC 7516 §11（11.1〜11.5）・RFC 7517 §9（9.1〜9.4）・RFC 7518 §8（8.1〜8.14）・RFC 7519 §11（11.1・11.2） | [`Public/Security/ANALYSIS.threat.md`](../../Public/Security/ANALYSIS.threat.md) の 3 節（`OTR-THR-RFC7515-*`・`OTR-THR-RFC7516-*`・`OTR-THR-RFC7517-*`・`OTR-THR-RFC7518-*`・`OTR-THR-RFC7519-*`。31 行。要確認・無い は 0。ほかの節を指すだけの節は、指す先の行が持つ）。鍵の乱数と比べ方の時間は同 2 節、alg の検証は同 1 節の行と判定を揃えた | 当てた（不適合だった 1 行（RFC 7515 10.12：JSON の文法に合わない入力を受ける）は #890 で直した） | #873・#890 |
| PRC-FAPI2-AM | FAPI 2.0 の攻撃者モデルの攻撃者ごとに、部品の役（クライアント・リソース サーバ）で守れているかを持つ | FAPI 2.0 Attacker Model（Final。2025-02-22）<https://openid.net/specs/fapi-attacker-model-2_0-final.html> | 脅威の一覧の 7 節（目標ごと・攻撃者ごとの 10 行。汎用認証サイトの `THR-FAPI2AM-*` と同じ ID の形） | 当てた（一部 8 行・測らない 2 行。不適合は無い。#874） | #874 |
| PRC-RFC6819 | OAuth 2.0 の脅威（RFC 6819 §4）と対策（§5）のうち、部品の役に当たるものに照らす | RFC 6819 §4・§5 | 脅威の一覧の 6 節（§4 の脅威ごとの 50 行。RFC 9700 が更新した分は 1 節の行を関連に書いた） | 当てた（測る 5 行・一部 12 行・測らない 33 行。不適合は無い。#874） | #874 |
| PRC-TM-STRIDE | 手法で脅威を引き出す：部品の入口（受ける JWT・JWE・SAML の応答と要求・メタデータ・JWK Set）ごとに、外の出典の一覧で拾えない脅威を探す | STRIDE | —（脅威の一覧は、仕様が挙げる脅威から書き、手法で引き出していない） | 未 | #876 |

## 3. 検証基準（OWASP ASVS 5.0.0）

原典：OWASP Application Security Verification Standard 5.0.0（2025-05-30。2026-12-31 の時点で最新の安定版）<https://github.com/OWASP/ASVS/tree/v5.0.0/5.0/en>。章は V1〜V17。
**部品に口がある章は、V1（Encoding and Sanitization のうち、XML を読む・作る要件）・V9（Self-contained Tokens。7 要件）・V10（OAuth and OIDC。36 要件）・V11（Cryptography。24 要件）・V12（Secure Communication）・V15（Secure Coding and Architecture）である。** どの章も、要件ごとの行は無い。

| ID | プラクティス | 出典 | 当て方 | 状態 | 起票 |
|---|---|---|---|---|---|
| PRC-ASVS-LEVEL | 部品に当てる水準（L1・L2・L3）を決める | ASVS 5.0.0 の水準 | —（汎用認証サイトの一覧は L1・L2 を当てている） | 未（方針は 2026-12-31 に人が決めた。**水準と、誰が満たせるかの 2 つの軸で分ける**：L1・L2 の要件のうち部品に口があるものは、部品が満たす。L3 の要件のうち部品の中でしか満たせないもの（暗号の実装・既定値・鍵の扱い）は、費用が見合う範囲で部品が満たし、満たさないなら理由を書く。L3 の要件のうち配備・運用・アプリに依るものは、利用者が満たし、部品は拡張の口を用意して文書に書く。`iss` ごとの追加の属性・業務のポリシーは、水準に依らず利用者が実装する（部品は #866 の `classifyKind` のような拡張の口を持つ）。要件ごとの仕分けと当てるのは #877） | #877 |
| PRC-ASVS-V1 | 符号化と、安全な読み込み（XML の読み手の制限・同じ型のデータを読む読み手の解釈を揃える・作る XML の符号化） | ASVS 5.0.0 V1.5.1（L1）・V1.5.3（L3）・V1.2.1（L1） | 脅威の一覧の `OTR-THR-XMLATK-3`・`4`（DTD を処理しない・外部の実体を解決しない。`XmlLib.LoadXmlWithoutDtd`。#770）・`5`・`6`（XML の挿し込み）。V1.5.3 は `PRC-RES-SAMLPARSE` の型に当たる | 一部（要件ごとの行が無い） | #877 |
| PRC-ASVS-V9 | 自己完結型のトークン（出どころと完全性・中身の確かめ） | ASVS 5.0.0 V9（V9.1 Token source and integrity・V9.2 Token content） | RFC 8725 の行（`PRC-RFC8725`）と、要求の一覧の 2 節（`exp`・`nbf`・`aud`・`typ`。#803・#804・#805）が重なる | 一部（要件ごとの行が無い） | #877 |
| PRC-ASVS-V10 | OAuth と OIDC（クライアント・リソース サーバ・認可サーバ・OIDC のクライアント・OP） | ASVS 5.0.0 V10（V10.1〜V10.7） | 要求の一覧の 2〜5 節と、脅威の一覧の 1〜3 節が重なる。部品は、クライアント（V10.2・V10.5）とリソース サーバ（V10.3）の役を持ち、認可サーバ・OP（V10.4・V10.6）は助ける関数だけを持つ。同意（V10.7）は持たない | 一部（同上） | #877 |
| PRC-ASVS-V11 | 暗号（目録・実装・アルゴリズム・ハッシュ・乱数・公開鍵・使用中のデータ） | ASVS 5.0.0 V11（V11.1〜V11.7） | 脅威の一覧の 2 節（定数時間の比べ方・乱数。#735・#799）、鍵の長さ（#749・#816・#828）、`QUALITY.md` 4 節の「署名・暗号」の観点 | 一部（同上） | #877 |
| PRC-ASVS-V12 | 安全な通信（資格情報・トークンを送る先が `https` か） | ASVS 5.0.0 V12 | `UriOperator.IsHttpsOrLoopback`（送る口と取る口。#806・#811）、要求の一覧の 3 節・5 節 | 一部（同上。TLS の設定は使う側と .NET が持つ） | #877 |
| PRC-ASVS-V15 | 安全なコーディングと設計（依存の管理・危ない機能・防御的なコーディング） | ASVS 5.0.0 V15 | 依存の管理は 8 節の行（`PRC-SUP-DEPS`）。正規表現の ReDoS（#766）・並行に使う部品（#837・#839・#840）は `QUALITY.md` 4 節の全般の観点 | 一部（同上） | #877 |
| PRC-ASVS-OTHER | 部品に口が無い章 | ASVS 5.0.0 V1 の残り（V1.1〜V1.4 の HTML・SQL・OS コマンドなど）・V2〜V8（入力と業務のロジック・Web のフロントエンド・API・ファイル・認証・セッション・認可）・V13（構成）・V14（データの保護）・V16（ログとエラー）・V17（WebRTC） | — | 当てない（画面・セッション・利用者の認証・構成・ログは、部品を使う側（汎用認証サイト・利用者のアプリ）が持つ。汎用認証サイトの一覧の 3 節が当てる。部品の口を足したら、その章を当てる） | — |
| PRC-WEBAPP-OTHER | 動くサイト・API・利用者の認証器・プライバシーに当てる出典 | OWASP WSTG v4.2・OWASP API Security Top 10 2023・OWASP ZAP・LINDDUN・FIDO の Conformance Self-Validation Testing（版は汎用認証サイトの一覧の 2・4・6・10・1 節が確かめた） | — | 当てない（どれも、動くサイト・API・認証器を相手にする検査か、個人データの流れの分析で、部品のライブラリに口が無い。汎用認証サイトの一覧が `PRC-WSTG-*`・`PRC-OWASP-API`・`PRC-TOOL-ZAP`・`PRC-TM-LINDDUN`・`PRC-FIDO-CONF` で当てる） | — |

## 4. JWT・OAuth・JOSE の改訂、XML 署名、暗号と連携の指針

原典：draft-ietf-oauth-rfc8725bis-10（2026-08-21。RFC Editor の待ち行列。RFC 8725 を置き換え、RFC 7519 を更新する）<https://datatracker.ietf.org/doc/draft-ietf-oauth-rfc8725bis/>、
draft-ietf-oauth-v2-1-18（2026-12-11。Internet-Draft）<https://datatracker.ietf.org/doc/draft-ietf-oauth-v2-1/>、
XML Signature Best Practices（W3C Working Group Note。2013-04-11）<https://www.w3.org/TR/xmldsig-bestpractices/>、
NIST SP 800-63C-4 Digital Identity Guidelines: Federation and Assertions（Final。2025-07）<https://csrc.nist.gov/pubs/sp/800/63/c/4/final>（節は PDF の目次で確かめた）。

| ID | プラクティス | 出典 | 当て方 | 状態 | 起票 |
|---|---|---|---|---|---|
| PRC-RFC8725BIS | JWT BCP の改訂の草案で足された攻撃・対策に照らす | draft-ietf-oauth-rfc8725bis-10 §2.10〜§2.13・§3.13〜§3.15（RFC 8725 に無い節） | [`Public/Security/ANALYSIS.threat.md`](../../Public/Security/ANALYSIS.threat.md) の 4 節（`OTR-THR-RFC8725BIS-*`。13 行。足された節 §2.10〜§2.13（対策の §3.13〜§3.15）と、付録 A の変わった節 §3.1〜§3.3・§3.10〜§3.12。要確認・無い・不適合は 0）。形の取り違え（§3.14）と `alg` の大文字小文字（§2.11）は、#873 で足したテストで測る | 当てた（草案の -10 に当てた。RFC として出たら、`PRC-RFC8725` の行と脅威の一覧の 1 節・4 節を置き換える） | #873 |
| PRC-OAUTH21 | OAuth 2.1 の草案で、MUST に変わったものと廃止したもの（Implicit・ROPC）に、クライアントの部品を照らす | draft-ietf-oauth-v2-1-18（2026-12-11） | 要求の一覧の 9 節（21 行。測る 4・一部 3・測らない 14。不適合は無い。ROPC の口は 4.0 で外す：#892） | 当てた（RFC として出たら版を直す） | #872 |
| PRC-XMLDSIG-BP | XML 署名の実装の落とし穴（危ない処理は署名を確かめた後・変換の制限・外部の参照・署名した要素だけを使う・DTD）に照らす | XML Signature Best Practices（Best Practice 1〜27） | 脅威の一覧の 4.2.2 節（`OTR-THR-XMLDSIG-BP-1`〜`27`。#875）と 4.2 節（`OTR-THR-XMLATK-*`。#753・#770） | 当てた（脅威の一覧の 4.2.2 節。27 行。#875） | #875 |
| PRC-NIST63C | 連携のアサーションの保護と、RP の側の処理（アサーションの挿し込みの防止・署名・暗号化・宛先の制限・bearer と holder-of-key・鍵の入れ替え）に照らす | NIST SP 800-63C-4 §3.6（鍵の管理）・§3.11.1（Protection From Assertion Injection Attacks）・§3.13（Assertion Protection）・§3.14（Bearer Assertions）・§3.15（Holder-of-Key Assertions）・§6（Threats and Security Considerations） | 脅威の一覧の 9 節（指針の節ごとの 12 行と、§6 の表 3 の 8 行）。個々の MUST は要求の一覧の 1 節（SAML）・2 節（ID トークン）が持つ | 当てた（測る 6 行・一部 8 行・測らない 6 行。不適合は無い。#874） | #874 |
| PRC-RFC9864 | JOSE の alg の拡張と改訂（完全に指定した alg・EdDSA の曲線・本文を符号化しない JWS）に照らす | RFC 9864 Fully-Specified Algorithms for JOSE and COSE（2025-10。RFC 7518・RFC 8037 を更新した）<https://www.rfc-editor.org/rfc/rfc9864>、RFC 8037（EdDSA）、RFC 7797（`b64`） | — | 当てない（部品は EdDSA・`Ed25519`・`Ed448` の alg を持たない（2026-12-31 に `Public/Security`・`Framework/Authentication` を grep して確かめた）。`b64` を挙げた `crit` は、理解できない拡張として断る（#813）。alg を足すなら当てる） | — |
| PRC-XMLDSIG-CORE | XML 署名の仕様の Security Considerations に照らす | XML Signature Syntax and Processing Version 1.1（W3C Recommendation。2013-04-11）<https://www.w3.org/TR/xmldsig-core1/> §8 | 脅威の一覧の 4.2.1 節（`OTR-THR-XMLDSIG-8.1-1`〜`8.4-1`。#875）と 4.2 節（`OTR-THR-XMLATK-1`・`2`・`7`・`8`。`SignedXml2`） | 当てた（脅威の一覧の 4.2.1 節。7 行。#875） | #875 |
| PRC-NIST131A | 暗号のアルゴリズムと鍵の長さの許容（移行の表）に照らす | NIST SP 800-131A Rev. 2 Transitioning the Use of Cryptographic Algorithms and Key Lengths（2019-03）<https://csrc.nist.gov/pubs/sp/800/131/a/r2/final>（Rev. 3 は 2026-12-31 の時点で初期公開草案） | 鍵の長さ（`JwsFactory.RequireAcceptableKeyLength`・`SignedXml2`。#816・#828）、XML 署名の方式の許可リスト（#822） | 一部（表の項目ごとの行が無い。Rev. 3 が出たら版を直す） | #877 |
| PRC-NIST132 | パスワードから鍵を導出する部品（PBKDF2）のソルト・反復の回数に照らす | NIST SP 800-132 Recommendation for Password-Based Key Derivation: Part 1: Storage Applications（2010-12）<https://csrc.nist.gov/pubs/sp/800/132/final> §5.1・§5.2 | `SymmetricCryptography`（#821）、`QUALITY.md` 4 節の「署名・暗号」の観点 | 一部（認証の部品の外の `Public.Security` の部品。節の項目ごとの行が無い） | #877 |
| PRC-RFC10017 | ブラウザで動くアプリ（SPA）の要件に照らす | RFC 10017 OAuth 2.0 for Browser-Based Applications | — | 当てない（部品はブラウザで動かない。SPA の側は `Samples4SpRp` のサンプルで、汎用認証サイトの一覧の 6 節が認可サーバの側を当てる。ブラウザで動く部品を足すなら当てる） | — |

## 5. 既知の攻撃の型（研究）

**研究で見つかった攻撃は、多くが後の仕様と脅威の一覧（4.2 節）に取り込まれた。** 残りを見るのは、論文の攻撃の型ごとに照らすときである。

| ID | プラクティス | 出典 | 当て方 | 状態 | 起票 |
|---|---|---|---|---|---|
| PRC-RES-XSW | SAML の署名の付け替え（XML Signature Wrapping）の型ごとに、SP・IdP の役で断るかを測る | Somorovsky・Mayer・Schwenk・Kampmann・Jensen "On Breaking SAML: Be Whoever You Want to Be"（USENIX Security 2012）<https://www.usenix.org/conference/usenixsecurity12/technical-sessions/presentation/somorovsky> | 脅威の一覧の 4.2.3 節（`OTR-THR-XSW-*`。#875）と `OTR-THR-XMLATK-1`（`SAML2AttackTests`。#753・#769）、E2E は `Samples4SpRp` の `ExternalLoginE2E.ps1 -Tamper`（CI の `linux-stub`・`linux-kck`。#870） | 当てた（脅威の一覧の 4.2.3 節。10 行。#875） | #875 |
| PRC-RES-SAMLPARSE | SAML の解析の差（署名を確かめる XML の読み手と、値を取り出す読み手が別）で、任意の利用者としてサインインする型 | GitHub Security Lab "Sign in as anyone: Bypassing SAML SSO authentication with parser differentials"（2025-03-12。ruby-saml の CVE-2025-25291・CVE-2025-25292）<https://github.blog/security/sign-in-as-anyone-bypassing-saml-sso-authentication-with-parser-differentials/> | 脅威の一覧の 4.2.4 節（`OTR-THR-SAMLPARSE-1`・`2`。#875）と `OTR-THR-XMLATK-3`〜`5`（DTD を処理しない読み手・コメントで切れた値。#770） | 当てた（脅威の一覧の 4.2.4 節。2 行。#875） | #875 |
| PRC-RES-OAUTH | OAuth 2.0 の形式的な分析で見つかった攻撃（ミックスアップ・307 のリダイレクト・state の漏えいなど）に、クライアントの部品を照らす | Fett・Küsters・Schmitz "A Comprehensive Formal Security Analysis of OAuth 2.0"（ACM CCS 2016）<https://arxiv.org/abs/1601.01229> | 脅威の一覧の 8 節。RFC 9700 に取り込まれた分は `PRC-RFC9700-4`（脅威の一覧の 1 節）の行を指す | 当てた（脅威の一覧の 8 節。重なる攻撃は 8.1 の表で 1 節の行を指し、残りは 8.2 の行。#874） | #874 |
| PRC-RES-OIDC | OIDC の形式的な分析で見つかった攻撃と、示された指針 | Fett・Küsters・Schmitz "The Web SSO Standard OpenID Connect: In-Depth Formal Security Analysis and Security Guidelines"（IEEE CSF 2017）<https://arxiv.org/abs/1704.08539> | 脅威の一覧の 8 節。OIDC Core §16 の行（`PRC-OIDC-16`）と重なる分は、その行を指す | 当てた（同上。#874） | #874 |
| PRC-RES-FAPI | FAPI（1.0・2.0・Message Signing・FAPI-CIBA）の形式的な分析の前提と結果に照らす | OpenID Foundation "Formal Security Analysis of the OpenID Financial-grade API"・"Formal Security Analysis of the OpenID Financial-grade API 2.0"・"Formal Security Analysis of FAPI 2.0 Message Signing, DCR, DCM and FAPI-CIBA" <https://openid.net/developers/security-analysis/> | — | 当てた（脅威の一覧の 8 節。FAPI 1.0・FAPI 2.0（2022）・Message Signing・DCR・DCM・FAPI-CIBA（2023）の攻撃と前提。7 節の `PRC-FAPI2-AM` の行と結び付けた。#874） | #874 |

## 6. 似たライブラリの過去の脆弱性

**別の実装で実際に起きた弱点を、部品の同じ口・同じ判定に当てて確かめる**（水平展開）。原典は GitHub Advisory Database <https://github.com/advisories>（件数は、2026-12-31 にパッケージの名前で検索した数で、取り下げた advisory を除き、重ねを除いた数）。
汎用認証サイトの一覧の 8 節は、同じ型の advisory を、汎用認証サイトの口（部品を使う IdP・SP の役）に当てた（MultiPurposeAuthSite#597。#863 はそこで見つかった）。部品の判定としては、独立に当てる。

| ID | プラクティス | 出典 | 当て方 | 状態 | 起票 |
|---|---|---|---|---|---|
| PRC-CVE-JOSE | JOSE・JWT の実装の advisory を、`Public.Security` の JOSE と `CmnJwtToken` の同じ口に当てる | 同（npm の `jose`・`jsonwebtoken`・`node-jose`・`openid-client`、PyPI の `pyjwt`・`python-jose`・`authlib`・`jwcrypto`、Maven の `com.nimbusds:nimbus-jose-jwt`・`org.bitbucket.b_c:jose4j`、Go の `github.com/golang-jwt/jwt`・`github.com/go-jose/go-jose`・`gopkg.in/square/go-jose.v2`、RubyGems の `jwt`・`json-jwt`、Composer の `firebase/php-jwt`。93 件（2027-01-01。#878 の本文の時点の 85 件から、`pyjwt`・`authlib` が増えた）。`openid-client` は 0 件） | [`ANALYSIS.cve.md`](ANALYSIS.cve.md) の 2 節（93 行。守る 67・当たらない 23・当たる 0・受け入れた 3） | 当てた | #878 |
| PRC-CVE-DOTNET | .NET の JWT・OIDC の部品の advisory を当てる（部品と同じ .NET で、同じ役） | 同（NuGet の `System.IdentityModel.Tokens.Jwt`・`Microsoft.IdentityModel.JsonWebTokens`（同じ 1 件が両方に載る）、`Microsoft.AspNetCore.Authentication.JwtBearer`（1 件）。`Microsoft.IdentityModel.Tokens`・`Microsoft.IdentityModel.Protocols.OpenIdConnect`・`Microsoft.AspNetCore.Authentication.OpenIdConnect`・`IdentityModel`・`Duende.IdentityModel`・`jose-jwt` は 0 件。計 2 件） | [`ANALYSIS.cve.md`](ANALYSIS.cve.md) の 3 節（2 行。守る 2） | 当てた | #878 |
| PRC-CVE-SAML | SAML の実装の advisory を、`SAML2Client`・`SAML2Bindings`・`SAML2Metadata` の同じ口に当てる（解析の差の型が多い） | 同（NuGet の `Sustainsys.Saml2`、RubyGems の `ruby-saml`、Composer の `robrichards/xmlseclibs`・`onelogin/php-saml`、npm の `@node-saml/node-saml`・`passport-saml`・`samlify`・`xml-crypto`、PyPI の `pysaml2`、Go の `github.com/russellhaering/goxmldsig`・`github.com/crewjam/saml`、NuGet の `Kentor.AuthServices`（`Sustainsys.Saml2` の前の名前。1 件で、`Sustainsys.Saml2` と重なる）。49 件。`ITfoxtec.Identity.Saml2`・`python3-saml` は 0 件） | [`ANALYSIS.cve.md`](ANALYSIS.cve.md) の 4 節（49 行。守る 34・当たらない 14・当たる 0・受け入れた 1。汎用認証サイトの `ANALYSIS-IdP.cve.md` の 2 節とは独立に、部品の口に当てた） | 当てた | #863・#879 |
| PRC-CVE-XMLDSIG | .NET の XML 署名（部品の `SignedXml2` が使う `SignedXml`）の advisory の型を、`SignedXml2` の口に当てる | 同（NuGet の `System.Security.Cryptography.Xml`。15 件） | [`ANALYSIS.cve.md`](ANALYSIS.cve.md) の 5 節（15 行。守る 14・当たらない 1・当たる 0。守るのは版で、`PRC-SUP-DEPS` の行の `CheckVulnerability.ps1` が測る） | 当てた | #879 |

## 7. テストの技法

原典：Stryker.NET <https://stryker-mutator.io/docs/stryker-net/introduction/>（5.2.0。2026-11-29。.NET Core と .NET Framework の両方を対象と書く）、
SharpFuzz <https://github.com/Metalnem/sharpfuzz>（計装に .NET 8 以上が要る。Windows では libFuzzer を使う）、
FsCheck <https://fscheck.github.io/FsCheck/>（C# で書ける。NUnit の統合 `FsCheck.Nunit`）、
Project Wycheproof（C2SP）<https://github.com/C2SP/wycheproof>（`testvectors_v1`。2026-12-31 に、JOSE の `json_web_signature_test.json`・`json_web_encryption_test.json`・`json_web_key_test.json`・`json_web_crypto_test.json` と、RSA（PKCS#1 v1.5 の署名・PSS・OAEP）・ECDSA（P-256・P-384・P-521 の DER と IEEE P1363）・HMAC・AES-GCM・AES-CBC と HMAC（`a128cbc_hs256` など）のファイルが在ることを確かめた）。

| ID | プラクティス | 出典 | 当て方 | 状態 | 起票 |
|---|---|---|---|---|---|
| PRC-TECH-RFCEX | 仕様の例（テスト ベクタ）を、別の実装が作った値として、検証・復号できることを測る | RFC 7520（JOSE の例）、RFC 7515・RFC 7516 の付録、RFC 7638 3.1、RFC 4231 など | `JwsRequirementTests`（RFC 7520 4.1〜4.4・6 の入れ子の中の JWS）・`JwkRequirementTests`（RFC 7520 3.1）・`JweRequirementTests`（RFC 7516 付録 A）・`WycheproofJoseTests.Rfc7520_Decrypt`（RFC 7520 5.1・5.2。Wycheproof が写した図 81・92）。`[Basis]` に節を書く（`QUALITY.md` 7 節）。RFC 7520 の残り（4.5〜4.8 の JSON Serialization・切り離した本文、5.3〜5.13 の方式、6 の外側の A128GCM）は、部品が持たない形・方式なので当てない | 当てた（#880。部品が持つ alg・enc と形の例は、すべて当てた） | #756・#880 |
| PRC-TECH-VECTORS | 暗号の既知の攻撃のテスト ベクタ（不正な署名・不正な暗号文・弱い鍵）で、署名の検証と復号が断るかを測る | Project Wycheproof（`json_web_*` と、RSA・ECDSA・HMAC・AES-GCM・AES-CBC と HMAC の各ファイル）。RSA1_5 の JWE の復号が、詰め物の誤りを区別させずに失敗するか（RFC 7516 §11.4・RFC 7518 §8.3 の適応的選択暗号文攻撃）も、ここで測る | `WycheproofJoseTests`（#880）：JOSE の 4 つのファイル（`json_web_signature_test`・`json_web_encryption_test`・`json_web_key_test`・`json_web_crypto_test`。版 cb2308fa を `TestPublic/Security/Jwt/Wycheproof` に写した）を、部品を使う側と同じ経路（`JwsFactory.CreateFromJwk`・`JwkSet.GetJwkObject`・`JWE.Decrypt`）で回す。JWS の 476 件のうち 462 件はベクタの result どおり（#880 の時点の 453 件に、#884 の 6 件・#885 の 2 件・#886 の 1 件を足した）。違う 14 件は、理由の Issue と並べて観測に残した（#819 の 7 件・#884 の 3 件（共通鍵の鍵の組）・部品の方が厳しい 2 件・ベクタの文字列が正規な base64url で、部品が受ける 2 件（#886 で調べた））。JWE は部品が持つ alg・enc の 4 件だけ。暗号そのもののファイル（RSA・ECDSA・HMAC・AES-GCM など）は、部品が暗号を .NET に任せるので当てない（人の判断）。RSA1_5 の詰め物を変えたベクタは enc が A128GCM で回せないので、詰め物の誤りを区別させない振る舞い（RFC 7516 §11.5）は、引き続き #818・#819 の単体テストが測る | 当てた（#880） | #880（ベクタと違う振る舞い：#884・#885・#886） |
| PRC-TECH-INTEROP | 相互運用・差分：ほかの実装を相手に一巡を回し、振る舞いを突き合わせる | — （技法。`QUALITY.md` 2 節の外部の基準） | `Samples4SpRp` の E2E：MPAS のスタブと Keycloak を IdP に、`CompareIdpE2E.ps1 -Strict` で 2 つの結果を突き合わせる（CI の `linux-idp-compare`。#870）。SAML の SP の相手に別の実装（`Samples4SpRp/DotNet/MVC2` の ITfoxtec。#763）。JOSE の層は、別の実装が作った値（RFC 7520 の例・Wycheproof のベクタ。`PRC-TECH-RFCEX`・`PRC-TECH-VECTORS`）を部品が受け、部品が作った値を Keycloak が受ける（E2E：`MvcFapi1E2E.ps1`・`MvcFapi2E2E.ps1` の private_key_jwt のクライアントの assertion と、`MvcFapi2E2E.ps1` の par の DPoP の証明。CI の `linux-kck`） | 当てた（#880） | #880 |
| PRC-TECH-GOLDEN | 後方互換：部品の出力が、net48・net10.0・Linux で変わらないことを測る | — （技法。`QUALITY.md` 7 節） | Golden（`Tests/Golden/**/Result*.txt`。`2_RunAllTests.ps1`、CI の `build-and-test.yml`）。観測として扱い、落ちたら変わってよいかを人が判断する | 当てた | — |
| PRC-TECH-COVERAGE | テストが、変えた分岐を通っているかを行で見る | — （技法） | [`Tests/COVERAGE.md`](../../../Tests/COVERAGE.md)（`2_RunAllTests.ps1 -Coverage`。判定には使わない） | 当てた | — |
| PRC-TECH-MUTATION | ミューテーション テスト：検証の処理を変えたら、テストが落ちるか | Stryker.NET | — | 未 | #881 |
| PRC-TECH-FUZZ | ファジング：読めない入力（JWS・JWE・JWK・SAML の応答と要求・メタデータ）で、例外の型の外に落ちないか・止まらないかを測る | SharpFuzz | — | 未 | #882 |
| PRC-TECH-PBT | 性質ベースのテスト：作る → 読む の往復（JWS・JWE・JWK・SAML のメッセージ）と、不変の性質を、生成した入力で測る | FsCheck | — | 未 | #882 |

## 8. 静的な検査と、供給網

原典：CodeQL <https://docs.github.com/en/code-security/code-scanning/introduction-to-code-scanning/about-code-scanning-with-codeql>、
.NET のコード分析のセキュリティの規則 <https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/security-warnings>、
OpenSSF Scorecard <https://github.com/ossf/scorecard>、GitHub の Dependabot・secret scanning・Actions の security hardening。

| ID | プラクティス | 出典 | 当て方 | 状態 | 起票 |
|---|---|---|---|---|---|
| PRC-TOOL-CODEQL | 静的解析（C#） | CodeQL | Code scanning の既定のセットアップ（[`GitHubUsage.md`](../../../../../../../GitHubUsage.md) 1 節） | 当てた | — |
| PRC-TOOL-NETANALYZERS | .NET のコード分析のセキュリティの規則をビルドで効かせる | .NET の security rules（CA2xxx・CA3xxx・CA5xxx） | `Infrastructure/Directory.Build.props` の `AnalysisModeSecurity=All`（net10.0 の SDK 形式の csproj。警告 0 を保ち、抑えるなら `Justification` に理由を書く）。`GitHubUsage.md` 1 節 | 当てた（net48 の旧形式の csproj は対象外で、同じソースを net10.0 の側で見る。証明書の失効を確かめない口（CA5399）は #864） | #862・#864 |
| PRC-SUP-DEPS | 依存パッケージの脆弱性 | GitHub の Dependabot security updates、`dotnet list package --vulnerable` | `CheckVulnerability.ps1`（CI の `build-and-test.yml`。週 1 回・手動では落とす）、Dependabot alerts・security updates、[`AGENTS.md`](../../../../../../../AGENTS.md)「依存パッケージの脆弱性を見つけたら」 | 当てた | — |
| PRC-SUP-SECRET | 秘密のスキャン | GitHub の secret scanning・push protection | `GitHubUsage.md` 1 節（両方とも有効） | 当てた | — |
| PRC-SUP-ACTIONS | ワークフローの権限と、第三者のアクションの固定 | GitHub Actions の security hardening | `AGENTS.md`「GitHub Actions を書き足すとき」（`permissions:` の明記・SHA での固定・`pull_request_target` で PR のコードを checkout しない）、`GitHubUsage.md` 3 節 | 当てた | — |
| PRC-SUP-SCORECARD | リポジトリの開発の過程の健全性を、点数で測る | OpenSSF Scorecard | `.github/workflows/scorecard.yml`（結果は公開しない。人の判断。#862） | 当てた（点数は上げていない。Fuzzing の検査は `PRC-TECH-FUZZ` に当たる） | #862 |

## 9. 第三者の検査

原典：NIST SP 800-115 Technical Guide to Information Security Testing and Assessment（2008-09）<https://csrc.nist.gov/pubs/sp/800/115/final>。

| ID | プラクティス | 出典 | 当て方 | 状態 | 起票 |
|---|---|---|---|---|---|
| PRC-3RD-REVIEW | 暗号・認証の部品の、第三者によるコードの検査（監査） | NIST SP 800-115 | — | 当てない（外部の人・組織に頼むあてが無い。2026-12-31 に人が決めた。独立した目は、別のモデルのレビュー（[`quality-reviewer`](../../../../../../../.claude/agents/quality-reviewer.md)。`fixed` の前の差分）と、LLM とは別系統の検査（`PRC-TOOL-CODEQL`・`PRC-TOOL-NETANALYZERS`）で補う。同じ系統の AI のレビューは、人の監査の代わりにはならない。頼むあてができたら見直す） | — |
| PRC-3RD-REPORT | 脆弱性の報告を受ける窓口 | GitHub の Private vulnerability reporting | [`SECURITY.md`](../../../../../../../SECURITY.md)・[`Security.ja.md`](../../../../../../../Security.ja.md)、`GitHubUsage.md` 1 節（有効） | 当てた（報奨金は無い。設けるかは人が決める） | — |

---

## 10. 集計（2027-01-02）

| 節 | 行 | 当てた | 一部 | 未 | 当てない | 人が決める |
|---|---:|---:|---:|---:|---:|---:|
| 1. 仕様の MUST | 9 | 9 | 0 | 0 | 0 | 0 |
| 2. 脅威モデル | 9 | 8 | 0 | 1 | 0 | 0 |
| 3. ASVS 5.0.0 | 9 | 0 | 6 | 1 | 2 | 0 |
| 4. 改訂・XML 署名・暗号と連携の指針 | 9 | 5 | 2 | 0 | 2 | 0 |
| 5. 既知の攻撃の型 | 5 | 5 | 0 | 0 | 0 | 0 |
| 6. 似たライブラリの過去の脆弱性 | 4 | 4 | 0 | 0 | 0 | 0 |
| 7. テストの技法 | 8 | 5 | 0 | 3 | 0 | 0 |
| 8. 静的な検査と供給網 | 6 | 6 | 0 | 0 | 0 | 0 |
| 9. 第三者の検査 | 2 | 1 | 0 | 0 | 1 | 0 |
| 計 | 61 | 43 | 8 | 5 | 5 | 0 |

- **出典の候補の拾い漏れは、別のモデル（claude-sonnet-5-5）でレビューした**（#852 の完了の条件）。採った候補で 10 行（`PRC-FAPI2-AM`・`PRC-ASVS-V1`・`PRC-WEBAPP-OTHER`・`PRC-RFC9864`・`PRC-XMLDSIG-CORE`・`PRC-NIST131A`・`PRC-NIST132`・`PRC-RES-OAUTH`・`PRC-RES-OIDC`・`PRC-RES-FAPI`）を足し、`PRC-ASVS-OTHER` から V1 を分け、`PRC-TECH-RFCEX` を「一部」に直した。
  OWASP の Cheat Sheet（SAML・JWT）は、版を持たない手引きなので、行にしていない（当てる要件は ASVS と各仕様が持つ）
- 「一部」「未」の 35 行は、#852 で、当てる手順ごとに 11 件（#872〜#882）を起票した（人の判断）
- 「人が決める」の 2 行（`PRC-ASVS-LEVEL`・`PRC-3RD-REVIEW`）は、2026-12-31 に人に示した。`PRC-3RD-REVIEW` は、同じ日に人が「当てない」と決めた。`PRC-ASVS-LEVEL` は、同じ日に人が方針を決め、要件ごとの仕分けを #877 に回したので「未」にした
- `PRC-TECH-RFCEX`・`PRC-TECH-VECTORS`・`PRC-TECH-INTEROP` は、#880 で当てた（2026-12-31）
- `PRC-CVE-JOSE`・`PRC-CVE-DOTNET` は、#878 で当てた（2027-01-01）。当たる 3 件は、公開の #887・#888 で直す（弱点としては扱わない。人の判断）。#887 の 2 件（CBC-HMAC の AL のあふれ）と #888 の 1 件（鍵・メタデータの取得がリダイレクトを辿る）は直した（2027-01-01）。受け入れた 3 件（トークンの大きさの上限が無い）は、直さない（人の判断）
- `PRC-CVE-SAML`・`PRC-CVE-XMLDSIG` は、#879 で当てた（2027-01-01）。当たる 0 件。受け入れた 1 件（GHSA-rrqh-93c8-j966：POST の応答を、大きさを見ずに Base64 から戻して読む）は、#878 の 3 件と同じ理由で直さない（人の判断）
- `PRC-XMLDSIG-CORE`・`PRC-XMLDSIG-BP`・`PRC-RES-XSW`・`PRC-RES-SAMLPARSE` は、#875 で当てた（2027-01-02。脅威の一覧の 4.2.1〜4.2.4 節。46 行）。直していない弱点は無い。.NET Framework の `SignedXml` が、署名した要素より前に別の署名が在ると正しい署名も断ることは、断る側に倒れるので観測として残した
- `PRC-JOSE-SEC`・`PRC-RFC8725BIS` は、#873 で当てた（2027-01-02。JOSE の部品の脅威の一覧の 3 節・4 節。44 行）。不適合の 1 行（RFC 7515 10.12 の MUST：JSON の文法に合わない入力を、Newtonsoft.Json が受ける）は、公開の #890 で直した（ヘッダは署名・認証タグで守られるので、弱点としては扱わなかった。人の判断。2027-01-02。JWT のクレーム（RFC 7519 7.2 の手順 10）も、人の判断で同じ Issue で直した）
- `PRC-SPEC-MUST-OTHER`・`PRC-SPEC-FAPI2`・`PRC-SAML-CONF`・`PRC-OAUTH21` は、#872 で当てた（2027-01-02。要求の一覧の 7〜10 節。84 行）。不適合は無い。パスワードのグラント（ROPC）の口は、RFC 9700 2.4 と OAuth 2.1 が使わないとするので、4.0 で外す（#892。人の判断）
- `PRC-RFC6819`・`PRC-FAPI2-AM`・`PRC-RES-OAUTH`・`PRC-RES-OIDC`・`PRC-RES-FAPI`・`PRC-NIST63C` は、#874 で当てた（2027-01-02。脅威の一覧の 6〜9 節。95 行）。不適合は無い。FAPI 2.0 の形式的な分析の IEEE CSF 2024 の論文は本文を読めず、OpenID Foundation の技術報告（2022・2023）で当てた

## 11. 本書の直し方

- **行の状態を変えたら、そのコミットで「起票」の列と 10 節の集計を直す。** 一部・未から当てたにするのは、当て方の列が指す一覧に全項目の判定がそろったとき
- **出典の版が変わったら**（RFC の改訂・ASVS・NIST の新しい版）、版を確かめて行を直し、足された章の行を起こす（例：rfc8725bis が RFC になったら `PRC-RFC8725` を置き換える。OAuth 2.1 が RFC になったら `PRC-OAUTH21` の版を直す）
- **新しい出典を足すときも、一次情報で版と節を確かめる。** 二次情報だけの行は作らない。RFC は errata と「Updated by」も見る
- **部品の口を足したら**（ASVS の章・仕様の新しい役）、当たる行の状態を見直す（`PRC-ASVS-OTHER`・`PRC-RFC10017` の「当てない」は、口が無いことが理由である）
