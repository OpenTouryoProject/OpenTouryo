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
//* クラス名        ：LogSanitizer
//* クラス日本語名  ：ログに出す値の衛生
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（汎用認証サイトから移した。#634 の E-3）
//*  2026/12/28  玄人 幸道         ログの行の列に書く値を符号化する EncodeField と、複数行の値の続きの行の頭に空白を足す
//*                                IndentContinuation を足した（ACCESS ログの偽造。CWE-117。#856）
//*  2026/12/29  玄人 幸道         % を符号化しない EncodeField(value, encodePercent) を足し（% を区切りに使う ActionType の列のため）、
//*                                IndentContinuation が VT・FF も改行として扱うようにした（#856）
//*  2026/12/29  玄人 幸道         行の最後の列に書く値を、, と % を残して 1 行に保つ EncodeTrailingField を足した（SQLTRACE ログ。#860）
//**********************************************************************************

using System.Globalization;
using System.Text;

namespace Touryo.Infrastructure.Public.Log
{
    /// <summary>ログに出す値の衛生</summary>
    /// <remarks>
    /// 相手から来た値をログに出すときに使う。
    ///
    /// | 口 | 出すもの | 使う場面 |
    /// |---|---|---|
    /// | Sanitize | 改行を落とし、長さを切った値 | エラー コードなど、値そのものを見たいもの |
    /// | Describe | 空か・長さだけ | state / nonce / トークンなど、値を出してはならないもの |
    /// | EncodeField | 区切り・改行・制御文字・% をパーセント符号化した値 | "," で区切った行の列に書く値（ACCESS ログの利用者の名前など。#856） |
    /// | EncodeTrailingField | 改行・制御文字（タブを除く）をパーセント符号化し、, と % を残した値 | 行の最後の列に書く、, を含みうる 1 行の値（SQLTRACE ログの SQL の情報。#860） |
    /// | IndentContinuation | 中の改行のあとに空白を足した値 | 行の後ろに複数行で続ける値（スタック トレース・Exception.ToString()。#856） |
    /// </remarks>
    public class LogSanitizer
    {
        /// <summary>空のときに出す文字列</summary>
        private const string Empty = "(empty)";

        /// <summary>切ったときに末尾に付ける文字列</summary>
        private const string Ellipsis = "...";

        /// <summary>Sanitize の既定の長さ</summary>
        public const int DefaultMaxLength = 64;

        /// <summary>ログに出してよい形にする（長さは既定の 64）</summary>
        /// <param name="value">相手から来た短い値</param>
        /// <returns>改行を落とし、長さを切った値（空なら "(empty)"）</returns>
        /// <remarks>自由に利用できる。</remarks>
        public static string Sanitize(string value)
        {
            return LogSanitizer.Sanitize(value, LogSanitizer.DefaultMaxLength);
        }

        /// <summary>ログに出してよい形にする</summary>
        /// <param name="value">相手から来た短い値</param>
        /// <param name="maxLength">残す長さ（これを超えたら切って "..." を付ける）</param>
        /// <returns>改行を落とし、長さを切った値（空なら "(empty)"）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// 改行（CR / LF）を空白にする。行を割られると、ログの 1 行 1 件が崩れ、
        /// 偽の行を差し込まれる（ログ インジェクション）。
        /// </remarks>
        public static string Sanitize(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value))
            {
                return LogSanitizer.Empty;
            }

            string ret = value.Replace('\r', ' ').Replace('\n', ' ');

            if (0 <= maxLength && maxLength < ret.Length)
            {
                ret = ret.Substring(0, maxLength) + LogSanitizer.Ellipsis;
            }

            return ret;
        }

        /// <summary>値そのものを出さずに、有無と長さだけを表す</summary>
        /// <param name="value">値</param>
        /// <returns>"(empty)" または "len=長さ"</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// 切り分けに要るのは「空か・長さが違うか」までで、値そのものではないものに使う
        /// （state / nonce / コード / トークンなど）。
        /// </remarks>
        public static string Describe(string value)
        {
            return string.IsNullOrEmpty(value) ? LogSanitizer.Empty : ("len=" + value.Length);
        }

        /// <summary>ログの行の列に書く値を、パーセント符号化する</summary>
        /// <param name="value">列に書く値（利用者の名前・送信元・ロール・スコープ・画面やアクションの名前・例外のメッセージなど）</param>
        /// <returns>符号化した値（null・空はそのまま返す）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// 基盤のクラスは、ACCESS ログの 1 行を、値を "," で区切って連ねて書く。
        /// 値に区切りや改行が入ると、列がずれるか、行が分かれる（ログの偽造。CWE-117。#856）。
        ///
        /// 次の文字を、UTF-8 のバイトごとに %XX（16 進の大文字）にする。ほかの文字は変えない。
        /// - %（元に戻せるように）
        /// - ,（列の区切り）
        /// - 制御文字（U+0000〜U+001F・U+007F〜U+009F。CR・LF・タブ・U+0085 を含む）
        /// - U+2028・U+2029（行の区切り・段落の区切り。ログを見る道具によっては、ここで行が分かれる）
        ///
        /// 符号化した値は、Uri.UnescapeDataString で元に戻せる（別の値が、ログの上で同じ形にならない）。
        /// 対象の文字を含まない値は、そのまま返す。
        /// Sanitize と違い、長さを切らず、空を "(empty)" にしない（列の値の形を変えないため）。
        /// </remarks>
        public static string EncodeField(string value)
        {
            return LogSanitizer.EncodeField(value, true);
        }

        /// <summary>ログの行の列に書く値を、パーセント符号化する（% を符号化するかを選ぶ版）</summary>
        /// <param name="value">列に書く値</param>
        /// <param name="encodePercent">% も %25 にするなら true（EncodeField(value) と同じ）。false なら % はそのまま</param>
        /// <returns>符号化した値（null・空はそのまま返す）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// false は、% を値の中の区切りに使う列（B 層の ACCESS ログの ActionType。"SQL%individual%static%-" の形）のための版である。
        /// ,・制御文字・U+2028・U+2029 は、true と同じく符号化する（列はずれず、行も分かれない）。
        /// ただし、元の値に在った "%2C" などと、符号化した文字を区別できず、Uri.UnescapeDataString で元に戻せるとは限らない（#856）。
        /// </remarks>
        public static string EncodeField(string value, bool encodePercent)
        {
            return LogSanitizer.Encode(value, encodePercent, true);
        }

        /// <summary>ログの行の最後の列に書く値を、1 行に保つ（, と % は残す）</summary>
        /// <param name="value">行の最後の列に書く値（SQLTRACE ログの SQL の情報など）</param>
        /// <returns>符号化した値（null・空はそのまま返す）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// 基盤のクラス（MyBaseDao）は、SQLTRACE ログの行の最後の列に、実行した SQL の文とパラメタの名前・値を書く。
        /// この列には、もともと , が入り（SQL の "SELECT a, b" やパラメタの区切り）、% も入る（"LIKE '%x%'"）。
        /// 行の最後の列なので、, があっても前の列はずれない。ただし、パラメタの値などに改行が入ると、行が分かれる（ログの偽造。CWE-117。#860）。
        ///
        /// 次の文字を、UTF-8 のバイトごとに %XX（16 進の大文字）にする。ほかの文字（, と % を含む）は変えない。
        /// - 制御文字（U+0000〜U+0008・U+000A〜U+001F・U+007F〜U+009F。CR・LF・VT・FF・U+0085 を含む）
        /// - U+2028・U+2029
        ///
        /// タブ（U+0009）は残す（行を分けず、SQL の字下げに使われる）。
        /// % を残すので、EncodeField(value, false) と同じく、Uri.UnescapeDataString で元に戻せるとは限らない。
        /// 対象の文字を含まない値は、そのまま返す。
        /// </remarks>
        public static string EncodeTrailingField(string value)
        {
            return LogSanitizer.Encode(value, false, false);
        }

        /// <summary>対象の文字を、UTF-8 のバイトごとに %XX にする</summary>
        /// <param name="value">値</param>
        /// <param name="encodePercent">% を符号化するか</param>
        /// <param name="encodeComma">, とタブを符号化するか</param>
        /// <returns>符号化した値（null・空はそのまま返す）</returns>
        private static string Encode(string value, bool encodePercent, bool encodeComma)
        {
            if (string.IsNullOrEmpty(value))
            {
                return value;
            }

            StringBuilder sb = null;

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];

                if (LogSanitizer.NeedsEncoding(c, encodePercent, encodeComma))
                {
                    if (sb == null)
                    {
                        sb = new StringBuilder(value.Length + 16);
                        sb.Append(value, 0, i);
                    }

                    // 対象の文字は、どれもサロゲートでない（1 文字で UTF-8 にできる）
                    foreach (byte b in Encoding.UTF8.GetBytes(new char[] { c }))
                    {
                        sb.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
                    }
                }
                else if (sb != null)
                {
                    sb.Append(c);
                }
            }

            return sb == null ? value : sb.ToString();
        }

        /// <summary>複数行の値の、続きの行の頭に空白を足す</summary>
        /// <param name="value">行の後ろに複数行で続ける値（スタック トレース・Exception.ToString() など）</param>
        /// <returns>中の改行のあとに空白を 1 つ足した値（null・空はそのまま返す）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// 基盤のクラスは、エラーの行の後ろに、スタック トレースや Exception.ToString() を、わざと複数行で続けて書く。
        /// その中には、例外のメッセージ（利用者の入力が入りうる）も入る。
        /// 中の改行のあとに空白を足し、続きの行が、本物の行（ログの書式の頭。[日時] など）と同じ形で始まらないようにする
        /// （ログの偽造。CWE-117。#856）。
        ///
        /// 改行は、CR LF・CR・LF・U+0085（NEL）・U+2028・U+2029 と、VT・FF とする（UAX #14 の LB4・LB5 で必ず行を分ける BK・CR・LF・NL）。
        /// 改行そのものは変えない（複数行のまま読める）。
        /// 改行を含まない値は、そのまま返す。
        /// </remarks>
        public static string IndentContinuation(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return value;
            }

            StringBuilder sb = null;

            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool isBreak = (c == '\r' || c == '\n' || c == '\u000B' || c == '\u000C'
                    || c == '\u0085' || c == '\u2028' || c == '\u2029');

                if (isBreak && sb == null)
                {
                    sb = new StringBuilder(value.Length + 32);
                    sb.Append(value, 0, i);
                }

                if (sb != null)
                {
                    sb.Append(c);
                }

                if (isBreak)
                {
                    if (c == '\r' && i + 1 < value.Length && value[i + 1] == '\n')
                    {
                        // CR LF は 1 つの改行
                        sb.Append('\n');
                        i++;
                    }

                    sb.Append(' ');
                }
            }

            return sb == null ? value : sb.ToString();
        }

        /// <summary>EncodeField・EncodeTrailingField が符号化する文字か</summary>
        /// <param name="c">文字</param>
        /// <param name="encodePercent">% を符号化するか</param>
        /// <param name="encodeComma">, とタブを符号化するか</param>
        /// <returns>符号化するなら true</returns>
        private static bool NeedsEncoding(char c, bool encodePercent, bool encodeComma)
        {
            if (!encodeComma && (c == ',' || c == '\t'))
            {
                return false;
            }

            return (encodePercent && c == '%') || c == ','
                || c <= '\u001F'
                || ('\u007F' <= c && c <= '\u009F')
                || c == '\u2028' || c == '\u2029';
        }
    }
}
