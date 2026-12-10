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
// テストの準備（#573）。TypeScript 版の tests/helpers.ts と同じ
// ---------------------------------------------------------------

import 'dart:convert';
import 'dart:io';

import 'package:opentouryo_frontend_dto/opentouryo_frontend_dto.dart';

/// リソース サーバが返す形の表（keepOriginal: true）。C# 版・TypeScript 版のテストと同じ中身
///   ID=1 "A" 10.5 1996-07-04 / ID=2 null / ID=3 "C" 30 1996-07-05 13:30
DTTable createServerTable() {
  final json = {
    'tbls': [
      {
        'tbl': 'Products',
        'korg': true,
        'cols': [
          {'name': 'ID', 'type': 'Int32'},
          {'name': 'Name', 'type': 'String'},
          {'name': 'Price', 'type': 'Decimal'},
          {'name': 'Released', 'type': 'DateTime'},
        ],
        'rows': [
          {'cels': ['1', 'A', '10.5', '1996-07-04T00:00:00.0000000'], 'ocels': null, 'state': 16},
          {'cels': ['2', null, null, null], 'ocels': null, 'state': 16},
          {'cels': ['3', 'C', '30', '1996-07-05T13:30:00.0000000'], 'ocels': null, 'state': 16},
        ],
      }
    ],
  };
  return DTTables.fromJson(jsonEncode(json)).get(0);
}

/// 送り返す JSON の、行（リソース サーバが受ける形）
List<Map<String, Object?>> sendBack(DTTable table) {
  final json = jsonDecode(DTTables.tableToJson(table)) as Map<String, Object?>;
  final tbl = (json['tbls'] as List<Object?>).first as Map<String, Object?>;
  return (tbl['rows'] as List<Object?>).cast<Map<String, Object?>>();
}

/// ID で行を探す（送り返す JSON の）
Map<String, Object?> findSent(List<Map<String, Object?>> rows, String id) =>
    rows.firstWhere((r) => (r['cels'] as List<Object?>)[0] == id);

/// 見本の JSON を読む。末尾の改行は除く
///
/// **見本は TypeScript 版のフォルダ（JS/Libraries/TS/tests/fixtures）にあり、C# 版・TypeScript 版のテストと共有する。**
/// dart test はパッケージのフォルダで動くので、そこからの相対で読む。
String readFixture(String fileName) =>
    File('../TS/tests/fixtures/$fileName').readAsStringSync().replaceFirst(RegExp(r'[\r\n]+$'), '');
