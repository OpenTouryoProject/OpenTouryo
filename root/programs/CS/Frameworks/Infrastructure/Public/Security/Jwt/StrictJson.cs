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
//* クラス名        ：StrictJson
//* クラス日本語名  ：JSON の文法（RFC 8259）の確かめ
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2027/01/02  玄人 幸道         新規作成（JOSE のヘッダ・JWK・JWT のクレームを、JSON の文法に合うときだけ読む。RFC 7515 10.12。#890）
//*  2027/01/02  玄人 幸道         ThrowIfInvalid を public にした（Framework の JwtAssertion の JWK の読み込みから使う。#890）
//**********************************************************************************

using System.Collections.Generic;

using Newtonsoft.Json;

namespace Touryo.Infrastructure.Public.Security.Jwt
{
    /// <summary>JSON の文法（RFC 8259）の確かめ</summary>
    /// <remarks>
    /// RFC 7515 10.12（RFC 7516 11 節・RFC 7519 11 節も引く）：JOSE の読み手は、JSON の文法（RFC 7159。後継は RFC 8259）に
    /// 合わない入力を丸ごと断らなければならない（MUST）。RFC 7519 7.2 の手順 10 も、JWT のクレームが完全に有効な JSON であることを求める。
    /// 部品が JSON を読む Newtonsoft.Json（JObject.Parse・JsonConvert.DeserializeObject）は、
    /// 一重引用符・引用符の無い名前・末尾のカンマ・コメントなどを受け、それを断る設定を持たない（#890）。
    /// そこで、Newtonsoft.Json に渡す前に、元の文字列を RFC 8259 の文法で確かめる。
    /// **文法だけを見る**：値の型（オブジェクトか）は、読む側が確かめる。重なる名前は文法に合う
    /// （RFC 8259 4 は SHOULD で、RFC 7515 10.12 は、断るか字句の上で最後の値を使うことを求める。Newtonsoft.Json は最後の値を使う）。
    /// 入れ子は、再帰を使わずに確かめる（深い入れ子でスタックをあふれさせない。深さの上限は、後で読む Newtonsoft.Json が持つ）。
    /// net48・net10.0 で同じ確かめにするため、System.Text.Json は使わない。
    /// </remarks>
    public static class StrictJson
    {
        /// <summary>文字列が、RFC 8259 の JSON の文法に合うか</summary>
        /// <param name="json">確かめる文字列（UTF-8 から戻したもの）</param>
        /// <returns>
        /// 文法に合えば true。null・空・空白だけの文字列、値の前後に空白（空白・タブ・LF・CR）のほかの文字がある文字列
        /// （BOM の U+FEFF を含む。RFC 8259 8.1）は false
        /// </returns>
        public static bool IsValid(string json)
        {
            if (json == null)
            {
                return false;
            }

            return new Scanner(json).ScanText();
        }

        /// <summary>文字列が JSON の文法に合わなければ、JsonReaderException を投げる</summary>
        /// <param name="json">確かめる文字列</param>
        /// <remarks>
        /// 部品の口は、JSON として読めない入力に Newtonsoft.Json の例外（JsonReaderException）を投げてきた。
        /// 文法に合わない入力も、同じ例外で断る（今まで読めていた寛容な入力だけが、新たに断られる。#890）。
        /// **null と、空白（空白・タブ・LF・CR）だけの文字列は、確かめずに通す**（Newtonsoft.Json の扱い（例外か null）を変えない）。
        /// Framework の口（JwtAssertion の JWK）からも使う。
        /// </remarks>
        public static void ThrowIfInvalid(string json)
        {
            if (json == null || StrictJson.IsOnlyWhitespace(json))
            {
                return;
            }

            if (!StrictJson.IsValid(json))
            {
                throw new JsonReaderException("The input does not conform to the JSON grammar (RFC 8259. RFC 7515 10.12).");
            }
        }

        /// <summary>JSON の空白（RFC 8259 2：空白・タブ・LF・CR）か</summary>
        /// <param name="c">文字</param>
        /// <returns>空白なら true</returns>
        private static bool IsWhitespace(char c)
        {
            return c == ' ' || c == '\t' || c == '\n' || c == '\r';
        }

        /// <summary>JSON の空白だけの文字列（空を含む）か</summary>
        /// <param name="s">文字列</param>
        /// <returns>空白だけなら true</returns>
        private static bool IsOnlyWhitespace(string s)
        {
            foreach (char c in s)
            {
                if (!StrictJson.IsWhitespace(c))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>文字列を、前から 1 度だけ読んで確かめる</summary>
        private sealed class Scanner
        {
            /// <summary>確かめる文字列</summary>
            private readonly string Text;

            /// <summary>読んでいる位置</summary>
            private int Pos;

            /// <summary>開いているオブジェクト（'{'）・配列（'['）</summary>
            private readonly Stack<char> Open = new Stack<char>();

            /// <summary>constructor</summary>
            /// <param name="text">確かめる文字列</param>
            public Scanner(string text)
            {
                this.Text = text;
                this.Pos = 0;
            }

            /// <summary>JSON-text = ws value ws（RFC 8259 2）</summary>
            /// <returns>文法に合えば true</returns>
            public bool ScanText()
            {
                // 値を 1 つ読む。オブジェクト・配列は、開いたものを Open に積み、閉じるまで読み続ける。
                while (true)
                {
                    // 値（value）
                    this.SkipWhitespace();
                    if (this.Pos >= this.Text.Length)
                    {
                        return false;
                    }

                    char c = this.Text[this.Pos];
                    if (c == '{')
                    {
                        this.Pos++;
                        this.SkipWhitespace();
                        if (this.Peek() == '}')
                        {
                            this.Pos++;
                        }
                        else
                        {
                            this.Open.Push('{');
                            if (!this.ScanMemberName())
                            {
                                return false;
                            }
                            continue; // メンバの値を読む
                        }
                    }
                    else if (c == '[')
                    {
                        this.Pos++;
                        this.SkipWhitespace();
                        if (this.Peek() == ']')
                        {
                            this.Pos++;
                        }
                        else
                        {
                            this.Open.Push('[');
                            continue; // 最初の要素を読む
                        }
                    }
                    else if (c == '"')
                    {
                        if (!this.ScanString())
                        {
                            return false;
                        }
                    }
                    else if (c == '-' || ('0' <= c && c <= '9'))
                    {
                        if (!this.ScanNumber())
                        {
                            return false;
                        }
                    }
                    else if (!this.ScanLiteral("true") && !this.ScanLiteral("false") && !this.ScanLiteral("null"))
                    {
                        return false;
                    }

                    // 値の後：区切り（,）か、閉じる（} ]）か、終わり
                    while (true)
                    {
                        this.SkipWhitespace();
                        if (this.Open.Count == 0)
                        {
                            // 値の後ろに、空白のほかの文字を続けない
                            return this.Pos == this.Text.Length;
                        }

                        char next = this.Peek();
                        char top = this.Open.Peek();
                        if (next == ',')
                        {
                            this.Pos++;
                            if (top == '{')
                            {
                                this.SkipWhitespace();
                                if (!this.ScanMemberName())
                                {
                                    return false;
                                }
                            }
                            break; // 次の値を読む（末尾のカンマは、値が無いので断られる）
                        }
                        else if ((top == '{' && next == '}') || (top == '[' && next == ']'))
                        {
                            this.Pos++;
                            this.Open.Pop();
                            // 閉じたものも値なので、続けて、その後を見る
                        }
                        else
                        {
                            return false;
                        }
                    }
                }
            }

            /// <summary>member の名前と、名前の区切り（string ws ':'）</summary>
            /// <returns>文法に合えば true（位置は ':' の後）</returns>
            private bool ScanMemberName()
            {
                // 名前は、二重引用符の文字列だけ（一重引用符・引用符の無い名前は断る）
                if (this.Peek() != '"' || !this.ScanString())
                {
                    return false;
                }

                this.SkipWhitespace();
                if (this.Peek() != ':')
                {
                    return false;
                }

                this.Pos++;
                return true;
            }

            /// <summary>string（RFC 8259 7）</summary>
            /// <returns>文法に合えば true（位置は閉じる '"' の後）</returns>
            private bool ScanString()
            {
                this.Pos++; // 開く '"'
                while (this.Pos < this.Text.Length)
                {
                    char c = this.Text[this.Pos++];
                    if (c == '"')
                    {
                        return true;
                    }
                    else if (c < 0x20)
                    {
                        // 制御文字（U+0000〜U+001F）は、エスケープしなければならない
                        return false;
                    }
                    else if (c == '\\')
                    {
                        if (this.Pos >= this.Text.Length)
                        {
                            return false;
                        }

                        char e = this.Text[this.Pos++];
                        if (e == 'u')
                        {
                            for (int i = 0; i < 4; i++)
                            {
                                if (this.Pos >= this.Text.Length || !Scanner.IsHexDigit(this.Text[this.Pos]))
                                {
                                    return false;
                                }
                                this.Pos++;
                            }
                        }
                        else if ("\"\\/bfnrt".IndexOf(e) < 0)
                        {
                            return false;
                        }
                    }
                }

                return false; // 閉じていない
            }

            /// <summary>number（RFC 8259 6）：[ minus ] int [ frac ] [ exp ]</summary>
            /// <returns>文法に合えば true</returns>
            private bool ScanNumber()
            {
                if (this.Peek() == '-')
                {
                    this.Pos++;
                }

                // int = zero / ( digit1-9 *DIGIT )（先頭の 0 の後に数字を続けない）
                if (this.Peek() == '0')
                {
                    this.Pos++;
                }
                else if (!this.ScanDigits())
                {
                    return false;
                }

                // frac = decimal-point 1*DIGIT
                if (this.Peek() == '.')
                {
                    this.Pos++;
                    if (!this.ScanDigits())
                    {
                        return false;
                    }
                }

                // exp = e [ minus / plus ] 1*DIGIT
                if (this.Peek() == 'e' || this.Peek() == 'E')
                {
                    this.Pos++;
                    if (this.Peek() == '+' || this.Peek() == '-')
                    {
                        this.Pos++;
                    }
                    if (!this.ScanDigits())
                    {
                        return false;
                    }
                }

                return true;
            }

            /// <summary>1*DIGIT</summary>
            /// <returns>数字が 1 つ以上あれば true</returns>
            private bool ScanDigits()
            {
                int start = this.Pos;
                while (this.Pos < this.Text.Length && '0' <= this.Text[this.Pos] && this.Text[this.Pos] <= '9')
                {
                    this.Pos++;
                }
                return this.Pos > start;
            }

            /// <summary>true・false・null（小文字だけ。RFC 8259 3）</summary>
            /// <param name="literal">リテラル</param>
            /// <returns>一致すれば true（位置はリテラルの後）</returns>
            private bool ScanLiteral(string literal)
            {
                if (this.Pos + literal.Length <= this.Text.Length
                    && string.CompareOrdinal(this.Text, this.Pos, literal, 0, literal.Length) == 0)
                {
                    this.Pos += literal.Length;
                    return true;
                }
                return false;
            }

            /// <summary>空白（RFC 8259 2）を読み飛ばす</summary>
            private void SkipWhitespace()
            {
                while (this.Pos < this.Text.Length && StrictJson.IsWhitespace(this.Text[this.Pos]))
                {
                    this.Pos++;
                }
            }

            /// <summary>今の位置の文字（終わりなら '\0'）</summary>
            /// <returns>文字</returns>
            private char Peek()
            {
                return this.Pos < this.Text.Length ? this.Text[this.Pos] : '\0';
            }

            /// <summary>16 進の数字か</summary>
            /// <param name="c">文字</param>
            /// <returns>16 進の数字なら true</returns>
            private static bool IsHexDigit(char c)
            {
                return ('0' <= c && c <= '9') || ('a' <= c && c <= 'f') || ('A' <= c && c <= 'F');
            }
        }
    }
}
