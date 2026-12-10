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
// 表（#573）
//   C# の DTTable・DTColumns・DTRows に合わせる（列と行を、この 1 つのクラスに持つ）。
//   DataTable との変換（ToDataTable・FromDataTable）はリソース サーバの仕事なので、持たない。
// ---------------------------------------------------------------

import { DTColumn } from "./DTColumn.js";
import { DTRow, type DTRowOwner } from "./DTRow.js";
import { DTRowState, type DTType } from "./DTType.js";

/** 表名に使える文字（C# の DTTable.TableName と同じ） */
const TABLE_NAME_PATTERN = /^[a-zA-Z0-9_-]+$/;

/** 表 */
export class DTTable implements DTRowOwner {
  private readonly _tableName: string;
  private readonly _cols: DTColumn[] = [];
  private readonly _colIndex = new Map<string, number>();
  private readonly _rows: DTRow[] = [];

  /**
   * 変更前の値（Original）を持つか
   * @remarks
   * **リソース サーバが keepOriginal: true で作った表は、真で届く**（JSON の korg）。
   * 真なら、変更した行の変更前の値を持ち、送り返す。リソース サーバは、それを楽観排他の WHERE に使う（#567）。
   */
  keepOriginal = false;

  /** @param tableName 表名（英数字・「_」・「-」） */
  constructor(tableName: string) {
    if (!TABLE_NAME_PATTERN.test(tableName)) {
      throw new Error(
        "A table name is inaccurate. Regular expression of the character which can be used: \"^[a-zA-Z0-9_-]+$\"",
      );
    }
    this._tableName = tableName;
  }

  /** 表名 */
  get tableName(): string {
    return this._tableName;
  }

  /** 列（並びの順） */
  get cols(): readonly DTColumn[] {
    return this._cols;
  }

  /** 行（削除した行を含む。画面に出す行は DTTableBinder.rows） */
  get rows(): readonly DTRow[] {
    return this._rows;
  }

  /** 列名の位置（無ければ -1） */
  indexOfColumn(colName: string): number {
    return this._colIndex.get(colName) ?? -1;
  }

  /**
   * 列を足す（行を足す前に）
   * @param colName 列名
   * @param colType 列の型
   */
  addColumn(colName: string, colType: DTType): DTColumn {
    if (this._colIndex.has(colName)) {
      throw new Error("The column name overlaps. ");
    }
    if (this._rows.length !== 0) {
      throw new Error("Since a row already exists, a column cannot be added. ");
    }
    const col = new DTColumn(colName, colType);
    this._colIndex.set(colName, this._cols.length);
    this._cols.push(col);
    return col;
  }

  /** 行を足す（Added。値はすべて null） */
  addNew(): DTRow {
    if (this._cols.length === 0) {
      throw new Error("The column is not set up. ");
    }
    const row = new DTRow(this, DTRowState.Added);
    this._rows.push(row);
    return row;
  }

  /**
   * 行を削除する（Deleted にする。表には残り、送り返す）
   * @param index 行の位置（rows の）
   * @remarks 追加した行を表から取り除くなら removeAt（DTTableBinder.deleteRow は使い分ける）
   */
  delete(index: number): void {
    this.rowAt(index)._setRowState(DTRowState.Deleted);
  }

  /**
   * 行を表から取り除く（送り返さない）
   * @param index 行の位置（rows の）
   */
  removeAt(index: number): void {
    this.rowAt(index);
    this._rows.splice(index, 1);
  }

  /** 追加・変更・削除した行 */
  getChanges(): DTRow[] {
    const mask = DTRowState.Added | DTRowState.Modified | DTRowState.Deleted;
    return this._rows.filter((row) => (row.rowState & mask) !== 0);
  }

  /** 変更を確定する（削除した行は取り除き、ほかは Unchanged にして変更前の値を捨てる） */
  acceptChanges(): void {
    for (let i = this._rows.length - 1; 0 <= i; i--) {
      if (this._rows[i].rowState === DTRowState.Deleted) {
        this._rows.splice(i, 1);
      } else {
        this._rows[i]._accept();
      }
    }
  }

  /**
   * 変更を取り消す（追加した行は取り除き、ほかは Unchanged に戻す）
   * @remarks **値が戻るのは、変更前の値を持つ表（keepOriginal）だけ。** 持たない表は、行の状態だけが戻る（C# と同じ）。
   */
  rejectChanges(): void {
    for (let i = this._rows.length - 1; 0 <= i; i--) {
      if (this._rows[i].rowState === DTRowState.Added) {
        this._rows.splice(i, 1);
      } else {
        this._rows[i]._reject();
      }
    }
  }

  /** @internal 受けた行を足す（JSON から読むとき） */
  _addLoaded(cells: readonly (string | null)[], original: readonly (string | null)[] | null, rowState: number): DTRow {
    const row = new DTRow(this, DTRowState.Unchanged);
    row._load(cells, original);
    row._setRowState(rowState as DTRowState);
    this._rows.push(row);
    return row;
  }

  private rowAt(index: number): DTRow {
    if (!Number.isInteger(index) || index < 0 || this._rows.length <= index) {
      throw new RangeError("The row index is out of range. : " + index);
    }
    return this._rows[index];
  }
}
