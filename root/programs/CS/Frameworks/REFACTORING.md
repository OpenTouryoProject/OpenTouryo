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
| ph2 | `Public/Security`（`Jwt` を含む） | 未着手 |
| ph3 | Infrastructure の残り（`Public/Dto`・`Public/IO`・`Framework/Transmission` ほか）と Tools | 未着手 |
| ph4 | テストの根拠（`[Basis]` を増やす候補、`[Observation]` から SPEC.md にする候補） | 未着手 |
| ph5 | 汎用認証サイト（MPAS）の見直し（#634 の後で、部品にした方がよいもの） | 未着手 |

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
（`GetAccessTokenByCodeAsync`・`PushAuthorizationRequestAsync` が 8、`CibaAuthZRequestAsync` が 6、ほかの多くが 4）。
**#719 で「`HttpClient` を受ける版」を各形に足したので、形の数が倍になった。**

### 2.2 一覧（優先順）

| ID | 種類 | 内容 | 振る舞い | 優先 |
|---|---|---|---|---|
| A-1 | 重複 | `OAuth2AndOIDCClient` の、Basic / post だけを受ける旧い版が、要求を自前で組み立てている（2.3） | **変わる**（送る値・例外） | 高 |
| A-2 | 重複 | `JwtAssertion.CreateByRsa`・`CreateByECDsa`（2 つ）のクレームの組み立てが 3 重（2.4） | 変わらない | 高 |
| A-3 | 重複 | `RequestObject.Create`（有効期間を受ける 2 つ）の PKCE の前処理が 2 重。`JwtAssertion` との RSA の alg の検査も重複（2.4） | 変わらない | 中 |
| A-4 | 不具合の候補 | `GetAccessTokenByCodeAsync` の 4 つの `await` に `ConfigureAwait(false)` が無い（2.5） | 変わる（同期の文脈で待つ呼び出し元のデッドロックが無くなる） | 高 |
| A-5 | 不具合の候補 | `AuthenticationHeader.GetCredentials` はスキームを大文字小文字を区別して比べ、`GetAccessToken` は区別しない（2.5） | 変わる | 中 |
| A-6 | 不具合の候補 | `IdToken.CreateHash` が alg によらず SHA-256（2.5） | 変わる | 中 |
| A-7 | 名称 | PKCE の版の `authMethod` の既定が `client_secret_post` だが、`client_secret` を送らない（2.6） | 変わらない（文書・名前） | 中 |
| A-8 | ファイル位置 | `IdToken.cs` に、どこからも使われない公開の `enum HashClaimType` が在る（2.7） | 変わらない（移す・`[Obsolete]`） | 低 |
| A-9 | 規約 | 例外のメッセージを英語の直書きにしている箇所（2.7） | 変わらない（`.resx` に移す） | 低 |
| A-10 | 分岐 | 深さ 5 のメソッドが 3 つ（2.8） | 変わらない | 低 |
| A-11 | API の形 | `HttpClient` を受ける版の倍化（2.9）。4.0 で引数をまとめる型を検討 | 変わる（4.0） | 低（4.0 の検討） |

### 2.3 A-1：旧い版の要求の組み立てを、`PostWithClientAuthenticationAsync` に寄せる

**#676 で、クライアント認証の方式を問わない版**（`client_assertion` と `authMethod` を受ける）**を足し、
本体を `PostWithClientAuthenticationAsync`（`TokenManagement.cs` の「共通」）と `SetClientAuthentication`（`OAuth2AndOIDCClient.cs`）に寄せた。**
**旧い版は、そのまま自前で `HttpRequestMessage` を組み立てている。** 同じ形の 20 行前後のブロックが、次の箇所に残る。

| ファイル | メソッド（旧い版） | 自前で組み立てている認証 |
|---|---|---|
| `TokenManagement.cs` | `UpdateAccessTokenByRefreshTokenAsync`（5 引数＋`HttpClient`） | Basic のみ |
| `TokenManagement.cs` | `RevokeTokenAsync`（`authMethod`＋`HttpClient`） | Basic / post（`if` の 2 分岐） |
| `TokenManagement.cs` | `IntrospectTokenAsync`（同） | Basic / post（`Revoke` と同じ 2 分岐を複製） |
| `Grants.cs` | `GetAccessTokenByCodeCoreAsync` | Basic / post / PKCE（`client_id` のみ）/ アサーション（4 分岐） |
| `Grants.cs` | `ClientCredentialsGrantAsync`・`ResourceOwnerPasswordCredentialsGrantAsync` | Basic のみ |
| `ExtensionGrants.cs` | `GetAccessTokenByCibaAsync`（`client_assertion` を受けない版） | Basic / post |
| `ExtensionGrants.cs` | `JwtBearerTokenFlowAsync`・`DeviceAuthZRequestAsync`・`GetAccessTokenByDeviceAuthZAsync`・`CibaAuthZRequestAsync`（`request_uri`） | 無し（POST の定型だけが重複） |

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
  `Business/Presentation` のコントローラの `await` は、文脈を引き継ぐ必要があるので対象外
- **A-5 認証スキームの大文字小文字**：RFC 7235 2.1 で認証スキームは大文字小文字を区別しない。
  `AuthenticationHeader.GetAccessToken`（#634 で足した）は `OrdinalIgnoreCase` で比べ、`GetCredentials`（従来）は `==` で比べている。
  `basic`・`bearer` と書くクライアントは、`GetCredentials` を通る口（Basic のクライアント認証など）で資格情報の無い要求になる（通す側には倒れない）
- **A-6 `at_hash`・`c_hash`・`s_hash` のハッシュ**：OIDC Core 3.1.3.6 は「ID トークンの `alg` のハッシュ」で求めるとする。
  `IdToken.CreateHash` は SHA-256 で固定なので、`RS384`・`ES512` などの ID トークンでは、正しいハッシュでも一致しない（断る側に倒れる）。
  鍵を渡さない版は RS256・ES256 だけを通すが、`jws` を受ける版（#601）は `JwsFactory.IsSupported` の alg をすべて通すので、当たりうる

### 2.6 A-7：名称

- **`GetAccessTokenByCodeAsync`（`code_verifier` を受ける版）の `authMethod` の既定は `client_secret_post` だが、`client_secret` を送らない**
  （`GetAccessTokenByCodeCoreAsync` の PKCE の分岐は `client_id` と `code_verifier` だけを送る。実質は `none`、公開クライアント）。
  `client_secret` を引数に取るのに使わないので、呼ぶ側が機密クライアントの認証になっていると誤読する。
  `client_secret` も送るなら、#676 の版（`client_assertion` と `authMethod` を受ける）を使う、と `remarks` に書くのが最小
- **`CmnClientParams.Isser`**（綴りの誤り）は、設定キーだけ #666 で直し、プロパティ名は残している（`ANALYSIS.md` 8.1）。4.0 で `Issuer` を足して `Isser` を `[Obsolete]` にする候補

### 2.7 A-8・A-9：ファイル位置と規約

- **A-8** `IdToken.cs` の先頭に `public enum HashClaimType`（`AtHash`・`CHash`・`SHash`）が在るが、**Frameworks のどこからも使われていない**。
  ほかの列挙は `OAuth2AndOIDCEnum`（入れ子の列挙をまとめた型）に集めてあるので、使うなら移し、使わないなら `[Obsolete]` にする（公開の型なので消さない）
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
| `AuthenticationHeader.GetCredentials` | 36 | 早期 return（空・値なし）で 2 段浅くできる。スキームの判定は A-5 と一緒に直す |
| `RemoteJwkSetStore.PickJwksFromCache` | 55 | ロックの中の `kid` の有無の分岐を、`PickOne` と同じ形の private に抜く |
| `RemoteJwkSetStore.Store` | 44 | 同上（`issuer` の照合とキャッシュの更新を分ける） |

`CmnJwtToken.Verify`（100 行、深さ 4）は、JWE の復号（`#region`）を `TryUnwrapJwe(ref jwtToken, jwe)` に抜けば、本体が半分になる。

### 2.9 A-11：API の形（4.0 の検討）

`OAuth2AndOIDCClient` は、**同じ口に「`HttpClient` を受けない版／受ける版」×「認証の方式を問わない版／問わない前の版」×「既定引数」**の組み合わせで
オーバーロードが増えている。**後方互換性のためにオーバーロードで足す方針**（`ANALYSIS.md` 8.3「省略可能な引数ではなくオーバーロードにした」）は正しいが、
次に軸が増えると（DPoP の版が既に別名で在る）、組み合わせが掛け算になる。
**4.0 で、要求の共通の値（`HttpClient`・クライアント認証・DPoP）をまとめる型を受ける版を検討する。** 3.x では足さない。

---

## 3. 以降の段

ph2〜ph5 の結果を、この後に足す。
