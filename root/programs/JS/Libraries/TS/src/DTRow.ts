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
// 行（#573）
//   C# の DTRow に合わせる。セルは JSON の形（文字列）で持つ（DTColumn.ts の冒頭）。
// ---------------------------------------------------------------

import { DTColumn, cellEquals, normalizeCell } from "./DTColumn.js";
import { DTRowState } from "./DTType.js";

/** 行が属する表から、行が使うもの（DTTable が渡す） */
export interface DTRowOwner {
  /** 列（並びの順） */
  readonly cols: readonly DTColumn[];

  /** 変更前の値を持つか */
  readonly keepOriginal: boolean;

  /** 列名の位置（無ければ -1） */
  indexOfColumn(colName: string): number;
}

/** 行 */
export class DTRow {
  private readonly _owner: DTRowOwner;
  private _cells: (string | null)[];
  private _original: (string | null)[] | null = null;
  private _rowState: DTRowState;

  /**
   * 直には作らない（DTTable.addNew・DTTables.fromJson から作る）
   * @internal
   */
  constructor(owner: DTRowOwner, rowState: DTRowState) {
    this._owner = owner;
    this._cells = owner.cols.map(() => null);
    this._rowState = rowState;
  }

  /** 行の状態 */
  get rowState(): DTRowState {
    return this._rowState;
  }

  /** 変更前の値を持つか（変更前の値を持つ表で、変更した行） */
  get hasOriginal(): boolean {
    return this._original !== null;
  }

  /** セル（JSON の形。並びは列の順） */
  get cells(): readonly (string | null)[] {
    return this._cells;
  }

  /** 変更前のセル（持たなければ null） */
  get originalCells(): readonly (string | null)[] | null {
    return this._original;
  }

  /**
   * セルの値を返す
   * @param col 列名か位置
   * @returns JSON の形の文字列（値が無ければ null）
   */
  get(col: string | number): string | null {
    return this._cells[this.indexOf(col)];
  }

  /**
   * 変更前の値を返す（持っていなければ、今の値）
   * @param col 列名か位置
   */
  getOriginal(col: string | number): string | null {
    const index = this.indexOf(col);
    return this._original !== null ? this._original[index] : this._cells[index];
  }

  /**
   * セルの値を変える
   * @param col 列名か位置
   * @param value 値（文字列の列のほかは、normalizeCell で JSON の形に揃えて入れる。null は値なし）
   * @throws DTValueError 列の型の値にできない
   * @remarks
   * C# の DTRow のインデクサと同じ規則で、行の状態が変わる。
   * - **値が変わらなければ、何もしない**（Unchanged のまま。cellEquals）
   * - Unchanged・Modified の行は Modified になる。Added・Deleted の行は変わらない
   * - **変更前の値を持つ表なら、初めて変えるときに、変える前の値を退避する**（Added・Deleted の行は退避しない）
   */
  set(col: string | number, value: string | null): void {
    const index = this.indexOf(col);
    const column = this._owner.cols[index];
    const cell = value === null ? null : normalizeCell(column.colType, value);

    if (cellEquals(column.colType, this._cells[index], cell)) {
      return;
    }

    if (this._rowState !== DTRowState.Added && this._rowState !== DTRowState.Deleted) {
      if (this._original === null && this._owner.keepOriginal) {
        this._original = [...this._cells];
      }
    }

    this._cells[index] = cell;

    if (this._rowState !== DTRowState.Added && this._rowState !== DTRowState.Deleted) {
      this._rowState = DTRowState.Modified;
    }
  }

  // ---------------------------------------------------------------
  // DTTable・DTTables から使う（利用者は呼ばない）
  // ---------------------------------------------------------------

  /** @internal 行の状態を変える */
  _setRowState(rowState: DTRowState): void {
    this._rowState = rowState;
  }

  /** @internal 受けた値を、揃えずにそのまま入れる（JSON から読むとき） */
  _load(cells: readonly (string | null)[], original: readonly (string | null)[] | null): void {
    this._cells = this._owner.cols.map((_, i) => cells[i] ?? null);
    this._original = original === null ? null : this._owner.cols.map((_, i) => original[i] ?? null);
  }

  /** @internal 変更を確定する（変更前の値を捨てる） */
  _accept(): void {
    this._original = null;
    this._rowState = DTRowState.Unchanged;
  }

  /** @internal 変更を取り消す（変更前の値があれば戻す） */
  _reject(): void {
    if (this._original !== null) {
      this._cells = this._original;
      this._original = null;
    }
    this._rowState = DTRowState.Unchanged;
  }

  /** 列名か位置を、位置にする */
  private indexOf(col: string | number): number {
    const index = typeof col === "number" ? col : this._owner.indexOfColumn(col);
    if (index < 0 || this._owner.cols.length <= index) {
      throw new Error("A column name is inaccurate. : " + col);
    }
    return index;
  }
}
