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
//* クラス名        ：GetPasswordHashV3Tests
//* クラス日本語名  ：GetPasswordHashV3（秘密そのものに PBKDF2 をかけるハッシュ）の単体テスト
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/18  玄人 幸道         新規作成（#830）
//**********************************************************************************

using System;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

using NUnit.Framework;

using TestCommon;

using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Pwd;

namespace TestPublic.Security.Pwd
{
    /// <summary>GetPasswordHashV3（秘密そのものに PBKDF2 をかけるハッシュ）の単体テスト（#830）</summary>
    /// <remarks>
    /// 既定の回数（210,000）は 1 回で 0.5 秒ほどかかるので、多くのテストは下限の 1,000 回で回す。
    /// </remarks>
    [TestFixture]
    public class GetPasswordHashV3Tests
    {
        /// <summary>秘密</summary>
        private const string Raw = "p@ssw0rd 棟梁";

        /// <summary>テストで使う回数（作る口の下限）</summary>
        private const int Iter = GetPasswordHashV3.MinIterations;

        /// <summary>RFC 8018 5.2 のとおりに HMAC を回す、テストの中の PBKDF2（dkLen = hLen なので、ブロックは 1 つ）</summary>
        private static byte[] Pbkdf2(HMAC prf, byte[] salt, int iterations)
        {
            // U_1 = PRF(P, S || INT(1))
            byte[] block = new byte[salt.Length + 4];
            Buffer.BlockCopy(salt, 0, block, 0, salt.Length);
            block[block.Length - 1] = 1;

            byte[] u = prf.ComputeHash(block);
            byte[] t = (byte[])u.Clone();
            for (int j = 2; j <= iterations; j++)
            {
                // U_j = PRF(P, U_{j-1})、T = U_1 xor ... xor U_c
                u = prf.ComputeHash(u);
                for (int k = 0; k < t.Length; k++)
                {
                    t[k] ^= u[k];
                }
            }
            return t;
        }

        /// <summary>= を付けない Base64</summary>
        private static string B64(byte[] data)
        {
            return Convert.ToBase64String(data).TrimEnd('=');
        }

        #region 作る

        /// <summary>
        /// ソルトを渡して作った文字列は、PHC string format で、ハッシュは RFC 8018 5.2 の PBKDF2 と一致する
        /// （テストの中で HMAC を回した別の実装と突き合わせる）。
        /// </summary>
        [TestCase("SHA256", "pbkdf2-sha256")]
        [TestCase("SHA384", "pbkdf2-sha384")]
        [TestCase("SHA512", "pbkdf2-sha512")]
        [Basis("RFC 8018 5.2（PBKDF2 の定義）")]
        [Basis("別実装：テストの中で HMAC を回した PBKDF2 と一致")]
        [Basis("設計：GetPasswordHashV3 の remarks（保管の文字列は PHC string format。= を付けない Base64）")]
        public void GetSaltedPassword_MatchesPbkdf2(string hanName, string id)
        {
            HashAlgorithmName han = new HashAlgorithmName(hanName);
            byte[] salt = Encoding.ASCII.GetBytes("0123456789abcdef");
            byte[] secret = Encoding.UTF8.GetBytes(Raw);

            HMAC prf = (hanName == "SHA256") ? (HMAC)new HMACSHA256(secret)
                : (hanName == "SHA384") ? (HMAC)new HMACSHA384(secret) : new HMACSHA512(secret);
            byte[] expected;
            using (prf)
            {
                expected = Pbkdf2(prf, salt, Iter);
            }

            string salted = GetPasswordHashV3.GetSaltedPassword(Raw, han, Iter, salt);
            Assert.That(salted, Is.EqualTo("$" + id + "$i=1000$" + B64(salt) + "$" + B64(expected)));
            Assert.That(GetPasswordHashV3.EqualSaltedPassword(Raw, salted), Is.True);
        }

        /// <summary>既定は PBKDF2-HMAC-SHA512・210,000 回・ソルト 16 バイト。ソルトは作るたびに違う。</summary>
        [Test]
        [Basis("設計：GetPasswordHashV3 の remarks（既定は OWASP Password Storage Cheat Sheet の PBKDF2-HMAC-SHA512 の 210,000 回、ソルト 16 バイト）")]
        public void GetSaltedPassword_Default()
        {
            string a = GetPasswordHashV3.GetSaltedPassword(Raw);
            string[] parts = a.Split('$');
            Assert.That(parts.Length, Is.EqualTo(5));
            Assert.That(parts[1], Is.EqualTo("pbkdf2-sha512"));
            Assert.That(parts[2], Is.EqualTo("i=210000"));
            Assert.That(Convert.FromBase64String(parts[3] + "=="), Has.Length.EqualTo(16));
            Assert.That(Convert.FromBase64String(parts[4] + "=="), Has.Length.EqualTo(64));
            Assert.That(GetPasswordHashV3.EqualSaltedPassword(Raw, a), Is.True);

            string b = GetPasswordHashV3.GetSaltedPassword(Raw, HashAlgorithmName.SHA512, Iter, 16);
            string c = GetPasswordHashV3.GetSaltedPassword(Raw, HashAlgorithmName.SHA512, Iter, 16);
            Assert.That(b.Split('$')[3], Is.Not.EqualTo(c.Split('$')[3]), "ソルトは乱数");
            Assert.That(GetPasswordHashV3.GetSaltedPassword(Raw, HashAlgorithmName.SHA256, Iter, 32).Split('$')[3],
                Has.Length.EqualTo(43), "32 バイトのソルト");
        }

        /// <summary>作る口：回数 1,000 未満・ソルト 16 バイト未満は ArgumentOutOfRangeException、知らない方式は ArgumentException、null は ArgumentNullException。</summary>
        [Test]
        [Basis("NIST SP 800-132 5.1（ソルトは 128 ビット以上）・5.2（回数は 1,000 以上）")]
        [Basis("設計：GetPasswordHashV3 の remarks（SHA256・SHA384・SHA512 だけを受ける）")]
        public void GetSaltedPassword_Rejects()
        {
            byte[] salt16 = new byte[16];

            Assert.That(Assert.Throws<ArgumentOutOfRangeException>(() =>
                GetPasswordHashV3.GetSaltedPassword(Raw, HashAlgorithmName.SHA512, 999, salt16)).ParamName, Is.EqualTo("iterations"));
            Assert.That(Assert.Throws<ArgumentOutOfRangeException>(() =>
                GetPasswordHashV3.GetSaltedPassword(Raw, HashAlgorithmName.SHA512, Iter, new byte[15])).ParamName, Is.EqualTo("salt"));
            Assert.That(Assert.Throws<ArgumentOutOfRangeException>(() =>
                GetPasswordHashV3.GetSaltedPassword(Raw, HashAlgorithmName.SHA512, Iter, 15)).ParamName, Is.EqualTo("saltLength"));
            Assert.That(Assert.Throws<ArgumentException>(() =>
                GetPasswordHashV3.GetSaltedPassword(Raw, HashAlgorithmName.SHA1, Iter, salt16)).ParamName, Is.EqualTo("hashAlgorithmName"));
            Assert.Throws<ArgumentException>(() =>
                GetPasswordHashV3.GetSaltedPassword(Raw, HashAlgorithmName.MD5, Iter, salt16));
            Assert.Throws<ArgumentNullException>(() => GetPasswordHashV3.GetSaltedPassword(null));
            Assert.Throws<ArgumentNullException>(() =>
                GetPasswordHashV3.GetSaltedPassword(Raw, HashAlgorithmName.SHA512, Iter, (byte[])null));

            // 下限ちょうどは受ける
            Assert.That(GetPasswordHashV3.GetSaltedPassword(Raw, HashAlgorithmName.SHA512, 1000, new byte[16]), Does.StartWith("$pbkdf2-sha512$i=1000$"));
            // 空の秘密も受ける（秘密の決まりは利用者が決める）
            Assert.That(GetPasswordHashV3.EqualSaltedPassword("",
                GetPasswordHashV3.GetSaltedPassword("", HashAlgorithmName.SHA512, Iter, 16)), Is.True);
        }

        #endregion

        #region 照らす

        /// <summary>違う秘密・書き換えた保管値は一致しない。</summary>
        [Test]
        [Basis("設計：GetPasswordHashV3.EqualSaltedPassword の returns（一致しなければ false）")]
        public void EqualSaltedPassword_Mismatch()
        {
            string salted = GetPasswordHashV3.GetSaltedPassword(Raw, HashAlgorithmName.SHA256, Iter, 16);
            Assert.That(GetPasswordHashV3.EqualSaltedPassword(Raw + "x", salted), Is.False);
            Assert.That(GetPasswordHashV3.EqualSaltedPassword("P@ssw0rd 棟梁", salted), Is.False);

            string[] p = salted.Split('$');
            Assert.That(GetPasswordHashV3.EqualSaltedPassword(Raw, "$pbkdf2-sha256$i=1001$" + p[3] + "$" + p[4]), Is.False, "回数");
            Assert.That(GetPasswordHashV3.EqualSaltedPassword(Raw,
                "$pbkdf2-sha256$i=1000$" + B64(new byte[16]) + "$" + p[4]), Is.False, "ソルト");
            byte[] h = Convert.FromBase64String(p[4] + "=");
            h[0] ^= 1;
            Assert.That(GetPasswordHashV3.EqualSaltedPassword(Raw, "$pbkdf2-sha256$i=1000$" + p[3] + "$" + B64(h)), Is.False, "ハッシュ");
        }

        /// <summary>照らす口は、読めない保管値で例外を投げず false。回数の下限は見ない（1,000 未満で作った値も照らせる）。</summary>
        [Test]
        [Basis("設計：GetPasswordHashV3 の remarks（照合する口は、読めない保管値で false。回数の下限は見ない）")]
        public void EqualSaltedPassword_Malformed_False()
        {
            string salted = GetPasswordHashV3.GetSaltedPassword(Raw, HashAlgorithmName.SHA512, Iter, 16);
            string[] p = salted.Split('$');
            string s = p[3], hh = p[4];

            string[] bad = new string[]
            {
                null, "", "$", salted + "$", "$" + salted, salted.Substring(1),
                "$pbkdf2-sha1$i=1000$" + s + "$" + hh,            // 知らない方式
                "$pbkdf2-SHA512$i=1000$" + s + "$" + hh,          // 大文字
                "$pbkdf2-sha512$1000$" + s + "$" + hh,            // i= が無い
                "$pbkdf2-sha512$i=0$" + s + "$" + hh,             // 0
                "$pbkdf2-sha512$i=01000$" + s + "$" + hh,         // 前の 0
                "$pbkdf2-sha512$i=-1000$" + s + "$" + hh,         // 負
                "$pbkdf2-sha512$i=9999999999$" + s + "$" + hh,    // int を超える
                "$pbkdf2-sha512$i=1000$" + s + "=$" + hh,         // = を付けた
                "$pbkdf2-sha512$i=1000$" + s + "$" + hh + "==",
                "$pbkdf2-sha512$i=1000$" + s.Replace('+', '-') .Replace('/', '_') + "A-$" + hh,  // base64url の字
                "$pbkdf2-sha512$i=1000$" + B64(new byte[7]) + "$" + hh,   // ソルトが 8 バイト未満
                "$pbkdf2-sha512$i=1000$" + s + "$" + hh.Substring(0, hh.Length - 4),  // ハッシュの長さ
                "$pbkdf2-sha256$i=1000$" + s + "$" + hh,          // 方式とハッシュの長さが合わない
                "$pbkdf2-sha512$i=1000$" + s + "$" + hh.Substring(0, hh.Length - 1) + "B",  // 余りのビットが 0 でない
                " " + salted, salted + "\n",
            };
            foreach (string b in bad)
            {
                Assert.That(GetPasswordHashV3.EqualSaltedPassword(Raw, b), Is.False, b ?? "null");
            }

            // 回数の下限は見ない（ほかの実装・前の設定で作った値）
            byte[] salt = Encoding.ASCII.GetBytes("0123456789abcdef");
            byte[] expected;
            using (HMACSHA512 prf = new HMACSHA512(Encoding.UTF8.GetBytes(Raw)))
            {
                expected = Pbkdf2(prf, salt, 1);
            }
            Assert.That(GetPasswordHashV3.EqualSaltedPassword(Raw, "$pbkdf2-sha512$i=1$" + B64(salt) + "$" + B64(expected)), Is.True);

            // ソルトは 8 バイトちょうどまで受ける（照らす口の下限。7 バイトは上の bad で false）
            byte[] salt8 = Encoding.ASCII.GetBytes("01234567");
            using (HMACSHA384 prf = new HMACSHA384(Encoding.UTF8.GetBytes(Raw)))
            {
                expected = Pbkdf2(prf, salt8, 1000);
            }
            Assert.That(GetPasswordHashV3.EqualSaltedPassword(Raw, "$pbkdf2-sha384$i=1000$" + B64(salt8) + "$" + B64(expected)), Is.True);

            Assert.Throws<ArgumentNullException>(() => GetPasswordHashV3.EqualSaltedPassword(null, salted));
        }

        /// <summary>V2 の文字列は、V3 では照合しない（false。形で見分ける）。</summary>
        [Test]
        [Basis("設計：GetPasswordHashV3 の remarks（V2 の文字列は「$」で始まらないので見分けられる。V3 の照合は false）")]
        public void EqualSaltedPassword_V2String_False()
        {
            Assert.That(GetPasswordHashV3.EqualSaltedPassword(Raw,
                GetPasswordHashV2.GetSaltedPassword(Raw, EnumHashAlgorithm.SHA512, 16, 1000)), Is.False);
            Assert.That(GetPasswordHashV3.EqualSaltedPassword(Raw,
                GetPasswordHashV2.GetSaltedPassword(Raw, EnumKeyedHashAlgorithm.HMACSHA512, "key", 16, 1000)), Is.False);
        }

        #endregion

        #region まとめて照らす

        /// <summary>IndexOfSaltedPassword：最初に一致した位置。無ければ -1。null・読めない値は飛ばす。</summary>
        [Test]
        [Basis("設計：GetPasswordHashV3.IndexOfSaltedPassword の returns（最初に一致した位置。無ければ -1。null・読めないものは飛ばす）")]
        [Basis("#830")]
        public void IndexOfSaltedPassword_Position()
        {
            byte[] salt = GetPassword.RandomByte(16);
            string[] stored = new string[]
            {
                null,
                "not a hash",
                GetPasswordHashV3.GetSaltedPassword("code-1", HashAlgorithmName.SHA512, Iter, salt),
                GetPasswordHashV3.GetSaltedPassword("code-2", HashAlgorithmName.SHA512, Iter, salt),
                GetPasswordHashV3.GetSaltedPassword("code-3", HashAlgorithmName.SHA256, Iter, 16),   // 別の方式・ソルト
                GetPasswordHashV3.GetSaltedPassword("code-2", HashAlgorithmName.SHA512, Iter, salt), // 重ね
            };

            Assert.That(GetPasswordHashV3.IndexOfSaltedPassword("code-1", stored), Is.EqualTo(2));
            Assert.That(GetPasswordHashV3.IndexOfSaltedPassword("code-2", stored), Is.EqualTo(3), "最初に一致した位置");
            Assert.That(GetPasswordHashV3.IndexOfSaltedPassword("code-3", stored), Is.EqualTo(4));
            Assert.That(GetPasswordHashV3.IndexOfSaltedPassword("code-4", stored), Is.EqualTo(-1));
            Assert.That(GetPasswordHashV3.IndexOfSaltedPassword("code-1", new string[0]), Is.EqualTo(-1));

            Assert.Throws<ArgumentNullException>(() => GetPasswordHashV3.IndexOfSaltedPassword("code-1", null));
            Assert.Throws<ArgumentNullException>(() => GetPasswordHashV3.IndexOfSaltedPassword(null, stored));
        }

        /// <summary>
        /// IndexOfSaltedPassword：同じ方式・回数・ソルトの値は、件数によらず 1 回だけ導出する（10 件でも、1 件と同じほどの時間）。
        /// </summary>
        /// <remarks>
        /// 導出の回数を数える口は無いので、時間で見る。揺れを抑えるため、それぞれ 3 回測って最も速いものを比べ、
        /// 10 件それぞれを導出したとき（10 倍）に比べて、十分に広い幅（4 倍未満）で判定する。
        /// 導出が 2〜3 回に増える後退は、この幅では捕まえられない。
        /// </remarks>
        [Test]
        [Basis("設計：GetPasswordHashV3.IndexOfSaltedPassword の remarks（方式・回数・ソルトの組ごとに 1 回だけ導出する）")]
        [Basis("#830")]
        public void IndexOfSaltedPassword_DerivesOncePerSalt()
        {
            const int iterations = 100000;
            byte[] salt = GetPassword.RandomByte(16);
            string[] stored = new string[10];
            for (int i = 0; i < stored.Length; i++)
            {
                stored[i] = GetPasswordHashV3.GetSaltedPassword("code-" + i, HashAlgorithmName.SHA512, iterations, salt);
            }

            // 温める
            GetPasswordHashV3.EqualSaltedPassword("x", stored[0]);

            double one = double.MaxValue;
            double ten = double.MaxValue;
            for (int n = 0; n < 3; n++)
            {
                Stopwatch sw = Stopwatch.StartNew();
                Assert.That(GetPasswordHashV3.EqualSaltedPassword("x", stored[0]), Is.False);
                one = Math.Min(one, sw.Elapsed.TotalMilliseconds);

                sw = Stopwatch.StartNew();
                Assert.That(GetPasswordHashV3.IndexOfSaltedPassword("x", stored), Is.EqualTo(-1));
                ten = Math.Min(ten, sw.Elapsed.TotalMilliseconds);
            }

            Assert.That(ten, Is.LessThan(one * 4), string.Format("1 件：{0:F0} ms、10 件：{1:F0} ms", one, ten));
        }

        #endregion
    }
}
