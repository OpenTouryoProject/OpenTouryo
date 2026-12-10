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
// Products の表編集（選択肢付き。#573）。App_Blazor の Pages/Products.razor と同じ
//   Products は、ほかのマスタを指す列（SupplierID → Suppliers、CategoryID → Categories）を持つ。
//   リソース サーバ（ASPNETWebService の ProductsController）は、一覧と一緒に選択肢の表を返す。
//     一覧 : POST api/products/SelectAll   → { "products": "<DTTables の JSON>" }（Products・Suppliers・Categories）
//     更新 : POST api/products/BatchUpdate ← { "products": "<DTTables の JSON>" }（Products の表だけ）
//   **選択肢（Suppliers・Categories）は読むだけで、送り返さない。** マスタは更新しない。
// ---------------------------------------------------------------

import type { DTTables } from "opentouryo-frontend-dto";
import TableEditor, { type Choice } from "../TableEditor";
import { ProductsBatchUpdateUrl, ProductsSelectAllUrl } from "../constants";

/** 選択肢の表を、（ID・「名前（ID）」）の並びにする */
function toChoices(dtts: DTTables, tableName: string, idColumn: string, nameColumn: string): Choice[] {
  return dtts.get(tableName).rows.map((r) => {
    const id = r.get(idColumn) ?? "";
    return [id, (r.get(nameColumn) ?? "") + "（" + id + "）"];
  });
}

export default function Products() {
  return (
    <TableEditor
      title="Products の表編集（選択肢付き）"
      description={
        <p className="small">
          SupplierID・CategoryID はドロップダウンで選ぶ（選択肢は Suppliers・Categories を読むだけで、更新しない）。
        </p>
      }
      selectUrl={ProductsSelectAllUrl}
      updateUrl={ProductsBatchUpdateUrl}
      property="products"
      tableName="Products"
      keyColumn="ProductID"
      makeChoices={(dtts) => ({
        SupplierID: toChoices(dtts, "Suppliers", "SupplierID", "CompanyName"),
        CategoryID: toChoices(dtts, "Categories", "CategoryID", "CategoryName"),
      })}
      // Discontinued（NOT NULL）は、チェックボックスの見た目に合わせて False にしておく
      initRow={(row) => row.set("Discontinued", "False")}
    />
  );
}
