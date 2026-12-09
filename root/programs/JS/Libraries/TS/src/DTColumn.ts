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
// 列と、セルの値の変換（#573）
//
// **セルは、JSON の形（文字列）のまま持つ。**
//   C# の DTRow は型の付いた値を持つが、JavaScript には Decimal・Int64 を誤差なく持つ型が無い
//   （number は 2^53 を超える整数と 10 進の小数を丸める）。文字列で持てば、リソース サーバの値を
//   読み・送り返す間に変わらない。
//
// **入力は、C# の DTColumn.PrimitivetypeFromString が読める形に揃えて入れる**（normalizeCell）。
//   読めない入力は DTValueError にする（行に入れない）。
//   リソース サーバから受けた値は、揃えずにそのまま持つ（受けたものを、そのまま送り返す）。
// ---------------------------------------------------------------

import { DTType, isDTType } from "./DTType.js";

/** 列 */
export class DTColumn {
  /** 列名 */
  readonly colName: string;

  /** 列の型 */
  readonly colType: DTType;

  /**
   * @param colName 列名
   * @param colType 列の型
   */
  constructor(colName: string, colType: DTType) {
    if (!colName) {
      throw new Error("The column name is empty. ");
    }
    if (!isDTType(colType)) {
      throw new Error("The column type is not supported. : " + colType);
    }
    this.colName = colName;
    this.colType = colType;
  }
}

/** 入力を、列の型の値にできない */
export class DTValueError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "DTValueError";
  }
}

// ---------------------------------------------------------------
// 入力を、JSON の形に揃える
// ---------------------------------------------------------------

/** 整数の型の範囲 */
const INT_RANGES: Record<string, [bigint, bigint]> = {
  Int16: [-32768n, 32767n],
  Int32: [-2147483648n, 2147483647n],
  Int64: [-9223372036854775808n, 9223372036854775807n],
};

/** Decimal の整数部の最大（C# の decimal.MaxValue） */
const DECIMAL_MAX_INTEGER = "79228162514264337593543950335";

/** Single の最大（C# の float.MaxValue） */
const SINGLE_MAX = 3.4028234663852886e38;

/** 日時の入力（yyyy-MM-dd・yyyy-MM-ddTHH:mm・yyyy-MM-ddTHH:mm:ss・小数秒 7 桁まで・末尾の Z） */
const DATETIME_PATTERN =
  /^(\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2})(?::(\d{2})(?:\.(\d{1,7}))?)?)?(Z)?$/;

/** Base64 */
const BASE64_PATTERN = /^(?:[A-Za-z0-9+/]{4})*(?:[A-Za-z0-9+/]{2}==|[A-Za-z0-9+/]{3}=)?$/;

function notAValue(colType: DTType): DTValueError {
  return new DTValueError("It is not a value of " + colType + ". ");
}

function outOfRange(colType: DTType): DTValueError {
  return new DTValueError("It is out of the range of " + colType + ". ");
}

/**
 * 入力を、JSON の形（C# の DTColumn.PrimitivetypeFromString が読める形）に揃える
 * @param colType 列の型
 * @param text 入力
 * @returns JSON の形の文字列（空白だけなら null。文字列の列は入力のまま）
 * @throws DTValueError 列の型の値にできない
 * @remarks
 * - 文字列の列は、入力をそのまま返す（空を null にするかは DTTableBinder が決める）
 * - それ以外は前後の空白を除いて読む。数値はカルチャに依存しない形（小数点は「.」、桁区切りは不可）
 * - 日時は C# の "o" 書式（yyyy-MM-ddTHH:mm:ss.fffffff）にする。**時差（+09:00 など）は受けない**
 *   （C# は時差付きの値を、サーバの地方時に変えて読む。どの時刻になるかが画面から分からない）
 */
export function normalizeCell(colType: DTType, text: string): string | null {
  if (colType === DTType.String) {
    return text;
  }

  const t = text.trim();
  if (t === "") {
    return null;
  }

  switch (colType) {
    case DTType.Boolean: {
      const lower = t.toLowerCase();
      if (lower === "true") return "True";
      if (lower === "false") return "False";
      throw notAValue(colType);
    }

    case DTType.Char:
      if (t.length !== 1) throw notAValue(colType);
      return t;

    case DTType.Int16:
    case DTType.Int32:
    case DTType.Int64: {
      if (!/^[+-]?\d+$/.test(t)) throw notAValue(colType);
      const n = BigInt(t);
      const [min, max] = INT_RANGES[colType];
      if (n < min || max < n) throw outOfRange(colType);
      return n.toString();
    }

    case DTType.Decimal:
      return normalizeDecimal(t);

    case DTType.Double:
    case DTType.Single: {
      // **整数部と小数部を、どちらの \d に当てるかが 1 通りに決まる形にする**（\d+\.?\d* は、小数点が無いと
      //   \d+ と \d* の分け方が入力長の数だけあり、読めない値を断るまでに入力長の 2 乗の時間がかかる。ReDoS）
      if (!/^[+-]?(\d+(\.\d*)?|\.\d+)([eE][+-]?\d+)?$/.test(t)) throw notAValue(colType);
      const n = Number(t);
      if (!Number.isFinite(n)) throw outOfRange(colType);
      if (colType === DTType.Single && SINGLE_MAX < Math.abs(n)) throw outOfRange(colType);
      // 「1e+21」も C# で読めるが、書式を C# に寄せて「E」にする
      return String(n).replace("e", "E");
    }

    case DTType.DateTime:
      return normalizeDateTime(t);

    case DTType.ByteArray:
      if (!BASE64_PATTERN.test(t)) throw notAValue(colType);
      return t;

    default:
      throw notAValue(colType);
  }
}

/** Decimal を揃える（符号と整数部の先頭の 0 を除き、小数部は入力の桁のまま） */
function normalizeDecimal(t: string): string {
  const m = /^([+-]?)(\d*)(?:\.(\d*))?$/.exec(t);
  if (!m || (m[2] === "" && (m[3] === undefined || m[3] === ""))) {
    throw notAValue(DTType.Decimal);
  }

  const integer = m[2].replace(/^0+/, "") || "0";
  const fraction = m[3] ?? "";

  if (
    DECIMAL_MAX_INTEGER.length < integer.length ||
    (DECIMAL_MAX_INTEGER.length === integer.length && DECIMAL_MAX_INTEGER < integer) ||
    28 < fraction.length
  ) {
    throw outOfRange(DTType.Decimal);
  }

  // C# の decimal は 0 に符号を持たない（-0.0 は 0.0）
  const isZero = /^0*$/.test(integer + fraction);
  const sign = m[1] === "-" && !isZero ? "-" : "";

  return sign + integer + (fraction === "" ? "" : "." + fraction);
}

/** 日時を C# の "o" 書式にする */
function normalizeDateTime(t: string): string {
  const m = DATETIME_PATTERN.exec(t);
  if (!m) {
    throw new DTValueError("It is not a date and time (yyyy-MM-ddTHH:mm:ss). ");
  }

  const [, y, mo, d, h = "00", mi = "00", s = "00", f = "", z = ""] = m;

  // 実在する日時か（2 月 30 日・25 時などを除く）
  const date = new Date(Date.UTC(Number(y), Number(mo) - 1, Number(d), Number(h), Number(mi), Number(s)));
  if (
    date.getUTCFullYear() !== Number(y) ||
    date.getUTCMonth() !== Number(mo) - 1 ||
    date.getUTCDate() !== Number(d) ||
    date.getUTCHours() !== Number(h) ||
    date.getUTCMinutes() !== Number(mi) ||
    date.getUTCSeconds() !== Number(s) ||
    Number(y) < 1
  ) {
    throw new DTValueError("It is not a date and time (yyyy-MM-ddTHH:mm:ss). ");
  }

  return `${y}-${mo}-${d}T${h}:${mi}:${s}.${f.padEnd(7, "0")}${z}`;
}

// ---------------------------------------------------------------
// 画面に出す形・値の比較
// ---------------------------------------------------------------

/**
 * セルの値を、画面に出す文字列にする
 * @param colType 列の型
 * @param cell セルの値（JSON の形）
 * @returns 文字列（null は空）
 * @remarks 日時は yyyy-MM-ddTHH:mm:ss（HTML の input type="datetime-local" step="1" の値と同じ形。C# 版の既定と同じ）
 */
export function formatCell(colType: DTType, cell: string | null): string {
  if (cell === null) {
    return "";
  }
  if (colType === DTType.DateTime && 19 <= cell.length) {
    return cell.substring(0, 19);
  }
  return cell;
}

/**
 * 2 つのセルの値が同じか（C# の DTRow が「値が変わらない」とみなすか）
 * @remarks
 * 数値は数として比べる（Decimal の 20 と 20.00 は同じ。C# の decimal.Equals と同じ）。
 * 日時は時刻だけを比べる（C# の DateTime.Equals は Kind を見ない）。
 */
export function cellEquals(colType: DTType, a: string | null, b: string | null): boolean {
  if (a === null || b === null) {
    return a === b;
  }

  switch (colType) {
    case DTType.Decimal:
      return trimDecimal(a) === trimDecimal(b);
    case DTType.Double:
    case DTType.Single:
      return Number(a) === Number(b);
    case DTType.Int16:
    case DTType.Int32:
    case DTType.Int64:
      return BigInt(a) === BigInt(b);
    case DTType.DateTime:
      return a.substring(0, 27) === b.substring(0, 27);
    case DTType.Boolean:
      return a.toLowerCase() === b.toLowerCase();
    default:
      return a === b;
  }
}

/** 末尾の「0」を除く（正規表現を使わない。入力長に比例する時間で終わる） */
function trimTrailingZeros(value: string): string {
  let end = value.length;
  while (0 < end && value.charCodeAt(end - 1) === 0x30) end--;
  return value.substring(0, end);
}

/** Decimal の、比べるための形（小数部の末尾の 0 と、符号付きの 0 を除く） */
function trimDecimal(value: string): string {
  let v = value.trim().replace(/^\+/, "");
  if (v.includes(".")) {
    // **末尾の 0 は、文字を数えて落とす**（/0+$/ は、0 の並びの各位置から照合をやり直し、入力長の 2 乗の時間がかかる。ReDoS）
    v = trimTrailingZeros(v);
    if (v.endsWith(".")) v = v.substring(0, v.length - 1);
  }
  const negative = v.startsWith("-");
  v = v.replace(/^-/, "").replace(/^0+(?=\d)/, "");
  return (negative && v !== "0" ? "-" : "") + v;
}
