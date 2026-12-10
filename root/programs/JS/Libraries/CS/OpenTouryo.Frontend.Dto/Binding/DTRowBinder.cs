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
//* クラス名        ：DTRowBinder
//* クラス日本語名  ：行（DTRow）を画面の表の 1 行にバインドするための補助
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

using Touryo.Infrastructure.Public.Dto;

namespace Touryo.Frontend.Dto.Binding
{
    /// <summary>行（DTRow）を画面の表の 1 行にバインドするための補助</summary>
    /// <remarks>
    /// 自由に利用できる。DTTableBinder.Rows・AddRow から得る（直には作らない）。
    ///
    /// Blazor では、入力欄を次のようにバインドする（colName は列名を入れたローカル変数）。
    ///   &lt;input @bind="row[colName]" /&gt;
    /// </remarks>
    public class DTRowBinder
    {
        #region メンバ変数

        /// <summary>表の補助</summary>
        private readonly DTTableBinder _owner;

        /// <summary>行</summary>
        private readonly DTRow _row;

        /// <summary>変換できなかった入力（列名 → 入力）</summary>
        private readonly Dictionary<string, string> _invalidTexts = new Dictionary<string, string>();

        /// <summary>誤りの内容（列名 → 内容）</summary>
        private readonly Dictionary<string, string> _errors = new Dictionary<string, string>();

        #endregion

        #region コンストラクタ

        /// <summary>コンストラクタ</summary>
        /// <param name="owner">表の補助</param>
        /// <param name="row">行</param>
        internal DTRowBinder(DTTableBinder owner, DTRow row)
        {
            this._owner = owner;
            this._row = row;
        }

        #endregion

        #region プロパティ

        /// <summary>行</summary>
        public DTRow Row
        {
            get
            {
                return this._row;
            }
        }

        /// <summary>行ステータス</summary>
        public DTRowState RowState
        {
            get
            {
                return this._row.RowState;
            }
        }

        /// <summary>セルを文字列で読み書きする</summary>
        /// <param name="colName">列名</param>
        /// <returns>画面に出す文字列（null は空）</returns>
        /// <remarks>
        /// **変換できない入力は、行に入れずに誤りとして持つ。**（GetError）
        ///   読むと、その入力をそのまま返す（利用者が直せるように）。
        ///   正しく入れ直すと、誤りは消える。
        /// </remarks>
        public string this[string colName]
        {
            get
            {
                string text;
                if (this._invalidTexts.TryGetValue(colName, out text))
                {
                    return text;
                }

                return this._owner.Format(this._owner.GetColType(colName), this._row[colName]);
            }
            set
            {
                object cell;
                string error;

                if (this._owner.TryParse(this._owner.GetColType(colName), value, out cell, out error))
                {
                    this._invalidTexts.Remove(colName);
                    this._errors.Remove(colName);

                    // 値が変わらなければ、行ステータスも変わらない（DTRow のインデクサ）。
                    this._row[colName] = cell;
                }
                else
                {
                    this._invalidTexts[colName] = value;
                    this._errors[colName] = error;
                }
            }
        }

        /// <summary>入力の誤りがあるか</summary>
        public bool HasErrors
        {
            get
            {
                return (this._errors.Count != 0);
            }
        }

        #endregion

        #region メソッド

        /// <summary>入力の誤りを返す</summary>
        /// <param name="colName">列名</param>
        /// <returns>誤りの内容（無ければ null）</returns>
        public string GetError(string colName)
        {
            string error;
            return this._errors.TryGetValue(colName, out error) ? error : null;
        }

        /// <summary>セルが変更されているか</summary>
        /// <param name="colName">列名</param>
        /// <returns>変更されているか</returns>
        /// <remarks>
        /// 変更したセルを目立たせるのに使う（変更前の値そのものは画面に出さない）。
        /// **変更前の値を持つ行（DTTable.KeepOriginal が真の表の、Modified の行）だけ判定できる。**
        /// それ以外は偽を返す。
        /// </remarks>
        public bool IsModified(string colName)
        {
            if (this._row.RowState != DTRowState.Modified || !this._row.HasOriginal)
            {
                return false;
            }

            // 電文の形で比べる（バイト配列も中身で比べられる）。
            return !string.Equals(
                DTColumn.StringFromPrimitivetype(this._row[colName, DTRowVersion.Original], false),
                DTColumn.StringFromPrimitivetype(this._row[colName], false),
                StringComparison.Ordinal);
        }

        #endregion
    }
}
