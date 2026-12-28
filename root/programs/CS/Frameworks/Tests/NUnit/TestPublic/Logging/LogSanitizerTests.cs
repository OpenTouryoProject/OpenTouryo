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
//* クラス名        ：LogSanitizerTests
//* クラス日本語名  ：LogSanitizer の、行の列に書く値の符号化と、続きの行の字下げの単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/28  玄人 幸道         新規作成（#856）
//**********************************************************************************

using System;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Log;

namespace TestPublic.Logging
{
    /// <summary>LogSanitizer の EncodeField・IndentContinuation の単体テスト（#856）</summary>
    /// <remarks>Sanitize・Describe のテストは TestPublic.Str.UriOperatorTests に在る。</remarks>
    [TestFixture]
    public class LogSanitizerTests
    {
        /// <summary>EncodeField：区切り・改行・%・制御文字を %XX（大文字）にする</summary>
        [TestCase("a,b", ExpectedResult = "a%2Cb")]
        [TestCase("a\r\nb", ExpectedResult = "a%0D%0Ab")]
        [TestCase("a\nb", ExpectedResult = "a%0Ab")]
        [TestCase("50%", ExpectedResult = "50%25")]
        [TestCase("%2C", ExpectedResult = "%252C")]
        [TestCase("a\tb", ExpectedResult = "a%09b")]
        [TestCase("a\0b", ExpectedResult = "a%00b")]
        [TestCase("a\u007Fb", ExpectedResult = "a%7Fb")]
        [TestCase("a\u0085b", ExpectedResult = "a%C2%85b")]
        [TestCase("a\u2028b\u2029c", ExpectedResult = "a%E2%80%A8b%E2%80%A9c")]
        [Basis("#856（ACCESS ログの列の値の区切り・改行を無害化する）")]
        [Basis("RFC 3986 2.1（パーセント符号化の形。16 進は大文字）")]
        [Basis("RFC 3986 2.5（ASCII の外の文字は UTF-8 のバイトごとに符号化する）")]
        public string EncodeField_EncodesSeparatorsAndBreaks(string value)
        {
            return LogSanitizer.EncodeField(value);
        }

        /// <summary>EncodeField：対象の文字を含まない値は変えない（null・空も、そのまま）</summary>
        [TestCase("user01", ExpectedResult = "user01")]
        [TestCase("192.168.0.1", ExpectedResult = "192.168.0.1")]
        [TestCase("DOMAIN\\user", ExpectedResult = "DOMAIN\\user")]
        [TestCase("未認証", ExpectedResult = "未認証")]
        [TestCase("a b;c=d", ExpectedResult = "a b;c=d")]
        [TestCase("", ExpectedResult = "")]
        [TestCase(null, ExpectedResult = null)]
        [Basis("#856（区切りや改行を含まない値の行は変わらない）")]
        public string EncodeField_KeepsOrdinaryValues(string value)
        {
            return LogSanitizer.EncodeField(value);
        }

        /// <summary>EncodeField：符号化した値は Uri.UnescapeDataString で元に戻せる</summary>
        [TestCase("a,b\r\nc%d")]
        [TestCase("\u0085\u2028\u2029,%")]
        [TestCase("利用者,名前\n")]
        [Basis("設計：LogSanitizer.EncodeField の remarks（Uri.UnescapeDataString で元に戻せる）")]
        public void EncodeField_RoundTrips(string value)
        {
            string encoded = LogSanitizer.EncodeField(value);

            Assert.That(encoded, Does.Not.Contain(",").And.Not.Contain("\r").And.Not.Contain("\n"));
            Assert.That(Uri.UnescapeDataString(encoded), Is.EqualTo(value));
        }

        /// <summary>EncodeField(value, false)：% はそのまま、区切り・改行・制御文字は符号化する</summary>
        [TestCase("SQL%individual%static%-", ExpectedResult = "SQL%individual%static%-")]
        [TestCase("SQL%a,b%static%-", ExpectedResult = "SQL%a%2Cb%static%-")]
        [TestCase("SQL%a\r\nb%-", ExpectedResult = "SQL%a%0D%0Ab%-")]
        [TestCase("a\u2028b\tc", ExpectedResult = "a%E2%80%A8b%09c")]
        [TestCase("", ExpectedResult = "")]
        [TestCase(null, ExpectedResult = null)]
        [Basis("#856（% を区切りに使う ActionType の列は、% を残し、区切り・改行を無害化する）")]
        public string EncodeField_KeepPercent(string value)
        {
            return LogSanitizer.EncodeField(value, false);
        }

        /// <summary>EncodeField(value, true) は EncodeField(value) と同じ</summary>
        [TestCase("50%,a\nb")]
        [TestCase("user01")]
        [Basis("設計：LogSanitizer.EncodeField(value, encodePercent) の param（true は EncodeField(value) と同じ）")]
        public void EncodeField_EncodePercentTrue_SameAsDefault(string value)
        {
            Assert.That(LogSanitizer.EncodeField(value, true), Is.EqualTo(LogSanitizer.EncodeField(value)));
        }

        /// <summary>IndentContinuation：中の改行のあとに空白を足す（改行そのものは変えない）</summary>
        [TestCase("a\r\nb", ExpectedResult = "a\r\n b")]
        [TestCase("a\nb\nc", ExpectedResult = "a\n b\n c")]
        [TestCase("a\rb", ExpectedResult = "a\r b")]
        [TestCase("a\u0085b\u2028c\u2029d", ExpectedResult = "a\u0085 b\u2028 c\u2029 d")]
        [TestCase("a\vb\fc", ExpectedResult = "a\v b\f c")]
        [TestCase("a\r\n\r\nb", ExpectedResult = "a\r\n \r\n b")]
        [TestCase("a\r\n", ExpectedResult = "a\r\n ")]
        [TestCase("   at X.Y()\r\n   at X.Z()", ExpectedResult = "   at X.Y()\r\n    at X.Z()")]
        [Basis("#856（エラーの行の、続きの行の頭に空白を足す）")]
        [Basis("UAX #14 LB4・LB5（BK（VT・FF・U+2028・U+2029）・CR・LF・NL（U+0085）の後で必ず行を分ける）")]
        public string IndentContinuation_IndentsAfterBreaks(string value)
        {
            return LogSanitizer.IndentContinuation(value);
        }

        /// <summary>IndentContinuation：改行を含まない値は変えない（null・空も、そのまま）</summary>
        [TestCase("a,b", ExpectedResult = "a,b")]
        [TestCase("", ExpectedResult = "")]
        [TestCase(null, ExpectedResult = null)]
        [Basis("#856（改行を含まない値は変わらない）")]
        public string IndentContinuation_KeepsSingleLine(string value)
        {
            return LogSanitizer.IndentContinuation(value);
        }

        /// <summary>IndentContinuation：偽の行（[日時] で始まる）を差し込んでも、続きの行は空白で始まる</summary>
        [Test]
        [Basis("#856（続きの行が、本物の行と同じ形で始まらない）")]
        public void IndentContinuation_ForgedLineStartsWithSpace()
        {
            string forged = "msg\r\n[2026/12/28 00:00:00,000],[INFO ],[1],,admin,::1,----->,Page,btn";
            string[] lines = LogSanitizer.IndentContinuation(forged).Split(new string[] { "\r\n" }, StringSplitOptions.None);

            Assert.That(lines.Length, Is.EqualTo(2));
            Assert.That(lines[1], Does.StartWith(" ["));
        }
    }
}
