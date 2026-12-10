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
// 画面（#573）。App_Blazor の Pages・App_React の src/pages と同じ
//   Suppliers : 表編集（BatchUpdateController。#570）
//   Shippers  : 一覧と 1 件の追加・更新・削除（ShippersController）
//   Products  : 表編集（選択肢付き。ProductsController）
// ---------------------------------------------------------------

import 'package:flutter/material.dart';
import 'package:opentouryo_frontend_dto/opentouryo_frontend_dto.dart';

import 'constants.dart';
import 'dto_api.dart';
import 'table_editor.dart';
import 'widgets.dart';

/// Home
class HomePage extends StatelessWidget {
  const HomePage({super.key});

  @override
  Widget build(BuildContext context) {
    return ListView(padding: const EdgeInsets.all(16), children: [
      Text('App_Flutter', style: Theme.of(context).textTheme.headlineMedium),
      const SizedBox(height: 8),
      const Text('汎用 DTO（DTTables）を表にバインドする Flutter Web のサンプル（#573）。'
          'リソース サーバ（CS/Samples4NetCore/Backend/ASPNETWebService）を起動してから使う（README.md）。'),
      const SizedBox(height: 8),
      const Text('・Suppliers の表編集：一覧を DTTables で受け、行の追加・変更・削除をまとめて送り返す'),
      const Text('・Shippers の CRUD：1 件を DTTables（1 行の表）で受け、追加・更新・削除の状態を付けて送り返す'),
      const Text('・Products の表編集（選択肢付き）：SupplierID・CategoryID をドロップダウンで選ぶ。'
          '選択肢（Suppliers・Categories）は読むだけで、送り返さない'),
    ]);
  }
}

/// Suppliers の表編集
///   一覧 : POST api/batchupdate/SelectAll   → { "suppliers": "〈DTTables の JSON〉" }
///   更新 : POST api/batchupdate/BatchUpdate ← { "suppliers": "〈DTTables の JSON〉" }
class SuppliersPage extends StatelessWidget {
  const SuppliersPage({super.key, required this.api});

  final DtoApi api;

  @override
  Widget build(BuildContext context) => TableEditor(
        api: api,
        title: 'Suppliers の表編集',
        selectUrl: suppliersSelectAllUrl,
        updateUrl: suppliersBatchUpdateUrl,
        property: 'suppliers',
        tableName: 'Suppliers',
        keyColumn: 'SupplierID',
      );
}

/// Products の表編集（選択肢付き）
///   Products は、ほかのマスタを指す列（SupplierID → Suppliers、CategoryID → Categories）を持つ。
///   一覧 : POST api/products/SelectAll   → { "products": "〈DTTables の JSON〉" }（Products・Suppliers・Categories）
///   更新 : POST api/products/BatchUpdate ← { "products": "〈DTTables の JSON〉" }（Products の表だけ）
///   **選択肢（Suppliers・Categories）は読むだけで、送り返さない。** マスタは更新しない。
class ProductsPage extends StatelessWidget {
  const ProductsPage({super.key, required this.api});

  final DtoApi api;

  /// 選択肢の表を、（ID・「名前（ID）」）の並びにする
  static List<Choice> _toChoices(DTTables dtts, String tableName, String idColumn, String nameColumn) => [
        for (final r in dtts.get(tableName).rows)
          (value: r.get(idColumn) ?? '', label: '${r.get(nameColumn) ?? ''}（${r.get(idColumn) ?? ''}）'),
      ];

  @override
  Widget build(BuildContext context) => TableEditor(
        api: api,
        title: 'Products の表編集（選択肢付き）',
        description: 'SupplierID・CategoryID はドロップダウンで選ぶ（選択肢は Suppliers・Categories を読むだけで、更新しない）。',
        selectUrl: productsSelectAllUrl,
        updateUrl: productsBatchUpdateUrl,
        property: 'products',
        tableName: 'Products',
        keyColumn: 'ProductID',
        makeChoices: (dtts) => {
          'SupplierID': _toChoices(dtts, 'Suppliers', 'SupplierID', 'CompanyName'),
          'CategoryID': _toChoices(dtts, 'Categories', 'CategoryID', 'CategoryName'),
        },
        // Discontinued（NOT NULL）は、チェックボックスの見た目に合わせて False にしておく
        initRow: (row) => row.set('Discontinued', 'False'),
      );
}

/// Shippers の一覧（行を選ぶと、1 件の画面へ移る）
///   一覧 : POST api/shippers/SelectAll → { "shippers": "〈DTTables の JSON〉" }
class ShippersPage extends StatefulWidget {
  const ShippersPage({super.key, required this.api});

  final DtoApi api;

  @override
  State<ShippersPage> createState() => _ShippersPageState();
}

class _ShippersPageState extends State<ShippersPage> with BusyState {
  DTTableBinder? _binder;

  @override
  void initState() {
    super.initState();
    _load();
  }

  Future<void> _load() => run(() async {
        final dtts = await widget.api.postForTables('${shippersUrl}SelectAll', null, 'shippers');
        setState(() {
          _binder = DTTableBinder(dtts.get(0));
          message = null;
        });
      });

  @override
  Widget build(BuildContext context) {
    final binder = _binder;
    return ListView(padding: const EdgeInsets.all(16), children: [
      Text('Shippers の一覧', style: Theme.of(context).textTheme.headlineMedium),
      const SizedBox(height: 8),
      Wrap(spacing: 4, children: [
        FilledButton(onPressed: busy ? null : _load, child: const Text('読み込み直す')),
        OutlinedButton(
          onPressed: () async {
            await Navigator.pushNamed(context, '/shippers/new');
            _load(); // 戻ったら読み込み直す
          },
          child: const Text('新規'),
        ),
      ]),
      if (message != null) MessageBox(text: message!.text, isError: message!.isError),
      if (binder != null)
        DataTable(
          columns: [for (final col in binder.columns) DataColumn(label: Text(col.colName))],
          rows: [
            for (final (i, row) in binder.rows.indexed)
              DataRow(cells: [
                for (final col in binder.columns)
                  DataCell(
                    col.colName == 'ShipperID'
                        ? Semantics(
                            identifier: 'shipper-$i',
                            child: TextButton(
                              onPressed: () async {
                                await Navigator.pushNamed(context, '/shippers/${row.get('ShipperID')}');
                                _load();
                              },
                              child: Text(row.get(col.colName)),
                            ),
                          )
                        : Semantics(identifier: 'shipper-$i-${col.colName}', container: true, child: Text(row.get(col.colName))),
                  ),
              ]),
          ],
        ),
    ]);
  }
}

/// Shippers の 1 件の追加・更新・削除
///   取得 : POST api/shippers/Select ← { "shipperID": n }（新規は null＝行の無い表。列の定義だけ）
///   追加 : POST api/shippers/Insert ← { "shippers": "〈Added の 1 行〉" }
///   更新 : POST api/shippers/Update ← { "shippers": "〈Modified の 1 行。変更前の値（ocels）付き〉" }
///   削除 : POST api/shippers/Delete ← { "shippers": "〈Deleted の 1 行〉" }
///   **変更前の値は画面に出さないが、送り返して、リソース サーバの楽観排他（WHERE）に使う。**
class ShipperEditPage extends StatefulWidget {
  const ShipperEditPage({super.key, required this.api, required this.id});

  final DtoApi api;

  /// ShipperID（新規なら null）
  final int? id;

  @override
  State<ShipperEditPage> createState() => _ShipperEditPageState();
}

/// 入力する列（ShipperID は IDENTITY なので入力しない）
const List<String> _editColumns = ['CompanyName', 'Phone'];

class _ShipperEditPageState extends State<ShipperEditPage> with BusyState {
  BinderNotifier? _notifier;
  DTRowBinder? _row;

  bool get _isNew => widget.id == null;

  @override
  void initState() {
    super.initState();
    run(() async {
      // 新規でも取得する：列の名前と型を、リソース サーバ（DB）から受けるため
      final dtts = await widget.api.postForTables('${shippersUrl}Select', {'shipperID': widget.id}, 'shippers');
      final binder = DTTableBinder(dtts.get(0));
      setState(() {
        _notifier = BinderNotifier(binder);
        _row = _isNew ? binder.addRow() : binder.rows[0];
      });
    });
  }

  @override
  void dispose() {
    _notifier?.dispose();
    super.dispose();
  }

  /// 保存する（新規は追加、既存は更新）
  Future<void> _onSave() async {
    await commitEditing(context);
    final binder = _notifier!.binder;
    if (binder.hasErrors) {
      showError('入力に誤りがあります。');
      return;
    }
    if (_row!.rowState == DTRowState.unchanged) {
      showInfo('変更がありません。');
      return;
    }

    final ok = await run(() async {
      await widget.api.post('$shippersUrl${_isNew ? 'Insert' : 'Update'}', {'shippers': DTTables.tableToJson(binder.table)});
    });
    if (ok && mounted) Navigator.pop(context);
  }

  /// 削除する
  ///
  /// **編集していても、取得時の値で削除する。**
  ///   DTTableBinder.deleteRow は、変更を取り消してから Deleted にする（画面では、削除は変更を捨てる）。
  Future<void> _onDelete() async {
    final binder = _notifier!.binder;
    binder.deleteRow(_row!);

    final ok = await run(() async {
      await widget.api.post('${shippersUrl}Delete', {'shippers': DTTables.tableToJson(binder.table)});
    });

    if (ok) {
      if (mounted) Navigator.pop(context);
    } else {
      // 失敗したら、削除を取り消して画面に戻す（編集は、削除のときに取り消されている）
      binder.rejectChanges();
      setState(() => _row = binder.rows[0]);
    }
  }

  @override
  Widget build(BuildContext context) {
    final notifier = _notifier;
    return ListView(padding: const EdgeInsets.all(16), children: [
      Text(_isNew ? 'Shipper の新規' : 'Shipper の編集', style: Theme.of(context).textTheme.headlineMedium),
      if (message != null) MessageBox(text: message!.text, isError: message!.isError),
      if (notifier != null && _row != null)
        ListenableBuilder(
          listenable: notifier,
          builder: (context, _) {
            final row = _row!;
            return ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 512),
              child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
                const SizedBox(height: 8),
                Semantics(
                  identifier: 'field-ShipperID',
                  container: true,
                  child: InputDecorator(
                    decoration: const InputDecoration(labelText: 'ShipperID', border: OutlineInputBorder(), isDense: true),
                    child: Text(_isNew ? '（DB が採番する）' : row.get('ShipperID')),
                  ),
                ),
                for (final name in _editColumns) ...[
                  const SizedBox(height: 8),
                  CellField(
                    key: ValueKey(name),
                    id: 'field-$name',
                    label: name,
                    value: row.get(name),
                    error: row.getError(name),
                    modified: row.isModified(name),
                    onCommit: (text) => row.set(name, text),
                  ),
                ],
                const SizedBox(height: 8),
                Wrap(spacing: 4, children: [
                  FilledButton(onPressed: busy ? null : _onSave, child: const Text('保存')),
                  if (!_isNew)
                    FilledButton(
                      style: FilledButton.styleFrom(backgroundColor: Colors.red),
                      onPressed: busy ? null : _onDelete,
                      child: const Text('削除'),
                    ),
                  OutlinedButton(onPressed: () => Navigator.pop(context), child: const Text('一覧へ戻る')),
                ]),
              ]),
            );
          },
        ),
    ]);
  }
}
