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

## 3. `Public/Security`（ph2）

### 3.1 規模

108 ファイル。03-20 からの増減は約 2,300 行で、**多くは #596（PS256〜PS512 の追加。9 ファイル）と #634（`JwsFactory`・`JwkOperator`・`JwtReader`）の新規**である。
既存のファイルの変更は小さい（`DigitalSignParam.cs` の 104 行が最大）。
**alg ごとの型が 4 系統**（基底・`_Param`・`_X509`・`_XML`）× alg に分かれていて、`JWS_*` の型だけで 36 ある。

### 3.2 一覧（優先順）

| ID | 種類 | 内容 | 振る舞い | 優先 |
|---|---|---|---|---|
| B-1 | 重複 | `JWS_RSA`・`JWS_ECDSA`・`JWS_HMACSHA` の `Create`・`Verify` が同じ組み立て（3.3） | 変わらない | 高 |
| B-2 | 不具合の候補 | `JWS_ES256_Param` と `JWS_ES384_Param`・`JWS_ES512_Param` で、OS の分岐が違う（3.4） | 変わる（macOS など） | 高 |
| B-3 | 重複 | `JWS_ES256_Param`〜`ES512_Param` の 3 つが、ハッシュの型と alg 以外同じ（3.3） | 変わらない | 中 |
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
  OS の分岐（B-2）を直すときに、ハッシュを受ける共通の基底か private の工場に寄せる。`_X509`・`_XML`、`JWS_PSnnn_*`・`JWS_RSnnn_*` も同じ形の小さな重複がある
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
  `JWS_ES512_Param.cs` には、使われない `using System.Diagnostics.Eventing.Reader;` もある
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

## 4. 以降の段

ph3〜ph5 の結果を、この後に足す。
