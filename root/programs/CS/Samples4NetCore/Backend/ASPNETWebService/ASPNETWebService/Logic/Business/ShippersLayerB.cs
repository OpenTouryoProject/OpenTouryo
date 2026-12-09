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
//* クラス名        ：ShippersLayerB
//* クラス日本語名  ：Shippers の業務処理（1 件ずつの CRUD）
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
using ASPNETWebService.Logic.Dao;

using Touryo.Infrastructure.Business.Business;
using Touryo.Infrastructure.Framework.Exceptions;

namespace ASPNETWebService.Logic.Business
{
    /// <summary>Shippers の業務処理（1 件ずつの CRUD）</summary>
    /// <remarks>
    /// UOC_〈methodName〉 はレイトバインドで呼ばれる（引数 1 つ・戻り値 void）。
    /// 戻り値は this.ReturnValue で返す（メソッド冒頭で設定する＝例外時にも戻るようにするため）。
    ///
    /// **追加・更新・削除も、汎用 DTO（1 行の表）で受ける。**（#573）
    ///   行の状態（RowState）が操作と合っているかを確かめ、
    ///   更新・削除は、取得時の値（Original）を WHERE に使う（楽観排他）。
    ///   SuppliersLayerB（#570）は複数行をまとめて流すが、こちらは画面の 1 件の操作に合わせた。
    /// </remarks>
    public class ShippersLayerB : MyFcBaseLogic
    {
        #region 取得

        /// <summary>Shippers の一覧を取得する</summary>
        /// <param name="parameterValue">引数クラス</param>
        private void UOC_SelectAll(ShippersParameterValue parameterValue)
        {
            ShippersReturnValue returnValue = new ShippersReturnValue();
            this.ReturnValue = returnValue;

            // ↓業務処理-----------------------------------------------------

            DaoShippers dao = new DaoShippers(this.GetDam());

            // 条件を設定しなければ、WHERE 句ごと消える（全件が対象になる）。
            DataTable dt = new DataTable("Shippers");
            dao.D2_Select(dt);
            returnValue.Shippers = dt;

            // ↑業務処理-----------------------------------------------------
        }

        /// <summary>Shippers を 1 件取得する</summary>
        /// <param name="parameterValue">引数クラス</param>
        /// <remarks>
        /// **ShipperID が null なら、行の無い表を返す。**
        ///   新規の画面が、列の名前と型を DB から知るため（画面に列の定義を書かない）。
        ///   ShipperID は IDENTITY で 1 から振られるので、0 の行は無い。
        /// </remarks>
        private void UOC_Select(ShippersParameterValue parameterValue)
        {
            ShippersReturnValue returnValue = new ShippersReturnValue();
            this.ReturnValue = returnValue;

            // ↓業務処理-----------------------------------------------------

            DaoShippers dao = new DaoShippers(this.GetDam());
            dao.PK_ShipperID = parameterValue.ShipperID ?? 0;

            DataTable dt = new DataTable("Shippers");
            dao.D2_Select(dt);

            if (parameterValue.ShipperID != null && dt.Rows.Count == 0)
            {
                throw new BusinessApplicationException(
                    "W0003", "対象がありません。他のユーザによって削除された可能性があります。",
                    "ShipperID=" + parameterValue.ShipperID);
            }

            returnValue.Shippers = dt;

            // ↑業務処理-----------------------------------------------------
        }

        #endregion

        #region 追加・更新・削除

        /// <summary>Shippers を追加する</summary>
        /// <param name="parameterValue">引数クラス（Added の 1 行）</param>
        private void UOC_Insert(ShippersParameterValue parameterValue)
        {
            ShippersReturnValue returnValue = new ShippersReturnValue();
            this.ReturnValue = returnValue;

            // ↓業務処理-----------------------------------------------------

            DataRow dr = ShippersLayerB.GetSingleRow(parameterValue, DataRowState.Added);
            ShippersLayerB.CheckInput(dr);

            DaoShippers dao = new DaoShippers(this.GetDam());

            // **ShipperID は設定しない。** IDENTITY 列なので DB 側が採番する。
            //   D1_Insert は「設定した列だけ」を INSERT する（動的 SQL）。
            dao.CompanyName = ShippersLayerB.ToDbValue(dr["CompanyName"]);
            dao.Phone = ShippersLayerB.ToDbValue(dr["Phone"]);

            returnValue.Count = dao.D1_Insert();

            // ↑業務処理-----------------------------------------------------
        }

        /// <summary>Shippers を更新する</summary>
        /// <param name="parameterValue">引数クラス（Modified の 1 行）</param>
        /// <remarks>**WHERE ＝ 取得時の値（Original）。** これが楽観排他になる。</remarks>
        private void UOC_Update(ShippersParameterValue parameterValue)
        {
            ShippersReturnValue returnValue = new ShippersReturnValue();
            this.ReturnValue = returnValue;

            // ↓業務処理-----------------------------------------------------

            DataRow dr = ShippersLayerB.GetSingleRow(parameterValue, DataRowState.Modified);
            ShippersLayerB.CheckInput(dr);

            DaoShippers dao = new DaoShippers(this.GetDam());
            ShippersLayerB.SetOriginalToWhere(dao, dr);

            // SET ＝ 変更後の値（Current）。主キーは変えない。
            dao.Set_CompanyName_forUPD = ShippersLayerB.ToDbValue(dr["CompanyName"]);
            dao.Set_Phone_forUPD = ShippersLayerB.ToDbValue(dr["Phone"]);

            returnValue.Count = dao.D3_Update();
            ShippersLayerB.CheckConflict(returnValue.Count, dr);

            // ↑業務処理-----------------------------------------------------
        }

        /// <summary>Shippers を削除する</summary>
        /// <param name="parameterValue">引数クラス（Deleted の 1 行）</param>
        /// <remarks>
        /// **削除も、取得時の値（Original）で特定する。**
        ///   取得した後に他者が変えた行は、消さずに知らせる（見ていない内容を消さない）。
        ///   SuppliersLayerB は主キーだけで消すので、そこが違う。
        /// </remarks>
        private void UOC_Delete(ShippersParameterValue parameterValue)
        {
            ShippersReturnValue returnValue = new ShippersReturnValue();
            this.ReturnValue = returnValue;

            // ↓業務処理-----------------------------------------------------

            DataRow dr = ShippersLayerB.GetSingleRow(parameterValue, DataRowState.Deleted);

            DaoShippers dao = new DaoShippers(this.GetDam());
            ShippersLayerB.SetOriginalToWhere(dao, dr);

            returnValue.Count = dao.D4_Delete();
            ShippersLayerB.CheckConflict(returnValue.Count, dr);

            // ↑業務処理-----------------------------------------------------
        }

        #endregion

        #region ユーティリティ

        /// <summary>1 行で、行の状態が操作と合っているかを確かめて返す</summary>
        /// <param name="parameterValue">引数クラス</param>
        /// <param name="rowState">期待する行の状態</param>
        /// <returns>行</returns>
        /// <remarks>
        /// **行の状態を確かめずに流さない。**
        ///   例えば Unchanged の行を「更新」に送ると、Original と現在値が同じなので
        ///   更新は成功し、利用者は保存できたと思う（実際は何も変わっていない）。
        /// </remarks>
        private static DataRow GetSingleRow(ShippersParameterValue parameterValue, DataRowState rowState)
        {
            DataTable dt = parameterValue.Shippers;

            if (dt == null || dt.Rows.Count != 1 || dt.Rows[0].RowState != rowState)
            {
                throw new BusinessApplicationException(
                    "W0001", "対象の行がありません（" + rowState + " の行を 1 行送って下さい）。",
                    "Rows=" + (dt == null ? "null" : dt.Rows.Count.ToString())
                    + ", RowState=" + (dt == null || dt.Rows.Count == 0 ? "-" : dt.Rows[0].RowState.ToString()));
            }

            return dt.Rows[0];
        }

        /// <summary>入力を確かめる</summary>
        /// <param name="dr">行</param>
        /// <remarks>CompanyName は NOT NULL。DB の例外（システム例外）にせず、業務例外で返す。</remarks>
        private static void CheckInput(DataRow dr)
        {
            if (ShippersLayerB.ToDbValue(dr["CompanyName"]) == DBNull.Value)
            {
                throw new BusinessApplicationException(
                    "W0004", "CompanyName を入力して下さい。", "-");
            }
        }

        /// <summary>WHERE 句に、取得時の値（Original）を設定する</summary>
        /// <param name="dao">Dao</param>
        /// <param name="dr">行（Modified か Deleted）</param>
        /// <remarks>
        /// **NULL は null で渡す。DBNull ではない。**
        ///   null なら &lt;ELSE&gt; の IS NULL に落ちる。DBNull を渡すと &lt;IF&gt; 側（= @X）が採られ、
        ///   SQL 上 `= NULL` になって決して一致しない（Phone が NULL の行が必ず弾かれる）。
        /// </remarks>
        private static void SetOriginalToWhere(DaoShippers dao, DataRow dr)
        {
            dao.PK_ShipperID = dr["ShipperID", DataRowVersion.Original];
            dao.CompanyName = ShippersLayerB.ToWhereValue(dr["CompanyName", DataRowVersion.Original]);
            dao.Phone = ShippersLayerB.ToWhereValue(dr["Phone", DataRowVersion.Original]);
        }

        /// <summary>件数が 0 なら、他者の変更とみなす</summary>
        /// <param name="count">件数</param>
        /// <param name="dr">行</param>
        private static void CheckConflict(int count, DataRow dr)
        {
            if (count == 0)
            {
                // 取得時から変わっている（他者が先に更新／削除した）＝ 再取得すれば続行できるので業務例外
                throw new BusinessApplicationException(
                    "W0002", "他のユーザによって更新・削除されています。再取得してやり直して下さい。",
                    "ShipperID=" + dr["ShipperID", DataRowVersion.Original]);
            }
        }

        /// <summary>WHERE 用に、NULL 相当を null にする</summary>
        /// <param name="value">列の値</param>
        /// <returns>WHERE へ渡す値</returns>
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
            if (value == null || value == DBNull.Value) { return DBNull.Value; }
            if (value is string && ((string)value).Length == 0) { return DBNull.Value; }
            return value;
        }

        #endregion
    }
}
