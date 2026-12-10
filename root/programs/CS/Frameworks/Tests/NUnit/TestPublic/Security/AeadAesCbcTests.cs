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
    }
}
