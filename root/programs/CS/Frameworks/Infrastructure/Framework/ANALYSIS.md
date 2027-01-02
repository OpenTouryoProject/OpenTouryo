# ANALYSIS.md — フレームワーク中核（Infrastructure/Framework）

対象: `root/programs/CS/Frameworks/Infrastructure/Framework`（`RichClient/` を含む） / 最終更新: 2026-12-21

上位: [`Infrastructure/ANALYSIS.md`](../ANALYSIS.md) / 全体: [`Frameworks/ANALYSIS.md`](../../ANALYSIS.md)（呼び出しフロー・例外モデルの俯瞰）

---

## 1. これは何か

| アセンブリ | 名前空間 | TFM |
|---|---|---|
| `OpenTouryo.Framework` | `Touryo.Infrastructure.Framework` | net48 / net10.0 |
| `OpenTouryo.Framework.RichClient` | `Touryo.Infrastructure.Framework.RichClient` | net48 / net10.0-windows7.0 |

**P 層・B 層・D 層の「親クラス 1」**（フレームワークが持つ基底）と、その間をつなぐ**通信制御**、
**例外**、**メッセージ・共有情報**、**認証（OAuth2 / OIDC / SAML2）**を持つ。

利用者はこれを直接継承せず、`Business` の**「親クラス 2」（テンプレート）**を継承する
（[`Business/ANALYSIS.md`](../Business/ANALYSIS.md)）。

```
親クラス 1（Framework）        親クラス 2（Business、テンプレート）     アプリ
BaseController            ←  MyBaseController                  ←  画面（Web Forms）
BaseMVController          ←  MyBaseMVController                ←  コントローラ（MVC5）
BaseMVControllerCore      ←  MyBaseMVControllerCore            ←  コントローラ（ASP.NET Core）
BaseLogic                 ←  MyBaseLogic / MyFcBaseLogic       ←  業務ロジック
BaseDao                   ←  MyBaseDao ← CmnDao                ←  Dao
BaseControllerWin         ←  MyBaseControllerWin               ←  画面（WinForms / WPF）
BaseLogic2CS              ←  MyBaseLogic2CS / MyFcBaseLogic2CS ←  業務ロジック（2 層 C/S）
BaseAsyncFunc             ←  MyBaseAsyncFunc                   ←  非同期処理（リッチ クライアント）
```

---

## 2. 構成

| フォルダ | 主なクラス | 一言で |
|---|---|---|
| `Presentation/` | `BaseController`（Web Forms、約 4800 行）`BaseMasterController` `BaseMVController`（MVC5）`BaseMVControllerCore`（ASP.NET Core）`FxEventArgs` `JsonContent` | P 層の親クラス 1（4 節） |
| `Transmission/` | `CallController` `ProtocolNameService` `InProcessNameService` `WSErrorInfo` `IWCFTCPSvcForFx` | 通信制御（3 節） |
| `Business/` | `BaseLogic` `TransactionControl` | B 層の親クラス 1（5 節） |
| `Dao/` | `BaseDao` `DaoParam` | D 層の親クラス 1（6 節） |
| `Common/` | `BaseParameterValue` `BaseReturnValue` | 引数・戻り値の親クラス 1 |
| `Exceptions/` | `BusinessApplicationException` `BusinessSystemException` `FrameworkException` `FrameworkExceptionMessage` | 例外（[`Frameworks/ANALYSIS.md`](../../ANALYSIS.md) 3.3 節） |
| `Util/` | `GetMessage` `GetSharedProperty` `FxCmnFunction` `FxLiteral` `FxEnum` `Fx*Index` `UserInfo(Handle)` `SubsysInfo(Handle)` `FxSessionUtil` `GetClientIpAddress` | メッセージ・共有情報・定数（7 節） |
| `StdMigration/` | `MyHttpContext` `HttpContextExtensions` `CookieExtensions` `SessionExtensions` | `System.Web` の書き方を ASP.NET Core へ移すための補助（**net10.0 のみ**） |
| `Authentication/` | `OAuth2AndOIDCClient` `SAML2Client` `SAML2Bindings` `CmnJwtToken` `IdToken` `AccessToken` … | 認証（8 節） |
| `AsyncProcessingService/` | `AsyncCommand` `AsyncStatus` `AsyncErrorMessageID` `AsyncTaskUpdate` | 非同期処理サービスの共通定義（本リポジトリの中では使っていない） |
| `RichClient/` | `BaseControllerWin` `BaseLogic2CS` `BaseAsyncFunc` `AsyncEventFx` … | リッチ クライアント（9 節。別アセンブリ） |
| `Resources/` | `FrameworkExceptionMessageResource` | 例外メッセージ（既定と `ja-JP`） |

---

## 3. 通信制御（Transmission）

### 3.1 名前解決の 2 段

```
CallController.Invoke(serviceName, parameterValue)
  ↓ ProtocolNameService   … serviceName → protocol / URL / タイムアウト / プロパティ（TMProtocolDefinition.xml）
  ↓ protocol が InProcess なら
  ↓ InProcessNameService  … serviceName → assembly / class（TMInProcessDefinition.xml）
  ↓ Latebind.InvokeMethod(assembly, class, "DoBusinessLogic", ...)
```

定義ファイルの場所は `FxXMLTMProtocolDefinition` / `FxXMLTMInProcessDefinition`
（[`Frameworks/ANALYSIS.md`](../../ANALYSIS.md) 5.1 節）。

### 3.2 プロトコル（`FxEnum.TmProtocol`）

| 値 | プロトコル | net48 | net10.0 | 受ける側 |
|---|---|:-:|:-:|---|
| 1 | `InProcess` | ✓ | ✓ | 同じプロセス |
| 2 | `AspNetWs`（ASP.NET Web サービス） | ✓ | — | — |
| 3 | `WCF_HTTP` | ✓ | — | — |
| 4 | `WCF_TCPIP` | ✓ | — | `ServiceInterface/WCFService` |
| 5 | `AspNetWebAPI`（JSON-RPC） | ✓ | — | `ServiceInterface/ASPNETWebService`、各サンプルの `ASPNETWebService` |

- **net10.0 は `InProcess` だけ。** 列挙体からも 2〜5 を落としてある
- それでも定義ファイルに `protocol="4"` などがあれば到達する（`ProtocolNameService` は値を検査しない。
  配布している `TMProtocolDefinition.xml` にも 4・5 がある）。**`null` ではなく `FrameworkException` を投げる**（#543）
- `WCF_TCPIP` の呼び出しは、#546 でメソッドに切り出した際に欠落し、#561 で戻した

### 3.3 HTTP の接続（`AspNetWebAPI`）

- `HttpClient` / `HttpClientHandler` は**内部で都度作らず、`serviceName` ごとに持ち回る**（インスタンスの中で）。
  そのため **1 つの `CallController` を複数のスレッドから同時に使えない**
  - **#783 の前は、HttpClient を辞書に入れておらず、呼ぶたびに作っていた。** また、クライアント証明書を呼ぶたびに同じハンドラへ足しており、
    net48 の `WebRequestHandler` は要求のたびに溜まった一覧ごと渡していた。今は、証明書はハンドラを作るときに、
    タイムアウトは HttpClient を作るときに 1 度だけ設定し（HttpClient のプロパティは最初の要求の後に変えられない）、
    User-Agent は要求ごとのヘッダに付ける（`DefaultRequestHeaders` に足すと、プールした HttpClient に値が溜まる）
  - **ハンドラは、そのサービスを初めて呼ぶときに作る。** その後に `ProxyUrl`・`CookieContainer` を変えても、そのサービスには使われない。
    変えるなら新しい `CallController` を作る（`CallController` の remarks）。同梱のサンプルは、呼ぶたびに作っているので、プールは効かない
  - 同じ `CallController` で 2 回呼んだときのプールと要求は、`TestTransmission` の「使い回し」のケースが確かめる（#783）
  - **サーバでは、要求ごと（利用者ごと）に `CallController` を作る。** インスタンスはスレッド間で共有できず、
    利用者の情報（`Context`。呼び出しの後に書き換わる）と `CookieContainer` を持つので、共有すると利用者の間で混ざる。
    そのため、プールが効くのは 1 つの要求の中で同じサービスを繰り返し呼ぶときだけである。
    **接続も、要求をまたいでは使い回されない**（要求ごとに新しい接続になり、ServicePoint のアイドルの時間（既定 100 秒）で閉じられる）
    （2021-05-21 の #399 は、サーバでのポートの枯渇を避けるために HttpClient のプールを求めたが、辞書に入れる行が無く、#783 まで実現していなかった）
  - **net48 でも、接続はハンドラごとに分かれる。** net48 の `HttpClientHandler`（`WebRequestHandler`）は、インスタンスごとに一意の接続グループの名前
    （private の `_connectionGroupName`）を `HttpWebRequest` に付けるので、`ServicePoint`（宛先ごと、プロセス全体）の接続プールがハンドラごとに仕切られる。
    また、NTLM などの接続に付く認証が済んだ接続は、`HttpWebRequest` が一意の接続グループに入れ、要求の後に閉じる（`UnsafeAuthenticatedConnectionSharing` は既定の false）。
    #790 で、同じ宛先に、別のインスタンス・別のサービス・別の資格情報（Basic・擬似の NTLM）・別のクライアント証明書で続けて呼び、
    認証の違う要求が同じ接続に乗らないことを確かめた（リポジトリの外の使い捨てのコンソールで。テストには残していない）
- `props`（定義ファイルのプロパティ）から、タイムアウト・プロキシ（`ProxyUrl` / `NetworkCredentialToProxy`）・Cookie などを反映する
- **相手の証明書の失効は、既定では確かめない**（.NET の既定のまま。#864）。通信制御は基本的には構内向けで、確かめると CRL・OCSP に届かない配備（閉じたネットワーク）や、失効の情報を持たない証明書の相手に繋がらないため。確かめるなら、定義ファイルの `Prop` に `CheckCertificateRevocation=true;` を書き、**サービスごとに選ぶ**（ハンドラの `CheckCertificateRevocationList`。キーが無い・空なら確かめない。`true`・`false` 以外は書式の誤りの `FrameworkException`）。確かめると、失効した証明書の相手には `AuthenticationException` で繋がらない（net48・net10.0 とも、`revoked.badssl.com` に繋いで手で確かめた）。.NET のアナライザの CA5399 は、この理由を書いて抑えている（#862）
- **応答の扱い**（#791）：呼び出し先の `FxController` は、業務の例外でも 200 を返し、例外を本文の `Return`（`WSErrorInfo`）で返す。
  そのため、2xx 以外は呼び出し先の外の失敗（認証の 401、IIS・プロキシのエラー ページなど）で、状態コードの分かる `FrameworkException`（`TransmissionHttpStatusError`）にする。
  2xx でも本文が期待する形（JSON の `Return`・`ContextObject`・`ReturnValueObject` が Base64）でなければ、`FrameworkException`（`TransmissionResponseFormatError`）にする。
  どちらも本文はメッセージに入れない（エラー ページにサーバの内部の情報が入ることがあり、メッセージはログに出る）。#791 の前は `NullReferenceException` などになっていた
- 接続オプションが要求に反映されることは、`Tests/Else/TestTransmission` が自前のオリジンとプロキシを立てて確かめる（#546。[`15_SMOKETEST.md`](../../../../15_SMOKETEST.md) 3 節）

### 3.4 `~Async`

`CallController.InvokeAsync` も `BaseLogic.DoBusinessLogicAsync` も、**別スレッドで同期版を走らせているだけ**である
（[`Frameworks/ANALYSIS.md`](../../ANALYSIS.md) 4.4 節）。

---

## 4. P 層（Presentation）

| クラス | 対象 | TFM |
|---|---|---|
| `BaseController` / `BaseMasterController` | ASP.NET Web Forms のページ・マスタ ページ | net48 |
| `BaseMVController` | ASP.NET MVC5 | net48 |
| `BaseMVControllerCore` | ASP.NET Core MVC | net10.0 |

### 4.1 Web Forms の集約イベント ハンドラ

`BaseController` は、**コントロール ID の接頭辞でイベント ハンドラを自動で結び付ける。**

1. 設定の `FxPrefixOfButton`（例 `btn`）などで、接頭辞と種類を対応付ける（15 種）
2. ページ・マスタ ページ・ユーザ コントロールのコントロールを走査し、接頭辞が合うものに共通のハンドラを付ける
3. イベントが起きると、`UOC_<コントロール ID>_<イベント名>` を `Latebind` で探して呼ぶ
   （ページ → マスタ ページ → ユーザ コントロールの順）

**接頭辞の設定が無い種類は結び付けない。** `CustomControl` の各コントロールもこの仕組みに乗る
（[`CustomControl/ANALYSIS.md`](../CustomControl/ANALYSIS.md)）。

画面遷移の制御（`FxScreenTransitionMode` / `SCDefinition.xml`）、二重送信の防止、セッション タイムアウトの検出も `BaseController` が持つ。
**セッション タイムアウトの検出**（`BaseMVController`・`BaseMVControllerCore` も同じ）は、**別のサイトから始まる要求で、タイムアウトと誤検出しうる**
（検出用の Cookie `SessionTimeOut` に `SameSite` を付けておらず、セッションの Cookie と揃わないことがある。仕組みと、アプリ側の対処は [`13_CONFIGURATION.md`](../../../../13_CONFIGURATION.md) 8 節。#740）。
検出用の Cookie の `Path`・`Secure` は、`FxCmnFunction.GetSessionTimeoutCookieAttributes`（private）の 1 か所で決める。
**名前の接頭辞（`FxCookieNamePrefix`）が `__Host-` なら `Path=/`・`Secure`、`__Secure-` なら `Secure`**、それ以外は従来どおり（アプリのパス・要求のスキーム）。#831
net10.0 は、この Cookie を `IResponseCookies.Append` だけで書く。2026/12/18 までは拡張メソッド `CookieExtensions.Set` で書いており、先に `Delete`（`path=/`、`Secure` 無し）の行を送っていた（`__Host-` の名前ではブラウザがその行を捨てる。仮想パスの配備では、同じホストの別のアプリの `path=/` の同名の Cookie を消しうる）。`CookieExtensions.Set` 自体は変えていない
**約 4800 行と巨大**なので、変更は該当の `#region` に閉じる。

### 4.2 `StdMigration`（net10.0 のみ）

`MyHttpContext.Current` など、**`System.Web` の静的な書き方を ASP.NET Core に持ち込む**ための補助。
`HttpContext` / Cookie / Session に、`System.Web` に近い拡張メソッドを足す。

---

## 5. B 層（`BaseLogic`）

`DoBusinessLogic(parameterValue, iso)` が、**接続 → 前処理 → 業務処理 → コミット → 後処理、失敗ならロールバック**の型を固定する。
流れと例外ごとの振る舞いは [`Frameworks/ANALYSIS.md`](../../ANALYSIS.md) 3 節。

- **Dam は 2 通りで持つ。** 既定の 1 つ（`SetDam(dam)` / `GetDam()`）と、名前付きの複数（`SetDam(key, dam)` / `GetDam(key)`）。
  **コミット・ロールバック・切断は、両方のすべてに対して行う**
- `GetDam` と `ReturnValue` の setter は **`DoBusinessLogic` の中でしか使えない**（`WasCalledFromDoBusinessLogic`）。外で呼ぶと `FrameworkException`
- `TransactionControl` は `TCDefinition.xml` から、トランザクション パターン（接続文字列のキーと分離レベル）を引く
  （`GetTransactionPatterns` / `InitDam`）

---

## 6. D 層（`BaseDao`）

`BaseDam` を受け取り、`SetSqlByFile` / `SetSqlByCommand` / `SetParameter` / `ExecSelectFill_DT` / `ExecSelect_DR` /
`ExecSelectScalar` / `ExecInsUpDel_NonQuery` を **`protected`** で提供する。
UOC は `UOC_PreQuery` / `UOC_AfterQuery(sql)` / `UOC_AfterQuery(sql, ex)`。

**アプリは `BaseDao` を直接継承しない。** `MyBaseDao`（SQL ファイルのパス解決・SQLTRACE）か `CmnDao`（Dao を書かずに使う）を使う
（[`Business/ANALYSIS.md`](../Business/ANALYSIS.md)）。

---

## 7. メッセージ・共有情報・定数

| クラス | 読むもの | 設定キー |
|---|---|---|
| `GetMessage.GetMessageDescription(id[, culture])` | `MSGDefinition[_ja / _zh-CN].xml` | `FxXMLMSGDefinition`、`FxBusinessMessageCulture` |
| `GetSharedProperty.GetSharedPropertyValue(key)` | `SPDefinition.xml` | `FxXMLSPDefinition` |
| `TransactionControl` | `TCDefinition.xml` | `FxXMLTCDefinition` |

- 定義ファイルは**埋め込みリソース → 物理ファイル → 未設定なら空（OFF 扱い）**の順で探す
- `FxLiteral` は `Framework` の文字列定数（設定キー名を含む）。**新しい文字列リテラルはここに足す**
- `FxEnum` は列挙型（`TmProtocol` など）

---

## 8. 認証（`Authentication/`）

比較的新しく、直近も更新されている領域（#600〜#606）。

**要求の一覧**（OAuth 2.0・OIDC・SAML 2.0 などの仕様の MUST と、受け持つテスト）は [`Authentication/ANALYSIS.requirement.md`](Authentication/ANALYSIS.requirement.md)、
**脅威の一覧**（RFC 9700・OIDC Core 16・RFC 9449 11・SAML 2.0 と、定数時間の比べ方・乱数）は [`Authentication/ANALYSIS.threat.md`](Authentication/ANALYSIS.threat.md)（#756）。
どの外の出典（規格・RFC・論文・ツールの文書）を、どの一覧・テスト・CI で当てたかの**プラクティスの一覧**は [`Authentication/ANALYSIS.practice.md`](Authentication/ANALYSIS.practice.md)（#852。JOSE を含む）。

### 8.1 OAuth2 / OIDC

- `OAuth2AndOIDCClient` … Authorization Code / PKCE(S256) / Client Credentials / ROPC /
  Refresh / UserInfo / Revoke / Introspect / JWT Bearer / Device AuthZ / CIBA / Request Object / JWK Set。
  **すべて `static async Task<string>`（生の JSON を返す）**。`HttpClient` は `static` プロパティで差し替えられる
- **`OAuth2AndOIDCClient` は処理区分ごとに `partial` クラスのファイルへ分けている**（公開 API は 1 つの型のまま）。
  **区分は RFC の役割で切り、「FAPI」では切らない**（FAPI は PAR・JAR・private_key_jwt・mTLS・DPoP などの組み合わせ方の profile で、部品は FAPI 以外でも使う）

  | ファイル | 区分 | 中身 |
  |---|---|---|
  | `OAuth2AndOIDCClient.cs` | 共有基盤 | `HttpClient`・`SendAsync`、**クライアント認証 `SetClientAuthentication`**（PAR・CIBA・DPoP の Token 要求が共有する） |
  | `.Grants.cs` | 基本フロー | 認可コード（PKCE・FAPI1 の版を含む）・`PKCE_S256_CodeChallengeMethod`・Client Credentials・ROPC |
  | `.TokenManagement.cs` | トークン運用・管理 | Refresh・Revoke（RFC 7009）・Introspect（RFC 7662） |
  | `.OpenIDConnect.cs` | OIDC・メタデータ・鍵 | UserInfo・JWK Set・Discovery |
  | `.ExtensionGrants.cs` | 拡張グラント・分離フロー | JWT Bearer（RFC 7523）・Device AuthZ（RFC 8628）・CIBA |
  | `.AuthZRequest.cs` | 認可要求の保護 | Request Object の預け先（RFC 9101）・PAR（RFC 9126） |
  | `.DPoP.cs` | 送信者制約トークン | DPoP（RFC 9449） |
  | `.ClientRegistration.cs` | 動的クライアント登録 | DCR（RFC 7591 / 7592） |

  **新しい口は、区分の合うファイルに足す。** 置くのは **SP・RP（クライアント）側の処理が基本**で、IdP 側の処理（発行・口の実装）は置かない。
  **ただし、SP・RP 側の処理と対になる IdP 側の処理**（同じ形式を作る / 読む、署名する / 検証する）は、例外として含める（下の表）。
  **ログアウトは部品化を保留している**（Web Forms / MVC の SP・RP の口の共通化の観点から）。net48 の csproj は `Compile Include` を列挙しているので、ファイルを足したら並べること
- **公開情報（JWK Set・Discovery・SAML2 メタデータ）の取得は `GetStringAsync`（`internal`）に集めている。** 失敗しても例外にせず空文字を返す。
  `GetJwkSetAsync` と `GetDiscoveryDocumentAsync` はこれを呼ぶだけ（以前は `GetJwkSetAsync` を汎用の GET として代用していた）
- **認可コードを `private_key_jwt` で引き換え、PKCE も併せるなら、`GetAccessTokenByCodeWithPkceAsync` を使う**（#670）。
  アサーションの版（`GetAccessTokenByCodeAsync(uri, redirect_uri, code, assertion, authMethod)`）は `code_verifier` を送らず、
  `code_challenge` を付けて求めたコードを引き換えられない（RFC 7636 §4.5）。**名前を分けた**のは、(Uri, string × 4, AuthMethods) の版がすでに在り、
  引数の型の並びが同じ版を足せないため。`code_verifier`・`assertion` は必須で、`authMethod` は受けない（本文の形は `client_secret_jwt` でも同じ）
- **秘密で認証する PKCE の版（`code_verifier` を受ける `GetAccessTokenByCodeAsync`）は、秘密が在れば送る**（RFC 6749 §3.2.1。#758）。
  `client_secret_post` は本文、`client_secret_basic` はヘッダで、付け方は PKCE を使わない版と同じ `SetClientAuthentication`。
  秘密が空なら公開クライアントとして `client_id` だけを送る。**#758 の前は、秘密を渡しても送らず**（`client_secret_basic` は `ArgumentException`）、
  クライアント認証を確かめる OP（Keycloak など）に `invalid_client` で断られていた。MPAS は `token_endpoint_auth_method` を明示しないクライアントに PKCE だけの引き換えを許すので、MPAS 同士では気付けなかった
- **CIBA の Token 要求で `private_key_jwt` / `client_secret_jwt` / `tls_client_auth` を使うなら、`client_assertion` を受ける `GetAccessTokenByCibaAsync` を使う。**
  受けない既存の版は Basic / post だけで、それ以外は従来どおり `ArgumentException`
- **デバイス グラント（RFC 8628）で秘密を持つクライアントは、`authMethod` を受ける `DeviceAuthZRequestAsync`・`GetAccessTokenByDeviceAuthZAsync` を使う**（RFC 8628 3.1・3.4。#810）。
  付け方は CIBA・PAR と同じ `SetClientAuthentication` で、`client_id` は方式が要求するとき（`client_secret_post`・`tls_client_auth`）だけ本文に載せる。
  `authMethod` に既定値は無い。`client_id` だけを送る既存の版は、パブリック クライアントの版として残した（振る舞いは変えていない）。
  2026/12/17 までは、秘密を持つクライアントが部品で認証して送る口が無かった
- **各口（トークン要求・UserInfo・取り消し・イントロスペクション・PAR・JAR・CIBA・デバイス・DPoP・動的登録）は、送り先の URL が `https` でなければ、送らずに `ArgumentException` にする**
  （RFC 6749 10.3・10.4・10.8、RFC 6750 5.3、RFC 7009 2 など。#806）。**ループバックの `http`**（localhost・127.0.0.0/8・[::1]）は、開発と試験のために通す（`UriOperator.IsHttpsOrLoopback`。鍵の出どころの判定と同じ）。
  確かめるのは送信の共通の場所（`SendCoreAsync`）で、相対の URL は `HttpClient.BaseAddress` と合わせて見る。
  **TLS を前段で終える構成などで `http` の送り先にしか届かないなら、設定 `OAuth2AndOidcRequireHttps` を `false` にする**（無ければ `true`。それ以外の値は `FrameworkException`。net10.0 で構成を初期化していなければ `true`）。
  **汎用の `SendAsync` は確かめない**（利用者が組み立てた要求の中身を、部品は知らない）。
  2026/12/17 までは、`http` の URL にも資格情報・トークンを送っていた
- **鍵・メタデータの取得（`GetJwkSetAsync`・`GetDiscoveryDocumentAsync`・`GetRegistrationEndpointAsync`・`RemoteJwkSetStore`・`JwkSetStore`・`SAML2Metadata.GetAsync`）も、
  取得元の URL が `https`（かループバックの `http`）でなければ、取りに行かない**（OIDC Discovery 7.1・3、RFC 8414 2・6.1、SAML Metadata 4。#811）。
  確かめるのは取得の共通の場所（`GetStringAsync`。internal）で、判定と設定（`OAuth2AndOidcRequireHttps`）は上と同じ。
  **例外にはせず、取れなかったときと同じく空・`null` を返す**（取得の口の従来の約束）。そのため、`http` の取得元を設定した配備では、
  鍵が引けずに署名の検証に失敗する形で表れる。SAML2 のメタデータは、署名者の鍵を渡さない口（`GetAsync`・`Parse`）では署名を確かめないので、TLS が守りである（鍵を受ける口は #801）。
  2026/12/17 までは、`http` からも取っていた
- **鍵・メタデータの取得は、`HttpClient` がリダイレクトを辿った応答と、成功（2xx）でない応答を、本文を読まずに空にする**（`GetStringAsync`。#888）。
  辿ったかは、応答の `RequestMessage.RequestUri` が送った URL と違うかで見る（net48・net10.0 の `HttpClientHandler` は、辿った先の URL をここに書き戻す）。同じホストの中の転送も断る。
  **利用者の `HttpClient` の設定（`AllowAutoRedirect`）は変えない。** jwks_uri・discovery・メタデータの URL を移したときは、設定の URL を転送の後のものに直す。
  2026/12/31 までは、辿った先の本文も、エラーの本文もそのまま返していた
- **資格情報・トークンを送る各口（`SendCoreAsync`）は、`HttpClient` がリダイレクトを辿った応答を受けたら、`InvalidOperationException` にする**（#889。判定は上と同じ `IsRedirected`）。
  辿った先が作った応答（トークンの応答など）を、送り先の応答として使わないため。送るまでの例外（https でない送り先の `ArgumentException` など）は、従来どおり同期で投げる。
  **ただし、辿った時点で、要求の本文（`client_secret`・認可コード・リフレッシュ トークンなど）は辿った先へ送られている**（net48 は 307、net10.0 は 307・308 で本文を送り直す。`Authorization` ヘッダは外される。#889 で確かめた）。
  **送る前に防げるのは、`HttpClient` を作る利用者だけなので、`HttpClientHandler` の `AllowAutoRedirect` を `false` にして作る**（`new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })`。`OAuth2AndOIDCClient.HttpClient`・`RemoteJwkSetStore.HttpClient`・各口の引数の `HttpClient` のどれも）。
  サンプル（C#・VB）と基盤のサービス（WCFService）は、#889 でこの形にした。2026/12/31 までは、辿った応答もそのまま返していた
- **SAML2 のメタデータの署名を確かめる口（`SAML2Metadata.ParseSigned`・`GetSignedAsync`）を足した**（SAML Metadata 2.0 4.3.3.2。#801）。
  署名者の公開鍵（`RSA`）を、メタデータの外から受ける。**鍵を渡したら署名は必須**（署名を外した書き換えを通さない）。
  根の `EntityDescriptor` の `ID` を指す、根の直下の enveloped の署名だけを受け、変換は enveloped（必須。3.1.1）と Exclusive C14N だけ（3.1.4）。
  方式は rsa-sha256・384・512、鍵は 2048 ビット以上、DTD を処理しない（`SignedXml2.Verify`。#822・#828・#770）。空白は保って確かめる。
  キャッシュは URL と鍵の組ごとで、署名を確かめない `GetAsync` のキャッシュとは分ける。
  **鍵を受けない `GetAsync`・`Parse` は、従来どおり署名を見ない**（信頼の根拠が無いと確かめようが無い）。設定から鍵を読む口は足していない。
  `validUntil` の過ぎたメタデータは、署名が正しくても読まない（#802）
- **SAML2 の HTTP-Redirect Binding のメッセージ（`SAMLRequest`・`SAMLResponse`）は、展開した後の大きさに上限を持って展開する**（`SAML2Bindings.DecodeRedirect`。#863）。
  署名を確かめる前に展開するので、誰でも送れる要求で、小さなクエリから大きな XML を作らせることができた（DEFLATE はおよそ 1000 倍に縮める。展開の爆弾。CWE-409）。
  上限は、引数（`DecodeRedirect(queryString, maxInflatedSize)`）＞ 静的プロパティ `SAML2Bindings.MaxInflatedSize` ＞ 既定 `DefaultMaxInflatedSize`（256 KB）の順に決まる。
  超えたら `InvalidDataException`（読めないときと同じ）で、`VerifyResponseWithReason` は `Unreadable`、`VerifyRequest` は false、bool 版の `VerifyResponse` は例外になる。
  HTTP-POST Binding は展開しないので当たらない。展開は `DeflateCompression.Decompress(byte[], long)`（`Public.IO`）
- **SAML2 のメタデータ（`SAML2Metadata`）は、`validUntil`・`cacheDuration` に従って保持する**（SAML Metadata 2.0 4.3.1。#802）。
  `Parse` は、根の `EntityDescriptor` と `IDPSSODescriptor` の値を読み（早い方・短い方。`ValidUntil`・`CacheDuration`）、`validUntil` の過ぎたもの・値が読めないものは null にする。`cacheDuration` の月は 28 日、年は 365 日として数える（暦の長さを超えない）。
  `GetAsync` は、`CacheLifetime`・取得した時刻 ＋ `cacheDuration`・`validUntil` のうち最も早く来たときに取り直し、
  **取り直しに失敗したら、メタデータ自身の期限（`cacheDuration`・`validUntil` の早い方）までは前のものを使い、過ぎたら null を返す**。
  どちらの属性も無いメタデータ（根の要素には、どちらかが要る。2.3.2）は、従来どおり期限なく使い続ける（後方互換）。
  2026/12/17 までは、どちらも読まず、`CacheLifetime` だけで取り直し、取り直しに失敗したら期限なく使い続けていた
- **discovery から鍵を引く口（`RemoteJwkSetStore.GetJwkByDiscoveryAsync`・`ResolveJwksUriAsync`）は、discovery の URL が期待する Issuer から作った形でなければ、取りに行かない**（OIDC Discovery 4.3、RFC 8414 3.3・6.2。#812）。
  受ける形は、OIDC Discovery 4.1（Issuer の末尾の `/` を除き、後ろに `/.well-known/openid-configuration`）と、RFC 8414 3.1・5（ホストとパスの間に `/.well-known/oauth-authorization-server` か `/.well-known/openid-configuration`）。
  比べるのは `Uri.AbsoluteUri` どうしで、非 ASCII の文字は UTF-8 で % 符号化してから比べる（NFC と NFD は別の Issuer のまま）。
  **Issuer だけを受ける口（`GetJwkByIssuerAsync`・`ResolveJwksUriByIssuerAsync`・`DiscoveryUrlOfIssuer`）を足した**（URL と Issuer の食い違いが起きない。パスを持つ Issuer にも使える）。
  登録の口は、`issuer` を照合する `GetRegistrationEndpointByIssuerAsync` を足し、照合しない `GetRegistrationEndpointAsync` を `[Obsolete]` にした（振る舞いは変えていない）。
  仕様の外の場所に discovery を置く相手には、jwks_uri を直に受ける `GetJwkAsync(jwkSetUrl, kid)`（設定 `SpRp_JwkSetUri`）を使う。
  2026/12/17 までは、URL と Issuer の組を見ず、返った `issuer` だけを照合していた
- `OAuth2AndOIDCConst` / `OAuth2AndOIDCEnum` / `OAuth2AndOIDCParams` / `CmnClientParams` / `CmnServerParams`（#634）
- `JwkSetStore` … JWK Set のキャッシュ（**設定の `SpRp_JwkSetUri` 1 本**＝この配備が信頼する認可サーバ。改名前の `JwkSetUri` は読まない。#666）

**#634 で、汎用認証サイト（MPAS）から次を移した**（どれも追加で、既存のシグネチャは変えていない）。

| クラス | 何をするか | 使う側 |
|---|---|---|
| `DPoPProof` | **DPoP の証明（RFC 9449）を作る・検証する**。`VerifyForResource` は `ath` と `cnf.jkt` も照合する | クライアント / AS / RS |
| `OAuth2AndOIDCClient` | `HttpClient` の get・`SendAsync`（H-1）、**`SendWithDPoPAsync`**（`DPoP-Nonce` を覚え、`use_dpop_nonce` なら 1 回だけ送り直す）・`TokenRequestWithDPoPAsync`・`GetUserInfoAsync`（DPoP 版）、**DCR**（`GetRegistrationEndpointAsync`・`RegisterClientAsync`・`Read` / `Update` / `DeleteClientRegistrationAsync`） | クライアント |
| `RemoteJwkSetStore` | **相手の `jwks_uri`（discovery）から `kid` で鍵を引く**。URL ごとのキャッシュ、取得の下限（既定 1 分）と同時 1 本、**同期の経路は `PickJwksFromCache` で待たない**（背景で補充）。**取りに行く `HttpClient` は、静的な `HttpClient` プロパティで差し替えられる**（既定は null＝共有の `OAuth2AndOIDCClient.HttpClient`。プロセス全体に効き、jwks_uri・discovery の両方に掛かる。#707） | RP / AS |
| `SAML2Metadata` | **相手のメタデータを読む**（`entityID` を必ず照合。署名鍵は複数） | SP |
| `SAML2Attributes` | **`AttributeStatement` を書く（IdP）・読む（SP）**。メアド・利用者名・`email_verified` の別名を吸収 | IdP / SP |
| `SAML2Client.VerifyResponseWithReason` / `SAML2VerifyResult` | **落ちた理由を返す**応答の検証（鍵は複数を順に試す） | SP |
| `OAuth2AndOIDCSpec` | 仕様が決めている小物（`error` → HTTP ステータス、`response_type` の正規化、`prompt` の集合、`max_age`、認可応答の URL（`iss` を付ける）、空白区切り、`client_assertion` と `assertion` の両受け） | AS / RS |
| `AuthenticationHeader` | `DPoP` スキームの読み書き（`GetAccessToken` はスキームも返す）、`WWW-Authenticate` の組み立て、**Basic を復号前後のどちらでも照合する版**（H-3） | AS / RS |

- **`response_type`・`prompt`・PKCE のメソッド名は、大文字小文字を区別する**（RFC 6749 1.9・OIDC Core 3.1.2.1・RFC 7636 6.2.1。#643）。
  2026/10/30 までは、小文字にしてから比べていた（`CODE`・`NONE`・`s256` を受けていた）。MPAS から移したときの扱いである
- **Basic の資格情報は、最初の `:` で分ける**（`password` は `:` を含みうる。RFC 7617 2。#643）。
  2026/10/30 までは、3 つ以上に分かれると `false` だった
- **Basic の復号前の値での照合（H-3）は、4.0 で既定ではやめる予定である**（RFC 6749 2.3.1 に合わせる。#643）。
  3.3 では振る舞いを変えず、**`out bool usedRawValue` を受ける版**を足した（復号前の値で通ったときだけ `true`）。
  利用側は、これでログを出すなどして、**符号化しないクライアント（#592 より前の Open棟梁 など）を見つけて直す**

**SP・RP 側と対になる IdP 側の処理**（#634 の続き。例外として同じ所に置く）。どれも、配備の決めは引数で受ける
（自分の値と鍵を設定から読む版もある。下の `CmnServerParams`）。

| 置き場 | IdP 側の処理 | 対になる SP・RP 側の処理 | 呼び出し側に残す決め |
|---|---|---|---|
| `SAML2Client.VerifyRequest` | 要求の検証（Issuer から鍵を選ぶ版と、鍵を固定で渡す版） | `SAML2Client.VerifyResponse` | 鍵をどこから引くか。**鍵が無い SP をどう扱うか**（部品は通さない）。ACS URL の登録値との照合 |
| `SAML2Client.CreateRedirectResponse` / `CreatePostResponse` | 応答の作成・署名（成功のときだけ Assertion。属性も足せる）。**エラーの応答には、2 段目の状態コード（`SAML2Enum.SecondLevelStatusCode`。`NoPassive` など）を入れ子で書ける**（SAML Core 2.0 §3.2.2.2。最上位は `Success`・`Requester`・`Responder`・`VersionMismatch` だけで、`SAML2Enum.StatusCode` の `AuthnFailed`・`UnknownPrincipal` は `[Obsolete]`。#794） | `SAML2Client.CreateRedirectRequest` / `CreatePostRequest2` | 返す先（事前登録の ACS URL）・NameID（PPID など）・出す属性・Binding・鍵 |
| `SAML2Bindings.CreateMetadata` | メタデータを作る。**根の `EntityDescriptor` に `cacheDuration`（既定 `PT1H`）を入れる**（SAML Metadata 2.0 2.3.2：`validUntil` か `cacheDuration` が要る。2026/12/13 まではどちらも無かった。#793） | `SAML2Metadata.Parse`（`cacheDuration` は読まず、`SAML2Metadata.CacheLifetime`（既定 1 時間）で保持する） | `cacheDuration` の長さ（受ける版。鍵の入れ替えの間は短くするとよい） |
| `SAML2Bindings.AppendSigningCertificates` | メタデータに署名用の証明書を書き足す（鍵の入れ替え中に新旧を並べる） | `SAML2Metadata.GetSigningKeys`（複数を読む） | どの証明書を並べるか |
| `ResponseObject.Create` | JARM の ResponseObject を作る | `ResponseObject.Verify` | 鍵（alg・kid）・有効期限 |
| `OAuth2AndOIDCSpec.VerifyPkce` | PKCE の検証 | `OAuth2AndOIDCClient.PKCE_S256_CodeChallengeMethod` | `plain` を受けるか |
| `JwkSetDocument` | 自分の JWK Set を出す（ファイルの変更を検知して読み直す。ETag） | `RemoteJwkSetStore`（相手の JWK Set を読む） | `Cache-Control` の秒数・304 の返し方 |

**移していないもの**（対にはなるが、汎用の部分を切り出せない、または保留）:
id_token / access_token の発行（汎用認証サイトの作り（access_token からの作り替え・利用者ストア・鍵の表）と絡み合っている）、
logout_token（ログアウトは保留）、DCR・Discovery・PAR などの受け口（配備の決めそのもの）。

**配備ごとの決めは持ち込んでいない**（MPAS 側に残る）。`jti` の使い回しを拒む台帳（`DPoPProof.CreateProofId` は鍵だけ作る）、
`nonce` の作り方、`htu` の期待値の決め方（**要求の `Host` を信じず設定から作る**）、どの口で `cnf.jkt` / `dpop_jkt` を見るか、
DCR の口の認可、クライアント登録の持ち方。

- **`DPoPProof.Verify` の `htu` は、RFC 3986 の正規化の後に完全一致で比べる**（RFC 9449 4.3。#642）。
  **末尾の `/` と、パスの大文字小文字は区別する。** 2026/10/30 までは、どちらも区別せずに比べていた。
  設定から作る `htu` の期待値は、**クライアントが使う URL（ディスカバリで広告した値）と同じ書き方にする**
- **`DPoPProof.Verify` は、`jwk` の RSA の鍵が 2048 ビットより短ければ断る**（RFC 7518 3.3・3.5。`JwsFactory.HasAcceptableKeyLength`。#749）。
  鍵を選ぶのはクライアントなので、検証する側で見る。2026/12/07 までは長さを見ていなかった（短い鍵の証明も、署名が合えば通っていた）
- **JWT の署名の検証も、RSA の検証鍵が 2048 ビットより短ければ通さない**（RFC 7518 3.3・3.5。#754）。外すスイッチは無い。
  `CmnJwtToken.Verify`（kid で JWK Set から引いた鍵。`IdToken.Verify` などが使う）・`JwtAssertion.VerifyByRsa`（新旧。JWK を受ける `Verify` も通る）・
  `RequestObject.Verify`（`RSAParameters` の新旧。JWK を受ける版も通る）。**`JWS` を受ける版は、鍵を見られないので見ない**（`VerifyCiba` は ES256 だけ）。
  証明書（`RsaCerFilePath`）を使う経路も見ない（配備で設定した鍵のため）。2026/12/07 までは、どの口も長さを見ていなかった

- **`OAuth2AndOIDCConst.UrnCnfJktClaim` は `urn:oauth:claim:cnf:jkt`**（`UrnCnfX5tClaim` と同じ組み立て）。
  MPAS の `Const.UrnCnfJktClaim`（`urn:oauth:cnf:jkt`）とは値が違う。プロセスの外に出ない値だが、置き換えるときは揃えること
- **`DPoPProof.Create` は、署名器の `alg` が非対称の署名（RS*・PS*・ES*）でなければ `ArgumentException`**（RFC 9449 4.2 の MUST NOT。#807）。
  `publicJwk` の種類（`kty`・`crv`）が `alg` と合わない・署名器の鍵と組でない（作った証明を `publicJwk` で検証し直す）ものも断る。
  2026/12/15 までは、HS256 などの署名器でも証明を作り、受ける側の `Verify` が断っていた
- **`DPoPProof.Create` は、受け取った署名器の `JWSHeader` の `typ`・`jwk` を、作る間だけ書き換えて `finally` で戻す。このため、署名器を並行して使わない**
  （署名器（`JWS`）はスレッドセーフでない。鍵のオブジェクトを使い回す。`Public.Security` の `ANALYSIS.md` 4 節。#839）。並行して証明を作るなら、署名器を要求ごとに作る
  （サンプルの `SpRp_MVC` は、秘密鍵の JWK だけを共有し、署名器は要求ごとに作る。#839）。
  #837 で、ヘッダを書き換えずにその呼び出しだけに値を渡す口（`JWS.Create(payload, typ, cty, jwk)`）で作るようにしたが、この前提の上では要らないので、#840 で取り下げた（リリースの前）
- `DPoPProof.Create` は `iat` を**数値**で入れる（`CmnJwtToken.CreateIatClaim` は文字列を返すので使わない）。`Verify` は文字列の `iat` を断る。
  **小数の `iat` は受ける**（RFC 7519 2 の NumericDate。#647。2026/11/05 までは整数でなければ断っていた）
- `SendWithDPoPAsync` の `DPoP-Nonce` の記憶は `static`（オリジンごと）で、プロセス全体に効く
- **`SendWithDPoPAsync` は、リソースの 401 のチャレンジ（`WWW-Authenticate`）を認証パラメタとして読み、方式が `DPoP` で `error` が `use_dpop_nonce` のときだけ送り直す**（RFC 9449 7.1・RFC 9110 11.2。#808）。
  ほかのパラメタは無視し、読めないチャレンジでは送り直さない。2026/12/17 までは、パラメタを読まずに `use_dpop_nonce` の文字を探していたので、
  `error` 以外のパラメタ（`error_description` など）の値に在っても、ほかの方式（`Bearer`）のチャレンジでも送り直していた

**`CmnClientParams`（`SpRp_*`）と `SpRp_JwkSetUri` は、クライアント役が読む設定である**（#602）。

| キー | フレームワークでの意味 |
|---|---|
| `SpRp_Issuer` / `SpRp_*Uri` / `SpRp_*CerFilePath` / `SpRp_JwkSetUri` | **相手（OP / IdP）の値**（Issuer・エンドポイント・検証用の公開鍵・JWK Set の URL） |
| `SpRp_DiscoveryUri` / `SpRp_Saml2MetadataUri` / `SpRp_Saml2EntityId` | **相手（OP / IdP）の値**（Discovery・SAML2 メタデータの所在、期待する entityID）。#634 で追加 |
| `SpRp_Saml2AcsUri` | **自分の ACS の URL**（SAML2 の Recipient と、署名した応答の Destination（#792）に照合する。`SpRp_Saml2SpEntityId` が空なら Audience にも照合する（従来）。空なら照合しない）。#634 で追加 |
| `SpRp_Saml2SpEntityId` | **自分（SP）の entityID**（SAML2 の Audience に照合する。SAML Profiles 4.1.4.2。**空なら、従来どおり Audience を `SpRp_Saml2AcsUri` と照合する**）。要求の Issuer と同じ値にする。#693 で追加 |
| `SpRp_*PfxFilePath` / `SpRp_*PfxPassword` | **クライアント自身の鍵**（要求の署名・JWE の復号） |
| `JwkSetFilePath` | **認可サーバ自身の JWK Set**（`CmnJwtToken.Verify` の分岐にも使われる） |

**改名した設定キーがある**（#666）。プロパティ名（`CmnClientParams.Isser`・`OAuth2AndOIDCParams.JwkSetUri`・`RequestObjectRegUri`・`AuthRequestPushUri`）は変えていない。

| 新しい名前 | 改名前の名前 | 改名前の名前を | 理由 |
|---|---|---|---|
| `SpRp_Issuer` | `SpRp_Isser` | **読み続ける**（期限は決めていない。表は `CmnClientParams.RenamedKeys`） | 綴りの誤り（2017 年の `OAuth2AndOidcIsser` からの名前） |
| `SpRp_JwkSetUri` | `JwkSetUri` | **読まない** | 相手（OP）の値なので、ほかの相手の値（`SpRp_*`）に揃えた |
| `SpRp_RequestObjectRegUri` | `RequestObjectRegUri` | **読まない** | 同上（Request Object を預ける口の URL。フレームワークは読まない） |
| `SpRp_AuthRequestPushUri` | `AuthRequestPushUri` | **読まない** | 同上（PAR の口の URL。フレームワークは読まない） |

**URL の 3 つは、改名前の名前を読まない。** 改名前の名前は、汎用認証サイトが**認可サーバ自身の口のパス**として使っている。
汎用認証サイトには、自分に送る自己テストのクライアントがあり、**1 つの環境にサーバとクライアントが共存しうる。**
読み替えると、クライアント役の値にサーバのパスが黙って入り、下の警告の関数も誤って検出する。

- **改名前の名前（`JwkSetUri` など）をクライアント役の値として書いていた配備は、新しい名前に書き換える。** 書き換えないと値は空になる
  （`JwkSetStore` は空の JWK Set を持ち、`kid` での検証は鍵が無く失敗する。通してしまう側には倒れない）
- **サーバの値は、アプリの設定で読む**（汎用認証サイトは `Config`。OpenTouryoProject/MultiPurposeAuthSite#339）
- **自己テスト**（同じ環境で、自分に送るクライアント）は例外として、サーバの値をそのまま使ってよい
- **本物のクライアント**（サンプルなど、別の配備で動くもの）は、`SpRp_*` の値を使う

`SpRp_Issuer` の読み方：

- **新しい名前を優先する。** 新しい名前が空（null・空文字）のときだけ、改名前の名前を読む
- **警告はフレームワークでは出さない。** アプリが起動時に次を呼び、ログに出す（汎用認証サイトの `Config.OldKeysStillUsed` と同じ分担）。どちらも名前だけを返し、値は返さない

  | 関数 | 返すもの |
  |---|---|
  | `CmnClientParams.OldKeysStillUsed()` | 改名前の名前だけが設定されているもの（動くが、書き換えを促す） |
  | `CmnClientParams.RenamedKeysInConflict()` | 新旧の両方に違う値があるもの（**使われるのは新しい名前の値**。書き間違いか、移行の途中） |

- **環境変数で上書きしている配備は、変数の名前も合わせる**（13_CONFIGURATION.md 4 節）。設定ファイルだけを新しい名前にすると、改名前の名前の環境変数は読まれなくなる（`RenamedKeysInConflict` に出る）
- Golden の設定（`Tests/Golden/TestCode`）は、改名前の名前のまま残している（改名前の名前を読めることの確かめを兼ねる）

**#634 の部品は、相手の値を引数で受ける版が基本である。** 設定を読む版（引数の少ない版）は、**相手が 1 つの配備**のための便宜で、
次の表のキーを読む。**キーが空なら何もせずに null（検証は `NoKey`）を返す**（通信もしない）。相手が複数なら、引数で受ける版を使う。

| 設定を読む版 | 読むキー |
|---|---|
| `RemoteJwkSetStore.GetJwkAsync(kid)` | `SpRp_JwkSetUri` |
| `RemoteJwkSetStore.GetJwkByDiscoveryAsync(kid)` | `SpRp_DiscoveryUri`・`SpRp_Issuer` |
| `SAML2Metadata.GetAsync()` | `SpRp_Saml2MetadataUri`・`SpRp_Saml2EntityId` |
| `SAML2Client.VerifyResponseWithReason(queryString, samlResponse, expectedInResponseTo, relayState, expectedRelayState)` | `SpRp_RsaCerFilePath`・`SpRp_Saml2EntityId`・`SpRp_Saml2SpEntityId`（#693）・`SpRp_Saml2AcsUri` |

**配布している設定ファイル（サンプルの `appsettings.json` / `app.config`）には、これらのキーを書いていない**（どのサンプルもこの口を使っていないため）。使うアプリが足すこと。
調整値（取り直しの下限・DPoP の `iat` の窓・メタデータのキャッシュの期間）は設定にしていない。引数か static プロパティで変える。

**認可サーバを作るアプリが、`SpRp_*` を「自分の値」（自分の Issuer・`/jwkcerts` の口・署名鍵の対）として
流用すると、同じ配備でクライアント役を兼ねたときに、相手の値を置けなくなる。**
サーバ役の値は、`SpRp_*` とは別のキーに置く。上の IdP 側の処理が読むキーは、次の `CmnServerParams` にまとめた。

**`CmnServerParams` は、IdP / 認可サーバ自身の値である**（#634）。**キー名は汎用認証サイトの設定と同じ**（`SpRp_` を付けない）で、
汎用認証サイトの設定がそのまま効く。読むのは、上の IdP 側の処理の**設定を読む版（引数の少ない版）だけ**で、引数で受ける版は設定を読まない。

| 設定を読む版 | 読むキー | 無いとき |
|---|---|---|
| `ResponseObject.Create(responseParams, aud, expires)` | `IssuerId`・`RsaPfxFilePath`・`RsaPfxPassword`（RS256。`kid` はその鍵の JWK の `kid`） | `FrameworkException` |
| `SAML2Client.CreateRedirectResponse` / `CreatePostResponse`（issuer・有効期間・鍵を受けない版） | `IssuerId`・`Saml2AssertionExpireTimeSpanFromMinutes`（分）・`RsaPfxFilePath`・`RsaPfxPassword` | `FrameworkException`（**有効期間を、id_token の期間などで黙って補わない**） |
| `OAuth2AndOIDCSpec.VerifyPkce(method, challenge, verifier, out usedS256)` | `RequirePkceS256`（`true` なら S256 だけ） | `plain` も受ける。`true` / `false` 以外は `FrameworkException` |
| `SAML2Bindings.AppendSigningCertificates(metadata)` | `PreviousSigningCerFilePaths`（*.cer。空白・カンマ・タブ区切り） | 何も足さない。**読めないファイルは飛ばす**（汎用認証サイトの従来の扱い。並べた本数は戻り値で分かる） |

`JwkSetDocument.Get(out etag)` は、従来からの `JwkSetFilePath`（`OAuth2AndOIDCParams`）を読む。
これらのキーも、配布している設定ファイルには書いていない。

### 8.2 トークンの検証

型: `CmnJwtToken` `AccessToken` `IdToken` `JwtAssertion` `RequestObject` `ResponseObject` `ClaimsInRO`。

- `CmnJwtToken.Verify` の検証鍵は、`OAuth2AndOIDCParams.JwkSetFilePath` の有無（＝自分が認可サーバか）で選ぶ
- **`CmnJwtToken.Verify`（`jwe` を渡さない版。`IdToken`・`AccessToken`・`ResponseObject` の `Verify` が通る）は、設定の秘密鍵（`SpRp_RsaPfxFilePath`）で、
  `CmnJwtToken.DecryptionAlg`（既定 RSA-OAEP）の JWE だけを復号する**（RFC 8725 3.1・3.2。#819）。
  **2026/12/15 までは、ヘッダの `alg` で RSA-OAEP・RSA1_5 のどちらも受けていた。** RSA1_5 の JWE を受けるなら `DecryptionAlg` を RSA1_5 にする（そのときは RSA-OAEP を受けない。
  両方を受けるなら、鍵を分けて `jwe` を渡す）。プロセス全体に効く
- **`CmnJwtToken.Verify` が確かめるのは署名（JWE なら復号も）だけで、`exp`・`iss`・`aud` などのクレームは見ない**（#786）。
  クレームまで確かめるなら、`IdToken`・`AccessToken`・`ResponseObject` の `Verify` を使う
- **認可サーバ兼クライアントで相手（OP）の `id_token` を検証するなら、
  `IdToken.Verify` の `jws` / `iss` / `aud` を受けるオーバーロードを使う**（#601）。`ResponseObject.Verify`・`AccessToken.Verify` にも同じ形の版がある。
  **この版で見ないのは `iss`・`aud` の設定だけで、`jws` が null なら、鍵は設定から選ぶ**（#786）。
  `aud` は文字列か文字列の配列だけを受け、それ以外（オブジェクト・数値）は例外にせず `false`（RFC 7519 4.1.3。#786）。
  **`IdToken.Verify` は、`aud` の値がすべて自分（渡した `aud`・設定を読む版は `OAuth2AndOidcClientID` / `OAuth2AndOidcClientIDs`）でなければ断る**
  （信頼しない相手が配列に並んだ ID トークン。OpenID Connect Core 1.0 3.1.3.7 の 3。2026/12/17 までは含めば通していた。#804）。
  `ResponseObject`・`AccessToken` は、従来どおり含めば通す（JARM 2.4・RFC 9068 4 は含むことを求める）
- 設定で判定する既存の版（`IdToken` / `ResponseObject`）も、**`JwkSetFilePath` の有無によらず `aud` を確認する**
  （`OAuth2AndOidcClientID` / `OAuth2AndOidcClientIDs` のいずれかを含むこと。#603。`IdToken` は、値がすべてそのいずれかであること。#804）。
  **認可サーバ兼クライアントの自己テストでは、テスト用クライアントの `client_id` を `OAuth2AndOidcClientIDs` に並べる。**
  鍵の選び方（`JwkSetFilePath` の有無）は変えていない
- **`IdToken.Verify` は、`at_hash`・`c_hash`・`s_hash` を在るときだけ照合し、無ければ通す**（部品は応答の形を知らないため）。
  **必須にするなら、`HashClaimType requiredHashes` を受ける版を使う**（#734。設定で判定する版・`jws` / `iss` / `aud` を受ける版の両方にある）。
  必須にしたものが無ければ `false`、照合の元（`access_token`・`code`・`state`）が空なら `ArgumentException`（呼び出し側の誤り）、
  定義に無いビットは `ArgumentOutOfRangeException`（黙って無視すると、必須のつもりが効かないため）。
  目安は、`id_token token` と `code id_token token` の `at_hash`（OIDC Core 3.2.2.10・3.3.2.11）、`code id_token` と `code id_token token` の
  `c_hash`（3.3.2.11）、FAPI 1.0 Advanced で ID トークンを detached signature に使うときの `s_hash`（5.2.3.1 の 4）。
  Code Flow（トークン エンドポイントから受ける）の `at_hash` は任意（3.1.3.6）。`HashClaimType` に `[Flags]` を付けた（値は変えていない）
- **`IdToken.Verify` は、`at_hash`・`c_hash`・`s_hash` を、署名を確かめた JWS の `alg` のハッシュで照合する**（OIDC Core 3.2.2.9・3.3.2.10、FAPI 1.0 Advanced 5.1.1。#730）。
  256 は SHA-256、384 は SHA-384、512 は SHA-512（RFC 7518 3.1）。JWE なら中の JWS の `alg`。
  2026/12/01 まで SHA-256 で固定で、`jws` を受ける版では RS384・ES512 などの正しいハッシュが一致しなかった。
  **逆に、`alg` が 256 以外なのに SHA-256 で求めたハッシュ（仕様に合わない OP）は、通らなくなった。** `jws` を渡さない版は RS256・ES256 だけを受けるので、結果は変わらない。
  発行する側・自前で照合する側は、`alg` を受ける `IdToken.CreateHash(input, alg)`・`VerifyHash(input, hash, alg)` を使う
  （扱わない `alg`（`none`・`EdDSA` など）は `ArgumentException`）。`alg` を受けない版は SHA-256 のまま
- **`ResponseObject.Verify` は、`error` の応答も `iss`・`aud`・`exp` を確認する**（JARM 2.1・2.4。#644）。
  2026/10/30 までは、`error` の応答は署名だけを確かめて `true` を返していた。
  **認可サーバ側は、`error` の応答にも `iss`・`aud`・`exp` を入れること**（`ResponseObject.Create` は入れる）。
  入れない認可サーバの `error` の応答は、`false`（検証の失敗）として届く。署名が正しければ、`false` でも `jobj` は返る（検証されていない値）
- **`ResponseObject.Create` は、`expires_in` を JSON の数値で入れる**（JARM 2.1。#797）。0 以上の整数の文字列でなければ `ArgumentException`。
  2026/12/17 までは文字列（`"3600"`）で入れていた。受ける側は、`(string)jobj["expires_in"]` で読めば以前と同じ値になる。
  ほかの数値の（拡張の）パラメタは、値の型を持つ版（`Dictionary<string, object>`。値は string・null・整数だけ）で入れる。
  **第 1 引数に `null` のリテラルを書くと、2 つの版を区別できず、コンパイル エラーになる**（型を付けて `(Dictionary<string, string>)null` と書く）
- **`RequestObject.CreateCiba` は、`exp`・`iat`・`nbf` を JSON の数値で入れる**（RFC 7519 4.1.4〜4.1.6・CIBA Core 7.1.1。#809）。
  引数の `exp`・`nbf`（`string`）は 0 以上の整数の文字列でなければ `ArgumentException`（`CmnJwtToken.CreateExpClaim`・`CreateIatClaim` の値は通る）。
  2026/12/17 までは文字列（`"exp":"1797223605"`）で入れていた。`requested_expiry` は、従来どおり文字列で入れる（CIBA Core 7.1.1 は、どちらでもよい）
- **`AccessToken.Verify` の設定を読む版は、設定の `client_id`（`OAuth2AndOidcClientID` / `OAuth2AndOidcClientIDs`）が在れば、
  `aud` がそのいずれかを含むことを確かめる**（#655。`IdToken` の設定を読む版（#603）と同じ `VerifyAudByClientIDs`）。
  基盤の Web API（`MyBaseAsyncApiController`・`FxController`・`WCFTCPSvcForFx`）は、この版を使う。
  **リソース サーバは、受け付けるクライアントの `client_id` を `OAuth2AndOidcClientIDs` に並べる。**
  **どちらも設定されていなければ、従来どおり `aud` を確かめない**（壊さないため。**4.0 で、設定が無いときも断る既定に変える予定**）。
  2026/11/05 までは、設定によらず `aud` を確かめていなかった（Keycloak 互換。Keycloak は Audience mapper で `aud` を付ける）。
  **移行のときに当たりやすいこと：**
  - **`OAuth2AndOidcClientID`（単数。クライアントとして自分の `client_id` を持つキー）を設定しているだけでも、確かめるようになる。**
    クライアント兼 Web API の配備では、ほかのクライアント向けのトークンや、`aud` が自分の `client_id` でないトークン
    （リソース サーバの識別子が入る RFC 9068 の形式など）は 401 になる。受けるなら、その `client_id` を `OAuth2AndOidcClientIDs` に並べる
  - 基盤の `ServiceInterface`（ASPNETWebService・WCFService）の `app.config` には、既に `OAuth2AndOidcClientIDs` が入っている。
    **ここに並べた `client_id` 以外は断る**（サンプルの ASPNETWebService と同じ 5 件にした）
  - **空白・空文字だけの値は、設定が無いのと同じ**に扱う。**`OAuth2AndOidcClientIDs` が文字列の配列として読めなければ、すべて断る**（例外にしない。net48 は JSON が壊れているとき、net10.0 は要素がオブジェクト・配列のときと、配列でなく 1 つの値のとき。net10.0 の構成のバインドは、形が違っても例外にせず要素を飛ばすので、形を先に見る）
  - **`aud` は文字列か、文字列の配列に限る**（数値・オブジェクト・文字列でない要素は `false`）。`IdToken`・`ResponseObject` の
    設定を読む版も同じ判定（`VerifyAudByClientIDs`）なので、同じく変わる（以前は数値を文字列に変えて照合し、オブジェクトは例外だった）
  - **リソースごとの分離にはならない。** 判定は「並べた `client_id` のいずれか向けか」なので、同じクライアント向けのトークンは、
    そのクライアントを並べた別の Web API でも通る。分けるなら、リソース サーバの識別子を `aud` に入れる認可サーバと、`auds` を受ける版を使う
  - 既定では `typ` を見ないので、同じ発行者が出した ID トークン（`aud` が並べた `client_id`）も通る。**設定 `OAuth2AndOidcRequireAtJwt` を `true` にすれば断る**（下の `typ` の項）
  **`aud` を別の値で確かめるなら `jws` / `iss` / `auds`（期待する `aud` の集合）を受ける版を使う。**
  `aud` に `client_id` が入る形式では、受け付けるクライアントの `client_id` の一覧を渡す
- **`IdToken`・`AccessToken`・`ResponseObject` の `Verify` は、`nbf` が在れば確かめる**（RFC 7519 4.1.5。#803）。
  `JwtAssertion`・`RequestObject` と同じく `CmnJwtToken.VerifyNbfClaimWithClockSkew` で、未来の側を `ClockSkewSeconds`（既定 10 秒）まで許す。
  読めない値（文字列・JSON の `null`）は断り、無ければ見ない。どの版（設定を読む版・`jws` を受ける版）も、JARM の error の応答も同じ。
  **2026/12/15 までは `nbf` を読まず、先の時刻の `nbf` も通していた。** 時計が許容幅を越えて進んでいる OP・認可サーバのトークンは、断られるようになった
- **`exp`・`nbf`・`iat`（NumericDate）は、小数・指数表記でも読む**（RFC 7519 2。#647）。
  読み方は `CmnJwtToken.TryReadNumericDate` の 1 か所（`decimal`・`CultureInfo.InvariantCulture`）。
  **小数はそのまま、いまの時刻（整数の秒）と比べる**ので、切り捨て・切り上げてから比べるのと同じ結果になり、有効期間は広がらない。
  **小数の double は 17 桁（`G17`）で字面にしてから読む**（net48 の既定の書式は 15 桁で、10 桁の秒だと小数が丸まり、
  `exp` が最大 1 秒長く通るため。net48 と net10.0 で結果を揃える）。
  **`long` の範囲を超える値は読めない**（以前の `long.Parse` が受けなかった範囲。極端に遠い未来の `exp` を通さない）。
  **`exp` と同じ秒は通す**（従来どおり。RFC 7519 4.1.4 の「`exp` 以後は受けない」より 1 秒緩い）。
  **数値の文字列も、従来どおり読む**（`CreateExpClaim` などが文字列を返すため。DPoP の `iat` だけは数値に限る）。
  **無い・読めない値は、例外にせず検証の失敗（`false`）**。2026/11/05 までは、`IdToken`・`AccessToken`・`JwtAssertion` の `Verify`
  と `CmnJwtToken.VerifyExp`・`VerifyNbf` が、`long.Parse` の例外を投げていた（`ResponseObject.Verify` は #644 で先に `false` にしていた）。
  **JWT のペイロード（JToken）を持つ呼び出し側は、公開した `TryReadNumericDate`・`VerifyExpClaim`・`VerifyNbfClaim` を使う**（#661）。
  文字列に直して `VerifyExp`・`VerifyNbf` に渡さない。`ToString()` はカルチャに依存し、たとえば de-DE では小数が `1000,5` になって読めない。
  `VerifyNbfClaim` は**無い `nbf` も `false`** なので、`nbf` を任意とするなら、先に null を見る。
- **JWT のペイロードと Basic の資格情報は UTF-8 で読む**（#732）。2026/12/01 まで、`CmnJwtToken.Verify`（JWS / JWE を受ける版）のペイロードと
  `AuthenticationHeader.GetCredentials` の Basic の資格情報を us_ascii で読み、ASCII 以外の文字は 1 バイトごとに `?` に潰れていた
  （**バイト数が同じで中身の違う値が、同じ値として照合された**。名前などのクレームも化けた）。
  JWT は RFC 7519 7.2 の 10、`ReadPayloadObject`・`JwtAssertion` と同じ読み方。**Basic は、正しくない UTF-8 を資格情報の無い要求にする**
  （置き換え文字 U+FFFD に潰して照合しない。RFC 7617 2.1 の charset に許される値は UTF-8 だけ）。
  **UTF-8 でない文字コード（Latin-1・Shift_JIS など）で ASCII 以外の値を送るクライアントは、以前は `?` に潰れた値で通りえたが、断られるようになった**。JWT は、署名を確かめた後の値なので、置き換える読み方のまま
- **外から来た要求のクレームを取り出すなら `CmnJwtToken.TryGetStringClaim` を使う**（#662）。無い・読めないクレームは
  `invalid_request`（CIBA Core 13）で返し、例外にしない。文字列・数値・真偽値は文字列で返し（数値はカルチャに依らない字面。
  CIBA の `requested_expiry` は文字列でも数値でも来る）、オブジェクト・配列・日付は読めないもの、**明示的な `null` は無いのと同じ**。
  **`CheckClaims` は `[Obsolete]`（警告）にした**（無いクレームを `server_error` で返すため）。振る舞いは、値がオブジェクト・配列のとき
  **例外（`ArgumentException`）にせず `false`（`server_error`）にした**ことだけを変えた。
  **日付の形の文字列に注意する。** 既定の `JObject.Parse` は `"2026-01-01T00:00:00Z"` のような文字列を日付に変え、元の字面を戻せないので、
  `TryGetStringClaim` は読めないもの（`invalid_request`）にする。**ペイロードは `DateParseHandling.None` で読んでおく**
- **`RequestObject.Verify`・`VerifyCiba` は、署名に加えて必須のクレームと `exp`・`nbf` を確かめる**（#653）。
  2026/11/05 までは、署名が正しければクレームによらず `true` を返していた（「必須項目の不足」の分岐も `true`）。
  **必須の範囲は仕様に合わせた。** `Verify` は `iss`・`aud`・`response_type`・`client_id`・`scope`（**`state`・`nonce` は必須にしない**。
  `Create` も空なら入れない）で、`exp`・`nbf` は在れば確かめる。`VerifyCiba` は `aud`・`iss`・`exp`・`iat`・`nbf`・`jti`・`scope`
  （CIBA Core 7.1.1・7.1）と、**ヒント（`login_hint_token`・`id_token_hint`・`login_hint`）がちょうど 1 つ**。
  **`client_notification_token`・`binding_message` は必須にしない**（Ping・Push のときだけ必須／任意）。
  **既存の版は `aud` の値を照合しない**（期待する値を受けないため）。**既存の版は `[Obsolete]`（警告。CS0618）にした**
  （`aud` を見なければ、同じクライアントが別の宛先に向けて署名したものも通るため。RFC 9101 10.8）。振る舞いは変えていない。
  **照合するなら、期待する `aud` を受ける版**（`Verify(ro, aud, out iss, key)`・`VerifyCiba(ro, aud, out iss, key)`）**を使う**（#653 ph2）。
  完全一致（大文字・小文字を区別）で、配列ならそれを含むこと。期待する値は、RFC 9101 4・CIBA Core 7.1.1 では
  **認可サーバ（OP）の issuer**（エンドポイントの URL ではない）。null・空を渡すと `ArgumentNullException`。
  **正規化はしない**（末尾のスラッシュの有無も別物）ので、**メタデータ（RFC 8414・Discovery）の `issuer` の文字列をそのまま渡す**。
  配列に文字列でない要素があれば、期待する値を含んでいても `false`（ph1 から同じ）
  **欠けている・読めない・期限の過ぎたものは `false`**（例外にしない）。受け入れる範囲が狭まるので、利用側は E2E で確かめる。
  **移行のときに当たりやすいのは次の 2 つ。** `Verify` で **`client_id` が新たに必須**になった（以前は見ていなかったので、
  `client_id` を入れない要求オブジェクトは断られる。`Create` は入れる）。**時計のずれは、未来の `nbf`・`iat` だけ `CmnJwtToken.ClockSkewSeconds`（既定 10 秒）まで許す**（#689。`exp` は許さない）ので、
  CIBA ではクライアントの時計が 10 秒より進んでいると `nbf` で断られる。
  **日付の形の文字列のクレーム**（`"2026-11-05T00:00:00Z"` など）は、日付に変えずに文字列として読む（`DateParseHandling.None`）
- **クライアントの照合は、`clientId` を受ける版で行う**（#780）。`Verify(ro, aud, clientId, out iss, jws)` は**ペイロードの `client_id`**、
  `VerifyCiba(ro, aud, clientId, out iss, jws)` は **`iss`** を、`clientId` と完全一致（大文字・小文字を区別）で照合する。
  `Verify` に渡すのは**認可要求のパラメタの `client_id`**（RFC 9101 6.3 : 同じでなければならない）、
  `VerifyCiba` に渡すのは**認証したクライアントの `client_id`**（CIBA Core 7.1.1 : `iss` は `client_id`。ペイロードに `client_id` のクレームは無い）。
  **`Verify` は `iss` を照合しない**（RFC 9101 4 で `iss` は SHOULD。OpenID Connect Core 1.0 6.1 は、RP 以外が署名したなら違ってよいとする）。
  **`clientId` を受けない版は、照合しない**（`client_id`・`iss` は在ることだけを見る。呼び出し側が照合する）。振る舞いは変えていない。
  `RSAParameters`・`ECParameters` の鍵なら、`new JWS_RS256_Param(rsaPublicKey)`・`new JWS_ES256_Param(ecPublicKey, false)` で検証鍵を作って渡す
  （`JWS` を受ける版は RSA の鍵の長さを見ないので、`JwsFactory.HasAcceptableKeyLength` で確かめてから渡す。#754）。
- **`RequestObject.Create` で `exp`・`nbf` を入れるなら、有効期間（`TimeSpan`）を受ける版を使う**（#660）。
  `nbf`・`iat` に今の時刻（UTC）、`exp` に `nbf` + 有効期間を、**JSON の数値**で入れる（RFC 7519 2。`CreateCiba` も 2026/12/17 から数値。#809）。
  FAPI（1.0 Advanced 5.2.3-11・14）はクライアントに `exp`・`nbf` を求めるので、**受けない版で作った要求オブジェクトは、
  FAPI の認可サーバに断られる。** 受けない版は従来どおりどれも入れない（振る舞いは変えていない）。
  **有効期間の上限は見ない**（FAPI の 60 分は呼び出し側が守る）。1 秒未満は `ArgumentOutOfRangeException`。
  **`nbf` は今の時刻ちょうどで、時計のずれの余裕を取らない**ので、認可サーバの時計が遅れていて許容幅なしで確かめる相手には、
  `nbf` で断られうる（この基盤の `Verify` は、10 秒先までの `nbf` を受ける。#689）
- **`JwtAssertion` は、期待する `iss`・`aud` を受ける版**（`Verify(jwt, iss, auds, out sub, out scopes, out jobj, key)`・
  `VerifyByRsa`・`VerifyByECDsa`）**を使う**（RFC 7523 3。#654）。`iss` の一致、`sub` が在ること、`aud`、`exp`、在れば `nbf` を確かめる。
  **`aud` は唯一の値**（文字列か、要素 1 つの配列）で、それが `auds` のいずれかと一致すること（完全一致で正規化しない）。
  ほかの値も並べた `aud` は断る（別の用途の JWT を流用される攻撃（audience injection）への対策。
  **RFC 10070 4（2026/11 発行。RFC 7523 を更新し、3 の 3 を置き換えた）：クライアント認証の JWT は、issuer を唯一の audience としなければ、認可サーバは断らなければならない**。
  置き換えられた RFC 7523 3 の 3 は、自分を含めば受けるとしていた）。**要素 2 つ以上の配列の `aud` は、issuer を含んでも受けない**（唯一の値ではないため。#697 で、受けないことに決めた）。
  要素 1 つの配列は、その値を唯一の値として受ける（RFC 10070 は配列の形に触れていない。この実装の判断）。
  **`auds` には認可サーバの issuer だけを渡すのを推奨する**（クライアント認証では、トークン エンドポイントの URL を audience にしてはならない。RFC 10070 4。
  並べるのは、それを `aud` にする旧いクライアントとの互換（RFC 10070 6）か、認可グラントに使うとき（issuer かトークン エンドポイントの URL）のためだけにする）。
  認可グラント（JWT Bearer）の JWT は、RFC 10070 4 が配列を断ることを求めていないが、この版は用途を問わず唯一の値に限る。
  **`sub` が `client_id` と一致するかは見ない**（クライアント認証なら `client_id`、認可グラントなら利用者。2 の A・B）。
  **クライアント認証に使うなら、`out sub` が `iss` と一致することを、呼び出し側で必ず照合する**（照合しないと、別の `sub` の JWT が通る）。
  **`jti` の使い回しも見ない**（呼び出し側の台帳で行う）。**形の壊れた入力も、例外にせず `false`**（`RequestObject` も同じ。`CmnJwtToken.TryVerifySignature`）。
  **受けない版（`iss`・`aud` を `out` で返すだけ）は `[Obsolete]`（警告）にした**（振る舞いは変えていない。`aud` が配列だと例外になる）。
  **`Create` は `sub`（= `iss`）を入れる**ようにした（2026/11/05 まで入れていなかった。RFC 7523 3 の 2 で必須）
- **署名の alg を選ぶなら、検証鍵（`JWS`）を受ける版を使う**（#664）。`RequestObject.Verify(ro, aud, out iss, jws)`・
  `VerifyCiba(ro, aud, out iss, jws)`・`JwtAssertion.Verify(jwt, iss, auds, out sub, out scopes, out jobj, jws)`。
  ほかの版は、`RequestObject.Verify` が RS256、`VerifyCiba` が ES256、`JwtAssertion` が JWK の `kty` で RS256 か ES256 に決まる。
  FAPI 1.0 Advanced 8.6 は PS256 か ES256 を使うとする（RS256 は使わないほうがよい）。確認するクレームは、ほかの版と同じ。
  **ヘッダの `alg` が、渡した鍵の `alg`（`JWS.JWSHeader.alg`）と違えば `false`**（大文字・小文字を区別する。RFC 8725 3.1。
  `CmnJwtToken.TryVerifySignature` で見るので、照合しない `JWS` の派生を渡されても通さない）。
  **受ける `alg` は呼び出し側が決める**（クライアントの登録など）。**ヘッダの `alg` を読んで鍵を作ると、照合の意味が無くなる。**
  JWK からなら `JwsFactory.CreateFromJwk(alg, jwk)` で作る。鍵の型は制限しない（`client_secret_jwt` なら `JWS_HS256` など。OIDC Core 9）ので、
  **クライアントの登録どおりの型の鍵だけを渡す**（公開鍵の値を HS* の鍵に使うと、alg の取り違えになる。RFC 8725 3.1 : 鍵は 1 つの alg だけで使う）。
  **鍵の引数に `null` のリテラルを書くと、JWK（`string`）の版と区別できず、コンパイル エラーになる**（`(JWS)null` と書けば `ArgumentNullException`）
- **`AccessToken.Verify` は、既定では `typ`（`at+jwt`）を確かめない**（`at+jwt` を付けない認可サーバのトークンを受けている利用者がいるため。#805）。
  RFC 9068 4 のとおり確かめるなら、`jws` / `iss` / `auds` を受ける版は `requireAtJwt` に `true` を渡し、
  設定を読む版（基盤の Web API）は設定 `OAuth2AndOidcRequireAtJwt` を `true` にする（無ければ `false`。`true` / `false` 以外は `FrameworkException`）。
  確かめると、同じ発行者の ID トークン（`typ` が `JWT`）・`typ` の無いトークンを断る（RFC 8725 2.8・3.11 の取り違え）。
  汎用認証サイトは `at+jwt` を付けて発行するので、それだけを受けるリソース サーバは `true` にできる。
  照合は `JWS.HasTyp`（[`Public/Security/ANALYSIS.md`](../Public/Security/ANALYSIS.md) 4.1 節）。
  **JWE（Nested JWT）なら、外側の JWE のヘッダではなく、復号して署名を確かめた中の JWS のヘッダの `typ` を見る**（#825）。
  外側のヘッダは署名で守られておらず、資源サーバの公開鍵で誰でも暗号化できるので、外側の `typ` では取り違えを防げない（RFC 8725 3.11）。
  **2026/12/19 までは外側のヘッダだけを見て、中の JWS の `typ` を見ていなかった。** 中に `at+jwt` を付けず外側にだけ付ける認可サーバの暗号化したトークンは、確かめるときに断られるようになった（汎用認証サイトは中の JWS に付ける）
- **アクセス トークンは、`AccessTokenVerifyResult` を返す `AccessToken.Verify` で確かめる**（#825 で `VerifyForResource` として足し、配布の前に #851 で `Verify` のオーバーロードに戻した）。
  **`bool` を返す 3 つの版（引数 5・8・9）は `[Obsolete]`**（トークンの種類を見分けないので、クライアントだけのトークンの `sub` を利用者と取り違える。RFC 9700 4.15.1。#851）。
  | 版 | 鍵・`iss`・`aud`・`typ` | 失効 |
  |---|---|---|
  | `Verify(at, classifyKind)`（設定を読む） | **設定 `OAuth2AndOidcTrustedIssuers` が在れば、それだけ**（下の組の一覧の版と同じ。#855）。無ければ `bool` を返す設定の版と同じ設定（鍵は設定から選ぶ。8.1 節。`iss` は `SpRp_Issuer`、`aud` は `OAuth2AndOidcClientID(s)`（無ければ見ない）、`typ` は `OAuth2AndOidcRequireAtJwt`。**非推奨で、4.0 で外す（#865）**） | 見ない |
  | `Verify(at, trustedIssuers, classifyKind, isRevoked)`（組の一覧を受ける。#855） | トークンの `iss` で組（`TrustedIssuer`）を 1 つ選び、その組の `jwks_uri` の鍵・`audiences`・`RequireAtJwt` だけ | `isRevoked` |
  | `Verify(at, jws, iss, auds, classifyKind, isRevoked, requireAtJwt)`（引数で受ける） | 受けた値だけ（`null`・空は `ArgumentNullException`。11 節の 6） | `isRevoked` |
  - **複数の認可サーバのトークンを受ける資源サーバは、組の一覧の版か、設定 `OAuth2AndOidcTrustedIssuers` を使う**（#855）。
    組は `iss`・鍵を引く `jwks_uri`・期待する `aud` の一覧・`typ`（`at+jwt`）を求めるかで、**`aud` はトークンの `iss` で選んだ組の値だけで照合する**
    （認可サーバ A のクライアントの値を、B のトークンが名乗っても通さない。RFC 7519 4.1.3）。署名の前の `iss` で組を選び、署名の後にもう一度照合する。
    JWE なら、復号した中の JWS の `iss` で選ぶ。一覧に無い `iss` は `InvalidIssuer`（鍵を取りに行かない）。`kid` の無いトークン・`https`（かループバックの `http`）でない `jwks_uri` は `InvalidSignature`（設定の鍵・証明書へ倒さない）。
    鍵は `RemoteJwkSetStore` で `kid` から引き、`RS256`・`ES256` だけ（RSA は 2048 ビット以上）。
    設定の値は、net10.0 は `appSettings` の下に配列で、net48 は JSON の文字列で書く（`issuer`・`jwks_uri`・`audiences`・`require_at_jwt`。`require_at_jwt` が無ければ `OAuth2AndOidcRequireAtJwt`）。
    **形が誤っていれば（知らない名前・`issuer` の重なりを含む）、どのトークンも `InvalidIssuer`**（確かめない側に倒さない）。
    **設定が在れば、アクセス トークンの確かめには、クライアントの設定 `SpRp_Issuer`・`SpRp_JwkSetUri` と `OAuth2AndOidcClientID(s)` を使わない**（ID トークン・JARM の確かめは変わらない）。
    無いときの今の経路（`VerifyByClientSettings`）は、4.0 で外す（#865。コードに印を付けた）。`bool` を返す設定の版（`[Obsolete]`）は、新しい設定を読まない
  **引数の数を 2・7 にしたのは、`bool` を返す版（5・8・9）と重ねないため**（組の一覧の版は 4）。同じ数だと、`OpenTouryo.Public.Security` を参照しない呼び出し側が、
  既存の版を呼ぶだけで CS0012 でビルドできなくなる（C# は、引数の数の合う候補の型をすべて解決する。省略できる引数も候補に入る）。
  **公開の口にオーバーロードを足すなら、既存の版と同じ引数の数で、呼び出し側が参照していないかもしれないアセンブリの型を使わない**（11 節の 6）。
  **引数で受ける版は、`typ`（`at+jwt`）を確かめるかを必ず渡す**（RFC 9068 4。`at+jwt` を付けない認可サーバなら `false`）。設定を読む版は、設定に従う（無ければ見ない。従来どおり）。
  確かめる順は `typ`・署名・`iss`・`exp`・`nbf`・`aud`・失効で、**落ちた理由（`Reason`）**を返す（RFC 6750 3.1 の `invalid_token` を返すため。理由を相手に返すかは使う側が決める）。
  **使ってよいかは `IsValid` だけで判断する。** 断ったときは `Reason` のほかの値（`Subject`・`Payload` など）を入れない。
  引数で受ける版の署名の検証鍵は渡した `jws` だけを使い、`null` は `ArgumentNullException`（設定へ倒さない。11 節の 6）。鍵を入れ替える配備では、呼び出し側が `kid`（`JwtReader.TryReadKid`）で選んでから渡す（設定を読む版は、`kid` で `SpRp_JwkSetUri` から引く）。
  JWE（Nested JWT）の復号は、`bool` を返す版と同じく設定の秘密鍵で行い、**`typ` は、復号して署名を確かめた中の JWS のヘッダで見る**（外側のヘッダは見ない。上の `typ` の項）。
  **`exp` には時計のずれの許容幅を掛けない**（`nbf` だけ `CmnJwtToken.ClockSkewSeconds`。上の NumericDate の項）。
  - **トークンの種類（`Kind`：`User`・`Client`・`Unknown`）は、呼び出し側が渡す関数（`classifyKind`）で見分ける**（RFC 9700 4.15.1）。
    見分け方は認可サーバの約束なので、**部品は `sub` から推測しない**（クライアントだけのトークンの `sub` はクライアントを表す。RFC 9068 2.2。
    `sub` を利用者の ID と取り違えると、利用者を装える。MultiPurposeAuthSite#544）。関数を渡さなければ `Unknown`。
    **利用者として扱うのは `Kind == User` のときだけにする**（`Unknown` を利用者として扱わない）。
    見分ける関数は、部品が 2 つの形を作る（どちらも、認可サーバがクライアントだけのトークンに必ず印を書く、という約束に依る）。
    | 作る口 | 見分け方 | 当たる認可サーバ |
    |---|---|---|
    | `AccessToken.KindByBooleanClaim(claim)` | JSON の `true` なら `Client`、`false` か無ければ `User`、ほかの型は `Unknown` | 汎用認証サイト（`urn:mpas:client_token`） |
    | `AccessToken.KindByPresenceClaim(claim)` | 在れば（値によらず）`Client`、無ければ `User` | Keycloak（`client_credentials` のトークンにだけ `client_id` を書く。#846 の E2E で確かめた） |
    | `AccessToken.KindByRule(rule)` | 規則の文字列 `BooleanClaim:<claim>`・`PresenceClaim:<claim>` から上の 2 つを作る（`null`・空は `null`、形が違えば `ArgumentException`） | |
    | `AccessToken.KindByRule()` | 設定 `OAuth2AndOidcTokenKindRule` の規則で作る（無ければ `null`、形が違えば `FrameworkException`。`OAuth2AndOIDCParams.TokenKindRule`） | 基盤の Web API が使う |
  - **失効（取り消し・ログアウト）は、呼び出し側が渡す関数（`isRevoked`）で確かめる。** ほかの確かめがすべて通った後にだけ呼ぶ（台帳を引く回数を減らすため）
  - `Scopes` は、空白区切りの `scope`（RFC 9068 2.2.3）と、配列の `scopes`（汎用認証サイト）の和。`CnfX5tS256`・`CnfJkt` は、`cnf` の値を返すだけで、
    提示された証明書・DPoP の証明との照合はしない（mTLS は TLS の層の値を持つ呼び出し側、DPoP は `DPoPProof.VerifyForResource` が行う）
  - **`AccessTokenVerifyResult.ToClaims()` は、確かめた結果から、`ClaimsPrincipal` に積むクレームの一覧を作る**（#854。基盤の Web API の親クラスから取り出した）。
    順は `ClaimTypes.Name`（`sub`。**`Kind` が `Client` なら入れない**。`Unknown` は後方互換で入れる）・`ClaimTypes.Role`（`roles` を `,` で連ねる）・`UrnScopesClaim`（`Scopes` を `,` で連ねる）・
    `UrnAudienceClaim`（`aud` の `JToken.ToString()`。配列なら JSON の文字列）・`UrnTokenKindClaim`（`Kind` の名前）・`UrnClientIdClaim`（在れば）。
    送信元など、要求から取る値は入れない（呼び出し側が後ろに足す。基盤の Web API は `IpAddress`）。**`IsValid` が `false` なら `InvalidOperationException`**（確かめていない値からクレームを作らせない）。
    `Kind` が `Client` でないのに `sub` が無ければ `ArgumentNullException`（基盤の Web API は未認証として扱う。取り出す前と同じ）
  - `bool` を返す既存の版の振る舞いは変えていない（#825 の時点。範囲の読み方は、下の #838 で揃えた。#851 で `[Obsolete]` にしたが、振る舞いは同じ。消すのは 4.0）
- **`bool` を返す従来の `AccessToken.Verify` も、範囲（`out scopes`）を、空白区切りの `scope`（RFC 9068 2.2.3）と配列の `scopes`（汎用認証サイト）の和で返す**（重なりを除く。
  結果を返す `Verify` の `Scopes` と同じ。読み方は private の `ReadScopes` 1 つ。#838）。`roles`・`scopes` は、文字列の配列のときだけ、その文字列の要素を読む（配列でない値は空）。
  **2026/12/19 までは `scopes` だけを読み**、`scope` しか持たないトークン（Keycloak・MultiPurposeAuthSite#589 の後の汎用認証サイト）では範囲が空だった。
  範囲で認可している Web API（`MyBaseAsyncApiController`・`MyBaseAsyncApiControllerCore` が `UrnScopesClaim` に積む値を使うもの）では、通る要求が増えうる。
  また、配列でない `roles`・`scopes` では例外になりえた（今は空にして、ほかの確かめどおりに結果を返す）

### 8.3 SAML2

`SAML2Client`（`CreateRedirectRequest` / `CreatePostRequest2` / `VerifyResponse`）、`SAML2Bindings` `SAML2Const` `SAML2Enum` `SAML2Params`。
XML 署名は `Public.Security` の `SignedXml2`（正規化は Exclusive C14N。#763）。

- **RSA の鍵が 2048 ビットより短ければ、署名を作る口（`EncodeAndSignRedirect`・`EncodeAndSignPost`・`CreateAssertion`）は `ArgumentException`、
  検証する口（`VerifyRedirect`（RSA・`DigitalSign` の両方）・`VerifyPost`）は `false`**（NIST SP 800-131A Rev. 2 3 節 Table 2。#828）。
  検証を例外にしないのは、`VerifyResponseWithReason` が複数の鍵（メタデータの署名の鍵）を順に試すため（短い鍵は飛ばして次の鍵で確かめる）。
  `DigitalSign` の EC・DSA の鍵は見ない
- **POST の XML 署名も、受ける署名の方式を、Redirect の `SigAlg` と同じ許可リスト（`sigAlgs`。既定は `rsa-sha256`・`384`・`512`）で限る**
  （`VerifyPost`。`SAML2Client.VerifyResponseWithReason`・`VerifyRequest`・`VerifyResponse` も通す。#822）。
  **`Reference` の `DigestMethod` も、許した方式のハッシュだけを受ける**（`rsa-sha1` を並べたときだけ `sha1`）。
  2026/12/16 までは、POST の署名は方式を限らず、`rsa-sha1`・`sha1` も受けていた。**SHA-1 で署名する IdP・SP と連携するなら、`sigAlgs` に `SAML2Const.RSAwithSHA1` を並べる**
- **`CreateAssertion` の有効期間（`expiresFromSecond`。`SAML2Client` の応答を作る版の `expiresInSeconds`）は 1 秒以上**。1 秒未満（0・端数・負・NaN）は `ArgumentOutOfRangeException`
  （SAML Core 2.0 §2.5.1.2：`NotBefore` は `NotOnOrAfter` より前。時刻は秒で切り捨てて書く。#800）。2026/12/16 までは、同じ時刻・逆の Assertion を作っていた。
  設定を読む版（`Saml2AssertionExpireTimeSpanFromMinutes`）は、1 秒（1/60 分）未満を `FrameworkException`（設定の誤り。以前は 0 以下だけを断っていた）
- **Assertion の `AuthnInstant` に、利用者を認証した時刻を渡せる版を足した**（SAML Core 2.0 2.7.2。#824）。
  `SAML2Bindings.CreateAssertion`（Audience を受ける版の隣。`…, audience, DateTime authnInstant, out id, rsa`）と、
  `SAML2Client.CreatePostResponse`（鍵・Audience・2 段目の状態コードを受ける版の隣。`…, attributes, DateTime authnInstant, rsa`）。
  **受けない版は、従来どおり `AuthnInstant` に今の時刻（`IssueInstant` と同じ）を入れる**ので、IdP のセッションが古くても、SP には「今、認証した」と伝わる。
  SP が認証の古さで再認証を求める（OIDC の `auth_time`・`max_age` に当たる判定）なら、この版で IdP のセッションを作った時刻を渡す。
  `Local` は UTC に直し、`Unspecified` は UTC として扱う。**今より後の時刻は `ArgumentOutOfRangeException`**（エラーの応答は Assertion を作らないので見ない）。
  既定値付きの引数ではなく版を足したのは、受けない版に対してビルドした DLL を壊さないため（#823 と同じ）

- **IdP 側の要求の検証（`VerifyByXPath` の Request）は、`NameIDPolicy` を任意とする**（無いか 1 つ。SAML 2.0 Core 3.4.1。#763）。
  以前は必須で、`NameIDPolicy` を付けない SP（`ITfoxtec.Identity.Saml2` の既定など）の要求を、署名が正しくても断っていた。
  無いときは `GetNameIDPolicyFormatInRequest` が空を返し、NameID の形式は IdP が決める（MPAS は Unspecified）

**`SAML2Client` は処理区分ごとに `partial` クラスのファイルへ分けている**（公開 API は 1 つの型のまま）。
各ファイルの Region は「**設定を読む版 → 引数で受ける版 → private**」の順に並べる。

| ファイル | 区分 |
|---|---|
| `SAML2Client.cs` | 要求の作成（SP → IdP。`CreateRedirectRequest` / `CreatePostRequest2`。`CreatePostRequest` は Obsolete。#785） |
| `SAML2Client.VerifyResponse.cs` | 応答の検証（bool を返す従来の版）。**`[Obsolete]`（警告）**：Issuer・Audience・Recipient・InResponseTo を照合しないため、照合する `VerifyResponseWithReason` を使う。振る舞いは変えていない |
| `SAML2Client.VerifyResponseWithReason.cs` | 応答の検証（理由を返す版。#634。結果は `SAML2VerifyResult`） |
| `SAML2Client.VerifyRequest.cs` | 要求の検証（**IdP 側**。SP → IdP。#634） |
| `SAML2Client.CreateResponse.cs` | 応答の作成（**IdP 側**。IdP → SP。Redirect / POST。#634） |

IdP 側の 2 つは、SP 側の処理と対になるので、例外として同じクラスに置いている（`SAML2Bindings` と同じ扱い）。

**`SAML2Bindings` も、処理区分（共通・SP 側・IdP 側）ごとに `partial` クラスのファイルへ分けている。**
SAML の署名・検証は SP と IdP の双方が使うため、**IdP 側の処理も、例外として同じクラスに置いている**
（MPAS からの移行は SP・RP 側が基本だが、この様に双方が使う処理は移行の対象に含める）。

| ファイル | 区分 |
|---|---|
| `SAML2Bindings.cs` | 共通（`CreateNamespaceManager`・`GetIdIn*`・スキーマ検証） |
| `SAML2Bindings.Encoding.cs` | 共通（符号化・署名 / 復号・検証。HTTP-Redirect / HTTP-POST） |
| `SAML2Bindings.SP.cs` | SP 側（`CreateRequest`、応答を読む `Get*InResponse` / `Get*InAssertion`） |
| `SAML2Bindings.IdP.cs` | IdP 側（`CreateResponse` / `CreateAssertion` / `CreateMetadata`、要求を読む `Get*InRequest`） |

- XML の名前（XPath・要素名・属性名・接頭辞）と ID の接頭辞（`s2`）は `SAML2Const` に寄せてある。
  **ID は `s2` ＋暗号論的な乱数 160 ビットの 16 進の小文字（40 文字。`SAML2Bindings.NewId`）**（SAML Core 2.0 §1.3.4。2026/12/16 までは `Guid`（乱数 122 ビット、32 文字）。#799）
  **テンプレートの置換キー（`{ID}` など）は、`SAML2Const` のテンプレートと対の局所的な名前なので、直書きのまま**にしている
- **呼び出し側の値（issuer・entityID・URL・証明書など）は、テンプレートの置換では入れない。** 空にして読み込んだ後に DOM の API で入れる
  （特殊な文字もエスケープされる）。応答（`CreateResponse`・`CreateAssertion`）は #700、要求（`CreateRequest`）とメタデータ（`CreateMetadata`）は #787 で揃えた。
  置換で入れるのは、`SAML2Const` の定数・列挙の値・生成した ID と日時だけ
- **XSD による検証は無い。** 構造は `VerifyByXPath` で確かめる。書きかけの `VerifyByXsd`（private。引数が逆で、呼ばれていない）は #787 で消した
- **`CreateMetadata` は `WantAuthnRequestsSigned` を `true` で固定している**（引数で選べない）。
  SP と IdP の双方が使う処理を移行するときに、合わせて扱う

| 何の鍵 | 既定（引数の少ない版が読む設定） | 相手ごとに替えるなら |
|---|---|---|
| `VerifyResponse` の検証用証明書 | `CmnClientParams.RsaCerFilePath`（配備に 1 本） | `cerFilePath` を受けるオーバーロード（#600）。**null・空は受けない** |
| 要求（`AuthnRequest`）の署名鍵 | `CmnClientParams.RsaPfxFilePath`（配備に 1 本） | `CreateRedirectRequest` は `digitalSign`、`CreatePostRequest`・`CreatePostRequest2` は `rsa` を受けるオーバーロード（#606・#785）。**null は受けない** |

- **設定を読むのは、鍵を受けない版（引数の少ない版）だけである。** そこで設定から鍵を作り、鍵を受ける版へ渡す
- **鍵を受ける版は、null・空を `ArgumentNullException` にする。** 設定へは倒さない。
  `SAML2Bindings.EncodeAndSign*` は `null` なら**署名しない**ので、素通しにすると**黙って無署名の要求を出す**ことになるため。
  （#600 / #606 の時点では「null・空なら設定の鍵」だった。リリース前に、オーバーロードの形へ揃えた）
- #606 の引数は `out id` の手前に置く
- **HTTP-POST の要求は `CreatePostRequest2` で作る**（#785）。`CreatePostRequest`（4 つ）は `relayState` を受けるが使わないので、
  **4 つとも `[Obsolete]`（警告）にし、4.0 で消す**（振る舞いは変えていない。Destination を受ける 2 つは `CreatePostRequest2` に渡すだけ）。
  HTTP-POST Binding では、RelayState は SAMLRequest とは別のフォームの hidden の項目で送る（SAML 2.0 Bindings 3.5.4）ので、
  戻り値は SAMLRequest の値だけで、RelayState は呼び出し側がフォームに入れる。RelayState は XML 署名で守られないので、
  80 バイト以下にし、改ざんされていないことをチェックサムや推測できない値などで確かめる（3.5.3）。
  対になる `CreatePostResponse` も `relayState` を受けない。Redirect（`CreateRedirectRequest`）は、RelayState をクエリ文字列に入れて署名する（3.4.4.1）。
  **同じ名前にしなかったのは**、`relayState` を外すと、公開済みの `CreatePostRequest(…, iss, acs, relayState, out id)` と引数の型の並びが同じになり、宣言できないため
- **要求に `ForceAuthn="true"` を付けられる版を足した**（SAML Core 3.4.1。#823）。`CreateRedirectRequest`（Destination を受ける 2 つ）と `CreatePostRequest2`（2 つ）の、
  `out id` の後ろに `bool forceAuthn` を受ける版（設定の鍵の Redirect は、その後ろに `hashAlgorithmName` の既定値付きの引数）。
  true なら、IdP に前の認証（セッション）に頼らず利用者を認証し直させる（ID 連携で、RP が OIDC の `prompt=login`・`max_age` を求めたときに、上流へ伝える）。
  false と、受けない版は入れない（従来どおり）。低水準の `SAML2Bindings.CreateRequest` にも、`forceAuthn` を受ける版を足した。
  **既定値付きの引数にしなかったのは**、受けない版に対してビルドした DLL を壊さないため（次の項目と同じ）。`IsPassive` は、使う人が出たら足す
- 省略可能な引数ではなくオーバーロードにしたのは、既存の版のシグネチャを変えると、
  **ビルド済みの呼び出し元が `MissingMethodException` で落ちる**ため
- Redirect の `SigAlg` は、`EncodeAndSignRedirect` に渡した `DigitalSign` のアルゴリズムで書く
  （既定の SHA256 なら `rsa-sha256`。#604 まで `rsa-sha1` 固定だった）
- **RSA-PSS・ECDSA も、RFC 9231 の URI で書く**（`sha256-rsa-MGF1`・`ecdsa-sha256` など。2.3.10・2.3.6。#643）。
  **決められないアルゴリズム（RSA-PSS の SHA1 など）は `ArgumentException`**。2026/10/30 までは、どちらも `rsa-sha1` と書いていた。
  **RSA-PSS・ECDSA で署名し、`DigitalSign` 版の `VerifyRedirect` で受けている相手とは、版を揃える**（古い版の `rsa-sha1` は照合で落ちる）

**仕様どおりの IdP・SP と通るための版がある**（#693。Keycloak で確かめた）。**従来の版の振る舞いは変えていない。**

| 何を | 従来の版 | 足した版 |
|---|---|---|
| 要求（`AuthnRequest`）の `Destination` | **入れない**（`CreateRedirectRequest` / `CreatePostRequest` の 4 つ。**`[Obsolete]`（警告）**） | `destination`（送り先。IdP の SSO の口）を受ける版（POST は、#785 で `CreatePostRequest2` に替えた）。**null・空は `ArgumentNullException`**（要求は必ず署名するので。SAML Bindings 3.4.5.2・3.5.5.2：署名した要求には `Destination` が要る）。`SAML2Bindings.CreateRequest` にも受ける版 |
| SP：応答の `Audience` の照合 | **ACS URL と照合する**（最初の `Audience`） | `expectedSpEntityId` を受ける `VerifyResponseWithReason`（10 引数。`sigAlgs` も省略できない。従来の版の呼び出しと区別するため）。**Audience を entityID と完全一致で比べる**（SAML Profiles 4.1.4.2）。null・空なら従来の照合。設定を読む版は `SpRp_Saml2SpEntityId` |
| IdP：応答の `Audience` | **ACS URL を入れる** | `audience`（SP の entityID）を受ける `CreateRedirectResponse` / `CreatePostResponse`（鍵を受ける版）と `SAML2Bindings.CreateAssertion`。**値は要素の値として入れる**（特殊な文字もエスケープされる） |

- **汎用認証サイト（MPAS）は、MultiPurposeAuthSite#389 から、Audience に SP の entityID（要求の `Issuer`）を入れ、要求の `Destination` も照合する（#392）。** そのため、MPAS と組む SP は、`SpRp_Saml2SpEntityId` に entityID を入れる（空のままだと `AudienceMismatch` で断る）。Samples4SpRp のサンプルは、既定値を入れてある
- **Web SSO の応答は、HTTP-POST（`CreatePostResponse`）で返す。** SAML Profiles §4.1.2 の手順 5 は、`<Response>` を HTTP-Redirect Binding で返すことを禁じる。`CreateRedirectResponse` は互換のために残している（振る舞いは変えていない。remarks に書いた）。**SP は、要求の `ProtocolBinding` に HTTP-POST を入れ（要求そのものは Redirect で送ってよい）、ACS で POST を受ける。**MPAS は、MultiPurposeAuthSite#445 から、要求の `ProtocolBinding` によらず POST だけで返す。WebApp のサンプルは #737 から、POST を求め、ACS で POST と GET の両方を受ける
- **要求に `Destination` を足しても、従来の IdP の側（`VerifyRequest`）は断らない**（要素の有無しか見ない）。**IdP の側で `Destination` を確かめることはしていない**（今の SP を断ることになるため。別に扱う）
- **構造の確かめ（`SAML2Bindings.VerifyByXPath`）は、`Audience` をちょうど 1 つに限っている**（以前から）。仕様は複数を許す（Core 2.5.1.4）が、#693 では広げていない。
  そのため、`AudienceRestriction` や `Audience` が複数の応答は、照合の前に `SignatureInvalid`（構造）で断る。
  **広げるなら、entityID との照合も「すべての `AudienceRestriction` に在ること」に替える**（今は 1 つの Audience と比べている。`SAML2Bindings.GetAudiencesInAssertion` で、`AudienceRestriction` ごとに読める）
- **`Destination` を受ける版と受けない版は、`null` のリテラルで呼ぶと区別できないことがある**（文字列と鍵の位置が重なるため）。鍵は型を付けて渡す

**SP 側は、Assertion の有効期間の両端を確かめる**（#733）。

| 端 | 読む所 | 2 か所に在れば | 時計のずれ | 落ちたときの理由 |
|---|---|---|---|---|
| `NotOnOrAfter`（終わり） | `SubjectConfirmationData` と `Conditions` | 早い方 | **許さない**（従来どおり） | `Expired` |
| `NotBefore`（始まり） | `Conditions`（と、在れば `SubjectConfirmationData`） | 遅い方 | **未来の側を `CmnJwtToken.ClockSkewSeconds`（既定 10 秒）まで許す**（JWT の `nbf` と同じつまみ。#689） | `NotYetValid`（列挙の末尾に足した） |

- **2026/12/01 までは `NotBefore` を読んでいなかった**（未来の Assertion も通していた。SAML Core 2.5.1.2）。`[Obsolete]` の `VerifyResponse` も、同じ判定で `false` にする（`NotBefore` が読めなくても `false`。**`NotOnOrAfter` が読めないときは、従来どおり例外になる**。こちらは変えていない）
- **IdP 側（`SAML2Bindings.CreateAssertion`）は、`NotBefore` に発行した時刻を入れる**。許容幅を 0 にすると、SP の時計が IdP より少し遅れているだけで、正しい応答を断る
- 値が在るのに読めなければ断る（読めない方を無視して、もう片方で通さない。`NotOnOrAfter` と同じ）。無ければ、開始の制限は無い
- bearer の `SubjectConfirmationData` は `NotBefore` を持ってはならない（SAML Profiles 4.1.4.2）が、在れば使う
- **`NotYetValid` を足したので、`Reasons` を `switch` で文言に写している利用側は、追随が要る**（汎用認証サイトの `CmnSaml2Response` は、`default` の「署名が不正」の文言になる）

**SP 側は、署名した応答の `Destination` を、受けた場所（`expectedAcsUrl`）と照合する**（#792。SAML Bindings 3.5.5.2・3.4.5.2）。

| 応答 | `Destination` | 落ちたときの理由 |
|---|---|---|
| POST で Response を署名（Response だけ・両方） | **照合する。無い・空も断る**（署名したメッセージは `Destination` を含めなければならない） | `DestinationMismatch` |
| Redirect（クエリ文字列の全体を署名） | 同上 | `DestinationMismatch` |
| POST で Assertion だけを署名（#769） | **照合しない**（署名の外にあり、替えも消しもできる。宛先の取り違えは、署名した Assertion の `Recipient` の照合が断る） | — |

- **`expectedAcsUrl` が空なら照合しない**（ほかの項目と同じ。結果の `DestinationMatched` は `null`）。設定を読む版は `SpRp_Saml2AcsUri`
- **2026/12/13 までは `Destination` を読まず、別の SP の ACS URL にして署名し直した応答も通していた。** `Recipient`・`Audience` は署名した Assertion の中に在って照合していたので、ほかの SP あての応答をそのまま流用することはできなかった
- **IdP の側の部品（`CreateResponse`）は、必ず `Destination` に ACS URL を入れる。** `Destination` を入れない IdP の、Response を署名した応答は断るようになった（施主の判断。仕様の MUST に合わせた）
- **`DestinationMismatch` を足したので、`Reasons` を `switch` で文言に写している利用側は、追随が要る**（`NotYetValid` と同じ）
- **`[Obsolete]` の `VerifyResponse`（bool）は照合しない**（Issuer・Audience なども照合しない版なので、振る舞いを変えていない）

**SP 側は、bearer の確認と、評価できない条件の付いた Assertion を断る**（#798）。

| 確かめること | 根拠 | 落ちたときの理由 |
|---|---|---|
| 照合する `SubjectConfirmation`（`SubjectConfirmationData` を持つもの。構造の確かめで 1 つに限る）の `Method` が bearer | SAML Profiles 4.1.4.2・4.1.4.3 | `NotBearer` |
| `Conditions` の子が、`AudienceRestriction`・`OneTimeUse`・`ProxyRestriction` だけ（`saml:Condition`・ほかの名前空間の要素・`xsi:type` で型を替えた条件は、評価できない）で、`Conditions` の属性が `NotBefore`・`NotOnOrAfter` だけ（名前空間の宣言を除く） | SAML Core 2.5.1.1 | `ConditionIndeterminate` |

- POST（Response を署名・Assertion だけを署名）と Redirect の応答で、同じ判定である。`[Obsolete]` の `VerifyResponse`（bool）も、同じ判定で `false` にする
- **`OneTimeUse`・`ProxyRestriction` は受ける。** 部品は Assertion を保持せず（2.5.1.5）、受けた Assertion をもとに別の Assertion を出さない（2.5.1.6）。保持・再発行する利用側は、自分で従う
- **`SubjectConfirmationData` を持たない `SubjectConfirmation`（holder-of-key など）が並んでいても通す。** `SubjectConfirmationData` が無い・2 つ以上（bearer を 2 つ並べたもの、bearer と `SubjectConfirmationData` を持つ holder-of-key を並べたものなど）の Assertion は、従来どおり構造の確かめで断る（`SignatureInvalid`。後者は仕様より厳しい）
- **2026/12/15 までは `Method` も知らない条件も見ず、holder-of-key だけの Assertion・独自の条件の付いた Assertion も通していた**（どちらも、信頼する IdP が正しく署名した Assertion に限る）
- **`NotBearer`・`ConditionIndeterminate` を足したので、`Reasons` を `switch` で文言に写している利用側は、追随が要る**（`NotYetValid` と同じ）

**`VerifyRedirect` は 2 つ在る**（#604）。

| 版 | 検証のしかた |
|---|---|
| `DigitalSign` を受ける | 渡された `DigitalSign` で検証し、**`SigAlg` がそのアルゴリズムと一致しなければ失敗する**（`SAML2Client.VerifyResponse` はこちら。ハッシュは `hashAlgorithmName`、既定は SHA256） |
| `RSA` を受ける | **許可リスト（`sigAlgs`）の中から `SigAlg` でハッシュとパディングを選ぶ**（既定は SHA256 / 384 / 512 で、SHA1 は受けない。**RSA-PSS は既定では受けず、`RSAPSSwithSHA256` などを並べたときだけ**。#643） |

- **署名の対象は、`SAMLRequest`（`SAMLResponse`）・`RelayState`（在れば）・`SigAlg` の 3 つだけから、受け取ったままの値で組み立てる**
  （どちらの版も。SAML 2.0 Bindings 3.4.4.1。#649）。**ほかのパラメタは無視し、並びも問わない**。
  2026/11/05 までは、クエリ文字列の全体から `Signature` だけを除いたものを署名の対象にしていたので、
  **SP 側の画面遷移が付けたパラメタ（Open棟梁 の Web Forms の `BrowserWindowGUID` など）があると、正しい署名でも失敗していた**。
  署名に関わるパラメタの重複、`SAMLRequest` と `SAMLResponse` の両方、`SigAlg`・`Signature` が無いものは失敗にする。
  **署名の検証と SAML の取り出し（`DecodeRedirect`）、理由を返す版の `SigAlg` は、同じ読み方（`TryReadRedirectParameters`）で読む**
  （署名を確かめた値と、実際に使う値を一致させるため。QUALITY.md 4 節）。パラメタ名は完全一致で見て、
  **URL エンコードされた名前で署名に関わるパラメタを名乗るものは、曖昧なので読まない**。
  **読み方を足すときも、この関数を通すこと**（`UriOperator.GetParameterFromQueryString` は名前を部分一致で探すので、ここでは使わない）。
  **`DecodeRedirect` は、読めないもの**（`SAMLRequest` と `SAMLResponse` の両方・どちらも無い、重複、エンコードされた名前）**に空文字を返す**
  （2026/11/05 までは、名前を部分一致で探し、両方あれば `SAMLRequest` を、重複があれば最初の値を返していた）。
  **`RelayState` の値が無ければ、パラメタ全体を署名の演算から除外する**（3.4.4.1。空のパラメタとして含めてはならない。
  送る側の `EncodeAndSignRedirect` も付けない）。ただし、**仕様に反して空の `RelayState=` を含めて署名する相手との互換のため、
  含める版でも照合する**（どちらかで通れば受ける。どちらも全体に署名が掛かるので、偽造は通らない）
  **送る側（Web Forms）も、外部の IdP への遷移は基盤の画面遷移（`FxRedirect`）を通さない**（ウィンドウ GUID を付け足すため。サンプルの `login.aspx` の `RedirectToIdP`）
- **#604 より前の Open棟梁 が送った要求・応答（`rsa-sha1` と名乗る SHA256 の署名）は、どちらでも失敗する。**
  受け手で `SigAlg` が `rsa-sha1` であることを確かめていると、#604 以降の送り手の要求・応答で落ちる
- `EncodeAndSignRedirect` / `VerifyRedirect` の引数名は、#604 で `dsRSAwithSHA1` から `ds` に変えた（SHA1 に限らないため）。
  **名前付き引数で渡している呼び出し元は、コンパイルが通らなくなる**
- **SAML の XML は UTF-8 で符号化・復号する**（Redirect・POST の両方。#736）。2026/12/01 までは us_ascii で、
  **ASCII 以外の文字（`NameID`・属性の値）は `?` に潰れていた**（POST は署名の後に潰れて、受け側の署名の検証で落ちた。
  Redirect は、署名を確かめた後に潰れた値が使われ、バイト数が同じで中身の違う値が同じ値になった）。
  雛形は XML 宣言を持たないので、XML の既定の UTF-8（W3C XML 1.0 4.3.3）。**XML 宣言の `encoding`・BOM は見ない**（UTF-8 だけを受ける。
  2019 年の #338 で XML 宣言を読むのをやめた経緯による）。**正しくない UTF-8 は例外**（`DecoderFallbackException`）で、
  `VerifyResponseWithReason` は `Unreadable`、`VerifyRequest` は `false`、`[Obsolete]` の `VerifyResponse` は例外のまま上がる
  （Base64・XML として読めない応答と同じ従来の扱い）。置き換え文字に潰して読まない（#732 の Basic と同じ）。
  **UTF-8 でない文字コードで ASCII 以外の値を送る相手は、以前は `?` に潰れた値で読めたが、読めない応答・要求になる**。
  Redirect の署名の対象（クエリの文字列）は URL 符号化した後なので、ASCII のまま。
  **BOM 付きの UTF-8 は、先頭に U+FEFF が残り、従来どおり読めない**（受けるなら、別に検討する）。
  送る側（`EncodeAndSignRedirect`・`EncodeAndSignPost`）も、正しくない文字（対になっていないサロゲート）を含む文字列は
  `EncoderFallbackException` になる（以前は `?` に潰して送っていた）

---

## 9. リッチ クライアント（`RichClient/`、`OpenTouryo.Framework.RichClient`）

| フォルダ | 主なクラス | 一言で |
|---|---|---|
| `Presentation/` | `BaseControllerWin` `RcFxEventArgs` `HiddenButton` | WinForms の画面の親クラス 1。`BaseController` と同じく**接頭辞でイベント ハンドラを結び付ける**（`CreatePrefixAndEvtHndHt`） |
| `Business/` | `BaseLogic2CS` | **2 層 C/S 用**の B 層の親クラス 1（クライアントのプロセスで B 層を動かし、DB に直接つなぐ） |
| `Asynchronous/` | `BaseAsyncFunc` `AsyncEventFx` `AsyncEventHeader` `AsyncEventEntry` | 画面を固めずに処理を走らせる親クラス（`WindowLock` / `WindowUnlock`、進捗の通知、`UOC_Pre` / `UOC_After` / `UOC_ABEND` / `UOC_Finally`）。`AsyncEventFx` は名前付きパイプでプロセス間のイベントを通知する |
| `Util/` | `RcFxCmnFunction` | コントロールの走査など |

- net10.0 版は `net10.0-windows7.0`（`UseWindowsForms` / `UseWPF`）。出力は `Build_netcore100\net10.0-windows7.0\`
- net48 版は `Framework` を `HintPath`（`Build_net48\`）で、net10.0 版は `ProjectReference` で参照する
- **NuGet の `Symbol_Framework.RichClient.nuspec` は、`net10.0-windows7.0` の成果物を `lib\net10.0` に置いている**（本来は `lib\net10.0-windows`）。
  直すとパッケージ解決の意味が変わるため据え置き

---

## 10. TFM 差

| | net48 | net10.0 |
|---|---|---|
| 条件コンパイル | `NET48` | **`NETSTD` を明示的に定義**（`$(DefineConstants);NETSTD`） |
| 外しているもの | `StdMigration/**` `BaseMVControllerCore.cs` `Util/GetClientIpAddress.cs`（列挙に無い） | `BaseController.cs` `BaseMasterController.cs` `BaseMVController.cs` `FxEventArgs.cs` `IWCFTCPSvcForFx.cs` `FxSessionUtil.cs` `FxHttpQueryStringIndex.cs` `RichClient/**`（`Compile Remove`） |
| 通信 | 5 プロトコル | `InProcess` のみ（3.2 節） |
| 依存 | — | `Microsoft.AspNetCore.{Http, Http.Extensions, Mvc, Session}` 2.3.0、`Microsoft.Extensions.PlatformAbstractions` 1.1.0 |

条件コンパイルは `#if (NETSTD || NETCOREAPP)` / `#if NETSTD` / `#if NETCOREAPP` が混在しているが、
**このプロジェクトではどれも同じ意味になる**（`NETSTD` を定義しているため）。

**`Microsoft.AspNetCore.*` は 2.3.0（互換のための旧パッケージ）を使い続けている。**
net10.0 のフレームワーク参照（`Microsoft.AspNetCore.App`）ではない。安易に上げると壊れる可能性が高い。

---

## 11. 落とし穴

1. **`ReturnValue` / `GetDam` は `DoBusinessLogic` の外では使えない**（5 節）。
2. **名前付きの Dam（`SetDam(key, dam)`）も、コミット・ロールバックの対象になる**（5 節）。手で閉じなくてよい。
3. **net10.0 でリモート プロトコルの定義があると `FrameworkException`**（3.2 節）。定義ファイルを net48 と共有するときに踏む。
4. **`CallController` はスレッド間で共有できない**（3.3 節）。
5. **`BaseController` は巨大**。`#region` に閉じた修正に留め、全体のリファクタリングは避ける（互換性の維持が最優先）。
6. **認証の公開 API はオーバーロードで足す**（8.3 節）。既存の版のシグネチャ・引数名を変えると、ビルド済みの呼び出し元が壊れる。
   **設定は、引数の少ない版だけが読む。** 引数で受ける版は、受けた値だけを使い、null・空で設定へ倒さない（8.1 節・8.3 節）。

---

## 12. 作業チェックリスト

- [ ] 変えるのは親クラス 1（ここ）か、親クラス 2（`Business`）か。**利用者が触るのは 2 の方**
- [ ] net48 だけ・net10.0 だけのファイルではないか（10 節）
- [ ] 公開 API を変えない（NuGet で配布している）。足すならオーバーロード
- [ ] 文字列リテラルは `FxLiteral` に、例外メッセージは `FrameworkExceptionMessage` とリソース（既定と `ja-JP`）に足す
- [ ] 通信を変えたら `TestTransmission` と疎通テスト（[`15_SMOKETEST.md`](../../../../15_SMOKETEST.md)）を回す
- [ ] 認証を変えたら、サンプルの認可サーバ・クライアント（別リポジトリを含む）への影響を報告する
