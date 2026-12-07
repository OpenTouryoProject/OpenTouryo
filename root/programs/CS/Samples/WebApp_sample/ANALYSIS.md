# ANALYSIS.md — Web アプリのサンプル（CS/Samples/WebApp_sample）

対象: `root/programs/CS/Samples/WebApp_sample`（net48） / 最終更新: 2026-10-16

上位: [`Samples/ANALYSIS.md`](../ANALYSIS.md)（前提・呼び出しパターン・`ActionType`・設定・Legacy との関係）

---

## 1. これは何か

ASP.NET（.NET Framework）の Web アプリのサンプル 2 本。

| サンプル | 方式 | 親クラス 2 | 規模 |
|---|---|---|---|
| `WebForms_Sample` | ASP.NET Web Forms | `MyBaseController`（ページ）、`CustomControl` | **最大のサンプル**（`.aspx` 38 画面） |
| `MVC_Sample` | ASP.NET MVC5 | `MyBaseMVController` | コントローラ 5 つ |

**`WebForms_Sample` は、P 層の機能（画面遷移の制御・二重送信の検出・ダイアログ・マスタ ページの入れ子など）の網羅テストを兼ねる。**
ただし自動で確かめているのはログインまで（4 節）で、残りは手で見る。

---

## 2. `WebForms_Sample`

### 2.1 画面（`Aspx/`）

| フォルダ | 画面数 | 内容 |
|---|---:|---|
| `start/` | 3 | `login` / `menu` / `logout` |
| `testFxLayerP/` | 19 | **P 層の機能の網羅テスト**（最重要）。`normal/`（基本）、`nest/`（マスタ ページの入れ子）、`table/`（`GridView` / `ListView` / `Repeater`）、`withAjax/`（クライアント コールバック・Ajax 拡張）、`wcc/`（カスタム コントロール `WebCustomTextBox`）、ダイアログ（`testDLScreen` / `testDLFrame` / `testDialogAtOnLoad`）、遷移先（`testTransitionAheadScreen`） |
| `testScreenCtrl/` | 6 | 画面遷移の制御（`FxScreenTransitionMode` / `SCDefinition.xml`） |
| `sample/` | 5 | 業務サンプル。`crud/`（CRUD。`sampleScreen_cc` はカスタム コントロール版）、`3Tier/`（三層データバインド） |
| `Framework/` | 3 | 基盤の画面（OK / YesNo ダイアログ、`Ping`） |
| `OAuth2/` | 1 | OAuth2 の Authorization Code Grant のクライアント |
| `Common/` | 1 | エラー画面（ほかにマスタ ページ一式。`Common/Master/testNest/` は入れ子の検証） |

**イベント ハンドラは、コントロール ID の接頭辞で `BaseController` が結び付ける**（`btn` → `UOC_btnXXX_Click`。
[`Framework/ANALYSIS.md`](../../Frameworks/Infrastructure/Framework/ANALYSIS.md) 4.1 節）。
接頭辞の設定は `app.config` の `FxPrefixOf*`。

### 2.2 B 層・D 層（`AppCode/`）

| フォルダ | 内容 |
|---|---|
| `AppCode/sample/Business/` | `LayerB`（`MyFcBaseLogic`）、`GetMasterData`（リスト用のマスタ データを読む部品） |
| `AppCode/sample/Dao/` | `LayerD`、自動生成 Dao（`DaoShippers` / `DaoCategories` / `DaoSuppliers`） |
| `AppCode/sample/3TierTableAdapter/` | `ProductsTableAdapter`（三層データバインド。`CmnTableAdapter` と `_3TierEngine`、net48 のみ） |
| `AppCode/testPublic/Business/` | `TestMTC` / `TestMTC_mcn` / `TestMTC_txg`（**手動トランザクション制御**。複数コネクション版を含む） |

### 2.3 設定

- **`appSettings` は `Web.config` ではなく `app.config` にある**（`<appSettings file="app.config" />`）。設定を探すときは `app.config` を見る
- `sessionState` は **`StateServer`**（`127.0.0.1:42424`）。**ASP.NET 状態サービス（`aspnet_state`）が動いていないと、セッションを使う要求がエラーになる**（疎通テストも前提に挙げている）
- **外部ログイン（OIDC・SAML2）の途中の状態は、セッションではなく、`SameSite=None; Secure` の Cookie（`exlogin_state`）に置く**（`AppCode/sample/Common/ExternalLoginStateCookie.cs`。#738）。
  - **セッションの Cookie は `SameSite=Lax`（`sessionState` の `cookieSameSite` の既定）で、IdP が別のサイトにあると、戻りの POST（SAML2 の HTTP-POST Binding）で送られない**ので、以前は状態を読めず、ログインに失敗していた
    （手元・E2E は IdP も localhost で同じサイトになり、表に出なかった）
  - 中身は `MachineKey.Protect` で包み（用途を分ける）、中に期限（20 分）を書く。**戻りで 1 回だけ読み、消す。** 開けない・期限切れなら状態が無いとして断る
  - 状態の鍵は `Aspx/Start/login.aspx.cs` の定数（戻りの `OAuth2AuthorizationCodeGrantClient.aspx`・`Saml2AssertionConsumerService.aspx` も使う）
  - `SameSite=None` には `Secure` が要る（無いとブラウザが捨てる）。サンプルの戻り先は https である
- 認証は Forms 認証。`<deny users="?" />` で全画面が要認証。ログイン後は `Aspx/Start/menu.aspx` へ
- `_3TierEngine` の命名規約キー（`MethodNameHeaderS` など）は、自動生成 Dao のメソッド名と連動する（上位 7-2）

---

## 3. `MVC_Sample`

| コントローラ | 内容 |
|---|---|
| `HomeController` | ログイン（Forms 認証）。ユーザー名が空でなければ認証する。外部ログイン（OIDC・SAML2）のボタンもここ |
| `ExternalLoginController` | 外部ログインの戻り（`OAuth2AuthorizationCodeGrantClient`・`Saml2AssertionConsumerService`）。**`MyBaseMVController` を継承しない。URL は `/Home/...` のまま**（`RouteConfig`。#738） |
| `Crud1Controller` | CRUD（`Html.BeginForm` 版） |
| `Crud2Controller` | CRUD（`Ajax.BeginForm` 版） |
| `PingController` / `ErrorController` | 死活確認・エラー画面（`MyBaseMVController` を継承しない） |

- B 層・D 層は `Logic/{Business, Common, Dao}`。**`LayerB` は `WS_sample/WSServer_sample` のものとは別のコピー**である
  （`WS_sample/ASPNETWebService` の `JsonController` は `WSServer_sample` 側を使う。[`WS_sample/ANALYSIS.md`](../WS_sample/ANALYSIS.md)）
- `sessionState` は `StateServer`（Cookie 名 `mvc_session`）。`appSettings` は `app.config`
- **外部ログインの途中の状態は、`WebForms_Sample` と同じく Cookie（`exlogin_state`）に置く**（`Controllers/ExternalLoginStateCookie.cs`。2.3 節。#738）
- **外部ログインの戻りの口は `ExternalLoginController` に置き、画面の基底クラス（`MyBaseMVController`）を継がない**（`WebForms_Sample` の戻りの画面が `System.Web.UI.Page` の派生なのと同じ形。#738）。
  - 基底クラスのセッション タイムアウトの検出（`FxSessionTimeOutCheck`）は、「新しいセッションに、値の入った検出用の Cookie が届いた」ことをタイムアウトとみなす。
    **検出用の Cookie には SameSite が付かず（`HttpCookie` の既定）、セッションの Cookie は `Lax`** なので、IdP が別のサイトにあると、
    戻りの POST（SAML2）で検出用の Cookie だけが届くことがあり、タイムアウトではないのに例外になっていた（ボタン（`POST /Home/Login`）で検出用の Cookie に値が入る）
  - **URL は `/Home/OAuth2AuthorizationCodeGrantClient`・`/Home/Saml2AssertionConsumerService` のまま**。`RouteConfig` で、既定のルートより前に当てている（設定と IdP の登録を変えない）
  - 失うのは、基底クラスのアクセス ログと、例外のときのエラー画面への振り分けである（例外は `FilterConfig` の `HandleErrorAttribute` が受ける）
- **認証の Cookie（Forms 認証）とセッションの Cookie は `Lax`** なので、net10.0 版の #741（`Strict` の Cookie が、IdP からの戻りの続きで送られない）は当たらない。
  **ブラウザの E2E（`Samples4SpRp/E2E/BrowserLoginE2E.ps1`。#743）で、IdP が別のサイトの形で確かめた**（`MVC_Sample`・`WebForms_Sample` の C#。
  [`Samples4SpRp/README.md`](../../Samples4SpRp/README.md) 2.6 節）
- 複数台に配備するなら `machineKey` が要る（`Web.config` のコメント。仕組みは [`13_CONFIGURATION.md`](../../../13_CONFIGURATION.md) 8 節）。
  **外部ログインの状態の Cookie も、同じ鍵で包む**（`MachineKey.Protect`。両方のサンプルで同じ）

---

## 4. ビルドと検証

- ビルド: `10_Build_WebApp_sample.bat`（`WebForms_Sample` → `MVC_Sample`）。
  **`packages.config` 方式なので `nuget.exe restore` が要る**（bat が行う）
- 疎通テスト（IIS Express）:

| 対象 | ポート | 確かめること |
|---|---|---|
| `WebForms_Sample (net48)` | 51082 | `login.aspx` を GET → `__VIEWSTATE` などを付けて POST → **`menu.aspx` が 200**（未認証なら 302） |
| `MVC_Sample (net48)` | 51081 | `/Home/Login` を GET → 偽造防止トークンを付けて POST → **`/Crud1/Index` が 200** |

どちらも `aspnet_state` と DB（Northwind）が要る（[`15_SMOKETEST.md`](../../../15_SMOKETEST.md)「Web アプリ」）。
**疎通テストが見ているのはログインと 1 画面だけである。** P 層の機能（`testFxLayerP` など）は手で確かめる。

---

## 5. 対応する他の版

| 版 | 場所 | 違い |
|---|---|---|
| .NET 10 | `Samples4NetCore/Backend/MVC_Sample`（ASP.NET Core MVC。Cookie 認証） | **Web Forms 版は無い**（.NET に Web Forms が無い）。違いは [`Samples4NetCore/ANALYSIS.md`](../../Samples4NetCore/ANALYSIS.md) |
| VB | `root/programs/VB/Samples/WebApp_sample/`（2 本。疎通テストの対象） | 外部ログインの状態の Cookie（`ExternalLoginStateCookie.vb`）と、MVC の戻りの口（`ExternalLoginController.vb`・`RouteConfig.vb`）も同じ形で、置き場所も同じ（#738） |

---

## 6. 落とし穴

1. **`aspnet_state` が止まっているとセッションが使えない**（2.3 節）。サービスを勝手に起動しない（`AGENTS.md`）。止まっていたら報告する。
2. **設定は `app.config` 側にある**（2.3 節）。`Web.config` に足しても効かないことがある。
3. **`packages.config` 方式**。版を上げたら `packages.config`・csproj・`bindingRedirect` の 3 か所を揃える（`ComparePackage.ps1` / `CompareRedirect.ps1`）。
4. **疎通テストが通っても、P 層の機能は確かめていない**（4 節）。
5. **`MVC_Sample` の B 層は `WSServer_sample` と別のコピー**（3 節）。片方を直しても、もう片方は変わらない。
6. **判定は状態コードで行う。** 本文の部分一致だと、IIS Express のエラー画面（500.19）の HTML に一致してしまったことがある（[`15_SMOKETEST.md`](../../../15_SMOKETEST.md)）。

---

## 7. 作業チェックリスト

- [ ] 部品 → `4_Build_CopyAssemblies.bat` → `10_Build_WebApp_sample.bat` の順でビルドする
- [ ] 設定は `app.config` に足す
- [ ] `aspnet_state` と DB の状態を確かめてから疎通する（`-Only`）
- [ ] P 層の機能に触れたら、該当の `testFxLayerP` の画面を手で確かめたか（確かめていないか）を報告する
- [ ] VB 側への追随の要否を報告する
