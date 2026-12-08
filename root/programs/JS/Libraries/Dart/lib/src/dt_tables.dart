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
// 行・表・表の集まりと、JSON との変換（#573）。TypeScript 版（JS/Libraries/TS）と同じ振る舞い
//
// **JSON の形は、C# の DTTables（CS/Frameworks/Infrastructure/Public/Dto/DTTables.cs の「JSON」の節）と同じ。**
//   { "tbls": [ { "tbl": 表名, "korg": 変更前の値を持つか,
//                 "cols": [ { "name": 列名, "type": 型 } ],
//                 "rows": [ { "cels": [セル], "ocels": [変更前のセル] か null, "state": 行の状態 } ] } ] }
//   プロパティの並びも C#（Newtonsoft.Json）と同じにしてある。JS/Libraries/TS/tests/fixtures の見本で確かめる。
//
// 表へのバインドの補助（binding.dart）は、行の内部（状態の変更・取り消し）を使うので、同じライブラリ（part）にしてある。
// ---------------------------------------------------------------

import 'dart:convert';

import 'dt_column.dart';
import 'dt_type.dart';

part 'binding.dart';

/// 表名に使える文字（C# の DTTable.TableName と同じ）
final RegExp _tableNamePattern = RegExp(r'^[a-zA-Z0-9_-]+$');

/// 行
class DTRow {
  DTRow._(this._table, this._rowState) : _cells = List<String?>.filled(_table.cols.length, null);

  final DTTable _table;
  List<String?> _cells;
  List<String?>? _original;
  DTRowState _rowState;

  /// 行の状態
  DTRowState get rowState => _rowState;

  /// 変更前の値を持つか（変更前の値を持つ表で、変更した行）
  bool get hasOriginal => _original != null;

  /// セル（JSON の形。並びは列の順）
  List<String?> get cells => List.unmodifiable(_cells);

  /// 変更前のセル（持たなければ null）
  List<String?>? get originalCells => _original == null ? null : List.unmodifiable(_original!);

  /// セルの値（JSON の形の文字列。値が無ければ null）。[col] は列名か位置
  String? get(Object col) => _cells[_indexOf(col)];

  /// 変更前の値（持っていなければ、今の値）。[col] は列名か位置
  String? getOriginal(Object col) {
    final index = _indexOf(col);
    return _original != null ? _original![index] : _cells[index];
  }

  /// セルの値を変える
  ///
  /// [value] は、文字列の列のほかは normalizeCell で JSON の形に揃えて入れる（null は値なし）。
  /// 列の型の値にできなければ [DTValueError]。C# の DTRow のインデクサと同じ規則で、行の状態が変わる。
  /// - **値が変わらなければ、何もしない**（Unchanged のまま。cellEquals）
  /// - Unchanged・Modified の行は Modified になる。Added・Deleted の行は変わらない
  /// - **変更前の値を持つ表なら、初めて変えるときに、変える前の値を退避する**（Added・Deleted の行は退避しない）
  void set(Object col, String? value) {
    final index = _indexOf(col);
    final colType = _table.cols[index].colType;
    final cell = value == null ? null : normalizeCell(colType, value);

    if (cellEquals(colType, _cells[index], cell)) {
      return;
    }

    final keepsState = _rowState == DTRowState.added || _rowState == DTRowState.deleted;
    if (!keepsState && _original == null && _table.keepOriginal) {
      _original = List<String?>.of(_cells);
    }

    _cells[index] = cell;

    if (!keepsState) {
      _rowState = DTRowState.modified;
    }
  }

  void _accept() {
    _original = null;
    _rowState = DTRowState.unchanged;
  }

  void _reject() {
    if (_original != null) {
      _cells = _original!;
      _original = null;
    }
    _rowState = DTRowState.unchanged;
  }

  int _indexOf(Object col) {
    final index = col is int ? col : (col is String ? _table.indexOfColumn(col) : -1);
    if (index < 0 || _table.cols.length <= index) {
      throw ArgumentError.value(col, 'col', 'A column name is inaccurate. ');
    }
    return index;
  }
}

/// 表
class DTTable {
  /// [tableName] 表名（英数字・「_」・「-」）
  DTTable(this.tableName) {
    if (!_tableNamePattern.hasMatch(tableName)) {
      throw ArgumentError.value(tableName, 'tableName',
          'A table name is inaccurate. Regular expression of the character which can be used: "^[a-zA-Z0-9_-]+\$"');
    }
  }

  /// 表名
  final String tableName;

  /// 変更前の値（Original）を持つか
  ///
  /// **リソース サーバが keepOriginal: true で作った表は、真で届く**（JSON の korg）。
  /// 真なら、変更した行の変更前の値を持ち、送り返す。リソース サーバは、それを楽観排他の WHERE に使う（#567）。
  bool keepOriginal = false;

  final List<DTColumn> _cols = [];
  final Map<String, int> _colIndex = {};
  final List<DTRow> _rows = [];

  /// 列（並びの順）
  List<DTColumn> get cols => List.unmodifiable(_cols);

  /// 行（削除した行を含む。画面に出す行は DTTableBinder.rows）
  List<DTRow> get rows => List.unmodifiable(_rows);

  /// 列名の位置（無ければ -1）
  int indexOfColumn(String colName) => _colIndex[colName] ?? -1;

  /// 列を足す（行を足す前に）
  DTColumn addColumn(String colName, DTType colType) {
    if (_colIndex.containsKey(colName)) {
      throw StateError('The column name overlaps. ');
    }
    if (_rows.isNotEmpty) {
      throw StateError('Since a row already exists, a column cannot be added. ');
    }
    final col = DTColumn(colName, colType);
    _colIndex[colName] = _cols.length;
    _cols.add(col);
    return col;
  }

  /// 行を足す（Added。値はすべて null）
  DTRow addNew() {
    if (_cols.isEmpty) {
      throw StateError('The column is not set up. ');
    }
    final row = DTRow._(this, DTRowState.added);
    _rows.add(row);
    return row;
  }

  /// 行を削除する（Deleted にする。表には残り、送り返す）。追加した行を取り除くなら [removeAt]
  void delete(int index) {
    _rowAt(index)._rowState = DTRowState.deleted;
  }

  /// 行を表から取り除く（送り返さない）
  void removeAt(int index) {
    _rowAt(index);
    _rows.removeAt(index);
  }

  /// 追加・変更・削除した行
  List<DTRow> getChanges() => _rows
      .where((r) =>
          r.rowState == DTRowState.added || r.rowState == DTRowState.modified || r.rowState == DTRowState.deleted)
      .toList();

  /// 変更を確定する（削除した行は取り除き、ほかは Unchanged にして変更前の値を捨てる）
  void acceptChanges() {
    _rows.removeWhere((r) => r.rowState == DTRowState.deleted);
    for (final r in _rows) {
      r._accept();
    }
  }

  /// 変更を取り消す（追加した行は取り除き、ほかは Unchanged に戻す）
  ///
  /// **値が戻るのは、変更前の値を持つ表（keepOriginal）だけ。** 持たない表は、行の状態だけが戻る（C# と同じ）。
  void rejectChanges() {
    _rows.removeWhere((r) => r.rowState == DTRowState.added);
    for (final r in _rows) {
      r._reject();
    }
  }

  DTRow _rowAt(int index) {
    if (index < 0 || _rows.length <= index) {
      throw RangeError.index(index, _rows, 'index', 'The row index is out of range. ');
    }
    return _rows[index];
  }
}

/// 表の集まり
class DTTables {
  final List<DTTable> _tables = [];
  final Map<String, int> _nameIndex = {};

  /// 表（並びの順）
  List<DTTable> get tables => List.unmodifiable(_tables);

  /// 表の数
  int get count => _tables.length;

  /// 表（[key] は表名か位置）
  DTTable get(Object key) {
    final index = key is int ? key : (key is String ? (_nameIndex[key] ?? -1) : -1);
    if (index < 0 || _tables.length <= index) {
      throw ArgumentError.value(key, 'key', 'A table name is inaccurate. ');
    }
    return _tables[index];
  }

  /// 表があるか
  bool has(String tableName) => _nameIndex.containsKey(tableName);

  /// 表を足す
  void add(DTTable table) {
    if (_nameIndex.containsKey(table.tableName)) {
      throw StateError('Table name overlaps. ');
    }
    _nameIndex[table.tableName] = _tables.length;
    _tables.add(table);
  }

  // ---------------------------------------------------------------
  // JSON
  // ---------------------------------------------------------------

  /// JSON の形（Map・List）にする
  Map<String, Object?> toJsonObject() => {
        'tbls': [
          for (final t in _tables)
            {
              'tbl': t.tableName,
              'korg': t.keepOriginal,
              'cols': [
                for (final c in t._cols) {'name': c.colName, 'type': c.colType.wire}
              ],
              'rows': [
                for (final r in t._rows)
                  {
                    'cels': List<String?>.of(r._cells),
                    // **変更前の値は、持っている行にだけ付ける**（C# と同じ。#567）
                    'ocels': r._original == null ? null : List<String?>.of(r._original!),
                    'state': r.rowState.value,
                  }
              ],
            }
        ],
      };

  /// JSON の文字列にする（リソース サーバへ送る形）
  String toJson() => jsonEncode(toJsonObject());

  /// JSON の形から作る（**受けたセルは、揃えずにそのまま持つ**）
  static DTTables fromJsonObject(Map<String, Object?>? jTbls) {
    final dtts = DTTables();
    final tbls = jTbls?['tbls'] as List<Object?>?;
    if (tbls == null) {
      return dtts;
    }

    for (final jTbl in tbls.cast<Map<String, Object?>>()) {
      final table = DTTable(jTbl['tbl'] as String);
      table.keepOriginal = jTbl['korg'] == true;
      dtts.add(table);

      for (final jCol in (jTbl['cols'] as List<Object?>? ?? const []).cast<Map<String, Object?>>()) {
        final type = DTType.fromWire(jCol['type'] as String);
        if (type == null) {
          throw FormatException('The column type is not supported. : ${jCol['type']}');
        }
        table.addColumn(jCol['name'] as String, type);
      }

      for (final jRow in (jTbl['rows'] as List<Object?>? ?? const []).cast<Map<String, Object?>>()) {
        final state = DTRowState.fromValue(jRow['state'] as int);
        if (state == null) {
          throw FormatException('The row state is inaccurate. : ${jRow['state']}');
        }
        final cels = (jRow['cels'] as List<Object?>?)?.cast<String?>() ?? const <String?>[];
        final ocels = (jRow['ocels'] as List<Object?>?)?.cast<String?>();

        final row = DTRow._(table, state);
        row._cells = [for (var i = 0; i < table._cols.length; i++) i < cels.length ? cels[i] : null];
        row._original =
            ocels == null ? null : [for (var i = 0; i < table._cols.length; i++) i < ocels.length ? ocels[i] : null];
        table._rows.add(row);
      }
    }

    return dtts;
  }

  /// JSON の文字列から作る（リソース サーバが返した形）
  static DTTables fromJson(String json) => fromJsonObject(jsonDecode(json) as Map<String, Object?>);

  /// 表 1 つを、送る形（DTTables の JSON）にする
  static String tableToJson(DTTable table) {
    final dtts = DTTables();
    dtts.add(table);
    return dtts.toJson();
  }
}
