# App_Flutter（汎用 DTO を表にバインドする Flutter Web のサンプル）

**リソース サーバが返す汎用 DTO（`DTTables`）の JSON を、Flutter Web の画面にバインドし、編集して送り返す**（#573）。
**リソース サーバ側とフロントエンド側の使い方の全体は [`JS/README.md`](../../README.md)**（汎用 DTO の受け渡し）。
DTO と表へのバインドの補助は [`JS/Libraries/Dart`](../../Libraries/Dart/README.md)（`opentouryo_frontend_dto`）。
**画面と振る舞いは [`App_Blazor`](../App_Blazor/README.md)・[`App_React`](../App_React/README.md) と同じ**（リソース サーバの口も同じ）。

| 画面 | 中身 | リソース サーバの口 |
|---|---|---|
| Suppliers（`#/suppliers`） | 表編集。一覧を `DTTables` で受け、行の追加・変更・削除をまとめて送る | `BatchUpdateController`（#570）の `SelectAll`・`BatchUpdate` |
| Shippers（`#/shippers`・`#/shippers/new`・`#/shippers/{ID}`） | CRUD。一覧から 1 件を選び、1 行の `DTTables` を入力欄にバインドして、追加・更新・削除する | `ShippersController` の `SelectAll`・`Select`・`Insert`・`Update`・`Delete` |
| Products（`#/products`） | 表編集（選択肢付き）。外部キーの `SupplierID`・`CategoryID` をドロップダウンで選ぶ。**選択肢（Suppliers・Categories）は読むだけで、送り返さない** | `ProductsController` の `SelectAll`・`BatchUpdate` |

- **画面は、列の名前と型を、受けた表（DB）から知る。** 新規の画面も `Select`（ShipperID なし＝行の無い表）を受けてから行を足す
- リソース サーバの呼び出しと、業務エラー（応答の本文の `errorMessageID`）の判定は `lib/dto_api.dart`
- 表編集（Suppliers・Products）は `lib/table_editor.dart` の 1 つの部品で、列の型と選択肢でセルの形を変える
- URL は `#/products` のように、`#` の後ろで画面を選ぶ（Flutter Web の既定）

## 1. 前提

| 前提 | 確かめ方 |
|---|---|
| SQL Server（Northwind） | `docker ps` に SQL Server のコンテナ（1433）がある |
| リソース サーバ（`CS/Samples4NetCore/Backend/ASPNETWebService`）が `https://localhost:44335` で動いている | `https://localhost:44335/api/batchupdate/test`・`/api/shippers/test`・`/api/products/test` が `test` を返す |
| 開発用の証明書を信頼している | `dotnet dev-certs https --check --trust` |
| .NET 10 SDK（リソース サーバ） | `dotnet --version` |
| Flutter の SDK（3.41 で確かめた。`bin` を PATH に） | `flutter --version` |

- **サインインは要らない。** `BatchUpdateController`・`ShippersController` は Bearer が無くても通す（`EnumHttpAuthHeader.None`）
- **CORS は、リソース サーバが任意のオリジンを許している**（`Startup.cs` の `AllowAnyOrigin`）

## 2. 起動する

**`StartUp.bat` をダブルクリックする**（中で `StartUp.ps1` を呼ぶ。表示は日本語）。次を順に行う。

1. SQL Server（`localhost:1433`）が待ち受けているかを確かめる（**起動はしない**）
2. リソース サーバが動いていなければ、**別のウィンドウで起動し**（`dotnet run --no-launch-profile --urls https://localhost:44335`）、応答するまで待つ。
   既に動いていれば、そのまま使う（`api/products` の無い古い版なら、止めるよう案内して終わる）
3. App_Flutter を、このウィンドウで起動する（`flutter pub get` の後、`flutter run -d web-server --release --web-port 5176 --web-hostname localhost`）。
   **初回はビルドに 1、2 分かかる**

`is being served at http://localhost:5176` と出たら、`http://localhost:5176` をブラウザで開き、左の **Suppliers**・**Shippers**・**Products** を選ぶ。
**止めるのは q か Ctrl+C。リソース サーバは別のウィンドウなので、そちらも Ctrl+C で止める。**

- リソース サーバを自分で起動するなら、`StartUp.ps1 -NoResourceServer`
- **bat に日本語を書かないため**（[`11_CODING.md`](../../../11_CODING.md) 4 節）、表示は `StartUp.ps1` が行う
- **5176 で動かす。** `App_React` の 5175、`App_Blazor` の 5174、`SpRp_Blazor`・`SpRp_React` の 5173 と分けた（同時に動かせる）
- **release で動かす。** debug（`--release` なし）は、読み込むファイルが多く、画面が出るまで遅い（手元では 15 秒待っても出なかった）。
  コードを直して試すときは、Visual Studio Code などから debug で動かす
- **日本語の字形は、初めて表示するときにネットから取る**（Flutter Web の既定）。ネットに出られないと、字が □ になる

## 3. 確かめる

**確かめ方は [`App_React` の README](../App_React/README.md) の 3 節と同じ**（Suppliers・Shippers・Products）。違うのは次だけ。

- 一覧から 1 件の画面へは、`ShipperID` のボタンで移る。保存・削除・「一覧へ戻る」で一覧に戻り、読み込み直す
- 入力の誤りは赤い枠で出し、理由はマウスを当てると出る
- **DB を書き換える。** 確かめたら、足した行を削除し、変えた値を戻す

## 4. 作り

### 4.1 値が変わったら描き直す・入力欄

- **`DTTableBinder` は値を自分の中で変え、変わったことを `addListener` で知らせる**（Flutter に依存しないライブラリなので、`Listenable` そのものではない）。
  `ChangeNotifier` で包み（`lib/widgets.dart` の `BinderNotifier`）、`ListenableBuilder` で描き直す
- **入力欄は、打つたびではなく、欄を離れたとき（または Enter）に行へ入れる**（`lib/widgets.dart` の `CellField`。Blazor の `@bind`・App_React の `CellInput` と同じ）。
  **更新・保存のボタンを押しても、入力欄のフォーカスが外れないことがある**ので、送る前に外して、入力を行に入れる（`commitEditing`）
- **行の `key` に、行の位置を使わない**（`lib/table_editor.dart` の `_rowKey`）。行を削除すると、別の行の入力欄が使い回される

### 4.2 Semantics と、確かめ方

**Flutter Web は画面を canvas に描く**ので、そのままではボタンや入力欄が HTML に現れない。

- **アクセシビリティの情報（Semantics）を、初めから出す**（`lib/main.dart` の `ensureSemantics`）。スクリーン リーダーで読め、E2E（Playwright）も部品を探せる
- 部品に Semantics の **identifier** を付けてある（Web では HTML の属性 `flt-semantics-identifier` になる）。
  `cell-{行}-{列}`（入力欄）・`select-{行}-{列}`（ドロップダウン）・`check-{行}-{列}`（チェックボックス）・`key-{行}`（主キー）・`delete-{行}`（削除）・
  `counts`（行数）・`alert-info`・`alert-danger`（案内・誤り）・`shipper-{行}`（一覧の行）・`field-{列}`（1 件の画面の入力欄）
- **入力欄の値は HTML に出ない**（Flutter が別に持つ）。E2E は、DB の状態をリソース サーバの API で確かめる

| 確かめ方 | 何を | 回し方 |
|---|---|---|
| Widget テスト（`test/app_test.dart`） | 画面が送る JSON（行の状態・変更前の値）、業務エラー（W0002・W0004）の出し方。**通信は差し替える**（リソース サーバは要らない） | `flutter test` |
| E2E（Playwright。リポジトリの外） | 実際のリソース サーバ・DB とのやり取り（CORS・証明書を含む） | 手で確かめる（3 節） |

## 5. 発行（Release）

`flutter build web` で `build/web` に出る。`build` はコミットしない。
