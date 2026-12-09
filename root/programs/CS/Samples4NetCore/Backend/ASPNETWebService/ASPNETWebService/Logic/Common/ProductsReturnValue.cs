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
//* クラス名        ：ProductsReturnValue
//* クラス日本語名  ：Products の戻り値クラス
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/08  玄人 幸道         新規作成（#573）
//**********************************************************************************

using System.Data;

using Touryo.Infrastructure.Business.Common;

namespace ASPNETWebService.Logic.Common
{
    /// <summary>Products の戻り値クラス</summary>
    public class ProductsReturnValue : MyReturnValue
    {
        /// <summary>一覧（編集の対象）</summary>
        public DataTable Products;

        /// <summary>選択肢：仕入先（SupplierID・CompanyName）。読むだけで、更新しない</summary>
        public DataTable Suppliers;

        /// <summary>選択肢：分類（CategoryID・CategoryName）。読むだけで、更新しない</summary>
        public DataTable Categories;

        /// <summary>追加した件数</summary>
        public int InsertCount;

        /// <summary>更新した件数</summary>
        public int UpdateCount;

        /// <summary>削除した件数</summary>
        public int DeleteCount;
    }
}
