# 汎用 DTO の TypeScript 版（React など向け。opentouryo-frontend-dto）

**リソース サーバが返す汎用 DTO（`DTTables`）の JSON を、ブラウザの画面（React など）で受け、表で編集して送り返すためのライブラリ**（#573）。
**リソース サーバ側とフロントエンド側の使い方の全体は [`JS/README.md`](../../README.md)**（汎用 DTO の受け渡し）。
C# 版（[`JS/Libraries/CS`](../CS/README.md)。Blazor 向け）と同じ振る舞いにしてある。

| フォルダ | 中身 |
|---|---|
| `src` | ライブラリ。DTO の本体（`DTTables`・`DTTable`・`DTRow`・`DTColumn`）と、表へのバインドの補助（`binding/`） |
| `tests` | Vitest のテスト。`tests/fixtures` は C# 版のテストと共有する JSON の見本 |
| `dist` | `npm run build` の出力（**コミットしない**） |

## 1. 作り

- **JSON の形（`tbls`・`cols`・`rows`・`cels`・`ocels`・`state`・`korg`）は、リソース サーバ（C# の `DTTables.cs` の「JSON」の節）と同じ。**
  プロパティの並びまで同じにしてあり、見本（`tests/fixtures`）で両方のテストが確かめる（3 節）
- **セルは、JSON の形（文字列）のまま持つ。** JavaScript の `number` は、Decimal と 2^53 を超える整数を丸める。
  リソース サーバから受けた値は、そのまま持ち、そのまま送り返す
- **入力は、C# が読める形に揃えて入れる**（`normalizeCell`）。読めない入力は `DTValueError` で、行に入れない。
  数値はカルチャに依存しない形（小数点は「.」。桁区切りは不可）、日時は C# の `"o"` 書式（`yyyy-MM-ddTHH:mm:ss.fffffff`）。
  **日時の時差（`+09:00` など）は受けない**（C# は時差付きの値をサーバの地方時に変えて読むので、どの時刻になるかが画面から分からない）
- **表へのバインドの補助（`DTTableBinder`・`DTRowBinder`）は、C# 版と同じ規則**
  - **画面に出すのは、削除されていない行だけ。** 削除した行（Deleted）と変更前の値（Original）は表の中に持ち、送り返す
  - **セルは文字列で読み書きする**（`row.get(列名)`・`row.set(列名, 入力)`）。列の型の値にできない入力は行に入れず、`getError` で返す
  - 追加した行の削除は表から取り除き、変更した行の削除は変更を取り消してから Deleted にする
- **UI のライブラリには依存しない。** 変わったことを知らせる口（`subscribe`・`version`）だけを持つ（4 節）
- `enum` は使わない（`DTType`・`DTRowState` は定数のオブジェクト）。型を消すだけで JavaScript になる形にしてある

## 2. ビルドとテスト

**`1_BuildAll.ps1`・`2_RunAllTests.ps1` の対象外である**（`JS` フォルダはスクリプトの外）。Node.js（v24 で確かめた）が要る。

```powershell
cd root\programs\JS\Libraries\TS
npm install
npm test             # Vitest
npm run typecheck    # 型の検査（src と tests）
npm run build        # dist に .js（ES モジュール）と .d.ts を出す
```

- **C# の `Public/Dto/DT*.cs` の JSON の形を変えたら、ここと C# 版の両方を回すこと**（3 節）

## 3. C# 版・Dart 版と JSON の形が一致すること

**見本の JSON（`tests/fixtures`）を、C#・TypeScript・Dart（[`JS/Libraries/Dart`](../Dart/README.md) の `test/interop_test.dart`。TypeScript 版と同じ確かめ方）のテストが読む。**

| 見本 | 中身 | C# 版のテスト（`InteropTests`） | TypeScript 版のテスト（`interop.test.ts`） |
|---|---|---|---|
| `server.json` | リソース サーバが返す形（すべての型の列・すべての行の状態） | C# の `DTTablesToJson` の出力と一字一句同じ | 読んで書くと一字一句同じ |
| `edited.json` | `server.json` を読み、決まった編集をして送り返す形 | C# の `DTTableBinder` で同じ編集をした出力と同じ。`ToDataTable` で戻した行の状態・変更前の値 | TypeScript の `DTTableBinder` で同じ編集をした出力と同じ |

- **見本は C# の出力で作る。** 形を意図して変えたときは、`JS/Libraries/CS` で環境変数 `OT_WRITE_FIXTURES=1` を付けて `dotnet test` を回すと書き直される。そのあと、ここと Dart 版のテストを回す
- 編集の手順を変えるときは、3 つのテスト（`InteropTests.EditLikeTypeScript`・`interop.test.ts`・Dart の `interop_test.dart`）を同じに直す

## 4. 使い方

### React

```tsx
import { useSyncExternalStore } from "react";
import { DTTables, DTTableBinder, DTRowState } from "opentouryo-frontend-dto";

// 受ける：リソース サーバの JSON（DTTables.DTTablesToJson の結果）
const binder = new DTTableBinder(DTTables.fromJson(json).get("Products"));

function Grid({ binder }: { binder: DTTableBinder }) {
  // 値が変わったら描き直す
  useSyncExternalStore(binder.subscribe, () => binder.version);

  return (
    <table>
      <tbody>
        {binder.rows.map((row) => (
          <tr key={rowKey(row)}>
            {binder.columns.map((col) => (
              <td key={col.colName}>
                <input defaultValue={row.get(col.colName)} title={row.getError(col.colName) ?? ""}
                       onBlur={(e) => row.set(col.colName, e.target.value)} />
              </td>
            ))}
            <td><button onClick={() => binder.deleteRow(row)}>削除</button></td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}

// 送り返す：誤りが無いことを確かめてから
//   if (binder.hasErrors) { ... }
//   const body = DTTables.tableToJson(binder.table);
//   更新が済んだら binder.acceptChanges()（採番された値が要るなら、読み込み直す）
```

- **入力は、打つたびではなく、欄を離れたときに `set` する。** 打つたびに入れると、入れた値を揃えて見せ直すため、途中の入力が消える
  （Decimal の `10.50` は同じ値の `10.5` に戻る）。上の例は簡単にするため `defaultValue` にしたが、取り消し（`rejectChanges`）で
  入力欄が戻らない。行の値が外から変わったら入力欄も合わせる部品は、`App_React` の `src/CellInput.tsx`
- **行の `key`（上の `rowKey`）に、行の位置を使わないこと**（行を削除すると、別の行の入力欄が使い回される）。
  追加した行は主キーが空なので、主キーも使えない。`WeakMap` で行ごとに番号を振るなどする（`App_React` の例）
- **リソース サーバは `DTTable.FromDataTable(dt, keepOriginal: true)` で作ること。** 偽だと変更前の値を持たず、楽観排他が組めない（#567）

### JavaScript（ビルドしない）

`npm run build` の `dist` を置き、ES モジュールとして読む（型の注釈が無いだけで、使い方は同じ）。

```html
<script type="module">
  import { DTTables, DTTableBinder } from "./dist/index.js";
</script>
```
