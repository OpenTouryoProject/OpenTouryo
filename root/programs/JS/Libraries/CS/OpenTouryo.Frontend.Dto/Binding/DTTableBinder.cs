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
//* クラス名        ：DTTableBinder
//* クラス日本語名  ：表（DTTable）を画面の表にバインドするための補助
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/08  玄人 幸道         新規作成（#573）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Globalization;

using Touryo.Infrastructure.Public.Dto;

namespace Touryo.Frontend.Dto.Binding
{
    /// <summary>表（DTTable）を画面の表にバインドするための補助</summary>
    /// <remarks>
    /// 自由に利用できる。
    ///
    /// **画面に出すのは、削除されていない行だけ。**（#573）
    ///   削除した行（Deleted）と変更前の値（Original）は DTTable の中に持ち続け、
    ///   リソース サーバへ送り返す（DTTables.DTTablesToJson）。画面には出さない。
    ///
    /// **セルは文字列で読み書きする。**（DTRowBinder のインデクサ）
    ///   Blazor の @bind は、入力欄の値（文字列）を、そのまま式へ代入する。
    ///   DTRow のインデクサ（object）へ直に代入すると、型の違う値は自動変換で例外になり、
    ///   画面の処理ごと止まる。ここでは変換に失敗した値を行に入れず、誤りとして持つ。
    ///
    /// **DTRow の internal なメンバを使う。**
    ///   このアセンブリは Public/Dto のソースをリンクしているため、使える（行ステータスの変更など）。
    ///   OpenTouryo.Public.dll を参照する形にすると、使えなくなる。
    /// </remarks>
    public class DTTableBinder
    {
        #region メンバ変数

        /// <summary>表</summary>
        private readonly DTTable _table;

        /// <summary>列名と型</summary>
        private readonly Dictionary<string, DTType> _colTypes = new Dictionary<string, DTType>();

        /// <summary>列（並びの順）</summary>
        private readonly List<DTColumn> _cols = new List<DTColumn>();

        /// <summary>画面に出す行</summary>
        private readonly List<DTRowBinder> _rows = new List<DTRowBinder>();

        #endregion

        #region コンストラクタ

        /// <summary>コンストラクタ</summary>
        /// <param name="table">表</param>
        public DTTableBinder(DTTable table)
        {
            if (table == null)
            {
                throw new ArgumentNullException("table");
            }

            this._table = table;

            foreach (DTColumn col in table.Cols)
            {
                this._cols.Add(col);
                this._colTypes[col.ColName] = col.ColType;
            }

            this.Refresh();
        }

        #endregion

        #region プロパティ

        /// <summary>表</summary>
        /// <remarks>送り返すときは、これを DTTables に入れて JSON にする。</remarks>
        public DTTable Table
        {
            get
            {
                return this._table;
            }
        }

        /// <summary>列（並びの順）</summary>
        public IReadOnlyList<DTColumn> Columns
        {
            get
            {
                return this._cols;
            }
        }

        /// <summary>画面に出す行（Deleted・Detached を除く）</summary>
        public IReadOnlyList<DTRowBinder> Rows
        {
            get
            {
                return this._rows;
            }
        }

        /// <summary>DateTime の列の書式（表示と入力）</summary>
        /// <remarks>
        /// 既定は、HTML の input type="datetime-local"（step="1"）の値と同じ形。
        /// 入力は、この書式のほかに「yyyy-MM-dd」「yyyy-MM-ddTHH:mm」と ISO 8601 も受ける。
        /// </remarks>
        public string DateTimeFormat { get; set; } = "yyyy-MM-ddTHH:mm:ss";

        /// <summary>空の入力を null にするか（文字列の列）</summary>
        /// <remarks>
        /// 既定は真。**DB で NULL の列は、画面では空になる。**
        /// 偽にすると、空の入力欄を一度でも書き換えた行は、NULL ではなく空文字列で更新される。
        /// 文字列以外の列は、常に null にする。
        /// </remarks>
        public bool EmptyStringAsNull { get; set; } = true;

        /// <summary>入力の誤りがあるか</summary>
        /// <remarks>**真のうちは、送り返さないこと。** 誤った入力は行に入っていない。</remarks>
        public bool HasErrors
        {
            get
            {
                foreach (DTRowBinder row in this._rows)
                {
                    if (row.HasErrors) { return true; }
                }

                return false;
            }
        }

        #endregion

        #region 行の操作

        /// <summary>行を追加する（Added）</summary>
        /// <returns>追加した行</returns>
        public DTRowBinder AddRow()
        {
            DTRowBinder row = new DTRowBinder(this, this._table.Rows.AddNew());
            this._rows.Add(row);
            return row;
        }

        /// <summary>行を削除する</summary>
        /// <param name="row">行</param>
        /// <remarks>
        /// **追加した行（Added）は、表から取り除く。**
        ///   Deleted にして送ると、リソース サーバの DataTable では
        ///   「DB に在った行を消す」になり、無い行の DELETE が流れる。
        ///
        /// **変更した行（Modified）は、変更を取り消してから Deleted にする。**
        ///   画面では、削除は変更を捨てる（消す行の、編集中の値は意味を持たない）。
        ///   リソース サーバの DataRowVersion.Original は、取り消さなくても変更前の値になる
        ///   （DTTable.ToDataTable は、変更前の値を持つ Deleted の行を変更前の値で作る。#760）が、
        ///   変更後の値まで運ぶ必要は無い。
        /// </remarks>
        public void DeleteRow(DTRowBinder row)
        {
            if (row == null)
            {
                throw new ArgumentNullException("row");
            }

            int index = this.IndexOf(row.Row);

            if (index < 0)
            {
                throw new ArgumentException("The row does not belong to this table. ", "row");
            }

            switch (row.Row.RowState)
            {
                case DTRowState.Added:
                    this._table.Rows.DeleteFromList(index);
                    break;

                case DTRowState.Modified:
                    row.Row.RejectChanges(); // Unchanged に戻る
                    this._table.Rows.Delete(index);
                    break;

                case DTRowState.Unchanged:
                    this._table.Rows.Delete(index);
                    break;

                default:
                    // Deleted・Detached は画面に出していないので、来ない。
                    break;
            }

            this._rows.Remove(row);
        }

        /// <summary>変更を確定する</summary>
        /// <remarks>送り返して、リソース サーバの更新が済んだあとに呼ぶ（Deleted の行が消える）。</remarks>
        public void AcceptChanges()
        {
            this._table.AcceptChanges();
            this.Refresh();
        }

        /// <summary>変更を取り消す</summary>
        /// <remarks>
        /// 追加した行は消え、削除した行は戻る。
        /// **値が戻るのは、DTTable.KeepOriginal が真のときだけ。**（リソース サーバが keepOriginal: true で作った表）
        /// 入力の誤りも捨てる。
        /// </remarks>
        public void RejectChanges()
        {
            this._table.RejectChanges();
            this._rows.Clear();
            this.Refresh();
        }

        /// <summary>行ステータスごとの行数（画面に出していない行も数える）</summary>
        /// <param name="rowState">行ステータス（論理和で複数）</param>
        /// <returns>行数</returns>
        public int CountRows(DTRowState rowState)
        {
            int count = 0;

            foreach (DTRow row in this._table.Rows)
            {
                if ((row.RowState & rowState) != 0) { count++; }
            }

            return count;
        }

        /// <summary>画面に出す行を、表から作り直す</summary>
        /// <remarks>表（Table）を直に操作したあとに呼ぶ。既に在る行の、入力の誤りは引き継ぐ。</remarks>
        public void Refresh()
        {
            Dictionary<DTRow, DTRowBinder> existing = new Dictionary<DTRow, DTRowBinder>();
            foreach (DTRowBinder binder in this._rows)
            {
                existing[binder.Row] = binder;
            }

            this._rows.Clear();

            foreach (DTRow row in this._table.Rows)
            {
                if (row.RowState == DTRowState.Deleted || row.RowState == DTRowState.Detached)
                {
                    continue;
                }

                DTRowBinder binder;
                if (!existing.TryGetValue(row, out binder))
                {
                    binder = new DTRowBinder(this, row);
                }

                this._rows.Add(binder);
            }
        }

        #endregion

        #region 値の変換（DTRowBinder から使う）

        /// <summary>列の型を返す</summary>
        /// <param name="colName">列名</param>
        /// <returns>列の型</returns>
        internal DTType GetColType(string colName)
        {
            DTType colType;
            if (this._colTypes.TryGetValue(colName, out colType))
            {
                return colType;
            }

            throw new ArgumentException("A column name is inaccurate. ", "colName");
        }

        /// <summary>セルの値を、画面に出す文字列にする</summary>
        /// <param name="colType">列の型</param>
        /// <param name="value">セルの値</param>
        /// <returns>文字列（null は空）</returns>
        internal string Format(DTType colType, object value)
        {
            if (value == null)
            {
                return "";
            }

            if (colType == DTType.DateTime)
            {
                return ((DateTime)value).ToString(this.DateTimeFormat, CultureInfo.InvariantCulture);
            }

            // 電文と同じ、カルチャに依存しない形（小数点は「.」）。
            return DTColumn.StringFromPrimitivetype(value, false);
        }

        /// <summary>入力された文字列を、セルの値にする</summary>
        /// <param name="colType">列の型</param>
        /// <param name="text">入力</param>
        /// <param name="value">セルの値</param>
        /// <param name="error">誤りの内容（変換できたら null）</param>
        /// <returns>変換できたか</returns>
        internal bool TryParse(DTType colType, string text, out object value, out string error)
        {
            value = null;
            error = null;

            if (colType == DTType.String)
            {
                value = (string.IsNullOrEmpty(text) && this.EmptyStringAsNull) ? null : (text ?? "");
                return true;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                return true; // null
            }

            text = text.Trim();

            try
            {
                if (colType == DTType.DateTime)
                {
                    DateTime dateTime;
                    if (DateTime.TryParseExact(text,
                        new string[] { this.DateTimeFormat, "yyyy-MM-dd", "yyyy-MM-ddTHH:mm", "o" },
                        CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out dateTime))
                    {
                        value = dateTime;
                        return true;
                    }

                    error = "It is not a date and time (" + this.DateTimeFormat + "). ";
                    return false;
                }

                value = DTColumn.PrimitivetypeFromString(colType, text);
                return true;
            }
            catch (FormatException)
            {
                error = "It is not a value of " + colType.ToString() + ". ";
            }
            catch (OverflowException)
            {
                error = "It is out of the range of " + colType.ToString() + ". ";
            }
            catch (InvalidCastException)
            {
                error = "It is not a value of " + colType.ToString() + ". ";
            }

            value = null;
            return false;
        }

        #endregion

        #region 補助

        /// <summary>表の中の位置を返す</summary>
        /// <param name="row">行</param>
        /// <returns>位置（無ければ -1）</returns>
        private int IndexOf(DTRow row)
        {
            for (int i = 0; i < this._table.Rows.Count; i++)
            {
                if (object.ReferenceEquals(this._table.Rows[i], row)) { return i; }
            }

            return -1;
        }

        #endregion
    }
}
