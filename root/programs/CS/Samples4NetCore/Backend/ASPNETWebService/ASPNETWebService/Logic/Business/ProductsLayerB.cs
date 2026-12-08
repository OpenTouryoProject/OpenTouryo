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
//* クラス名        ：ProductsLayerB
//* クラス日本語名  ：Products の業務処理
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/08  玄人 幸道         新規作成（#573）
//**********************************************************************************

using System;
using System.Data;

using ASPNETWebService.Logic.Common;

using Touryo.Infrastructure.Business.Business;
using Touryo.Infrastructure.Business.Dao;
using Touryo.Infrastructure.Framework.Exceptions;

namespace ASPNETWebService.Logic.Business
{
    /// <summary>Products の業務処理</summary>
    /// <remarks>
    /// **Products は、ほかのマスタ（Suppliers・Categories）を指す列（SupplierID・CategoryID）を持つ。**
    /// 一覧と一緒に、その選択肢（ID と名前）を返す。画面はドロップダウンで選ぶ。
    /// **選択肢は読むだけで、更新しない。** バッチ更新が書き込むのは Products だけ。
    ///
    /// 流れは SuppliersLayerB（#570）と同じ。Dao は D層自動生成ツール（墨壺）で生成した DaoProducts。
    /// </remarks>
    public class ProductsLayerB : MyFcBaseLogic
    {
        /// <summary>楽観排他の対象にする列（WHERE 句）</summary>
        /// <remarks>全列。Products には ntext などの "=" で比べられない列が無い。</remarks>
        private static readonly string[] OptimisticLockColumns = new string[]
        {
            "ProductID", "ProductName", "SupplierID", "CategoryID", "QuantityPerUnit",
            "UnitPrice", "UnitsInStock", "UnitsOnOrder", "ReorderLevel", "Discontinued"
        };

        /// <summary>追加・更新する列（ProductID は IDENTITY なので含めない）</summary>
        private static readonly string[] UpdateColumns = new string[]
        {
            "ProductName", "SupplierID", "CategoryID", "QuantityPerUnit",
            "UnitPrice", "UnitsInStock", "UnitsOnOrder", "ReorderLevel", "Discontinued"
        };

        #region 一覧取得

        /// <summary>Products の一覧と、選択肢（Suppliers・Categories）を取得する</summary>
        /// <param name="parameterValue">引数クラス</param>
        private void UOC_SelectAll(ProductsParameterValue parameterValue)
        {
            ProductsReturnValue returnValue = new ProductsReturnValue();
            this.ReturnValue = returnValue;

            // ↓業務処理-----------------------------------------------------

            // 一覧（全列。楽観排他で Original と突き合わせるため）
            DaoProducts dao = new DaoProducts(this.GetDam());
            DataTable dt = new DataTable("Products");
            dao.D2_Select(dt);

            // 追加行（Added）を作れるよう、IDENTITY 列を負値で仮採番する（SuppliersLayerB と同じ）
            DataColumn pk = dt.Columns["ProductID"];
            pk.AutoIncrement = true;
            pk.AutoIncrementSeed = -1;
            pk.AutoIncrementStep = -1;
            dt.PrimaryKey = new DataColumn[] { pk };

            returnValue.Products = dt;

            // 選択肢は、ID と名前の 2 列だけを読む（共通 Dao。利用者の入力を含まない固定の SQL）。
            //   Categories の Picture（image）のような重い列を運ばないため、自動生成 Dao の D2_Select は使わない。
            returnValue.Suppliers = this.SelectChoices(
                "Suppliers", "SELECT [SupplierID], [CompanyName] FROM [Suppliers] ORDER BY [CompanyName]");
            returnValue.Categories = this.SelectChoices(
                "Categories", "SELECT [CategoryID], [CategoryName] FROM [Categories] ORDER BY [CategoryName]");

            // ↑業務処理-----------------------------------------------------
        }

        /// <summary>選択肢を読む</summary>
        /// <param name="tableName">表の名前</param>
        /// <param name="sql">SQL（固定の文字列）</param>
        /// <returns>選択肢</returns>
        private DataTable SelectChoices(string tableName, string sql)
        {
            CmnDao cmnDao = new CmnDao(this.GetDam());
            cmnDao.SQLText = sql;

            DataTable dt = new DataTable(tableName);
            cmnDao.ExecSelectFill_DT(dt);
            return dt;
        }

        #endregion

        #region バッチ更新

        /// <summary>Products の明細をバッチ更新する（DataRowState で CUD を振り分ける）</summary>
        /// <param name="parameterValue">引数クラス</param>
        /// <remarks>
        /// **RowState と Original が復元されていることが前提**（#567）。
        /// 書き込むのは Products だけ。選択肢（Suppliers・Categories）は受け取らない。
        /// </remarks>
        private void UOC_BatchUpdate(ProductsParameterValue parameterValue)
        {
            ProductsReturnValue returnValue = new ProductsReturnValue();
            this.ReturnValue = returnValue;

            // ↓業務処理-----------------------------------------------------

            DataTable dt = parameterValue.Products;
            if (dt == null)
            {
                throw new BusinessApplicationException(
                    "W0001", "更新対象がありません。先に一覧を取得して下さい。", "-");
            }

            DaoProducts dao = new DaoProducts(this.GetDam());

            // Deleted → Added・Modified の順に流す（SuppliersLayerB と同じ）
            this.DeleteRows(dt, dao, returnValue);
            this.InsertAndUpdateRows(dt, dao, returnValue);

            // ↑業務処理-----------------------------------------------------
        }

        /// <summary>削除行を流す</summary>
        /// <param name="dt">対象</param>
        /// <param name="dao">Dao</param>
        /// <param name="returnValue">戻り値クラス</param>
        /// <remarks>
        /// 主キーだけで特定する（S4_Delete）。
        /// **注文（Order Details）が参照している商品は、外部キーの制約で消せない**（システム例外になる）。
        /// </remarks>
        private void DeleteRows(DataTable dt, DaoProducts dao, ProductsReturnValue returnValue)
        {
            foreach (DataRow dr in dt.Rows)
            {
                if (dr.RowState != DataRowState.Deleted) { continue; }

                dao.ClearParametersFromHt();

                // 削除行は現在値を持たない。Original から読む。
                dao.PK_ProductID = dr["ProductID", DataRowVersion.Original];

                int deleted = dao.S4_Delete();
                if (deleted == 0)
                {
                    throw new BusinessApplicationException(
                        "W0002", "他のユーザによって削除されています。再取得してやり直して下さい。",
                        "ProductID=" + dr["ProductID", DataRowVersion.Original]);
                }

                returnValue.DeleteCount += deleted;
            }
        }

        /// <summary>追加行・更新行を流す</summary>
        /// <param name="dt">対象</param>
        /// <param name="dao">Dao</param>
        /// <param name="returnValue">戻り値クラス</param>
        private void InsertAndUpdateRows(DataTable dt, DaoProducts dao, ProductsReturnValue returnValue)
        {
            foreach (DataRow dr in dt.Rows)
            {
                switch (dr.RowState)
                {
                    case DataRowState.Added:

                        ProductsLayerB.CheckRequired(dr);
                        dao.ClearParametersFromHt();

                        // **値の無い列は設定しない。** D1_Insert は設定した列だけを INSERT するので、
                        //   DB の既定値（UnitPrice・UnitsInStock など・Discontinued は 0）が入る。
                        //   ProductID は IDENTITY なので DB が採番する。
                        foreach (string col in ProductsLayerB.UpdateColumns)
                        {
                            object v = ProductsLayerB.ToWhereValue(dr[col]);
                            if (v != null)
                            {
                                ProductsLayerB.SetValue(dao, col, v, false);
                            }
                        }

                        returnValue.InsertCount += dao.D1_Insert();

                        break;

                    case DataRowState.Modified:

                        ProductsLayerB.CheckRequired(dr);
                        dao.ClearParametersFromHt();

                        // WHERE ＝ 取得時の値（Original）。これが楽観排他になる。
                        //   NULL は null で渡す（<ELSE> の IS NULL に落ちる。DBNull だと = NULL で一致しない）。
                        foreach (string col in ProductsLayerB.OptimisticLockColumns)
                        {
                            ProductsLayerB.SetValue(
                                dao, col, ProductsLayerB.ToWhereValue(dr[col, DataRowVersion.Original]), false);
                        }

                        // SET ＝ 変更後の値（Current）。NULL は DBNull で渡す（SET 列 = NULL）。
                        foreach (string col in ProductsLayerB.UpdateColumns)
                        {
                            ProductsLayerB.SetValue(dao, col, ProductsLayerB.ToDbValue(dr[col]), true);
                        }

                        int updated = dao.D3_Update();
                        if (updated == 0)
                        {
                            throw new BusinessApplicationException(
                                "W0002", "他のユーザによって更新されています。再取得してやり直して下さい。",
                                "ProductID=" + dr["ProductID", DataRowVersion.Original]);
                        }

                        returnValue.UpdateCount += updated;

                        break;
                }
            }
        }

        #endregion

        #region ユーティリティ

        /// <summary>必須の列（ProductName）を確かめる</summary>
        /// <param name="dr">行</param>
        private static void CheckRequired(DataRow dr)
        {
            if (ProductsLayerB.ToWhereValue(dr["ProductName"]) == null)
            {
                throw new BusinessApplicationException(
                    "W0004", "ProductName を入力して下さい。", "-");
            }
        }

        /// <summary>Dao にパラメタを設定する</summary>
        /// <param name="dao">Dao</param>
        /// <param name="column">列名</param>
        /// <param name="value">値</param>
        /// <param name="forUpdate">SET 句（Set_〈列〉_forUPD）か。false なら WHERE 句・INSERT の値</param>
        private static void SetValue(DaoProducts dao, string column, object value, bool forUpdate)
        {
            if (forUpdate)
            {
                switch (column)
                {
                    case "ProductName":     dao.Set_ProductName_forUPD     = value; break;
                    case "SupplierID":      dao.Set_SupplierID_forUPD      = value; break;
                    case "CategoryID":      dao.Set_CategoryID_forUPD      = value; break;
                    case "QuantityPerUnit": dao.Set_QuantityPerUnit_forUPD = value; break;
                    case "UnitPrice":       dao.Set_UnitPrice_forUPD       = value; break;
                    case "UnitsInStock":    dao.Set_UnitsInStock_forUPD    = value; break;
                    case "UnitsOnOrder":    dao.Set_UnitsOnOrder_forUPD    = value; break;
                    case "ReorderLevel":    dao.Set_ReorderLevel_forUPD    = value; break;
                    case "Discontinued":    dao.Set_Discontinued_forUPD    = value; break;
                }
            }
            else
            {
                switch (column)
                {
                    case "ProductID":       dao.PK_ProductID    = value; break;
                    case "ProductName":     dao.ProductName     = value; break;
                    case "SupplierID":      dao.SupplierID      = value; break;
                    case "CategoryID":      dao.CategoryID      = value; break;
                    case "QuantityPerUnit": dao.QuantityPerUnit = value; break;
                    case "UnitPrice":       dao.UnitPrice       = value; break;
                    case "UnitsInStock":    dao.UnitsInStock    = value; break;
                    case "UnitsOnOrder":    dao.UnitsOnOrder    = value; break;
                    case "ReorderLevel":    dao.ReorderLevel    = value; break;
                    case "Discontinued":    dao.Discontinued    = value; break;
                }
            }
        }

        /// <summary>WHERE 用に、NULL 相当を null にする</summary>
        /// <param name="value">列の値</param>
        /// <returns>WHERE へ渡す値</returns>
        /// <remarks>
        /// **null を渡すと &lt;ELSE&gt;（IS NULL）に落ちる。**
        /// DBNull を渡すと &lt;IF&gt;（= @X）が採られ、SQL 上 `= NULL` になって一致しない。
        /// </remarks>
        private static object ToWhereValue(object value)
        {
            if (value == null || value == DBNull.Value) { return null; }
            if (value is string && ((string)value).Length == 0) { return null; }
            return value;
        }

        /// <summary>空文字は NULL 相当（DBNull）として扱う</summary>
        /// <param name="value">列の値</param>
        /// <returns>DB へ渡す値</returns>
        private static object ToDbValue(object value)
        {
            object v = ProductsLayerB.ToWhereValue(value);
            return v ?? DBNull.Value;
        }

        #endregion
    }
}
