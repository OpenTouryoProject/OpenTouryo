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
// 表編集（#573）。Suppliers・Products の画面が使う。App_React の TableEditor.tsx と同じ
//
// リソース サーバから汎用 DTO（DTTables）の JSON を受け、表にバインドして編集し、まとめて送り返す。
//   一覧 : POST 〈selectUrl〉 → { 〈property〉: "<DTTables の JSON>" }
//   更新 : POST 〈updateUrl〉 ← { 〈property〉: "<編集する表だけの DTTables の JSON>" }
//          → { "insertCount", "updateCount", "deleteCount" }
//
// **画面に出すのは削除されていない行だけ。** 削除した行と変更前の値は DTTable に持ち、送り返す
// （DTTableBinder。JS/Libraries/Dart/README.md）。リソース サーバは行の状態で INSERT・UPDATE・DELETE を振り分ける。
//
// E2E（Playwright）が部品を探せるよう、Semantics の identifier を付けてある（README.md 4 節）。
// ---------------------------------------------------------------

import 'package:flutter/material.dart';
import 'package:opentouryo_frontend_dto/opentouryo_frontend_dto.dart';

import 'dto_api.dart';
import 'widgets.dart';

/// 選択肢（値・表示）
typedef Choice = ({String value, String label});

/// 表編集
class TableEditor extends StatefulWidget {
  const TableEditor({
    super.key,
    required this.api,
    required this.title,
    this.description,
    required this.selectUrl,
    required this.updateUrl,
    required this.property,
    required this.tableName,
    required this.keyColumn,
    this.makeChoices,
    this.initRow,
  });

  final DtoApi api;

  /// 見出し
  final String title;

  /// 見出しの下の説明
  final String? description;

  /// 一覧の URL
  final String selectUrl;

  /// 一括更新の URL
  final String updateUrl;

  /// 応答・要求の、表の JSON を持つプロパティ（camelCase）
  final String property;

  /// 編集する表の名前
  final String tableName;

  /// 主キー（IDENTITY）の列。入力させず、追加した行は空のまま送る（DB が採番する）
  final String keyColumn;

  /// 外部キーの列の選択肢を、受けた表の集まりから作る（列名 → 選択肢）。**選択肢の表は送り返さない**
  final Map<String, List<Choice>> Function(DTTables dtts)? makeChoices;

  /// 行を追加したときの初期値
  final void Function(DTRowBinder row)? initRow;

  @override
  State<TableEditor> createState() => _TableEditorState();
}

const Set<DTRowState> _changed = {DTRowState.added, DTRowState.modified, DTRowState.deleted};

/// 行ごとの key（**行の位置を key にしない。** 行を削除すると、別の行の入力欄が使い回される）
final Expando<int> _rowKeys = Expando();
int _nextRowKey = 0;
int _rowKey(DTRowBinder row) => _rowKeys[row] ??= _nextRowKey++;

class _TableEditorState extends State<TableEditor> with BusyState {
  BinderNotifier? _notifier;
  Map<String, List<Choice>> _choices = const {};

  DTTableBinder? get _binder => _notifier?.binder;

  @override
  void dispose() {
    _notifier?.dispose();
    super.dispose();
  }

  /// 一覧（と選択肢）を読み込む。読み込んだ行数を返す
  Future<int> _load() async {
    final dtts = await widget.api.postForTables(widget.selectUrl, null, widget.property);
    final binder = DTTableBinder(dtts.get(widget.tableName));
    setState(() {
      _notifier?.dispose();
      _notifier = BinderNotifier(binder);
      _choices = widget.makeChoices?.call(dtts) ?? const {};
    });
    return binder.rows.length;
  }

  Future<void> _onLoad() => run(() async => showInfo('${await _load()} 行を読み込みました。'));

  void _onAddRow() {
    final row = _binder!.addRow();
    widget.initRow?.call(row);
  }

  void _onReject() {
    _binder!.rejectChanges();
    showInfo('変更を取り消しました。');
  }

  Future<void> _onUpdate() async {
    await commitEditing(context);

    final binder = _binder!;
    if (binder.hasErrors) {
      showError('入力に誤りがあります（赤い枠の欄。マウスを当てると理由が出る）。');
      return;
    }
    if (binder.countRows(_changed) == 0) {
      showInfo('変更がありません。');
      return;
    }

    await run(() async {
      // 業務エラーは DtoApiException になり、run が出す。編集はそのまま残る（直して送り直せる）。
      // 送るのは編集する表だけ（選択肢の表は送らない）
      final root = await widget.api.post(widget.updateUrl, {widget.property: DTTables.tableToJson(binder.table)});
      final result = '追加 ${root['insertCount']} 行・変更 ${root['updateCount']} 行・削除 ${root['deleteCount']} 行を更新しました。';

      // **acceptChanges ではなく、読み込み直す。** 追加した行の主キーは DB が採番しており、手元には無い。
      await _load();
      showInfo(result);
    });
  }

  @override
  Widget build(BuildContext context) {
    final notifier = _notifier;
    return ListView(
      padding: const EdgeInsets.all(16),
      children: [
        Text(widget.title, style: Theme.of(context).textTheme.headlineMedium),
        if (widget.description != null) Padding(padding: const EdgeInsets.only(top: 4), child: Text(widget.description!)),
        const SizedBox(height: 8),
        Wrap(spacing: 4, children: [
          FilledButton(onPressed: busy ? null : _onLoad, child: const Text('読み込む')),
          OutlinedButton(onPressed: notifier == null || busy ? null : _onAddRow, child: const Text('行を追加')),
          OutlinedButton(onPressed: notifier == null || busy ? null : _onReject, child: const Text('変更を取り消す')),
          FilledButton.tonal(onPressed: notifier == null || busy ? null : _onUpdate, child: const Text('更新する')),
        ]),
        if (notifier == null) ...[
          if (message != null) MessageBox(text: message!.text, isError: message!.isError),
        ] else
          // 値が変わったら、表を描き直す
          ListenableBuilder(
            listenable: notifier,
            builder: (context, _) => Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const SizedBox(height: 8),
                Semantics(
                  identifier: 'counts',
                  container: true,
                  child: Text('追加 ${notifier.binder.countRows({DTRowState.added})} 行・'
                      '変更 ${notifier.binder.countRows({DTRowState.modified})} 行・'
                      '削除 ${notifier.binder.countRows({DTRowState.deleted})} 行（削除した行は表に出さないが、更新で送る）'),
                ),
                if (message != null) MessageBox(text: message!.text, isError: message!.isError),
                SingleChildScrollView(scrollDirection: Axis.horizontal, child: _table(notifier.binder)),
              ],
            ),
          ),
      ],
    );
  }

  Widget _table(DTTableBinder binder) {
    return DataTable(
      columnSpacing: 8,
      dataRowMinHeight: 48,
      dataRowMaxHeight: 56,
      columns: [
        const DataColumn(label: Text('')),
        for (final col in binder.columns) DataColumn(label: Text(col.colName)),
      ],
      rows: [
        for (final (i, row) in binder.rows.indexed)
          DataRow(
            key: ValueKey(_rowKey(row)),
            color: row.rowState == DTRowState.added ? WidgetStatePropertyAll(Colors.green.shade50) : null,
            cells: [
              DataCell(Semantics(
                identifier: 'delete-$i',
                child: OutlinedButton(
                  style: OutlinedButton.styleFrom(foregroundColor: Colors.red),
                  onPressed: () => binder.deleteRow(row),
                  child: const Text('削除'),
                ),
              )),
              for (final col in binder.columns) DataCell(_cell(row, i, col)),
            ],
          ),
      ],
    );
  }

  /// セル（主キーは表示だけ、外部キーはドロップダウン、Boolean はチェックボックス、ほかは入力欄）
  Widget _cell(DTRowBinder row, int i, DTColumn col) {
    final name = col.colName;
    final modified = row.isModified(name);
    final choices = _choices[name];

    if (name == widget.keyColumn) {
      // IDENTITY 列。追加した行は空のまま送り、DB が採番する
      return Semantics(identifier: 'key-$i', container: true, child: Text(row.get(name)));
    }

    if (choices != null) {
      // 外部キー：選択肢から選ぶ。値は ID（文字列）で行に入れる
      final value = row.get(name);
      return Container(
        color: modified ? Colors.yellow.shade100 : null,
        child: Semantics(
          identifier: 'select-$i-$name',
          child: DropdownButton<String>(
            value: value,
            items: [
              const DropdownMenuItem(value: '', child: Text('（なし）')),
              for (final c in choices) DropdownMenuItem(value: c.value, child: Text(c.label)),
              // 選択肢に無い値（マスタから消えたなど）も、そのまま出す
              if (value.isNotEmpty && !choices.any((c) => c.value == value))
                DropdownMenuItem(value: value, child: Text(value)),
            ],
            onChanged: (v) => row.set(name, v ?? ''),
          ),
        ),
      );
    }

    if (col.colType == DTType.boolean) {
      return Container(
        color: modified ? Colors.yellow.shade100 : null,
        child: Semantics(
          identifier: 'check-$i-$name',
          child: Checkbox(
            value: row.get(name).toLowerCase() == 'true',
            onChanged: (v) => row.set(name, v == true ? 'True' : 'False'),
          ),
        ),
      );
    }

    return SizedBox(
      width: 160,
      child: CellField(
        key: ValueKey(name),
        id: 'cell-$i-$name',
        value: row.get(name),
        error: row.getError(name),
        modified: modified,
        onCommit: (text) => row.set(name, text),
      ),
    );
  }
}
