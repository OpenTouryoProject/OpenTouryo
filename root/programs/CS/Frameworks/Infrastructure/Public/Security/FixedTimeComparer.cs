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
//* クラス名        ：FixedTimeComparer
//* クラス日本語名  ：定数時間の比較
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/11/30  玄人 幸道         新規作成（MAC・ハッシュを、値によらない時間で比べる。#735）
//**********************************************************************************

using System.Runtime.CompilerServices;

#if NETSTD
using System.Security.Cryptography;
#endif

namespace Touryo.Infrastructure.Public.Security
{
    /// <summary>定数時間の比較</summary>
    /// <remarks>
    /// **MAC・署名の値・パスワードのハッシュなど、秘密に由来する値は、これで比べる。**
    /// `==`・`SequenceEqual` は、一致しない位置が見つかった時点で打ち切るので、
    /// 比べる時間が「先頭から何バイト一致したか」で変わり、正しい値を 1 バイトずつ当てる手がかりになりうる（#735）。
    ///
    /// - **長さが違えば、すぐ false**（長さは秘密にしない。MAC・ハッシュは長さが決まっている）
    /// - **null は、どちらか一方でも false**（両方 null でも false）
    /// - net10.0 は `CryptographicOperations.FixedTimeEquals`、net48 は同じことをする自前の実装（全バイトの差を畳み込み、途中で打ち切らない）
    /// - 名前を `Equals` にしないのは、継承した `object.Equals(object, object)` が同じ名前で並ぶため。
    ///   引数の型が byte[] でも string でもない（object の変数など）と、黙ってそちらに結び付き、**定数時間でない、別の意味の比較**になる
    /// </remarks>
    public static class FixedTimeComparer
    {
        /// <summary>バイト列を、定数時間で比べる</summary>
        /// <param name="left">byte[]</param>
        /// <param name="right">byte[]</param>
        /// <returns>
        /// true：長さと全バイトが一致した。
        /// false：一致しない（どちらかが null、または長さが違う場合を含む）。
        /// </returns>
        /// <remarks>自由に利用できる。</remarks>
        public static bool AreEqual(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

#if NETSTD
            return CryptographicOperations.FixedTimeEquals(left, right);
#else
            return FixedTimeComparer.FixedTimeEqualsCore(left, right);
#endif
        }

        /// <summary>文字列を、定数時間で比べる（序数。大文字小文字を区別する）</summary>
        /// <param name="left">string</param>
        /// <param name="right">string</param>
        /// <returns>
        /// true：長さと全文字が一致した（`string.Equals(left, right, StringComparison.Ordinal)` と同じ結果）。
        /// false：一致しない（どちらかが null、または長さが違う場合を含む）。
        /// </returns>
        /// <remarks>
        /// 自由に利用できる。
        /// Base64 などに符号化した MAC・ハッシュを、文字列のまま比べるときに使う。
        /// </remarks>
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
        public static bool AreEqual(string left, string right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            int diff = 0;
            for (int i = 0; i < left.Length; i++)
            {
                diff |= left[i] ^ right[i];
            }

            return diff == 0;
        }

#if !NETSTD
        /// <summary>net48 の FixedTimeEquals の代わり（長さは呼び出し側で揃えてある）</summary>
        /// <param name="left">byte[]</param>
        /// <param name="right">byte[]</param>
        /// <returns>一致すれば true</returns>
        /// <remarks>
        /// 最適化で途中の打ち切りに書き換えられないよう、インライン化と最適化をさせない
        /// （.NET の CryptographicOperations.FixedTimeEquals と同じ指定）。
        /// </remarks>
        [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
        private static bool FixedTimeEqualsCore(byte[] left, byte[] right)
        {
            int diff = 0;
            for (int i = 0; i < left.Length; i++)
            {
                diff |= left[i] ^ right[i];
            }

            return diff == 0;
        }
#endif
    }
}
