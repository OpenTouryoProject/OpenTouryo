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
//* クラス名        ：DeflateCompressionTests
//* クラス日本語名  ：DeflateCompression の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/15  玄人 幸道         新規作成（#610）
//*  2026/12/29  玄人 幸道         展開した後の大きさに上限を持つ Decompress(byte[], long) のテストを足した（#863）
//**********************************************************************************

using System;
using System.IO;
using System.Text;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.IO;

namespace TestPublic.IO
{
    /// <summary>DeflateCompression の単体テスト</summary>
    [TestFixture]
    public class DeflateCompressionTests
    {
        /// <summary>テストごとの作業フォルダ</summary>
        private string _work;

        /// <summary>作業フォルダを作る。</summary>
        [SetUp]
        public void SetUp()
        {
            this._work = Path.Combine(Path.GetTempPath(), "OpenTouryoNUnit", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(this._work);
        }

        /// <summary>作業フォルダを消す。</summary>
        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(this._work)) { Directory.Delete(this._work, true); }
        }

        #region byte[]

        /// <summary>圧縮して伸張すると元に戻る。繰り返しの多いデータは小さくなる。</summary>
        [Test]
        public void Bytes_RoundTrip()
        {
            byte[] input = Encoding.UTF8.GetBytes(new string('あ', 5000));

            byte[] compressed = DeflateCompression.Compress(input);

            Assert.That(compressed.Length, Is.LessThan(input.Length));
            Assert.That(DeflateCompression.Decompress(compressed), Is.EqualTo(input));
        }

        /// <summary>
        /// 1K ずつ処理する実装なので、境界の前後と空を確かめる。
        /// </summary>
        [TestCase(0)]
        [TestCase(1023)]
        [TestCase(1024)]
        [TestCase(1025)]
        [TestCase(10000)]
        public void Bytes_RoundTrip_Boundary(int length)
        {
            byte[] input = new byte[length];
            new Random(length).NextBytes(input);

            Assert.That(DeflateCompression.Decompress(DeflateCompression.Compress(input)), Is.EqualTo(input));
        }

        #endregion

        #region byte[]（上限あり。#863）

        /// <summary>上限ちょうどまでは返す（1K ずつ処理する実装なので、境界の前後も）。</summary>
        [TestCase(1, 1)]
        [TestCase(1024, 1024)]
        [TestCase(1025, 1025)]
        [TestCase(1000, 262144)]
        [Basis("設計：DeflateCompression.Decompress(byte[], long) の remarks（ちょうど maxLength なら返す）")]
        public void Bytes_Limited_WithinLimit_RoundTrip(int length, long maxLength)
        {
            byte[] input = new byte[length];
            new Random(length).NextBytes(input);

            Assert.That(DeflateCompression.Decompress(DeflateCompression.Compress(input), maxLength), Is.EqualTo(input));
        }

        /// <summary>上限を 1 バイトでも超えれば InvalidDataException。</summary>
        [TestCase(2, 1)]
        [TestCase(1025, 1024)]
        [TestCase(1026, 1025)]
        [Basis("#863（展開した後の大きさが上限を超えたら、展開をやめて断る）")]
        public void Bytes_Limited_OverLimit_Throws(int length, long maxLength)
        {
            byte[] input = new byte[length];
            new Random(length).NextBytes(input);
            byte[] compressed = DeflateCompression.Compress(input);

            Assert.That(() => DeflateCompression.Decompress(compressed, maxLength), Throws.TypeOf<InvalidDataException>());
        }

        /// <summary>小さな入力が大きく膨らむもの（展開の爆弾）は、上限で止まる。上限なしの版は全部を展開する。</summary>
        [Test]
        [Basis("#863（DEFLATE は同じ並びをおよそ 1000 倍に縮める。署名を確かめる前に展開する口で、上限が無かった）")]
        public void Bytes_Limited_HighlyCompressed_StopsAtLimit()
        {
            byte[] input = new byte[16 * 1024 * 1024]; // 16 MB の 0
            byte[] compressed = DeflateCompression.Compress(input);

            // 縮めると、元の 1/500 より小さい
            Assert.That(compressed.Length, Is.LessThan(input.Length / 500));

            Assert.That(() => DeflateCompression.Decompress(compressed, 262144), Throws.TypeOf<InvalidDataException>());
            Assert.That(DeflateCompression.Decompress(compressed).Length, Is.EqualTo(input.Length));
        }

        /// <summary>DEFLATE として読めないものは、上限によらず例外（上限なしの版と同じ型）。</summary>
        [Test]
        [Observation("読めない入力の例外の型は、上限なしの版の DeflateStream に任せている（型の約束は無い。今の振る舞いを写した）")]
        public void Bytes_Limited_Corrupted_ThrowsSameAsUnlimited()
        {
            byte[] corrupted = new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF };

            Type unlimited = null;
            try { DeflateCompression.Decompress(corrupted); }
            catch (Exception ex) { unlimited = ex.GetType(); }

            Assert.That(unlimited, Is.Not.Null);
            Assert.That(() => DeflateCompression.Decompress(corrupted, 262144), Throws.TypeOf(unlimited));
        }

        /// <summary>引数の誤り。</summary>
        [Test]
        [Basis("設計：DeflateCompression.Decompress(byte[], long) の exception（input が null・maxLength が 0 以下）")]
        public void Bytes_Limited_InvalidArguments()
        {
            byte[] compressed = DeflateCompression.Compress(new byte[] { 1, 2, 3 });

            Assert.That(() => DeflateCompression.Decompress(null, 1), Throws.TypeOf<ArgumentNullException>());
            Assert.That(() => DeflateCompression.Decompress(compressed, 0), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => DeflateCompression.Decompress(compressed, -1), Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        #endregion

        #region ファイル

        /// <summary>
        /// 出力先を省略すると、入力と同じフォルダに「元の名前.拡張子」で出す
        /// （既定は圧縮 .cmp、伸張 .dcmp）。
        /// </summary>
        [Test]
        public void File_RoundTrip_DefaultOutput()
        {
            string src = Path.Combine(this._work, "data.txt");
            File.WriteAllText(src, "Open棟梁 Deflate テスト\r\n", Encoding.UTF8);

            string cmp = DeflateCompression.Compress(src);
            Assert.That(cmp, Is.EqualTo(Path.Combine(this._work, "data.cmp")));

            string dcmp = DeflateCompression.Decompress(cmp);
            Assert.That(dcmp, Is.EqualTo(Path.Combine(this._work, "data.dcmp")));

            Assert.That(File.ReadAllBytes(dcmp), Is.EqualTo(File.ReadAllBytes(src)));
        }

        /// <summary>出力先に拡張子が無ければ、指定の拡張子を足す。</summary>
        [Test]
        public void File_OutputWithoutExtension_AddsExtension()
        {
            string src = Path.Combine(this._work, "data.txt");
            File.WriteAllText(src, "abc");

            string cmp = DeflateCompression.Compress(src, "z", Path.Combine(this._work, "out"));

            Assert.That(cmp, Is.EqualTo(Path.Combine(this._work, "out.z")));
            Assert.That(File.Exists(cmp), Is.True);
        }

        #endregion
    }
}
