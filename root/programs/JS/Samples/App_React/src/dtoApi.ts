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
//   正常     : { "〈表の名前〉": "<DTTables の JSON>" } や { "insertCount": 件数 } など
//   業務エラー : { "errorMessageID", "errorMessage", "errorInfo" }
// **HTTP は 200 のまま、本文で業務エラーを返す**ので、本文を見て分ける。
// ---------------------------------------------------------------

import { DTTables } from "opentouryo-frontend-dto";

/** リソース サーバの業務エラー */
export class DtoApiError extends Error {
  constructor(message: string) {
    super(message);
    this.name = "DtoApiError";
  }
}

/**
 * POST して、応答の JSON を返す
 * @param url URL
 * @param body 本文（省けば空）
 * @throws DtoApiError 業務エラー
 */
export async function post(url: string, body?: unknown): Promise<Record<string, unknown>> {
  const response = await fetch(url, {
    method: "POST",
    headers: body === undefined ? undefined : { "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });

  if (!response.ok) {
    throw new Error(response.status + " " + response.statusText);
  }

  const root = (await response.json()) as Record<string, unknown>;

  if ("errorMessageID" in root) {
    throw new DtoApiError(root.errorMessageID + " : " + root.errorMessage + "\n" + root.errorInfo);
  }
  if ("errorMSG" in root) {
    throw new DtoApiError(String(root.errorMSG));
  }
  return root;
}

/**
 * POST して、応答の表（DTTables の JSON）を返す
 * @param property 表の JSON を持つプロパティの名前（camelCase）
 * @remarks **値は「DTTables の JSON」という文字列。** JSON の中の文字列なので、もう一度読む。
 */
export async function postForTables(url: string, body: unknown, property: string): Promise<DTTables> {
  const root = await post(url, body);
  return DTTables.fromJson(String(root[property]));
}
