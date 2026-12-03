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
//* クラス名        ：FixedTimeComparerTests
//* クラス日本語名  ：FixedTimeComparer（定数時間の比較）の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/11/30  玄人 幸道         新規作成（#735）
//**********************************************************************************

using System;
using System.Linq;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security;

namespace TestPublic.Security
{
    /// <summary>FixedTimeComparer（定数時間の比較）の単体テスト</summary>
    /// <remarks>
    /// **時間が値によらないこと自体は、単体テストでは確かめられない**（測る時間の揺れの方が大きい）。
    /// ここは、比べた結果が、打ち切る比べ方（SequenceEqual・序数の string.Equals）と同じになることと、
    /// remarks に書いた約束（長さが違えば false・null は false）を確かめる。
    /// net48 は自前の実装、net10.0 は CryptographicOperations.FixedTimeEquals を通るので、両方の TFM で流す。
    /// </remarks>
    [TestFixture]
    public class FixedTimeComparerTests
    {
        /// <summary>バイト列：結果は SequenceEqual と同じ（同じ・1 バイト違い（先頭・中・末尾）・空同士）</summary>
        [TestCase(new byte[] { 1, 2, 3, 4 }, new byte[] { 1, 2, 3, 4 })]
        [TestCase(new byte[] { 1, 2, 3, 4 }, new byte[] { 0, 2, 3, 4 })]
        [TestCase(new byte[] { 1, 2, 3, 4 }, new byte[] { 1, 2, 9, 4 })]
        [TestCase(new byte[] { 1, 2, 3, 4 }, new byte[] { 1, 2, 3, 5 })]
        [TestCase(new byte[] { }, new byte[] { })]
        [Basis("別実装：Enumerable.SequenceEqual と一致")]
        public void AreEqual_Bytes_SameAsSequenceEqual(byte[] left, byte[] right)
        {
            Assert.That(FixedTimeComparer.AreEqual(left, right), Is.EqualTo(left.SequenceEqual(right)));
        }

        /// <summary>文字列：結果は序数の string.Equals と同じ（大文字小文字・Base64 の記号・非 ASCII を含む）</summary>
        [TestCase("abcd", "abcd")]
        [TestCase("abcd", "abcD")]
        [TestCase("abcd", "Abcd")]
        [TestCase("ab+/=", "ab+/=")]
        [TestCase("ab+/=", "ab-_=")]
        [TestCase("日本語", "日本語")]
        [TestCase("日本語", "日本誤")]
        [TestCase("", "")]
        [Basis("別実装：string.Equals(StringComparison.Ordinal) と一致")]
        public void AreEqual_String_SameAsOrdinalEquals(string left, string right)
        {
            Assert.That(FixedTimeComparer.AreEqual(left, right),
                Is.EqualTo(string.Equals(left, right, StringComparison.Ordinal)));
        }

        /// <summary>長さが違えば false（短い方が長い方の先頭と一致していても）</summary>
        [Test]
        [Basis("設計：FixedTimeComparer の remarks（長さが違えば、すぐ false）")]
        public void AreEqual_DifferentLength_False()
        {
            Assert.That(FixedTimeComparer.AreEqual(new byte[] { 1, 2, 3 }, new byte[] { 1, 2, 3, 4 }), Is.False);
            Assert.That(FixedTimeComparer.AreEqual(new byte[] { 1, 2, 3, 4 }, new byte[] { 1, 2, 3 }), Is.False);
            Assert.That(FixedTimeComparer.AreEqual("abc", "abcd"), Is.False);
            Assert.That(FixedTimeComparer.AreEqual("abcd", "abc"), Is.False);
        }

        /// <summary>null は、どちらか一方でも、両方でも false（例外にしない）</summary>
        [Test]
        [Basis("設計：FixedTimeComparer の remarks（null は、どちらか一方でも false。両方 null でも false）")]
        public void AreEqual_Null_False()
        {
            Assert.That(FixedTimeComparer.AreEqual((byte[])null, new byte[] { 1 }), Is.False);
            Assert.That(FixedTimeComparer.AreEqual(new byte[] { 1 }, (byte[])null), Is.False);
            Assert.That(FixedTimeComparer.AreEqual((byte[])null, (byte[])null), Is.False);
            Assert.That(FixedTimeComparer.AreEqual((string)null, "a"), Is.False);
            Assert.That(FixedTimeComparer.AreEqual("a", (string)null), Is.False);
            Assert.That(FixedTimeComparer.AreEqual((string)null, (string)null), Is.False);
        }
    }
}
