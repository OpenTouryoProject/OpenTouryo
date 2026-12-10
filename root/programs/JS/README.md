# 汎用 DTO（DTTables）で、リソース サーバとフロントエンドの間を受け渡す

**DB から読んだ表を、リソース サーバが汎用 DTO（`DTTables`）の JSON で返し、フロントエンド（Blazor・React・Flutter）が画面の表にバインドして編集し、
行の状態（追加・変更・削除）と変更前の値を付けて送り返す。リソース サーバは、それを DataTable に戻して、RowState で一括更新する。**（#573）

画面ごとに DTO のクラスを作らなくてよい。列の名前と型は表が持っているので、**画面は受けた表（DB）から列を知る。**
楽観排他に要る「変更前の値」も、画面に出さずに運ぶ。

```text
 リソース サーバ（C#・Open棟梁）                                フロントエンド
 ┌──────────────────────────────┐   POST …/SelectAll ┌─────────────────┐
 │ DataTable（Dao で読む）           │ ───────────────────▶      │ DTTables.fromJson                │
 │   → DTTable.FromDataTable(dt,    │  { "表": "<DTTables   │                       → DTTableBinder（画面の表）      │
 │        keepOriginal: true)        │       の JSON>" }     │                          行の追加・変更・削除           │
 │   → DTTables.DTTablesToJson      │                       │                      （削除行・変更前の値は隠して持つ） │
 │                                   │   POST …/BatchUpdate │                     │                                  │
 │ DTTables.JsonToDTTables           │ ◀───────────────────      │ DTTables.tableToJson             │
 │   → DTTable.ToDataTable()        │  { "表": "<DTTables   │                     │                                  │
 │   → RowState で INSERT・UPDATE・ │       の JSON>" }     │                     │                                  │
 │     DELETE（WHERE は Original）   │                       │                     │                                  │
 └──────────────────────────────┘                     └─────────────────┘
```

| 場所 | 中身 |
|---|---|
| `CS/Frameworks/Infrastructure/Public/Dto`（`OpenTouryo.Public`） | **リソース サーバ側の DTO の本体**（`DTTables`・`DTTable`・`DTRow`・`DTColumn`）。JSON の形の一次情報は `DTTables.cs` の「JSON」の節 |
| [`Libraries/CS`](Libraries/CS/README.md) | **Blazor（C#）** 向け。本体のソースをリンクし、表へのバインドの補助を足したもの |
| [`Libraries/TS`](Libraries/TS/README.md) | **TypeScript・JavaScript**（React など）向け |
| [`Libraries/Dart`](Libraries/Dart/README.md) | **Dart**（Flutter）向け |
| [`Samples/App_Blazor`](Samples/App_Blazor/README.md)・[`App_React`](Samples/App_React/README.md)・[`App_Flutter`](Samples/App_Flutter/README.md) | サンプル。3 つとも同じ画面（Suppliers の表編集・Shippers の CRUD・Products の表編集（選択肢付き）） |
| `CS/Samples4NetCore/Backend/ASPNETWebService` | サンプルのリソース サーバ（`BatchUpdateController`・`ShippersController`・`ProductsController`） |

> **ここでの「JS」は altJS を指す。** ブラウザなどで動かすために JavaScript へ変換して使う言語（TypeScript・Dart など）と、
> WebAssembly で動く言語・フレームワーク（Blazor など）の総称である。

---

## 1. JSON の形

**どの言語の版も、同じ JSON を読み書きする**（プロパティの並びまで同じ。6 節の見本を、C#・TypeScript・Dart のテストが読んで確かめる）。

```json
{ "tbls": [ {
    "tbl": "Products",
    "korg": true,
    "cols": [ { "name": "ProductID", "type": "Int32" }, { "name": "ProductName", "type": "String" }, … ],
    "rows": [
      { "cels": ["1", "Chai", …],  "ocels": null,              "state": 16 },
      { "cels": ["2", "Chang2", …], "ocels": ["2", "Chang", …], "state": 4 },
      { "cels": [null, "New", …],  "ocels": null,              "state": 2 } ] } ] }
```

| 項目 | 中身 |
|---|---|
| `tbl` | 表の名前（英数字・`_`・`-`） |
| `korg` | 変更前の値を持つか（`keepOriginal`）。**真なら、受けた側も変更前の値を持ちながら編集する** |
| `cols` | 列の名前と型（`Boolean`・`ByteArray`・`Char`・`DateTime`・`Decimal`・`Double`・`Int16`・`Int32`・`Int64`・`Single`・`String`） |
| `cels` | セル。**すべて文字列**（null は null）。数値はカルチャに依存しない形（小数点は「.」）、日時は `yyyy-MM-ddTHH:mm:ss.fffffff`、バイト列は Base64 |
| `ocels` | 変更前のセル。**変更前の値を持つ行（変更した行）にだけ付き**、ほかは null |
| `state` | 行の状態。`2` 追加（Added）・`4` 変更（Modified）・`8` 削除（Deleted）・`16` 変更なし（Unchanged） |

- **サンプルのリソース サーバは、この JSON を、さらに JSON の文字列として包んで受け渡す**（`{ "products": "<この JSON>" }`）。
  受けた側は 2 回読む（各フロントエンドの `postForTables`）。送るときも、同じく文字列にして包む
  - **包むのは、サンプルの約束である**（#570 の `BatchUpdateController` で決め、#573 の口もそれに合わせた）。
    `DTTables.DTTablesToJson` が作った文字列を、そのまま運ぶので、**リソース サーバの直列化の設定（camelCase・null の扱いなど）の影響を受けない**。
    1 つの応答に、表と一緒に別の値（件数など）を並べられる
  - **代わりに、包まずに返すこともできる。** C# の `DTTables.ToJsonObject()` は、プレーンなクラス（`JsonTables`）を返すので、
    コントローラの戻り値にすれば、そのまま JSON になる（`DTTables.cs` の「JSON」の節）。受けた側は、TypeScript・Dart なら `DTTables.fromJsonObject` で読める。
    **ただし、サンプルでは試していない**（直列化の設定で `"ocels": null` が落ちる・名前が変わるなどしても、読めるかは確かめていない）
- 1 つの `DTTables` に、**表をいくつでも入れられる**（4.3 節の選択肢の表）

---

## 2. リソース サーバ（C#）

`OpenTouryo.Public` の `Touryo.Infrastructure.Public.Dto` を使う。サンプルは `ASPNETWebService` の `ProductsController`・`ProductsLayerB`（全体は 2.4 節）。

### 2.1 返す（一覧）

```csharp
// B 層で、Dao で DataTable に読む（自動生成 Dao の D2_Select など）
DataTable dt = new DataTable("Products");
new DaoProducts(this.GetDam()).D2_Select(dt);

// IDENTITY の列は、追加した行が仮の番号を持てるよう、負値で採番させておく（送り返すときは空になる）
DataColumn pk = dt.Columns["ProductID"];
pk.AutoIncrement = true; pk.AutoIncrementSeed = -1; pk.AutoIncrementStep = -1;

// コントローラで、DTTables の JSON にする
DTTables dtts = new DTTables();
dtts.Add(DTTable.FromDataTable(dt, keepOriginal: true));   // ★ 編集させる表は true
return this.Content(JsonConvert.SerializeObject(
    new { Products = DTTables.DTTablesToJson(dtts) }, this.JSS));   // JSS は camelCase の設定（"products" になる）
```

- **編集させる表は `keepOriginal: true` で作る。** 偽だと、フロントエンドは変更前の値を持たず、全列で楽観排他を組めない（#567）。
  timestamp の列で排他するなら偽でもよい
- 表の名前（`DataTable` の名前）が、JSON の `tbl` になる。フロントエンドはこの名前で表を引く

### 2.2 受ける（一括更新）

```csharp
// コントローラ：{ "products": "<DTTables の JSON>" } を受け、編集の対象の表だけを DataTable に戻す
DTTables dtts = DTTables.JsonToDTTables(param.Products);
DataTable dt = null;
foreach (DTTable t in dtts) { if (t.TableName == "Products") { dt = t.ToDataTable(); break; } }
```

**`ToDataTable` は、行の状態と変更前の値を、DataTable の `RowState` と `DataRowVersion.Original` に戻す**（#544・#567・#760）。
あとは、普通の DataTable の一括更新と同じに書ける（[`opentouryo-batch-update`](https://github.com/OpenTouryoProject/OpenTouryoCodingAgentAssets) のスキル）。

```csharp
// B 層：Deleted → Added・Modified の順に流す
foreach (DataRow dr in dt.Rows)
{
    switch (dr.RowState)
    {
        case DataRowState.Deleted:   // 削除行は現在値を持たない。Original から読む
            dao.PK_ProductID = dr["ProductID", DataRowVersion.Original];
            if (dao.S4_Delete() == 0) throw new BusinessApplicationException("W0002", "他のユーザによって削除されています。", "-");
            break;
        case DataRowState.Added:     // 値の無い列は設定しない（DB の既定値・IDENTITY に任せる）
            dao.ProductName = dr["ProductName"];
            dao.D1_Insert();
            break;
        case DataRowState.Modified:  // WHERE ＝ 取得時の値（Original）、SET ＝ 変更後の値（Current）
            dao.PK_ProductID = dr["ProductID", DataRowVersion.Original];
            dao.ProductName  = dr["ProductName", DataRowVersion.Original];
            dao.Set_ProductName_forUPD = dr["ProductName"];
            if (dao.D3_Update() == 0) throw new BusinessApplicationException("W0002", "他のユーザによって更新されています。", "-");
            break;
    }
}
```

- **更新・削除が 0 件なら、他者が先に変えた（楽観排他）。** 業務例外にして、トランザクションをロールバックする
- **WHERE に NULL を渡すときは `null`**（自動生成 Dao の動的 SQL は `IS NULL` に落ちる）。`DBNull` だと `= NULL` になり、一致しない（`ProductsLayerB.ToWhereValue`）
- **フロントエンドが送った表のうち、読むのは編集の対象だけにする。** 選択肢の表などが入っていても無視する（4.3 節。マスタを更新させない）

### 2.3 業務エラーと、HTTP

| 約束（サンプル） | 中身 |
|---|---|
| 業務エラー | **HTTP は 200 のまま**、本文に `{ "errorMessageID", "errorMessage", "errorInfo" }` を返す。フロントエンドは本文を見て分ける |
| CORS | ブラウザから直に呼ぶので、`Startup.cs` で許す（サンプルは `AllowAnyOrigin`。資格情報（Cookie）は送らせない） |
| 認証 | Bearer（サンプルは無くても通す）。Cookie を使わないので、CSRF の対策は要らない（`BatchUpdateController` の remarks） |

### 2.4 サンプルの API

| 口 | 要求 | 応答 |
|---|---|---|
| `api/batchupdate/SelectAll`・`BatchUpdate`（Suppliers） | 一覧は空、更新は `{ "suppliers": "<DTTables>" }` | `{ "suppliers": "<DTTables>" }`・`{ "insertCount", "updateCount", "deleteCount" }` |
| `api/shippers/SelectAll`・`Select`・`Insert`・`Update`・`Delete`（1 件ずつ） | `Select` は `{ "shipperID": n }`（**省くと行の無い表＝列の定義だけ**。新規の画面が使う）、ほかは 1 行の `{ "shippers": "<DTTables>" }` | 一覧・1 件は `{ "shippers": "<DTTables>" }` |
| `api/products/SelectAll`・`BatchUpdate`（選択肢付き） | 更新は `{ "products": "<DTTables>" }`（Products の表だけを読む） | 一覧は Products・Suppliers・Categories の 3 つの表 |

---

## 3. フロントエンド

**どの言語の版も、同じ使い方・同じ規則である。** 違うのは、画面の描き直し方（3.3 節・3.5 節）だけ。

### 3.0 ライブラリにあるもの・サンプルから写すもの

**DTO と、表へのバインドの補助（`DTTableBinder`・`DTRowBinder`）は、ライブラリにある。**
**リソース サーバの呼び出しと、画面の部品は、サンプルの中にある。** 自分のアプリで使うときは、サンプルから写して直す
（ライブラリは UI のフレームワークにも、HTTP の呼び出し方にも依存させていない）。下の例も、これらを使っている。
**リソース サーバの呼び出しをライブラリへ移す件と、この文書に書いていない使い方（Bearer・大量の行・`DataSet`）は #761。**

| 補助 | 何をするか | Blazor（`Samples/App_Blazor`） | React（`Samples/App_React`） | Flutter（`Samples/App_Flutter`） |
|---|---|---|---|---|
| リソース サーバの呼び出し | POST し、**HTTP 200 の業務エラー**（`errorMessageID`）を例外にする。包まれた表の JSON を 2 回読む | `Services/DtoApi.cs`（`DtoApi`・`PostAsync`・`PostForTablesAsync`・`ToJson`） | `src/dtoApi.ts`（`post`・`postForTables`） | `lib/dto_api.dart`（`DtoApi`・`post`・`postForTables`） |
| 値が変わったら描き直す | — （Blazor はイベントの後に描き直す） | `src/binding.ts`（`useBinder`） | `lib/widgets.dart`（`BinderNotifier`） |
| 欄を離れたときに入れる入力欄 | — （`@bind` がそうする） | `src/CellInput.tsx`（`CellInput`） | `lib/widgets.dart`（`CellField`・`commitEditing`） |
| 行の key | — （入力欄を毎回、行の値から描くので、位置で使い回しても値はずれない） | `src/binding.ts`（`rowKey`） | `lib/table_editor.dart`（`_rowKey`） |
| 表編集の画面の部品（ボタン・セルの出し分け・選択肢） | `Pages/Suppliers.razor`・`Products.razor` | `src/TableEditor.tsx` | `lib/table_editor.dart` |

| 操作 | Blazor（C#） | TypeScript・JavaScript | Dart（Flutter） |
|---|---|---|---|
| 受ける | `DTTables.JsonToDTTables(json)[名前]` | `DTTables.fromJson(json).get(名前)` | `DTTables.fromJson(json).get(名前)` |
| 画面の表にする | `new DTTableBinder(表)` | `new DTTableBinder(表)` | `DTTableBinder(表)` |
| 列・画面に出す行 | `Columns`・`Rows` | `columns`・`rows` | `columns`・`rows` |
| セルを読む・入れる | `row["列"]`・`row["列"] = 入力` | `row.get("列")`・`row.set("列", 入力)` | `row.get('列')`・`row.set('列', 入力)` |
| 入力の誤り | `row.GetError("列")`・`HasErrors` | `row.getError("列")`・`hasErrors` | `row.getError('列')`・`hasErrors` |
| 変えたセルか | `row.IsModified("列")` | `row.isModified("列")` | `row.isModified('列')` |
| 行の追加・削除 | `AddRow()`・`DeleteRow(row)` | `addRow()`・`deleteRow(row)` | `addRow()`・`deleteRow(row)` |
| 取り消す・確定する | `RejectChanges()`・`AcceptChanges()` | `rejectChanges()`・`acceptChanges()` | `rejectChanges()`・`acceptChanges()` |
| 行数（状態ごと） | `CountRows(DTRowState.Added \| …)` | `countRows(DTRowState.Added \| …)` | `countRows({DTRowState.added, …})` |
| 送る形にする | `DTTables.DTTablesToJson`（表を `DTTables` に入れて） | `DTTables.tableToJson(binder.table)` | `DTTables.tableToJson(binder.table)` |

### 3.1 共通の規則

- **画面に出すのは、削除されていない行だけ。** 削除した行と変更前の値は、表の中に持って送り返す（画面には出さない）
- **セルは文字列で読み書きする。** 入力欄の値をそのまま渡せる。**列の型の値にできない入力は、行に入れずに誤りとして持つ**（`getError`。誤りの欄は入力のまま見せる）。
  **`hasErrors` が真のうちは送らない**
- **同じ値を入れても、行は変更にならない**（`10.5` に `10.50` を入れるなど）。触っただけの行は送らない
- **空の入力は null**（文字列の列も、既定では。DB で NULL の列は、画面では空になる）
- **追加した行を削除すると、表から取り除く**（送り返さない）。**変更した行を削除すると、変更を取り消してから削除にする**（画面では、削除は変更を捨てる）
- **IDENTITY の列は入力させず、追加した行は空のまま送る**（DB が採番する）。**更新の後は `acceptChanges` ではなく、読み込み直す**（採番された値を得るため）

### 3.2 Blazor（C#）

```razor
@using Touryo.Infrastructure.Public.Dto
@using Touryo.Frontend.Dto.Binding
@inject DtoApi Api   @* サンプルから写す（3.0 節）。Program.cs で AddScoped<DtoApi>() する *@

@if (_binder != null)
{
    @foreach (DTRowBinder row in _binder.Rows)
    {
        <tr>
            @foreach (DTColumn col in _binder.Columns)
            {
                string c = col.ColName;
                @* @bind は欄を離れたときに入れる *@
                <td><input @bind="row[c]" title="@row.GetError(c)" /></td>
            }
            <td><button @onclick="() => _binder.DeleteRow(row)">削除</button></td>
        </tr>
    }
}

@code {
    DTTableBinder? _binder;

    async Task LoadAsync()
    {
        DTTables dtts = await Api.PostForTablesAsync(url + "SelectAll", null, "products");
        _binder = new DTTableBinder(dtts["Products"]);
    }

    async Task UpdateAsync()
    {
        if (_binder!.HasErrors) { /* 誤りを出して送らない */ return; }
        await Api.PostAsync(url + "BatchUpdate", new { products = DtoApi.ToJson(_binder.Table) });
        await LoadAsync();   // 採番された値を得るため、読み込み直す
    }
}
```

- `Libraries/CS/OpenTouryo.Frontend.Dto` をプロジェクト参照する。**`OpenTouryo.Public.dll` は WebAssembly に載らない**（SqlClient などに依存する）ので、本体のソースをリンクしてある
- 発行は `TrimMode=partial`（既定）のまま。`full` にしない（`Libraries/CS/README.md` 4 節）

### 3.3 React（TypeScript）

```tsx
import { useSyncExternalStore } from "react";
import { DTTables, DTTableBinder } from "opentouryo-frontend-dto";
import { post, postForTables } from "./dtoApi";   // サンプルから写す（3.0 節）
import { rowKey } from "./binding";               // 同上
import CellInput from "./CellInput";              // 同上

const dtts = await postForTables(url + "SelectAll", undefined, "products");
const binder = new DTTableBinder(dtts.get("Products"));

function Grid({ binder }: { binder: DTTableBinder }) {
  useSyncExternalStore(binder.subscribe, () => binder.version);   // 値が変わったら描き直す
  // 行の key は、行ごとに振った番号（行の位置にしない）。入力欄は、欄を離れたときに行へ入れる
  return (
    <tbody>
      {binder.rows.map((row) => (
        <tr key={rowKey(row)}>
          {binder.columns.map((col) => (
            <td key={col.colName}>
              <CellInput value={row.get(col.colName)} onCommit={(text) => row.set(col.colName, text)} />
            </td>
          ))}
          <td><button onClick={() => binder.deleteRow(row)}>削除</button></td>
        </tr>
      ))}
    </tbody>
  );
}

// 送る
if (!binder.hasErrors) await post(url + "BatchUpdate", { products: DTTables.tableToJson(binder.table) });
```

- `Libraries/TS` を、Vite の alias と tsconfig の `paths` で、ソースのまま使う（`App_React` の `vite.config.ts`）
- **入力は打つたびではなく、欄を離れたときに入れる**（`App_React` の `src/CellInput.tsx`）。打つたびに入れると、揃えて見せ直した値で途中の入力が消える
- **行の `key` に行の位置を使わない**（`src/binding.ts` の `rowKey`）。追加した行は主キーが空なので、主キーも使えない

### 3.4 JavaScript（ビルドしない）

`Libraries/TS` で `npm run build` した `dist` を置き、ES モジュールとして読む。使い方は TypeScript と同じ（型の注釈が無いだけ）。

```html
<script type="module">
  import { DTTables, DTTableBinder } from "./dist/index.js";
  // json はリソース サーバから受けた DTTables の JSON（包まれていれば、中の文字列）。render は自分で書く描画
  const binder = new DTTableBinder(DTTables.fromJson(json).get("Products"));
  binder.subscribe(() => render(binder));   // 値が変わったら描き直す
  input.addEventListener("change", (e) => binder.rows[0].set("ProductName", e.target.value));   // change は欄を離れたとき
  const body = JSON.stringify({ products: DTTables.tableToJson(binder.table) });                 // 送る
</script>
```

### 3.5 Flutter（Dart）

```dart
import 'package:opentouryo_frontend_dto/opentouryo_frontend_dto.dart';
import 'dto_api.dart';   // サンプルから写す（3.0 節）。DtoApi
import 'widgets.dart';   // 同上。BinderNotifier・CellField・commitEditing（_rowKey は table_editor.dart）

final dtts = await api.postForTables('${url}SelectAll', null, 'products');
final notifier = BinderNotifier(DTTableBinder(dtts.get('Products')));   // ChangeNotifier で包む

ListenableBuilder(                    // 値が変わったら描き直す
  listenable: notifier,
  builder: (context, _) => DataTable(
    columns: [for (final c in notifier.binder.columns) DataColumn(label: Text(c.colName))],
    rows: [
      for (final row in notifier.binder.rows)
        DataRow(key: ValueKey(_rowKey(row)), cells: [  // 行の位置を key にしない（行ごとに振った番号）
          for (final c in notifier.binder.columns)
            DataCell(CellField(id: 'cell-${c.colName}', value: row.get(c.colName), onCommit: (t) => row.set(c.colName, t))),
        ]),
    ],
  ),
);

// 送る（ボタンを押してもフォーカスが外れないことがあるので、先に外して入力を行に入れる）
await commitEditing(context);
if (!notifier.binder.hasErrors) {
  await api.post('${url}BatchUpdate', {'products': DTTables.tableToJson(notifier.binder.table)});
}
```

- `Libraries/Dart` を `pubspec.yaml` にパスで足す。**Flutter には依存しない**（変わったことを知らせる口は `addListener`）
- Flutter Web は画面を canvas に描く。**`SemanticsBinding.instance.ensureSemantics()` で Semantics を出す**と、スクリーン リーダーで読め、E2E も部品を探せる（`App_Flutter` の README 4.2 節）

### 3.6 型の違い（言語ごと）

| | C# | TypeScript・JavaScript | Dart |
|---|---|---|---|
| セルの持ち方 | 型の付いた値（`DTRow`）。`DTRowBinder` が文字列にして読み書きする | **JSON の文字列のまま**（`number` は Decimal・2^53 を超える整数を丸める） | **JSON の文字列のまま**（Web では `int` も JavaScript の数になる） |
| 受けた値 | 型に直す | **揃えずにそのまま持ち、そのまま送り返す** | 同左 |
| 入力 | `DTColumn` が読める形に直す | C# が読める形に揃える（`normalizeCell`） | 同左 |
| 日時の入力 | `yyyy-MM-dd`・`yyyy-MM-ddTHH:mm(:ss)`・ISO 8601 | 同左（**時差 `+09:00` は受けない**。C# がサーバの地方時に変えて読むため） | 同左 |

---

## 4. よくある形

### 4.1 表編集（一覧で、追加・変更・削除をまとめて送る）

一覧を 1 つの表で受け、`DTTableBinder` を画面の表にバインドし、**更新する** で表をまるごと送る。
**送るのは表全体**（変更していない行も含む）。リソース サーバは `RowState` で振り分けるので、変更していない行は何もしない。
サンプル：Suppliers（`BatchUpdateController`）。

### 4.2 1 件の追加・更新・削除（CRUD）

**1 行の表**を受けて入力欄にバインドし、追加・更新・削除の状態を付けた 1 行を送る。

- **新規の画面も、行の無い表（列の定義だけ）を受けてから `addRow` する。** 画面は列の名前と型を DB から知る
- 更新は変更前の値（`ocels`）付きで送るので、リソース サーバは楽観排他を組める
- サンプル：Shippers（`ShippersController`）

### 4.3 外部キーの列を、ドロップダウンで選ぶ（選択肢の表を添える）

**一覧と一緒に、選択肢の表（ID と名前だけ）を同じ `DTTables` に入れて返す。** 画面は、選択肢の表を読むだけで、送り返すのは編集の対象の表だけ。

- 選択肢の表は `keepOriginal: false` でよい（送り返されない）
- **リソース サーバは、受けた `DTTables` から編集の対象の表だけを読む。** 選択肢の表が入っていても無視する（マスタを更新させない）
- マスタそのもの（Suppliers の `CompanyName` など）は、ほかの表を指す列ではないので、ドロップダウンにしない
- サンプル：Products（`ProductsController`。`SupplierID`・`CategoryID`）

---

## 5. 落とし穴

| 起きること | 原因 | 対処 |
|---|---|---|
| 全列で楽観排他を組むと、更新・削除が必ず 0 件（W0002）になる | リソース サーバが `keepOriginal: false` で返し、変更前の値が運ばれていない | 編集させる表は `FromDataTable(dt, true)` で作る（2.1 節） |
| 変更が無いはずの行が更新される・WHERE が一致しない | NULL の列の WHERE に `DBNull` を渡している（`= NULL`） | WHERE には `null` を渡す（2.2 節） |
| 追加した行を消したのに、リソース サーバで DELETE が流れる | 追加した行を Deleted にして送っている | `deleteRow` を使う（追加した行は表から取り除く） |
| 打っている途中の入力が消える（`10.50` が `10.5` に戻るなど） | 打つたびに `set` している | 欄を離れたとき（Enter）に `set` する（3.3 節） |
| 行を削除すると、別の行の入力欄に前の値が残る | 行の `key` が位置 | 行ごとに振った番号を `key` にする（3.3 節） |
| 更新の後、追加した行の ID が空のまま | `acceptChanges` で確定している | 読み込み直す（3.1 節） |
| マスタが勝手に増える・変わる | 選択肢の表も更新の対象にしている | 編集の対象の表だけを読む（4.3 節） |
| 応答は 200 なのに、更新されていない | 業務エラーは本文で返る | 本文の `errorMessageID` を見る（2.3 節。各サンプルの `DtoApi`） |

---

## 6. 確かめ方

| 何を | どこで | 回し方 |
|---|---|---|
| リソース サーバ側の DTO（JSON の往復・`ToDataTable`） | `CS/Frameworks/Tests/NUnit/TestPublic/Dto` | `2_RunAllTests.ps1`（基盤のテスト） |
| Blazor 向けの補助 | `Libraries/CS` | `dotnet test OpenTouryo.Frontend.Dto.sln` |
| TypeScript 版 | `Libraries/TS` | `npm test` |
| Dart 版 | `Libraries/Dart` | `dart test` |
| **C#・TypeScript・Dart の版の JSON の形が同じこと** | `Libraries/TS/tests/fixtures` の見本を、C#（`InteropTests`）・TypeScript・Dart のテストが読む | 上の 3 つ（`Libraries/TS/README.md` 3 節） |
| Flutter の画面 | `Samples/App_Flutter/test` | `flutter test`（通信を差し替える） |
| 画面とリソース サーバ | 各サンプルの README の 3 節 | 手で確かめる（`StartUp.bat`） |

- **`JS` フォルダは、`1_BuildAll.ps1`・`2_RunAllTests.ps1` の対象外である。** 基盤の `Public/Dto/DT*.cs` を変えたら、上の 3 つのライブラリのテストも回すこと
