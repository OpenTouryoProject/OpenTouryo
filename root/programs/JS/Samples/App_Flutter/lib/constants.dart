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
// 接続先（#573）。App_Blazor の Constants.cs・App_React の constants.ts と同じ
// ---------------------------------------------------------------

/// リソース サーバ（CS/Samples4NetCore/Backend/ASPNETWebService）
const String resourcesServerRootUrl = 'https://localhost:44335';

/// Suppliers の一覧（DTTables の JSON。BatchUpdateController.SelectAll）
const String suppliersSelectAllUrl = '$resourcesServerRootUrl/api/batchupdate/SelectAll';

/// Suppliers の一括更新（BatchUpdateController.BatchUpdate）
const String suppliersBatchUpdateUrl = '$resourcesServerRootUrl/api/batchupdate/BatchUpdate';

/// Shippers の CRUD（ShippersController。末尾に SelectAll・Select・Insert・Update・Delete）
const String shippersUrl = '$resourcesServerRootUrl/api/shippers/';

/// Products の一覧と選択肢（DTTables の JSON。ProductsController.SelectAll）
const String productsSelectAllUrl = '$resourcesServerRootUrl/api/products/SelectAll';

/// Products の一括更新（ProductsController.BatchUpdate）
const String productsBatchUpdateUrl = '$resourcesServerRootUrl/api/products/BatchUpdate';
