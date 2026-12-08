# App_Blazor（汎用 DTO を表にバインドする Blazor のサンプル）

**リソース サーバが返す汎用 DTO（`DTTables`）の JSON を、Blazor WebAssembly の画面にバインドし、編集して送り返す**（#573）。
DTO と表へのバインドの補助は [`JS/Libraries/CS`](../../Libraries/CS/README.md)（`OpenTouryo.Frontend.Dto`）。

| 画面 | 中身 | リソース サーバの口 |
|---|---|---|
| Suppliers（`/suppliers`） | 表編集。一覧を `DTTables` で受け、行の追加・変更・削除をまとめて送る | `BatchUpdateController`（#570）の `SelectAll`・`BatchUpdate` |
| Shippers（`/shippers`・`/shippers/new`・`/shippers/{ID}`） | CRUD。一覧から 1 件を選び、1 行の `DTTables` を入力欄にバインドして、追加・更新・削除する | `ShippersController` の `SelectAll`・`Select`・`Insert`・`Update`・`Delete` |

- **画面は、列の名前と型を、受けた表（DB）から知る。** 新規の画面も `Select`（ShipperID なし＝行の無い表）を受けてから行を足す
- リソース サーバの呼び出しと、業務エラー（応答の本文の `errorMessageID`）の判定は `Services/DtoApi.cs`

## 1. 前提

| 前提 | 確かめ方 |
|---|---|
| SQL Server（Northwind） | `docker ps` に SQL Server のコンテナ（1433）がある |
| リソース サーバ（`CS/Samples4NetCore/Backend/ASPNETWebService`）が `https://localhost:44335` で動いている | `https://localhost:44335/api/batchupdate/test`・`/api/shippers/test` が `test` を返す |
| 開発用の証明書を信頼している | `dotnet dev-certs https --check --trust` |
| .NET 10 SDK | `dotnet --version` |

- **サインインは要らない。** `BatchUpdateController`・`ShippersController` は Bearer が無くても通す（`EnumHttpAuthHeader.None`）
- **CORS は、リソース サーバが任意のオリジンを許している**（`Startup.cs` の `AllowAnyOrigin`）

## 2. 起動する

**`StartUp.bat` をダブルクリックする**（`dotnet run --no-launch-profile --urls http://localhost:5174`。止めるのは Ctrl+C）。
`http://localhost:5174` を開き、左の **Suppliers**・**Shippers** を選ぶ。

- **5174 で動かす。** `SpRp_Blazor`・`SpRp_React` の 5173 と分けた（同時に動かせる）
- URL を bat で渡すのは、`Properties/launchSettings.json` がリポジトリの `.gitignore` の対象で、取得した手元に無いことがあるため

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
4. **削除** で消える。**編集してから削除しても、取得時の値で消す**（`DTTableBinder.DeleteRow` が変更を取り消してから Deleted にする。#760 の回避）

- **DB を書き換える。** 確かめたら、足した行を削除する

## 4. 発行（Release）

`dotnet publish -c Release` の既定（`TrimMode=partial`）で動く（`JS/Libraries/CS/README.md` 4 節）。**`TrimMode=full` にしないこと。**
