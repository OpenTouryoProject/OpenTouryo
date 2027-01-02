# ANALYSIS.threat.md — 脅威の一覧と、測るテスト（Framework.Authentication の OAuth 2.0・OIDC・SAML 2.0）

対象: `Touryo.Infrastructure.Framework.Authentication`（`Framework/Authentication/`） / 最終更新: 2027-01-02（#756 で作成。#825 でリソース サーバの側のトークンの種類（#851 で設定から選ぶ形）。RFC 9700・OIDC Core 16・RFC 9449 11・SAML 2.0、定数時間の比べ方と乱数の節。#828 で XML 署名の鍵の長さ、#822 で POST の署名の方式、#863 で Redirect の展開の上限。#854 でクレームの組み立て（`ToClaims`）。#875 で XML 署名の仕様と Best Practices・署名の付け替えの型・読み手の差（4.2.1〜4.2.4）。#874 で RFC 6819 §4（6 節）・FAPI 2.0 の攻撃者モデル（7 節）・形式的な分析（8 節）・NIST SP 800-63C-4（9 節））

上位: [`Framework/ANALYSIS.md`](../ANALYSIS.md) / 品質の羅針盤: [`QUALITY.md`](../../../../../../../QUALITY.md) 1 節（リスク「高」）
要求の一覧: [`ANALYSIS.requirement.md`](ANALYSIS.requirement.md) / 対になる脅威の一覧: [`Public/Security/ANALYSIS.threat.md`](../../Public/Security/ANALYSIS.threat.md)（JOSE と JWT の確かめ。RFC 8725）

**原典が挙げる攻撃（脅威）を 1 行 1 脅威で抜き出し、それぞれに期待する対策と、部品のどこが受け持つか、どのテストで測るかを対応させる。**
書き方は、対になる脅威の一覧の「書き方」と同じである。ここでは、違うところだけを書く。

- **本書は公開ファイルである。** 未修正のセキュリティの弱点は書かない（[`AGENTS.md`](../../../../../../../AGENTS.md)「セキュリティの指摘は、公開される前に確認を取る」）
- **役**の列に、部品が受け持つ役を書く（クライアント・認可サーバ（AS）・リソース サーバ（RS）／SP・IdP）。同じ部品が両方の役で使われるため（#756）。認可サーバ・リソース サーバの役は、それを助ける関数（`OAuth2AndOIDCSpec`・`AuthenticationHeader`・`DPoPProof.VerifyForResource` など。汎用認証サイトが使う）だけを持つ
- **部品が持たないもの**は、要求の一覧の 3 節のとおり：認可要求の URL の組み立てと、認可応答（`code`・`state`・`iss`）の受け取りは使う側（画面）。部品が作らない・受けないものの脅威は「測らない（使う側）」とし、汎用認証サイトの行（`THR-…`）を関連に書く
- **テスト**のクラスは、`TestFramework/Authentication/` の下

---

## 1. RFC 9700（OAuth 2.0 Security BCP）§4

原典：RFC 9700 Best Current Practice for OAuth 2.0 Security（BCP 240。2025-01）<https://www.rfc-editor.org/rfc/rfc9700>。
**§4 の攻撃ごとに、部品が受け持つ役で行を書く。** 同じ攻撃をクライアントと認可サーバの両方が守るなら、役ごとに行を分ける。

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-RFC9700-4.1-1 | AS | `redirect_uri` の照合が緩く、攻撃者の URI へ `code`・トークンを送らせる（§4.1.1・§4.1.2） | 登録と完全な文字列の一致で比べる（MUST。§4.1.3） | — | — | 測らない（使う側。部品は `redirect_uri` を照合しない） | `THR-RFC9700-4.1-1` |
| OTR-THR-RFC9700-4.2-1 | クライアント・AS | 画面が読む第三者の資源やリンクへ、`Referer` で `code`・`state` が漏れる（§4.2.1・§4.2.2） | 画面に第三者の資源・外へのリンクを置かない（SHOULD NOT。§4.2.4）。`Referrer-Policy` を付ける | — | — | 測らない（使う側。画面は部品の外） | `THR-RFC9700-4.2-1`・`THR-RFC9700-4.2-3` |
| OTR-THR-RFC9700-4.2-2 | AS | 漏れた `code` を、攻撃者が引き換える（§4.2.1・§4.3.1） | `code` を 1 回だけ使わせる（RFC 6749 4.1.2 の MUST）。PKCE で引き換えをクライアントに縛る（§4.2.4） | `OAuth2AndOIDCSpec.VerifyPkce` | `IdPSideTests.VerifyPkce` | 一部（PKCE の確かめは測る：`OTR-REQ-RFC7636-4.6-1`。`code` を 1 回だけ使わせるのは使う側。部品は `code` を発行しない） | `OTR-REQ-RFC7636-4.6-1`・`THR-RFC9700-4.2-2` |
| OTR-THR-RFC9700-4.3-1 | クライアント | アクセス トークンを URL のクエリで送り、履歴やログに残る（§4.3.2） | アクセス トークンを URI のクエリで送らない（MUST NOT） | `GetUserInfoAsync`（`Authorization` ヘッダで送る） | `OAuth2AndOIDCClientRequestsTests.GetUserInfo` | 測る（要求の URI はそのままで、トークンはヘッダにだけ載る） | `OTR-REQ-RFC6750-2-1`・`THR-RFC9700-4.3-2` |
| OTR-THR-RFC9700-4.4-1 | クライアント | ミックスアップ：複数の AS を使うクライアントが、攻撃者の AS へ、正しい AS の `code` を送る（§4.4.1） | 認可応答の `iss` を、要求を送った AS の issuer と照合する（§4.4.2.1。RFC 9207 2.4 の MUST）。または AS ごとに `redirect_uri` を分ける（§4.4.2.2） | — | — | 測らない（使う側。部品は認可応答を受けない：`OTR-REQ-RFC9207-2.4-1`） | `OTR-REQ-RFC9207-2.4-1`・`THR-RFC9700-4.4-2` |
| OTR-THR-RFC9700-4.4-2 | AS | 同上を、AS の側で防ぐ（§4.4.1） | 認可応答（エラーの応答も）に `iss` を付ける（§4.4.2.1。RFC 9207 2） | `OAuth2AndOIDCSpec.BuildRedirectUrl` | `OAuth2AndOIDCSpecTests.BuildRedirectUrl` | 測る | `OTR-REQ-RFC9207-2-1`・`THR-RFC9700-4.4-1` |
| OTR-THR-RFC9700-4.5-1 | クライアント | 盗んだ `code` を、攻撃者が自分のセッションでクライアントに引き換えさせる（認可コードの挿し込み。§4.5.1） | PKCE（§4.5.3.1。公開クライアントは MUST、秘密を持つクライアントは RECOMMENDED：§2.1.1）。OIDC なら `nonce` を照合する（§4.5.3.2） | `OAuth2AndOIDCClient.PKCE_S256_CodeChallengeMethod`・`GetAccessTokenByCodeWithPkceAsync`（`code_verifier` を送る） | `OAuth2AndOIDCClientRequestsTests.Code_Pkce`・`Code_Pkce_PublicClient` | 一部（`code_challenge` の計算と `code_verifier` を送ることは測る。`code_verifier` を作るのと、`nonce` の照合は使う側：`OTR-REQ-RFC7636-4.1-1`・`OTR-REQ-OIDC-CORE-3.1.3.7-11`） | `OTR-REQ-RFC7636-4.2-1`・`THR-RFC9700-4.5-2` |
| OTR-THR-RFC9700-4.5-2 | AS | 同上を、AS の側で防ぐ（§4.5.1） | `code_verifier` を `code_challenge` と照合する（RFC 7636 4.6） | `OAuth2AndOIDCSpec.VerifyPkce` | `IdPSideTests.VerifyPkce` | 測る | `OTR-REQ-RFC7636-4.6-1`・`THR-RFC9700-4.5-1` |
| OTR-THR-RFC9700-4.6-1 | クライアント | 盗んだアクセス トークンを、Implicit・Hybrid の応答に挿し込む（§4.6） | ID トークンの `at_hash` を確かめる（§4.6.1） | `IdToken.Verify` | `JwtRequirementTests` ほか（要求の一覧の行のとおり） | 一部（`OTR-REQ-OIDC-CORE-3.2.2.10-1` の「一部」と同じ（#734）） | `OTR-REQ-OIDC-CORE-3.2.2.9-1`・`OTR-REQ-OIDC-CORE-3.2.2.10-1`・`THR-RFC9700-4.6-1` |
| OTR-THR-RFC9700-4.7-1 | クライアント | CSRF：攻撃者の `code` を、利用者のブラウザでクライアントのリダイレクト先へ送る（§4.7.1） | `state` を利用者のセッションに縛り、照合する。または PKCE・`nonce`（§4.7.1） | — | — | 測らない（使う側。部品は `state` を作らず、認可応答を受けない） | `THR-RFC9700-4.7-2` |
| OTR-THR-RFC9700-4.8-1 | AS | PKCE のダウングレード：`code_challenge` を消した要求で取った `code` を、`code_verifier` 付きで引き換える（§4.8.1） | 認可要求に `code_challenge` が無ければ、`code_verifier` を含むトークン要求を断る（MUST。§4.8.2） | `OAuth2AndOIDCSpec.VerifyPkce`（`code_challenge` が空なら `false`） | `OAuth2ThreatTests.VerifyPkce_DowngradeRejected` | 一部（`code_challenge` が空なら `false` を返すことは測る。`code_verifier` を受けたら、`code_challenge` が無くても `VerifyPkce` を呼び、`false` なら断るのは使う側） | `THR-RFC9700-4.8-1` |
| OTR-THR-RFC9700-4.9-1 | クライアント | 偽の・侵されたリソース サーバに渡ったアクセス トークンを、ほかの資源で使う（§4.9.1・§4.9.2） | 送信者に縛る（DPoP・mTLS。SHOULD：§2.2.1・§4.9.3） | `DPoPProof.Create`・`SendWithDPoPAsync`・`OAuth2AndOIDCEnum.AuthMethods.tls_client_auth` | `DPoPProofTests.CreateAndVerify`・`OAuth2AndOIDCClientRequestsTests.Code_Pkce_TlsClientAuth` | 一部（DPoP の証明を作ることは測る。mTLS は、`tls_client_auth` の本文（`client_id` だけを送る）までを測る。証明書を示してトークンに縛るのは TLS の層で、部品の外。どちらを使うかは使う側） | `OTR-REQ-RFC9449-4.2-4`・`THR-RFC9700-4.9-1` |
| OTR-THR-RFC9700-4.10-1 | RS | 送信者に縛ったトークンの証明を写して、再び送る（§4.10.1） | 同じ証明の再送を断る（原典は小文字の must） | `DPoPProof.Verify`（`iat` の窓） | `DPoPProofTests.Verify_Rejects` | 測らない（使う側。部品は `jti` の台帳を持たない：要求の一覧の 4 節。作成の時刻の窓は測る：`OTR-REQ-RFC9449-4.3-11`） | `OTR-REQ-RFC9449-4.3-11`・`THR-RFC9700-4.10-1` |
| OTR-THR-RFC9700-4.10-2 | クライアント・RS | 宛先を限らないアクセス トークンを、別の資源で使う（§4.10.2） | 宛先を限る（SHOULD：§2.3）。リソース サーバは宛先の違うトークンを断る（MUST：§2.3）。クライアントは `scope`・`resource` で宛先を示してよい（MAY） | `AccessToken.Verify`（期待する `aud`。複数の認可サーバは、`iss` で選んだ組の `aud` だけ：組の一覧を受ける版・設定 `OAuth2AndOidcTrustedIssuers`。#855） | `JwtTokenTests.AccessToken_Verify`・`AccessTokenVerifyResultTests.Reason_InvalidAudience`・`AccessTokenTrustedIssuersTests.OtherIssuersAudience_InvalidAudience` | 一部（リソース サーバの `aud` の確かめは `OTR-REQ-RFC9068-4-3` の「一部」と同じ。クライアントは `resource`（RFC 8707）を送らない（MAY）） | `OTR-REQ-RFC9068-4-3`・`THR-RFC9700-4.10-2` |
| OTR-THR-RFC9700-4.11-1 | クライアント・AS | クライアント・AS が、オープン リダイレクタになる（§4.11） | 任意の URI へ転送しない（MUST） | `OAuth2AndOIDCSpec.BuildRedirectUrl`（値を URL エンコードし、`state` などでパラメタを足させない） | `OAuth2AndOIDCSpecTests.BuildRedirectUrl` | 測らない（使う側。どこへ送るかは使う側が決める。部品は、渡した `redirect_uri` にパラメタを正しく付けることまで：`OTR-REQ-RFC6749-3.1.2-1`） | `OTR-REQ-RFC6749-3.1.2-1`・`THR-RFC9700-4.11-1`・`THR-RFC9700-4.11-2` |
| OTR-THR-RFC9700-4.12-1 | AS | 307 のリダイレクトで、サインインのフォームの資格情報がクライアントへ転送される（§4.12） | 307 を使わない（MUST NOT） | — | — | 測らない（使う側。部品はリダイレクトの応答を作らない） | `THR-RFC9700-4.12-1` |
| OTR-THR-RFC9700-4.13-1 | AS・RS | 逆プロキシの後ろで、ヘッダを偽って送り元やクライアント証明書を装う（§4.13） | 逆プロキシがヘッダを消毒する（MUST） | — | — | 測らない（配備で決まる） | `THR-RFC9700-4.13-1` |
| OTR-THR-RFC9700-4.14-1 | クライアント | 漏れたリフレッシュ トークンで、トークンを出させ続ける（§4.14） | 秘密を持つクライアントは、更新にクライアント認証を使う（RFC 6749 6。§4.14.2） | `UpdateAccessTokenByRefreshTokenAsync` | `OAuth2AndOIDCClientRequestsTests.ConfidentialClient_RefreshAndRevoke_Authenticated` | 測る（入れ替え・送信者への縛り・失効は AS の役で、使う側） | `THR-RFC9700-4.14-1` |
| OTR-THR-RFC9700-4.15-1 | AS | クライアントが利用者を装う（`client_credentials` のトークンの `sub`。§4.15） | クライアントに `client_id` などを左右させない（SHOULD NOT） | `AccessToken.Verify`（結果を返す版の `Kind`）・`KindByBooleanClaim`・`KindByPresenceClaim`・`KindByRule`・`AccessTokenVerifyResult.ToClaims` | `AccessTokenVerifyResultTests.Kind_ByBooleanClaim`・`Kind_WithoutClassifier_IsUnknown`・`Kind_ByPresenceClaim`・`Kind_ByRule`・`SettingsKindByRule`・`ToClaims_Client_NoName` | 一部（発行する側の対策は使う側（部品はトークンを発行しない）。リソース サーバの側で、クライアントのトークンの `sub` を利用者と取り違えないよう、結果を返す `Verify` は種類を呼び出し側の関数（認可サーバの約束）で見分け、`sub` から推測しない（#825）。関数は、設定 `OAuth2AndOidcTokenKindRule` の規則からも作れる（`KindByRule()`。#851）。`bool` を返す版は種類を見分けないので `[Obsolete]`（#851）。基盤の Web API が積むクレームは `ToClaims` で作り、`Client` のトークンの `sub` を利用者の名前に入れない（#854）） | `THR-RFC9700-4.15-1` |
| OTR-THR-RFC9700-4.16-1 | AS | クリックジャッキング（§4.16） | 認可エンドポイントなどの画面を枠に入れさせない（MUST） | — | — | 測らない（使う側。画面は部品の外） | `THR-RFC9700-4.16-1` |
| OTR-THR-RFC9700-4.17-1 | クライアント・AS | postMessage の応答を、攻撃者のオリジンが受け取る（§4.17） | 受け手・送り手のオリジンを完全一致で比べる（MUST） | — | — | 測らない（対応しない機能。部品は `web_message` を持たない） | `THR-RFC9700-4.17-1` |

### 1.1 集計（2026-12-19）

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| RFC 9700 §4 | 21 | 4 | 7 | 0 | 0 | 0 | 10 |

- 一部の Issue は、#734（`at_hash`）・#825（`OTR-THR-RFC9700-4.15-1`。リソース サーバの側の見分けだけを部品が持つ）。`aud` の「一部」は、要求の一覧の `OTR-REQ-RFC9068-4-3` のとおり
- **使う側の行が多い。** 部品は認可要求・認可応答・画面・トークンの発行を持たないため。それらは汎用認証サイトの脅威の一覧（`THR-RFC9700-…`）と、利用者のアプリが受け持つ

---

## 2. OpenID Connect Core 1.0 §16

原典：OpenID Connect Core 1.0 incorporating errata set 2（2023-12-15）<https://openid.net/specs/openid-connect-core-1_0.html> の 16 節（Security Considerations）。
**16 節は、RFC 6749 10 節・RFC 6750 5 節・RFC 6819 を前提にして、OIDC で足す攻撃を並べる。** RFC 6819 の脅威は、1 節（RFC 9700。RFC 6819 を更新した BCP）で受ける。

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-OIDC-16.1-1 | クライアント | 認可要求の中身が、攻撃者や侵されたブラウザに見える（16.1・16.21） | `request`・`request_uri` に、暗号化した要求オブジェクトを使う（原典は手段を示すだけ） | — | — | 測らない（対応しない機能。部品は要求オブジェクトを暗号化しない：`OTR-REQ-RFC9101-4-2`・`OTR-REQ-RFC9101-6.1-1`） | `OTR-REQ-RFC9101-6.1-1`・`THR-OIDC-16.1-1` |
| OTR-THR-OIDC-16.2-1 | クライアント | 偽の OP が、正しい OP を装う（16.2） | 署名した（または暗号化した）JWT で、OP を確かめる | `IdToken.Verify`（`jws` を受ける版） | `JwtTokenTests.IdToken_Verify`・`JwtRequirementTests.AlgNone_Rejected` | 測る（どの鍵が OP の鍵かは使う側：`OTR-REQ-OIDC-CORE-3.1.3.7-6`） | `OTR-REQ-OIDC-CORE-3.1.3.7-6`・`THR-OIDC-16.2-1` |
| OTR-THR-OIDC-16.3-1 | クライアント | トークンを偽造・改ざんする（期限を延ばすなど。16.3） | RP は、OP の署名を確かめる（SHOULD） | `IdToken.Verify`・`AccessToken.Verify` | `JwtTokenTests.IdToken_Verify`・`AccessToken_Verify`・`JwtThreatTests.NestedJwt_InnerSignatureTampered_Rejected` | 測る | `OTR-REQ-OIDC-CORE-3.1.3.7-6`・`OTR-THR-RFC8725-2.3-1`・`THR-OIDC-16.3-1` |
| OTR-THR-OIDC-16.4-1 | クライアント | アクセス トークンが、許されない相手に見える（16.4） | 見せない（MUST NOT） | `GetUserInfoAsync`（`Authorization` ヘッダで送る） | `OAuth2AndOIDCClientRequestsTests.GetUserInfo` | 測らない（使う側。トークンをどこに置くかは使う側。部品が送るところは 1 節の `OTR-THR-RFC9700-4.3-1` で測る） | `OTR-THR-RFC9700-4.3-1`・`THR-OIDC-16.4-1` |
| OTR-THR-OIDC-16.5-1 | クライアント | 応答（ID トークンなど）の中身が漏れる（16.5） | `code` の応答型を使う。ほかの応答型なら、署名した応答を暗号化する | `CmnJwtToken.Verify`（`jwe` を受ける版） | `JwtTokenTests.CmnJwtToken_Verify_NestedJwt` | 測らない（使う側。応答型を選ぶのは使う側。暗号化した ID トークンを復号することは、要求の一覧で測る：`OTR-REQ-OIDC-CORE-3.1.3.7-1`） | `OTR-REQ-OIDC-CORE-3.1.3.7-1`・`THR-OIDC-16.5-1` |
| OTR-THR-OIDC-16.6-1 | クライアント | OP が、応答を出したことを否認する（16.6） | クライアントは、応答の署名を確かめる（SHOULD） | `IdToken.Verify`・`ResponseObject.Verify` | `JwtTokenTests.IdToken_Verify`・`ResponseObject_Verify` | 測る | `OTR-REQ-JARM-2.4-5`・`THR-OIDC-16.6-1` |
| OTR-THR-OIDC-16.7-1 | AS | クライアントが、要求を出したことを否認する（16.7） | OP は、署名した要求を確かめる（SHOULD） | `RequestObject.Verify` | `RequestObjectTests.Oidc_Rsa`・`Jws_HeaderAlgMustMatch` | 測る（署名した要求を求めるかは使う側） | `OTR-REQ-RFC9101-6.2-1`・`OTR-REQ-RFC9101-6.2-2`・`THR-OIDC-16.7-1` |
| OTR-THR-OIDC-16.8-1 | RS | ある資源のアクセス トークンで、別の資源に入る（16.8） | トークンの宛先と範囲を限る（SHOULD）。資源は `aud` に自分が在るかを確かめる | `AccessToken.Verify`（期待する `aud`） | `JwtTokenTests.AccessToken_Verify` | 一部（`OTR-THR-RFC9700-4.10-2` と同じ） | `OTR-REQ-RFC9068-4-3`・`OTR-THR-RFC9700-4.10-2`・`THR-OIDC-16.8-1` |
| OTR-THR-OIDC-16.9-1 | クライアント・AS | 使い終えたトークン（`code` など）を、もう一度使う（16.9） | トークンに時刻と短い期限を持たせ、RP が確かめる（SHOULD）。または、使ったことを記録する（MAY） | `CmnJwtToken.VerifyExpClaim` | `JwtTokenTests.CmnJwtToken_VerifyExpNbfClaim`・`IdToken_Verify` | 一部（JWT の `exp` は測る：`OTR-REQ-RFC7519-4.1.4-1`。`code` を 1 回だけ使わせるのは使う側：`OTR-THR-RFC9700-4.2-2`） | `OTR-REQ-RFC7519-4.1.4-1`・`THR-OIDC-16.9-1` |
| OTR-THR-OIDC-16.10-1 | クライアント | ブラウザの中で `code` を盗まれる（16.10） | クライアント認証を使う（または応答を暗号化する） | `GetAccessTokenByCodeAsync`（`client_secret_basic` など） | `OAuth2AndOIDCClientRequestsTests.Code_ClientSecretBasic`・`Code_PrivateKeyJwt` | 測る（認証の方法を選ぶのは使う側。公開クライアントは PKCE：`OTR-THR-RFC9700-4.5-1`） | `OTR-THR-RFC9700-4.5-1`・`THR-OIDC-16.10-1` |
| OTR-THR-OIDC-16.11-1 | クライアント | トークンの差し替え（別のセッションの `code`・アクセス トークンを貼り付ける。16.11） | ID トークンの `c_hash`・`at_hash` で、`code`・アクセス トークンを確かめる | `IdToken.Verify`（`HashClaimType requiredHashes`） | `JwtTokenTests.IdToken_Verify_RequiredHashes`・`IdToken_Verify_HashByAlg` | 一部（`c_hash` は測る：`OTR-REQ-OIDC-CORE-3.3.2.11-1`。`at_hash` は `OTR-REQ-OIDC-CORE-3.2.2.10-1` の「一部」と同じ（#734）） | `OTR-REQ-OIDC-CORE-3.2.2.9-1`・`OTR-THR-RFC9700-4.6-1`・`THR-OIDC-16.11-1` |
| OTR-THR-OIDC-16.12-1 | クライアント・AS・RS | 復号・署名の検証にかかる時間の差から、鍵の手がかりを得る（16.12） | 誤りを見つけた時点で止めず、すべてのオクテットを処理する（SHOULD） | `JWS_HMACSHA.Verify`（`FixedTimeComparer`） | `FixedTimeComparerTests` | 一部（`OTR-REQ-RFC7518-3.2-3` の「一部」と同じ（#735）） | `OTR-REQ-RFC7518-3.2-3`・`THR-OIDC-16.12-1` |
| OTR-THR-OIDC-16.13-1 | — | そのほかの暗号の攻撃（16.13） | JWT とその参照する仕様のセキュリティの考察に従う | — | — | 測らない（この一覧の外。対になる一覧の 1 節（RFC 8725）が受け持つ） | `THR-OIDC-16.13-1` |
| OTR-THR-OIDC-16.14-1 | クライアント | 暗号文に付けた署名は、否認を防がない（16.14） | 平文のクレームに署名し、暗号化するなら署名した JWS を入れ子で暗号化する | `CmnJwtToken.Verify`（`jwe` を受ける版。復号してから、中の署名を確かめる） | `JwtTokenTests.CmnJwtToken_Verify_NestedJwt`・`JwtThreatTests.NestedJwt_InnerSignatureTampered_Rejected` | 測る（入れ子の JWT を作るのは OP で、使う側） | `OTR-THR-RFC8725-2.3-1`・`THR-OIDC-16.14-1` |
| OTR-THR-OIDC-16.15-1 | クライアント | 同じホストの別の Issuer（パスが違う）を、同じ Issuer と取り違える（16.15） | ディスカバリの `issuer` と ID トークンの `iss` を、完全に一致させる（MUST）。パスは Issuer Identifier の一部 | `IdToken.Verify`（期待する `iss`） | `OAuth2ThreatTests.IdToken_IssOtherPath_Rejected`・`JwtRequirementTests.IssAud_CaseSensitive` | 測る（期待する `iss` をディスカバリから採るのは使う側） | `OTR-REQ-OIDC-CORE-3.1.3.7-2`・`THR-OIDC-16.15-1` |
| OTR-THR-OIDC-16.16-1 | クライアント | Implicit のアクセス トークンを、侵されたブラウザで盗む（16.16） | （原典は、ブラウザの外では守られることを述べるだけ） | — | — | 測らない（使う側。応答型を選ぶのは使う側。1 節の `OTR-THR-RFC9700-4.6-1`） | `OTR-THR-RFC9700-4.6-1`・`THR-OIDC-16.16-1` |
| OTR-THR-OIDC-16.17-1 | クライアント・AS | TLS が無い・サーバの証明書を確かめないため、盗聴・改ざん・なりすましを受ける（16.17） | TLS を使い、サーバの証明書を RFC 6125 で確かめる（MUST） | `OAuth2AndOIDCClient`（`HttpClient`） | — | 測らない（配備で決まる。部品は、`HttpClient` の証明書の確かめを外さない：`Framework/Authentication`・`Public/Security` に `ServerCertificateCustomValidationCallback`・`ServerCertificateValidationCallback`・`DangerousAcceptAnyServerCertificate` が無いことを grep で確かめた） | `THR-OIDC-16.17-1` |
| OTR-THR-OIDC-16.18-1 | AS | 取り消せない長いアクセス トークンを使われ続ける（16.18） | アクセス トークンの期限を短くし、リフレッシュ トークンで取り直す（SHOULD）。利用者が取り消せるようにする（SHOULD） | `UpdateAccessTokenByRefreshTokenAsync`・`RevokeTokenAsync` | `OAuth2AndOIDCClientRequestsTests.RefreshToken`・`RevokeAndIntrospect_ClientSecretBasic` | 測らない（使う側。期限を決め、取り消しを受けるのは AS。クライアントが取り直し・取り消しを送ることは測る） | `THR-OIDC-16.18-1`・`THR-OIDC-16.18-2` |
| OTR-THR-OIDC-16.19-1 | クライアント・AS | `client_secret` から作る HMAC の鍵が短く、総当たりで破られる（16.19） | `client_secret` は、アルゴリズムの MAC の鍵の長さ以上（HS256 なら 32 オクテット以上。MUST） | `JWS_HS*`（`client_secret` を鍵にする） | `JoseKeyLengthTests.Hmac_ShortKey_Throws` | 測る（#816。`OTR-REQ-RFC7518-3.2-2` と同じ。短い鍵は、作るときに `ArgumentException`） | `OTR-REQ-RFC7518-3.2-2`・`OTR-THR-RFC8725-2.2-1`・`THR-OIDC-16.19-1` |
| OTR-THR-OIDC-16.20-1 | クライアント | 認可要求のパラメタ（`max_age`・`acr_values` など）を、途中で書き換えられる（16.20） | 署名した要求（要求オブジェクト）を使う | `RequestObject.Create` | `RequestObjectTests.Oidc_Rsa` | 測る（署名した要求を使うかは使う側） | `OTR-REQ-RFC9101-4-1` |
| OTR-THR-OIDC-16.22-1 | AS | 307 のリダイレクトで、OP への資格情報が RP へ転送される（16.22） | `redirect_uri` への転送に 307 を使わない（MUST NOT）。303 がよい | — | — | 測らない（使う側。1 節の `OTR-THR-RFC9700-4.12-1` と同じ） | `OTR-THR-RFC9700-4.12-1`・`THR-OIDC-16.22-1` |
| OTR-THR-OIDC-16.23-1 | クライアント | iOS で、独自の URI スキームを別のアプリに横取りされる（16.23） | 主張した URI（claimed URI）を使う | — | — | 測らない（対象外。部品はネイティブ アプリの URI スキームを扱わない） | `THR-OIDC-16.23-1` |

- 16.21（暗号化した要求）は、16.1 の行にまとめた（脅威も対策も同じ）

### 2.1 集計（2026-12-15）

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| OIDC Core §16 | 22 | 9 | 4 | 0 | 0 | 0 | 9 |

- 不適合は無い（#816 で、HMAC の鍵の長さを測るようにした）

---

## 3. RFC 9449（DPoP）§11

原典：RFC 9449 OAuth 2.0 Demonstrating Proof of Possession (DPoP)（2023-09）<https://www.rfc-editor.org/rfc/rfc9449> の 11 節。
**部品は、証明を作る（クライアント）・確かめる（AS・RS を助ける `DPoPProof.Verify`・`VerifyForResource`）を持つ。** `jti` の台帳・nonce の発行と照合・`dpop_jkt` の照合は持たない（要求の一覧の 4 節）。
汎用認証サイトの脅威の一覧には、まだ RFC 9449 の節が無い（関連の列は空）。

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-RFC9449-11.1-1 | AS・RS | 写した証明を、同じエンドポイントで再び送る（11.1） | 作成から限られた時間だけ受ける（MUST） | `DPoPProof.Verify`（`iat` の窓。既定は 5 分前から 1 分先まで） | `DPoPProofTests.Verify_Rejects`・`Verify_FractionalIat` | 測る | `OTR-REQ-RFC9449-4.3-11`・`OTR-THR-RFC9700-4.10-1` |
| OTR-THR-RFC9449-11.1-2 | AS・RS | 同上を、窓の中で送る（11.1） | 窓の間、`jti` を覚えて、同じ値を断る（原典は手段を示すだけ）。大きすぎる `jti` を断るか、ハッシュだけを覚える（should） | — | — | 測らない（使う側。部品は `jti` の台帳を持たない） | `OTR-THR-RFC9700-4.10-1` |
| OTR-THR-RFC9449-11.2-1 | AS・RS | 鍵を持つ者が、先の時刻の証明を作り溜めて、鍵の無い機械へ持ち出す（11.2） | サーバが nonce を出す。nonce を使わないなら、長いアクセス トークンを出さない（SHOULD NOT） | — | — | 測らない（使う側。nonce の発行と照合・トークンの期限は使う側：`OTR-REQ-RFC9449-4.3-10`） | `OTR-REQ-RFC9449-4.3-10` |
| OTR-THR-RFC9449-11.3-1 | AS・RS | nonce を出したのに、`nonce` の無い証明を受ける（11.3） | 受けない（MUST NOT） | — | — | 測らない（使う側：`OTR-REQ-RFC9449-4.3-10`。`Verify` はペイロードを返し、`nonce` の照合は使う側） | `OTR-REQ-RFC9449-4.3-10` |
| OTR-THR-RFC9449-11.4-1 | クライアント | クライアントの文脈で、信頼できないコード（XSS など）が動き、証明を作らせる・鍵を持ち出す（11.4） | 鍵を取り出せない形で持つ。信頼できないコードを動かさない | — | — | 測らない（使う側。鍵の置き場所と画面は使う側） | — |
| OTR-THR-RFC9449-11.5-1 | AS・RS | ほかの用途の JWT を、証明として使う（11.5） | ヘッダの `typ` が `dpop+jwt` かを確かめる（MUST） | `DPoPProof.Verify` | `DPoPProofTests.Verify_Rejects` | 測る | `OTR-REQ-RFC9449-4.3-4`・`OTR-THR-RFC8725-2.8-1` |
| OTR-THR-RFC9449-11.6-1 | AS・RS | 弱い・対称の・`none` のアルゴリズムで、証明を作る（11.6） | 安全な非対称の署名のアルゴリズムだけを受け、`none` を受けない（MUST） | `DPoPProof.Verify`（`algs` で絞れる） | `DPoPAndGrantsRequirementTests.DPoP_Verify_RejectsNoneAndMac`・`DPoPProofTests.Verify_Rejects`・`Verify_RejectsShortRsaKey` | 測る | `OTR-REQ-RFC9449-4.3-5`・`OTR-REQ-RFC9449-4.3-6` |
| OTR-THR-RFC9449-11.7-1 | AS・RS | 証明が覆わない本文・ヘッダを書き換えて、再び送る（11.7） | （原典は範囲外とし、TLS で足りることが多いと述べる） | — | — | 測らない（原典の範囲外） | — |
| OTR-THR-RFC9449-11.8-1 | RS | 別の鍵・別のトークンに、証明を付け替える（11.8） | トークンの `cnf.jkt`（鍵の SHA-256 の指紋）と証明の鍵、証明の `ath`（トークンの SHA-256）とトークンを照合する | `DPoPProof.VerifyForResource` | `DPoPProofTests.VerifyForResource` | 測る | `OTR-REQ-RFC9449-4.3-12` |
| OTR-THR-RFC9449-11.9-1 | AS | 盗んだ `code` を、攻撃者の鍵の証明で引き換える（11.9） | 認可要求の `dpop_jkt` で、`code` をクライアントの鍵に縛る | — | — | 測らない（使う側。`dpop_jkt` の照合は使う側：`OTR-REQ-RFC9449-10-1`。`Verify` が `jkt` を返す） | `OTR-REQ-RFC9449-10-1`・`OTR-THR-RFC9700-4.5-2` |
| OTR-THR-RFC9449-11.11-1 | AS | クライアント認証と証明が、暗号で結び付いていない（同じ TLS の中に写される。11.11） | （原典は範囲外とする） | — | — | 測らない（原典の範囲外） | — |

- 11.10（ハッシュのアルゴリズムの切り替え）は脅威ではなく、SHA-256 だけを使う理由の説明なので、行にしない

### 3.1 集計（2026-12-14）

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| RFC 9449 §11 | 11 | 4 | 0 | 0 | 0 | 0 | 7 |

---

## 4. SAML 2.0

原典：Security and Privacy Considerations for the OASIS Security Assertion Markup Language (SAML) V2.0（saml-sec-consider-2.0-os。2005-03-15）<https://docs.oasis-open.org/security/saml/v2.0/saml-sec-consider-2.0-os.pdf>。
**この原典は規範ではない（Abstract に non-normative とある）が、中の MUST は、Core・Bindings・Profiles の要求を写したものである。** 照らす要求は、要求の一覧の 1 節（SAML 2.0）の行に書く。
**部品は、SP の役（応答を受ける・要求を送る）と、IdP の役を助ける関数（要求を受ける・応答を作る）を持つ。** SOAP・Artifact・ECP・Single Logout・名前識別子の管理は持たない（その節の脅威は、まとめて「対応しない機能」の 1 行にした）。
汎用認証サイトの脅威の一覧には、SAML の節が無い（汎用認証サイトの IdP の役は MultiPurposeAuthSite#484、SP の役は MultiPurposeAuthSite#485 が受け持つ）。

### 4.1 原典の節

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-SAMLSEC-5.1-1 | SP | 1 回だけ使うはずの Assertion（`OneTimeUse`）を、取っておいて使い回す（5.1） | `OneTimeUse` に従う（保持する実装は MUST。Core 2.5.1.5） | — | — | 測らない（使う側。部品は Assertion を保持しない） | `OTR-REQ-SAML-PROF-4.1.4.5-2` |
| OTR-THR-SAMLSEC-5.2.1-1 | IdP | 処理の重い要求を大量に送り、サービスを止める（5.2.1） | 下の層でのクライアント認証・署名した要求・口への接続の制限（原典は手段を示すだけ）。署名した要求を写して送り続けるのは、`ds:SignatureProperties` の時刻で署名の新しさを見て防ぐ（5.2.1.2） | `SAML2Client.VerifyRequest` | `IdPSideTests.VerifyRequest_Rejected` | 測らない（使う側。署名を求めるか・接続を限るかは使う側。部品は `ds:SignatureProperties` の時刻を見ない。署名が在れば確かめることは測る：`OTR-REQ-SAML-CORE-3.2.1-1`。XML 爆弾は 4.2 の `OTR-THR-XMLATK-3`） | `OTR-REQ-SAML-CORE-3.2.1-1`・`OTR-THR-XMLATK-3` |
| OTR-THR-SAMLSEC-6.3.1-1 | SP・IdP | 悪意のリダイレクトで、ログアウトなどの副作用のある口を踏ませる（6.3.1） | 副作用のある口に、今のセッションに対応する一時の値を求める | — | — | 測らない（使う側。部品は Single Logout を持たず、口は使う側の画面） | — |
| OTR-THR-SAMLSEC-6.4.1-1 | SP・IdP | 応答を盗み見て写し、利用者になりすます（6.4.1） | 応答がサイトとブラウザの間を通るときは、機密性を保つ（MUST） | — | — | 測らない（配備で決まる。TLS） | `OTR-THR-SAMLSEC-7.1.1-1` |
| OTR-THR-SAMLSEC-6.4.1-2 | SP | 盗んだ Assertion を、期限の中で使う（6.4.1） | すべての Assertion の有効期間を確かめ、期限の切れたものを断る（MUST）。より厳しく `IssueInstant`・`AuthnInstant` を見てもよい（MAY） | `SAML2Client.VerifyResponseWithReason`（`NotYetValid`・`Expired`） | `SAML2ClientTests.NotBefore_Future_Rejected`・`NotOnOrAfter_Expired` | 測る（有効期間：`OTR-REQ-SAML-CORE-2.5.1.1-1`・`OTR-REQ-SAML-PROF-4.1.4.3-2`。読めない時刻と評価できない条件：`OTR-REQ-SAML-CORE-2.5.1.1-2`（#798）。`IssueInstant` は見ない（MAY）） | `OTR-REQ-SAML-CORE-2.5.1.1-1`・`OTR-REQ-SAML-CORE-2.5.1.1-2` |
| OTR-THR-SAMLSEC-6.4.2-1 | SP | 悪意のサイトが、受けた応答を別の SP へ送り、利用者になりすます（6.4.2） | 応答の `Recipient` が、自分の ACS の URL と一致するかを確かめる（MUST） | `SAML2Client.VerifyResponseWithReason`（`RecipientMismatch`。署名した応答の `Destination`・`Audience` も照合する） | `SAML2ClientTests.RecipientMismatch`・`SAML2AttackTests.Destination_OtherSp_ResponseSigned_Rejected`・`CmnClientParamsTests.Saml2_ReadsSpEntityId` | 測る（ACS の URL を渡さない（空の）ときは照合しない。渡すのは使う側：`VerifyResponseWithReason` の remarks） | `OTR-REQ-SAML-PROF-4.1.4.3-1`・`OTR-REQ-SAML-CORE-3.2.2-3`・`OTR-REQ-SAML-BIND-3.5.5.2-1` |
| OTR-THR-SAMLSEC-6.4.3-1 | SP | 利用者や悪意の者が、Assertion を偽造・改ざんする（6.4.3） | 署名を確かめ、発行者を確かめる（MUST） | `SAML2Client.VerifyResponseWithReason`・`SignedXml2.Verify` | `SAML2ClientTests.VerifyResponse_Rejected`・`Issuer_Conflicted`・`SAML2RequirementTests.Sp_Issuer_ExactMatch`・`SAML2AttackTests.ResponseSigned_StripSignature_Rejected` | 測る | `OTR-REQ-SAML-CORE-3.2.2-1`・`OTR-REQ-SAML-CORE-2.3.3-1`・`OTR-REQ-SAML-PROF-4.1.4.5-1`・`OTR-REQ-SAML-PROF-4.1.4.2-1` |
| OTR-THR-SAMLSEC-6.4.4-1 | SP | ブラウザに残った Assertion を、後で使い回す（6.4.4・6.4.5 の送り直し） | 期間を短くし、SP は Assertion を使い回させない（1 回だけ使う。Profiles 4.1.4.5） | — | — | 測らない（使う側。部品は使った ID を覚えない：`OTR-REQ-SAML-PROF-4.1.4.5-2`） | `OTR-REQ-SAML-PROF-4.1.4.5-2` |
| OTR-THR-SAMLSEC-6.4.6-1 | SP | `RelayState` を書き換え・作り、望まない副作用を起こす。中身が IdP や盗み見る者に見える（6.4.6） | `RelayState` の完全性と機密性を守る（推奨） | `SAML2Bindings`（HTTP-Redirect の署名は `RelayState` を含む） | `SAML2BindingsTests.Redirect_SignAndVerify`・`Redirect_Request_SignedPartOnly` | 測らない（使う側。`RelayState` の中身を作り、戻りで確かめるのは使う側。部品は、Redirect の署名に `RelayState` を含めることまで：`OTR-REQ-SAML-BIND-3.4.4.1-4`） | `OTR-REQ-SAML-BIND-3.4.4.1-4` |
| OTR-THR-SAMLSEC-7.1.1-1 | SP・IdP | 盗み見・資格情報の盗み・メッセージの削除と改ざん・中間者（7.1.1.1・7.1.1.2・7.1.1.6〜7.1.1.8） | TLS で、機密性・完全性・相手の認証を得る | — | — | 測らない（配備で決まる） | `OTR-THR-SAMLSEC-6.4.1-1`・`OTR-THR-OIDC-16.17-1` |
| OTR-THR-SAMLSEC-7.1.1.3-1 | SP | 盗んだ bearer の Assertion で、利用者になりすます（7.1.1.3） | Assertion の `AudienceRestriction` に自分が在るかを確かめる（原典は手段の 1 つとして挙げる） | `SAML2Client.VerifyResponseWithReason`（`AudienceMismatch`） | `CmnClientParamsTests.Saml2_ReadsSpEntityId`・`IdPSideTests.Response_MultipleAudiences` | 一部（自分の entityID・ACS の URL との照合は測る：`OTR-REQ-SAML-CORE-2.5.1.1-1`。複数の `AudienceRestriction` は 1 つに限る：`OTR-REQ-SAML-CORE-2.5.1.4-1` の「一部」） | `OTR-REQ-SAML-CORE-2.5.1.1-1`・`OTR-REQ-SAML-CORE-2.5.1.4-1` |
| OTR-THR-SAMLSEC-7.1.1.9-1 | IdP | ログイン中の利用者を、再び認証させずに装う（7.1.1.9） | IdP は有効なセッションを持ち、要求とセッションの対応を確かめてから応答する（この脅威を気にする実装では MUST） | — | — | 測らない（使う側。セッションは IdP の側が持つ） | — |
| OTR-THR-SAMLSEC-7.1.4-1 | SP・IdP | Single Logout の要求から名前識別子を集める。署名の無いログアウトの要求を挿し込む（7.1.4） | TLS を使い、`LogoutRequest` に署名する | — | — | 測らない（対応しない機能。部品は Single Logout を持たない：`OTR-REQ-SAML-PROF-4.1.4.2-7`） | `OTR-REQ-SAML-PROF-4.1.4.2-7` |
| OTR-THR-SAMLSEC-OTHER-1 | — | SOAP・Artifact・URI の Binding、ECP・IdP の発見・名前識別子の管理の各プロファイルの脅威（6.1・6.2・6.5・6.6・7.1.2・7.1.3・7.2） | （各節） | — | — | 測らない（対応しない機能。部品は HTTP-Redirect と HTTP-POST の Binding と、Web Browser SSO のプロファイルだけを持つ） | — |

- 7.1.1.4（送り直し）・7.1.1.5（メッセージの挿し込み）は、Binding の節（6.4.4・6.4.5、4.2）に委ねられているので、行にしない
- 原典の 4 節（認証・機密性・完全性・鍵の管理・TLS）は、手段の一般論なので行にしない。鍵の長さは、対になる一覧の `OTR-THR-RFC8725-2.2-1` で受ける

### 4.2 公開された攻撃の型（#753）

原典の後に公開された、XML の署名と XML の読み方への攻撃の型。1〜5 は #753 で SP の役に当てた（`SAML2AttackTests`・`SAML2XmlParsingTests`。E2E は `Samples4SpRp` の `ExternalLoginE2E.ps1 -Tamper`）。

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-XMLATK-1 | SP・IdP | 署名の付け替え（XML Signature Wrapping）：署名した要素を残したまま、署名していない別の要素を読ませる | 署名の参照が根の ID を指し、その ID の要素がちょうど 1 つで、読むのが署名した要素であること | `SignedXml2.Verify`・`SAML2Client.VerifyResponseWithReason`・`VerifyRequest` | `SAML2AttackTests.Wrapping_EvilAssertionInResponse_Rejected`・`Wrapping_MoveSignedAssertionToExtensions_Rejected`・`Wrapping_EvilAssertionInSignatureObject_SignedValues`・`DuplicateId_OtherNamespace_Rejected`・`SignedXml2Tests.SignatureWrapping_WrongReference_False`・`SAML2RequirementTests.IdP_PostRequest_SignatureWrapping_False` | 測る（#753・#769） | `OTR-REQ-SAML-CORE-5.4.2-1`・`OTR-REQ-SAML-CORE-1.3.4-1`・`OTR-REQ-SAML-PROF-4.1.4.3-4`・`OTR-REQ-SAML-CORE-5.4.2-2` |
| OTR-THR-XMLATK-2 | SP・IdP | 署名の変換（XPath など）で、メッセージの中身を署名の対象から外す | 署名の対象から中身を外す変換を受けない | `SignedXml2.Verify` | `SAML2RequirementTests.Sp_SignatureWithExcludingTransform_Rejected` | 測る | `OTR-REQ-SAML-CORE-5.4.4-1` |
| OTR-THR-XMLATK-3 | SP・IdP | XML 爆弾（実体の展開を重ねる）で、署名を確かめる前に資源を使い果たさせる（CWE-776） | DTD を処理せずに読む | `XmlLib.LoadXmlWithoutDtd`（`SignedXml2.Verify`・`SAML2Client`）・`SAML2Metadata` | `SAML2XmlParsingTests.Bomb_WithReason_Unreadable`・`Bomb_BoolThrows_VerifyPostFalse`・`Bomb_Metadata_Null`・`Doctype_SignedResponse_Rejected` | 測る（#770） | `OTR-THR-SAMLSEC-5.2.1-1` |
| OTR-THR-XMLATK-4 | SP・IdP | XXE：外部の実体・外部の DTD で、外へ取りに行かせる・手元のファイルを読ませる（CWE-611） | 外部の実体を解決しない（`XmlResolver = null`）、DTD を処理しない | `XmlLib.LoadXmlWithoutDtd`・`SAML2Metadata` | `SAML2XmlParsingTests.Xxe_Url_NotFetched`・`Xxe_LocalFile_NotRead`・`Xxe_Metadata_Null`・`Xxe_Listener_CountsFetch_Control` | 測る（#753・#770） | — |
| OTR-THR-XMLATK-5 | SP | 値の途中にコメントを入れ、署名を保ったまま、読む値を切り詰めさせる（CERT/CC VU#475445） | 値を、コメントで切れた一部ではなく、全体で読む | `SAML2Client.VerifyResponseWithReason` | `SAML2XmlParsingTests.CommentInjection_ReadsWholeValue` | 測る（#753） | — |
| OTR-THR-XMLATK-6 | SP・IdP | 呼び出し側の値（issuer・entityID・URL・証明書など）に記号を混ぜ、作る XML の構造を変えさせる（XML の挿し込み。CWE-91） | 呼び出し側の値を、テンプレートの置換でなく、DOM の API で値として入れる（エスケープされる） | `SAML2Bindings.CreateRequest`・`CreateMetadata`・`CreateResponse`・`CreateAssertion` | `SAML2BindingsTests.CreateRequest_IssuerIsEscaped`・`CreateMetadata_ValuesAreEscaped` | 測る（#700・#787。ANALYSIS.md の注意書きから足した） | — |
| OTR-THR-XMLATK-7 | SP・IdP | 弱い署名の方式（SHA-1 など）の署名を受けさせる。署名の方式の名前を、鍵の方式と違うものに替える | 受ける署名の方式を許可リストで限り、鍵の方式と一致を確かめる | `SAML2Bindings.VerifyRedirect`（既定の許可リストは SHA-256・384・512。`SigAlg` が鍵と合わなければ失敗）・`SAML2Bindings.VerifyPost`（同じ許可リストで `SignatureMethod` を限り、`DigestMethod` もその方式のハッシュだけを受ける。`SignedXml2.Verify` の一覧を受ける版）。`SAML2Client` の検証の口は、どちらにも `sigAlgs` を渡す | `SAML2BindingsTests.Redirect_SigAlgByHash`・`Redirect_SigAlgMismatch`・`Post_Sha1Signature_DefaultRejected`・`Post_Sha256Signature_SigAlgs`・`SAML2ClientTests.VerifyResponse_Post_Sha1Signature`・`VerifyRequest_Post_Sha1Signature`・`SignedXml2Tests.Verify_SignatureMethods_Sha1`・`Verify_SignatureMethods_Digest` | 測る（#604・#643・#822。HTTP-POST の XML 署名は、2026/12/16 まで方式を限らず SHA-1 も受けていた。汎用の `SignedXml2.Verify`（一覧を渡さない版）は、今も限らない） | `OTR-REQ-SAML-BIND-3.4.4.1-4`・`OTR-THR-RFC8725-2.1-4` |
| OTR-THR-XMLATK-8 | SP・IdP | 短い RSA の鍵（2048 ビット未満）で作った署名を受けさせる・作る（総当たりで鍵を割り出し、署名を偽造する） | 2048 ビット未満の RSA の鍵では、署名を作らず、検証もしない（NIST SP 800-131A Rev. 2 3 節 Table 2：作るのは Disallowed。検証は Legacy use で、保存した署名を確かめるときだけ。SAML のメッセージは当たらない） | `SignedXml2.Create`・`Verify`（`SAML2Bindings.EncodeAndSignPost`・`VerifyPost`・`CreateAssertion` が通る）・`SAML2Bindings.EncodeAndSignRedirect`・`VerifyRedirect`（RSA・`DigitalSign` の両方）。判定は `JwsFactory.HasAcceptableKeyLength`（#816 と同じ数え方） | `SignedXml2Tests.Create_ShortRsaKey_Throws`・`Verify_ShortRsaKey_False`・`SAML2BindingsTests.ShortRsaKey_Sign_Throws`・`ShortRsaKey_VerifyRedirect_False` | 測る（#828。作る口は `ArgumentException`、検証する口は `false`） | `OTR-THR-RFC8725-2.1-4` |
| OTR-THR-XMLATK-9 | SP・IdP | 縮めたメッセージ（HTTP-Redirect Binding の DEFLATE）を、署名を確かめる前に展開させ、小さなクエリから大きな XML を作らせて資源を使い果たさせる（展開の爆弾。CWE-409。Keycloak の GHSA-xv6h-r36f-3gp5・ruby-saml の GHSA-92rq-c8cf-prrq と同じ型） | 展開した後の大きさに上限を持ち、超えたら展開をやめて読めないものとして断る | `SAML2Bindings.DecodeRedirect`（上限は引数 ＞ `MaxInflatedSize` ＞ 既定 256 KB）・`DeflateCompression.Decompress(byte[], long)`。`SAML2Client` の Redirect の口が通る | `SAML2BindingsTests.Redirect_Decode_InflatedSizeLimit`・`Redirect_MaxInflatedSize_Default`・`Redirect_MaxInflatedSize_RejectsNonPositive`・`SAML2ClientTests.Redirect_InflatedOverLimit_Unreadable`・`DeflateCompressionTests.Bytes_Limited_HighlyCompressed_StopsAtLimit` | 測る（#863。2026/12/29 までは上限なしに全部を展開していた。大きさを抑えていたのはサーバの URL の長さの上限だけ） | `OTR-THR-XMLATK-3`・`OTR-THR-SAMLSEC-5.2.1-1` |

- 6・7 は、#756 で `Framework/ANALYSIS.md` の注意書きから足した。8 は #828 で足した（#816 の鍵の長さを、XML 署名・HTTP-Redirect の署名に広げた）。9 は #863 で足した（MultiPurposeAuthSite#597 で、似た製品の advisory を当てて見つけた）

#### 4.2.1 XML Signature 1.1 の 8 節（#875）

原典：XML Signature Syntax and Processing Version 1.1（W3C Recommendation。2013-04-11）<https://www.w3.org/TR/xmldsig-core1/> 8 節（Security Considerations）。
**部品は、XML 署名の処理そのもの（変換・正規化・ダイジェスト）を .NET の `SignedXml` に任せ、その前後で、署名の対象・参照・方式・鍵を限る**（`SignedXml2.Verify`）。SAML の値は、署名を確かめた要素から読む（`SAML2Client`。4.2 の `OTR-THR-XMLATK-1`）。

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-XMLDSIG-8.1-1 | SP・IdP | 取り置いた変換の結果を使い、いま受けた文書とは別の中身を確かめる（8.1） | 受けた文書そのものを、その都度たどって確かめる | `SignedXml2.Verify`（受けた文字列を読み、その文書の中の要素を確かめる） | — | 測らない（当たらない。部品は変換の結果を取り置かない） | — |
| OTR-THR-XMLDSIG-8.1.1-1 | SP・IdP | 署名の外に在る部分（変換で外した部分・署名した要素を包む部分）や、内部の実体・名前空間の文脈で、署名を保ったまま中身を変える（8.1.1。正規化しない実装は内部の実体を使わない（SHOULD）） | 署名した要素の中だけを使う。DTD（内部の実体）を受けない。作る署名は Exclusive C14N | `SAML2Client.VerifyResponseWithReason`（値は署名した要素から）・`XmlLib.LoadXmlWithoutDtd`・`SignedXml2.Create` | `SAML2AttackTests.AssertionOnlySigned_EditUnsignedResponse_Rejected`・`SignedXml2Tests.Doctype_SignedXml_False`・`Create_SignedInfoIsExclusiveC14N` | 測る（#769・#770・#763） | `OTR-THR-XMLATK-1`・`OTR-THR-XMLATK-3` |
| OTR-THR-XMLDSIG-8.1.2-1 | — | 利用者に見せたものと違う中身に署名させる（8.1.2。表示のための入力も署名する） | 見せたものに署名する | — | — | 測らない（当たらない。部品の署名は、利用者に見せて同意を取るものではない） | — |
| OTR-THR-XMLDSIG-8.1.3-1 | SP・IdP | 確かめた形と違う形（変換の前の値・正規化の前の値）で処理する（8.1.3。文書は NFC（MUST）、符号の正規化を変換でしない（SHOULD NOT）） | 確かめた要素を、そのまま処理する | `SAML2Client.VerifyResponseWithReason`（値を、署名を確かめたのと同じ読み手の文書の、同じ要素から読む。変換は enveloped と C14N だけ） | `SAML2AttackTests.Wrapping_EvilAssertionInSignatureObject_SignedValues`・`SAML2XmlParsingTests.CommentInjection_ReadsWholeValue` | 一部（確かめた要素を処理することは測る。NFC は確かめない：作る値は呼び出し側が渡し、受けた値を正規化しない） | `OTR-THR-XMLATK-5` |
| OTR-THR-XMLDSIG-8.2-1 | SP・IdP | 共有の鍵（MAC）を持つ検証者が、署名を偽造する（8.2） | 検証者が偽造できない方式（公開鍵の署名）を使う | `SignedXml2`（RSA の鍵だけを持つ） | `SignedXml2Tests.HmacWithPublicKey_False` | 測る（#879） | `OTR-THR-XMLDSIG-BP-26` |
| OTR-THR-XMLDSIG-8.3-1 | SP・IdP | 弱い方式・短い鍵、処理の重いパラメタ（変換・実行できる中身）で、偽造させる・資源を使い果たさせる（8.3） | 方式と鍵の長さを限り、重い変換を受けない | `SignedXml2.Verify`・`SAML2Bindings.VerifyPost`・`VerifyRedirect` | `OTR-THR-XMLATK-7`・`8` のテスト、`SignedXml2Tests.ManyTransforms_False`・`Bomb_False` | 測る（#822・#828・#770。変換の数は観測（#879）） | `OTR-THR-XMLATK-7`・`OTR-THR-XMLATK-8`・`OTR-THR-XMLDSIG-BP-9` |
| OTR-THR-XMLDSIG-8.4-1 | SP・IdP | 詳しいエラーの応答から、方式の処理の様子を知られる（8.4。SHOULD NOT） | 相手に詳しい理由を返さない | `SignedXml2.Verify`（bool だけを返す）・`SAML2Client.VerifyResponseWithReason`（理由は呼び出し側に返す） | — | 測らない（使う側。部品は相手に応答を返さない。理由を画面・応答に出すかは使う側） | — |

#### 4.2.2 XML Signature Best Practices（#875）

原典：XML Signature Best Practices（W3C Working Group Note。2013-04-11）<https://www.w3.org/TR/xmldsig-bestpractices/> の Best Practice 1〜27（2 節は実装、3 節はアプリ、4 節は署名する側と検証する側。規範ではない）。
**実装（2 節）の多くは .NET の `SignedXml` が受け持つ**（既定で受ける変換は C14N・enveloped・base64・license・decrypt#XML で、XPath・XSLT を受けない。#879 で読んで確かめた）。アプリ（3 節）は、`SAML2Client` と `SignedXml2` が受け持つ。

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-XMLDSIG-BP-1 | SP・IdP | 署名を確かめる前に、重い処理（参照の変換）をさせる | 危ない処理は、署名を確かめた後にする | `SignedXml2.Verify`（ID・署名の位置・参照の数・方式・鍵の長さを、`CheckSignature` の前に確かめる）・.NET の `CheckSignature`（SignedInfo の署名を、参照のダイジェストの前に確かめる） | `SignedXml2Tests.ManyTransforms_False`・`Bomb_False` | 測る（順は .NET による。部品のテストは順を直には測らない：`ANALYSIS.cve.md` 5 節） | `OTR-THR-XMLATK-3` |
| OTR-THR-XMLDSIG-BP-2 | SP・IdP | 数学的に正しいだけの署名（攻撃者の鍵）を、信頼する | 検証の鍵を、信頼できる所から得る | `SignedXml2.Verify`（呼び出し側が渡す鍵だけで確かめ、`KeyInfo` を使わない） | `SignedXml2Tests.KeyInfoOfAttacker_False`・`Tampered_OrOtherKey_False` | 測る（#879。証明書の連鎖・失効を確かめるのは、鍵を渡す使う側） | `OTR-THR-SAMLSEC-6.4.3-1` |
| OTR-THR-XMLDSIG-BP-3 | SP・IdP | XSLT の変換で、資源を使い果たさせる | XSLT を受けない | .NET の `SignedXml`（既定の変換の一覧に XSLT が無い） | `SignedXml2Tests.XsltTransform_False` | 測る（観測。#875。部品は変換を限らず、.NET の既定の一覧に任せる） | — |
| OTR-THR-XMLDSIG-BP-4 | SP・IdP | XSLT の拡張で、任意のコードを動かす | XSLT の拡張を受けない | — | — | 測らない（当たらない。XSLT の変換を受けない：`OTR-THR-XMLDSIG-BP-3`） | `OTR-THR-XMLDSIG-BP-3` |
| OTR-THR-XMLDSIG-BP-5 | SP・IdP | XPath の変換で、資源を使い果たさせる・中身を署名から外す | XPath の変換を受けない・限る | .NET の `SignedXml`（既定の変換の一覧に XPath が無い）・`SAML2Metadata.ParseSigned`（変換は enveloped と Exclusive C14N だけ） | `SAML2RequirementTests.Sp_SignatureWithExcludingTransform_Rejected`・`SAML2MetadataTests.ParseSigned_XPathTransformExcludingContent` | 測る（#801） | `OTR-THR-XMLATK-2` |
| OTR-THR-XMLDSIG-BP-6 | SP・IdP | 流して読む XPath の軸（descendant など）で、資源を使い果たさせる | 流して読むときに、その軸を避ける | — | — | 測らない（当たらない。流して読まず、XPath の変換を受けない） | `OTR-THR-XMLDSIG-BP-5` |
| OTR-THR-XMLDSIG-BP-7 | SP・IdP | `KeyInfo` の `RetrievalMethod` で、繰り返し・危ない変換をさせる | `RetrievalMethod` を使わない・限る | `SignedXml2.Verify`（`KeyInfo` から鍵を取らない。`CheckSignature` に鍵を渡す） | `SignedXml2Tests.KeyInfoOfAttacker_False` | 測らない（当たらない。`KeyInfo` を読まない。テストの列は、当たらない根拠（`KeyInfo` の鍵を使わないこと）を測るもの。`RetrievalMethod` を置いたテストは無い） | `OTR-THR-XMLDSIG-BP-2` |
| OTR-THR-XMLDSIG-BP-8 | SP・IdP | 外部の参照（URI）で、手元のファイルを読ませる・外へ取りに行かせる | 外部の参照を限る | `SignedXml2.Verify`（参照は `#referenceId` ちょうど 1 つ）・`XmlLib.LoadXmlWithoutDtd`（外部の実体を解決しない） | `SignedXml2Tests.SignatureWrapping_WrongReference_False`・`Xxe_NotFetched` | 測る（#770） | `OTR-THR-XMLATK-4` |
| OTR-THR-XMLDSIG-BP-9 | SP・IdP | 参照に変換を限りなく並べ、資源を使い果たさせる | 変換の数に上限を持つ | .NET の `SignedXml`（変換は SignedInfo の署名を確かめた後に実行する） | `SignedXml2Tests.ManyTransforms_False` | 測る（観測。#879。部品は数を限らない） | `OTR-THR-XMLDSIG-8.3-1` |
| OTR-THR-XMLDSIG-BP-10 | SP・IdP | 何に署名されたかを、アプリが知れない | 署名された中身を、アプリに知らせる | `SignedXml2.Verify`（確かめる対象を、呼び出し側が ID で指定する） | `SignedXml2Tests.SignatureWrapping_WrongReference_False`・`TwoReferences_False` | 測る（#753・#879） | `OTR-THR-XMLATK-1` |
| OTR-THR-XMLDSIG-BP-11 | IdP | 証明書を符号化し直し、証明書の署名を壊す | 証明書を符号化し直さない | `SignedXml2.Create`（署名に `KeyInfo`・証明書を入れない） | — | 測らない（当たらない） | — |
| OTR-THR-XMLDSIG-BP-12 | SP・IdP | 署名された中身が、期待するものか確かめない | 署名された中身（ID・変換）を、期待と照らす | `SignedXml2.Verify`・`SAML2Client.VerifyResponseWithReason` | `OTR-THR-XMLATK-1` のテスト | 測る（#753・#769） | `OTR-THR-XMLATK-1` |
| OTR-THR-XMLDSIG-BP-13 | IdP | XPath の書き誤りで、何も署名しない | 守りたい要素に署名したことを確かめる | `SignedXml2.Create`（ID で参照し、対象がただ 1 つでなければ作らない） | `SignedXml2Tests.DuplicateId_Create_Throws`・`TargetNotUnique_Create_Throws` | 測る（#776。XPath で署名しない） | — |
| OTR-THR-XMLDSIG-BP-14 | SP・IdP | 名前は合うが別の場所に在る要素を読ませる（署名の付け替え） | 参照の要素の名前だけでなく、位置も確かめる | `SignedXml2.Verify`（ID がただ 1 つ・署名は対象の直下）・`SAML2Client`（値は Response の直下の Assertion から） | `SAML2AttackTests.Wrapping_MoveSignedAssertionToExtensions_Rejected`・`Wrapping_MoveSignedAssertionToSignatureObject_Rejected` | 測る（#753・#769） | `OTR-THR-XMLATK-1` |
| OTR-THR-XMLDSIG-BP-15 | SP・IdP | 一部だけ署名し、残りを差し替える | 文書のすべてに署名する | `SAML2Bindings.CreateAssertion`・`EncodeAndSignPost`（根の要素全体に署名する）・`SAML2Client`（署名していない Response の値を照合に使わない） | `SAML2AttackTests.AssertionOnlySigned_EditUnsignedResponse_Rejected` | 測る（#769） | `OTR-THR-XMLDSIG-8.1.1-1` |
| OTR-THR-XMLDSIG-BP-16 | SP | 署名したものを送り直す | 一度きりの値と時刻を組にする | `SAML2Client.VerifyResponseWithReason`（`InResponseTo`・`NotOnOrAfter` を確かめる） | `SAML2ClientTests.InResponseTo_Conflicted`・`NotOnOrAfter_Expired` | 一部（時刻と `InResponseTo` は測る。使った ID を覚えるのは使う側：`OTR-THR-SAMLSEC-6.4.4-1`） | `OTR-THR-SAMLSEC-6.4.4-1` |
| OTR-THR-XMLDSIG-BP-17 | SP | 送り直しの防ぎを、変わりうるアプリの処理に頼る | 送り直しを、セキュリティの処理の層で見分ける | — | — | 測らない（使う側。部品は状態を持たない） | `OTR-THR-SAMLSEC-6.4.4-1` |
| OTR-THR-XMLDSIG-BP-18 | SP | 一度きりの値・時刻を、署名の外で書き換える | 一度きりの値と時刻を、署名で守る | `SAML2Client.VerifyResponseWithReason`（Assertion だけを署名した応答では、`InResponseTo`・時刻を署名した Assertion から読む） | `SAML2AttackTests.AssertionOnlySigned_EditUnsignedResponse_Rejected` | 測る（#769） | — |
| OTR-THR-XMLDSIG-BP-19 | — | 長く残す署名の時刻を、署名者の言い分だけで信じる | 時刻認証局のタイムスタンプを使う | — | — | 測らない（当たらない。SAML のメッセージは、その場で確かめる） | — |
| OTR-THR-XMLDSIG-BP-20 | — | 長く残す署名に、署名の時刻が無い | 署名の時刻を入れる | — | — | 測らない（当たらない。同上） | — |
| OTR-THR-XMLDSIG-BP-21 | — | 名前空間の無い中身を包む署名で、中身が XML 署名の名前空間を引き継ぐ | `xmlns=""` などで引き継がせない | — | — | 測らない（当たらない。包む（enveloping）署名を作らず、SAML の要素は名前空間を持つ） | — |
| OTR-THR-XMLDSIG-BP-22 | — | XPath Filter の変換で、資源を使い果たさせる | XPath Filter 2 を使う | — | — | 測らない（当たらない。XPath の変換を使わず、受けない：`OTR-THR-XMLDSIG-BP-5`） | `OTR-THR-XMLDSIG-BP-5` |
| OTR-THR-XMLDSIG-BP-23 | SP・IdP | 解析しない外部の実体の参照を送り、受ける側に取りに行かせる | 外部の実体の参照を送らない | `XmlLib.LoadXmlWithoutDtd`（DTD を含む文書は断る）・作る XML は DTD を持たない | `SignedXml2Tests.Doctype_SignedXml_False`・`Xxe_NotFetched` | 測る（#770） | `OTR-THR-XMLATK-4` |
| OTR-THR-XMLDSIG-BP-24 | — | 受ける側のスキーマの検証（既定の値の補い）に頼って署名する | 既定の値を明示して書く | — | — | 測らない（当たらない。部品はスキーマで検証せず、補われる値に頼らない） | — |
| OTR-THR-XMLDSIG-BP-25 | SP・IdP | 署名を確かめる前のスキーマの検証で、文書を変えて署名を壊す | 署名を確かめる前に、文書を変える検証をしない | — | — | 測らない（当たらない。部品はスキーマで検証しない） | — |
| OTR-THR-XMLDSIG-BP-26 | SP・IdP | HMAC の出力の長さ（切り詰め）で、偽造させる | 切り詰めを、ハッシュの長さの半分にする | `SignedXml2`（HMAC で署名を作らず、受けない） | `SignedXml2Tests.HmacWithPublicKey_False` | 測らない（当たらない。HMAC を使わない。テストの列は、当たらない根拠（HMAC の署名を受けないこと）を測るもの） | `OTR-THR-XMLDSIG-8.2-1` |
| OTR-THR-XMLDSIG-BP-27 | — | 暗号化と署名に同じ鍵を使い、署名を偽造させる | 別の鍵を使う | — | — | 測らない（当たらない。部品は XML を暗号化しない：`ANALYSIS.cve.md` 4.2 節） | — |

#### 4.2.3 On Breaking SAML の署名の付け替えの型（#875）

原典：Somorovsky・Mayer・Schwenk・Kampmann・Jensen "On Breaking SAML: Be Whoever You Want to Be"（21st USENIX Security Symposium。2012）<https://www.usenix.org/conference/usenixsecurity12/technical-sessions/presentation/somorovsky> の 4.3 節（並べ替え）・5 節（14 の製品に当てた型）。
**論文が勧める対策（7.5 節「署名で守った部分だけを処理する」）に当たる形を、部品は取っている。** 署名を確かめる対象を、値を読む要素（Response か、Response の直下の Assertion）の ID で指定し（`SignedXml2.Verify`）、その ID の要素が文書の中でただ 1 つで、署名がその直下に在ることを確かめ、値もその要素から読む（`SAML2Client`）。
行は SP の役（応答を受ける）で、IdP の役（要求を受ける）は `OTR-THR-XMLATK-1` の `SAML2RequirementTests.IdP_PostRequest_SignatureWrapping_False` が測る。

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-XSW-5.1-1 | SP | 署名を取り除き、署名が無ければ確かめない実装に通させる（5.1 Signature exclusion） | 署名を必須にする | `SAML2Client.VerifyResponseWithReason`（Response か、直下の Assertion の署名が無ければ断る） | `SAML2AttackTests.ResponseSigned_StripSignature_Rejected`・`AssertionOnlySigned_EmptyResponseSignature_Rejected` | 測る（#753・#769） | `OTR-THR-SAMLSEC-6.4.3-1` |
| OTR-THR-XSW-4.3-1 | SP | 攻撃者の Assertion・元の Assertion・署名を、同じ階層に並べる（4.3 の図 7 の 1） | 署名の対象と読む要素が同じであることを確かめる | `SignedXml2.Verify`・`SAML2Client` | `SAML2AttackTests.Wrapping_EvilAssertionInResponse_Rejected` | 測る（#753） | `OTR-THR-XMLATK-1` |
| OTR-THR-XSW-4.3-2 | SP | 3 つを入れ子にする（4.3 の図 7 の 2：Assertion の中に、別の Assertion） | 同上 | 同上 | `SAML2AttackTests.Wrapping_NestedAssertions_Rejected` | 測る（#875） | `OTR-THR-XMLATK-1` |
| OTR-THR-XSW-4.3-3 | SP | 2 段に並べ、署名を攻撃者の Assertion へ移す（4.3 の図 7 の 3） | 署名が、確かめる要素の直下に在り、その要素を指すことを確かめる | `SignedXml2.Verify`（署名は対象の直下、参照は `#referenceId`） | `SAML2AttackTests.Wrapping_NestedAssertions_Rejected`・`Wrapping_MoveSignedAssertionToExtensions_Rejected` | 測る（#753・#875） | `OTR-THR-XMLATK-1` |
| OTR-THR-XSW-5.2-1 | SP | Assertion だけを署名した応答（Type 1）で、攻撃者の Assertion を前に置く・署名した Assertion を署名の `ds:Object` へ移す（5.2 の図 8） | 同上 | `SignedXml2.Verify`・`SAML2Client`（直下の Assertion がちょうど 1 つ） | `SAML2AttackTests.Wrapping_MoveSignedAssertionToSignatureObject_Rejected`・`AssertionOnlySigned_EvilAssertionInSignatureObject_SignedValues`・`AssertionOnlySigned_EvilAssertionInExtensions_SignedValues` | 測る（#753・#769） | `OTR-THR-XMLATK-1` |
| OTR-THR-XSW-5.2-2 | SP | Response を署名した応答（Type 2）を、攻撃者の Response の中に入れる・攻撃者の Response の直下へ移した署名の `ds:Object` に入れる（5.2 の図 9。WSO2・Guanxi・JOSSO） | 根の要素の署名を、根の ID で確かめる | `SAML2Client.VerifyPostSignature`（根の直下の署名を、根の ID で確かめる）・`SignedXml2.Verify` | `SAML2AttackTests.Wrapping_SignedResponseInsideEvilResponse_Rejected` | 測る（#875） | `OTR-THR-XMLATK-1` |
| OTR-THR-XSW-5.2-3 | SP | 両方を署名した応答（Type 3）で、外側の署名を壊す・外す（5.2） | Response に署名が在れば、それを確かめ、失敗したら Assertion の署名に逃げない | `SAML2Client.VerifyPostSignature` | `SAML2AttackTests.BothSigned_BrokenResponseSignature_Rejected`・`BothSigned_StripResponseSignature_SignedValues` | 測る（#769） | — |
| OTR-THR-XSW-5.3-1 | SP | 同じ ID の要素を 2 つ置き、署名の検証と処理で別の要素を見させる（5.3 OpenSAML） | ID の要素が文書の中でただ 1 つであることを確かめる | `SignedXml2.Verify`（`XmlLib.GetElementsById` がちょうど 1 つ） | `SAML2AttackTests.DuplicateId_OtherNamespace_Rejected`・`AssertionOnlySigned_DuplicateAssertionId_Rejected`・`SignedXml2Tests.SignatureWrapping_DuplicateId_False` | 測る（#753・#769） | `OTR-THR-XMLATK-1` |
| OTR-THR-XSW-5.4-1 | SP | IdP が署名した別の文書（メタデータ）で、応答を作る（5.4 OneLogin） | 署名された中身が、期待する要素（Response・Assertion）かを確かめる | `SAML2Client`（署名を確かめるのは、Response か、その直下の Assertion だけ） | `SAML2AttackTests.SignedMetadataAsResponse_Rejected` | 測る（#875） | `OTR-THR-XMLDSIG-BP-12` |
| OTR-THR-XSW-5.4-2 | SP | 署名の中の証明書（`KeyInfo`）が信頼できるかを見ず、攻撃者の鍵の署名を通させる（5.4 SimpleSAMLphp） | 信頼する鍵だけで確かめる | `SignedXml2.Verify`（呼び出し側が渡す鍵だけ） | `SignedXml2Tests.KeyInfoOfAttacker_False` | 測る（#879） | `OTR-THR-XMLDSIG-BP-2` |

#### 4.2.4 署名と値の読み手の差（#875）

原典：GitHub Security Lab "Sign in as anyone: Bypassing SAML SSO authentication with parser differentials"（2025-03-12）<https://github.blog/security/sign-in-as-anyone-bypassing-saml-sso-authentication-with-parser-differentials/>（ruby-saml の CVE-2025-25291・CVE-2025-25292）。
ruby-saml は、署名を 2 つの XML の読み手（REXML と Nokogiri）で読み、確かめた SignedInfo とは別の、片方にだけ見える署名のダイジェストで中身を比べていた。記事は、根本の原因を、ダイジェストを計算した中身・ダイジェスト・署名のつながりが無いことに置き、確かめた SignedInfo から取ったダイジェストで比べていれば、読み手が 2 つでも防げたとする（読み手を 1 つにすることは、次の版で予定されていた）。

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-SAMLPARSE-1 | SP・IdP | 署名を確かめる読み手と、値を取り出す読み手が別で、同じ文書が違って見える | 同じ読み手・同じ設定で読む | `SAML2Client.VerifyResponseWithReason`・`VerifyRequest`（値は `XmlLib.LoadXmlWithoutDtd(decodeSaml, false)` で読んだ文書から）・`SignedXml2.Verify`（同じ文字列を、同じ関数・同じ設定（DTD を処理しない・空白を保たない）で読む。どちらも .NET の `XmlDocument`） | `SAML2AttackTests.SignatureInStatusDetail_NotUsed`・`SAML2XmlParsingTests.CommentInjection_ReadsWholeValue` | 測る（#875。コードで、読み手が 1 つであることを確かめた） | `OTR-THR-XMLATK-5` |
| OTR-THR-SAMLPARSE-2 | SP・IdP | 確かめた署名（SignedInfo）と、ダイジェストの比べ方がつながらず、別の SignedInfo・別のダイジェストで確かめさせる | 確かめた SignedInfo のダイジェストを、その参照の中身と比べる | .NET の `SignedXml.CheckSignature`（確かめた SignedInfo の参照のダイジェストと比べる）・`SignedXml2.Verify`（署名は対象の直下の 1 つだけ） | `SAML2AttackTests.SignatureInStatusDetail_NotUsed`（記事の形：直下に IdP の元の署名、StatusDetail に攻撃者の中身のダイジェストを持つ署名）・`SignedXml2Tests.DigestValueComment_False`（ダイジェストの読み違えの別の型） | 測る（#875・#879） | `OTR-THR-SAMLPARSE-1` |

- `SAML2AttackTests.SignatureInStatusDetail_NotUsed` で、**StatusDetail に別の署名の写しを置いた、正しく署名した応答を、net48 は断り、net10.0 は通す**ことが分かった。.NET Framework の `SignedXml` は、署名した要素より前に別の `ds:Signature` が在ると、正しい署名も false にする（`SignedXml` だけを使って確かめた。.NET は true）。どちらでも写しの署名で通すことは無く、断る側に倒れるので、直さずに観測として残す

### 4.3 集計（2026-12-16。2026-12-31 に、#863 で足した 9 を数えた（#852）。2027-01-02 に、#875 で足した 4.2.1〜4.2.4 を数えた）

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| 原典の節（4.1） | 14 | 3 | 1 | 0 | 0 | 0 | 10 |
| 公開された攻撃の型（4.2） | 9 | 9 | 0 | 0 | 0 | 0 | 0 |
| XML Signature 1.1 の 8 節（4.2.1） | 7 | 3 | 1 | 0 | 0 | 0 | 3 |
| XML Signature Best Practices（4.2.2） | 27 | 13 | 1 | 0 | 0 | 0 | 13 |
| On Breaking SAML の型（4.2.3） | 10 | 10 | 0 | 0 | 0 | 0 | 0 |
| 署名と値の読み手の差（4.2.4） | 2 | 2 | 0 | 0 | 0 | 0 | 0 |

- 複数の `AudienceRestriction` は、仕様より厳しく 1 つに限っている（#693）

---

## 5. 定数時間の比べ方と乱数

原典と書き方は、対になる一覧の 2 節（`OTR-THR-CT-…`・`OTR-THR-RND-…`）と同じ。ここでは Framework.Authentication の箇所を挙げる。
MAC・署名・パスワードのハッシュの比べ方と、鍵・CEK・IV の乱数は、`Public.Security` の部品が受け持つ（対になる一覧の 2 節）。

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-CT-7 | AS・RS・クライアント | 照合にかかる時間の差から、照合する値を当てる | 秘密の値は定数時間で比べる（QUALITY.md 4 節） | `OAuth2AndOIDCSpec.VerifyPkce`（`code_challenge`）・`IdToken.Verify`（`at_hash`・`c_hash`）・`DPoPProof.VerifyForResource`（`ath`・`jkt`）・各 `Verify`（`iss`・`aud`）。どれも `string.Equals`（序数）か `==` で比べる | — | 測らない（設計。比べる片方が、相手も知っている値（`code_challenge`・トークンとそのハッシュ・鍵の指紋・発行者の識別子）で、時間の差から得る秘密が無い。PKCE の `code_verifier` は、ハッシュ（S256）にしてから比べる。秘密（`client_secret` など）を比べるのは使う側） | `OTR-THR-CT-1` |
| OTR-THR-RND-5 | クライアント・AS | JWT の `jti`（DPoP の証明を含む）が重なり、再送の検知をすり抜ける・別の証明と取り違える | 重なる確率を無視できる値で作る（RFC 7519 4.1.7。RFC 9449 4.2 は 96 ビット以上の擬似乱数か UUID v4） | `CmnJwtToken.CreateJtiClaim`（`Guid.NewGuid`。UUID v4 で、乱数は 122 ビット） | `DPoPAndGrantsRequirementTests.DPoP_JtiIsUnique` | 測る | `OTR-REQ-RFC9449-4.2-3` |
| OTR-THR-RND-6 | SP・IdP | SAML のメッセージの ID が重なる・予測される | 乱数で作るなら、偶然一致する確率を 2^-128 以下にする（MUST。SAML Core 1.3.4。2^-160 以下が SHOULD） | `SAML2Bindings.CreateRequest`・`CreateResponse`・`CreateAssertion`（`SAML2Bindings.NewId`：暗号論的な乱数 160 ビット） | `SAML2BindingsTests.CreateMessages_Id_Random160Bits` | 測る（#799。2026/12/16 までは乱数 122 ビット） | `OTR-REQ-SAML-CORE-1.3.4-2` |
| OTR-THR-RND-7 | クライアント | `state`・`nonce`・`code_verifier` が予測され、CSRF・挿し込みの対策をすり抜ける（RFC 6749 10.10・10.12、RFC 7636 7.1） | 暗号論的な乱数で、推測できない値を作る | — | — | 測らない（使う側。部品はこれらを作らない：`OTR-REQ-RFC7636-4.1-1`。作るなら `GetPassword.Base64UrlSecret`（対になる一覧の `OTR-THR-RND-1`）が使える） | `OTR-REQ-RFC7636-4.1-1`・`OTR-THR-RND-1`・`OTR-THR-RFC9700-4.7-1` |

### 5.1 集計（2026-12-16）

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| 定数時間の比べ方と乱数 | 4 | 2 | 0 | 0 | 0 | 0 | 2 |

- 不適合は無い（#799（SAML の ID の乱数の長さ）は 2026/12/16 に直した）

---

## 6. RFC 6819（OAuth 2.0 Threat Model and Security Considerations）§4

原典：RFC 6819 OAuth 2.0 Threat Model and Security Considerations（2013-01。Informational）<https://www.rfc-editor.org/rfc/rfc6819>。
#874 で足した（元の行は `ANALYSIS.practice.md` の `PRC-RFC6819`）。
**§4 の脅威ごとに 1 行を書き、§5 の対策の節を、期待する対策の列に番号で書く。** RFC 9700（1 節）が更新した攻撃は、1 節の行を関連に書く。
ID は `OTR-THR-RFC6819-<節>-1`（脅威の節は 1 つの脅威を持つ）。役は、原典が脅威の主な的とする相手から書いた（原典は役を書かない）。4.4.4（client credentials）は見出しだけで脅威を持たないので、行にしない。
汎用認証サイト（MPAS）の脅威の一覧に、RFC 6819 の節は無い。

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-RFC6819-4.1.1-1 | クライアント | クライアントの秘密（`client_secret`）を、配布物・サーバから盗む（4.1.1） | 公開クライアントに秘密を出さない・配備ごとの秘密・秘密の取り消し・保管の保護（5.2.3.1・5.2.3.4・5.2.3.6・5.3.1〜5.3.3） | — | — | 測らない（**使う側**。秘密の置き場所は設定・配備で決まる。部品は受けた値を送るだけ） | — |
| OTR-THR-RFC6819-4.1.2-1 | クライアント | クライアントに置いたリフレッシュ トークンを盗む（端末の盗難・複製を含む）（4.1.2） | 更新で `client_id` を確かめる・入れ替え・取り消し・保管の保護（5.2.2.2〜5.2.2.5・5.3.2〜5.3.4） | `UpdateAccessTokenByRefreshTokenAsync` | `OAuth2AndOIDCClientRequestsTests.ConfidentialClient_RefreshAndRevoke_Authenticated` | 一部（秘密を持つクライアントは更新で認証する：`OTR-THR-RFC9700-4.14-1`。保管・入れ替え・取り消しは使う側と認可サーバ） | `OTR-THR-RFC9700-4.14-1` |
| OTR-THR-RFC6819-4.1.3-1 | クライアント | クライアントに置いたアクセス トークンを盗む（4.1.3） | 一時的なメモリに置く・範囲を絞る・期限を短くする（5.1.6・5.1.5.1・5.1.5.3） | — | — | 測らない（**使う側**の保管。範囲と期限は認可サーバ） | — |
| OTR-THR-RFC6819-4.1.4-1 | 利用者 | 侵された・埋め込みのブラウザで、利用者の資格情報を釣る（4.1.4） | クライアントがパスワードを見ない流れ・外部のブラウザでログインする（原典に 5 節の参照は無い） | — | — | 測らない（**使う側**。部品は画面もブラウザも持たない） | `OTR-REQ-OAUTH21-9-2`（ROPC） |
| OTR-THR-RFC6819-4.1.5-1 | クライアント | クライアントのオープン リダイレクタ（4.1.5） | リダイレクト URI を完全な形で登録させる（5.2.3.5） | — | — | 測らない（**使う側**の画面） | `OTR-THR-RFC9700-4.11-1` |
| OTR-THR-RFC6819-4.2.1-1 | 利用者 | 偽の認可サーバで、パスワードを釣る（4.2.1） | TLS でサーバを確かめる（5.1.2） | 各要求・取得の口（`HttpClient`） | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback` | 一部（部品から送る・取る口は `https` だけ（#806・#811）。サーバの証明書の確かめは .NET の既定：`OTR-THR-OIDC-16.17-1`。利用者が画面で気付けるかは使う側） | `OTR-THR-OIDC-16.17-1` |
| OTR-THR-RFC6819-4.2.2-1 | 利用者 | 利用者が、意図せず広い範囲を認める（4.2.2） | 範囲を分かりやすく示す・クライアントごとに絞る（5.2.4.2・5.1.5.1） | — | — | 測らない（**使う側**と認可サーバの同意の画面） | — |
| OTR-THR-RFC6819-4.2.3-1 | 利用者 | 悪いクライアントが、既にある認可を騙し取る（4.2.3） | 登録したリダイレクト URI で確かめないクライアントに、黙って再び認可しない（5.2.3.5・5.1.5.1） | — | — | 測らない（認可サーバの役。MPAS の役） | — |
| OTR-THR-RFC6819-4.2.4-1 | AS | 認可サーバのオープン リダイレクタ（4.2.4） | リダイレクト URI を完全な形で登録させ、確かめられなければ送らない（5.2.3.5） | — | — | 測らない（認可サーバの役。MPAS の役） | `OTR-THR-RFC9700-4.1-1`・`-4.11-1` |
| OTR-THR-RFC6819-4.3.1-1 | クライアント | アクセス トークンを、送る途中で盗み聞く（4.3.1） | TLS（5.1.1）。守れないなら範囲と期限を絞る（5.1.5.1・5.1.5.3） | 各要求の口 | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback` | 測る（部品はトークンを `https` でだけ送る（ループバックの `http` は通す）：`OTR-REQ-RFC6750-5.3-1`） | `OTR-REQ-RFC6750-5.3-1` |
| OTR-THR-RFC6819-4.3.2-1 | AS | 認可サーバのデータベースから、アクセス トークンを盗む（4.3.2） | システムの守り・SQL インジェクションの対策・ハッシュで持つ（5.1.4.1.1〜5.1.4.1.3） | — | — | 測らない（認可サーバの役。MPAS の役） | — |
| OTR-THR-RFC6819-4.3.3-1 | クライアント | クライアントの資格情報を、送る途中で漏らす（4.3.3） | TLS（5.1.1）。平文の資格情報を送らない方式（HMAC など） | `SetClientAuthentication`・各トークン要求 | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback` | 測る（資格情報を送る口は `https` だけ：#806。平文の秘密を送らない方式として、`private_key_jwt`・`tls_client_auth` を持つ） | `OTR-REQ-RFC6750-5.3-1` |
| OTR-THR-RFC6819-4.3.4-1 | AS | 認可サーバのデータベースから、クライアントの秘密を盗む（4.3.4） | 資格情報の保管の慣行（5.1.4.1） | — | — | 測らない（認可サーバの役。MPAS の役） | — |
| OTR-THR-RFC6819-4.3.5-1 | AS | クライアントの秘密を、オンラインで推測する（4.3.5） | エントロピーの高い秘密・アカウントの凍結・強いクライアント認証（5.1.4.2.2・5.1.4.2.3・5.2.3.7） | — | — | 測らない（認可サーバの役。MPAS の役） | — |
| OTR-THR-RFC6819-4.4.1.1-1 | クライアント | 認可コードを、盗み聞く・漏らす（4.4.1.1） | TLS・`client_id` への縛り・短い期限・1 回限り・二度目の引き換えで派生したトークンを取り消す（5.1.1・5.2.4.4・5.1.5.3・5.1.5.4・5.2.1.1） | 各トークン要求 | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback` | 一部（部品はコードを `https` でだけ送る。縛り・期限・1 回限りは認可サーバ：`OTR-THR-RFC9700-4.2-2`。PKCE の版を使うかは使う側） | `OTR-THR-RFC9700-4.2-2` |
| OTR-THR-RFC6819-4.4.1.2-1 | AS | 認可サーバのデータベースから、認可コードを盗む（4.4.1.2） | 保管の慣行・ハッシュで持つ（5.1.4.1） | — | — | 測らない（認可サーバの役。MPAS の役） | — |
| OTR-THR-RFC6819-4.4.1.3-1 | AS | 認可コードを、オンラインで推測する（4.4.1.3） | エントロピーの高いコード・クライアントの認証・`redirect_uri` への縛り・短い期限（5.1.4.2.2・5.2.3.4・5.2.4.5・5.1.5.3） | — | — | 測らない（認可サーバの役。MPAS の役） | — |
| OTR-THR-RFC6819-4.4.1.4-1 | AS | 悪いクライアントが、認可を得る（4.4.1.4） | クライアントの認証・リダイレクト URI の確かめ・利用者による確かめ（5.2.3.4・5.2.3.5・5.2.4.1・5.2.4.3） | — | — | 測らない（認可サーバの役。MPAS の役） | — |
| OTR-THR-RFC6819-4.4.1.5-1 | クライアント | 認可コードを釣る（偽のリダイレクト先）（4.4.1.5） | `https` のリダイレクト URI でサーバを確かめる・秘密を持つクライアントにする（5.1.2・5.2.4.4） | 各トークン要求 | `OAuth2AndOIDCClientRequestsTests.Code_Pkce_ClientSecretBasic` | 一部（秘密を持つクライアントは、PKCE を併用しても引き換えで認証する：`OTR-REQ-RFC6749-3.2.1-1`。リダイレクト URI を `https` にするのは使う側） | `OTR-REQ-RFC6749-3.2.1-1` |
| OTR-THR-RFC6819-4.4.1.6-1 | クライアント | 利用者のセッションを乗っ取る（リダイレクト先の応答を盗み聞く）（4.4.1.6） | `https` のリダイレクト URI でサーバを確かめる（5.1.2） | — | — | 測らない（**使う側**。リダイレクト URI を受けるのは画面） | — |
| OTR-THR-RFC6819-4.4.1.7-1 | 利用者 | 偽のクライアントに、認可コードが漏れる（4.4.1.7） | 引き換えで `redirect_uri` を確かめる・登録したリダイレクト URI・配備ごとの秘密（5.2.4.5・5.2.3.5・5.2.3.4） | — | — | 測らない（認可サーバの役。PKCE の確かめは `OTR-THR-RFC9700-4.5-2`） | `OTR-THR-RFC9700-4.5-2` |
| OTR-THR-RFC6819-4.4.1.8-1 | 利用者 | リダイレクト URI への CSRF（4.4.1.8） | `state` を利用者のエージェントのセッションに結び付ける（5.3.5） | — | — | 測らない（**使う側**。`state` を作って照合するのは画面） | `OTR-THR-RFC9700-4.7-1` |
| OTR-THR-RFC6819-4.4.1.9-1 | 利用者 | 認可の画面のクリックジャッキング（4.4.1.9） | `X-Frame-Options`（5.2.2.6） | — | — | 測らない（**使う側**の画面） | `OTR-THR-RFC9700-4.16-1` |
| OTR-THR-RFC6819-4.4.1.10-1 | AS | 利用者になりすまして、認可を与える（4.4.1.10） | 操作を求める・利用者に知らせる（原典に 5 節の参照は無い） | — | — | 測らない（認可サーバの役。MPAS の役） | — |
| OTR-THR-RFC6819-4.4.1.11-1 | AS | 資源を使い尽くす DoS（4.4.1.11） | 利用者ごとの発行数を限る・コードのエントロピー（原典に 5 節の参照は無い） | — | — | 測らない（認可サーバの役。MPAS の役） | — |
| OTR-THR-RFC6819-4.4.1.12-1 | AS | 作った認可コードを大量に送る DoS（4.4.1.12） | クライアントが CSRF の防ぎと `state` を確かめてから送る・無効なコードの多い利用者を止める・認可サーバが誤りを返し、無効な要求の多いクライアントを絞る（原典に 5 節の参照は無い） | — | — | 測らない（認可サーバの役と、**使う側**の `state` の照合） | — |
| OTR-THR-RFC6819-4.4.1.13-1 | クライアント | コードの差し替え（OAuth をログインに使う）（4.4.1.13） | 引き換えのたびに `client_id` を送り、そのクライアントのコードかを確かめる。ログインには OpenID・SAML を使う（原典に 5 節の参照は無い） | 各トークン要求・`IdToken.Verify` | `OAuth2AndOIDCClientRequestsTests.Code_Pkce`・`JwtTokenTests.IdToken_Verify` | 一部（部品は引き換えで `client_id` を送るか認証する。ID トークンの `aud` を確かめる：`OTR-REQ-OIDC-CORE-3.1.3.7-3`。確かめるのは認可サーバ） | `OTR-THR-OIDC-16.11-1` |
| OTR-THR-RFC6819-4.4.2.1-1 | クライアント | Implicit：アクセス トークンが、送る途中・エンドポイントで漏れる（4.4.2.1） | 認可サーバからクライアントへの応答を TLS で守る（5.1.1） | — | — | 測らない（部品は Implicit を持たない：`OTR-REQ-OAUTH21-9-1`） | `OTR-REQ-OAUTH21-9-1` |
| OTR-THR-RFC6819-4.4.2.2-1 | 利用者 | Implicit：アクセス トークンが、ブラウザの履歴に残る（4.4.2.2） | 短い期限・狭い範囲・キャッシュさせない（5.1.5.3・5.1.5.1） | — | — | 測らない（4.4.2.1 と同じ） | `OTR-REQ-OAUTH21-9-1` |
| OTR-THR-RFC6819-4.4.2.3-1 | 利用者 | Implicit：悪いクライアントが、認可を得る（4.4.2.3） | 4.4.1.4 と同じ（クライアントの認証を除く） | — | — | 測らない（4.4.2.1 と同じ。認可サーバの役） | — |
| OTR-THR-RFC6819-4.4.2.4-1 | クライアント | Implicit：スクリプトを書き換える（4.4.2.4） | スクリプトのサーバを確かめる・送る途中で守る（5.1.2・5.1.1） | — | — | 測らない（4.4.2.1 と同じ。部品はブラウザのスクリプトを持たない） | — |
| OTR-THR-RFC6819-4.4.2.5-1 | 利用者 | Implicit：リダイレクト URI への CSRF（4.4.2.5） | 推測できない `state` を要求に結び付ける・利用者に、信頼できない URL を踏まないよう教える（原典に 5 節の参照は無い） | — | — | 測らない（4.4.2.1 と同じ。**使う側**） | `OTR-THR-RFC9700-4.7-1` |
| OTR-THR-RFC6819-4.4.2.6-1 | クライアント | Implicit：トークンの差し替え（OAuth をログインに使う）（4.4.2.6） | ログインには OpenID・SAML を使う（宛先の限定） | `IdToken.Verify` | `JwtTokenTests.IdToken_Verify` | 測らない（4.4.2.1 と同じ。ログインに使う ID トークンの `aud` は、部品が確かめる：`OTR-REQ-OIDC-CORE-3.1.3.7-3`） | `OTR-THR-OIDC-16.11-1` |
| OTR-THR-RFC6819-4.4.3.1-1 | 利用者 | ROPC：クライアントで、パスワードが漏れる（ログなど）（4.4.3.1） | パスワードに頼らない流れを使う・ログで隠す（原典に 5 節の参照は無い） | `ResourceOwnerPasswordCredentialsGrantAsync` | — | 測らない（**使う側**が ROPC を選ぶ。4.0 で外す：#892） | `OTR-REQ-OAUTH21-9-2` |
| OTR-THR-RFC6819-4.4.3.2-1 | 利用者 | ROPC：利用者の認可なしに、クライアントが範囲を得る（4.4.3.2） | ほかの流れ・範囲を絞る・利用者に知らせる（5.1.5.1・5.1.3） | — | — | 測らない（認可サーバの役。MPAS の役） | `OTR-REQ-OAUTH21-9-2` |
| OTR-THR-RFC6819-4.4.3.3-1 | 利用者 | ROPC：自動の認可で、リフレッシュ トークンを得る（4.4.3.3） | この流れではリフレッシュ トークンを出さない・利用者に知らせる（5.2.2.1・5.1.3） | — | — | 測らない（認可サーバの役。MPAS の役） | `OTR-REQ-OAUTH21-9-2` |
| OTR-THR-RFC6819-4.4.3.4-1 | 利用者 | ROPC：利用者のパスワードを、送る途中で盗む（4.4.3.4） | TLS（5.1.1） | `ResourceOwnerPasswordCredentialsGrantAsync` | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback` | 測る（ROPC の口も `https` でだけ送る：#806） | `OTR-REQ-OAUTH21-9-2` |
| OTR-THR-RFC6819-4.4.3.5-1 | AS | ROPC：認可サーバのデータベースから、パスワードを盗む（4.4.3.5） | 資格情報の保管の慣行（5.1.4.1） | — | — | 測らない（認可サーバの役。MPAS の役） | — |
| OTR-THR-RFC6819-4.4.3.6-1 | AS | ROPC：パスワードを、オンラインで推測する（4.4.3.6） | パスワードの方針・凍結・遅延・CAPTCHA・クライアント認証を重ねる（5.1.4.2.1・5.1.4.2.3〜5.1.4.2.5・5.2.3） | — | — | 測らない（認可サーバの役。MPAS の役） | — |
| OTR-THR-RFC6819-4.5.1-1 | クライアント | リフレッシュ トークンを、認可サーバとの間で盗み聞く（4.5.1） | TLS（5.1.1）。守れないなら範囲と期限を絞る | `UpdateAccessTokenByRefreshTokenAsync` | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback` | 測る（更新の要求も `https` でだけ送る：#806） | `OTR-REQ-RFC6750-5.3-1` |
| OTR-THR-RFC6819-4.5.2-1 | AS | 認可サーバのデータベースから、リフレッシュ トークンを盗む（4.5.2） | 保管の慣行・`client_id` への縛り（5.1.4.1・5.1.5.8） | — | — | 測らない（認可サーバの役。MPAS の役） | — |
| OTR-THR-RFC6819-4.5.3-1 | AS | リフレッシュ トークンを、オンラインで推測する（4.5.3） | エントロピー・署名・`client_id` への縛り・クライアントの認証（5.1.4.2.2・5.1.5.9・5.1.5.8・5.2.3.4） | — | — | 測らない（認可サーバの役。MPAS の役） | — |
| OTR-THR-RFC6819-4.5.4-1 | クライアント | 偽の認可サーバに、リフレッシュ トークンを釣られる（4.5.4） | サーバを確かめる（5.1.2） | `UpdateAccessTokenByRefreshTokenAsync`（`HttpClient`） | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback` | 一部（4.2.1 と同じ。`https` だけに送り、証明書の確かめは .NET の既定。辿ったリダイレクトの先の応答を使わない：`OTR-REQ-RFC6750-5.3-2`） | `OTR-THR-OIDC-16.17-1` |
| OTR-THR-RFC6819-4.6.1-1 | クライアント・RS | アクセス トークンを、資源サーバへ送る途中で盗み聞く（4.6.1） | TLS・短い期限・クライアントに縛り、持つことを示させる（5.1.1・5.1.5.3・5.4.2） | 各要求の口・`DPoPProof` | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback`・`DPoPProofTests.VerifyForResource` | 一部（`https` だけに送ることと、DPoP で縛ったトークンの確かめ（`OTR-REQ-RFC9449-7.1-3`）は測る。短い期限と、縛るかは使う側と認可サーバ） | `OTR-THR-RFC9700-4.9-1` |
| OTR-THR-RFC6819-4.6.2-1 | RS | 資源サーバへの、認められた要求を再び送る（4.6.2） | TLS・nonce と時刻を持つ署名した要求（5.1.1・5.4.3） | `DPoPProof.Verify`・`VerifyForResource` | `DPoPProofTests.Verify_Rejects` | 一部（DPoP の証明の `iat` の窓は測る：`OTR-THR-RFC9449-11.1-1`。`jti` の台帳と、要求そのものの署名は使う側） | `OTR-THR-RFC9449-11.1-1`・`-11.1-2` |
| OTR-THR-RFC6819-4.6.3-1 | AS・RS | アクセス トークンを推測する（4.6.3） | エントロピー・自己完結のトークンに署名する・短い期限（5.1.4.2.2・5.1.5.9・5.1.5.2・5.1.5.3） | `AccessToken.Verify` | `JwtTokenTests.AccessToken_Verify` | 測る（資源サーバの側で、署名と `exp` を確かめる：`OTR-THR-OIDC-16.3-1`。値を作るのは認可サーバ） | `OTR-THR-OIDC-16.3-1` |
| OTR-THR-RFC6819-4.6.4-1 | クライアント | 偽の資源サーバに、アクセス トークンを釣られる（4.6.4） | 知らない資源サーバに送らない・宛先を限る・資源サーバを確かめる・クライアントに縛る（5.1.2・5.4.2・5.1.5.1・5.1.5.5） | `DPoPProof.Create`・`SendWithDPoPAsync` | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback`・`DPoPProofTests.CreateAndVerify` | 一部（`OTR-THR-RFC9700-4.9-1` と同じ。どの資源サーバに送るかは使う側） | `OTR-THR-RFC9700-4.9-1` |
| OTR-THR-RFC6819-4.6.5-1 | RS・クライアント | 正しい資源サーバ・クライアントが、トークンを悪用する（別の資源に使う）（4.6.5） | トークンを特定の資源サーバに限る（5.1.5.5） | `AccessToken.Verify`（期待する `aud`） | `AccessTokenVerifyResultTests.Reason_InvalidAudience` | 一部（`OTR-THR-RFC9700-4.10-2` と同じ） | `OTR-THR-RFC9700-4.10-2` |
| OTR-THR-RFC6819-4.6.6-1 | クライアント・RS | HTTP のプロキシに、秘密のデータが残る（4.6.6） | `Authorization` ヘッダを使う・キャッシュさせない（5.4.1・5.1.5.1・5.1.5.3） | `GetUserInfoAsync`・`SendWithDPoPAsync` | `OAuth2AndOIDCClientRequestsTests.GetUserInfo` | 一部（トークンを `Authorization` ヘッダにだけ載せることは測る：`OTR-THR-RFC9700-4.3-1`。応答をキャッシュさせない指定と、範囲・期限を絞るのは使う側と認可サーバ） | `OTR-THR-RFC9700-4.3-1` |
| OTR-THR-RFC6819-4.6.7-1 | クライアント・RS | ログ・`Referer` から、トークンが漏れる（4.6.7） | URI でなく `Authorization` ヘッダか本文で送る・ログを守る（5.4.1・5.1.4.1.1・5.4.2） | `GetUserInfoAsync`・各要求の口 | `OAuth2AndOIDCClientRequestsTests.GetUserInfo` | 一部（トークンを URI に入れないことは測る：`OTR-THR-RFC9700-4.3-1`。ログの設定と守りは使う側） | `OTR-THR-RFC9700-4.3-1` |

### 6.1 集計（2027-01-02）

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| RFC 6819 §4 | 50 | 5 | 12 | 0 | 0 | 0 | 33 |

- 不適合は無い。**測らないの多くは、認可サーバの役（保管・推測への備え・同意の画面）と、使う側（秘密の保管・画面・`state`）である**。部品が受け持つのは、資格情報とトークンを `https` でだけ、ヘッダで送ること、秘密を持つクライアントの認証、資源サーバの側の署名・`aud`・DPoP の確かめである
- Implicit の 6 行（4.4.2）は、部品が Implicit を持たないので測らない。ROPC の 6 行（4.4.3）のうち、送る途中のパスワードは `https` で測り、ほかは使う側と認可サーバ（ROPC の口は 4.0 で外す：#892）

---

## 7. FAPI 2.0 Attacker Model

原典：OpenID Foundation の FAPI 2.0 Attacker Model（Final。2025-02-22）<https://openid.net/specs/fapi-attacker-model-2_0-final.html>。
#874 で足した（元の行は `ANALYSIS.practice.md` の `PRC-FAPI2-AM`）。
**原典は具体の脅威を挙げず、守る目標（§5）と攻撃者（§7）を決める。** 汎用認証サイト（MPAS）の脅威の一覧の 4 節と同じく、目標ごと・攻撃者ごとに 1 行とし、ID も揃えた（`OTR-THR-FAPI2AM-<節>-1`。MPAS の行は `THR-FAPI2AM-…`）。
MPAS の行は OP（認可サーバ）の役で、本書の行は、部品が受け持つクライアント・資源サーバの役である。§8.3（nonce と秘密の鍵は推測できないという前提）も、部品が乱数を作るので行にした。
**原典が範囲の外とするもの**（§6・§8）：TLS が破られること、鍵の配布（JWKS）の失敗、利用者の端末とブラウザが侵されること、利用者の認証とセッションの管理、実装の誤り。行にしない。

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-FAPI2AM-5.2-1 | クライアント・RS | 攻撃者が、自分のもの以外の資源に入るアクセス トークンを得て使う（§5.2 の認可の目標） | 送信者に縛ったトークン・PAR・S256 の PKCE・強いクライアント認証（FAPI 2.0 Security Profile §5.3.3・§5.3.4） | `DPoPProof`・`SendWithDPoPAsync`・`PushAuthorizationRequestAsync`・`PKCE_S256_CodeChallengeMethod`・`SetClientAuthentication`・`AccessToken.Verify`・`DPoPProof.VerifyForResource` | `DPoPProofTests.SendWithDPoP_NonceRetry`・`VerifyForResource`・`OAuth2AndOIDCClientRequestsTests.PushAuthorizationRequest`・`Code_PrivateKeyJwtWithPkce`・`IdPSideTests.VerifyPkce` | 一部（対策の口は部品が持ち、要求の一覧の 8 節の行が測る。どれを使って組むかは使う側：`OTR-REQ-FAPI2-SP-5.3.3.1-1`・`-5.3.4-5` の「一部」と同じ） | `THR-FAPI2AM-5.2-1`・`OTR-THR-RFC9700-4.9-1` |
| OTR-THR-FAPI2AM-5.3-1 | クライアント | 攻撃者が、ほかの利用者としてクライアントにサインインする（§5.3 の認証の目標） | ID トークンの署名・`iss`・`aud`・`nonce` を確かめる（OIDC Core 1.0 3.1.3.7）。認可応答の `iss` を確かめる（RFC 9207） | `IdToken.Verify` | `JwtTokenTests.IdToken_Verify` | 一部（署名・`iss`・`aud`・`exp` は測る：`OTR-REQ-OIDC-CORE-3.1.3.7-2`・`-3`・`-6`・`-9`。`nonce` の照合と認可応答の `iss` は使う側：`-3.1.3.7-11`・`OTR-REQ-RFC9207-2.4-1`） | `THR-FAPI2AM-5.3-1`・`OTR-THR-OIDC-16.3-1` |
| OTR-THR-FAPI2AM-5.4-1 | クライアント | 攻撃者が、利用者を攻撃者の ID でサインインさせる・攻撃者の資源を使わせる（§5.4 のセッションの完全性。CSRF・セッションの入れ替え） | PKCE で認可コードをクライアントのセッションに縛る。`state`・`nonce` を取引ごとにする | `PKCE_S256_CodeChallengeMethod`・`GetAccessTokenByCodeWithPkceAsync` | `IdPSideTests.VerifyPkce`・`OAuth2AndOIDCClientRequestsTests.Code_Pkce` | 一部（`OTR-THR-RFC9700-4.5-1` と同じ。`code_challenge` の計算と `code_verifier` を送ることは測る。値を作ってセッションに結び付けるのは使う側） | `THR-FAPI2AM-5.4-1`・`OTR-THR-RFC9700-4.5-1`・`-4.7-1` |
| OTR-THR-FAPI2AM-7.2-1 | クライアント | A1 Web の攻撃者：ふつうの利用者として流れに加わり、利用者にリンクを踏ませ、利用者のブラウザから要求を送らせる（§7.2） | CSRF の防ぎ・オープン リダイレクタを置かない・クリックジャッキングの防ぎ | — | — | 測らない（**使う側**の画面：`OTR-THR-RFC9700-4.7-1`・`-4.11-1`・`-4.16-1`） | `THR-FAPI2AM-7.2-1` |
| OTR-THR-FAPI2AM-7.3-1 | クライアント | A1a 認可サーバとして加わる攻撃者：正しい AS の応答を使い回し、利用者を正しい AS へ送る（ミックスアップ。§7.3） | 認可応答の `iss` を照らす（RFC 9207）。メタデータの `issuer` を照らす | `RemoteJwkSetStore`・`GetRegistrationEndpointByIssuerAsync` | `RemoteJwkSetStoreTests.GetJwkByDiscoveryAsync_ChecksIssuer` | 一部（メタデータの `issuer` の照合は測る：`OTR-REQ-OIDCDISC-4.3-1`。認可応答の `iss` は使う側：`OTR-THR-RFC9700-4.4-1`） | `THR-FAPI2AM-7.3-1`・`OTR-THR-RFC9700-4.4-1` |
| OTR-THR-FAPI2AM-7.4-1 | クライアント・RS | A2 ネットワークの攻撃者：通信を読み、止め、書き換える（§7.4） | TLS で守る（原典の注） | 各要求・取得の口（`HttpClient`） | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback` | 一部（部品から送る・取る口は `https` だけ（#806・#811）。TLS とサーバの証明書の確かめは .NET と配備：`OTR-THR-OIDC-16.17-1`） | `THR-FAPI2AM-7.4-1`・`OTR-THR-OIDC-16.17-1` |
| OTR-THR-FAPI2AM-7.5-1 | クライアント | A3a 認可要求を読む攻撃者：フロント チャネルの認可要求（履歴・アプリの URL の登録・XSS）を読む（§7.5） | PAR で中身をバックチャネルに置く。`code_challenge` が漏れても、`code_verifier` が無ければ引き換えられない | `PushAuthorizationRequestAsync`・`PKCE_S256_CodeChallengeMethod` | `OAuth2AndOIDCClientRequestsTests.PushAuthorizationRequest`・`IdPSideTests.VerifyPkce` | 一部（PAR の要求と S256 は部品が持つ：`OTR-REQ-RFC9126-2.1-1`・`OTR-REQ-RFC7636-4.2-1`。PAR を使い、認可の口に `client_id` と `request_uri` だけを送るのは使う側：`OTR-REQ-FAPI2-SP-5.3.3.2-6`） | `THR-FAPI2AM-7.5-1`・`OTR-THR-OIDC-16.1-1` |
| OTR-THR-FAPI2AM-7.6-1 | クライアント | A4 トークン エンドポイントの攻撃者：クライアントに偽のトークン エンドポイントを使わせる（§7.6） | トークン エンドポイントの URL を、信頼できるメタデータから取る | — | — | 測らない（原典が、FAPI 2.0 では対象にならないと書く（説明のための攻撃者）。送り先の URL は使う側が渡す：`OTR-REQ-FAPI2-SP-5.3.3.1-9`） | `THR-FAPI2AM-7.6-1` |
| OTR-THR-FAPI2AM-7.7-1 | RS | A5 資源の要求を読む攻撃者：資源サーバが処理した後の要求（アクセス トークン）を読む（§7.7） | 送信者に縛ったトークンにし、読んだトークンだけでは使えなくする | `DPoPProof.VerifyForResource`・`AccessTokenVerifyResult.CnfX5tS256` | `DPoPProofTests.VerifyForResource` | 一部（DPoP で縛ったトークンの確かめは測る：`OTR-REQ-RFC9449-7.1-3`。MTLS は `cnf` を返すまで：`OTR-REQ-RFC8705-3-3`。縛るかは使う側） | `THR-FAPI2AM-7.7-1` |
| OTR-THR-FAPI2AM-8.3-1 | クライアント・AS・RS | 攻撃者が、nonce・秘密の鍵を推測する（§8.3 の前提：推測できないこと。弱い乱数は弱点になる） | 暗号論的な乱数で作る | `CmnJwtToken.CreateJtiClaim`・`SAML2Bindings.NewId` | `DPoPAndGrantsRequirementTests.DPoP_JtiIsUnique`・`SAML2BindingsTests.CreateMessages_Id_Random160Bits` | 一部（部品が作る `jti`・SAML の ID は測る：`OTR-THR-RND-5`・`-6`。`state`・`nonce`・`code_verifier` は使う側が作る：`OTR-THR-RND-7`） | `OTR-THR-RND-5`・`-6`・`-7` |

### 7.1 集計（2027-01-02）

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| FAPI 2.0 Attacker Model | 10 | 0 | 8 | 0 | 0 | 0 | 2 |

- 不適合は無い。**一部が多いのは、FAPI 2.0 が方式を選ぶ profile だから**である。対策の口（DPoP・PAR・S256 の PKCE・クライアント認証・ID トークンとメタデータの照合）は部品が持ち、要求の一覧の 8 節が測る。その口で FAPI 2.0 に合わせて組むのは使う側である
- 形式的な分析（原典の §9。Hosseyni・Küsters・Würtele 2022）の前提と結果は、8 節で扱う

---

## 8. 形式的な分析

#874 で足した（元の行は `ANALYSIS.practice.md` の `PRC-RES-OAUTH`・`PRC-RES-OIDC`・`PRC-RES-FAPI`）。原典は次の 5 つである。

| 略 | 原典 |
|---|---|
| OAuth 2.0 の分析 | Fett・Küsters・Schmitz「A Comprehensive Formal Security Analysis of OAuth 2.0」（ACM CCS 2016。全文の版 <https://arxiv.org/abs/1601.01229>） |
| OIDC の分析 | Fett・Küsters・Schmitz「The Web SSO Standard OpenID Connect: In-Depth Formal Security Analysis and Security Guidelines」（IEEE CSF 2017。<https://arxiv.org/abs/1704.08539>） |
| FAPI 1.0 の分析 | Fett・Hosseyni・Küsters「An Extensive Formal Security Analysis of the OpenID Financial-grade API」（IEEE S&P 2019。<https://arxiv.org/abs/1901.11520>） |
| FAPI 2.0 の分析（2022） | Hosseyni・Küsters・Würtele「Formal Security Analysis of the OpenID Financial-grade API 2.0」（技術報告 WP 1(b)。2022-10。OpenID Foundation の <https://openid.net/developers/security-analysis/>） |
| FAPI 2.0 の分析（2023） | 同じ著者の、FAPI 2.0 Message Signing・DCR・DCM・FAPI-CIBA の分析（2023-10。同じページ） |

**見つかった攻撃と、証明が頼る前提（守る側がすべきこと）を、RFC 9700（1 節）・OIDC Core 16（2 節）・FAPI 2.0 の攻撃者モデル（7 節）の行と突き合わせた。** 重なるものは 8.1 の表で指すだけにし、残りだけを 8.2 の行にした。
ID は `OTR-THR-FA-<分析>-<節>-1`。汎用認証サイト（MPAS）の脅威の一覧に、形式的な分析の節は無い。
**どの分析も、時刻を持たない**（期限は確かめない）ので、期限の行は 1〜3 節による。

### 8.1 重なる攻撃（ほかの節の行を指す）

| 分析 | 攻撃・前提 | 指す行 |
|---|---|---|
| OAuth 2.0 の分析 3.1・OIDC の分析 III-A5 | 307 のリダイレクトで、資格情報をクライアントへ送り直させる | `OTR-THR-RFC9700-4.12-1`・`OTR-THR-OIDC-16.22-1` |
| OAuth 2.0 の分析 3.2・OIDC の分析 III-A1 | IdP のミックスアップ（認可応答に `iss` を入れて照らす） | `OTR-THR-RFC9700-4.4-1`・`-4.4-2`・`OTR-THR-FAPI2AM-7.3-1` |
| OAuth 2.0 の分析 3.3・OIDC の分析 III-A3・III-A9 | `Referer`・第三者の資源から、`state`・`code` が漏れる | `OTR-THR-RFC9700-4.2-1` |
| OAuth 2.0 の分析 5.1.2・OIDC の分析 III-A2 | `state` をログインごとに作り、セッションに結び付ける（CSRF） | `OTR-THR-RFC9700-4.7-1` |
| OAuth 2.0 の分析 5.1.2 | オープン リダイレクタを置かない | `OTR-THR-RFC9700-4.11-1` |
| OAuth 2.0 の分析 5.1.2・OIDC の分析 III-A10 | すべての口を `https` にする・パスワードは `https` でだけ送る | `OTR-THR-OIDC-16.17-1`・`OTR-THR-RFC6819-4.3.1-1` |

- FAPI 2.0 の分析（2022）III-C は、クライアントが、バックチャネルで受けた ID トークンの署名を確かめない形で証明した（OIDC Core 3.1.3.7 が許す）。脅威ではないので行にしない（署名の確かめは `OTR-REQ-OIDC-CORE-3.1.3.7-6`）
- FAPI 2.0 の分析（2023）の、DCM の鍵の入れ替え（V-B）と Message Signing の鍵の配り方（V-C）は、分析の置いた仮定で、攻撃ではないので行にしない

### 8.2 攻撃・前提ごとの行

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-FA-OAUTH2016-3.4-1 | クライアント | 素朴な意図の追跡：選んだ IdP をリダイレクト URI で運ぶクライアントが、攻撃者の `code`・トークンを受ける（OAuth 2.0 の分析 3.4。OIDC の分析 III-A4 も同じ） | 選んだ IdP をセッションに置く（明示の意図の追跡） | — | — | 測らない（**使う側**。部品は認可要求を作らず、選んだ認可サーバを覚えるのは画面） | `OTR-THR-RFC9700-4.4-1` |
| OTR-THR-FA-OAUTH2016-5.1.2-1 | クライアント・RS | イントロスペクションの応答の `client_id` を確かめず、別のクライアントのトークンを受ける（OAuth 2.0 の分析 5.1.2 の証明の前提） | 返った `client_id` が自分であることを確かめる | `IntrospectTokenAsync` | — | 測らない（**使う側**。部品は応答の JSON を返すだけで、中身を確かめない） | — |
| OTR-THR-FA-OIDC2017-III-A7-1 | クライアント | ログインを始める口への CSRF。第三者がログインを始める口（OIDC Core 4）は、CSRF の守りを意図して外す口になる（OIDC の分析 III-A7。FAPI 2.0 の分析（2022）III-A の `/startLogin` も同じ） | 始める口を Origin などで守る。第三者がログインを始める口は置かないか、利用者に確かめる | — | — | 測らない（**使う側**。部品はログインを始める口を持たない） | `OTR-THR-FAPI2AM-7.2-1` |
| OTR-THR-FA-OIDC2017-III-A8-1 | AS・クライアント | SSRF：`request_uri` で認可サーバに、discovery でクライアントに、攻撃者の選んだ URL を取らせる（OIDC の分析 III-A8。認可サーバの側が、この分析で初めて示された） | サーバの側から取る要求を絞る・限る | `RemoteJwkSetStore`・`GetRegistrationEndpointByIssuerAsync`（取得の共通の場所 `GetStringAsync`） | `RemoteJwkSetStoreTests.GetJwkByDiscoveryAsync_ChecksIssuer` | 測らない（`request_uri` を取るのは認可サーバの役。部品は、使う側が渡した Issuer からだけ discovery の URL を作り（#812）、`https` でだけ取る（#811）。どの Issuer を信じるかは使う側） | `OTR-REQ-OIDCDISC-4.3-1` |
| OTR-THR-FA-OIDC2017-III-A6-1 | クライアント・AS | 注入（XSS・SQL インジェクション・パラメタの注入と汚染）（OIDC の分析 III-A6 の前提） | 入力を確かめ、エスケープする。OIDC の口を別のドメインに置く | — | — | 測らない（**使う側**の画面と配備） | — |
| OTR-THR-FA-OIDC2017-III-A11-1 | クライアント | セッションの乗っ取り・固定（Cookie に `Secure`・`HttpOnly` が無い、ログインの後に ID を替えない）（OIDC の分析 III-A11。FAPI 2.0 の分析（2022）III-A は `__Host-` の接頭辞と `Secure`） | `Secure`・`HttpOnly`・`__Host-` の Cookie、ログインの後に新しいセッション ID | — | — | 測らない（**使う側**。部品はセッションを持たない） | — |
| OTR-THR-FA-FAPI1-2019-IV-A-1 | クライアント | カッコウのトークン：攻撃者の認可サーバが、釣った正しいトークンをクライアントに返し、クライアントが正しい資源サーバで使う（FAPI 1.0 の分析 IV-A。FAPI 2.0 の分析（2022）III-A は、これを直した形で証明した） | アクセス トークンは、出した認可サーバが受け持つ資源にだけ使う。認可サーバごとに別の DPoP の鍵・mTLS の証明書（FAPI 2.0 Security Profile 6.3） | — | — | 測らない（**使う側**。どの資源サーバにトークンを送るかと、認可サーバごとに DPoP の鍵を分けるかは使う側。資源サーバの側の `iss` の確かめ（#855）は、正しい認可サーバのトークンなので効かない） | `OTR-THR-RFC9700-4.9-1` |
| OTR-THR-FA-FAPI1-2019-IV-B-1 | クライアント | アクセス トークンの注入と ID トークンの再送：Hybrid で、攻撃者のトークン エンドポイントが、釣ったアクセス トークンと正しい ID トークンを返す（FAPI 1.0 の分析 IV-B） | トークン エンドポイントから受ける ID トークンに、アクセス トークンのハッシュ（`at_hash`）を持たせて確かめる | `IdToken.Verify`（`HashClaimType requiredHashes`） | `JwtTokenTests.IdToken_Verify_RequiredHashes`・`IdToken_Verify_HashByAlg` | 一部（`OTR-THR-OIDC-16.11-1` と同じ。`at_hash` は `OTR-REQ-OIDC-CORE-3.2.2.10-1` の「一部」（#734）。FAPI 2.0 は Hybrid を使わない） | `OTR-THR-OIDC-16.11-1` |
| OTR-THR-FA-FAPI1-2019-IV-C-1 | AS | PKCE の選んだチャレンジ：登録していない悪いアプリが、公開クライアントの `client_id` で、自分の知るチャレンジを送る（FAPI 1.0 の分析 IV-C） | 公開クライアントの認可要求も署名した JWT にする | — | — | 測らない（認可サーバの役と、公開クライアントを使う側。FAPI 2.0 は秘密を持つクライアントだけ） | `OTR-THR-RFC9700-4.5-2` |
| OTR-THR-FA-FAPI1-2019-IV-D-1 | クライアント | 認可要求の漏れと CSRF：漏れた `state` とチャレンジで、攻撃者が自分の `code` を利用者のセッションに入れる（FAPI 1.0 の分析 IV-D。FAPI 2.0 の分析（2022）III-C も同じ） | 原典は、流れを大きく変えずに直す方法は無いとする。FAPI 2.0 は、セッションの完全性を、認可要求が漏れない流れに限った | — | — | 測らない（原典が、直せないとする） | `OTR-THR-FAPI2AM-5.4-1`・`-7.5-1` |
| OTR-THR-FA-FAPI2-2022-III-A-1 | RS | 資源サーバへの要求（DPoP の証明を含む）を読んで、再び送る（FAPI 2.0 の分析（2022）III-A。証明では、資源サーバが出す nonce を使った） | 資源サーバが nonce を出す・`jti` を 1 回だけ受ける | `SendWithDPoPAsync`（nonce に従う）・`DPoPProof.VerifyForResource` | `DPoPProofTests.SendWithDPoP_NonceRetry` | 一部（クライアントが `DPoP-Nonce` に従うことは測る：`OTR-REQ-RFC9449-4.2-6`。nonce を出すこと・`jti` の台帳は使う側：`OTR-THR-RFC9449-11.1-2`・`-11.3-1`） | `OTR-THR-FAPI2AM-7.7-1` |
| OTR-THR-FA-FAPI2-2022-III-B-1 | クライアント | ブラウザの入れ替え：認可応答を読む攻撃者（前の版の A3b）が、利用者の資源に入る（FAPI 2.0 の分析（2022）III-B・VI） | 原典と FAPI WG は、実装できる対策が無いとして、攻撃者 A3b を外した（FAPI 2.0 Security Profile 6.5） | — | — | 測らない（原典が、防げないとして範囲から外した） | `OTR-THR-FAPI2AM-7.5-1` |
| OTR-THR-FA-FAPI2-2023-V-A-1 | クライアント | 動的な登録で、認可サーバが、クライアントの送った鍵と違う鍵で登録する（FAPI 2.0 の分析（2023）V-A の前提。RFC 7591 は値を変えることを許す） | 登録の応答の鍵が、送った鍵と同じかを確かめる | `RegisterClientAsync` | — | 測らない（**使う側**。部品は応答の JSON を返すだけ） | — |
| OTR-THR-FA-FAPI2-2023-V-D-3-1 | クライアント | CIBA の端末をまたぐ同意の釣り：攻撃者が利用者の ID で流れを始め、利用者が同意する。悪いクライアントは、別の流れの `binding_message` を見せられる（FAPI 2.0 の分析（2023）V-D の 3） | `binding_message` を出して両方の端末に見せる。利用者と端末が近いことを確かめる（原典は効き目を分析していない） | `RequestObject.CreateCiba`（`binding_message` を受ける） | — | 測らない（**使う側**。`binding_message` を作って見せるのは使う側） | — |
| OTR-THR-FA-FAPI2-2023-V-D-2-1 | クライアント | CIBA で、利用者が攻撃者の ID で流れを始める（FAPI 2.0 の分析（2023）V-D の 2。セッションの完全性が成り立たない） | 原典は、プロトコルでは認可サーバもクライアントも見分けられないとする | — | — | 測らない（原典が、見分けられないとする） | — |

### 8.3 集計（2027-01-02）

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| 形式的な分析（8.2） | 15 | 0 | 2 | 0 | 0 | 0 | 13 |

- 不適合は無い。**分析が見つけた攻撃の多くは、RFC 9700・OIDC Core 16 に取り込まれた**（8.1）。残りは、画面・セッション・認可サーバの役と、原典が直せないとしたものである
- 部品が測るのは、`at_hash`（FAPI 1.0 の分析 IV-B）と、DPoP の nonce に従うこと（FAPI 2.0 の分析（2022）III-A）の一部だけである

---

## 9. NIST SP 800-63C-4（Federation and Assertions）

原典：NIST SP 800-63C-4 Digital Identity Guidelines: Federation and Assertions（最終版。HTML の版（2025-08-26 の版） <https://pages.nist.gov/800-63-4/sp800-63c.html>）。
#874 で足した（元の行は `ANALYSIS.practice.md` の `PRC-NIST63C`）。
**部品は RP（クライアント・SP）の役と、IdP を助ける関数を持つ。** §3 の指針の節（9.1）と、§6 の脅威の表（表 3。対策は表 4。9.2）に 1 行ずつを当てた。
ID は `OTR-THR-NIST63C-<節>-<番号>`。§6 は参考（informative）で、小節に番号が無いので、表 3 の行の順を番号にした。
**表 4 と §3.15 の相互参照は、前の版の節の番号（3.12.x など）のままである**（原典の誤り）。本書は、いまの見出しの番号で書いた。
汎用認証サイト（MPAS）の脅威の一覧に、NIST SP 800-63C の節は無い。FAL の段階（FAL1〜3）を選ぶのは使う側で、本書は段階ごとに分けない。
§3.16（Bound Authenticators）・§3.17（RP の側の holder-of-key と結び付けた認証器の処理）は、部品が持たないので節の行にせず、§6 の利用者による否認（`OTR-THR-NIST63C-6-4`）の行で扱う。

### 9.1 指針の節ごとの行

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-NIST63C-3.6-1 | RP・IdP | 識別子（ドメイン名・URI）にワイルドカードを使い、別の相手を同じ相手と取り違える（§3.6 の SHALL NOT） | 識別子は完全に一致させる | `IdToken.Verify`（`iss`・`aud`）・`AccessToken.Verify`・`SAML2Client.VerifyResponseWithReason`（Issuer・Audience・Destination） | `JwtTokenTests.IdToken_Verify`・`AccessTokenVerifyResultTests.Reason_InvalidAudience` | 一部（部品は、受けた `iss`・`aud`・Issuer・Audience を、渡された値と完全に一致で比べる：`OTR-REQ-OIDC-CORE-3.1.3.7-2`・`-3`。相手の識別子を取り決めて渡すのは使う側） | `OTR-THR-OIDC-16.15-1` |
| OTR-THR-NIST63C-3.6-2 | RP・IdP | 対称の鍵を、複数の相手で共有する（§3.6 の SHALL：相手の組ごとに別の鍵） | 対称の鍵は、相手の組ごとに別にする | — | — | 測らない（**使う側**。`client_secret` などの鍵を決めて渡すのは使う側） | `OTR-THR-OIDC-16.19-1` |
| OTR-THR-NIST63C-3.6.1-1 | RP | 鍵の入れ替え（取り直し）を、守られた経路で行わない・取り直しに失敗して検証できなくなる（§3.6.1） | 鍵の入れ替えを、認証した守られた経路で、取り決めた手順で行う | `RemoteJwkSetStore`（`https` でだけ取る。取り直しの下限・失敗したら前の鍵を使う）・`SAML2Metadata.GetAsync`（`validUntil`・`cacheDuration`） | `RemoteJwkSetStoreTests.FailedRefetch_KeepsPreviousJwkSet`・`HttpClientArgument_SamePair_RespectsMinRefetchInterval` | 一部（JWK Set とメタデータの取り直しは部品が持つ：`OTR-REQ-SAML-META-4.3.1-1`。取り直す相手の URL と信頼の根拠を決めるのは使う側） | `OTR-THR-RFC6819-4.2.1-1` |
| OTR-THR-NIST63C-3.6.2-1 | RP・IdP | 署名・復号の鍵を、守らずに置く（§3.6.2：FIPS 140 に従う保管・取り出せない保管） | 鍵を、FIPS 140 に従って守って置く | — | — | 測らない（**使う側**。部品は、渡された鍵・証明書のファイルを使うだけ） | — |
| OTR-THR-NIST63C-3.6.3-1 | RP | ソフトウェアの証明（attestation）を確かめずに受ける（§3.6.3） | 受けた証明を確かめる | — | — | 測らない（部品は attestation を持たない） | — |
| OTR-THR-NIST63C-3.11.1-1 | RP | アサーションの挿し込み：RP が求めていないアサーション・別の取引のアサーションを、フロント チャネルで受けさせる（§3.11.1。FAL2 以上で必須） | 要求と応答を結び付ける（`nonce`・`InResponseTo`）。バックチャネルで受ける | `SAML2Client.VerifyResponseWithReason`（`InResponseTo`）・`IdToken.Verify`（`nonce` を `out` で返す）・`GetAccessTokenByCodeAsync`（ID トークンをバックチャネルで受ける） | `SAML2ClientTests.InResponseTo_Conflicted`・`JwtTokenTests.IdToken_Verify` | 一部（SAML の `InResponseTo` は測る：`OTR-REQ-SAML-PROF-4.1.4.3-3`。OIDC の `nonce` の照合と、どの流れを使うかは使う側：`OTR-REQ-OIDC-CORE-3.1.3.7-11`） | `OTR-THR-OIDC-16.11-1`・`OTR-THR-XMLDSIG-BP-16` |
| OTR-THR-NIST63C-3.13.1-1 | IdP | アサーションの識別子が、RP が見分けられるほど一意でない（§3.13.1） | 推測できない一意の識別子を付ける | `SAML2Bindings.CreateAssertion`（`NewId`：暗号論的な乱数 160 ビット）・`CmnJwtToken.CreateJtiClaim` | `SAML2BindingsTests.CreateMessages_Id_Random160Bits`・`DPoPAndGrantsRequirementTests.DPoP_JtiIsUnique` | 測る（`OTR-THR-RND-5`・`-6`。ID トークンを作るのは認可サーバ） | `OTR-THR-RND-6` |
| OTR-THR-NIST63C-3.13.2-1 | RP | 署名を確かめずに、アサーションを受ける（§3.13.2：IdP は全体に署名し、RP は発行者の鍵で確かめる） | 発行者の鍵で、アサーションの全体の署名を確かめる | `IdToken.Verify`・`SAML2Client.VerifyResponseWithReason`・`SignedXml2.Verify` | `JwtTokenTests.IdToken_Verify`・`JwtThreatTests.NestedJwt_InnerSignatureTampered_Rejected` | 測る（`OTR-THR-OIDC-16.3-1`・`OTR-THR-SAMLSEC-6.4.3-1`・`OTR-THR-XMLATK-1`。どの鍵が発行者の鍵かは使う側） | `OTR-THR-OIDC-16.3-1` |
| OTR-THR-NIST63C-3.13.3-1 | RP | 信頼できない相手が見る経路で、アサーションを暗号化せずに渡す（§3.13.3） | RP の鍵でアサーションを暗号化する | `CmnJwtToken.Verify`（`jwe` を受ける版） | `JwtTokenTests.CmnJwtToken_Verify_NestedJwt` | 一部（暗号化した ID トークンの復号は測る：`OTR-REQ-OIDC-CORE-3.1.3.7-1`。SAML の `EncryptedAssertion` は持たない：`OTR-REQ-SAML-CONF-3.4-1`。暗号化を取り決めるのは使う側） | `OTR-THR-OIDC-16.5-1` |
| OTR-THR-NIST63C-3.13.4-1 | RP | 宛先を限らない・ほかの RP 宛てのアサーションを受ける（§3.13.4：RP は宛先に自分が在ることを確かめる） | 宛先（`aud`・Audience）に自分の識別子が在ることを確かめる。FAL2 以上は宛先を 1 つにする | `IdToken.Verify`（`aud`）・`SAML2Client.VerifyResponseWithReason`（`AudienceMismatch`） | `JwtTokenTests.IdToken_Verify`・`IdPSideTests.Response_MultipleAudiences` | 測る（ID トークンは `aud` のすべてが自分：`OTR-REQ-OIDC-CORE-3.1.3.7-3`（#804）。SAML は `OTR-REQ-SAML-CORE-2.5.1.4-1`） | `OTR-THR-SAMLSEC-7.1.1.3-1` |
| OTR-THR-NIST63C-3.14-1 | RP | bearer のアサーション（またはその参照）を手に入れた者が、利用者になりすます（§3.14。規定の文は無く、説明の節） | バックチャネルで受ける・宛先と期限を確かめる | `SAML2Client.VerifyResponseWithReason`（bearer の `SubjectConfirmation`・`Recipient`・`NotOnOrAfter`）・`GetAccessTokenByCodeAsync` | `SAML2ClientTests.NotBearer_Rejected`・`InResponseTo_Conflicted` | 一部（`OTR-THR-SAMLSEC-7.1.1.3-1` と同じ。bearer であることの照合は #798） | `OTR-THR-SAMLSEC-7.1.1.3-1` |
| OTR-THR-NIST63C-3.15-1 | RP | holder-of-key のアサーションで、示された認証器を利用者が持つことを確かめない（§3.15） | RP は、示された認証器を利用者が持つことを確かめる。認証器はフィッシングに強いもの | — | — | 測らない（部品は holder-of-key のアサーションを持たない。SAML は bearer だけを照合する：#798） | — |

### 9.2 §6 の脅威（表 3・表 4）

| ID | 役 | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|---|
| OTR-THR-NIST63C-6-1 | RP | アサーションの偽造・改ざん（§6 の表 3：Assertion Manufacture or Modification） | IdP が署名し、RP が確かめる。IdP を認証した守られた経路で受ける。推測できない識別子 | `IdToken.Verify`・`SAML2Client.VerifyResponseWithReason`・`SignedXml2.Verify` | `JwtTokenTests.IdToken_Verify`・`JwtThreatTests.NestedJwt_InnerSignatureTampered_Rejected` | 測る（9 節の `OTR-THR-NIST63C-3.13.2-1` と同じ） | `OTR-THR-OIDC-16.3-1` |
| OTR-THR-NIST63C-6-2 | RP | アサーションが第三者に見える（表 3：Assertion Disclosure） | RP を認証した守られた経路で渡す・RP 宛てに暗号化する | 各要求・取得の口（`https` だけ）・`CmnJwtToken.Verify`（`jwe`） | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`JwtTokenTests.CmnJwtToken_Verify_NestedJwt` | 一部（`OTR-THR-NIST63C-3.13.3-1` と同じ。フロント チャネルの経路は配備） | `OTR-THR-OIDC-16.5-1` |
| OTR-THR-NIST63C-6-3 | RP | IdP が、アサーションに署名したことを否認する（表 3：Assertion Repudiation by the IdP） | 否認できない鍵で署名し、RP が確かめる | `IdToken.Verify`・`ResponseObject.Verify`・`SignedXml2.Verify` | `JwtTokenTests.IdToken_Verify`・`ResponseObject_Verify` | 測る（`OTR-THR-OIDC-16.6-1` と同じ。受けたアサーションを残すのは使う側） | `OTR-THR-OIDC-16.6-1` |
| OTR-THR-NIST63C-6-4 | RP | 利用者が、取引に加わったことを否認する（表 3：Assertion Repudiation by the Subscriber） | holder-of-key のアサーション・結び付けた認証器 | — | — | 測らない（`OTR-THR-NIST63C-3.15-1` と同じ。部品は holder-of-key のアサーションも、結び付けた認証器（§3.16）も持たない） | — |
| OTR-THR-NIST63C-6-5 | RP | アサーションを、意図しない文脈（別の RP）で使う（表 3：Assertion Redirect） | 署名した中身に RP の識別子を入れ、RP が確かめる | `IdToken.Verify`（`aud`）・`SAML2Client.VerifyResponseWithReason`（Audience・`Recipient`・`Destination`） | `JwtTokenTests.IdToken_Verify`・`IdPSideTests.Response_MultipleAudiences` | 測る（`OTR-THR-NIST63C-3.13.4-1` と同じ。SAML の送り直しは `OTR-THR-SAMLSEC-6.4.2-1`） | `OTR-THR-SAMLSEC-6.4.2-1` |
| OTR-THR-NIST63C-6-6 | RP | 同じ RP で、アサーションを 2 回以上使う（表 3：Assertion Reuse） | 発行の時刻と短い有効期間を RP が確かめる。使ったアサーションを、期間の中で覚える | `CmnJwtToken.VerifyExpClaim`・`SAML2Client.VerifyResponseWithReason`（`NotYetValid`・`Expired`） | `JwtTokenTests.CmnJwtToken_VerifyExpNbfClaim` | 一部（期限は測る：`OTR-THR-OIDC-16.9-1`・`OTR-THR-SAMLSEC-6.4.1-2`。使ったものを覚えるのは使う側：`OTR-THR-SAMLSEC-6.4.4-1`・`OTR-THR-XMLDSIG-BP-17`） | `OTR-THR-OIDC-16.9-1` |
| OTR-THR-NIST63C-6-7 | RP | ほかの利用者宛てのアサーションに差し替える（表 3：Assertion Substitution） | RP が結び付けた `nonce`・要求の参照。要求と同じ認証した経路（バックチャネル）で受ける | `SAML2Client.VerifyResponseWithReason`（`InResponseTo`）・`IdToken.Verify`（`nonce`・`c_hash`） | `JwtTokenTests.IdToken_Verify_RequiredHashes` | 一部（`OTR-THR-NIST63C-3.11.1-1` と同じ） | `OTR-THR-OIDC-16.11-1` |
| OTR-THR-NIST63C-6-8 | RP | 取り消された・古い属性を、RP が使う（表 3：Revoked or Stale Attributes） | 有効期間の中の新しいアサーション。属性の束の有効性を、アサーションとは別に確かめる | — | — | 測らない（**使う側**。属性をいつまで使うかは使う側。アサーションの期限は 6-6 の行） | — |

### 9.3 集計（2027-01-02）

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| 指針の節（9.1） | 12 | 3 | 5 | 0 | 0 | 0 | 4 |
| §6 の脅威（9.2） | 8 | 3 | 3 | 0 | 0 | 0 | 2 |

- 不適合は無い。部品が測るのは、アサーションの署名・宛先・識別子の乱数・期限と、SAML の `InResponseTo` である
- 測らないのは、鍵の保管（§3.6.2）・attestation（§3.6.3）・holder-of-key（§3.15）と、属性の鮮度・使ったアサーションの台帳（使う側）である
