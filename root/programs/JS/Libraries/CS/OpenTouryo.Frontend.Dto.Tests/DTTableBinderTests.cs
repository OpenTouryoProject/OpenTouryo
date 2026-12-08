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
//* クラス名        ：DTTableBinderTests
//* クラス日本語名  ：DTTableBinder・DTRowBinder（表へのバインドの補助）の単体テスト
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
using System.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Frontend.Dto.Binding;
using Touryo.Infrastructure.Public.Dto;

namespace OpenTouryo.Frontend.Dto.Tests
{
    /// <summary>DTTableBinder・DTRowBinder の単体テスト</summary>
    /// <remarks>
    /// フロントエンドは、リソース サーバの JSON（DTTables.DTTablesToJson）を受け、画面の表で編集し、送り返す。
    /// リソース サーバは、それを DataTable に戻し、RowState で一括更新する（BatchUpdateController。#570）。
    /// **送り返した JSON から戻した DataTable の、RowState と変更前の値**を確かめる。
    /// </remarks>
    [TestFixture]
    public class DTTableBinderTests
    {
        #region 準備

        /// <summary>
        /// リソース サーバが返す形の表を作る（keepOriginal: true）。
        ///   ID=1 "A" 10.5 / ID=2 "B" null / ID=3 "C" 30
        /// </summary>
        private static DTTable CreateServerTable()
        {
            DataTable dt = new DataTable("Products");
            dt.Columns.Add("ID", typeof(int));
            dt.Columns.Add("Name", typeof(string));
            dt.Columns.Add("Price", typeof(decimal));
            dt.Columns.Add("Released", typeof(DateTime));

            dt.Rows.Add(1, "A", 10.5m, new DateTime(1996, 7, 4));
            dt.Rows.Add(2, DBNull.Value, DBNull.Value, DBNull.Value);
            dt.Rows.Add(3, "C", 30m, new DateTime(1996, 7, 5, 13, 30, 0));
            dt.AcceptChanges();

            // サーバ → JSON → フロントエンド
            DTTables dtts = new DTTables();
            dtts.Add(DTTable.FromDataTable(dt, true));
            return DTTables.JsonToDTTables(DTTables.DTTablesToJson(dtts))[0];
        }

        /// <summary>フロントエンド → JSON → サーバの DataTable</summary>
        private static DataTable SendBack(DTTableBinder binder)
        {
            DTTables dtts = new DTTables();
            dtts.Add(binder.Table);
            return DTTables.JsonToDTTables(DTTables.DTTablesToJson(dtts))[0].ToDataTable();
        }

        /// <summary>ID で行を探す（Deleted の行も）</summary>
        private static DataRow FindRow(DataTable dt, int id)
        {
            return dt.Rows.Cast<DataRow>().Single(dr =>
                (int)dr["ID", dr.RowState == DataRowState.Deleted ? DataRowVersion.Original : DataRowVersion.Current] == id);
        }

        #endregion

        #region 表示

        /// <summary>セルは文字列で読める。null は空、数値・日時はカルチャに依存しない形</summary>
        [Test]
        [Basis("設計：DTTableBinder の DateTimeFormat・Format の remarks（#573）")]
        public void Get_FormatsCells()
        {
            DTTableBinder binder = new DTTableBinder(CreateServerTable());

            Assert.That(binder.Rows.Count, Is.EqualTo(3));
            Assert.That(binder.Columns.Select(c => c.ColName), Is.EqualTo(new[] { "ID", "Name", "Price", "Released" }));

            Assert.That(binder.Rows[0]["ID"], Is.EqualTo("1"));
            Assert.That(binder.Rows[0]["Price"], Is.EqualTo("10.5"));
            Assert.That(binder.Rows[0]["Released"], Is.EqualTo("1996-07-04T00:00:00"));
            Assert.That(binder.Rows[1]["Name"], Is.EqualTo(""));
            Assert.That(binder.Rows[1]["Price"], Is.EqualTo(""));
        }

        /// <summary>削除した行は画面に出さないが、表には残り、送り返される</summary>
        [Test]
        [Basis("#573（Deleted と Original は保持し、UI には表示しない）")]
        public void DeleteRow_HiddenButSentBack()
        {
            DTTableBinder binder = new DTTableBinder(CreateServerTable());

            binder.DeleteRow(binder.Rows[2]);

            Assert.That(binder.Rows.Select(r => r["ID"]), Is.EqualTo(new[] { "1", "2" }));
            Assert.That(binder.CountRows(DTRowState.Deleted), Is.EqualTo(1));

            DataTable dt = SendBack(binder);
            Assert.That(FindRow(dt, 3).RowState, Is.EqualTo(DataRowState.Deleted));
        }

        #endregion

        #region 編集

        /// <summary>
        /// 値を変えると Modified になり、変更前の値が送り返される（楽観排他の WHERE に使える）
        /// </summary>
        [Test]
        [Basis("設計：DTTables.JsonRow.ocels の remarks（#567）")]
        [Basis("#573（Original は保持し、UI には表示しない）")]
        public void Set_ModifiedKeepsOriginal()
        {
            DTTableBinder binder = new DTTableBinder(CreateServerTable());
            DTRowBinder row = binder.Rows[0];

            row["Price"] = "12.25";
            row["Name"] = "A2";

            Assert.That(row.RowState, Is.EqualTo(DTRowState.Modified));
            Assert.That(row["Price"], Is.EqualTo("12.25"));
            Assert.That(row.IsModified("Price"), Is.True);
            Assert.That(row.IsModified("ID"), Is.False);

            DataRow dr = FindRow(SendBack(binder), 1);
            Assert.That(dr.RowState, Is.EqualTo(DataRowState.Modified));
            Assert.That(dr["Price", DataRowVersion.Current], Is.EqualTo(12.25m));
            Assert.That(dr["Price", DataRowVersion.Original], Is.EqualTo(10.5m));
            Assert.That(dr["Name", DataRowVersion.Original], Is.EqualTo("A"));
        }

        /// <summary>同じ値を入れ直しても Modified にならない（触っただけの行を送らない）</summary>
        [Test]
        [Basis("設計：DTRowBinder のインデクサの set のコメント（DTRow は値が変わらなければ行ステータスを変えない）")]
        public void Set_SameValue_StaysUnchanged()
        {
            DTTableBinder binder = new DTTableBinder(CreateServerTable());

            binder.Rows[0]["Price"] = "10.50"; // 表記は違うが同じ値
            binder.Rows[0]["Released"] = "1996-07-04";
            binder.Rows[1]["Name"] = "";       // null の列に空
            binder.Rows[1]["Price"] = " ";

            Assert.That(binder.CountRows(DTRowState.Modified), Is.EqualTo(0));
        }

        /// <summary>空の入力は null になる（文字列の列も、既定では）</summary>
        [Test]
        [Basis("設計：DTTableBinder.EmptyStringAsNull の remarks（#573）")]
        public void Set_Empty_IsNull()
        {
            DTTableBinder binder = new DTTableBinder(CreateServerTable());

            binder.Rows[0]["Name"] = "";
            binder.Rows[0]["Price"] = "";

            DataRow dr = FindRow(SendBack(binder), 1);
            Assert.That(dr["Name"], Is.EqualTo(DBNull.Value));
            Assert.That(dr["Price"], Is.EqualTo(DBNull.Value));
        }

        /// <summary>EmptyStringAsNull が偽なら、文字列の列の空は空文字列のまま</summary>
        [Test]
        [Basis("設計：DTTableBinder.EmptyStringAsNull の remarks（#573）")]
        public void Set_Empty_KeepsEmptyString()
        {
            DTTableBinder binder = new DTTableBinder(CreateServerTable());
            binder.EmptyStringAsNull = false;

            binder.Rows[0]["Name"] = "";
            binder.Rows[0]["Price"] = "";

            DataRow dr = FindRow(SendBack(binder), 1);
            Assert.That(dr["Name"], Is.EqualTo(""));
            Assert.That(dr["Price"], Is.EqualTo(DBNull.Value));
        }

        /// <summary>変換できない入力は、行に入れずに誤りとして持つ。直せば消える</summary>
        [TestCase("Price", "abc")]
        [TestCase("Price", "1e400")]
        [TestCase("ID", "2147483648")]
        [TestCase("Released", "1996/13/01")]
        [Basis("設計：DTRowBinder のインデクサの remarks（#573）")]
        public void Set_Invalid_KeepsErrorAndText(string colName, string text)
        {
            DTTableBinder binder = new DTTableBinder(CreateServerTable());
            DTRowBinder row = binder.Rows[0];
            string before = row[colName];

            row[colName] = text;

            Assert.That(row[colName], Is.EqualTo(text), "入力はそのまま見せる");
            Assert.That(row.GetError(colName), Is.Not.Null);
            Assert.That(row.HasErrors, Is.True);
            Assert.That(binder.HasErrors, Is.True);
            Assert.That(row.RowState, Is.EqualTo(DTRowState.Unchanged), "行には入っていない");

            row[colName] = before;

            Assert.That(row.GetError(colName), Is.Null);
            Assert.That(binder.HasErrors, Is.False);
            Assert.That(row.RowState, Is.EqualTo(DTRowState.Unchanged));
        }

        /// <summary>日時は、datetime-local の形・日付だけ・ISO 8601 を受ける</summary>
        [TestCase("1997-01-02T03:04:05")]
        [TestCase("1997-01-02T03:04")]
        [TestCase("1997-01-02")]
        [TestCase("1997-01-02T03:04:05.0000000")]
        [Basis("設計：DTTableBinder.DateTimeFormat の remarks（#573）")]
        public void Set_DateTime_AcceptedForms(string text)
        {
            DTTableBinder binder = new DTTableBinder(CreateServerTable());

            binder.Rows[0]["Released"] = text;

            Assert.That(binder.Rows[0].HasErrors, Is.False);
            Assert.That(((DateTime)binder.Rows[0].Row["Released"]).Date, Is.EqualTo(new DateTime(1997, 1, 2)));
        }

        #endregion

        #region 追加・削除

        /// <summary>追加した行は Added で送り返される</summary>
        [Test]
        [Basis("設計：DTTableBinder.AddRow（#573）")]
        public void AddRow_SentAsAdded()
        {
            DTTableBinder binder = new DTTableBinder(CreateServerTable());

            DTRowBinder row = binder.AddRow();
            row["Name"] = "D";
            row["Price"] = "40";

            Assert.That(binder.Rows.Count, Is.EqualTo(4));
            Assert.That(row.RowState, Is.EqualTo(DTRowState.Added));

            DataRow dr = SendBack(binder).Rows.Cast<DataRow>().Single(r => r.RowState == DataRowState.Added);
            Assert.That(dr["ID"], Is.EqualTo(DBNull.Value));
            Assert.That(dr["Name"], Is.EqualTo("D"));
            Assert.That(dr["Price"], Is.EqualTo(40m));
        }

        /// <summary>追加して削除した行は、送り返さない（無い行の DELETE を流さない）</summary>
        [Test]
        [Basis("設計：DTTableBinder.DeleteRow の remarks（#573）")]
        public void DeleteRow_Added_Removed()
        {
            DTTableBinder binder = new DTTableBinder(CreateServerTable());

            DTRowBinder row = binder.AddRow();
            row["Name"] = "D";
            binder.DeleteRow(row);

            Assert.That(binder.Rows.Count, Is.EqualTo(3));
            Assert.That(binder.Table.Rows.Count, Is.EqualTo(3));

            DataTable dt = SendBack(binder);
            Assert.That(dt.Rows.Cast<DataRow>().Count(r => r.RowState != DataRowState.Unchanged), Is.EqualTo(0));
        }

        /// <summary>変更してから削除した行は、変更前の値で Deleted になる</summary>
        [Test]
        [Basis("設計：DTTableBinder.DeleteRow の remarks（#573。DTTable.ToDataTable は Deleted の行を現在の値で作る）")]
        public void DeleteRow_Modified_DeletedWithOriginal()
        {
            DTTableBinder binder = new DTTableBinder(CreateServerTable());

            binder.Rows[0]["Price"] = "99";
            binder.DeleteRow(binder.Rows[0]);

            DataRow dr = FindRow(SendBack(binder), 1);
            Assert.That(dr.RowState, Is.EqualTo(DataRowState.Deleted));
            Assert.That(dr["Price", DataRowVersion.Original], Is.EqualTo(10.5m));
        }

        /// <summary>RejectChanges で、追加は消え、削除は戻り、値も戻る</summary>
        [Test]
        [Basis("設計：DTTableBinder.RejectChanges の remarks（#573）")]
        public void RejectChanges_RestoresAll()
        {
            DTTableBinder binder = new DTTableBinder(CreateServerTable());

            binder.Rows[0]["Price"] = "99";
            binder.Rows[1]["Price"] = "abc"; // 誤り
            binder.DeleteRow(binder.Rows[2]);
            binder.AddRow();

            binder.RejectChanges();

            Assert.That(binder.Rows.Select(r => r["ID"]), Is.EqualTo(new[] { "1", "2", "3" }));
            Assert.That(binder.Rows[0]["Price"], Is.EqualTo("10.5"));
            Assert.That(binder.HasErrors, Is.False);
            Assert.That(binder.CountRows(DTRowState.Added | DTRowState.Modified | DTRowState.Deleted), Is.EqualTo(0));
        }

        /// <summary>AcceptChanges で、削除した行が表から消え、残りは Unchanged になる</summary>
        [Test]
        [Basis("設計：DTTableBinder.AcceptChanges の remarks（#573）")]
        public void AcceptChanges_RemovesDeleted()
        {
            DTTableBinder binder = new DTTableBinder(CreateServerTable());

            binder.Rows[0]["Price"] = "99";
            binder.DeleteRow(binder.Rows[2]);

            binder.AcceptChanges();

            Assert.That(binder.Table.Rows.Count, Is.EqualTo(2));
            Assert.That(binder.CountRows(DTRowState.Unchanged), Is.EqualTo(2));
            Assert.That(binder.Rows[0].IsModified("Price"), Is.False);
        }

        /// <summary>引数の検査</summary>
        [Test]
        public void Arguments()
        {
            DTTableBinder binder = new DTTableBinder(CreateServerTable());
            DTTableBinder other = new DTTableBinder(CreateServerTable());

            Assert.That(() => new DTTableBinder(null), Throws.TypeOf<ArgumentNullException>());
            Assert.That(() => binder.DeleteRow(null), Throws.TypeOf<ArgumentNullException>());
            Assert.That(() => binder.DeleteRow(other.Rows[0]), Throws.TypeOf<ArgumentException>());
            Assert.That(() => binder.Rows[0]["NoSuchColumn"], Throws.TypeOf<ArgumentException>());
        }

        #endregion
    }
}
