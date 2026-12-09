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
// C# 版と JSON の形が一致すること（#573）
//
// **見本（tests/fixtures）は、C# のテスト（JS/Libraries/CS の InteropTests）が C# の出力で作ったもの。**
//   server.json : リソース サーバが返す形（C# の DTTables.DTTablesToJson）
//   edited.json : server.json を読み、決まった編集をして送り返す形（C# の DTTableBinder）
// ここでは、TypeScript 版が同じものを読み・書くことを確かめる。C# 側は、見本が C# の出力と同じことを確かめる。
// ---------------------------------------------------------------

import { describe, expect, it } from "vitest";
import { DTTableBinder, DTTables, type DTRowBinder } from "../src/index.js";
import { readFixture } from "./helpers.js";

/** ID で画面の行を探す */
function findRow(binder: DTTableBinder, id: string): DTRowBinder {
  const row = binder.rows.find((r) => r.get("ID") === id);
  if (!row) throw new Error("no row " + id);
  return row;
}

describe("C# 版との JSON の形", () => {
  // 根拠：設計（DTTables.cs の「JSON」の節）
  it("server.json を読んで書くと、一字一句同じ（受けた値を、揃えずにそのまま持つ）", () => {
    const json = readFixture("server.json");

    expect(DTTables.fromJson(json).toJson()).toBe(json);
  });

  // 根拠：設計（DTTableBinder・DTRowBinder の remarks。C# 版と同じ振る舞い）
  it("C# のテスト（InteropTests.EditLikeTypeScript）と同じ編集をすると、edited.json と一字一句同じ", () => {
    const binder = new DTTableBinder(DTTables.fromJson(readFixture("server.json")).get(0));

    findRow(binder, "1").set("Price", "11");
    findRow(binder, "5").set("Name", "E");
    binder.deleteRow(findRow(binder, "2"));

    const added = binder.addRow();
    added.set("Name", "F");
    added.set("Flag", "true");

    findRow(binder, "4").set("Stamp", "2026-12-24");

    expect(binder.hasErrors).toBe(false);
    expect(DTTables.tableToJson(binder.table)).toBe(readFixture("edited.json"));
  });

  it("server.json の値を、画面に出す形で読める", () => {
    const binder = new DTTableBinder(DTTables.fromJson(readFixture("server.json")).get("Items"));
    const row = findRow(binder, "1");

    expect(row.get("Name")).toBe("りんご");
    expect(row.get("Stamp")).toBe("2026-12-08T10:20:30");
    expect(row.get("Big")).toBe("9007199254740993"); // number では丸まる値も、そのまま
    expect(row.get("Bin")).toBe("AQID");
    expect(findRow(binder, "5").get("Name")).toBe("");
  });
});
