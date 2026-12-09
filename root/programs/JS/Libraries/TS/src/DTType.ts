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
// 列の型と行の状態（#573）
//   C# の DTType・DTRowState（CS/Frameworks/Infrastructure/Public/Dto）に合わせる。
//   **enum を使わない**（TypeScript の enum は、型を消すだけでは JavaScript にならない。erasableSyntaxOnly）。
// ---------------------------------------------------------------

/** 列の型。値は JSON の cols[].type の文字列（C# の DTColumn.EnumToString と同じ） */
export const DTType = {
  Boolean: "Boolean",
  ByteArray: "ByteArray",
  Char: "Char",
  DateTime: "DateTime",
  Decimal: "Decimal",
  Double: "Double",
  Int16: "Int16",
  Int32: "Int32",
  Int64: "Int64",
  Single: "Single",
  String: "String",
} as const;

/** 列の型 */
export type DTType = (typeof DTType)[keyof typeof DTType];

/** 列の型の文字列か */
export function isDTType(value: string): value is DTType {
  return Object.prototype.hasOwnProperty.call(DTType, value);
}

/**
 * 行の状態。値は JSON の rows[].state の数値（C# の DTRowState と同じ）。
 * フラグなので、論理和で複数を表せる（countRows など）。
 */
export const DTRowState = {
  /** どの表にも属さない */
  Detached: 1,
  /** 追加した */
  Added: 2,
  /** 変更した */
  Modified: 4,
  /** 削除した */
  Deleted: 8,
  /** 変更していない */
  Unchanged: 16,
} as const;

/** 行の状態 */
export type DTRowState = (typeof DTRowState)[keyof typeof DTRowState];
