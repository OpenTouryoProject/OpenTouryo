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
// テストの準備（#573）
// ---------------------------------------------------------------

import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { DTTables, type DTTable, type JsonRow, type JsonTables } from "../src/index.js";

/**
 * リソース サーバが返す形の表（keepOriginal: true）。C# 版のテスト（DTTableBinderTests.CreateServerTable）と同じ中身
 *   ID=1 "A" 10.5 1996-07-04 / ID=2 null / ID=3 "C" 30 1996-07-05 13:30
 */
export function createServerTable(): DTTable {
  const json: JsonTables = {
    tbls: [
      {
        tbl: "Products",
        korg: true,
        cols: [
          { name: "ID", type: "Int32" },
          { name: "Name", type: "String" },
          { name: "Price", type: "Decimal" },
          { name: "Released", type: "DateTime" },
        ],
        rows: [
          { cels: ["1", "A", "10.5", "1996-07-04T00:00:00.0000000"], ocels: null, state: 16 },
          { cels: ["2", null, null, null], ocels: null, state: 16 },
          { cels: ["3", "C", "30", "1996-07-05T13:30:00.0000000"], ocels: null, state: 16 },
        ],
      },
    ],
  };
  return DTTables.fromJson(JSON.stringify(json)).get(0);
}

/** 送り返す JSON の、行（リソース サーバが受ける形） */
export function sendBack(table: DTTable): JsonRow[] {
  const json = JSON.parse(DTTables.tableToJson(table)) as JsonTables;
  return json.tbls![0].rows!;
}

/** ID で行を探す（送り返す JSON の） */
export function findRow(rows: JsonRow[], id: string): JsonRow {
  const row = rows.find((r) => r.cels![0] === id);
  if (!row) throw new Error("no row " + id);
  return row;
}

/** 見本の JSON（tests/fixtures。C# のテスト InteropTests と共有）を読む。末尾の改行は除く */
export function readFixture(fileName: string): string {
  const path = fileURLToPath(new URL("./fixtures/" + fileName, import.meta.url));
  return readFileSync(path, "utf-8").replace(/[\r\n]+$/, "");
}
