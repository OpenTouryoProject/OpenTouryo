# ANALYSIS.md — 現行の Web サンプル（CS/Samples4NetCore/Backend）

対象: `root/programs/CS/Samples4NetCore/Backend`（net10.0） / 最終更新: 2026-12-21

上位: [`Samples4NetCore/ANALYSIS.md`](../ANALYSIS.md)（区画の俯瞰・前提・ビルド・net48 との対応）

---

## 1. これは何か

**.NET 10 の ASP.NET Core で Open棟梁 を使う、現行の推奨サンプル**（2 本）。
どちらも `Microsoft.NET.Sdk.Web`、`Host.CreateDefaultBuilder` ＋ `Startup` 方式（Minimal API ではない）。

| サンプル | 種類 | 親クラス 2 | 認証 |
|---|---|---|---|
| `MVC_Sample` | ASP.NET Core MVC（画面あり） | `MyBaseMVControllerCore` | Cookie 認証（フォーム ログイン、OAuth2 の認可コード グラント） |
| `ASPNETWebService` | Web API（**ResourceServer**。画面なし） | `MyBaseAsyncApiController` 属性 | `Authorization: Bearer`（無くても通す） |

コンテナで動かす一式は、リポジトリ直下の [`container/README.md`](../../../../../container/README.md)。

---

## 2. フレームワークの組み込み方（新しい Web アプリを起こすときの定型）

```csharp
// Program.cs
// 静的な HttpClient を差し込む。転送は辿らない（辿ると、要求の本文の資格情報を転送先へ送り直す。#889）
OAuth2AndOIDCClient.HttpClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });

// Startup.cs（コンストラクタ）
GetConfigParameter.InitConfiguration(configuration);  // ★必須。無いと設定がすべて読めない

// Startup.Configure
app._UseHttpContextAccessor();   // ★必須。MyHttpContext.Current を使えるようにする
app.UseSession(...);             // セッションを使うなら（MVC_Sample のみ）
```

- **`InitConfiguration` / `_UseHttpContextAccessor` / `UseSession` の 3 点が定型**
- `_UseHttpContextAccessor` は `Framework.StdMigration.HttpContextExtensions` の拡張メソッド。
  `System.Web.HttpContext.Current` に当たるものを `MyHttpContext.Current` として用意する
  （[`Framework/ANALYSIS.md`](../../Frameworks/Infrastructure/Framework/ANALYSIS.md) 4.2 節）
- `Host.CreateDefaultBuilder` が環境変数を構成に含め、その `IConfiguration` を `InitConfiguration` に渡すので、
  **環境変数（`appSettings__キー`）の上書きがフレームワークの読む値にも効く**（4 節）

---

## 3. 各サンプル

### 3.1 `MVC_Sample`

| コントローラ | 内容 |
|---|---|
| `HomeController` | `Login`（フォーム ログイン。**ユーザ名が空でなければ認証する**。外部ログイン（OIDC・SAML2）のボタンもここ）、`Logout`、`Scroll` |
| `ExternalLoginController` | 外部ログインの戻り：`OAuth2AuthorizationCodeGrantClient`（認可コード → トークン → id_token の検証 → UserInfo → `SignInAsync`）、`Saml2AssertionConsumerService`（SAML2 の応答の検証 → `SignInAsync`）。**`MyBaseMVControllerCore` を継承しない。URL は `/Home/...` のまま**（属性ルート。#738） |
| `Crud1Controller` / `Crud2Controller` | CRUD。**2 つは実質同じ**（どちらも `Html.BeginForm`。違いは遷移先だけ） |
| `ErrorController` / `PingController` | エラー画面・死活確認 |

- `Crud1` / `Crud2` / `Home` / `Error` に `[Authorize(AuthenticationSchemes = Cookie)]`。ログインまわりは `[AllowAnonymous]`
- **B 層は `await layerB.DoBusinessLogicAsync(...)` で呼ぶ**（net48 版は同期の `DoBusinessLogic`）。
  ただし中身は別スレッドで同期版を走らせているだけである（[`Frameworks/ANALYSIS.md`](../../Frameworks/ANALYSIS.md) 4.4 節）
- B 層・D 層は `Logic/{Business, Common, Dao}`（`LayerB` / `LayerD` / 自動生成 Dao `DaoShippers`）
- `wwwroot/lib/`（bootstrap など）は**リポジトリに直接置いている**。npm / grunt は使わない
- `launchSettings.json` のプロファイルは `https`(44334) だけ（Kestrel）。**外部ログインの戻り先の登録（44334）と合わせるため。** net48 版の MVC_Sample（IIS Express）も 44334 なので、同時には動かせない

**OAuth2 の流れを動かすには、別リポジトリの汎用認証サイト（MultiPurposeAuthSite）のスタブが要る**（#649）。
接続先は `appsettings.json` の `SpRp_*` / `OAuth2AndOidc*`（既定は MPAS のスタブ `https://localhost:44310`。
起動は [`Samples4SpRp/README.md`](../../Samples4SpRp/README.md) 2 節）。
**クライアントは MPAS の雛形の `MVC_Sample` で、戻り先は `https://localhost:44334/Home/OAuth2AuthorizationCodeGrantClient`**
（この URL で動かさないと、戻り先が登録と合わない）。**id_token の鍵は `SpRp_DiscoveryUri` の `jwks_uri` から引く。**
単体ではフォーム ログインまでしか動かない。**外部ログインは 2・3 に載っていないので、手で確かめる。**キーの意味（相手の値か自分の値か）は
[`Framework/ANALYSIS.md`](../../Frameworks/Infrastructure/Framework/ANALYSIS.md) 8.1 節。

**SAML2 の外部ログインも同じスタブを使う**（`SpRp_Saml2*`・`SpRp_RsaPfx*`）。
- **要求は HTTP-Redirect で送り、応答は HTTP-POST で求める**（要求の `ProtocolBinding`。#737）。SAML Profiles §4.1.2 の手順 5 は、応答を HTTP-Redirect で返すことを禁じている（汎用認証サイトも、MultiPurposeAuthSite#445 から POST だけで返す）。
  **ACS は POST と GET の両方を受ける**（GET は、Redirect で返す IdP のために残している。仕様には反する）。IdP からの POST なので、CSRF のトークンは確かめない（RelayState と要求の ID で、自分が送った要求への応答かを確かめる）。net48 版・WebForms・VB も同じ。
  RelayState と要求の ID は、OIDC の `state`・`nonce` と同じく、下の「途中の状態の Cookie」に置く
- NameID は Persistent を求め、**識別子は NameID、表示名は属性の `mail`**（OIDC の `sub` / `email` と同じ分け方）
- **IdP の SSO の口と署名鍵は、メタデータ（`SpRp_Saml2MetadataUri`）から引く**（entityID は `SpRp_Saml2EntityId` と照合する）
- **AuthnRequest の Issuer は `http://` ＋ client_id**（汎用認証サイトは、Issuer から client_id を引く）。要求には `SpRp_RsaPfxFilePath` の鍵で署名する
- **ACS は `https://localhost:44334/Home/Saml2AssertionConsumerService`。MPAS の雛形の `MVC_Sample` に `redirect_uri_saml` として登録が要る**
  （無いと IdP は応答を返さない）

**外部ログイン（OIDC・SAML2）の途中の状態は、セッションではなく、`SameSite=None; Secure` の Cookie（`exlogin_state`）に置く**（`Controllers/ExternalLoginStateCookie.cs`。#738）。
- **IdP からの戻りは、IdP のサイトから始まる移動**（OIDC の認可応答の GET・SAML2 の HTTP-POST Binding の POST）である。
  **セッションの Cookie（`SameSite=Strict`）は、IdP が別のサイトにあると戻りで送られない**ので、以前は状態を読めず、ログインに失敗していた
  （手元・E2E は IdP も localhost で同じサイトになり、表に出なかった）
- 中身は DataProtection で包み（用途を分ける）、中に期限（20 分）を書く。**戻りで 1 回だけ読み、消す。** 開けない・期限切れなら状態が無いとして断る
- **`Startup` の Cookie ポリシー（`MinimumSameSitePolicy = Strict`）は、すべての Cookie を Strict に引き上げる。** この Cookie だけ `OnAppendCookie`・`OnDeleteCookie` で `None` に戻している（セッション・認証・Antiforgery の Cookie は Strict のまま）
- `SameSite=None` には `Secure` が要る（無いとブラウザが捨てる）。サンプルの戻り先は https である
- 汎用認証サイトの ID 連携（MultiPurposeAuthSite#449 の `IdFederationStateCookie`）と同じ考え方
- **戻りの口は `ExternalLoginController` に置き、画面の基底クラス（`MyBaseMVControllerCore`）を継がない**（`WebForms_Sample` の戻りの画面と同じ形。#738）。
  基底クラスのセッション タイムアウトの検出（`FxSessionTimeOutCheck`）は、「新しいセッションに、値の入った検出用の Cookie が届いた」ことをタイムアウトとみなすので、
  戻りでセッションの Cookie だけが届かないと、タイムアウトではないのに例外になる。
  このサンプルは両方とも Strict に揃い（Cookie ポリシー）、戻りではどちらも届かないが、**net48 版（揃っていない。`WebApp_sample/ANALYSIS.md` 3 節）と同じ形にしてある**。
  URL は `/Home/OAuth2AuthorizationCodeGrantClient`・`/Home/Saml2AssertionConsumerService` のまま（属性ルート）。失うのは、基底クラスのアクセス ログと、例外のときのエラー画面への振り分けである
- **戻りの口は、サイン インの後、302 ではなく中継のページ（meta refresh で `/Home/Index` へ移るだけ）を返す**（#741）。
  認証・セッションの Cookie は `Strict` なので、IdP のサイトから始まった移動の続き（戻りの口からの 302）では送られず、
  **次の画面がログインの前に見え、セッションに入れた表示名（email）も失われ、ログイン中ずっと識別子（sub・NameID）のままになっていた**。
  中継のページからの移動は、このアプリのページから始まるので送られる（`SameSite` は緩めていない）。
  **中継のページの応答では、セッション タイムアウトの検出用の Cookie を空にする**（`FxCmnFunction.DeleteCookieForSessionTimeoutDetection`）。
  戻りの口は基底クラスの外なので、そこで作ったセッションには基底クラスの「続いているセッション」の印が無く、
  空にしないと、次の画面が `SessionTimeOut` になる（[`13_CONFIGURATION.md`](../../../13_CONFIGURATION.md) 8 節。#740）
  Chrome・Firefox で、アプリを `https://127.0.0.1:44334`（IdP は `localhost` のまま）で開き、別のサイトの形で確かめた。
  ブラウザで判定が違う（Chrome は IdP のページから始まった移動で送らず、Firefox は IdP を通ったリダイレクトでも送らない）。
  **HttpClient の E2E は `SameSite` を見ないので、これを確かめられない。** ブラウザの E2E（`Samples4SpRp/E2E/BrowserLoginE2E.ps1`。#743）が、この形で確かめる
  （中継のページを外すと NG になる。[`Samples4SpRp/README.md`](../../Samples4SpRp/README.md) 2.6 節）

### 3.2 `ASPNETWebService`（ResourceServer）

| コントローラ | ルート | 内容 |
|---|---|---|
| `JsonController` | `api/Json/<action>` | Legacy の `WSServer_sample` の B 層を、CRUD の個別 Web メソッドとして公開する |
| `BatchUpdateController` | `api/BatchUpdate/<action>` | DTO（`DTTables`）の往復とバッチ更新。`RowState` / `Original` を保ち、楽観排他する（リソース サーバ側・フロントエンド側の使い方は `JS/README.md`） |
| `ShippersController` | `api/Shippers/<action>` | Shippers の 1 件ずつの CRUD を、すべて DTO（`DTTables`）で受け渡す。追加・更新・削除は 1 行の表で受け、行の状態を確かめ、更新・削除は `Original` で楽観排他する（#573。フロントエンドは `JS/Samples/App_Blazor`） |
| `ProductsController` | `api/Products/<action>` | Products の表編集。一覧（`SelectAll`）は、編集の対象の `Products` に、外部キー（`SupplierID`・`CategoryID`）の選択肢の表 `Suppliers`・`Categories`（ID と名前だけ）を添えた `DTTables` で返す。バッチ更新（`BatchUpdate`）は `Products` の表だけを読み、選択肢の表（マスタ）は更新しない。楽観排他は全列の `Original`（#573。画面はドロップダウン） |
| `SampleDataController` / `ValuesController` | `api/<controller>/<action>` | 動作確認用 |

- **`Legacy/WS_sample/Build/net10.0/` の `WSServer_sample.dll` / `WSIFType_sample.dll` を `HintPath` で参照する。**
  `6_Build_WSSrvCore_sample.bat` が先に `WSServer_sample` を建ててそこへ複写し、続けて本プロジェクトを建てる
- 自前の `Logic/`（`SuppliersLayerB` / `DaoSuppliers`、`ShippersLayerB` / `DaoShippers`）も持つ。
  `DaoShippers` は `MVC_Sample` から写し、名前空間を `ASPNETWebService.Logic.Dao` にした（参照している `WSServer_sample.dll` の `DaoShippers` と衝突するため。#573）
  `ProductsLayerB` の `DaoProducts` は、D層自動生成ツール（墨壺）の CLI で Northwind から生成したまま置いた（名前空間なし。`WSServer_sample.dll` に同名は無い）。
  無かった SQL 定義 `DaoProducts_D2_Select.xml`・`DaoProducts_D3_Update.xml` を `root/files/resource/Sql` に足した（ほかの同名の SQL 定義は、生成物と見出しのほかは同じなので、同梱のものを使う。
  リソース サーバは `SqlTextFilePath`（`C:/root/files/resource/Sql`）から読むので、手元の `C:\root` にも写す）。選択肢は共通 Dao（`CmnDao`）に固定の SQL を渡して読む（#573）
- **`Bearer`（アクセス トークン）の発行者は MPAS のスタブ**（`appsettings.json` の `SpRp_Issuer` = `https://localhost:44310`、
  鍵は `SpRp_JwkSetUri` = `/jwkcerts`。#649）。検証は、基盤の Web API の属性が、結果を返す `AccessToken.Verify` の設定を読む版で行う（鍵と iss は設定から。
  `aud` は `OAuth2AndOidcClientIDs`、`typ` は `OAuth2AndOidcRequireAtJwt`。#844。トークンの種類は `OAuth2AndOidcTokenKindRule`（MPAS の `BooleanClaim:urn:mpas:client_token`）で見分け、
  クライアントだけのトークンなら `userName` を「未認証」にする。#851）
- **`GET api/json/claims` は、Bearer の検証の結果を返す**（`{ userName, roles, scopes }`。#649）。
  **SPA のサンプル（`JS/Samples4SpRp`）が使う。** トークンが無い・検証に失敗したときも 200 で、`userName` は「未認証」。DB は読まない
- **`GET api/resource/claims` は、属性に乗らず、部品（結果を返す `AccessToken.Verify`）を直に使って Bearer を確かめる手本**（`Controllers/ResourceController.cs`。#846・#851）。
  確かめに通らなければ 401（RFC 6750 3.1）。ケースは [`Samples4SpRp/README.md`](../../Samples4SpRp/README.md) 2.9 節。
  **設定 `OAuth2AndOidcTrustedIssuers`（信頼する認可サーバの組の一覧。#855）が在れば、設定を読む `AccessToken.Verify`（2 引数）で確かめ、トークンの種類の見分け方を `iss` ごとに選んで渡す**
  （`KindByIssuer`。サンプルだけが読む設定 `ResourceTokenKindRules`。規則の違う認可サーバを並べるため。部品は `iss` で組を選んで基本の確かめをし、`iss` ごとの追加の判断は呼び出し側が足す。#866。同 2.9.1 節）
- **OpenAPI を標準機能で出す**（`AddOpenApi` / `MapOpenApi`、`/openapi/v1.json`。#580）。
  `Microsoft.OpenApi` は脆弱性のある推移的な版を避けるため csproj に明示している
- `MVC_Sample` と違い、**Cookie 認証・セッション・データ保護を持たない**（`AddMvc` も不要。#582）。
  一方、**CORS を持つのはこちらだけ**
- `appsettings.json` の定義ファイルのパスは `C:/root/files/resource/XML/...`（**`XML` が大文字**）。
  Windows では通るが、Linux では開けない（[`13_CONFIGURATION.md`](../../../13_CONFIGURATION.md) 7-1。コンテナでは別の設定で上書きしている）

---

## 4. 環境で切り替える設定（#541 / #549）

**`appsettings.json` の値は、環境変数でそのまま上書きできる。** 区切りは `__`（下線 2 つ）。

```
appSettings__FxXMLSPDefinition=/app/files/resource/Xml/SPDefinition.xml
connectionStrings__ConnectionString_SQL=Data Source=db;...
```

> **`FxContainerization` は要らない。** あちらは ON のとき「接頭辞なしのキー名」で環境変数を読む別の仕組みである
> （[`13_CONFIGURATION.md`](../../../13_CONFIGURATION.md) 4 節）。

両サンプルとも、環境ごとに変えたい振る舞いを `appSettings` のキーで切り替える口を持つ
（`Startup.cs` 冒頭のコメントに一覧がある）。**既定はいずれも従来どおり**（サンプルは平文 HTTP で動かすため）。

| キー | 既定 | 効果 | `ASPNETWebService` |
|---|---|---|---|
| `UseHttpsRedirection` | `off` | `on` で `app.UseHttpsRedirection()` を挟む | あり |
| `CookieSecurePolicy` | (空) | `always` で Cookie に `Secure` を必ず付ける | —（Cookie を使わない） |
| `DataProtectionKeyPath` | (空) | データ保護の鍵を、指定フォルダへ永続化する | — |
| `UseForwardedHeaders` | `off` | `X-Forwarded-Proto` / `-For` を取り込む（#549） | あり |
| `ForwardedHeadersKnownProxies` | (空) | 信用する前段のアドレス（空 = 範囲を制限しない） | あり |

### 4.1 踏むこと（実測）

**① `UseHttpsRedirection` は、`on` にしただけでは何もしない。**
リダイレクト先のポートが決まらないと、警告を 1 行出して素通りする。**有効にしたのに HTTP のまま 200 が返る。**

```
warn: Microsoft.AspNetCore.HttpsPolicy.HttpsRedirectionMiddleware[3]
      Failed to determine the https port for redirect.
```

| 与え方 | 結果（実測） |
|---|---|
| `ASPNETCORE_HTTPS_PORT=44399`（**単数**） | 307 `Location: https://localhost:44399/...` |
| `HTTPS_PORT=44399` | 307（同上） |
| `ASPNETCORE_HTTPS_PORTS=44399`（**複数**） | **効かない**（200 のまま） |

複数形は Kestrel が待ち受けるポートを決めるもので、**このミドルウェアが読むのは単数形。**

**② `CookieSecurePolicy=always` を平文 HTTP でやると、ログインできなくなる。**
Antiforgery の Cookie も返らなくなるため、症状は**「ログイン画面は出るが、POST が 400」**になる。

**③ データ保護は `AddCookie` ではなくアプリ全体に設定する。**
`AddCookie` の `options.DataProtectionProvider` は**認証 Cookie にしか効かない。**
セッションと Antiforgery も同じ鍵を使うので、`services.AddDataProtection()` 側に置く。

```csharp
services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keyPath))
    .SetApplicationName("MVC_Sample");   // 既定はコンテンツ ルートのパス由来
```

**`SetApplicationName` も要る。** 既定のアプリケーション名はコンテンツ ルートのパスから決まるため、
鍵を共有していても**配置先のパスが違うと復号できない**（Windows の `C:\...` とコンテナの `/app` など）。
net48 側の対応物は `machineKey`（`Samples/WebApp_sample/MVC_Sample` の `Web.config` のコメント）。

**④ リバース プロキシで TLS を終端するなら `UseForwardedHeaders` が要る（#549）。**
前段で終端すると、アプリから見た接続は HTTP になる。`Request.IsHttps` が false のままなので、
**ブラウザは HTTPS で繋いでいるのに `Secure` 属性が付かない**（#536 でフレームワークが立てるようにした分が効かない）。

実測（`X-Forwarded-Proto: https` を付けて、平文 HTTP でログインしたときの `Set-Cookie`）。

| 設定 | `secure` が付いた Cookie |
|---|---|
| 既定（`off`） | **0 / 1 件** |
| `UseForwardedHeaders=on` | **3 / 4 件**（`SessionTimeOut` / `.AspNetCore.Cookies` / `mvc_session`） |
| `on` ＋ `ForwardedHeadersKnownProxies=10.0.0.1` | **0 / 1 件**（前段の範囲外なので捨てられる） |
| `on` ＋ ヘッダ無し | **0 / 1 件**（素の HTTP のまま。正しい） |

> **`KnownIPNetworks` / `KnownProxies` を設定しないと黙って無視される。**
> 既定ではループバックからの転送しか信用しない。コンテナや Kubernetes では前段が別アドレスになるため、
> **指定しないと何も起きない。**「on にしたのに直らない」の原因はほぼこれ。
>
> 逆に無条件に信用すると、**クライアントがヘッダを詐称できる**。前段だけが到達できるネットワークに閉じてから使うこと。

net48 側はコードから変えられない（`Request.IsSecureConnection` は読み取り専用）ため、
IIS ＋ ARR の URL Rewrite で `HTTPS` サーバ変数を立てる（[`13_CONFIGURATION.md`](../../../13_CONFIGURATION.md) 8 節）。

---

## 5. ビルドと検証

| bat | 建てるもの |
|---|---|
| `6_Build_WSSrvCore_sample.bat` | `Legacy/WS_sample/WSServer_sample` → `Build/net10.0/` へ複写 → `ASPNETWebService` |
| `10_Build_WebAppCore_sample.bat` | `MVC_Sample` |

| 疎通テスト | ホスト | 確かめること |
|---|---|---|
| `MVC_Sample (net10.0)` | Kestrel（51083） | `/Home/Login` を GET → 偽造防止トークンを付けて POST → **`/Crud1/Index` が 200** |
| `TestWebAPIClient (net10.0)` | Kestrel（51088） | `ASPNETWebService` に対して CRUD の一巡・DTO の往復・楽観排他 |
| `OpenAPI (net10.0)` | Kestrel（51093） | `/openapi/v1.json` が仕様として読める（版・`paths`・代表的な API が**名前で**載っている） |

どれも DB（Northwind）が要る（OpenAPI を除く）。詳細は [`15_SMOKETEST.md`](../../../15_SMOKETEST.md)。

---

## 6. 落とし穴

1. **`InitConfiguration` / `_UseHttpContextAccessor` を忘れると、設定や `MyHttpContext.Current` が読めない**（2 節）。
2. **`ASPNETWebService` は Legacy の `WSServer_sample` に依存する**（3.2 節）。`6_` の bat を経由せずに建てると古い DLL を見る。
3. **`Crud1` と `Crud2` は同じもの**（3.1 節）。片方だけ直すと食い違う。
4. **`ASPNETWebService` の `XML` は大文字**（3.2 節）。Linux では読めない。
5. **4 節の切り替えは、組み合わせを誤ると「設定したのに何も起きない」になる**（4.1 節）。
6. **OAuth2 の流れは外部の認証サイトが要る**（3.1 節）。疎通テストはフォーム ログインだけを見る。

---

## 7. 作業チェックリスト

- [ ] 部品を先にビルドする（`Nuget_netcore100.sln` → `Business_netcore100.sln`）
- [ ] `ASPNETWebService` を触るなら、`6_Build_WSSrvCore_sample.bat` で建てる
- [ ] 設定のキーを足したら、`appsettings.json` と、コンテナ用の `container/*/appsettings.Container.json` / `docker-compose.yml` を見る
- [ ] 変えたサンプルだけを `-Only` で疎通する
- [ ] net48 版（`Samples/WebApp_sample/MVC_Sample`、`Samples/WS_sample/ASPNETWebService`）への追随の要否を報告する
