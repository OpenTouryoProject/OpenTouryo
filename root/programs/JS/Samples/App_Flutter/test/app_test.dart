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
// 画面の Widget テスト（#573）
//   **リソース サーバの代わりに、通信（http.Client）を差し替えて応答を返す**（MockClient）。
//   画面が送った JSON（行の状態・変更前の値）と、業務エラー（W0002・W0004）の出し方を確かめる。
//   実際のリソース サーバとのやり取り（CORS・証明書・実際の DB）は、Playwright で確かめる（README.md 4 節）。
// ---------------------------------------------------------------

import 'dart:convert';

import 'package:app_flutter/dto_api.dart';
import 'package:app_flutter/main.dart';
import 'package:app_flutter/widgets.dart';
import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:opentouryo_frontend_dto/opentouryo_frontend_dto.dart';

/// 表を作る（keepOriginal: true。リソース サーバが返す形）
DTTable table(String name, List<(String, DTType)> cols, List<List<String?>> rows) {
  final json = {
    'tbls': [
      {
        'tbl': name,
        'korg': true,
        'cols': [for (final c in cols) {'name': c.$1, 'type': c.$2.wire}],
        'rows': [for (final r in rows) {'cels': r, 'ocels': null, 'state': 16}],
      }
    ]
  };
  return DTTables.fromJson(jsonEncode(json)).get(0);
}

String tablesJson(List<DTTable> tables) {
  final dtts = DTTables();
  for (final t in tables) {
    dtts.add(t);
  }
  return dtts.toJson();
}

DTTable suppliers() => table('Suppliers', [
      ('SupplierID', DTType.int32),
      ('CompanyName', DTType.string),
      ('ContactName', DTType.string),
    ], [
      ['1', 'Exotic Liquids', 'Charlotte Cooper'],
      ['2', 'New Orleans Cajun Delights', 'Shelley Burke'],
    ]);

DTTable products() => table('Products', [
      ('ProductID', DTType.int32),
      ('ProductName', DTType.string),
      ('SupplierID', DTType.int32),
      ('UnitPrice', DTType.decimal),
      ('Discontinued', DTType.boolean),
    ], [
      ['1', 'Chai', '1', '18.0000', 'False'],
    ]);

/// 差し替えた通信。要求を控え、[handler] の応答を返す
class FakeServer {
  FakeServer(this.handler);

  final Map<String, Object?> Function(String path, Map<String, Object?>? body) handler;
  final List<(String, Map<String, Object?>?)> requests = [];

  DtoApi get api => DtoApi(client: MockClient((request) async {
        final path = request.url.path;
        final body = request.body.isEmpty ? null : jsonDecode(request.body) as Map<String, Object?>;
        requests.add((path, body));
        return http.Response(jsonEncode(handler(path, body)), 200,
            headers: {'content-type': 'application/json; charset=utf-8'});
      }));

  /// 最後の一括更新（BatchUpdate）で送った表（DTTables の JSON）を読む
  DTTables sentTables(String property) =>
      DTTables.fromJson(requests.lastWhere((r) => r.$1.endsWith('BatchUpdate')).$2![property] as String);
}

Future<void> start(WidgetTester tester, FakeServer server, String route) async {
  tester.view.physicalSize = const Size(1600, 1200);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
  await tester.pumpWidget(App(api: server.api, initialRoute: route));
  await tester.pumpAndSettle();
}

Finder cell(String id) => find.descendant(
    of: find.byWidgetPredicate((w) => w is CellField && w.id == id), matching: find.byType(TextField));

/// 入力して、Enter で行に入れる（欄を離れたときと同じ）
Future<void> input(WidgetTester tester, String id, String text) async {
  await tester.enterText(cell(id), text);
  await tester.testTextInput.receiveAction(TextInputAction.done);
  await tester.pumpAndSettle();
}

Finder alert(String kind) => find.byWidgetPredicate((w) => w is MessageBox && w.isError == (kind == 'danger'));

String alertText(WidgetTester tester, String kind) => tester.widget<MessageBox>(alert(kind)).text;

void main() {
  group('Suppliers（表編集）', () {
    testWidgets('読み込み・変更・削除・追加を、行の状態と変更前の値を付けて送る', (tester) async {
      final server = FakeServer((path, body) => path.endsWith('SelectAll')
          ? {'suppliers': tablesJson([suppliers()])}
          : {'insertCount': 1, 'updateCount': 1, 'deleteCount': 1});
      await start(tester, server, '/suppliers');

      await tester.tap(find.text('読み込む'));
      await tester.pumpAndSettle();
      expect(alertText(tester, 'info'), '2 行を読み込みました。');

      await input(tester, 'cell-0-ContactName', 'Charlotte X');
      await tester.tap(find.text('削除').at(1));
      await tester.pumpAndSettle();
      await tester.tap(find.text('行を追加'));
      await tester.pumpAndSettle();
      await input(tester, 'cell-1-CompanyName', 'Flutter573');

      expect(find.textContaining('追加 1 行・変更 1 行・削除 1 行'), findsOneWidget);

      await tester.tap(find.text('更新する'));
      await tester.pumpAndSettle();

      final sent = server.sentTables('suppliers').get('Suppliers');
      expect(sent.rows.map((r) => r.rowState), [DTRowState.modified, DTRowState.deleted, DTRowState.added]);
      expect(sent.rows[0].get('ContactName'), 'Charlotte X');
      expect(sent.rows[0].getOriginal('ContactName'), 'Charlotte Cooper'); // 楽観排他の WHERE に使う
      expect(sent.rows[2].get('SupplierID'), isNull); // DB が採番する
      expect(sent.rows[2].get('CompanyName'), 'Flutter573');

      // 更新の後は読み込み直し、結果を出す
      expect(server.requests.last.$1, endsWith('SelectAll'));
      expect(alertText(tester, 'info'), '追加 1 行・変更 1 行・削除 1 行を更新しました。');
    });

    testWidgets('業務エラー（W0002）は赤い枠で出し、編集は残す', (tester) async {
      final server = FakeServer((path, body) => path.endsWith('SelectAll')
          ? {'suppliers': tablesJson([suppliers()])}
          : {'errorMessageID': 'W0002', 'errorMessage': '他のユーザによって更新されています。', 'errorInfo': ''});
      await start(tester, server, '/suppliers');
      await tester.tap(find.text('読み込む'));
      await tester.pumpAndSettle();

      await input(tester, 'cell-0-ContactName', 'Charlotte X');
      await tester.tap(find.text('更新する'));
      await tester.pumpAndSettle();

      expect(alertText(tester, 'danger'), startsWith('W0002 : 他のユーザによって更新されています。'));
      expect(find.textContaining('変更 1 行'), findsOneWidget);
    });

    testWidgets('列の型の値にできない入力は送らない。変更が無ければ送らない', (tester) async {
      final server = FakeServer((path, body) => {'suppliers': tablesJson([suppliers()])});
      await start(tester, server, '/suppliers');
      await tester.tap(find.text('読み込む'));
      await tester.pumpAndSettle();

      await tester.tap(find.text('更新する'));
      await tester.pumpAndSettle();
      expect(alertText(tester, 'info'), '変更がありません。');
      expect(server.requests.length, 1); // 読み込みだけ
    });

    testWidgets('入力中の欄は、更新を押すと行に入る（Enter や欄の移動を待たない）', (tester) async {
      final server = FakeServer((path, body) => path.endsWith('SelectAll')
          ? {'suppliers': tablesJson([suppliers()])}
          : {'insertCount': 0, 'updateCount': 1, 'deleteCount': 0});
      await start(tester, server, '/suppliers');
      await tester.tap(find.text('読み込む'));
      await tester.pumpAndSettle();

      await tester.enterText(cell('cell-0-ContactName'), 'Typing');
      await tester.tap(find.text('更新する'));
      await tester.pumpAndSettle();

      expect(server.sentTables('suppliers').get(0).rows[0].get('ContactName'), 'Typing');
    });
  });

  group('Products（表編集・選択肢付き）', () {
    DTTable choices(String name, String id, String label, List<(String, String)> rows) =>
        table(name, [(id, DTType.int32), (label, DTType.string)], [for (final r in rows) [r.$1, r.$2]]);

    FakeServer server() => FakeServer((path, body) => path.endsWith('SelectAll')
        ? {
            'products': tablesJson([
              products(),
              choices('Suppliers', 'SupplierID', 'CompanyName', [('1', 'Exotic Liquids'), ('2', 'Cajun')]),
              choices('Categories', 'CategoryID', 'CategoryName', [('1', 'Beverages')]),
            ])
          }
        : {'insertCount': 1, 'updateCount': 0, 'deleteCount': 0});

    testWidgets('外部キーはドロップダウン（名前（ID））、Boolean はチェックボックス。送るのは Products の表だけ', (tester) async {
      final s = server();
      await start(tester, s, '/products');
      await tester.tap(find.text('読み込む'));
      await tester.pumpAndSettle();

      expect(find.text('Exotic Liquids（1）'), findsOneWidget);
      expect(find.byType(Checkbox), findsOneWidget);

      await tester.tap(find.text('行を追加'));
      await tester.pumpAndSettle();
      await input(tester, 'cell-1-ProductName', 'Flutter573P');

      // 追加した行の SupplierID を選ぶ
      await tester.tap(find.byWidgetPredicate((w) => w is Semantics && w.properties.identifier == 'select-1-SupplierID'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Cajun（2）').last);
      await tester.pumpAndSettle();

      await tester.tap(find.text('更新する'));
      await tester.pumpAndSettle();

      final sent = s.sentTables('products');
      expect(sent.count, 1); // 選択肢の表は送らない
      final added = sent.get('Products').rows.last;
      expect(added.rowState, DTRowState.added);
      expect(added.get('ProductName'), 'Flutter573P');
      expect(added.get('SupplierID'), '2');
      expect(added.get('Discontinued'), 'False'); // 追加した行の初期値
    });
  });

  group('Shippers（CRUD）', () {
    DTTable shippers(List<List<String?>> rows) =>
        table('Shippers', [('ShipperID', DTType.int32), ('CompanyName', DTType.string), ('Phone', DTType.string)], rows);

    testWidgets('新規：CompanyName が空なら W0004、入れれば Added の 1 行で追加して一覧に戻る', (tester) async {
      final server = FakeServer((path, body) {
        if (path.endsWith('SelectAll')) return {'shippers': tablesJson([shippers([['1', 'Speedy Express', '(503) 555-9831']])])};
        if (path.endsWith('Select')) return {'shippers': tablesJson([shippers([])])};
        final sent = DTTables.fromJson(body!['shippers'] as String).get(0).rows[0];
        return sent.get('CompanyName') == null
            ? {'errorMessageID': 'W0004', 'errorMessage': 'CompanyName を入力して下さい。', 'errorInfo': ''}
            : {'count': 1};
      });
      await start(tester, server, '/shippers');
      expect(find.text('Speedy Express'), findsOneWidget);

      await tester.tap(find.text('新規'));
      await tester.pumpAndSettle();
      expect(find.text('（DB が採番する）'), findsOneWidget);

      await input(tester, 'field-Phone', '(03) 0000-0573');
      await tester.tap(find.text('保存'));
      await tester.pumpAndSettle();
      expect(alertText(tester, 'danger'), startsWith('W0004'));

      await input(tester, 'field-CompanyName', 'Flutter573S');
      await tester.tap(find.text('保存'));
      await tester.pumpAndSettle();

      final insert = server.requests.lastWhere((r) => r.$1.endsWith('Insert'));
      final row = DTTables.fromJson(insert.$2!['shippers'] as String).get(0).rows[0];
      expect(row.rowState, DTRowState.added);
      expect(row.get('CompanyName'), 'Flutter573S');
      expect(find.text('Shippers の一覧'), findsOneWidget); // 一覧に戻った
    });

    testWidgets('編集してから削除すると、取得時の値で Deleted の 1 行を送る', (tester) async {
      final server = FakeServer((path, body) {
        if (path.endsWith('Select')) return {'shippers': tablesJson([shippers([['2', 'United Package', '(503) 555-3199']])])};
        if (path.endsWith('SelectAll')) return {'shippers': tablesJson([shippers([['2', 'United Package', '(503) 555-3199']])])};
        return {'count': 1};
      });
      await start(tester, server, '/shippers/2');
      expect(find.text('2'), findsOneWidget);

      await input(tester, 'field-CompanyName', 'Changed');
      await tester.tap(find.text('削除'));
      await tester.pumpAndSettle();

      final delete = server.requests.lastWhere((r) => r.$1.endsWith('Delete'));
      final row = DTTables.fromJson(delete.$2!['shippers'] as String).get(0).rows[0];
      expect(row.rowState, DTRowState.deleted);
      expect(row.get('CompanyName'), 'United Package');
      expect(row.hasOriginal, isFalse);
    });
  });
}
