#region Apache License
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
//
#endregion

//**********************************************************************************
//* クラス名        ：Constants
//* クラス日本語名  ：App_Blazor の定数（リソース サーバの URL）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/08  玄人 幸道         新規作成（#573）
//**********************************************************************************

namespace App_Blazor;

/// <summary>App_Blazor の定数</summary>
public static class Constants
{
    /// <summary>自身の URL（StartUp.bat で渡す）</summary>
    public const string FrontendHostRootUrl = "http://localhost:5174";

    /// <summary>リソース サーバ（CS/Samples4NetCore/Backend/ASPNETWebService）</summary>
    public const string ResourcesServerRootUrl = "https://localhost:44335";

    /// <summary>Suppliers の一覧（DTTables の JSON。BatchUpdateController.SelectAll）</summary>
    public const string SuppliersSelectAllUrl = ResourcesServerRootUrl + "/api/batchupdate/SelectAll";

    /// <summary>Suppliers の一括更新（BatchUpdateController.BatchUpdate）</summary>
    public const string SuppliersBatchUpdateUrl = ResourcesServerRootUrl + "/api/batchupdate/BatchUpdate";

    /// <summary>Shippers の CRUD（ShippersController。末尾に SelectAll・Select・Insert・Update・Delete）</summary>
    public const string ShippersUrl = ResourcesServerRootUrl + "/api/shippers/";

    /// <summary>Products の一覧と選択肢（DTTables の JSON。ProductsController.SelectAll）</summary>
    public const string ProductsSelectAllUrl = ResourcesServerRootUrl + "/api/products/SelectAll";

    /// <summary>Products の一括更新（ProductsController.BatchUpdate）</summary>
    public const string ProductsBatchUpdateUrl = ResourcesServerRootUrl + "/api/products/BatchUpdate";
}
