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
// 接続先（#573）。App_Blazor の Constants.cs と同じ
// ---------------------------------------------------------------

/** リソース サーバ（CS/Samples4NetCore/Backend/ASPNETWebService） */
export const ResourcesServerRootUrl = "https://localhost:44335";

/** Suppliers の一覧（DTTables の JSON。BatchUpdateController.SelectAll） */
export const SuppliersSelectAllUrl = ResourcesServerRootUrl + "/api/batchupdate/SelectAll";

/** Suppliers の一括更新（BatchUpdateController.BatchUpdate） */
export const SuppliersBatchUpdateUrl = ResourcesServerRootUrl + "/api/batchupdate/BatchUpdate";

/** Shippers の CRUD（ShippersController。末尾に SelectAll・Select・Insert・Update・Delete） */
export const ShippersUrl = ResourcesServerRootUrl + "/api/shippers/";

/** Products の一覧と選択肢（DTTables の JSON。ProductsController.SelectAll） */
export const ProductsSelectAllUrl = ResourcesServerRootUrl + "/api/products/SelectAll";

/** Products の一括更新（ProductsController.BatchUpdate） */
export const ProductsBatchUpdateUrl = ResourcesServerRootUrl + "/api/products/BatchUpdate";
