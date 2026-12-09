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
// DTTables・DTTable・DTRow と、セルの値の変換のテスト（#573）
//   C# 版・TypeScript 版（DTTablesTests・tables.test.ts）と同じ観点。
// ---------------------------------------------------------------

import 'package:opentouryo_frontend_dto/opentouryo_frontend_dto.dart';
import 'package:test/test.dart';

/// 4 つの行の状態を持つ表（ID=1 Unchanged / ID=2 Modified（Price 10→20）/ ID=3 Deleted / ID=4 Added）
DTTable createTable(bool keepOriginal) {
  final t = DTTable('Products')..keepOriginal = keepOriginal;
  t.addColumn('ID', DTType.int32);
  t.addColumn('Name', DTType.string);
  t.addColumn('Price', DTType.decimal);

  for (final (id, name) in [('1', 'A'), ('2', 'B'), ('3', 'C')]) {
    final row = t.addNew();
    row.set('ID', id);
    row.set('Name', name);
    row.set('Price', '10');
  }
  t.acceptChanges();

  t.rows[1].set('Price', '20');
  t.delete(2);
  t.addNew().set('ID', '4');
  return t;
}

DTTable roundTrip(DTTable t) => DTTables.fromJson(DTTables.tableToJson(t)).get(0);

void main() {
  group('JSON の往復', () {
    test('行の状態が往復で保たれる', () {
      final t = roundTrip(createTable(true));

      expect(t.rows.map((r) => r.rowState),
          [DTRowState.unchanged, DTRowState.modified, DTRowState.deleted, DTRowState.added]);
      expect(t.keepOriginal, isTrue);
    });

    // 根拠：#567
    test('keepOriginal なら、Modified の行の変更前の値も往復する', () {
      final t = roundTrip(createTable(true));

      expect(t.rows[1].get('Price'), '20');
      expect(t.rows[1].getOriginal('Price'), '10');
      expect(t.rows[0].hasOriginal, isFalse);
    });

    test('keepOriginal でなければ、変更前の値は持たない（ocels は null）', () {
      final t = roundTrip(createTable(false));

      expect(t.rows[1].rowState, DTRowState.modified);
      expect(t.rows[1].hasOriginal, isFalse);
      expect(t.rows[1].getOriginal('Price'), '20');
    });

    test('korg・ocels の無い古い形式も読める', () {
      final t = DTTables.fromJson(
              '{"tbls":[{"tbl":"T","cols":[{"name":"A","type":"String"}],"rows":[{"cels":["x"],"state":16}]}]}')
          .get('T');

      expect(t.keepOriginal, isFalse);
      expect(t.rows[0].get('A'), 'x');
    });

    test('読めない形は例外にする（列の型・行の状態）', () {
      expect(() => DTTables.fromJson('{"tbls":[{"tbl":"T","cols":[{"name":"A","type":"Object"}],"rows":[]}]}'),
          throwsFormatException);
      expect(
          () => DTTables.fromJson(
              '{"tbls":[{"tbl":"T","cols":[{"name":"A","type":"String"}],"rows":[{"cels":["x"],"state":3}]}]}'),
          throwsFormatException);
    });
  });

  group('変更の確定・取り消し', () {
    test('getChanges は Added・Modified・Deleted の行', () {
      expect(createTable(true).getChanges().length, 3);
    });

    test('acceptChanges は Deleted を取り除き、残りを Unchanged にして、変更前の値を捨てる', () {
      final t = createTable(true)..acceptChanges();

      expect(t.rows.length, 3);
      expect(t.rows.every((r) => r.rowState == DTRowState.unchanged && !r.hasOriginal), isTrue);
    });

    test('acceptChanges の後の変更では、確定した値が変更前の値になる', () {
      final t = createTable(true)..acceptChanges();

      t.rows[1].set('Price', '30');

      expect(t.rows[1].getOriginal('Price'), '20');
    });

    test('rejectChanges は Added を取り除き、Modified と Deleted を元に戻す', () {
      final t = createTable(true)..rejectChanges();

      expect(t.rows.length, 3);
      expect(t.rows[1].get('Price'), '10');
      expect(t.rows.every((r) => r.rowState == DTRowState.unchanged), isTrue);
    });
  });

  group('行と列', () {
    test('同じ値を設定しても Modified にならない', () {
      final t = createTable(true);
      t.rows[0].set('Price', '10.0');

      expect(t.rows[0].rowState, DTRowState.unchanged);
    });

    test('Added・Deleted の行は、値を変えても状態が変わらず、変更前の値も持たない', () {
      final t = createTable(true);
      t.rows[2].set('Name', 'C2');
      t.rows[3].set('Name', 'D');

      expect(t.rows[2].rowState, DTRowState.deleted);
      expect(t.rows[2].hasOriginal, isFalse);
      expect(t.rows[3].rowState, DTRowState.added);
    });

    test('列の型の値にできない値は DTValueError（行は変わらない）', () {
      final t = createTable(true);

      expect(() => t.rows[0].set('ID', 'x'), throwsA(isA<DTValueError>()));
      expect(t.rows[0].rowState, DTRowState.unchanged);
    });

    test('列名が無い・重なる・行の後に足す、は例外', () {
      final t = createTable(true);

      expect(() => t.rows[0].get('None'), throwsArgumentError);
      expect(() => t.addColumn('ID', DTType.int32), throwsStateError);
      expect(() => t.addColumn('New', DTType.int32), throwsStateError);
      expect(() => DTTable('NoCol').addNew(), throwsStateError);
    });

    for (final name in ['Products', 'Order_Details', 'a-1']) {
      test('表名に使える（$name）', () => expect(DTTable(name).tableName, name));
    }
    for (final name in ['', 'Order Details', '表']) {
      test('表名に使えない（$name）', () => expect(() => DTTable(name), throwsArgumentError));
    }

    test('表名で引ける。同じ名前は足せない', () {
      final dtts = DTTables()
        ..add(DTTable('A'))
        ..add(DTTable('B'));

      expect(dtts.get('B').tableName, 'B');
      expect(dtts.get(0).tableName, 'A');
      expect(dtts.has('C'), isFalse);
      expect(() => dtts.get('C'), throwsArgumentError);
      expect(() => dtts.add(DTTable('A')), throwsStateError);
    });
  });

  group('入力を JSON の形に揃える（C# の DTColumn.PrimitivetypeFromString が読める形）', () {
    for (final (colType, text, expected) in [
      (DTType.boolean, 'true', 'True'),
      (DTType.boolean, ' FALSE ', 'False'),
      (DTType.int32, '+007', '7'),
      (DTType.int16, '-32768', '-32768'),
      (DTType.int64, '9223372036854775807', '9223372036854775807'),
      (DTType.decimal, '010.50', '10.50'),
      (DTType.decimal, '-0.0', '0.0'),
      (DTType.decimal, '.5', '0.5'),
      (DTType.double_, '0.50', '0.5'),
      (DTType.double_, '100', '100'),
      (DTType.double_, '1e21', '1E+21'),
      (DTType.double_, '12.', '12'),
      (DTType.double_, '.5', '0.5'),
      (DTType.single, '-0.25', '-0.25'),
      (DTType.dateTime, '2026-12-24', '2026-12-24T00:00:00.0000000'),
      (DTType.dateTime, '2026-12-24T09:05', '2026-12-24T09:05:00.0000000'),
      (DTType.dateTime, '2026-12-24T09:05:07.123', '2026-12-24T09:05:07.1230000'),
      (DTType.dateTime, '2026-12-24T09:05:07Z', '2026-12-24T09:05:07.0000000Z'),
      (DTType.char, 'x', 'x'),
      (DTType.byteArray, 'AQID', 'AQID'),
      (DTType.string, ' a ', ' a '),
    ]) {
      test('${colType.wire}：$text → $expected', () => expect(normalizeCell(colType, text), expected));
    }

    for (final (colType, text) in [(DTType.int32, '  '), (DTType.decimal, '')]) {
      test('${colType.wire}：空白だけなら null', () => expect(normalizeCell(colType, text), isNull));
    }

    for (final (colType, text) in [
      (DTType.boolean, 'yes'),
      (DTType.int32, '1.5'),
      (DTType.int32, '2147483648'),
      (DTType.int16, '32768'),
      (DTType.int64, '9223372036854775808'),
      (DTType.decimal, '1,000'),
      (DTType.decimal, '1e5'),
      (DTType.decimal, '79228162514264337593543950336'),
      (DTType.double_, 'abc'),
      (DTType.double_, '1e400'),
      (DTType.single, '1e39'),
      (DTType.dateTime, '2026-02-29'),
      (DTType.dateTime, '2026-12-24T24:00'),
      (DTType.dateTime, '2026-12-24T09:05:07+09:00'),
      (DTType.char, 'ab'),
      (DTType.byteArray, 'AQI'),
    ]) {
      test('${colType.wire}：$text は DTValueError',
          () => expect(() => normalizeCell(colType, text), throwsA(isA<DTValueError>())));
    }

    for (final (colType, a, b, expected) in [
      (DTType.decimal, '20', '20.00', true),
      (DTType.decimal, '-0', '0.0', true),
      (DTType.decimal, '20', '20.01', false),
      (DTType.double_, '0.5', '5E-1', true),
      (DTType.int64, '007', '7', true),
      (DTType.dateTime, '2026-12-24T00:00:00.0000000', '2026-12-24T00:00:00.0000000Z', true),
      (DTType.string, 'a', 'A', false),
    ]) {
      test('${colType.wire}：$a と $b は同じ値か → $expected', () => expect(cellEquals(colType, a, b), expected));
    }

    // 根拠：#766（CodeQL の js/polynomial-redos。Dart の RegExp も同じ形で遅い）。直す前は、5 万文字で数秒かかった（入力長の 2 乗）
    final long = '0' * 50000;
    test('長い読めない値（0 の並び ＋ 1 文字）も、すぐに DTValueError にする', () {
      final sw = Stopwatch()..start();
      expect(() => normalizeCell(DTType.double_, '${long}x'), throwsA(isA<DTValueError>()));
      expect(sw.elapsedMilliseconds, lessThan(1000));
    });
    test('小数部に長い 0 の並びがある Decimal も、すぐに比べられる', () {
      final value = '1.${long}5';
      final sw = Stopwatch()..start();
      expect(cellEquals(DTType.decimal, value, '${value}0'), isTrue);
      expect(sw.elapsedMilliseconds, lessThan(1000));
    });
  });
}
