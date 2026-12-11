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
//* クラス名        ：SQLUtilityTests
//* クラス日本語名  ：SQLUtility の単体テスト（DB に接続しない）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/15  玄人 幸道         新規作成（#610）
//*  2026/10/15  玄人 幸道         #612 の修正に合わせ、修正後の挙動を確かめるケースを追加
//*  2026/10/28  玄人 幸道         文字列リテラル・識別子を SQLSanitizer で作るようにした変更に合わせて期待値を変更
//*  2026/10/28  玄人 幸道         SQL Server の文字列リテラルを N'～' にした変更に合わせて期待値を変更（#636）
//*  2026/10/28  玄人 幸道         bool・列挙型と、de-DE で数値・日時がカルチャに依らないことを確かめるケースを追加（#637）
//*  2026/12/11  玄人 幸道         GetUpdateSQLParts が、DataTable に無い主キーで空の配列を返し、主キーを大文字・小文字を区別せずに照合するケースを追加
//**********************************************************************************

using System;
using System.Data;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Db;

namespace TestPublic.Db
{
    /// <summary>SQLUtility の単体テスト（DB に接続しない）</summary>
    /// <remarks>
    /// INSERT / UPDATE の組み立て結果を 4 DBMS 分並べて見るのは Golden の TestSQLUtility。
    /// ここでは**値を SQL リテラルにする規則**（ConvertParameterToSQL）を型・DBMS ごとに確かめる。
    /// フィクスチャは ja-JP に固定し、カルチャに依らないことは de-DE のケースで確かめる（#637）。
    /// </remarks>
    [TestFixture]
    [SetCulture("ja-JP")]
    public class SQLUtilityTests
    {
        #region 囲い文字

        /// <summary>DBMS ごとの識別子の囲い文字。</summary>
        [TestCase(DbEnum.DBMSType.SQLServer, '[', ']')]
        [TestCase(DbEnum.DBMSType.Oracle, '"', '"')]
        [TestCase(DbEnum.DBMSType.DB2, '"', '"')]
        [TestCase(DbEnum.DBMSType.PstGrS, '"', '"')]
        [TestCase(DbEnum.DBMSType.MySQL, '`', '`')]
        public void Brackets(DbEnum.DBMSType dbms, char open, char close)
        {
            SQLUtility u = new SQLUtility(dbms);

            Assert.That(u.OpeningBracket, Is.EqualTo(open));
            Assert.That(u.ClosingBracket, Is.EqualTo(close));
        }

        /// <summary>HiRDB はコンストラクタが対応していない（囲い文字の定義はあるが使えない）。</summary>
        [Test]
        public void HiRDB_NotImplemented()
        {
            Assert.Throws<NotImplementedException>(() => new SQLUtility(DbEnum.DBMSType.HiRDB));
        }

        #endregion

        #region 文字列

        /// <summary>
        /// 文字列は DBMS ごとの型変換で包み、中身は SQLSanitizer.ToStringLiteral の文字列リテラルにする
        /// （' を '' にする。SQL Server は N'～'、PostgreSQL は E'～'、MySQL は UTF-8 の 16 進リテラル。規則は SQLSanitizerTests）。
        /// 長さ（エスケープ前の文字数）を型に付ける。
        /// </summary>
        [TestCase(DbEnum.DBMSType.SQLServer, "Convert(nvarchar(4), N'it''s')")]
        [TestCase(DbEnum.DBMSType.Oracle, "CAST('it''s' AS varchar2(4))")]
        [TestCase(DbEnum.DBMSType.PstGrS, "Cast(E'it''s' as text)")]
        [TestCase(DbEnum.DBMSType.MySQL, "Cast(_utf8mb4 0x69742773 as char(4))")]
        [TestCase(DbEnum.DBMSType.DB2, "CAST('it''s' AS varchar(4))")]
        public void String_EscapesQuote(DbEnum.DBMSType dbms, string expected)
        {
            Assert.That(new SQLUtility(dbms).ConvertParameterToSQL("it's"), Is.EqualTo(expected));
        }

        /// <summary>空文字列は、長さ 0 の型が作れない DBMS があるため別の書き方になる。</summary>
        [TestCase(DbEnum.DBMSType.SQLServer, "Convert(nvarchar, '')")]
        [TestCase(DbEnum.DBMSType.Oracle, "To_CHAR('')")]
        [TestCase(DbEnum.DBMSType.PstGrS, "''")]
        [TestCase(DbEnum.DBMSType.MySQL, "Cast('' as char)")]
        [TestCase(DbEnum.DBMSType.DB2, "CAST('' AS CHAR)")]
        public void String_Empty(DbEnum.DBMSType dbms, string expected)
        {
            Assert.That(new SQLUtility(dbms).ConvertParameterToSQL(""), Is.EqualTo(expected));
        }

        /// <summary>型変換の型名はコンストラクタで差し替えられる。</summary>
        [Test]
        public void String_CustomConvertType()
        {
            Assert.That(new SQLUtility(DbEnum.DBMSType.SQLServer, "varchar").ConvertParameterToSQL("ab"),
                Is.EqualTo("Convert(varchar(2), N'ab')"));
        }

        #endregion

        #region その他の型

        /// <summary>数値はそのまま文字列化する。</summary>
        [Test]
        public void Number()
        {
            SQLUtility u = new SQLUtility(DbEnum.DBMSType.SQLServer);

            Assert.That(u.ConvertParameterToSQL(123), Is.EqualTo("123"));
            Assert.That(u.ConvertParameterToSQL(-1.5m), Is.EqualTo("-1.5"));
        }

        /// <summary>バイト配列は 16 進のリテラルにする。</summary>
        [TestCase(DbEnum.DBMSType.SQLServer, "0x00AFFF")]
        [TestCase(DbEnum.DBMSType.MySQL, "0x00AFFF")]
        [TestCase(DbEnum.DBMSType.Oracle, "hextoraw('00AFFF')")]
        [TestCase(DbEnum.DBMSType.PstGrS, "decode('00AFFF', 'hex')")]
        [TestCase(DbEnum.DBMSType.DB2, "x'00AFFF'")]
        public void ByteArray(DbEnum.DBMSType dbms, string expected)
        {
            Assert.That(new SQLUtility(dbms).ConvertParameterToSQL(new byte[] { 0x00, 0xAF, 0xFF }), Is.EqualTo(expected));
        }

        /// <summary>日時は DBMS ごとの既定の書式で文字列リテラルにする。書式は差し替えられる。</summary>
        [Test]
        public void DateTimeValue()
        {
            DateTime dt = new DateTime(2026, 10, 15, 13, 4, 5, 6);

            Assert.That(new SQLUtility(DbEnum.DBMSType.SQLServer).ConvertParameterToSQL(dt),
                Is.EqualTo("'2026/10/15 13:04:05.006'"));
            Assert.That(new SQLUtility(DbEnum.DBMSType.DB2).ConvertParameterToSQL(dt),
                Is.EqualTo("'2026-10-15-13.04.05.006'"));
            Assert.That(new SQLUtility(DbEnum.DBMSType.PstGrS).ConvertParameterToSQL(dt),
                Is.EqualTo("Cast('2026/10/15 13:04:05.006' as date)"));
            Assert.That(new SQLUtility(DbEnum.DBMSType.SQLServer, "", "yyyyMMdd").ConvertParameterToSQL(dt),
                Is.EqualTo("'20261015'"));
        }

        /// <summary>DBNull は NULL。</summary>
        [Test]
        public void DBNullValue()
        {
            Assert.That(new SQLUtility(DbEnum.DBMSType.SQLServer).ConvertParameterToSQL(DBNull.Value), Is.EqualTo("NULL"));
            Assert.That(new SQLUtility(DbEnum.DBMSType.PstGrS).ConvertParameterToSQL(DBNull.Value), Is.EqualTo("NULL"));
        }

        /// <summary>
        /// null は NULL（PostgreSQL は DEFAULT）。
        /// **以前は NullReferenceException になっていた**（#612 で修正）。
        /// </summary>
        [TestCase(DbEnum.DBMSType.SQLServer, "NULL")]
        [TestCase(DbEnum.DBMSType.Oracle, "NULL")]
        [TestCase(DbEnum.DBMSType.MySQL, "NULL")]
        [TestCase(DbEnum.DBMSType.DB2, "NULL")]
        [TestCase(DbEnum.DBMSType.PstGrS, "DEFAULT")]
        public void NullValue(DbEnum.DBMSType dbms, string expected)
        {
            Assert.That(new SQLUtility(dbms).ConvertParameterToSQL(null), Is.EqualTo(expected));
        }

        /// <summary>
        /// 単体の byte も 16 進のリテラルにする。
        /// **以前は PostgreSQL だけ InvalidCastException になっていた**（#612 で修正）。
        /// </summary>
        [TestCase(DbEnum.DBMSType.SQLServer, "0xAB")]
        [TestCase(DbEnum.DBMSType.MySQL, "0xAB")]
        [TestCase(DbEnum.DBMSType.Oracle, "hextoraw('AB')")]
        [TestCase(DbEnum.DBMSType.PstGrS, "decode('AB', 'hex')")]
        [TestCase(DbEnum.DBMSType.DB2, "x'AB'")]
        public void SingleByte(DbEnum.DBMSType dbms, string expected)
        {
            Assert.That(new SQLUtility(dbms).ConvertParameterToSQL((byte)0xAB), Is.EqualTo(expected));
        }

        /// <summary>
        /// char も string と同じ規則で文字列リテラルにする。
        /// **以前はエスケープせず、引用符が閉じない SQL になっていた**（#612 で修正）。
        /// </summary>
        [TestCase(DbEnum.DBMSType.SQLServer, "Convert(nvarchar, N'''')", "Convert(nvarchar, N'\\')")]
        [TestCase(DbEnum.DBMSType.MySQL, "Cast(_utf8mb4 0x27 as char)", "Cast(_utf8mb4 0x5C as char)")]
        [TestCase(DbEnum.DBMSType.PstGrS, "Cast(E'''' as text)", "Cast(E'\\\\' as text)")]
        [TestCase(DbEnum.DBMSType.Oracle, "TO_CHAR('''')", "TO_CHAR('\\')")]
        [TestCase(DbEnum.DBMSType.DB2, "CHAR('''')", "CHAR('\\')")]
        public void Char_EscapesQuoteAndBackslash(DbEnum.DBMSType dbms, string quote, string backslash)
        {
            Assert.That(new SQLUtility(dbms).ConvertParameterToSQL('\''), Is.EqualTo(quote));
            Assert.That(new SQLUtility(dbms).ConvertParameterToSQL('\\'), Is.EqualTo(backslash));
        }

        /// <summary>
        /// bool は DBMS ごとの値にする（SQL Server・Oracle・DB2 は 1 / 0、PostgreSQL・MySQL は TRUE / FALSE）。
        /// **以前は ToString() の True / False で、SQL として解釈できない DBMS があった**（#637 で修正）。
        /// </summary>
        [TestCase(DbEnum.DBMSType.SQLServer, "1", "0")]
        [TestCase(DbEnum.DBMSType.Oracle, "1", "0")]
        [TestCase(DbEnum.DBMSType.DB2, "1", "0")]
        [TestCase(DbEnum.DBMSType.PstGrS, "TRUE", "FALSE")]
        [TestCase(DbEnum.DBMSType.MySQL, "TRUE", "FALSE")]
        public void Bool(DbEnum.DBMSType dbms, string t, string f)
        {
            Assert.That(new SQLUtility(dbms).ConvertParameterToSQL(true), Is.EqualTo(t));
            Assert.That(new SQLUtility(dbms).ConvertParameterToSQL(false), Is.EqualTo(f));
        }

        /// <summary>列挙型は従来どおり ToString()（名前）。数値の扱いに巻き込まない。</summary>
        [Test]
        public void EnumValue_Unchanged()
        {
            Assert.That(new SQLUtility(DbEnum.DBMSType.SQLServer).ConvertParameterToSQL(DayOfWeek.Monday), Is.EqualTo("Monday"));
        }

        #endregion

        #region カルチャに依らない（#637）

        // 小数点が , のカルチャ（de-DE）で、数値と日時が SQL のリテラルとして正しいこと。
        // 以前は 1.5 が 1,5 に、日時の / が . になっていた。

        /// <summary>数値は InvariantCulture（小数点は .）。</summary>
        [Test]
        [SetCulture("de-DE")]
        public void Number_DeDE()
        {
            SQLUtility u = new SQLUtility(DbEnum.DBMSType.SQLServer);

            Assert.That(u.ConvertParameterToSQL(1.5m), Is.EqualTo("1.5"));
            Assert.That(u.ConvertParameterToSQL(-1.5d), Is.EqualTo("-1.5"));
            Assert.That(u.ConvertParameterToSQL(0.25f), Is.EqualTo("0.25"));
            Assert.That(u.ConvertParameterToSQL(1234567L), Is.EqualTo("1234567"));
        }

        /// <summary>
        /// double は往復できる桁で出す（.NET Framework の既定の書式は 15 桁で丸め、0.1 + 0.2 が 0.3 になる）。
        /// </summary>
        [Test]
        [SetCulture("de-DE")]
        public void Double_RoundTrips()
        {
            double d = 0.1 + 0.2;
            string sql = new SQLUtility(DbEnum.DBMSType.SQLServer).ConvertParameterToSQL(d);

            Assert.That(double.Parse(sql, System.Globalization.CultureInfo.InvariantCulture), Is.EqualTo(d));
        }

        /// <summary>日時の書式の / は、カルチャの日付区切りではなく / のまま。</summary>
        [Test]
        [SetCulture("de-DE")]
        public void DateTime_DeDE()
        {
            DateTime dt = new DateTime(2026, 10, 15, 13, 4, 5, 6);

            Assert.That(new SQLUtility(DbEnum.DBMSType.SQLServer).ConvertParameterToSQL(dt),
                Is.EqualTo("'2026/10/15 13:04:05.006'"));
            Assert.That(new SQLUtility(DbEnum.DBMSType.PstGrS).ConvertParameterToSQL(dt),
                Is.EqualTo("Cast('2026/10/15 13:04:05.006' as date)"));
        }

        /// <summary>**値の数がずれない。** de-DE で 1.5 が 1,5 になると、VALUES の値が 1 つ増える。</summary>
        [Test]
        [SetCulture("de-DE")]
        public void GetInsertSQLParts_DeDE()
        {
            DataTable dt = new DataTable("Products");
            dt.Columns.Add("ID", typeof(int));
            dt.Columns.Add("Price", typeof(decimal));
            dt.Rows.Add(1, 1.5m);

            Assert.That(new SQLUtility(DbEnum.DBMSType.SQLServer).GetInsertSQLParts(dt)[1], Is.EqualTo("(1, 1.5)"));
        }

        #endregion

        #region INSERT / UPDATE の部品

        /// <summary>検証用の表（主キー OrderID）</summary>
        private static DataTable CreateTable()
        {
            DataTable dt = new DataTable("Orders");
            dt.Columns.Add("OrderID", typeof(int));
            dt.Columns.Add("Qty", typeof(int));
            dt.Columns.Add("Note", typeof(string));
            dt.Rows.Add(1, 100, "a");
            dt.Rows.Add(2, 200, DBNull.Value);
            return dt;
        }

        /// <summary>GetInsertSQLParts は 1 つ目が列の並び、2 つ目以降が行ごとの値。</summary>
        [Test]
        public void GetInsertSQLParts()
        {
            string[] parts = new SQLUtility(DbEnum.DBMSType.SQLServer).GetInsertSQLParts(CreateTable());

            Assert.That(parts, Is.EqualTo(new[]
            {
                "([OrderID], [Qty], [Note])",
                "(1, 100, Convert(nvarchar(1), N'a'))",
                "(2, 200, NULL)"
            }));
        }

        /// <summary>
        /// SQL Server の GetUpdateSQLParts は行ごとの「SET ... WHERE ...」。主キーは WHERE、残りは SET へ。
        /// **「UPDATE 表名」は含まない**（呼ぶ側が前に付ける）。
        /// </summary>
        [Test]
        public void GetUpdateSQLParts_SQLServer()
        {
            string[] parts = new SQLUtility(DbEnum.DBMSType.SQLServer).GetUpdateSQLParts(CreateTable(), new[] { "OrderID" });

            Assert.That(parts.Length, Is.EqualTo(2));
            Assert.That(parts[0].Trim(),
                Is.EqualTo("SET [Qty] = 100, [Note] = Convert(nvarchar(1), N'a') WHERE [OrderID] = 1"));
            Assert.That(parts[1].Trim(),
                Is.EqualTo("SET [Qty] = 200, [Note] = NULL WHERE [OrderID] = 2"));
        }

        /// <summary>
        /// 列名は SQLSanitizer.QuoteIdentifier で囲う。**名前に含まれる閉じ側の囲い文字は二重にする**
        /// （そのまま囲うと、名前の途中で識別子が閉じる）。
        /// </summary>
        [TestCase(DbEnum.DBMSType.SQLServer, "([Order]]ID], [Qty])")]
        [TestCase(DbEnum.DBMSType.PstGrS, "(\"Order]ID\", \"Qty\")")]
        [TestCase(DbEnum.DBMSType.MySQL, "(`Order]ID`, `Qty`)")]
        public void GetInsertSQLParts_QuotesColumnNames(DbEnum.DBMSType dbms, string expected)
        {
            DataTable dt = new DataTable("Orders");
            dt.Columns.Add("Order]ID", typeof(int));
            dt.Columns.Add("Qty", typeof(int));
            dt.Rows.Add(1, 100);

            Assert.That(new SQLUtility(dbms).GetInsertSQLParts(dt)[0], Is.EqualTo(expected));
        }

        /// <summary>主キーが無い、または全列が主キーなら、何も返さない。</summary>
        [Test]
        public void GetUpdateSQLParts_NoKeyOrNoSet()
        {
            SQLUtility u = new SQLUtility(DbEnum.DBMSType.SQLServer);

            Assert.That(u.GetUpdateSQLParts(CreateTable(), new string[0]), Is.Empty);
            Assert.That(u.GetUpdateSQLParts(CreateTable(), new[] { "OrderID", "Qty", "Note" }), Is.Empty);
        }

        /// <summary>
        /// 主キーに、DataTable に無い列名があれば、何も返さない（以前は黙って捨て、WHERE が残りの主キーだけに緩んでいた）。
        /// 主キーが null・空の列名でも、何も返さない。
        /// </summary>
        [TestCase(DbEnum.DBMSType.SQLServer)]
        [TestCase(DbEnum.DBMSType.PstGrS)]
        [TestCase(DbEnum.DBMSType.MySQL)]
        [TestCase(DbEnum.DBMSType.Oracle)]
        [Basis("設計：SQLUtility.GetUpdateSQLParts の remarks（DataTable に無い主キーの列名があれば、空の配列）")]
        public void GetUpdateSQLParts_UnknownKey_Empty(DbEnum.DBMSType dbms)
        {
            SQLUtility u = new SQLUtility(dbms);

            Assert.That(u.GetUpdateSQLParts(CreateTable(), new[] { "OrderID", "ProductID" }), Is.Empty, "複合主キーの一方が DataTable に無い");
            Assert.That(u.GetUpdateSQLParts(CreateTable(), new[] { "OrderId_typo" }), Is.Empty, "綴りの誤り");
            Assert.That(u.GetUpdateSQLParts(CreateTable(), new[] { "OrderID", "" }), Is.Empty, "空の列名");
            Assert.That(u.GetUpdateSQLParts(CreateTable(), null), Is.Empty, "null");
        }

        /// <summary>主キーの列名は、DataTable の列名と同じく、大文字・小文字を区別しない（以前は区別して、WHERE から落としていた）。同じ列を 2 度渡しても WHERE は 1 度。</summary>
        [Test]
        [Basis("設計：SQLUtility.GetUpdateSQLParts の remarks（主キーの列名は大文字・小文字を区別せずに照合する）")]
        public void GetUpdateSQLParts_KeyCaseInsensitive()
        {
            SQLUtility u = new SQLUtility(DbEnum.DBMSType.SQLServer);
            string[] expected = u.GetUpdateSQLParts(CreateTable(), new[] { "OrderID" });

            Assert.That(u.GetUpdateSQLParts(CreateTable(), new[] { "orderid" }), Is.EqualTo(expected));
            Assert.That(u.GetUpdateSQLParts(CreateTable(), new[] { "OrderID", "ORDERID" }), Is.EqualTo(expected));
        }

        #endregion
    }
}
