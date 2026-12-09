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
// 汎用 DTO を受け渡すリソース サーバの呼び出し（#573）。App_Blazor の Services/DtoApi.cs と同じ
//
// リソース サーバ（ASPNETWebService の BatchUpdateController・ShippersController・ProductsController）の応答は、
//   正常       : { "〈表の名前〉": "<DTTables の JSON>" } や { "insertCount": 件数 } など
//   業務エラー : { "errorMessageID", "errorMessage", "errorInfo" }
// **HTTP は 200 のまま、本文で業務エラーを返す**ので、本文を見て分ける。
//
// **通信（http.Client）は差し替えられる。** Widget テストは、リソース サーバの代わりの応答を返す（test/）。
// ---------------------------------------------------------------

import 'dart:convert';

import 'package:http/http.dart' as http;
import 'package:opentouryo_frontend_dto/opentouryo_frontend_dto.dart';

/// リソース サーバの業務エラー
class DtoApiException implements Exception {
  DtoApiException(this.message);

  final String message;

  @override
  String toString() => message;
}

/// リソース サーバの呼び出し
class DtoApi {
  /// [client] 通信（省けば既定。テストでは差し替える）
  DtoApi({http.Client? client}) : _client = client ?? http.Client();

  final http.Client _client;

  /// POST して、応答の JSON を返す（業務エラーなら [DtoApiException]）
  Future<Map<String, Object?>> post(String url, [Object? body]) async {
    final response = await _client.post(
      Uri.parse(url),
      headers: body == null ? null : {'Content-Type': 'application/json'},
      body: body == null ? null : jsonEncode(body),
    );

    if (response.statusCode != 200) {
      throw Exception('${response.statusCode} ${response.reasonPhrase}');
    }

    final root = jsonDecode(utf8.decode(response.bodyBytes)) as Map<String, Object?>;

    if (root.containsKey('errorMessageID')) {
      throw DtoApiException('${root['errorMessageID']} : ${root['errorMessage']}\n${root['errorInfo']}');
    }
    if (root.containsKey('errorMSG')) {
      throw DtoApiException('${root['errorMSG']}');
    }
    return root;
  }

  /// POST して、応答の表（DTTables の JSON）を返す
  ///
  /// [property] は表の JSON を持つプロパティの名前（camelCase）。
  /// **値は「DTTables の JSON」という文字列。** JSON の中の文字列なので、もう一度読む。
  Future<DTTables> postForTables(String url, Object? body, String property) async {
    final root = await post(url, body);
    return DTTables.fromJson(root[property] as String);
  }
}
