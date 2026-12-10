# App_React（汎用 DTO を表にバインドする React のサンプル）

**リソース サーバが返す汎用 DTO（`DTTables`）の JSON を、React（Vite・TypeScript）の画面にバインドし、編集して送り返す**（#573）。
**リソース サーバ側とフロントエンド側の使い方の全体は [`JS/README.md`](../../README.md)**（汎用 DTO の受け渡し）。
DTO と表へのバインドの補助は [`JS/Libraries/TS`](../../Libraries/TS/README.md)（`opentouryo-frontend-dto`）。
**画面と振る舞いは [`App_Blazor`](../App_Blazor/README.md) と同じ**（リソース サーバの口も同じ）。

| 画面 | 中身 | リソース サーバの口 |
|---|---|---|
| Suppliers（`/suppliers`） | 表編集。一覧を `DTTables` で受け、行の追加・変更・削除をまとめて送る | `BatchUpdateController`（#570）の `SelectAll`・`BatchUpdate` |
| Shippers（`/shippers`・`/shippers/new`・`/shippers/{ID}`） | CRUD。一覧から 1 件を選び、1 行の `DTTables` を入力欄にバインドして、追加・更新・削除する | `ShippersController` の `SelectAll`・`Select`・`Insert`・`Update`・`Delete` |
| Products（`/products`） | 表編集（選択肢付き）。外部キーの `SupplierID`・`CategoryID` をドロップダウンで選ぶ。**選択肢（Suppliers・Categories）は読むだけで、送り返さない** | `ProductsController` の `SelectAll`・`BatchUpdate` |

- **画面は、列の名前と型を、受けた表（DB）から知る。** 新規の画面も `Select`（ShipperID なし＝行の無い表）を受けてから行を足す
- リソース サーバの呼び出しと、業務エラー（応答の本文の `errorMessageID`）の判定は `src/dtoApi.ts`
- 表編集（Suppliers・Products）は `src/TableEditor.tsx` の 1 つの部品で、列の型と選択肢でセルの形を変える

## 1. 前提

| 前提 | 確かめ方 |
|---|---|
| SQL Server（Northwind） | `docker ps` に SQL Server のコンテナ（1433）がある |
| リソース サーバ（`CS/Samples4NetCore/Backend/ASPNETWebService`）が `https://localhost:44335` で動いている | `https://localhost:44335/api/batchupdate/test`・`/api/shippers/test`・`/api/products/test` が `test` を返す |
| 開発用の証明書を信頼している | `dotnet dev-certs https --check --trust` |
| .NET 10 SDK（リソース サーバ） | `dotnet --version` |
| Node.js（v24 で確かめた） | `node --version` |

- **サインインは要らない。** `BatchUpdateController`・`ShippersController` は Bearer が無くても通す（`EnumHttpAuthHeader.None`）
- **CORS は、リソース サーバが任意のオリジンを許している**（`Startup.cs` の `AllowAnyOrigin`）

## 2. 起動する

**`StartUp.bat` をダブルクリックする**（中で `StartUp.ps1` を呼ぶ。表示は日本語）。次を順に行う。

1. SQL Server（`localhost:1433`）が待ち受けているかを確かめる（**起動はしない**）
2. リソース サーバが動いていなければ、**別のウィンドウで起動し**（`dotnet run --no-launch-profile --urls https://localhost:44335`）、応答するまで待つ。
   既に動いていれば、そのまま使う（`api/products` の無い古い版なら、止めるよう案内して終わる）
3. App_React を、このウィンドウで起動する（`npm run dev -- --port 5175 --strictPort`）。`node_modules` が無い・壊れているときは、先に `npm ci` する

`Local:   http://localhost:5175/` と出たら、`http://localhost:5175` を開き、左の **Suppliers**・**Shippers**・**Products** を選ぶ。
**止めるのは Ctrl+C。リソース サーバは別のウィンドウなので、そちらも Ctrl+C で止める。**

- リソース サーバを自分で起動するなら、`StartUp.ps1 -NoResourceServer`
- **bat に日本語を書かないため**（[`11_CODING.md`](../../../11_CODING.md) 4 節）、表示は `StartUp.ps1` が行う

- **5175 で動かす。** `App_Blazor` の 5174、`SpRp_Blazor`・`SpRp_React` の 5173 と分けた（同時に動かせる）

## 3. 確かめる

### 3.1 Suppliers（表編集）

1. **読み込む** を押す。29 行（Northwind の既定）が出る
2. ある行の値を変える。セルが黄色になる（変更前の値は出さないが、表の中に持っている）
3. **行を追加** で空の行を足し、`CompanyName` を入れる（`SupplierID` は空のまま。DB が採番する）
4. ある行の **削除** を押す。表から消え、上の行数の「削除」が増える（消した行は表に持っていて、更新で送る）
5. **更新する** を押す。「追加 N 行・変更 N 行・削除 N 行を更新しました。」と出て、読み込み直される

- **変更を取り消す** で、追加は消え、削除は戻り、値も戻る
- **DB を書き換える。** 確かめたら、足した行を削除し、変えた値を戻して、もう一度更新する
- 失敗したときは、画面の赤い枠に理由が出る（業務エラーはリソース サーバの `errorMessageID` など）。
  リソース サーバが動いていない・証明書を信頼していないときは、通信の例外の文言が出る（理由は DevTools の Console）

### 3.2 Shippers（CRUD）

1. 一覧に 3 行（Northwind の既定）が出る。**新規** で、`CompanyName`・`Phone` を入れて **保存**。一覧に戻り、採番された行が出る
   （`CompanyName` が空なら、W0004 が出る）
2. 一覧の `ShipperID` を選び、値を変えて **保存**。変えた欄は黄色の枠になる。変えずに保存すると「変更がありません。」
3. **楽観排他**：同じ行を 2 つのタブで開き、片方で保存してから、もう片方で保存（または削除）する。
   **W0002（他のユーザによって更新・削除されています）** が出る。リソース サーバは、画面に出していない変更前の値（`ocels`）を WHERE に使っている
4. **削除** で消える。**編集してから削除しても、取得時の値で消す**（`DTTableBinder.deleteRow` が変更を取り消してから Deleted にする。画面では、削除は変更を捨てる）

- **DB を書き換える。** 確かめたら、足した行を削除する

### 3.3 Products（表編集・選択肢付き）

**Suppliers・Shippers はマスタそのもので、`CompanyName` はその会社の名前である**（ほかの表を指す列ではないので、ドロップダウンにしない）。
ドロップダウンは、ほかのマスタを指す列（外部キー）に使う。Products の `SupplierID`（Suppliers）と `CategoryID`（Categories）がそれに当たる。

1. **読み込む** を押す。77 行（Northwind の既定）が出る。`SupplierID`・`CategoryID` は名前（と ID）のドロップダウン、`Discontinued` はチェックボックス
2. **行を追加** で、`ProductName` を入れ、`SupplierID`・`CategoryID` を選んで **更新する**（`ProductName` が空なら W0004。値の無い列は DB の既定値になる）
3. ドロップダウンを変える・チェックを付けると、その欄が黄色になる。**更新する** で入る
4. 楽観排他は Suppliers と同じ（2 つのタブで読み込み、片方で更新してから、もう片方で更新すると W0002）

- **選択肢（Suppliers・Categories）は更新しない。** リソース サーバは一覧と一緒に、ID と名前だけの表として返し、画面は Products の表だけを送り返す
- **注文（Order Details）が参照している商品は消せない**（外部キーの制約。リソース サーバのエラーになる）。消すのは、足した行だけにする
- **DB を書き換える。** 確かめたら、足した行を削除する
- リソース サーバは、SQL 定義 `DaoProducts_D2_Select.xml`・`DaoProducts_D3_Update.xml` を `C:\root\files\resource\Sql` から読む（`appsettings.json` の `SqlTextFilePath`）。
  `C:\root` がリポジトリの `root` の写しなら、この 2 つを写す

## 4. 作り

### 4.1 汎用 DTO の TypeScript 版を、ソースで使う

**`JS/Libraries/TS` の `src` を、Vite の alias（`vite.config.ts`）と TypeScript の `paths`（`tsconfig.app.json`）で直に読む。**
`npm run build` の `dist` を使わないので、ライブラリを直せば、そのまま画面に効く（`dist` を作り忘れて古いものを使うことが無い）。
JavaScript で使うときの形は、`JS/Libraries/TS/README.md` 4 節。

### 4.2 値が変わったら描き直す・入力欄

- **`DTTableBinder` は値を自分の中で変える**（React の state ではない）。変わったことを知らせる口（`subscribe`・`version`）を、
  `useSyncExternalStore` で受けて描き直す（`src/binding.ts` の `useBinder`）
- **入力欄は、打つたびではなく、欄を離れたとき（または Enter）に行へ入れる**（`src/CellInput.tsx`。Blazor の `@bind` と同じ）。
  打つたびに入れると、入れた値を揃えて見せ直すため、途中の入力が消える（Decimal の `10.50` は同じ値の `10.5` に戻り、続きを打てない）
- **行の `key` に、行の位置を使わない**（`src/binding.ts` の `rowKey`）。行を削除すると、別の行の入力欄が使い回される
- ルータのライブラリは使わない（`src/router.ts`。URL のパスで画面を選ぶ）

## 5. 発行（Release）

`npm run build` で `dist` に出る（`tsc -b` の型の検査を含む）。`dist` はコミットしない。
