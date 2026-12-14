# ANALYSIS.threat.md — 脅威の一覧と、測るテスト（Framework.Authentication の OAuth 2.0・OIDC・SAML 2.0）

対象: `Touryo.Infrastructure.Framework.Authentication`（`Framework/Authentication/`） / 最終更新: 2026-12-14（#756 で作成。RFC 9700 の節）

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
| OTR-THR-RFC9700-4.10-2 | クライアント・RS | 宛先を限らないアクセス トークンを、別の資源で使う（§4.10.2） | 宛先を限る（SHOULD：§2.3）。リソース サーバは宛先の違うトークンを断る（MUST：§2.3）。クライアントは `scope`・`resource` で宛先を示してよい（MAY） | `AccessToken.Verify`（期待する `aud`） | — | 一部（リソース サーバの `aud` の確かめは `OTR-REQ-RFC9068-4-3` の「一部」と同じ。クライアントは `resource`（RFC 8707）を送らない（MAY）） | `OTR-REQ-RFC9068-4-3`・`THR-RFC9700-4.10-2` |
| OTR-THR-RFC9700-4.11-1 | クライアント・AS | クライアント・AS が、オープン リダイレクタになる（§4.11） | 任意の URI へ転送しない（MUST） | `OAuth2AndOIDCSpec.BuildRedirectUrl`（値を URL エンコードし、`state` などでパラメタを足させない） | `OAuth2AndOIDCSpecTests.BuildRedirectUrl` | 測らない（使う側。どこへ送るかは使う側が決める。部品は、渡した `redirect_uri` にパラメタを正しく付けることまで：`OTR-REQ-RFC6749-3.1.2-1`） | `OTR-REQ-RFC6749-3.1.2-1`・`THR-RFC9700-4.11-1`・`THR-RFC9700-4.11-2` |
| OTR-THR-RFC9700-4.12-1 | AS | 307 のリダイレクトで、サインインのフォームの資格情報がクライアントへ転送される（§4.12） | 307 を使わない（MUST NOT） | — | — | 測らない（使う側。部品はリダイレクトの応答を作らない） | `THR-RFC9700-4.12-1` |
| OTR-THR-RFC9700-4.13-1 | AS・RS | 逆プロキシの後ろで、ヘッダを偽って送り元やクライアント証明書を装う（§4.13） | 逆プロキシがヘッダを消毒する（MUST） | — | — | 測らない（配備で決まる） | `THR-RFC9700-4.13-1` |
| OTR-THR-RFC9700-4.14-1 | クライアント | 漏れたリフレッシュ トークンで、トークンを出させ続ける（§4.14） | 秘密を持つクライアントは、更新にクライアント認証を使う（RFC 6749 6。§4.14.2） | `UpdateAccessTokenByRefreshTokenAsync` | `OAuth2AndOIDCClientRequestsTests.ConfidentialClient_RefreshAndRevoke_Authenticated` | 測る（入れ替え・送信者への縛り・失効は AS の役で、使う側） | `THR-RFC9700-4.14-1` |
| OTR-THR-RFC9700-4.15-1 | AS | クライアントが利用者を装う（`client_credentials` のトークンの `sub`。§4.15） | クライアントに `client_id` などを左右させない（SHOULD NOT） | — | — | 測らない（使う側。部品はトークンを発行しない） | `THR-RFC9700-4.15-1` |
| OTR-THR-RFC9700-4.16-1 | AS | クリックジャッキング（§4.16） | 認可エンドポイントなどの画面を枠に入れさせない（MUST） | — | — | 測らない（使う側。画面は部品の外） | `THR-RFC9700-4.16-1` |
| OTR-THR-RFC9700-4.17-1 | クライアント・AS | postMessage の応答を、攻撃者のオリジンが受け取る（§4.17） | 受け手・送り手のオリジンを完全一致で比べる（MUST） | — | — | 測らない（対応しない機能。部品は `web_message` を持たない） | `THR-RFC9700-4.17-1` |

### 1.1 集計（2026-12-14）

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| RFC 9700 §4 | 21 | 4 | 6 | 0 | 0 | 0 | 11 |

- 一部の Issue は、#734（`at_hash`）。`aud` の「一部」は、要求の一覧の `OTR-REQ-RFC9068-4-3` のとおり
- **使う側の行が多い。** 部品は認可要求・認可応答・画面・トークンの発行を持たないため。それらは汎用認証サイトの脅威の一覧（`THR-RFC9700-…`）と、利用者のアプリが受け持つ
- **次は** OIDC Core §16・DPoP（RFC 9449 §11）・SAML 2.0（#753 を指す）・定数時間の比べ方と乱数（#735 を指す）
