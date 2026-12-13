# REFACTORING.md — コーディング・エージェント適用以後のリファクタリングの候補（CS/Frameworks）

対象: `root/programs/CS/Frameworks` の `*.cs` / 比較の基点: タグ `03-20`（`12ec08f6`、2025-12-17）
Issue: [#607](https://github.com/OpenTouryoProject/OpenTouryo/issues/607) / 最終更新: 2026-11-30

**本書は分析の結果であり、まだ何も直していない。** 後続の Issue で直すときの起点にする。

- **直し終えた項目は、本書から消す**（直した Issue の番号を、直したコミットの文書（`ANALYSIS.md` など）に残す）。
  本書は「残っている候補」の一覧であって、領域の事情の一次情報ではない（それは各 `ANALYSIS.md`）
- **セキュリティの観点（[`QUALITY.md`](../../../../QUALITY.md) 4 節）でのレビューの結果は、本書に書かない。**
  本書はコミットした時点で公開されるので、未修正の弱点は施主に別途報告している（[`AGENTS.md`](../../../../AGENTS.md)「セキュリティの指摘は、公開される前に確認を取る」）。
  本書に載るのは、**振る舞いを変えない整理**と、**弱点ではない不具合の候補**だけである
- 各項目の「振る舞い」の列は、直したときに**公開 API・送る値・結果が変わるか**を示す。
  変わるものは、[`QUALITY.md`](../../../../QUALITY.md) 2 節のとおり、観測のテストが落ちうる（変えてよいかは人が決める）

| 段 | 範囲 | 状態 |
|---|---|---|
| ph1 | `Framework/Authentication` | 本書の 2 節 |
| ph2 | `Public/Security`（`Jwt` を含む） | 本書の 3 節 |
| ph3 | Infrastructure の残り（`Public/Dto`・`Public/IO`・`Framework/Transmission` ほか）と Tools | 本書の 4 節 |
| ph4 | テストの根拠（`[Basis]` を増やす候補、`[Observation]` から SPEC.md にする候補） | 本書の 5 節 |
| ph5 | 汎用認証サイト（MPAS）の見直し（#634 の後で、部品にした方がよいもの） | 本書の 6 節 |
| まとめ | 後続の Issue の分け方（優先順） | 本書の 0 節 |

---

## 0. まとめ：後続の Issue の分け方（優先順）

2〜6 節の候補を、**直すときの単位**にまとめた。ID は各節の表を指す。
**「振る舞い」が変わるものは、観測のテストで今の振る舞いを押さえてから直す**（QUALITY.md 2 節）。

### 0.1 不具合の候補（それぞれ 1 つの Issue。セキュリティの弱点ではない）

| 順 | ID | 内容 | 名前空間（リスク） | Issue |
|---|---|---|---|---|
| 1 | A-4 | `GetAccessTokenByCodeAsync` の `ConfigureAwait(false)` の抜け（net48 の同期の呼び出し元でデッドロックしうる） | `Framework.Authentication`（高） | #727 |
| 2 | A-12 ＋ E-6 | `RemoteJwkSetStore.DiscoveryUrlOf` の OS による違い。OS・TFM によらず絶対 URI を読む `UriOperator` の版を足して、それに寄せる | `Framework.Authentication`（高）・`Public.Str` | #728 |
| 3 | B-2 | `JWS_ESnnn_Param` の OS の分岐の違い（macOS などで ES384・ES512 が署名できない） | `Public.Security`（高） | #729 |
| 4 | A-6 | `at_hash`・`c_hash`・`s_hash` のハッシュが、ID トークンの `alg` によらず SHA-256 | `Framework.Authentication`（高） | #730 |
| 5 | A-5 | 認証スキームの大文字小文字の扱いが、`GetCredentials` と `GetAccessToken` で違う | `Framework.Authentication`（高） | #731 |

### 0.2 部品の追加（MPAS から。それぞれ 1 つの Issue）

| 順 | ID | 内容 |
|---|---|---|
| 1 | E-3 | 日付に変えずに JWT のペイロードを読む `JwtReader` の版（Open棟梁 の中の読み方の不整合も直る） |
| 2 | E-1 ＋ E-2 | 外へ取りに行く URL の判定と `HttpClient`、`HttpClient` の上限。既定で効かせるかを決めてから |
| — | E-6 | 0.1 の 2 に含める |

### 0.3 振る舞いを変えない整理（それぞれ 1 つの Issue）

| 順 | ID | 内容 | 先に要るもの |
|---|---|---|---|
| 1 | B-1・B-3・B-5・B-6 | JWS の作成・検証の組み立てを基底の `JWS` に上げる（B-5・B-6 は振る舞いが変わるので、同じ Issue の別の段に。B-3 は #729 で済んだ） | `Public.Security` の JWS のテスト（既に在る） |
| 2 | A-2・A-3 | トークンを作る側（`JwtAssertion`・`RequestObject`）の重複 | — |
| 3 | A-1 の前半 | `OAuth2AndOIDCClient` の POST の定型を private に抜く（送る値は変えない） | — |
| 4 | C-1・C-2 | `DataToPoco`・`DataToDictionary`・`DTTables` の深い分岐 | `DTTablesTests` などで、型の判定の 3 か所が揃っていること |
| 5 | C-4・A-8・B-4・A-9 | 小物（ビルドされない `#if`、使われない `HashClaimType`、`ArgumentException` の引数の順、例外のメッセージの直書き） | A-9 は、`.resx` に揃えるかを先に決める |

### 0.4 テストの根拠と SPEC.md（5 節）

| 順 | 内容 | 先に要るもの |
|---|---|---|
| 1 | `Public.Security` の未分類のテストに `[Basis]` を付ける（5.2 の表から） | 原典で節を確かめる |
| 2 | `Infrastructure/Framework/SPEC.md`・`Infrastructure/Public/Security/SPEC.md` を作り、観測の (a)〜(c) を約束にする | (a) の弱い既定値を約束にするか、(b) の「移行中」の書き方を人が決める |

### 0.5 4.0 で検討するもの・見送るもの

- **4.0 で検討**：A-1 の後半（旧い版の送る値を揃える）、`CmnClientParams.Isser`、A-11（`OAuth2AndOIDCClient` の引数をまとめる型）、B-9、B-10（alg ごとの型を `JwsFactory` に寄せる）
- **当面は見送る**（量が大きく、先にテストか Golden が要る）：C-3（テンプレート）、C-5〜C-9、B-7・B-8、A-10、E-4
- **保留**：E-5（ログアウトの部品化そのものが保留）

---

## 1. 差分の俯瞰（03-20 → 2026-11-30）

`git diff --numstat 03-20 HEAD -- 'root/programs/CS/Frameworks/*.cs'` による（増と減の和。改名は 1 件）。

| 範囲 | ファイル | 増 / 減 |
|---|---|---|
| **全体** | 324 | +59,601 / −4,324 |
| Infrastructure | 136（新規 42・変更 93・改名 1） | +18,266 / −3,612 |
| Tests | 169 | +33,994 / −291 |
| Tools | 19 | +7,341 / −421 |

Infrastructure の内訳（変更量の多い順。上位）:

| 名前空間（フォルダ） | ファイル | 増減の和 | リスク（QUALITY.md 1 節） |
|---|---|---|---|
| `Framework/Authentication` | 37 | 14,277 | **高** |
| `Public/Security/Jwt` | 27 | 1,873 | **高** |
| `Public/Dto` | 12 | 1,438 | 中〜低 |
| `Public/IO` | 6 | 1,154 | 中〜低 |
| `Framework/Transmission`（`CallController.cs`） | 1 | 812 | 中 |
| `Public/Db` | 4 | 416 | 中〜高 |
| `Business/Presentation` | 4 | 412 | 中 |
| `Public/Util` | 6 | 256 | 中〜低（`RandomValueGenerator` は中〜高） |
| `Public/Security`（`Jwt` 以外） | 12 | 約 430 | **高** |

**差分の 7 割が `Framework/Authentication` である**（#634 の移行と、#640 以後の仕様への適合）。ph1 をここに当てる。

---

## 2. `Framework/Authentication`（ph1）

### 2.1 規模

41 ファイル・約 17,500 行。行数の多い順に上位を挙げる（`#region` の数、`[Obsolete]` の数）。

| ファイル | 行 | region | Obsolete |
|---|---|---|---|
| `RequestObject.cs` | 960 | 12 | 4 |
| `CmnJwtToken.cs` | 911 | 5 | 1 |
| `OAuth2AndOIDCConst.cs` | 865 | 60 | 0 |
| `RemoteJwkSetStore.cs` | 827 | 6 | 0 |
| `JwtAssertion.cs` | 655 | 10 | 3 |
| `SAML2Bindings.Encoding.cs` | 587 | 6 | 0 |
| `OAuth2AndOIDCClient.Grants.cs` | 573 | 5 | 0 |
| `SAML2Const.cs` | 555 | 31 | 0 |
| `DPoPProof.cs` | 548 | 5 | 0 |
| `SAML2Bindings.IdP.cs` | 533 | 11 | 0 |

`OAuth2AndOIDCClient` の公開メソッドは **8 ファイルに 81**。同じ名前のオーバーロードが多い
（`GetAccessTokenByCodeAsync`・`PushAuthorizationRequestAsync` が 8、`CibaAuthZRequestAsync` が 4（#788 で `request_uri` の版の 2 つを消した）、ほかの多くが 4）。
**#719 で「`HttpClient` を受ける版」を各形に足したので、形の数が倍になった。**

### 2.2 一覧（優先順）

| ID | 種類 | 内容 | 振る舞い | 優先 |
|---|---|---|---|---|
| A-1 | 重複 | `OAuth2AndOIDCClient` の、Basic / post だけを受ける旧い版が、要求を自前で組み立てている（2.3） | **変わる**（送る値・例外） | 高 |
| A-2 | 重複 | `JwtAssertion.CreateByRsa`・`CreateByECDsa`（2 つ）のクレームの組み立てが 3 重（2.4） | 変わらない | 高 |
| A-3 | 重複 | `RequestObject.Create`（有効期間を受ける 2 つ）の PKCE の前処理が 2 重。`JwtAssertion` との RSA の alg の検査も重複（2.4） | 変わらない | 中 |
| A-4 | 不具合の候補 | `GetAccessTokenByCodeAsync` の 4 つの `await` に `ConfigureAwait(false)` が無い（2.5。**#727 で直した**） | 変わる（同期の文脈で待つ呼び出し元のデッドロックが無くなる） | 高 |
| A-5 | 不具合の候補 | `AuthenticationHeader.GetCredentials` はスキームを大文字小文字を区別して比べ、`GetAccessToken` は区別しない（2.5。**#731 で直した**） | 変わる | 中 |
| A-6 | 不具合の候補 | `IdToken.CreateHash` が alg によらず SHA-256（2.5。**#730 で直した**） | 変わる | 中 |
| A-7 | 不具合（名称から改めた） | PKCE の版の `authMethod` の既定が `client_secret_post` だが、`client_secret` を送らない（2.6。**#758 で直した**） | 変わる（秘密を送る） | 中 |
| A-8 | ファイル位置 | `IdToken.cs` に、どこからも使われない公開の `enum HashClaimType` が在る（2.7。**#734 で使うことにした**） | 変わらない（移す・`[Obsolete]`） | 低 |
| A-9 | 規約 | 例外のメッセージを英語の直書きにしている箇所（2.7） | 変わらない（`.resx` に移す） | 低 |
| A-10 | 分岐 | 深さ 5 のメソッドが 3 つ（2.8） | 変わらない | 低 |
| A-11 | API の形 | `HttpClient` を受ける版の倍化（2.9）。4.0 で引数をまとめる型を検討 | 変わる（4.0） | 低（4.0 の検討） |
| A-12 | 不具合の候補 | `RemoteJwkSetStore.DiscoveryUrlOf` が、Linux ではパスを `file:` の URL として受けると推測される（6.2 の E-6。**#728 で直した**） | 変わる（Linux で空文字になる） | 中 |

### 2.3 A-1：旧い版の要求の組み立てを、`PostWithClientAuthenticationAsync` に寄せる

**#676 で、クライアント認証の方式を問わない版**（`client_assertion` と `authMethod` を受ける）**を足し、
本体を `PostWithClientAuthenticationAsync`（`TokenManagement.cs` の「共通」）と `SetClientAuthentication`（`OAuth2AndOIDCClient.cs`）に寄せた。**
**旧い版は、そのまま自前で `HttpRequestMessage` を組み立てている。** 同じ形の 20 行前後のブロックが、次の箇所に残る。

| ファイル | メソッド（旧い版） | 自前で組み立てている認証 |
|---|---|---|
| `TokenManagement.cs` | `UpdateAccessTokenByRefreshTokenAsync`（5 引数＋`HttpClient`） | Basic のみ |
| `TokenManagement.cs` | `RevokeTokenAsync`（`authMethod`＋`HttpClient`） | Basic / post（`if` の 2 分岐） |
| `TokenManagement.cs` | `IntrospectTokenAsync`（同） | Basic / post（`Revoke` と同じ 2 分岐を複製） |
| `Grants.cs` | `GetAccessTokenByCodeCoreAsync` | Basic / post / PKCE / アサーション（4 分岐。PKCE は #758 で、秘密が在れば `SetClientAuthentication` を通すようにした） |
| `Grants.cs` | `ClientCredentialsGrantAsync`・`ResourceOwnerPasswordCredentialsGrantAsync` | Basic のみ |
| `ExtensionGrants.cs` | `GetAccessTokenByCibaAsync`（`client_assertion` を受けない版） | Basic / post |
| `ExtensionGrants.cs` | `JwtBearerTokenFlowAsync`・`DeviceAuthZRequestAsync`・`GetAccessTokenByDeviceAuthZAsync` | 無し（POST の定型だけが重複） |

**寄せると、送る値が変わる**ので、振る舞いを変えない整理にはならない。

- **空の値を送らなくなる**：旧い版は `token_type_hint` が null でも `token_type_hint=` を送る。`CreateTokenBody` は省く
- **空の資格情報で `ArgumentNullException` になる**：旧い版は空の `client_secret` でも送る。`SetClientAuthentication` は送る前に断る（#678）
- **`ResourceOwnerPasswordCredentialsGrantAsync` は `"username"`・`"password"` を直書き**している（`OAuth2AndOIDCConst.username` は在る）

**進め方の案**：(1) 振る舞いの変わらない部分（POST の定型）だけを `PostFormAsync(uri, body, httpClient)` のような private に抜く、
(2) 送る値が変わる寄せ方は、観測のテストで今の本文を押さえてから、別の Issue で人が決める。

### 2.4 A-2・A-3：トークンを作る側の重複

- **A-2** `JwtAssertion.CreateByRsa`・`CreateByECDsa`（`ECParameters`）・`CreateByECDsa`（X.509）は、
  **クレームの組み立て（`iss`・`sub`・`aud`・`exp`・`iat`・`jti`・`scope`）が 3 つとも同じ**で、署名の鍵だけが違う。
  `CreateClaimSet(iss, aud, forExp, scopes)` を抜けば 3 つは数行になる。ブロックに残るコメント（`//string jws = "";`・`// ECDsa.ExportParameters(true)が動かねぇ。`）も片付けの対象
- **A-3** `RequestObject.Create`（`TimeSpan lifetime` を受ける 2 つ。alg を受ける版と受けない版）は、
  **`code_challenge` と `code_challenge_method` の前処理（片方だけの検査と、S256 の補い）が同じ 14 行**。
  受けない版は、受ける版に `JwtConst.RS256` を渡して呼べばよい
- **RSA の alg の検査**（`JwsFactory.CreateFromRsaParameters` が null なら `ArgumentException`、メッセージも同じ）が
  `RequestObject.CreateCore` と `JwtAssertion.CreateByRsa` に重複している。`JwsFactory` 側に「RSA の alg でなければ投げる」版を置く案がある
- **`AccessToken`・`IdToken`・`ResponseObject` の検証の末尾**（`iss` の一致、`exp`、`aud` の判定の関数を呼ぶ）も同じ形である。
  `IdToken` は `VerifyCore` に `Func<JToken, bool> verifyAud` を渡す形に整理済みなので、ほかの 2 つも同じ形に揃えられる

### 2.5 A-4〜A-6：不具合の候補（セキュリティの弱点ではない）

**本題（分析）の外なので、直さずに起票の文面を用意する**（`AGENTS.md`「本題の外で見つけた問題」）。

- **A-4 `ConfigureAwait(false)` の抜け**：`Grants.cs` の `GetAccessTokenByCodeAsync`（`HttpClient` を受ける 3 つ）と `GetAccessTokenByCodeWithPkceAsync` が、
  private の `GetAccessTokenByCodeCoreAsync` を `await` するところに無い（#719 で足した版）。
  `Framework/Authentication` のほかの `await` には、すべて付いている。
  **net48 の ASP.NET（同期コンテキストが在る）で、`.Result` で待つ呼び出し元はデッドロックしうる**（認可コードの引き換えは、Web Forms の画面から呼ばれる口である）。
  `Business/Presentation` のコントローラの `await` は、文脈を引き継ぐ必要があるので対象外。
  **#727 で直した**（4 か所に付け、続きを実行しない同期コンテキストの上で同期で待っても、`HttpClient` を受ける各口が終わることのテストを足した）
- **A-5 認証スキームの大文字小文字**：RFC 7235 2.1 で認証スキームは大文字小文字を区別しない。
  `AuthenticationHeader.GetAccessToken`（#634 で足した）は `OrdinalIgnoreCase` で比べ、`GetCredentials`（従来）は `==` で比べている。
  `basic`・`bearer` と書くクライアントは、`GetCredentials` を通る口（Basic のクライアント認証など）で資格情報の無い要求になる（通す側には倒れない）
- **A-6 `at_hash`・`c_hash`・`s_hash` のハッシュ**：OIDC Core 3.1.3.6 は「ID トークンの `alg` のハッシュ」で求めるとする。
  `IdToken.CreateHash` は SHA-256 で固定なので、`RS384`・`ES512` などの ID トークンでは、正しいハッシュでも一致しない（断る側に倒れる）。
  鍵を渡さない版は RS256・ES256 だけを通すが、`jws` を受ける版（#601）は `JwsFactory.IsSupported` の alg をすべて通すので、当たりうる。
  **#730 で直した**（`IdToken.Verify` は署名を確かめた JWS の alg のハッシュで照合する。alg を受ける `CreateHash`・`VerifyHash` を足し、既存の版は SHA-256 のまま）

### 2.6 A-7：名称

- **`GetAccessTokenByCodeAsync`（`code_verifier` を受ける版）の `authMethod` の既定は `client_secret_post` だが、`client_secret` を送らない**
  （`GetAccessTokenByCodeCoreAsync` の PKCE の分岐は `client_id` と `code_verifier` だけを送る。実質は `none`、公開クライアント）。
  `client_secret` を引数に取るのに使わないので、呼ぶ側が機密クライアントの認証になっていると誤読する。
  `client_secret` も送るなら、#676 の版（`client_assertion` と `authMethod` を受ける）を使う、と `remarks` に書くのが最小
- **#758 で、名前ではなく振る舞いを直した。** 秘密を持つクライアントは PKCE を併用しても認証する（RFC 6749 §3.2.1）ので、
  秘密を送らないのは不具合だった（MultiPurposeAuthSite#470 の相互運用のテストで、Keycloak に `invalid_client` で断られて見つかった）。
  秘密が在れば `SetClientAuthentication` で付け（`client_secret_basic` も通るようになった）、空なら今までどおり `client_id` だけを送る
- **`CmnClientParams.Isser`**（綴りの誤り）は、設定キーだけ #666 で直し、プロパティ名は残している（`ANALYSIS.md` 8.1）。4.0 で `Issuer` を足して `Isser` を `[Obsolete]` にする候補

### 2.7 A-8・A-9：ファイル位置と規約

- **A-8** `IdToken.cs` の先頭に `public enum HashClaimType`（`AtHash`・`CHash`・`SHash`）が在るが、**Frameworks のどこからも使われていない**。
  ほかの列挙は `OAuth2AndOIDCEnum`（入れ子の列挙をまとめた型）に集めてあるので、使うなら移し、使わないなら `[Obsolete]` にする（公開の型なので消さない）。
  **#734 で、`IdToken.Verify` の必須のハッシュ（`requiredHashes`）に使うことにした**（`[Flags]` を付けた）。移すかどうかは残る
- **A-9** 例外のメッセージを英語の直書きにしている箇所が、Infrastructure に 20（このうち `Framework/Authentication` は `RequestObject.cs` の 4・`JwtAssertion.cs`・`CmnJwtToken.cs`・`SAML2Bindings.Encoding.cs` の各 1。
  `Public/Dto`・`Public/Security` の分は ph2・ph3 で扱う）。
  [`11_CODING.md`](../../11_CODING.md) 2 節は「利用者に見せる文言は `.resx`」とする。
  **#634 以後の追加は、メッセージを直書きする形と `PublicExceptionMessage.*` の形が混ざっている**ので、どちらに揃えるかを決めてから直す
- **ファイルの分割は、おおむね決まりどおり**：`OAuth2AndOIDCClient`（8 ファイル）・`SAML2Client`（5）・`SAML2Bindings`（4）が、
  `ANALYSIS.md` 8.1・8.3 の区分どおりに分かれている。`OAuth2AndOIDCClient.TokenManagement.cs` の「共通（#676）」の region
  （`CreateTokenBody`・`PostWithClientAuthenticationAsync`）は、`Grants.cs` からも呼ばれるので、**共有基盤の `OAuth2AndOIDCClient.cs` に移す**のが区分に合う

### 2.8 A-10：条件分岐の深さ

深さ（メソッドの中の波括弧の入れ子）が 5 のメソッド。

| メソッド | 行 | 整理の案 |
|---|---|---|
| `AuthenticationHeader.GetCredentials` | 36 | 早期 return（空・値なし）で 2 段浅くできる。スキームの判定は A-5 と一緒に直す（**#731 で済んだ**） |
| `RemoteJwkSetStore.PickJwksFromCache` | 55 | ロックの中の `kid` の有無の分岐を、`PickOne` と同じ形の private に抜く |
| `RemoteJwkSetStore.Store` | 44 | 同上（`issuer` の照合とキャッシュの更新を分ける） |

`CmnJwtToken.Verify`（100 行、深さ 4）は、JWE の復号（`#region`）を `TryUnwrapJwe(ref jwtToken, jwe)` に抜けば、本体が半分になる。

### 2.9 A-11：API の形（4.0 の検討）

`OAuth2AndOIDCClient` は、**同じ口に「`HttpClient` を受けない版／受ける版」×「認証の方式を問わない版／問わない前の版」×「既定引数」**の組み合わせで
オーバーロードが増えている。**後方互換性のためにオーバーロードで足す方針**（`ANALYSIS.md` 8.3「省略可能な引数ではなくオーバーロードにした」）は正しいが、
次に軸が増えると（DPoP の版が既に別名で在る）、組み合わせが掛け算になる。
**4.0 で、要求の共通の値（`HttpClient`・クライアント認証・DPoP）をまとめる型を受ける版を検討する。** 3.x では足さない。

---

## 3. `Public/Security`（ph2）

### 3.1 規模

108 ファイル。03-20 からの増減は約 2,300 行で、**多くは #596（PS256〜PS512 の追加。9 ファイル）と #634（`JwsFactory`・`JwkOperator`・`JwtReader`）の新規**である。
既存のファイルの変更は小さい（`DigitalSignParam.cs` の 104 行が最大）。
**alg ごとの型が 4 系統**（基底・`_Param`・`_X509`・`_XML`）× alg に分かれていて、`JWS_*` の型だけで 36 ある。

### 3.2 一覧（優先順）

| ID | 種類 | 内容 | 振る舞い | 優先 |
|---|---|---|---|---|
| B-1 | 重複 | `JWS_RSA`・`JWS_ECDSA`・`JWS_HMACSHA` の `Create`・`Verify` が同じ組み立て（3.3） | 変わらない | 高 |
| B-2 | 不具合の候補 | `JWS_ES256_Param` と `JWS_ES384_Param`・`JWS_ES512_Param` で、OS の分岐が違う（3.4。**#729 で直した**） | 変わる（macOS など） | 高 |
| B-3 | 重複 | `JWS_ES256_Param`〜`ES512_Param` の 3 つが、ハッシュの型と alg 以外同じ（3.3。**#729 で寄せた**） | 変わらない | 中 |
| B-4 | 規約 | `JWS_HMACSHA` の `ArgumentException` の第 2 引数（`paramName`）に文を渡している（3.5） | 変わる（例外の `ParamName`） | 中 |
| B-5 | 重複 | `JWS.GetHeaderTyp`（internal）が `JwtReader.TryReadTyp`（#634）と同じことをする（3.3） | 変わる（読めないヘッダで例外 → null） | 中 |
| B-6 | 不具合の候補 | 各 `Verify(string)` が、`.` で 3 つに分かれない入力で `IndexOutOfRangeException` などを投げる（3.4） | 変わる | 中 |
| B-7 | 重複 | `GetPasswordHashV1`（`[Obsolete]`）と `V2`、`EcdhCngAlice` と `EcdhCngBob`（3.3） | 変わらない | 低 |
| B-8 | 分岐・長さ | 100 行を超える・深さ 5 のメソッド（3.6） | 変わらない | 低 |
| B-9 | 名称 | `JWS_RSA.JwtConstRSnnn` は PS* にも使う（3.5） | 変わる（protected のフィールド名） | 低 |
| B-10 | API の形 | alg × 鍵の持ち方の型の組み合わせ（3.7）。4.0 で `JwsFactory` に寄せることを検討 | 変わる（4.0） | 低（4.0 の検討） |

### 3.3 B-1・B-3・B-5・B-7：重複

- **B-1** `Create` は、ヘッダの直列化（`NullValueHandling.Ignore`）→ Base64url → ペイロード → 署名の入力の組み立てまでが 3 つとも同じで、署名の 1 行だけが違う。
  `Verify` も、ヘッダの読み出し → `alg` の照合（#643）→ 署名の入力の組み立てまでが同じ。
  **`JWS_RSA` と `JWS_ECDSA` は既に `Create2`・`Verify2`（abstract）に分けてある**ので、組み立てを基底の `JWS` に上げ、
  `JWS_HMACSHA` も `Create2`・`Verify2` の形にすれば、3 つの基底から組み立てが消える。
  **alg の照合（#643）・typ を照合しない約束（#611）が 1 か所になる**ので、次に検証の決まりを足すとき（RFC 8725 など）に直し漏れが無くなる
- **B-3** `JWS_ES256_Param`・`ES384_Param`・`ES512_Param` は、`SHAnnn.Create()` と `JWS_ESnnn.DigitalSignAlgorithm` を除けば同じ（8 行の窓で 19 か所一致）。
  OS の分岐（B-2）を直すときに、ハッシュを受ける共通の基底か private の工場に寄せる。`_X509`・`_XML`、`JWS_PSnnn_*`・`JWS_RSnnn_*` も同じ形の小さな重複がある。
  **#729 で、internal の `Jwt/EcdsaParamSigner` に寄せた**（基底にすると、`JWS_ESnnn` を継承する公開の型の継承が変わるため）
- **B-5** `JWS.Verify(jwt, typ)` が使う `JWS.GetHeaderTyp` は、`JObject.Parse` が投げる例外をそのまま出す。
  `JwtReader.TryReadTyp`（#634）は、読めなければ null を返す。後者に寄せれば、`Verify(jwt, typ)` は形の壊れた入力で `false` になる（B-6 と同じ向き）
- **B-7** `GetPasswordHashV1`（`[Obsolete]`）と `GetPasswordHashV2` は、ソルトと反復回数の読み書きが重複している（8 行の窓で 15 か所）。
  V1 は互換のために残すので、**直すなら V2 の側だけ**。`EcdhCngAlice`・`EcdhCngBob` も、鍵の交換の手順が同じ（15 か所）

### 3.4 B-2・B-6：不具合の候補（セキュリティの弱点ではない）

- **B-2 OS の分岐の違い**：`JWS_ESnnn_Param` の構築子と署名・検証（`Create2`・`Verify2`）で、Windows 以外の扱いが揃っていない。

  | | 引数なしの構築子 | 鍵を受ける構築子 | `Create2`・`Verify2` |
  |---|---|---|---|
  | `JWS_ES256_Param` | それ以外は OpenSSL | Linux だけ OpenSSL、それ以外は例外 | それ以外は OpenSSL |
  | `JWS_ES384_Param`・`ES512_Param` | それ以外は OpenSSL | Linux だけ OpenSSL、それ以外は例外 | **Linux だけ** OpenSSL、それ以外は例外 |

  **macOS などで、引数なしの構築子で作った ES256 は署名できるが、ES384・ES512 は構築できても署名で `NotImplementedException` になる。**
  OS の判定も、`#if NETSTD` の `OperatingSystem.IsWindows()` と `os.Platform` が混ざっている。どちらに揃えるかは `ANALYSIS.md` 3.1（ECDSA は OS で実装が分かれる）と合わせて決める。
  `JWS_ES512_Param.cs` には、使われない `using System.Diagnostics.Eventing.Reader;` もある。
  **#729 で直した。** 実際には、macOS では引数なしの構築子が 3 つとも `NullReferenceException` だった（`CreateDigitalSignSP` が Linux 以外で鍵を作らずに null を返していた）ので、どの alg も作れなかった。
  `ECDsaOpenSsl` は .NET 10 から macOS では使えないので、**Windows は CNG、Linux は OpenSSL、それ以外は、どの口も `NotImplementedException`** に揃えた（施主の判断）
- **B-6 形の壊れた入力**：`JWS_RSA`・`JWS_ECDSA`・`JWS_HMACSHA` の `Verify(string)` は、`Split('.')` の要素の数を見ずに `temp[2]` を読み、
  ヘッダが JSON でなければ `JsonConvert` の例外を出す。**`Framework.Authentication` は `CmnJwtToken.TryVerifySignature` で包んで `false` にしている**（#654）が、
  `Public.Security` を直接使う呼び出し元には例外が届く。B-1 で組み立てを基底に上げるときに、「3 つに分かれなければ `false`」を 1 か所で入れられる

### 3.5 B-4・B-9：規約と名称

- **B-4** `JWS_HMACSHA`（JWK から鍵を読むところ）が
  `throw new ArgumentException(PublicExceptionMessage.ARGUMENT_INCORRECT, "The JWK of " + this.JwtConstHSnnn + " is incorrect.")` と書いている。
  第 2 引数は `paramName` なので、**文が `ParamName` に入り、`Message` の末尾にも引数名として付く**（net10.0 は `(Parameter '…')`、net48 は `Parameter name: …`）。
  [`11_CODING.md`](../../11_CODING.md) 3 節（`ArgumentException` だけ引数の順が違う）の例である。`paramName` は `"jwkString"` などにする
- **A-9 の続き**：例外のメッセージの直書きは、`Public/Security` に `Pwd/GetPassword.cs`（2）・`Jwt/EccKeyConverter.cs`・`Aead/AeadAesCbc.cs`・`Aead/AeadAesGcm.cs`（各 1）
- **B-9** `JWS_RSA` の protected のフィールド `JwtConstRSnnn` は、#596 で PS256〜PS512 にも使うようになった。`JwtConstAlg` などに替える（派生を作る利用者に見えるので、4.0 の候補）。
  `JWS_HMACSHA.JwtConstHSnnn` と揃えるなら、基底（B-1）に `alg` を 1 つ持たせる

### 3.6 B-8：長さと深さ

| メソッド | 行・深さ | 整理の案 |
|---|---|---|
| `Pwd/GetPassword.Generate` | 112 行・深さ 5 | 文字の種類ごとの数え上げを private に抜く |
| `HashAlgorithmCmnFunc.CreateHashAlgorithmSP` | 130 行 | 列挙ごとの `if` の羅列。表（列挙 → 工場）にできる。net48 と net10.0 の `#if` が混ざるので、表の側で分ける |
| `SymmetricCryptography.CreateSymmetricAlgorithm` | 87 行 | 同上 |
| `PrivacyEnhancedMail.EnumToString` | 94 行 | 列挙 → 文字列の `switch`。表にできる |
| `DigitalSignParam.MyDispose`・`DigitalSignXML.MyDispose` | 36 行・深さ 5 | 同じ形（3 か所一致）。破棄する鍵の型ごとの `if` を、共通の private に抜く |

### 3.7 B-10：型の組み合わせ（4.0 の検討）

JWS は **alg（RS・PS・ES・HS × 256・384・512）× 鍵の持ち方（パラメタ・X.509・XML・JWK）**で型が分かれ、
`JWS_RS256_X509`・`JWS_PS384_Param` のような型が 36 ある。
**#634 の `JwsFactory`（alg と鍵から `JWS` を作る）が入ったので、利用者が具体の型を選ぶ必要は無くなっている。**
4.0 で、具体の型を `JwsFactory` の内側（internal）に寄せるかを検討する（公開の型を消すことになるので、3.x ではしない）。

---

## 4. Infrastructure の残りと Tools（ph3）

### 4.1 範囲

変更量の多い順に、`Public/Dto`（12 ファイル・1,438 行）・`Public/IO`（6・1,154。うち `ZipperV2` 系の新規 4 つが 1,035）・
`Framework/Transmission/CallController.cs`（812。**701 行の削除**＝#544 以後の整理）・`Public/Db`（`SQLUtility`・`SQLSanitizer`）・
`Business/Presentation`（4）と、Tools（`DeployZipPackWithHTTP`・`DaoGen_Tool`）。
**`Business/*` は利用者が改変する前提のテンプレート**（[`Infrastructure/ANALYSIS.md`](Infrastructure/ANALYSIS.md)「部品とテンプレートの区別」）なので、
整理しても利用者の写しには届かない。部品（`Public`・`Framework`）を優先する。

### 4.2 一覧（優先順）

| ID | 種類 | 内容 | 振る舞い | 優先 |
|---|---|---|---|---|
| C-1 | 分岐 | `DataToPoco.DataReaderToList`・`DataReaderToPOCO` が深さ 7、`DataToDictionary` の 2 つが深さ 6 で、互いに重複（4.3） | 変わらない | 高 |
| C-2 | 分岐 | `DTTables.Load`・`FromJsonObject` が深さ 6、`DTTable.ToDataTable` が 100 行（4.3） | 変わらない | 中 |
| C-3 | 重複 | `MyBaseAsyncApiController`（net48）と `...Core`（net10.0）の `GetUserInfoAsync` が深さ 7 で、同じ組み立て（4.4） | 変わらない | 中 |
| C-4 | 死んだコード | `Zipper.cs`・`ZipBase.cs`・`UnZipper.cs` は net10.0 のビルドから外れている（`Compile Remove`）のに、`#if (NETSTD \|\| NETCOREAPP)` の分岐を 10 持つ（4.5） | 変わらない | 中 |
| C-5 | 重複 | `ZipBase` と `ZipBaseV2`、`DeflateCompression` の圧縮と展開（4.5） | 変わらない | 低 |
| C-6 | 長さ | `CallController.Invoke` 238 行、`ProtocolNameService.NameResolutionProtocolUrl` 216 行・深さ 7、`CreateProxy` 深さ 6（4.6） | 変わらない | 中 |
| C-7 | 重複 | `SQLUtility.ConvertParameterToSQL` の、DBMS ごとの文字列リテラルの組み立て（4.7） | 変わらない | 低 |
| C-8 | 長さ（既存） | `BaseDam` の動的 SQL の解析（`ProcessIFTag` 282 行・深さ 9、`Scan` 335 行）。03-20 からはほぼ変わっていない（4.7） | 変わらない | 低 |
| C-9 | 長さ（Tools） | `DeployZipPackWithHTTP/Program.cs` の `ExecUpdate` 554 行・深さ 8、`DaoGen_Tool` の `DaoAndSqlGen` 1,201 行・`LoadColumn` 563 行・深さ 11（4.8） | 変わらない | 低 |

### 4.3 C-1・C-2：`Public/Dto`

- **C-1** `DataToPoco.DataReaderToList<T>` と `DataReaderToPOCO<T>` は、**列とプロパティの対応づけ（`map` の有無で 2 通り）→ 型の変換 → 代入**が同じで、
  違うのは 1 行を読むか全行を読むかだけ（どちらも 130 行前後・深さ 7）。`DataToDictionary.DataReaderToDictionaryList`・`DataReaderToDictionary` も同じ関係（8 行の窓で 6 か所一致）。
  **1 行を変換する private（`ReadRow`）を抜けば、全行の版はその繰り返しになり、深さが 3〜4 段浅くなる**
- **C-2** `DTTables.Load(TextReader)`（129 行・深さ 6）は、行の種類（表・列・行の区切り）ごとの `if` の入れ子。
  `FromJsonObject` も、表 → 列 → 行 → 値の 4 重の繰り返しの中で型を判定している。型の判定（`DTColumn` の型ごとの変換）を `DTColumn` 側の 1 か所に寄せられる。
  `DTTable.ToDataTable`（100 行）も同じ型の判定を持つ。**3 か所の型の判定が揃っていることを確かめるテスト（`DTTablesTests` など）を先に見る**
- `DTColumn.cs`・`DTColumns.cs`・`DTRows.cs`・`DTTables.cs` には、例外のメッセージの直書きが計 6（A-9 の続き）

### 4.4 C-3：`Business/Presentation`

- `MyBaseAsyncApiController.GetUserInfoAsync`（106 行）と `MyBaseAsyncApiControllerCore.GetUserInfoAsync`（103 行）は、
  **ヘッダからトークンを取り出す → `AccessToken.Verify` → クレームから `MyUserInfo` を組み立てる**が同じで、受ける文脈の型だけが違う（8 行の窓で 32 か所一致）。
  文脈によらない部分（トークンの検証とクレームの読み出し）は、`Framework` 側に部品として置ける。
  **テンプレートなので、直すと利用者の写しとの差が広がる。** 部品に抜いて、テンプレートからはそれを呼ぶ形にするのがよい
- `MyBaseController`・`MyBaseMVController`・`MyBaseMVControllerCore` のエラー画面への遷移（`TransferErrorScreen*`・`UOC_ABEND`）も 3 つで同じ形（各 80〜100 行）

### 4.5 C-4・C-5：`Public/IO`

- **C-4** `Zipper`・`UnZipper`・`ZipBase`（旧版。net48 だけ）は `Public_netcore100.csproj` で `Compile Remove` されているのに、
  `#if (NETSTD || NETCOREAPP)` の分岐を `Zipper.cs` に 8、`ZipBase.cs` に 2 持つ。**どのビルドでも通らない分岐**なので消せる。
  net10.0 では `ZipperV2` 系（SharpZipLib）を使う（`Public/ANALYSIS.md` 2 節）
- **C-5** `ZipBase` と `ZipBaseV2` の「選択処理」（圧縮・展開するファイルを選ぶデリゲートと、その既定の実装）が重複している（5 か所）。旧版は net48 の互換で残すので、直すなら V2 の側だけ。
  `DeflateCompression` の `Compress`・`Decompress`（ファイル版と `byte[]` 版の 4 つ、どれも深さ 5）は、ストリームの組み立てを 1 つの private に寄せられる

### 4.6 C-6：`Framework/Transmission`

- `CallController.Invoke`（238 行）は、**プロトコル（インプロセス / WCF / Web API）ごとの分岐**と、**戻り値の判定（業務例外・システム例外・その他）**を 1 つに持つ。
  #544 以後で 701 行を消して整理が進んだが、`Invoke` は残っている。プロトコルごとに private の `InvokeInProcess`・`InvokeRemote` に分けられる
- `ProtocolNameService.NameResolutionProtocolUrl`（216 行・深さ 7）は、定義ファイル（`TMProtocolDefinition`）の XML の読み出しの入れ子。
  同じファイルの別のメソッドと 4 か所重複している
- `CallController` の HTTP の送信は、同期の口（`Invoke`）から `.Result` で待っている（`ANALYSIS.md` 3.4 の `~Async` が非同期の口）。設計どおりだが、A-4 と同じく、同期コンテキストの中で呼ぶとデッドロックしうる

### 4.7 C-7・C-8：`Public/Db`

- **C-7** `SQLUtility.ConvertParameterToSQL` は、文字列の値を DBMS ごとの関数（`Convert`・`Cast`・`TO_CHAR`・`CHAR`）で包む組み立てを、文字列の型（固定長・可変長・空）ごとに書き分けている。
  **文字列リテラルは `SQLSanitizer.ToStringLiteral`、識別子は `SQLSanitizer.QuoteIdentifier` を通すことは守られている**（`Public/ANALYSIS.md` 4 節）。
  包む関数を DBMS → 書式の表にすれば、型ごとの分岐が半分になる
- **C-8** `BaseDam` の動的 SQL の解析（`ProcessIFTag` 282 行・深さ 9、`Scan` 335 行、`ProcessLISTTag` 深さ 7 ほか）は、03-20 より前からの形である。
  Dam の派生（`DamSqlSvr`・`DamOraClient` ほか 10）も、接続・コマンドの組み立てがほぼ同じ（8 行の窓で 67 か所一致）。
  **クロス DB の検証が要る**ので、整理するならテスト（`TestPublicDb`・Golden の `TestDataAccessDpq`）を揃えてから、別の Issue で行う

### 4.8 C-9：Tools

**ツールは依存の末端で、リスクは低い**（QUALITY.md 1 節）。CLI 化（#508 など）で行が増えた。

| ツール | メソッド | 行・深さ |
|---|---|---|
| `DeployZipPackWithHTTP` | `Program.ExecUpdate` | 554 行・深さ 8 |
| `DeployZipPackWithHTTP` | `Program.LastModifiedCheck_ByHead` | 109 行・深さ 6 |
| `DaoGen_Tool` | `Form2.DaoAndSqlGen` | 1,201 行・深さ 7 |
| `DaoGen_Tool` | `Form2.LoadSettingsFromConfig` | 709 行 |
| `DaoGen_Tool` | `Form1.LoadColumn` | 563 行・深さ 11 |
| `DaoGen_Tool` | `Form1.btnGetSchemaInfo_Click`・`ListTable` | 453 行・406 行 |

- `DeployZipPackWithHTTP/Program.cs`（2,506 行）は 1 つの `static class Program` に、引数の解釈・更新の判定・HTTP・ZIP の展開・プロセスの監視が入っている。
  `Entry.cs` のように、役割ごとのファイル（`partial` か別の型）に分けられる
- `DaoGen_Tool` は、CLI（`Program.cs`）が画面のクラス（`Form1`・`Form2`）の中の処理を呼んでいる（隠れた UI の参照。#508 の経緯）。
  生成の処理を画面から切り離すのが本筋だが、量が大きいので、**生成物の Golden（同じ入力で同じ Dao が出ること）を先に用意してから**にする

---

## 5. テストの根拠（ph4）

### 5.1 いまの値

[`CountBasis.ps1`](../../../files/tools/PowerShell/Verify/CountBasis.ps1)（2026-11-30、`da6db6a8`）による NUnit の集計。

| フォルダ | テスト | 検証（`[Basis]`） | 観測（`[Observation]`） | 未分類 |
|---|---:|---:|---:|---:|
| `TestFramework/Authentication`（高） | 273 | 222（81%） | 12（4%） | 39（14%） |
| `TestPublic/Security`（高） | 109 | 37（34%） | 9（8%） | 63（58%） |
| `TestPublic/Security/Jwt`（高） | 54 | 26（48%） | 1（2%） | 27（50%） |
| `TestPublic/Security/Pwd`（高） | 18 | 2（11%） | 0 | 16（89%） |
| `TestPublic/Security/KeyExg`（高） | 8 | 2（25%） | 0 | 6（75%） |
| `TestPublic/Security/Xml`（高） | 6 | 4（67%） | 0 | 2（33%） |
| **計（リスク「高」）** | 468 | 293（63%） | 22（5%） | 153（33%） |
| 計（全体） | 784 | 293（37%） | 22（3%） | 469（60%） |

**リスク「高」の残りは `Public.Security` に偏っている**（未分類 153 のうち 114）。`Framework.Authentication` は 81% まで来ている。
リスク「中〜高」の `TestPublic/Db`（45）・`TestPublicDb`（22）・`TestPublic/Str`（80。`CustomEncode` を含む）は、まだ 1 件も付いていない。

### 5.2 `[Basis]` を増やす候補（未分類のうち、仕様に照らせるもの）

**原典の節は、付けるときに原典で確かめる**（QUALITY.common.md 7 節。本書の節は候補で、確かめていない）。

| テスト（ファイル） | 照らせる原典の候補 |
|---|---|
| `JwkOperatorTests`（`Thumbprint_Ec`・`Thumbprint_OctAndInvalid`・`Thumbprint_HashIsExplicit`） | RFC 7638（必須のメンバー、ハッシュの選び方） |
| `JwsHmacTests.DifferentAlg_False`・`JwsEcdsaParamTests.DifferentAlg_False` | RFC 8725 3.1（alg の照合。`Framework.Authentication` の同種のテストは既にこれを根拠にしている） |
| `JwsTypTests`（5）・`JweTypTests`（3） | RFC 7519 5.1（`typ`）、RFC 8725（明示的な型付け） |
| `EccKeyConverterTests.GetCrvStringFromECCurve`・`RsaKeyConverterTests.ParamToJwk_Alg` | RFC 7518 6（JWK の鍵の型ごとのパラメタ）、RFC 7517 |
| `SymmetricCryptographyTests`（`Padding_TailAsSpecified`・`Padding_Iso10126_*`） | PKCS#7 のパディング（RFC 5652）、ISO 10126 |
| `PrivacyEnhancedMailTests`（`GetBytesFromPemString`・`FromPemFile`） | RFC 7468 |
| `SignedXml2Tests`（`CreateAndVerify`・`Tampered_OrOtherKey_False`） | XML Signature（W3C） |
| `SAML2EnumTests`（4）・`SAML2BindingsTests.CreateMetadata` | SAML 2.0 Core（NameID の形式・状態コードの URI）、Bindings、Metadata |
| `AuthenticationHeaderTests`（`Basic_EmptyId_Null`・`WrongScheme_False`） | RFC 7617、RFC 7235 |
| `GetPasswordHashV2Tests.Hash_SaltIsRandom` | NIST SP 800-132（ソルト） |

**残りの多く**（`RoundTrip`・`Properties`・`Factories`・`*_Throws` など）は、**仕様ではなく Open棟梁 自身の約束**を見ている。
実装の XML コメント（`<remarks>`）に約束が書かれていれば「設計」の根拠になる（QUALITY.common.md 7 節）。
書かれていなければ観測であり、5.3 の SPEC.md で約束にするかを人が決める。

### 5.3 `[Observation]` から SPEC.md にする候補

いまの観測 22 件を、**約束にできる（SPEC.md に書けば「設計」の根拠になる）か**で分けた。
SPEC.md は、各 `ANALYSIS.md` の隣（`Infrastructure/Framework/SPEC.md`・`Infrastructure/Public/Security/SPEC.md`）に置く（#607 の本文）。
**作るのは後続の Issue である。観測から検証へ上げるのは、人が根拠を確かめてから**（QUALITY.common.md 2 節）。

| 分類 | 件数 | テスト（例） | SPEC.md に書くこと | 決めること |
|---|---:|---|---|---|
| (a) 既定値の約束が無い | 7 | `GetHashTests`・`HashAlgorithmCmnFuncTests`（`Default` は SHA256）、`GetKeyedHashTests`（`Default` は HMACSHA1）、`ASymmetricCryptographyTests`（PKCS#1 v1.5）、列挙に無い値の扱い | 列挙の `Default`・省略時の既定・範囲外の値の扱い | **弱い既定（HMACSHA1・PKCS#1 v1.5）を約束にしてよいか**。約束にすると変えにくくなる。4.0 で変えるなら、約束にせず「4.0 で変える」と書く |
| (b) 互換のための、仕様からの差 | 7 | `AuthenticationHeaderTests`（`:` の無い Basic）、`CmnClientParamsTests`（設定が無いと `aud` を見ない。#655）、`JwtTokenTests`（`exp` と同じ秒を通す・文字列の NumericDate・`CheckClaims` の字面）、`SAML2BindingsTests`（空の `RelayState=`） | 「仕様との差」の表（差・理由・Issue・4.0 の予定） | 4.0 で無くす予定のもの（#643 の Basic・#655 の `aud`）は、約束ではなく「移行中」と書く |
| (c) 仕様が決めないことの決定 | 7 | `IdPSideTests`（Audience を 1 つに限る）、`JwtAssertionTests`（`sub` を照合しない）、`OAuth2AndOIDCClientRequestsTests`（RFC 9101 の登録の形。CIBA の `request_uri` は #788 で版ごと消した）、`JwkSetTests`（同じ `kid` を足さない）、`PrivacyEnhancedMailTests`（範囲外のラベル）、`HashAlgorithmCmnFuncTests`（列挙に無い値で例外） | 「仕様が決めないことの、この実装の決め」の表 | 多くは `ANALYSIS.md` 8 節に既に書いてある。SPEC.md に移すか、`ANALYSIS.md` の記述を根拠（設計）として引くか |
| (d) 実装の写し | 1 | `RemoteJwkSetStoreTests`（`_attempted` の掃除） | 書かない（観測のまま） | — |

- **(b)・(c) は、`ANALYSIS.md` に既に書いてある約束が多い**（8.1・8.2・8.3）。`ANALYSIS.md` は「エージェントの作業の文脈」で、利用者への約束（仕様）とは役割が違う。
  SPEC.md を作るなら、**利用者への約束を SPEC.md に移し、`ANALYSIS.md` はそれを指す**形にすると二重にならない
- **(a) は、XML コメントに 1 行書けば「設計」になる**（SPEC.md を待たない）。ただし既定を約束にするかの判断は同じく要る

---

## 6. 汎用認証サイト（MPAS）の見直し（ph5）

### 6.1 範囲と方針

MPAS の `6th_agent`（`6d097518`、2026-11-30）の `CommonLibrary`（`Extensions/Sts`・`TokenProviders`・`Util`・`SamlProviders`・`Network`）と、
E2E の `Infrastructure` を、#634 の棚卸しの後に増えたものを中心に見た。
**移す範囲は #634 と同じ**（[`Framework/ANALYSIS.md`](Infrastructure/Framework/ANALYSIS.md) 8.1）：
SP・RP（クライアント）側が基本で、**SP・RP 側と対になる IdP 側の処理**と、**どちらの側も使う汎用の処理**は例外として含める。配備の決めは持ち込まない。

### 6.2 移す候補

| ID | MPAS の実物 | 何をするか | 移す先の案 | 優先 |
|---|---|---|---|---|
| E-1 | `Extensions/Sts/OutboundUrlPolicy.cs`（417 行。MPAS #376） | **外へ取りに行く URL の判定と、そのための `HttpClient`**。スキーム（`https`、許せばループバックの `http`）と、**名前解決した行き先が内部のアドレス（ループバック・プライベート・リンクローカルほか）なら断る**。net10.0 は接続の時点のアドレスでも判定し、リダイレクトを追わない | `Public`（`UriOperator` の隣か、`Public.Util`） | 高 |
| E-2 | `Network/OutboundHttpLimits.cs`（106 行。MPAS #375） | `HttpClient` に、時間と応答の大きさの上限を掛ける（`Apply(client, timeoutSeconds, maxResponseBytes)`） | `OAuth2AndOIDCClient` の共有の `HttpClient` の既定、または `Public` の小物 | 中 |
| E-3 | `Util/Sts/JwtUtil.cs` の `TryReadPayloadAsIs`・`TryParseObjectAsIs`・`StringClaimOf`（MPAS #337・#294） | **JWT のペイロードを、日付の形の文字列を日付に変えずに読む** | `Public.Security.Jwt.JwtReader` | 高（Open棟梁 の中の不整合を直す） |
| E-6 | `Extensions/Sts/ClientRegistrationProvider.Metadata.cs` の `IsValidRedirectUri`（private。MPAS #437。**#728 で `UriOperator.TryCreateAbsoluteUri` として置いた**） | **OS と TFM によらず、書かれたとおりの絶対 URI かを判定する**（`IsWellFormedUriString` と `Uri.TryCreate` を重ね、`file` を断り、ASCII の印字できる文字だけを受ける） | `Public.Str.UriOperator` | 高 |
| E-4 | `Network/CreateProxy.cs`（212 行） | 設定（インターネット・イントラネット・デバッグ・使わない）からプロキシを作る | `CallController.CreateProxy`（private。C-6）と合わせて `Public` に | 低 |
| E-5 | `Extensions/Sts/CmnLogoutToken.cs`・`BackChannelLogout.cs`・`FrontChannelLogout.cs` | logout_token を作る（IdP）。RP 側の受け取り・検証と対になる | — | **保留**（ログアウトの部品化は保留中。`Framework/ANALYSIS.md` 8.1） |

- **E-1 は、#718・#719（呼び出しごとに `HttpClient` を渡せる版）と組で効く。** MPAS は、この `HttpClient` を `RemoteJwkSetStore` に渡している（MPAS #405）。
  RP 側でも、discovery が返す `jwks_uri`・SAML2 のメタデータの URL は相手が決める値なので、同じ判定が要る配備がある。
  **既定で効かせるかは別に決める**（内部のアドレスに IdP が居る配備がある。MPAS も、運用者が設定する上流には掛けていない）。
  **net48 の `HttpClientHandler` には接続の時点で判定する口が無い**（MPAS の remarks）ので、net48 と net10.0 で守れる範囲が違うことを文書に書く
- **E-3 は、Open棟梁 の中で読み方が揃っていない**ことの解消でもある。`CmnJwtToken` は `ReadPayloadObject`（internal）で `DateParseHandling.None` で読む（#653）が、
  公開の `JwtReader.TryReadPayload`（#634）は既定（`DateTime`）で読む。そのため **`JwtReader.TryReadPayload` で読んだペイロードは、`CmnJwtToken.TryGetStringClaim` で読めないことがある**（`Framework/ANALYSIS.md` 8.2 の「日付の形の文字列に注意する」）。
  MPAS は、それを避けるために自前の `TryReadPayloadAsIs` を持っている。`JwtReader` に `DateParseHandling.None` の版を足せば、MPAS の写しが不要になる
  （既存の `TryReadPayload` の振る舞いは変えない）
- **E-6 は、Windows と Linux で結果が変わる URI の読み方を、1 か所で吸収する部品である。**
  `Uri.TryCreate(value, UriKind.Absolute, …)` は、**Unix では `/` で始まる値（相対パス）を `file:///…` の絶対 URI として受け**、
  `//host`・`C:/x` は Windows でも `file` として受ける。さらに `IsWellFormedUriString` は、**符号化していない非 ASCII を net48 では断り、net10.0 では受ける**。
  MPAS は #437 でこれを `redirect_uri` の判定（private）にまとめたが、汎用の部品は無い。
  **Open棟梁 は、この差を箇所ごとに避けている**：`UriOperator.GetUrlWithoutQueryAndFragment` は http / https に限ることで避け（remarks に理由がある）、
  `IsHttpsOrLoopback` はスキームの判定で結果的に避けている。**`RemoteJwkSetStore.DiscoveryUrlOf` は避けていない**（下の A-12）。
  `UriOperator` に「スキームを指定して、OS・TFM によらず絶対 URI として読む」版（例：`TryCreateAbsoluteUri(value, schemes, out uri)`）を置き、
  これらをそれに寄せる。MPAS 側にも、同じ形の `Uri.TryCreate(…, UriKind.Absolute, …)` が 5 か所ほど残っている（MPAS 側の作業）
- **A-12（不具合の候補。`Framework/Authentication`）**：`RemoteJwkSetStore.DiscoveryUrlOf` は `Uri.TryCreate(…, UriKind.Absolute, …)` だけで読むので、
  **Linux では `/authorize` のようなパスを受け、`file:` の URL を返すと推測される**（Windows では空文字。Linux で動かしてはいない）。
  返った URL の取得は `HttpClient` が断るので通す側には倒れないが、**OS で結果が違う**。MPAS の `IdFederationJwks` が、上流の認可の口の設定値から呼んでいる。
  E-6 の部品に寄せれば、http / https 以外は空文字に揃う
- **#728 で直した。** `UriOperator.TryCreateAbsoluteUri(value, out uri, params schemes)` を足し、`DiscoveryUrlOf`・`IsHttpsOrLoopback`・`GetUrlWithoutQueryAndFragment` を寄せた。
  寄せた 2 つも、符号化していない空白・非 ASCII・`IsWellFormedUriString` が断る文字を含む URL を断る側に変わった（施主の判断）。MPAS 側の 5 か所は、MPAS 側の作業のまま

### 6.3 移さないもの（確かめた理由）

| MPAS の実物 | 理由 |
|---|---|
| `TokenProviders/IdFederationJwks.cs`・`SamlProviders/IdFederationSaml2Metadata.cs`・`IdFederationSaml2Request.cs` | **既に Open棟梁 の部品（`RemoteJwkSetStore`・`SAML2Metadata`・`SAML2Client`）の上の、設定の読み方だけ**の層（remarks にそう書いてある）。配備の決め |
| `Extensions/Sts/CmnDPoP.cs` | `DPoPProof`（#634）を呼び、MPAS の設定から `htu` などを決める層 |
| `Extensions/Sts/DPoPProofProvider.cs`（`jti` の台帳）・`PollingThrottle.cs`・`ExternalRequestUri.cs`・`ClientRegistrationProvider.*`・`Util/Sts/SecretProtector.cs` ほか | IdP 側だけの処理か、利用者ストアに結び付いた配備の決め（#634 で移さないと決めたものと同じ） |
| `Util/Sts/IdTokenAudience.cs` | `IdToken.Verify` の `aud` を受ける版（#601）と同じ照合を、**上流のクライアント ID で保つために MPAS が意図して重ねている**（remarks に「人と決めた」） |
| E2E の `JwsSigner`・`Jwe`・`Jwks`・`Base64Url`・`JwtBearerAssertion` | **Open棟梁 の実装を使わないことが目的**（「同じコードで作って同じコードで読まない」と remarks にある）。別実装としての突き合わせ（QUALITY.common.md 7 節の「別実装」）なので、寄せてはいけない |

**逆向き（MPAS が、Open棟梁 に既に在るものを写して持っている）**は、MPAS 側の作業になる。E-3 を足せば `JwtUtil` の 3 つがこれに当たる。
