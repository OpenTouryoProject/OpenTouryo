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
// 行（DTRow）を画面の表の 1 行にバインドするための補助（#573）
//   DTTableBinder.rows・addRow から得る（直には作らない）。
//   React では、入力欄を次のようにバインドする。
//     <input value={row.get(colName)} onChange={(e) => row.set(colName, e.target.value)} />
// ---------------------------------------------------------------

import { formatCell } from "../DTColumn.js";
import type { DTRow } from "../DTRow.js";
import { DTRowState } from "../DTType.js";
import type { DTTableBinder } from "./DTTableBinder.js";

/** 行を画面の表の 1 行にバインドするための補助 */
export class DTRowBinder {
  private readonly _owner: DTTableBinder;
  private readonly _row: DTRow;
  /** 列の型の値にできなかった入力（列名 → 入力） */
  private readonly _invalidTexts = new Map<string, string>();
  /** 誤りの内容（列名 → 内容） */
  private readonly _errors = new Map<string, string>();

  /** @internal */
  constructor(owner: DTTableBinder, row: DTRow) {
    this._owner = owner;
    this._row = row;
  }

  /** 行 */
  get row(): DTRow {
    return this._row;
  }

  /** 行の状態 */
  get rowState(): DTRowState {
    return this._row.rowState;
  }

  /** 入力の誤りがあるか */
  get hasErrors(): boolean {
    return this._errors.size !== 0;
  }

  /**
   * セルを、画面に出す文字列で返す
   * @param colName 列名
   * @returns 文字列（null は空。日時は yyyy-MM-ddTHH:mm:ss）。**誤った入力があれば、その入力**（利用者が直せるように）
   */
  get(colName: string): string {
    const invalid = this._invalidTexts.get(colName);
    if (invalid !== undefined) {
      return invalid;
    }
    const index = this.indexOf(colName);
    return formatCell(this._owner.columns[index].colType, this._row.get(index));
  }

  /**
   * 入力を、セルに入れる
   * @param colName 列名
   * @param text 入力（入力欄の値）
   * @remarks
   * **列の型の値にできない入力は、行に入れずに誤りとして持つ**（getError）。正しく入れ直すと、誤りは消える。
   * 値が変わらなければ、行の状態も変わらない（DTRow.set）。
   */
  set(colName: string, text: string): void {
    const result = this._owner._parse(colName, text);

    if ("error" in result) {
      this._invalidTexts.set(colName, text);
      this._errors.set(colName, result.error);
    } else {
      this._invalidTexts.delete(colName);
      this._errors.delete(colName);
      this._row.set(colName, result.value);
    }

    this._owner._notify();
  }

  /**
   * 入力の誤りを返す
   * @returns 誤りの内容（無ければ null）
   */
  getError(colName: string): string | null {
    return this._errors.get(colName) ?? null;
  }

  /**
   * セルが変更されているか（変更したセルを目立たせるのに使う）
   * @remarks
   * **変更前の値を持つ行（keepOriginal の表の、Modified の行）だけ判定できる。** それ以外は偽を返す。
   * JSON の形で比べる（C# 版と同じ。Decimal の 20 と 20.00 は「変更あり」）。
   */
  isModified(colName: string): boolean {
    if (this._row.rowState !== DTRowState.Modified || !this._row.hasOriginal) {
      return false;
    }
    const index = this.indexOf(colName);
    return this._row.getOriginal(index) !== this._row.get(index);
  }

  private indexOf(colName: string): number {
    const index = this._owner.table.indexOfColumn(colName);
    if (index < 0) {
      throw new Error("A column name is inaccurate. : " + colName);
    }
    return index;
  }
}
