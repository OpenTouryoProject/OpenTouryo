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
//   JSON の上の値（wire・value）は C# と同じ。
// ---------------------------------------------------------------

/// 列の型
enum DTType {
  boolean('Boolean'),
  byteArray('ByteArray'),
  char('Char'),
  dateTime('DateTime'),
  decimal('Decimal'),
  double_('Double'),
  int16('Int16'),
  int32('Int32'),
  int64('Int64'),
  single('Single'),
  string('String');

  const DTType(this.wire);

  /// JSON の cols[].type の文字列（C# の DTColumn.EnumToString と同じ）
  final String wire;

  /// JSON の文字列から（無ければ null）
  static DTType? fromWire(String wire) {
    for (final t in DTType.values) {
      if (t.wire == wire) return t;
    }
    return null;
  }
}

/// 行の状態
enum DTRowState {
  /// どの表にも属さない
  detached(1),

  /// 追加した
  added(2),

  /// 変更した
  modified(4),

  /// 削除した
  deleted(8),

  /// 変更していない
  unchanged(16);

  const DTRowState(this.value);

  /// JSON の rows[].state の数値（C# の DTRowState と同じ）
  final int value;

  /// JSON の数値から（無ければ null）
  static DTRowState? fromValue(int value) {
    for (final s in DTRowState.values) {
      if (s.value == value) return s;
    }
    return null;
  }
}
