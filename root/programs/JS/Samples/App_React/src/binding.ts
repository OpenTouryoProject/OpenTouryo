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
// React で DTTableBinder を使うための補助（#573）
// ---------------------------------------------------------------

import { useSyncExternalStore } from "react";
import type { DTRowBinder, DTTableBinder } from "opentouryo-frontend-dto";

/** 表が無いときの subscribe（何もしない） */
const noSubscribe = () => () => {};

/**
 * DTTableBinder が変わったら、描き直す
 * @remarks
 * DTTableBinder は値を自分の中で変える（React の state ではない）。変わったことを subscribe で知らせるので、
 * useSyncExternalStore で受ける。返す値（version）は使わなくてよい。
 */
export function useBinder(binder: DTTableBinder | null): number {
  return useSyncExternalStore(
    binder ? binder.subscribe : noSubscribe,
    () => (binder ? binder.version : -1),
  );
}

/** 行ごとの key */
const rowKeys = new WeakMap<DTRowBinder, number>();
let nextRowKey = 0;

/**
 * 行の key（React の要素の key）
 * @remarks
 * **行の位置を key にしないこと。** 行を削除すると後ろの行の位置がずれ、別の行の入力欄が使い回される。
 * 追加した行は主キーが空なので、主キーも使えない。行（DTRowBinder）ごとに番号を振る。
 */
export function rowKey(row: DTRowBinder): number {
  let key = rowKeys.get(row);
  if (key === undefined) {
    key = nextRowKey++;
    rowKeys.set(row, key);
  }
  return key;
}
