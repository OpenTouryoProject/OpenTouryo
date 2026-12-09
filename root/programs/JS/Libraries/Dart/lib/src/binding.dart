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
//   C# 版・TypeScript 版（JS/Libraries/CS・TS）と同じ振る舞いにする。
//
// **画面に出すのは、削除されていない行だけ。**
//   削除した行（Deleted）と変更前の値（Original）は DTTable の中に持ち続け、
//   リソース サーバへ送り返す（DTTables.tableToJson）。画面には出さない。
//
// **セルは文字列で読み書きする。**（DTRowBinder の get・set）
//   列の型の値にできない入力は行に入れず、誤りとして持つ。
//
// **変わったことを知らせる。**（addListener・removeListener・version）
//   Flutter の Listenable と同じ形にしてある（このライブラリは Flutter に依存しないので、Listenable そのものではない）。
//   Flutter では、ChangeNotifier で包むか、setState を呼ぶ（App_Flutter の BinderNotifier）。
// ---------------------------------------------------------------

part of 'dt_tables.dart';

/// 表を画面の表にバインドするための補助
class DTTableBinder {
  /// [table] リソース サーバから受けた表
  ///
  /// [emptyStringAsNull] 空の入力を null にするか（文字列の列）。既定は真。**DB で NULL の列は、画面では空になる。**
  /// 偽にすると、空の入力欄を一度でも書き換えた行は、NULL ではなく空文字列で更新される。文字列以外の列は、常に null にする。
  DTTableBinder(this.table, {this.emptyStringAsNull = true}) {
    refresh();
  }

  /// 表（送り返すときは DTTables.tableToJson(binder.table)）
  final DTTable table;

  /// 空の入力を null にするか（文字列の列）
  final bool emptyStringAsNull;

  List<DTRowBinder> _rows = const [];
  final List<void Function()> _listeners = [];
  int _version = 0;

  /// 列（並びの順）
  List<DTColumn> get columns => table.cols;

  /// 画面に出す行（Deleted・Detached を除く）
  List<DTRowBinder> get rows => _rows;

  /// 入力の誤りがあるか（**真のうちは、送り返さないこと。** 誤った入力は行に入っていない）
  bool get hasErrors => _rows.any((r) => r.hasErrors);

  /// 変わるたびに増える数
  int get version => _version;

  /// 変わったことを知らせる先を登録する
  void addListener(void Function() listener) => _listeners.add(listener);

  /// 登録を外す
  void removeListener(void Function() listener) => _listeners.remove(listener);

  // ---------------------------------------------------------------
  // 行の操作
  // ---------------------------------------------------------------

  /// 行を追加する（Added）
  DTRowBinder addRow() {
    final row = DTRowBinder._(this, table.addNew());
    _rows = List.unmodifiable([..._rows, row]);
    _notify();
    return row;
  }

  /// 行を削除する
  ///
  /// **追加した行（Added）は、表から取り除く。**
  ///   Deleted にして送ると、リソース サーバの DataTable では「DB に在った行を消す」になり、無い行の DELETE が流れる。
  ///
  /// **変更した行（Modified）は、変更を取り消してから Deleted にする。**
  ///   画面では、削除は変更を捨てる（消す行の、編集中の値は意味を持たない）。C# 版と同じ。
  void deleteRow(DTRowBinder row) {
    final index = table._rows.indexOf(row.row);
    if (index < 0 || !_rows.contains(row)) {
      throw ArgumentError.value(row, 'row', 'The row does not belong to this table. ');
    }

    switch (row.row.rowState) {
      case DTRowState.added:
        table.removeAt(index);
      case DTRowState.modified:
        row.row._reject(); // Unchanged に戻る
        table.delete(index);
      case DTRowState.unchanged:
        table.delete(index);
      case DTRowState.deleted:
      case DTRowState.detached:
        // 画面に出していないので、来ない。
        break;
    }

    _rows = List.unmodifiable(_rows.where((r) => !identical(r, row)));
    _notify();
  }

  /// 変更を確定する（送り返して、リソース サーバの更新が済んだあとに呼ぶ。Deleted の行が消える）
  void acceptChanges() {
    table.acceptChanges();
    refresh();
  }

  /// 変更を取り消す（追加した行は消え、削除した行は戻る。入力の誤りも捨てる）
  ///
  /// **値が戻るのは、表が変更前の値を持つ（keepOriginal）ときだけ。**
  void rejectChanges() {
    table.rejectChanges();
    _rows = const [];
    refresh();
  }

  /// 行の状態ごとの行数（画面に出していない行も数える）
  int countRows(Set<DTRowState> states) => table._rows.where((r) => states.contains(r.rowState)).length;

  /// 画面に出す行を、表から作り直す（表を直に操作したあとに呼ぶ。既に在る行の、入力の誤りは引き継ぐ）
  void refresh() {
    final existing = {for (final b in _rows) b.row: b};
    _rows = List.unmodifiable([
      for (final r in table._rows)
        if (r.rowState != DTRowState.deleted && r.rowState != DTRowState.detached)
          existing[r] ?? DTRowBinder._(this, r),
    ]);
    _notify();
  }

  /// 入力を、セルの値にする（値か、誤りの内容）
  ({String? value, String? error}) _parse(String colName, String text) {
    final index = table.indexOfColumn(colName);
    if (index < 0) {
      throw ArgumentError.value(colName, 'colName', 'A column name is inaccurate. ');
    }
    final colType = table._cols[index].colType;

    if (colType == DTType.string) {
      return (value: text.isEmpty && emptyStringAsNull ? null : text, error: null);
    }

    try {
      return (value: normalizeCell(colType, text), error: null);
    } on DTValueError catch (e) {
      return (value: null, error: e.message);
    }
  }

  void _notify() {
    _version++;
    for (final listener in List.of(_listeners)) {
      listener();
    }
  }
}

/// 行を画面の表の 1 行にバインドするための補助（DTTableBinder.rows・addRow から得る）
class DTRowBinder {
  DTRowBinder._(this._owner, this.row);

  final DTTableBinder _owner;

  /// 行
  final DTRow row;

  /// 列の型の値にできなかった入力（列名 → 入力）
  final Map<String, String> _invalidTexts = {};

  /// 誤りの内容（列名 → 内容）
  final Map<String, String> _errors = {};

  /// 行の状態
  DTRowState get rowState => row.rowState;

  /// 入力の誤りがあるか
  bool get hasErrors => _errors.isNotEmpty;

  /// セルを、画面に出す文字列で返す（null は空。日時は yyyy-MM-ddTHH:mm:ss）
  ///
  /// **誤った入力があれば、その入力**（利用者が直せるように）。
  String get(String colName) {
    final invalid = _invalidTexts[colName];
    if (invalid != null) {
      return invalid;
    }
    final index = _indexOf(colName);
    return formatCell(_owner.table._cols[index].colType, row.get(index));
  }

  /// 入力を、セルに入れる
  ///
  /// **列の型の値にできない入力は、行に入れずに誤りとして持つ**（getError）。正しく入れ直すと、誤りは消える。
  /// 値が変わらなければ、行の状態も変わらない（DTRow.set）。
  void set(String colName, String text) {
    final result = _owner._parse(colName, text);

    if (result.error != null) {
      _invalidTexts[colName] = text;
      _errors[colName] = result.error!;
    } else {
      _invalidTexts.remove(colName);
      _errors.remove(colName);
      row.set(colName, result.value);
    }

    _owner._notify();
  }

  /// 入力の誤り（無ければ null）
  String? getError(String colName) => _errors[colName];

  /// セルが変更されているか（変更したセルを目立たせるのに使う）
  ///
  /// **変更前の値を持つ行（keepOriginal の表の、Modified の行）だけ判定できる。** それ以外は偽を返す。
  /// JSON の形で比べる（C# 版と同じ。Decimal の 20 と 20.00 は「変更あり」）。
  bool isModified(String colName) {
    if (row.rowState != DTRowState.modified || !row.hasOriginal) {
      return false;
    }
    final index = _indexOf(colName);
    return row.getOriginal(index) != row.get(index);
  }

  int _indexOf(String colName) {
    final index = _owner.table.indexOfColumn(colName);
    if (index < 0) {
      throw ArgumentError.value(colName, 'colName', 'A column name is inaccurate. ');
    }
    return index;
  }
}
