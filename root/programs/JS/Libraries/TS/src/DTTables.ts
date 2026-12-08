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
// 表の集まりと、JSON との変換（#573）
//
// **JSON の形は、C# の DTTables（CS/Frameworks/Infrastructure/Public/Dto/DTTables.cs の「JSON」の節）と同じ。**
//   { "tbls": [ { "tbl": 表名, "korg": 変更前の値を持つか,
//                 "cols": [ { "name": 列名, "type": 型 } ],
//                 "rows": [ { "cels": [セル], "ocels": [変更前のセル] か null, "state": 行の状態 } ] } ] }
//   プロパティの並びも C#（Newtonsoft.Json）と同じにしてある。tests/fixtures の見本で、両方のテストが確かめる。
// ---------------------------------------------------------------

import { DTTable } from "./DTTable.js";
import { DTRowState, isDTType } from "./DTType.js";

/** JSON の形（表の集まり） */
export interface JsonTables {
  tbls: JsonTable[] | null;
}

/** JSON の形（表） */
export interface JsonTable {
  tbl: string;
  /** 古い形式には無い（無ければ偽） */
  korg?: boolean;
  cols: JsonColumn[] | null;
  rows: JsonRow[] | null;
}

/** JSON の形（列） */
export interface JsonColumn {
  name: string;
  type: string;
}

/** JSON の形（行） */
export interface JsonRow {
  cels: (string | null)[] | null;
  /** 変更前の値を持つ行だけ。ほかは null */
  ocels?: (string | null)[] | null;
  state: number;
}

/** 行の状態の値 */
const ROW_STATES: readonly number[] = Object.values(DTRowState);

/** 表の集まり */
export class DTTables {
  private readonly _tables: DTTable[] = [];
  private readonly _nameIndex = new Map<string, number>();

  /** 表（並びの順） */
  get tables(): readonly DTTable[] {
    return this._tables;
  }

  /** 表の数 */
  get count(): number {
    return this._tables.length;
  }

  /**
   * 表を返す
   * @param key 表名か位置
   */
  get(key: string | number): DTTable {
    const index = typeof key === "number" ? key : (this._nameIndex.get(key) ?? -1);
    const table = this._tables[index];
    if (table === undefined) {
      throw new Error("A table name is inaccurate. : " + key);
    }
    return table;
  }

  /** 表があるか */
  has(tableName: string): boolean {
    return this._nameIndex.has(tableName);
  }

  /** 表を足す */
  add(table: DTTable): void {
    if (this._nameIndex.has(table.tableName)) {
      throw new Error("Table name overlaps. ");
    }
    this._nameIndex.set(table.tableName, this._tables.length);
    this._tables.push(table);
  }

  // ---------------------------------------------------------------
  // JSON
  // ---------------------------------------------------------------

  /** JSON の形にする */
  toJsonObject(): JsonTables {
    return {
      tbls: this._tables.map((table) => ({
        tbl: table.tableName,
        korg: table.keepOriginal,
        cols: table.cols.map((col) => ({ name: col.colName, type: col.colType })),
        rows: table.rows.map((row) => ({
          cels: [...row.cells],
          // **変更前の値は、持っている行にだけ付ける**（C# と同じ。#567）
          ocels: row.originalCells === null ? null : [...row.originalCells],
          state: row.rowState,
        })),
      })),
    };
  }

  /** JSON の文字列にする（リソース サーバへ送る形） */
  toJson(): string {
    return JSON.stringify(this.toJsonObject());
  }

  /**
   * JSON の形から作る
   * @remarks **受けたセルは、揃えずにそのまま持つ**（送り返すとき、リソース サーバが返した値のまま）
   */
  static fromJsonObject(jTbls: JsonTables | null | undefined): DTTables {
    const dtts = new DTTables();
    if (!jTbls || !jTbls.tbls) {
      return dtts;
    }

    for (const jTbl of jTbls.tbls) {
      const table = new DTTable(jTbl.tbl);
      table.keepOriginal = jTbl.korg === true;
      dtts.add(table);

      for (const jCol of jTbl.cols ?? []) {
        if (!isDTType(jCol.type)) {
          throw new Error("The column type is not supported. : " + jCol.type);
        }
        table.addColumn(jCol.name, jCol.type);
      }

      for (const jRow of jTbl.rows ?? []) {
        if (!ROW_STATES.includes(jRow.state)) {
          throw new Error("The row state is inaccurate. : " + jRow.state);
        }
        table._addLoaded(jRow.cels ?? [], jRow.ocels ?? null, jRow.state);
      }
    }

    return dtts;
  }

  /** JSON の文字列から作る（リソース サーバが返した形） */
  static fromJson(json: string): DTTables {
    return DTTables.fromJsonObject(JSON.parse(json) as JsonTables);
  }

  /**
   * 表 1 つを、送る形（DTTables の JSON）にする
   * @param table 表
   */
  static tableToJson(table: DTTable): string {
    const dtts = new DTTables();
    dtts.add(table);
    return dtts.toJson();
  }
}
