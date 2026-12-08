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
// DTTableBinder・DTRowBinder（表へのバインドの補助）のテスト（#573）
//   C# 版・TypeScript 版（DTTableBinderTests・binder.test.ts）と同じ観点。
// ---------------------------------------------------------------

import 'package:opentouryo_frontend_dto/opentouryo_frontend_dto.dart';
import 'package:test/test.dart';

import 'helpers.dart';

const changed = {DTRowState.added, DTRowState.modified, DTRowState.deleted};

void main() {
  group('表示', () {
    // 根拠：設計（formatCell。C# 版の DateTimeFormat の既定と同じ）
    test('セルは文字列で読める。null は空、日時は yyyy-MM-ddTHH:mm:ss', () {
      final binder = DTTableBinder(createServerTable());

      expect(binder.rows.length, 3);
      expect(binder.columns.map((c) => c.colName), ['ID', 'Name', 'Price', 'Released']);
      expect(binder.rows[0].get('ID'), '1');
      expect(binder.rows[0].get('Price'), '10.5');
      expect(binder.rows[0].get('Released'), '1996-07-04T00:00:00');
      expect(binder.rows[1].get('Name'), '');
      expect(binder.rows[1].get('Price'), '');
    });

    // 根拠：#573（Deleted と Original は保持し、UI には表示しない）
    test('削除した行は画面に出さないが、表には残り、送り返される', () {
      final binder = DTTableBinder(createServerTable());

      binder.deleteRow(binder.rows[2]);

      expect(binder.rows.map((r) => r.get('ID')), ['1', '2']);
      expect(binder.countRows({DTRowState.deleted}), 1);
      expect(findSent(sendBack(binder.table), '3')['state'], DTRowState.deleted.value);
    });
  });

  group('編集', () {
    // 根拠：設計（DTTables.JsonRow.ocels。#567）、#573（Original は保持し、UI には表示しない）
    test('値を変えると Modified になり、変更前の値が送り返される（楽観排他の WHERE に使える）', () {
      final binder = DTTableBinder(createServerTable());
      final row = binder.rows[0];

      row.set('Price', '12.25');
      row.set('Name', 'A2');

      expect(row.rowState, DTRowState.modified);
      expect(row.get('Price'), '12.25');
      expect(row.isModified('Price'), isTrue);
      expect(row.isModified('ID'), isFalse);

      final sent = findSent(sendBack(binder.table), '1');
      expect(sent['state'], DTRowState.modified.value);
      expect(sent['cels'], ['1', 'A2', '12.25', '1996-07-04T00:00:00.0000000']);
      expect(sent['ocels'], ['1', 'A', '10.5', '1996-07-04T00:00:00.0000000']);
    });

    // 根拠：設計（DTRow.set。C# の DTRow は値が変わらなければ行の状態を変えない）
    test('同じ値を入れ直しても Modified にならない（触っただけの行を送らない）', () {
      final binder = DTTableBinder(createServerTable());

      binder.rows[0].set('Price', '10.50'); // 表記は違うが同じ値
      binder.rows[0].set('Released', '1996-07-04');
      binder.rows[1].set('Name', ''); // null の列に空
      binder.rows[1].set('Price', ' ');

      expect(binder.countRows({DTRowState.modified}), 0);
      expect(sendBack(binder.table).every((r) => r['ocels'] == null), isTrue);
    });

    // 根拠：設計（DTTableBinder の emptyStringAsNull）
    test('空の入力は null になる（文字列の列も、既定では）', () {
      final binder = DTTableBinder(createServerTable());

      binder.rows[0].set('Name', '');
      binder.rows[0].set('Price', '');

      expect(findSent(sendBack(binder.table), '1')['cels'], ['1', null, null, '1996-07-04T00:00:00.0000000']);
    });

    test('emptyStringAsNull が偽なら、文字列の列の空は空文字列のまま', () {
      final binder = DTTableBinder(createServerTable(), emptyStringAsNull: false);

      binder.rows[0].set('Name', '');
      binder.rows[0].set('Price', '');

      expect(findSent(sendBack(binder.table), '1')['cels'], ['1', '', null, '1996-07-04T00:00:00.0000000']);
    });

    // 根拠：設計（DTRowBinder.set）
    for (final (colName, text) in [
      ('Price', 'abc'),
      ('Price', '1e400'),
      ('ID', '2147483648'),
      ('Released', '1996/13/01'),
      ('Released', '1996-02-30'),
    ]) {
      test('列の型の値にできない入力（$colName に $text）は、行に入れずに誤りとして持つ。直せば消える', () {
        final binder = DTTableBinder(createServerTable());
        final row = binder.rows[0];
        final before = row.get(colName);

        row.set(colName, text);

        expect(row.get(colName), text); // 入力はそのまま見せる
        expect(row.getError(colName), isNotNull);
        expect(row.hasErrors, isTrue);
        expect(binder.hasErrors, isTrue);
        expect(row.rowState, DTRowState.unchanged); // 行には入っていない

        row.set(colName, before);

        expect(row.getError(colName), isNull);
        expect(binder.hasErrors, isFalse);
        expect(row.rowState, DTRowState.unchanged);
      });
    }

    for (final text in ['1997-01-02T03:04:05', '1997-01-02T03:04', '1997-01-02', '1997-01-02T03:04:05.0000000']) {
      test('日時は、datetime-local の形・日付だけ・ISO 8601 を受ける（$text）', () {
        final binder = DTTableBinder(createServerTable());

        binder.rows[0].set('Released', text);

        expect(binder.rows[0].hasErrors, isFalse);
        expect(binder.rows[0].row.get('Released')!.substring(0, 10), '1997-01-02');
      });
    }
  });

  group('追加・削除', () {
    test('追加した行は Added で送り返される', () {
      final binder = DTTableBinder(createServerTable());
      final row = binder.addRow();

      row.set('Name', 'D');
      row.set('Price', '40');

      expect(binder.rows.length, 4);
      expect(row.rowState, DTRowState.added);

      final sent = sendBack(binder.table).where((r) => r['state'] == DTRowState.added.value).toList();
      expect(sent, [
        {'cels': [null, 'D', '40', null], 'ocels': null, 'state': DTRowState.added.value}
      ]);
    });

    // 根拠：設計（DTTableBinder.deleteRow）
    test('追加して削除した行は、送り返さない（無い行の DELETE を流さない）', () {
      final binder = DTTableBinder(createServerTable());
      final row = binder.addRow();
      row.set('Name', 'D');

      binder.deleteRow(row);

      expect(binder.rows.length, 3);
      expect(binder.table.rows.length, 3);
      expect(sendBack(binder.table).every((r) => r['state'] == DTRowState.unchanged.value), isTrue);
    });

    // 根拠：設計（DTTableBinder.deleteRow。画面では、削除は変更を捨てる）
    test('変更してから削除した行は、変更前の値で Deleted になる', () {
      final binder = DTTableBinder(createServerTable());

      binder.rows[0].set('Price', '99');
      binder.deleteRow(binder.rows[0]);

      final sent = findSent(sendBack(binder.table), '1');
      expect(sent['state'], DTRowState.deleted.value);
      expect((sent['cels'] as List<Object?>)[2], '10.5');
    });

    test('rejectChanges で、追加は消え、削除は戻り、値も戻る', () {
      final binder = DTTableBinder(createServerTable());

      binder.rows[0].set('Price', '99');
      binder.rows[1].set('Price', 'abc'); // 誤り
      binder.deleteRow(binder.rows[2]);
      binder.addRow();

      binder.rejectChanges();

      expect(binder.rows.map((r) => r.get('ID')), ['1', '2', '3']);
      expect(binder.rows[0].get('Price'), '10.5');
      expect(binder.hasErrors, isFalse);
      expect(binder.countRows(changed), 0);
    });

    test('acceptChanges で、削除した行が表から消え、残りは Unchanged になる', () {
      final binder = DTTableBinder(createServerTable());

      binder.rows[0].set('Price', '99');
      binder.deleteRow(binder.rows[2]);
      binder.acceptChanges();

      expect(binder.table.rows.length, 2);
      expect(binder.countRows({DTRowState.unchanged}), 2);
      expect(binder.rows[0].isModified('Price'), isFalse);
    });

    test('引数の検査', () {
      final binder = DTTableBinder(createServerTable());
      final other = DTTableBinder(createServerTable());

      expect(() => binder.deleteRow(other.rows[0]), throwsArgumentError);
      expect(() => binder.rows[0].get('NoSuchColumn'), throwsArgumentError);
      expect(() => binder.rows[0].set('NoSuchColumn', 'x'), throwsArgumentError);
    });
  });

  group('変わったことを知らせる（Flutter の描き直し）', () {
    // 根拠：設計（DTTableBinder の addListener・version）
    test('値の変更・追加・削除・取り消しのたびに知らせ、version が増える。登録を外せば知らせない', () {
      final binder = DTTableBinder(createServerTable());
      var count = 0;
      void listener() => count++;
      binder.addListener(listener);
      final v0 = binder.version;

      binder.rows[0].set('Price', '1');
      binder.rows[1].set('Price', 'abc'); // 誤りも、画面に出すので知らせる
      final row = binder.addRow();
      binder.deleteRow(row);
      binder.rejectChanges();

      expect(count, 5);
      expect(binder.version, v0 + 5);

      binder.removeListener(listener);
      binder.rows[0].set('Price', '2');
      expect(count, 5);
    });
  });
}
