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
// Suppliers の表編集（#573）。App_Blazor の Pages/Suppliers.razor と同じ
//   リソース サーバ（ASPNETWebService の BatchUpdateController。#570）
//     一覧 : POST api/batchupdate/SelectAll   → { "suppliers": "<DTTables の JSON>" }
//     更新 : POST api/batchupdate/BatchUpdate ← { "suppliers": "<DTTables の JSON>" }
// ---------------------------------------------------------------

import TableEditor from "../TableEditor";
import { SuppliersBatchUpdateUrl, SuppliersSelectAllUrl } from "../constants";

export default function Suppliers() {
  return (
    <TableEditor
      title="Suppliers の表編集"
      selectUrl={SuppliersSelectAllUrl}
      updateUrl={SuppliersBatchUpdateUrl}
      property="suppliers"
      tableName="Suppliers"
      keyColumn="SupplierID"
    />
  );
}
