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
// DTTables・DTTable・DTRow と、セルの値の変換のテスト（#573）
//   C# 版（TestPublic の DTTablesTests）と同じ観点。
// ---------------------------------------------------------------

import { describe, expect, it } from "vitest";
import {
  DTRowState,
  DTTable,
  DTTables,
  DTType,
  DTValueError,
  cellEquals,
  normalizeCell,
} from "../src/index.js";

/** 4 つの行の状態を持つ表（ID=1 Unchanged / ID=2 Modified（Price 10→20）/ ID=3 Deleted / ID=4 Added） */
function createTable(keepOriginal: boolean): DTTable {
  const t = new DTTable("Products");
  t.keepOriginal = keepOriginal;
  t.addColumn("ID", DTType.Int32);
  t.addColumn("Name", DTType.String);
  t.addColumn("Price", DTType.Decimal);

  for (const [id, name] of [["1", "A"], ["2", "B"], ["3", "C"]]) {
    const row = t.addNew();
    row.set("ID", id);
    row.set("Name", name);
    row.set("Price", "10");
  }
  t.acceptChanges();

  t.rows[1].set("Price", "20");
  t.delete(2);
  t.addNew().set("ID", "4");
  return t;
}

function roundTrip(t: DTTable): DTTable {
  return DTTables.fromJson(DTTables.tableToJson(t)).get(0);
}

describe("JSON の往復", () => {
  // 根拠：設計（DTTables.cs の「JSON」の節。#544）
  it("行の状態が往復で保たれる", () => {
    const t = roundTrip(createTable(true));

    expect(t.rows.map((r) => r.rowState)).toEqual([
      DTRowState.Unchanged,
      DTRowState.Modified,
      DTRowState.Deleted,
      DTRowState.Added,
    ]);
    expect(t.keepOriginal).toBe(true);
  });

  // 根拠：#567（KeepOriginal なら、Modified の行の変更前の値も往復する）
  it("keepOriginal なら、Modified の行の変更前の値も往復する", () => {
    const t = roundTrip(createTable(true));

    expect(t.rows[1].get("Price")).toBe("20");
    expect(t.rows[1].getOriginal("Price")).toBe("10");
    expect(t.rows[0].hasOriginal).toBe(false);
  });

  // 根拠：#567（keepOriginal でなければ、変更前の値は持たない）
  it("keepOriginal でなければ、変更前の値は持たない（ocels は null）", () => {
    const t = roundTrip(createTable(false));

    expect(t.rows[1].rowState).toBe(DTRowState.Modified);
    expect(t.rows[1].hasOriginal).toBe(false);
    expect(t.rows[1].getOriginal("Price")).toBe("20");
  });

  // 根拠：設計（DTTables.JsonTable.korg の remarks。古い形式には無い）
  it("korg・ocels の無い古い形式も読める", () => {
    const t = DTTables.fromJson(
      '{"tbls":[{"tbl":"T","cols":[{"name":"A","type":"String"}],"rows":[{"cels":["x"],"state":16}]}]}',
    ).get("T");

    expect(t.keepOriginal).toBe(false);
    expect(t.rows[0].get("A")).toBe("x");
  });

  it("読めない形は例外にする（列の型・行の状態）", () => {
    expect(() =>
      DTTables.fromJson('{"tbls":[{"tbl":"T","cols":[{"name":"A","type":"Object"}],"rows":[]}]}'),
    ).toThrow(/column type/);
    expect(() =>
      DTTables.fromJson('{"tbls":[{"tbl":"T","cols":[{"name":"A","type":"String"}],"rows":[{"cels":["x"],"state":3}]}]}'),
    ).toThrow(/row state/);
  });
});

describe("変更の確定・取り消し", () => {
  it("getChanges は Added・Modified・Deleted の行", () => {
    expect(createTable(true).getChanges().length).toBe(3);
  });

  // 根拠：#567（確定したら、変更前の値も捨てる）
  it("acceptChanges は Deleted を取り除き、残りを Unchanged にして、変更前の値を捨てる", () => {
    const t = createTable(true);
    t.acceptChanges();

    expect(t.rows.length).toBe(3);
    for (const r of t.rows) {
      expect(r.rowState).toBe(DTRowState.Unchanged);
      expect(r.hasOriginal).toBe(false);
    }
  });

  it("acceptChanges の後の変更では、確定した値が変更前の値になる", () => {
    const t = createTable(true);
    t.acceptChanges();

    t.rows[1].set("Price", "30");

    expect(t.rows[1].getOriginal("Price")).toBe("20");
  });

  it("rejectChanges は Added を取り除き、Modified と Deleted を元に戻す", () => {
    const t = createTable(true);
    t.rejectChanges();

    expect(t.rows.length).toBe(3);
    expect(t.rows[1].get("Price")).toBe("10");
    expect(t.rows.every((r) => r.rowState === DTRowState.Unchanged)).toBe(true);
  });
});

describe("行と列", () => {
  it("同じ値を設定しても Modified にならない", () => {
    const t = createTable(true);
    t.rows[0].set("Price", "10.0");

    expect(t.rows[0].rowState).toBe(DTRowState.Unchanged);
  });

  it("Added・Deleted の行は、値を変えても状態が変わらず、変更前の値も持たない", () => {
    const t = createTable(true);
    t.rows[2].set("Name", "C2");
    t.rows[3].set("Name", "D");

    expect(t.rows[2].rowState).toBe(DTRowState.Deleted);
    expect(t.rows[2].hasOriginal).toBe(false);
    expect(t.rows[3].rowState).toBe(DTRowState.Added);
  });

  it("列の型の値にできない値は DTValueError（行は変わらない）", () => {
    const t = createTable(true);

    expect(() => t.rows[0].set("ID", "x")).toThrow(DTValueError);
    expect(t.rows[0].rowState).toBe(DTRowState.Unchanged);
  });

  it("列名が無い・重なる・行の後に足す、は例外", () => {
    const t = createTable(true);

    expect(() => t.rows[0].get("None")).toThrow(/column name/);
    expect(() => t.addColumn("ID", DTType.Int32)).toThrow(/overlaps/);
    expect(() => t.addColumn("New", DTType.Int32)).toThrow(/row already exists/);
    expect(() => new DTTable("NoCol").addNew()).toThrow(/not set up/);
  });

  // 根拠：設計（C# の DTTable.TableName の正規表現 ^[a-zA-Z0-9_-]+$）
  it.each(["Products", "Order_Details", "a-1"])("表名に使える（%s）", (name) => {
    expect(new DTTable(name).tableName).toBe(name);
  });

  it.each(["", "Order Details", "表"])("表名に使えない（%s）", (name) => {
    expect(() => new DTTable(name)).toThrow(/table name/);
  });

  it("表名で引ける。同じ名前は足せない", () => {
    const dtts = new DTTables();
    dtts.add(new DTTable("A"));
    dtts.add(new DTTable("B"));

    expect(dtts.get("B").tableName).toBe("B");
    expect(dtts.get(0).tableName).toBe("A");
    expect(dtts.has("C")).toBe(false);
    expect(() => dtts.get("C")).toThrow();
    expect(() => dtts.add(new DTTable("A"))).toThrow(/overlaps/);
  });
});

describe("入力を JSON の形に揃える（C# の DTColumn.PrimitivetypeFromString が読める形）", () => {
  it.each([
    [DTType.Boolean, "true", "True"],
    [DTType.Boolean, " FALSE ", "False"],
    [DTType.Int32, "+007", "7"],
    [DTType.Int16, "-32768", "-32768"],
    [DTType.Int64, "9223372036854775807", "9223372036854775807"],
    [DTType.Decimal, "010.50", "10.50"],
    [DTType.Decimal, "-0.0", "0.0"],
    [DTType.Decimal, ".5", "0.5"],
    [DTType.Double, "0.50", "0.5"],
    [DTType.Double, "1e21", "1E+21"],
    [DTType.Double, "12.", "12"],
    [DTType.Double, ".5", "0.5"],
    [DTType.Single, "-0.25", "-0.25"],
    [DTType.DateTime, "2026-12-24", "2026-12-24T00:00:00.0000000"],
    [DTType.DateTime, "2026-12-24T09:05", "2026-12-24T09:05:00.0000000"],
    [DTType.DateTime, "2026-12-24T09:05:07.123", "2026-12-24T09:05:07.1230000"],
    [DTType.DateTime, "2026-12-24T09:05:07Z", "2026-12-24T09:05:07.0000000Z"],
    [DTType.Char, "x", "x"],
    [DTType.ByteArray, "AQID", "AQID"],
    [DTType.String, " a ", " a "],
  ])("%s：%s → %s", (colType, text, expected) => {
    expect(normalizeCell(colType, text)).toBe(expected);
  });

  it.each([
    [DTType.Int32, "  "],
    [DTType.Decimal, ""],
  ])("%s：空白だけなら null", (colType, text) => {
    expect(normalizeCell(colType, text)).toBeNull();
  });

  it.each([
    [DTType.Boolean, "yes"],
    [DTType.Int32, "1.5"],
    [DTType.Int32, "2147483648"],
    [DTType.Int16, "32768"],
    [DTType.Int64, "9223372036854775808"],
    [DTType.Decimal, "1,000"],
    [DTType.Decimal, "1e5"],
    [DTType.Decimal, "79228162514264337593543950336"],
    [DTType.Double, "abc"],
    [DTType.Double, "1e400"],
    [DTType.Single, "1e39"],
    [DTType.DateTime, "2026-02-29"],
    [DTType.DateTime, "2026-12-24T24:00"],
    [DTType.DateTime, "2026-12-24T09:05:07+09:00"],
    [DTType.Char, "ab"],
    [DTType.ByteArray, "AQI"],
  ])("%s：%s は DTValueError", (colType, text) => {
    expect(() => normalizeCell(colType, text)).toThrow(DTValueError);
  });

  it.each([
    [DTType.Decimal, "20", "20.00", true],
    [DTType.Decimal, "-0", "0.0", true],
    [DTType.Decimal, "20", "20.01", false],
    [DTType.Double, "0.5", "5E-1", true],
    [DTType.Int64, "007", "7", true],
    [DTType.DateTime, "2026-12-24T00:00:00.0000000", "2026-12-24T00:00:00.0000000Z", true],
    [DTType.String, "a", "A", false],
  ])("%s：%s と %s は同じ値か → %s", (colType, a, b, expected) => {
    expect(cellEquals(colType, a, b)).toBe(expected);
  });

  // 根拠：#766（CodeQL の js/polynomial-redos）。直す前は、5 万文字で数秒〜十数秒かかった（入力長の 2 乗）
  const long = "0".repeat(50000);
  it("長い読めない値（0 の並び ＋ 1 文字）も、すぐに DTValueError にする", () => {
    const start = performance.now();
    expect(() => normalizeCell(DTType.Double, long + "x")).toThrow(DTValueError);
    expect(performance.now() - start).toBeLessThan(1000);
  });
  it("小数部に長い 0 の並びがある Decimal も、すぐに比べられる", () => {
    const value = "1." + long + "5";
    const start = performance.now();
    expect(cellEquals(DTType.Decimal, value, value + "0")).toBe(true);
    expect(performance.now() - start).toBeLessThan(1000);
  });
});
