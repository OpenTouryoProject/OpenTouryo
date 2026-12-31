# ANALYSIS.threat.md — 脅威の一覧と、測るテスト（Framework.Authentication の OAuth 2.0・OIDC・SAML 2.0）

対象: `Touryo.Infrastructure.Framework.Authentication`（`Framework/Authentication/`） / 最終更新: 2026-12-29（#756 で作成。#825 でリソース サーバの側のトークンの種類（#851 で設定から選ぶ形）。RFC 9700・OIDC Core 16・RFC 9449 11・SAML 2.0、定数時間の比べ方と乱数の節。#828 で XML 署名の鍵の長さ、#822 で POST の署名の方式、#863 で Redirect の展開の上限。#854 でクレームの組み立て（`ToClaims`））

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

### 4.3 集計（2026-12-16。2026-12-31 に、#863 で足した 9 を数えた（#852））

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| 原典の節（4.1） | 14 | 3 | 1 | 0 | 0 | 0 | 10 |
| 公開された攻撃の型（4.2） | 9 | 9 | 0 | 0 | 0 | 0 | 0 |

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
