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
//* クラス名        ：InteropTests
//* クラス日本語名  ：TypeScript 版（JS/Libraries/TS）と JSON の形が一致することの単体テスト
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
using System.IO;
using System.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Frontend.Dto.Binding;
using Touryo.Infrastructure.Public.Dto;

namespace OpenTouryo.Frontend.Dto.Tests
{
    /// <summary>TypeScript 版（JS/Libraries/TS）と JSON の形が一致すること</summary>
    /// <remarks>
    /// **見本の JSON（JS/Libraries/TS/tests/fixtures）を、C# と TypeScript の両方のテストが読む。**
    ///   server.json : リソース サーバが返す形。C# の DTTables.DTTablesToJson の出力と一字一句同じであること（ここで確かめる）
    ///   edited.json : server.json を読み、決まった編集（EditLikeTypeScript）をして送り返す形。
    ///                 C# の DTTableBinder の出力と同じであること（ここ）と、TypeScript の DTTableBinder の出力と同じであること（TS 側）
    /// どちらかの形が変わると、どちらかのテストが落ちる。
    /// </remarks>
    [TestFixture]
    public class InteropTests
    {
        #region 準備

        /// <summary>見本の JSON の置き場所</summary>
        private static string FixturePath(string fileName)
        {
            // bin/Debug/net10.0 → JS/Libraries/CS/OpenTouryo.Frontend.Dto.Tests → JS/Libraries
            return Path.GetFullPath(Path.Combine(
                TestContext.CurrentContext.TestDirectory,
                "..", "..", "..", "..", "..", "TS", "tests", "fixtures", fileName));
        }

        /// <summary>見本の JSON を読む（末尾の改行は除く）</summary>
        /// <param name="fileName">ファイル名</param>
        /// <param name="actual">C# の出力</param>
        /// <remarks>
        /// **環境変数 OT_WRITE_FIXTURES=1 なら、C# の出力で見本を書き直す**（形を意図して変えたとき。README.md）。
        /// 書き直したら、TypeScript 版のテストも回すこと。
        /// </remarks>
        private static string ReadFixture(string fileName, string actual = null)
        {
            if (actual != null && Environment.GetEnvironmentVariable("OT_WRITE_FIXTURES") == "1")
            {
                File.WriteAllText(FixturePath(fileName), actual + "\n");
            }

            return File.ReadAllText(FixturePath(fileName)).TrimEnd('\r', '\n');
        }

        /// <summary>
        /// リソース サーバの表（keepOriginal: true）。すべての型の列と、すべての行の状態を持つ。
        ///   並びは ID=1 Unchanged / ID=2 Modified（Name・Price を変えた）/ ID=3 Deleted / ID=5 Unchanged（ID のほかは null）/ ID=4 Added
        /// </summary>
        private static DTTable CreateServerTable()
        {
            DataTable dt = new DataTable("Items");
            dt.Columns.Add("ID", typeof(int));
            dt.Columns.Add("Name", typeof(string));
            dt.Columns.Add("Price", typeof(decimal));
            dt.Columns.Add("Flag", typeof(bool));
            dt.Columns.Add("Stamp", typeof(DateTime));
            dt.Columns.Add("Ratio", typeof(double));
            dt.Columns.Add("Bin", typeof(byte[]));
            dt.Columns.Add("Big", typeof(long));
            dt.Columns.Add("Small", typeof(short));
            dt.Columns.Add("Ch", typeof(char));
            dt.Columns.Add("F", typeof(float));

            dt.Rows.Add(1, "りんご", 10.5m, true, new DateTime(2026, 12, 8, 10, 20, 30), 0.1,
                new byte[] { 1, 2, 3 }, 9007199254740993L, (short)-5, 'A', 1.5f);
            dt.Rows.Add(2, "B", 20.00m, false, new DateTime(1996, 7, 4), 2.5,
                DBNull.Value, -1L, (short)2, 'b', -0.25f);
            dt.Rows.Add(3, "C \"引用\"\n改行", 30m, true, DBNull.Value, DBNull.Value,
                DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value);
            dt.Rows.Add(5, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value,
                DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value);
            dt.AcceptChanges();

            dt.Rows[1]["Name"] = "B2";
            dt.Rows[1]["Price"] = 21.25m;
            dt.Rows[2].Delete();
            dt.Rows.Add(4, "D", DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value,
                DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value, DBNull.Value);

            return DTTable.FromDataTable(dt, true);
        }

        /// <summary>表を JSON にする</summary>
        private static string ToJson(DTTable table)
        {
            DTTables dtts = new DTTables();
            dtts.Add(table);
            return DTTables.DTTablesToJson(dtts);
        }

        /// <summary>ID で画面の行を探す</summary>
        private static DTRowBinder FindRow(DTTableBinder binder, string id)
        {
            return binder.Rows.Single(r => r["ID"] == id);
        }

        /// <summary>
        /// 決まった編集をする。**TypeScript 版のテスト（tests/interop.test.ts）と同じ手順**
        ///   ID=1 の Price を 11 に / ID=5 の Name を E に / ID=2（Modified）を削除 /
        ///   行を追加して Name=F・Flag=true / ID=4（Added）の Stamp を 2026-12-24 に
        /// </summary>
        private static DTTableBinder EditLikeTypeScript(DTTable table)
        {
            DTTableBinder binder = new DTTableBinder(table);

            FindRow(binder, "1")["Price"] = "11";
            FindRow(binder, "5")["Name"] = "E";
            binder.DeleteRow(FindRow(binder, "2"));

            DTRowBinder added = binder.AddRow();
            added["Name"] = "F";
            added["Flag"] = "true";

            FindRow(binder, "4")["Stamp"] = "2026-12-24";

            return binder;
        }

        #endregion

        /// <summary>server.json は、C# のリソース サーバが返す JSON と一字一句同じ</summary>
        [Test]
        [Basis("設計：DTTables.cs の「JSON」の節（tbls・cols・rows・cels・ocels・state・korg）")]
        public void ServerJson_IsWhatCSharpWrites()
        {
            string actual = ToJson(CreateServerTable());
            Assert.That(actual, Is.EqualTo(ReadFixture("server.json", actual)));
        }

        /// <summary>edited.json は、C# の DTTableBinder で同じ編集をして送り返す JSON と一字一句同じ</summary>
        [Test]
        [Basis("設計：DTTableBinder・DTRowBinder の remarks（#573）")]
        public void EditedJson_IsWhatCSharpBinderWrites()
        {
            // 見本ではなく C# の出力から始める（見本を書き直すときも、同じ順で書ける）
            DTTable table = DTTables.JsonToDTTables(ToJson(CreateServerTable()))[0];

            string actual = ToJson(EditLikeTypeScript(table).Table);
            Assert.That(actual, Is.EqualTo(ReadFixture("edited.json", actual)));
        }

        /// <summary>edited.json をリソース サーバで DataTable に戻すと、行の状態と変更前の値が編集のとおり</summary>
        [Test]
        [Basis("設計：DTTable.ToDataTable の remarks（#544・#567・#760）")]
        public void EditedJson_ToDataTable()
        {
            DataTable dt = DTTables.JsonToDTTables(ReadFixture("edited.json"))[0].ToDataTable();

            DataRow[] rows = dt.Rows.Cast<DataRow>().ToArray();
            Assert.That(rows.Select(r => r.RowState), Is.EqualTo(new[]
            {
                DataRowState.Modified,  // ID=1
                DataRowState.Deleted,   // ID=2（変更を取り消してから削除）
                DataRowState.Deleted,   // ID=3
                DataRowState.Modified,  // ID=5
                DataRowState.Added,     // ID=4（サーバの DataTable で、後から足した行）
                DataRowState.Added,     // 追加した行
            }));

            Assert.That(rows[0]["Price", DataRowVersion.Original], Is.EqualTo(10.5m));
            Assert.That(rows[0]["Price", DataRowVersion.Current], Is.EqualTo(11m));
            Assert.That(rows[1]["Name", DataRowVersion.Original], Is.EqualTo("B"));
            Assert.That(rows[1]["Price", DataRowVersion.Original], Is.EqualTo(20.00m));
            Assert.That(rows[4]["Stamp"], Is.EqualTo(new DateTime(2026, 12, 24)));
            Assert.That(rows[3]["Name", DataRowVersion.Original], Is.EqualTo(DBNull.Value));
            Assert.That(rows[3]["Name", DataRowVersion.Current], Is.EqualTo("E"));
            Assert.That(rows[5]["ID"], Is.EqualTo(DBNull.Value));
            Assert.That(rows[5]["Flag"], Is.EqualTo(true));
            Assert.That(rows[5]["Name"], Is.EqualTo("F"));
        }
    }
}
