// Apache License
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

// ---------------------------------------------------------------
// DTTableBinder・DTRowBinder（表へのバインドの補助）のテスト（#573）
//   C# 版（JS/Libraries/CS の DTTableBinderTests）と同じ観点。
//   リソース サーバは、送り返した JSON の行の状態（state）と変更前の値（ocels）で一括更新する。
// ---------------------------------------------------------------

import { describe, expect, it } from "vitest";
import { DTRowState, DTTableBinder } from "../src/index.js";
import { createServerTable, findRow, sendBack } from "./helpers.js";

const CHANGED = DTRowState.Added | DTRowState.Modified | DTRowState.Deleted;

describe("表示", () => {
  // 根拠：設計（formatCell の remarks。C# 版の DateTimeFormat の既定と同じ）
  it("セルは文字列で読める。null は空、日時は yyyy-MM-ddTHH:mm:ss", () => {
    const binder = new DTTableBinder(createServerTable());

    expect(binder.rows.length).toBe(3);
    expect(binder.columns.map((c) => c.colName)).toEqual(["ID", "Name", "Price", "Released"]);
    expect(binder.rows[0].get("ID")).toBe("1");
    expect(binder.rows[0].get("Price")).toBe("10.5");
    expect(binder.rows[0].get("Released")).toBe("1996-07-04T00:00:00");
    expect(binder.rows[1].get("Name")).toBe("");
    expect(binder.rows[1].get("Price")).toBe("");
  });

  // 根拠：#573（Deleted と Original は保持し、UI には表示しない）
  it("削除した行は画面に出さないが、表には残り、送り返される", () => {
    const binder = new DTTableBinder(createServerTable());

    binder.deleteRow(binder.rows[2]);

    expect(binder.rows.map((r) => r.get("ID"))).toEqual(["1", "2"]);
    expect(binder.countRows(DTRowState.Deleted)).toBe(1);
    expect(findRow(sendBack(binder.table), "3").state).toBe(DTRowState.Deleted);
  });
});

describe("編集", () => {
  // 根拠：設計（DTTables.JsonRow.ocels の remarks。#567）、#573（Original は保持し、UI には表示しない）
  it("値を変えると Modified になり、変更前の値が送り返される（楽観排他の WHERE に使える）", () => {
    const binder = new DTTableBinder(createServerTable());
    const row = binder.rows[0];

    row.set("Price", "12.25");
    row.set("Name", "A2");

    expect(row.rowState).toBe(DTRowState.Modified);
    expect(row.get("Price")).toBe("12.25");
    expect(row.isModified("Price")).toBe(true);
    expect(row.isModified("ID")).toBe(false);

    const sent = findRow(sendBack(binder.table), "1");
    expect(sent.state).toBe(DTRowState.Modified);
    expect(sent.cels).toEqual(["1", "A2", "12.25", "1996-07-04T00:00:00.0000000"]);
    expect(sent.ocels).toEqual(["1", "A", "10.5", "1996-07-04T00:00:00.0000000"]);
  });

  // 根拠：設計（DTRow.set の remarks。C# の DTRow は値が変わらなければ行の状態を変えない）
  it("同じ値を入れ直しても Modified にならない（触っただけの行を送らない）", () => {
    const binder = new DTTableBinder(createServerTable());

    binder.rows[0].set("Price", "10.50"); // 表記は違うが同じ値
    binder.rows[0].set("Released", "1996-07-04");
    binder.rows[1].set("Name", ""); // null の列に空
    binder.rows[1].set("Price", " ");

    expect(binder.countRows(DTRowState.Modified)).toBe(0);
    expect(sendBack(binder.table).every((r) => r.ocels === null)).toBe(true);
  });

  // 根拠：設計（DTTableBinderOptions.emptyStringAsNull の remarks）
  it("空の入力は null になる（文字列の列も、既定では）", () => {
    const binder = new DTTableBinder(createServerTable());

    binder.rows[0].set("Name", "");
    binder.rows[0].set("Price", "");

    expect(findRow(sendBack(binder.table), "1").cels).toEqual(["1", null, null, "1996-07-04T00:00:00.0000000"]);
  });

  // 根拠：設計（DTTableBinderOptions.emptyStringAsNull の remarks）
  it("emptyStringAsNull が偽なら、文字列の列の空は空文字列のまま", () => {
    const binder = new DTTableBinder(createServerTable(), { emptyStringAsNull: false });

    binder.rows[0].set("Name", "");
    binder.rows[0].set("Price", "");

    expect(findRow(sendBack(binder.table), "1").cels).toEqual(["1", "", null, "1996-07-04T00:00:00.0000000"]);
  });

  // 根拠：設計（DTRowBinder.set の remarks）
  it.each([
    ["Price", "abc"],
    ["Price", "1e400"],
    ["ID", "2147483648"],
    ["Released", "1996/13/01"],
    ["Released", "1996-02-30"],
  ])("列の型の値にできない入力（%s に %s）は、行に入れずに誤りとして持つ。直せば消える", (colName, text) => {
    const binder = new DTTableBinder(createServerTable());
    const row = binder.rows[0];
    const before = row.get(colName);

    row.set(colName, text);

    expect(row.get(colName)).toBe(text); // 入力はそのまま見せる
    expect(row.getError(colName)).not.toBeNull();
    expect(row.hasErrors).toBe(true);
    expect(binder.hasErrors).toBe(true);
    expect(row.rowState).toBe(DTRowState.Unchanged); // 行には入っていない

    row.set(colName, before);

    expect(row.getError(colName)).toBeNull();
    expect(binder.hasErrors).toBe(false);
    expect(row.rowState).toBe(DTRowState.Unchanged);
  });

  // 根拠：設計（normalizeCell の remarks。C# 版の DateTimeFormat の remarks と同じ形を受ける）
  it.each(["1997-01-02T03:04:05", "1997-01-02T03:04", "1997-01-02", "1997-01-02T03:04:05.0000000"])(
    "日時は、datetime-local の形・日付だけ・ISO 8601 を受ける（%s）",
    (text) => {
      const binder = new DTTableBinder(createServerTable());

      binder.rows[0].set("Released", text);

      expect(binder.rows[0].hasErrors).toBe(false);
      expect(binder.rows[0].row.get("Released")!.substring(0, 10)).toBe("1997-01-02");
    },
  );
});

describe("追加・削除", () => {
  // 根拠：設計（DTTableBinder.addRow）
  it("追加した行は Added で送り返される", () => {
    const binder = new DTTableBinder(createServerTable());
    const row = binder.addRow();

    row.set("Name", "D");
    row.set("Price", "40");

    expect(binder.rows.length).toBe(4);
    expect(row.rowState).toBe(DTRowState.Added);

    const sent = sendBack(binder.table).filter((r) => r.state === DTRowState.Added);
    expect(sent).toEqual([{ cels: [null, "D", "40", null], ocels: null, state: DTRowState.Added }]);
  });

  // 根拠：設計（DTTableBinder.deleteRow の remarks）
  it("追加して削除した行は、送り返さない（無い行の DELETE を流さない）", () => {
    const binder = new DTTableBinder(createServerTable());
    const row = binder.addRow();
    row.set("Name", "D");

    binder.deleteRow(row);

    expect(binder.rows.length).toBe(3);
    expect(binder.table.rows.length).toBe(3);
    expect(sendBack(binder.table).every((r) => r.state === DTRowState.Unchanged)).toBe(true);
  });

  // 根拠：設計（DTTableBinder.deleteRow の remarks。画面では、削除は変更を捨てる）
  it("変更してから削除した行は、変更前の値で Deleted になる", () => {
    const binder = new DTTableBinder(createServerTable());

    binder.rows[0].set("Price", "99");
    binder.deleteRow(binder.rows[0]);

    const sent = findRow(sendBack(binder.table), "1");
    expect(sent.state).toBe(DTRowState.Deleted);
    expect(sent.cels![2]).toBe("10.5");
  });

  // 根拠：設計（DTTableBinder.rejectChanges の remarks）
  it("rejectChanges で、追加は消え、削除は戻り、値も戻る", () => {
    const binder = new DTTableBinder(createServerTable());

    binder.rows[0].set("Price", "99");
    binder.rows[1].set("Price", "abc"); // 誤り
    binder.deleteRow(binder.rows[2]);
    binder.addRow();

    binder.rejectChanges();

    expect(binder.rows.map((r) => r.get("ID"))).toEqual(["1", "2", "3"]);
    expect(binder.rows[0].get("Price")).toBe("10.5");
    expect(binder.hasErrors).toBe(false);
    expect(binder.countRows(CHANGED)).toBe(0);
  });

  // 根拠：設計（DTTableBinder.acceptChanges の remarks）
  it("acceptChanges で、削除した行が表から消え、残りは Unchanged になる", () => {
    const binder = new DTTableBinder(createServerTable());

    binder.rows[0].set("Price", "99");
    binder.deleteRow(binder.rows[2]);
    binder.acceptChanges();

    expect(binder.table.rows.length).toBe(2);
    expect(binder.countRows(DTRowState.Unchanged)).toBe(2);
    expect(binder.rows[0].isModified("Price")).toBe(false);
  });

  it("引数の検査", () => {
    const binder = new DTTableBinder(createServerTable());
    const other = new DTTableBinder(createServerTable());

    // @ts-expect-error null を渡す
    expect(() => new DTTableBinder(null)).toThrow(TypeError);
    // @ts-expect-error null を渡す
    expect(() => binder.deleteRow(null)).toThrow(TypeError);
    expect(() => binder.deleteRow(other.rows[0])).toThrow(/does not belong/);
    expect(() => binder.rows[0].get("NoSuchColumn")).toThrow(/column name/);
    expect(() => binder.rows[0].set("NoSuchColumn", "x")).toThrow(/column name/);
  });
});

describe("変わったことを知らせる（React などの描き直し）", () => {
  // 根拠：設計（DTTableBinder.subscribe・version の remarks）
  it("値の変更・追加・削除・取り消しのたびに知らせ、version が増える。登録を外せば知らせない", () => {
    const binder = new DTTableBinder(createServerTable());
    let count = 0;
    const unsubscribe = binder.subscribe(() => count++);
    const v0 = binder.version;

    binder.rows[0].set("Price", "1");
    binder.rows[1].set("Price", "abc"); // 誤りも、画面に出すので知らせる
    const row = binder.addRow();
    binder.deleteRow(row);
    binder.rejectChanges();

    expect(count).toBe(5);
    expect(binder.version).toBe(v0 + 5);

    unsubscribe();
    binder.rows[0].set("Price", "2");
    expect(count).toBe(5);
  });

  it("行の並び（rows）は、変わったときだけ新しい配列になる", () => {
    const binder = new DTTableBinder(createServerTable());
    const before = binder.rows;

    binder.rows[0].set("Price", "1");
    expect(binder.rows).toBe(before);

    binder.addRow();
    expect(binder.rows).not.toBe(before);
  });
});
