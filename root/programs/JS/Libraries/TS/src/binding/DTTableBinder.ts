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
// 表（DTTable）を画面の表にバインドするための補助（#573）
//   C# 版（JS/Libraries/CS の Touryo.Frontend.Dto.Binding）と同じ振る舞いにする。
//
// **画面に出すのは、削除されていない行だけ。**
//   削除した行（Deleted）と変更前の値（Original）は DTTable の中に持ち続け、
//   リソース サーバへ送り返す（DTTables.tableToJson）。画面には出さない。
//
// **セルは文字列で読み書きする。**（DTRowBinder の get・set）
//   入力欄の値（文字列）をそのまま渡す。列の型の値にできない入力は行に入れず、誤りとして持つ。
//
// **変わったことを知らせる。**（subscribe・version）
//   React などは、値が変わったことを知らないと描き直さない。
//   このライブラリは UI のライブラリに依存しないので、知らせる口だけを持つ
//   （React なら useSyncExternalStore(binder.subscribe, () => binder.version)。App_React の useBinder）。
// ---------------------------------------------------------------

import { normalizeCell, DTValueError, type DTColumn } from "../DTColumn.js";
import type { DTRow } from "../DTRow.js";
import type { DTTable } from "../DTTable.js";
import { DTRowState, DTType } from "../DTType.js";
import { DTRowBinder } from "./DTRowBinder.js";

/** DTTableBinder の設定 */
export interface DTTableBinderOptions {
  /**
   * 空の入力を null にするか（文字列の列）
   * @remarks
   * 既定は真。**DB で NULL の列は、画面では空になる。**
   * 偽にすると、空の入力欄を一度でも書き換えた行は、NULL ではなく空文字列で更新される。
   * 文字列以外の列は、常に null にする。
   */
  emptyStringAsNull?: boolean;
}

/** 表を画面の表にバインドするための補助 */
export class DTTableBinder {
  private readonly _table: DTTable;
  private _rows: DTRowBinder[] = [];
  private readonly _listeners = new Set<() => void>();
  private _version = 0;

  /** 空の入力を null にするか（文字列の列。DTTableBinderOptions） */
  readonly emptyStringAsNull: boolean;

  /**
   * @param table 表（リソース サーバから受けた DTTables の表）
   * @param options 設定
   */
  constructor(table: DTTable, options?: DTTableBinderOptions) {
    if (!table) {
      throw new TypeError("table is null.");
    }
    this._table = table;
    this.emptyStringAsNull = options?.emptyStringAsNull ?? true;
    this.refresh();
  }

  /** 表（送り返すときは DTTables.tableToJson(binder.table)） */
  get table(): DTTable {
    return this._table;
  }

  /** 列（並びの順） */
  get columns(): readonly DTColumn[] {
    return this._table.cols;
  }

  /** 画面に出す行（Deleted・Detached を除く） */
  get rows(): readonly DTRowBinder[] {
    return this._rows;
  }

  /** 入力の誤りがあるか（**真のうちは、送り返さないこと。** 誤った入力は行に入っていない） */
  get hasErrors(): boolean {
    return this._rows.some((row) => row.hasErrors);
  }

  /** 変わるたびに増える数（React の useSyncExternalStore の getSnapshot に使う） */
  get version(): number {
    return this._version;
  }

  /**
   * 変わったことを知らせる先を登録する
   * @returns 登録を外す関数
   * @remarks アロー関数のプロパティなので、そのまま渡せる（useSyncExternalStore(binder.subscribe, ...)）
   */
  readonly subscribe = (listener: () => void): (() => void) => {
    this._listeners.add(listener);
    return () => {
      this._listeners.delete(listener);
    };
  };

  // ---------------------------------------------------------------
  // 行の操作
  // ---------------------------------------------------------------

  /** 行を追加する（Added） */
  addRow(): DTRowBinder {
    const row = new DTRowBinder(this, this._table.addNew());
    this._rows = [...this._rows, row];
    this.notify();
    return row;
  }

  /**
   * 行を削除する
   * @remarks
   * **追加した行（Added）は、表から取り除く。**
   *   Deleted にして送ると、リソース サーバの DataTable では「DB に在った行を消す」になり、無い行の DELETE が流れる。
   *
   * **変更した行（Modified）は、変更を取り消してから Deleted にする。**
   *   画面では、削除は変更を捨てる（消す行の、編集中の値は意味を持たない）。C# 版と同じ。
   */
  deleteRow(row: DTRowBinder): void {
    if (!row) {
      throw new TypeError("row is null.");
    }
    const index = this._table.rows.indexOf(row.row);
    if (index < 0 || !this._rows.includes(row)) {
      throw new Error("The row does not belong to this table. ");
    }

    switch (row.row.rowState) {
      case DTRowState.Added:
        this._table.removeAt(index);
        break;
      case DTRowState.Modified:
        row.row._reject(); // Unchanged に戻る
        this._table.delete(index);
        break;
      case DTRowState.Unchanged:
        this._table.delete(index);
        break;
      default:
        // Deleted・Detached は画面に出していないので、来ない。
        break;
    }

    this._rows = this._rows.filter((r) => r !== row);
    this.notify();
  }

  /** 変更を確定する（送り返して、リソース サーバの更新が済んだあとに呼ぶ。Deleted の行が消える） */
  acceptChanges(): void {
    this._table.acceptChanges();
    this.refresh();
  }

  /**
   * 変更を取り消す（追加した行は消え、削除した行は戻る。入力の誤りも捨てる）
   * @remarks **値が戻るのは、表が変更前の値を持つ（keepOriginal）ときだけ。**
   */
  rejectChanges(): void {
    this._table.rejectChanges();
    this._rows = [];
    this.refresh();
  }

  /**
   * 行の状態ごとの行数（画面に出していない行も数える）
   * @param rowState 行の状態（論理和で複数）
   */
  countRows(rowState: number): number {
    return this._table.rows.filter((row) => (row.rowState & rowState) !== 0).length;
  }

  /** 画面に出す行を、表から作り直す（表を直に操作したあとに呼ぶ。既に在る行の、入力の誤りは引き継ぐ） */
  refresh(): void {
    const existing = new Map<DTRow, DTRowBinder>(this._rows.map((b) => [b.row, b]));
    this._rows = this._table.rows
      .filter((row) => row.rowState !== DTRowState.Deleted && row.rowState !== DTRowState.Detached)
      .map((row) => existing.get(row) ?? new DTRowBinder(this, row));
    this.notify();
  }

  // ---------------------------------------------------------------
  // DTRowBinder から使う
  // ---------------------------------------------------------------

  /**
   * @internal 入力を、セルの値にする
   * @returns 値か、誤りの内容
   */
  _parse(colName: string, text: string): { value: string | null } | { error: string } {
    const index = this._table.indexOfColumn(colName);
    if (index < 0) {
      throw new Error("A column name is inaccurate. : " + colName);
    }
    const colType = this._table.cols[index].colType;

    if (colType === DTType.String) {
      return { value: text === "" && this.emptyStringAsNull ? null : text };
    }

    try {
      return { value: normalizeCell(colType, text) };
    } catch (e) {
      if (e instanceof DTValueError) {
        return { error: e.message };
      }
      throw e;
    }
  }

  /** @internal 変わったことを知らせる */
  _notify(): void {
    this.notify();
  }

  private notify(): void {
    this._version++;
    for (const listener of [...this._listeners]) {
      listener();
    }
  }
}
