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
// C# 版と JSON の形が一致すること（#573）。TypeScript 版の tests/interop.test.ts と同じ
//
// **見本（JS/Libraries/TS/tests/fixtures）は、C# のテスト（JS/Libraries/CS の InteropTests）が C# の出力で作ったもの。**
//   server.json : リソース サーバが返す形（C# の DTTables.DTTablesToJson）
//   edited.json : server.json を読み、決まった編集をして送り返す形（C# の DTTableBinder）
// ---------------------------------------------------------------

import 'package:opentouryo_frontend_dto/opentouryo_frontend_dto.dart';
import 'package:test/test.dart';

import 'helpers.dart';

DTRowBinder findRow(DTTableBinder binder, String id) => binder.rows.firstWhere((r) => r.get('ID') == id);

void main() {
  group('C# 版との JSON の形', () {
    // 根拠：設計（DTTables.cs の「JSON」の節）
    test('server.json を読んで書くと、一字一句同じ（受けた値を、揃えずにそのまま持つ）', () {
      final json = readFixture('server.json');

      expect(DTTables.fromJson(json).toJson(), json);
    });

    // 根拠：設計（DTTableBinder・DTRowBinder。C# 版と同じ振る舞い）
    test('C# のテスト（InteropTests.EditLikeTypeScript）と同じ編集をすると、edited.json と一字一句同じ', () {
      final binder = DTTableBinder(DTTables.fromJson(readFixture('server.json')).get(0));

      findRow(binder, '1').set('Price', '11');
      findRow(binder, '5').set('Name', 'E');
      binder.deleteRow(findRow(binder, '2'));

      final added = binder.addRow();
      added.set('Name', 'F');
      added.set('Flag', 'true');

      findRow(binder, '4').set('Stamp', '2026-12-24');

      expect(binder.hasErrors, isFalse);
      expect(DTTables.tableToJson(binder.table), readFixture('edited.json'));
    });

    test('server.json の値を、画面に出す形で読める', () {
      final binder = DTTableBinder(DTTables.fromJson(readFixture('server.json')).get('Items'));
      final row = findRow(binder, '1');

      expect(row.get('Name'), 'りんご');
      expect(row.get('Stamp'), '2026-12-08T10:20:30');
      expect(row.get('Big'), '9007199254740993'); // Web では int でも丸まる値を、そのまま
      expect(row.get('Bin'), 'AQID');
      expect(findRow(binder, '5').get('Name'), '');
    });
  });
}
