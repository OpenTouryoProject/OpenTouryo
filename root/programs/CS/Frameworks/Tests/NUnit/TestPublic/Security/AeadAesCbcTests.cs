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
//* クラス名        ：AeadAesCbcTests
//* クラス日本語名  ：AeadAesCbc（AES-CBC ＋ HMAC の認証付き暗号）の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/01  玄人 幸道         新規作成（認証タグの比較。#735）
//*  2027/01/01  玄人 幸道         AL（AAD のビット数）の計算を足した（#887）
//**********************************************************************************

using System.Text;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security.Aead;

namespace TestPublic.Security
{
    /// <summary>AeadAesCbc（AES-CBC ＋ HMAC の認証付き暗号）の単体テスト</summary>
    /// <remarks>
    /// JWE を通した往復と、暗号文の改ざんは JweTypTests が確かめている。
    /// ここは、**認証タグそのもの**を変えたとき・null にしたときに、復号が null になることを確かめる（比べ方は FixedTimeComparer。#735）。
    /// </remarks>
    [TestFixture]
    public class AeadAesCbcTests
    {
        private static readonly byte[] Cek = new byte[32]
        {
            0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15,
            16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31
        };
        private static readonly byte[] Iv = new byte[16]
        {
            1, 3, 5, 7, 9, 11, 13, 15, 2, 4, 6, 8, 10, 12, 14, 16
        };
        private static readonly byte[] Aad = Encoding.ASCII.GetBytes("aad");
        private static readonly byte[] Plain = Encoding.UTF8.GetBytes("認証付き暗号のテスト");

        private static AeadResult Encrypt()
        {
            AeadA128CbcHS256 aead = new AeadA128CbcHS256(Cek, Iv, Aad);
            aead.Encrypt(Plain);
            return aead.Result;
        }

        private static byte[] Decrypt(AeadResult result)
        {
            return new AeadA128CbcHS256(Cek, Iv, Aad).Decrypt(result);
        }

        /// <summary>タグを変えなければ、元の平文に戻る</summary>
        [Test]
        [Basis("RFC 7518 5.2.2.2（AES_CBC_HMAC_SHA2 の復号。タグが一致すれば平文を返す）")]
        public void Decrypt_TagUnchanged_RoundTrip()
        {
            Assert.That(Decrypt(Encrypt()), Is.EqualTo(Plain));
        }

        /// <summary>タグの先頭・末尾を 1 ビット変えると、復号は null（平文を返さない）</summary>
        [TestCase(0)]
        [TestCase(-1)]
        [Basis("RFC 7518 5.2.2.2（タグが一致しなければ、入力を拒否する）")]
        public void Decrypt_TagTampered_Null(int index)
        {
            AeadResult result = Encrypt();
            int i = (index < 0) ? result.Tag.Length + index : index;
            result.Tag[i] ^= 0x01;

            Assert.That(Decrypt(result), Is.Null);
        }

        /// <summary>タグが null なら、復号は null（例外にしない。#735 で SequenceEqual の例外から変わった）</summary>
        [Test]
        [Basis("設計：Public/Security/ANALYSIS.md 9 節の 9（FixedTimeComparer で比べる。null は false。#735）")]
        public void Decrypt_NullTag_Null()
        {
            AeadResult result = Encrypt();
            result.Tag = null;

            Assert.That(Decrypt(result), Is.Null);
        }

        #region AL（AAD のビット数。#887）

        /// <summary>AeadAesCbc.ComputeAL（protected static）を呼ぶための派生クラス</summary>
        private sealed class AlProbe : AeadA128CbcHS256
        {
            public AlProbe() : base(Cek, Iv, Aad) { }

            public static byte[] Compute(long aadByteLength)
            {
                return AeadAesCbc.ComputeAL(aadByteLength);
            }
        }

        /// <summary>RFC 7516 付録 B.3 の例：AAD が 51 オクテットなら、AL は [0, 0, 0, 0, 0, 0, 1, 152]</summary>
        [Test]
        [Basis("RFC 7516 付録 B.3（AL の計算の例。AAD が 51 オクテット）")]
        public void AL_Rfc7516AppendixB3()
        {
            byte[] expected = new byte[] { 0, 0, 0, 0, 0, 0, 1, 152 };

            Assert.That(AlProbe.Compute(51), Is.EqualTo(expected));

            // コンストラクタが AAD から計算する値も同じ
            AeadA128CbcHS256 aead = new AeadA128CbcHS256(Cek, Iv, new byte[51]);
            Assert.That(aead.AL, Is.EqualTo(expected));
        }

        /// <summary>
        /// 256 MiB（2^28 バイト）以上の AAD でも、AL は AAD のビット数の 64 ビットのビッグ エンディアン（#887：int であふれていた）
        /// </summary>
        /// <remarks>大きな AAD を作らずに、長さだけを渡して確かめる。</remarks>
        [TestCase(0L, new byte[] { 0, 0, 0, 0, 0, 0, 0, 0 })]
        [TestCase((1L << 28) - 1, new byte[] { 0, 0, 0, 0, 0x7F, 0xFF, 0xFF, 0xF8 })]
        [TestCase(1L << 28, new byte[] { 0, 0, 0, 0, 0x80, 0, 0, 0 })]
        [TestCase(1L << 29, new byte[] { 0, 0, 0, 1, 0, 0, 0, 0 })]
        [TestCase(1L << 32, new byte[] { 0, 0, 0, 8, 0, 0, 0, 0 })]
        [TestCase((1L << 53) + 1, new byte[] { 1, 0, 0, 0, 0, 0, 0, 8 })]
        [TestCase((1L << 61) - 1, new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xF8 })]
        [Basis("RFC 7518 5.2.2.1（AL は AAD のビット数を表す 64 ビットの符号なしの整数。ビッグ エンディアン）")]
        public void AL_LargeAad_64BitBigEndian(long aadByteLength, byte[] expected)
        {
            Assert.That(AlProbe.Compute(aadByteLength), Is.EqualTo(expected));
        }

        /// <summary>負の長さと、ビット数が 64 ビットに収まらない長さ（2^61 バイト以上）は、例外で断る</summary>
        [TestCase(-1L)]
        [TestCase(1L << 61)]
        [TestCase(long.MaxValue)]
        [Basis("RFC 7518 5.2.2.1（AL は 64 ビットの符号なしの整数。収まらない長さは表せない）")]
        public void AL_OutOfRange_Throws(long aadByteLength)
        {
            Assert.That(() => AlProbe.Compute(aadByteLength), Throws.TypeOf<System.ArgumentOutOfRangeException>());
        }

        #endregion
    }
}
