# 汎用 DTO の C# 版（Blazor 向け。OpenTouryo.Frontend.Dto）

**リソース サーバが返す汎用 DTO（`DTTables`）の JSON を、Blazor WebAssembly で受け、画面の表で編集して送り返すためのライブラリ**（#573）。
**リソース サーバ側とフロントエンド側の使い方の全体は [`JS/README.md`](../../README.md)**（汎用 DTO の受け渡し）。

| フォルダ | 中身 |
|---|---|
| `OpenTouryo.Frontend.Dto` | ライブラリ。`Public/Dto` の `DT*.cs` をリンクし、表へのバインドの補助（`Binding/`）を足したもの |
| `OpenTouryo.Frontend.Dto.Tests` | NUnit のテスト。`InteropTests` は TypeScript 版（[`JS/Libraries/TS`](../TS/README.md)）と JSON の形が一致することを確かめる |

## 1. 作り

- **DTO の本体（`DTTables`・`DTTable`・`DTRow` など）は、`CS/Frameworks/Infrastructure/Public/Dto/DT*.cs` をリンクしている**（写していない）。
  - `OpenTouryo.Public.dll` は SqlClient・log4net などに依存し、WebAssembly に載せられない。`DT*.cs` が使うのは System.Data と Newtonsoft.Json だけである
  - **JSON の形（`tbls`・`cols`・`rows`・`cels`・`ocels`・`state`）が、リソース サーバと必ず一致する。** 形は `DTTables.cs` の「JSON」の節
  - 名前空間はリソース サーバと同じ `Touryo.Infrastructure.Public.Dto`
- **表へのバインドの補助は `Touryo.Frontend.Dto.Binding`**（`DTTableBinder`・`DTRowBinder`）
  - **画面に出すのは、削除されていない行だけ。** 削除した行（Deleted）と変更前の値（Original）は表の中に持ち、送り返す
  - **セルは文字列で読み書きする**（`row["列名"]`）。Blazor の `@bind` にそのまま使える。変換できない入力は行に入れず、`GetError` で返す
  - 補助は `DTRow` の internal なメンバ（行ステータスの変更など）を使う。**リンクしているから使える**

## 2. ビルドとテスト

**`1_BuildAll.ps1`・`2_RunAllTests.ps1` の対象外である**（`JS` フォルダはスクリプトの外）。
**基盤の `Public/Dto/DT*.cs` を変えたら、ここも回すこと。**

```powershell
cd root\programs\JS\Libraries\CS
dotnet test OpenTouryo.Frontend.Dto.sln
```

- **`InteropTests` は、TypeScript 版と共有する見本の JSON（`JS/Libraries/TS/tests/fixtures`）を読む**（`JS/Libraries/TS/README.md` 3 節）。
  JSON の形を意図して変えたときは、環境変数 `OT_WRITE_FIXTURES=1` を付けて回すと、C# の出力で見本が書き直される。そのあと、TypeScript 版・Dart 版（`JS/Libraries/Dart`）のテストも回す

## 3. 使い方（Blazor）

```razor
@using Touryo.Infrastructure.Public.Dto
@using Touryo.Frontend.Dto.Binding

@foreach (DTRowBinder row in _binder.Rows)
{
    <tr>
        @foreach (DTColumn col in _binder.Columns)
        {
            string colName = col.ColName;
            <td><input @bind="row[colName]" title="@row.GetError(colName)" /></td>
        }
        <td><button @onclick="() => _binder.DeleteRow(row)">削除</button></td>
    </tr>
}

@code {
    // 受ける：リソース サーバの JSON（DTTables.DTTablesToJson の結果）
    DTTableBinder _binder = new DTTableBinder(DTTables.JsonToDTTables(json)[0]);

    // 送り返す：誤りが無いことを確かめてから
    //   if (_binder.HasErrors) { ... }
    //   DTTables dtts = new DTTables(); dtts.Add(_binder.Table);
    //   string body = DTTables.DTTablesToJson(dtts);
    //   更新が済んだら _binder.AcceptChanges();
}
```

- **リソース サーバは `DTTable.FromDataTable(dt, keepOriginal: true)` で作ること。** 偽だと変更前の値を持たず、楽観排他が組めない（#567）
- **追加した行を削除すると、表から取り除く**（送り返さない）。変更した行を削除すると、変更を取り消してから Deleted にする（`DeleteRow` の remarks）
- 日時の列は、既定で `yyyy-MM-ddTHH:mm:ss`（`input type="datetime-local" step="1"` の値と同じ形）。`DateTimeFormat` で変えられる

## 4. 発行（Release）するとき

**Newtonsoft.Json はリフレクションで直列化する。** このライブラリには `IsTrimmable` を付けていない。
Blazor の既定（`TrimMode=partial`）は、`IsTrimmable` の無いアセンブリを削らないので、そのまま動く
（`App_Blazor` の Release の発行で、一覧と一括更新を確かめた）。**`TrimMode=full` にしないこと**
（テンプレートのアプリ自体が、部品のコンストラクタを削られて動かなくなる）。
