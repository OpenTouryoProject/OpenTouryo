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
// 列と、セルの値の変換（#573）。TypeScript 版（JS/Libraries/TS の DTColumn.ts）と同じ規則
//
// **セルは、JSON の形（文字列）のまま持つ。**
//   Flutter Web（JavaScript）では int が 2^53 を超える値を丸め、double は 10 進の小数を丸める。
//   文字列で持てば、リソース サーバの値を読み・送り返す間に変わらない。
//
// **入力は、C# の DTColumn.PrimitivetypeFromString が読める形に揃えて入れる**（normalizeCell）。
//   読めない入力は DTValueError にする（行に入れない）。
//   リソース サーバから受けた値は、揃えずにそのまま持つ。
// ---------------------------------------------------------------

import 'dt_type.dart';

/// 列
class DTColumn {
  /// [colName] 列名・[colType] 列の型
  DTColumn(this.colName, this.colType) {
    if (colName.isEmpty) {
      throw ArgumentError.value(colName, 'colName', 'The column name is empty. ');
    }
  }

  /// 列名
  final String colName;

  /// 列の型
  final DTType colType;
}

/// 入力を、列の型の値にできない
class DTValueError implements Exception {
  DTValueError(this.message);

  /// 誤りの内容
  final String message;

  @override
  String toString() => 'DTValueError: $message';
}

// ---------------------------------------------------------------
// 入力を、JSON の形に揃える
// ---------------------------------------------------------------

/// 整数の型の範囲
final Map<DTType, (BigInt, BigInt)> _intRanges = {
  DTType.int16: (BigInt.from(-32768), BigInt.from(32767)),
  DTType.int32: (BigInt.from(-2147483648), BigInt.from(2147483647)),
  DTType.int64: (BigInt.parse('-9223372036854775808'), BigInt.parse('9223372036854775807')),
};

/// Decimal の整数部の最大（C# の decimal.MaxValue）
const String _decimalMaxInteger = '79228162514264337593543950335';

/// Single の最大（C# の float.MaxValue）
const double _singleMax = 3.4028234663852886e38;

/// 日時の入力（yyyy-MM-dd・yyyy-MM-ddTHH:mm・yyyy-MM-ddTHH:mm:ss・小数秒 7 桁まで・末尾の Z）
final RegExp _dateTimePattern =
    RegExp(r'^(\d{4})-(\d{2})-(\d{2})(?:[T ](\d{2}):(\d{2})(?::(\d{2})(?:\.(\d{1,7}))?)?)?(Z)?$');

/// Base64
final RegExp _base64Pattern = RegExp(r'^(?:[A-Za-z0-9+/]{4})*(?:[A-Za-z0-9+/]{2}==|[A-Za-z0-9+/]{3}=)?$');

DTValueError _notAValue(DTType colType) => DTValueError('It is not a value of ${colType.wire}. ');

DTValueError _outOfRange(DTType colType) => DTValueError('It is out of the range of ${colType.wire}. ');

/// 入力を、JSON の形（C# の DTColumn.PrimitivetypeFromString が読める形）に揃える
///
/// 戻り値は JSON の形の文字列（空白だけなら null。文字列の列は入力のまま）。
/// 列の型の値にできなければ [DTValueError]。
/// - 文字列の列は、入力をそのまま返す（空を null にするかは DTTableBinder が決める）
/// - それ以外は前後の空白を除いて読む。数値はカルチャに依存しない形（小数点は「.」、桁区切りは不可）
/// - 日時は C# の "o" 書式（yyyy-MM-ddTHH:mm:ss.fffffff）にする。**時差（+09:00 など）は受けない**
///   （C# は時差付きの値を、サーバの地方時に変えて読む。どの時刻になるかが画面から分からない）
String? normalizeCell(DTType colType, String text) {
  if (colType == DTType.string) {
    return text;
  }

  final t = text.trim();
  if (t.isEmpty) {
    return null;
  }

  switch (colType) {
    case DTType.boolean:
      final lower = t.toLowerCase();
      if (lower == 'true') return 'True';
      if (lower == 'false') return 'False';
      throw _notAValue(colType);

    case DTType.char:
      if (t.length != 1) throw _notAValue(colType);
      return t;

    case DTType.int16:
    case DTType.int32:
    case DTType.int64:
      if (!RegExp(r'^[+-]?\d+$').hasMatch(t)) throw _notAValue(colType);
      final n = BigInt.parse(t.startsWith('+') ? t.substring(1) : t);
      final (min, max) = _intRanges[colType]!;
      if (n < min || max < n) throw _outOfRange(colType);
      return n.toString();

    case DTType.decimal:
      return _normalizeDecimal(t);

    case DTType.double_:
    case DTType.single:
      // **整数部と小数部を、どちらの \d に当てるかが 1 通りに決まる形にする**（\d+\.?\d* は、小数点が無いと
      //   \d+ と \d* の分け方が入力長の数だけあり、読めない値を断るまでに入力長の 2 乗の時間がかかる。ReDoS）
      if (!RegExp(r'^[+-]?(\d+(\.\d*)?|\.\d+)([eE][+-]?\d+)?$').hasMatch(t)) throw _notAValue(colType);
      final n = double.parse(t);
      if (!n.isFinite) throw _outOfRange(colType);
      if (colType == DTType.single && _singleMax < n.abs()) throw _outOfRange(colType);
      return _formatDouble(n);

    case DTType.dateTime:
      return _normalizeDateTime(t);

    case DTType.byteArray:
      if (!_base64Pattern.hasMatch(t)) throw _notAValue(colType);
      return t;

    case DTType.string:
      return text; // 上で返している
  }
}

/// double を、TypeScript 版（JavaScript の String(n)）と同じ形にする（C# の "R" でも読める）
String _formatDouble(double n) {
  if (n == 0) return '0'; // -0 も 0
  var s = n.toString(); // 100.0・1e+21・1e-7
  if (s.endsWith('.0')) s = s.substring(0, s.length - 2);
  return s.replaceFirst('e', 'E');
}

/// Decimal を揃える（符号と整数部の先頭の 0 を除き、小数部は入力の桁のまま）
String _normalizeDecimal(String t) {
  final m = RegExp(r'^([+-]?)(\d*)(?:\.(\d*))?$').firstMatch(t);
  if (m == null || (m.group(2)!.isEmpty && (m.group(3) ?? '').isEmpty)) {
    throw _notAValue(DTType.decimal);
  }

  var integer = m.group(2)!.replaceFirst(RegExp(r'^0+'), '');
  if (integer.isEmpty) integer = '0';
  final fraction = m.group(3) ?? '';

  if (_decimalMaxInteger.length < integer.length ||
      (_decimalMaxInteger.length == integer.length && _decimalMaxInteger.compareTo(integer) < 0) ||
      28 < fraction.length) {
    throw _outOfRange(DTType.decimal);
  }

  // C# の decimal は 0 に符号を持たない（-0.0 は 0.0）
  final isZero = RegExp(r'^0*$').hasMatch(integer + fraction);
  final sign = m.group(1) == '-' && !isZero ? '-' : '';

  return sign + integer + (fraction.isEmpty ? '' : '.$fraction');
}

/// 日時を C# の "o" 書式にする
String _normalizeDateTime(String t) {
  final m = _dateTimePattern.firstMatch(t);
  const message = 'It is not a date and time (yyyy-MM-ddTHH:mm:ss). ';
  if (m == null) {
    throw DTValueError(message);
  }

  final y = m.group(1)!, mo = m.group(2)!, d = m.group(3)!;
  final h = m.group(4) ?? '00', mi = m.group(5) ?? '00', s = m.group(6) ?? '00';
  final f = m.group(7) ?? '', z = m.group(8) ?? '';

  // 実在する日時か（2 月 30 日・25 時などを除く）
  final date = DateTime.utc(int.parse(y), int.parse(mo), int.parse(d), int.parse(h), int.parse(mi), int.parse(s));
  if (date.year != int.parse(y) ||
      date.month != int.parse(mo) ||
      date.day != int.parse(d) ||
      date.hour != int.parse(h) ||
      date.minute != int.parse(mi) ||
      date.second != int.parse(s) ||
      int.parse(y) < 1) {
    throw DTValueError(message);
  }

  return '$y-$mo-${d}T$h:$mi:$s.${f.padRight(7, '0')}$z';
}

// ---------------------------------------------------------------
// 画面に出す形・値の比較
// ---------------------------------------------------------------

/// セルの値を、画面に出す文字列にする（null は空。日時は yyyy-MM-ddTHH:mm:ss）
String formatCell(DTType colType, String? cell) {
  if (cell == null) {
    return '';
  }
  if (colType == DTType.dateTime && 19 <= cell.length) {
    return cell.substring(0, 19);
  }
  return cell;
}

/// 2 つのセルの値が同じか（C# の DTRow が「値が変わらない」とみなすか）
///
/// 数値は数として比べる（Decimal の 20 と 20.00 は同じ。C# の decimal.Equals と同じ）。
/// 日時は時刻だけを比べる（C# の DateTime.Equals は Kind を見ない）。
bool cellEquals(DTType colType, String? a, String? b) {
  if (a == null || b == null) {
    return a == b;
  }

  switch (colType) {
    case DTType.decimal:
      return _trimDecimal(a) == _trimDecimal(b);
    case DTType.double_:
    case DTType.single:
      return double.parse(a) == double.parse(b);
    case DTType.int16:
    case DTType.int32:
    case DTType.int64:
      return BigInt.parse(a) == BigInt.parse(b);
    case DTType.dateTime:
      return _head(a, 27) == _head(b, 27);
    case DTType.boolean:
      return a.toLowerCase() == b.toLowerCase();
    default:
      return a == b;
  }
}

String _head(String s, int n) => s.length <= n ? s : s.substring(0, n);

/// 末尾の「0」を除く（正規表現を使わない。入力長に比例する時間で終わる）
String _trimTrailingZeros(String value) {
  var end = value.length;
  while (0 < end && value.codeUnitAt(end - 1) == 0x30) {
    end--;
  }
  return value.substring(0, end);
}

/// Decimal の、比べるための形（小数部の末尾の 0 と、符号付きの 0 を除く）
String _trimDecimal(String value) {
  var v = value.trim().replaceFirst(RegExp(r'^\+'), '');
  if (v.contains('.')) {
    // **末尾の 0 は、文字を数えて落とす**（0+$ は、0 の並びの各位置から照合をやり直し、入力長の 2 乗の時間がかかる。ReDoS）
    v = _trimTrailingZeros(v);
    if (v.endsWith('.')) v = v.substring(0, v.length - 1);
  }
  final negative = v.startsWith('-');
  v = v.replaceFirst(RegExp(r'^-'), '').replaceFirst(RegExp(r'^0+(?=\d)'), '');
  return (negative && v != '0' ? '-' : '') + v;
}
