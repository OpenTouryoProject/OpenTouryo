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
//* クラス名        ：GetPasswordHashV3
//* クラス日本語名  ：Password Hashを取得するクラス（v3。秘密そのものに PBKDF2 をかける）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/18  玄人 幸道         新規作成（#830）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Touryo.Infrastructure.Public.Security.Pwd
{
    /// <summary>Password Hashを取得するクラス（v3。秘密そのものに PBKDF2 をかける。#830）</summary>
    /// <remarks>
    /// パスワード・2FA の回復コードのような、エントロピーの低い秘密を保管するための部品。
    /// **秘密そのものに PBKDF2（RFC 8018 5.2。HMAC-SHA256・384・512）をかける**ので、回数を増やせば総当たりに強くなる
    /// （OWASP ASVS 5.0.0 11.4.2 の「承認された、計算量の大きい KDF」）。
    /// GetPasswordHashV2 は、鍵無し版が自前のくり返しハッシュ、鍵付き版がパスワードに HMAC を 1 回かけるだけで、これに当たらない。
    ///
    /// 保管の文字列は PHC string format：<c>$pbkdf2-sha512$i=210000$&lt;ソルト&gt;$&lt;ハッシュ&gt;</c>
    /// （ソルトとハッシュは、= を付けない Base64）。方式・回数・ソルトを含むので、後から回数を上げても、前の値を照合できる。
    /// V2 の文字列は「$」で始まらないので、見分けられる（V3 の照合は、V2 の文字列を false にする）。
    /// passlib の pbkdf2_sha* とは、回数の書き方と Base64 の字が違い、同じ形ではない。
    ///
    /// 既定は、OWASP Password Storage Cheat Sheet の PBKDF2-HMAC-SHA512 の 210,000 回、ソルト 16 バイト。
    /// 作る口は、回数が 1,000 未満・ソルトが 16 バイト未満なら ArgumentOutOfRangeException（NIST SP 800-132 5.1・5.2）。
    /// 照合する口は、読めない保管値で例外を投げず false（-1）を返す。回数の下限は見ない（前の値を照合するため）。
    /// **回数の上限も見ない**（int の範囲まで受ける）。保管値は信頼できる側（自分の DB）の値として扱う。
    /// 保管値を外から受けうるなら（利用者が書き換えられる場所に置くなど）、照らす前に回数を確かめる（巨大な回数で導出が長くかかる）。
    /// </remarks>
    public static class GetPasswordHashV3
    {
        #region 定数

        /// <summary>既定のハッシュのアルゴリズム（PBKDF2-HMAC-SHA512）</summary>
        public static readonly HashAlgorithmName DefaultHashAlgorithm = HashAlgorithmName.SHA512;

        /// <summary>既定の回数（OWASP Password Storage Cheat Sheet の PBKDF2-HMAC-SHA512）</summary>
        public const int DefaultIterations = 210000;

        /// <summary>既定のソルトの長さ（バイト）</summary>
        public const int DefaultSaltLength = 16;

        /// <summary>作る口の回数の下限（NIST SP 800-132 5.2）</summary>
        public const int MinIterations = 1000;

        /// <summary>作る口のソルトの長さの下限（バイト。NIST SP 800-132 5.1 の 128 ビット）</summary>
        public const int MinSaltLength = 16;

        /// <summary>照合する口のソルトの長さの下限（バイト。net48 の Rfc2898DeriveBytes の下限に揃えた）</summary>
        private const int MinSaltLengthToVerify = 8;

        /// <summary>保管の文字列の形（PHC string format）</summary>
        private static readonly Regex PhcPattern = new Regex(
            @"\A\$(?<id>pbkdf2-sha(?:256|384|512))\$i=(?<i>[1-9][0-9]{0,9})\$(?<salt>[A-Za-z0-9+/]+)\$(?<hash>[A-Za-z0-9+/]+)\z",
            RegexOptions.CultureInvariant);

        #endregion

        #region Hash

        /// <summary>秘密をハッシュにする（既定：PBKDF2-HMAC-SHA512、210,000 回、ソルト 16 バイト）</summary>
        /// <param name="secret">string（パスワード・回復コードなど。UTF-8 にする）</param>
        /// <returns>保管の文字列（PHC string format）</returns>
        public static string GetSaltedPassword(string secret)
        {
            return GetPasswordHashV3.GetSaltedPassword(secret, DefaultHashAlgorithm, DefaultIterations, DefaultSaltLength);
        }

        /// <summary>秘密をハッシュにする（ソルトは暗号論的な乱数で作る）</summary>
        /// <param name="secret">string（パスワード・回復コードなど。UTF-8 にする）</param>
        /// <param name="hashAlgorithmName">HashAlgorithmName（SHA256・SHA384・SHA512 だけ。ほかは ArgumentException）</param>
        /// <param name="iterations">int（回数。1,000 未満は ArgumentOutOfRangeException）</param>
        /// <param name="saltLength">int（ソルトの長さ（バイト）。16 未満は ArgumentOutOfRangeException）</param>
        /// <returns>保管の文字列（PHC string format）</returns>
        public static string GetSaltedPassword(string secret,
            HashAlgorithmName hashAlgorithmName, int iterations, int saltLength)
        {
            if (saltLength < MinSaltLength)
            {
                throw new ArgumentOutOfRangeException(nameof(saltLength), saltLength,
                    string.Format("The salt must be at least {0} bytes.", MinSaltLength));
            }

            return GetPasswordHashV3.GetSaltedPassword(
                secret, hashAlgorithmName, iterations, GetPassword.RandomByte(saltLength));
        }

        /// <summary>秘密をハッシュにする（ソルトを外から渡す）</summary>
        /// <param name="secret">string（パスワード・回復コードなど。UTF-8 にする）</param>
        /// <param name="hashAlgorithmName">HashAlgorithmName（SHA256・SHA384・SHA512 だけ。ほかは ArgumentException）</param>
        /// <param name="iterations">int（回数。1,000 未満は ArgumentOutOfRangeException）</param>
        /// <param name="salt">byte[]（ソルト。16 バイト未満は ArgumentOutOfRangeException）</param>
        /// <returns>保管の文字列（PHC string format）</returns>
        /// <remarks>
        /// 1 つの秘密を複数の保管値と照らす用途（2FA の回復コードを、保管した最大 10 件と照らす）に向けた版。
        /// 利用者ごとに 1 つのソルトで作れば、IndexOfSaltedPassword は 1 回の導出で照らせる。
        /// **ソルトは、利用者（照らす単位）ごとに暗号論的な乱数で作り、使い回さない**（同じソルトの値どうしは、同じ秘密なら同じ文字列になる）。
        /// </remarks>
        public static string GetSaltedPassword(string secret,
            HashAlgorithmName hashAlgorithmName, int iterations, byte[] salt)
        {
            if (secret == null)
            {
                throw new ArgumentNullException(nameof(secret));
            }
            if (salt == null)
            {
                throw new ArgumentNullException(nameof(salt));
            }

            string id = GetPasswordHashV3.IdOf(hashAlgorithmName);
            if (id == null)
            {
                throw new ArgumentException("Only SHA256, SHA384 and SHA512 are supported.", nameof(hashAlgorithmName));
            }
            if (iterations < MinIterations)
            {
                throw new ArgumentOutOfRangeException(nameof(iterations), iterations,
                    string.Format("The iterations must be at least {0}.", MinIterations));
            }
            if (salt.Length < MinSaltLength)
            {
                throw new ArgumentOutOfRangeException(nameof(salt), salt.Length,
                    string.Format("The salt must be at least {0} bytes.", MinSaltLength));
            }

            byte[] hash = GetPasswordHashV3.Derive(
                Encoding.UTF8.GetBytes(secret), salt, iterations, hashAlgorithmName);

            return "$" + id
                + "$i=" + iterations.ToString(CultureInfo.InvariantCulture)
                + "$" + GetPasswordHashV3.ToB64(salt)
                + "$" + GetPasswordHashV3.ToB64(hash);
        }

        #endregion

        #region Verify

        /// <summary>秘密を保管値と照らす</summary>
        /// <param name="secret">string（利用者が入力した秘密）</param>
        /// <param name="saltedPassword">string（保管の文字列。GetSaltedPassword の戻り）</param>
        /// <returns>
        /// true：一致した。
        /// false：一致しない。保管値が読めない（形が違う・知らない方式・V2 の文字列・null）ときも false。
        /// </returns>
        /// <remarks>ハッシュは定数時間で比べる（FixedTimeComparer。#735）。</remarks>
        public static bool EqualSaltedPassword(string secret, string saltedPassword)
        {
            return GetPasswordHashV3.IndexOfSaltedPassword(secret, new string[] { saltedPassword }) == 0;
        }

        /// <summary>秘密を、複数の保管値と照らす</summary>
        /// <param name="secret">string（利用者が入力した秘密）</param>
        /// <param name="saltedPasswords">保管の文字列の並び（null・読めないものは飛ばす）</param>
        /// <returns>最初に一致した位置（0 から）。無ければ -1</returns>
        /// <remarks>
        /// 方式・回数・ソルトの組ごとに 1 回だけ導出する（2FA の回復コードなど。#830）。
        /// 利用者ごとに 1 つのソルト（GetSaltedPassword のソルトを渡す版）で作った値なら、件数によらず導出は 1 回で済む。
        /// ハッシュは定数時間で比べる（FixedTimeComparer）。
        /// </remarks>
        public static int IndexOfSaltedPassword(string secret, IEnumerable<string> saltedPasswords)
        {
            if (secret == null)
            {
                throw new ArgumentNullException(nameof(secret));
            }
            if (saltedPasswords == null)
            {
                throw new ArgumentNullException(nameof(saltedPasswords));
            }

            byte[] secretBytes = Encoding.UTF8.GetBytes(secret);
            Dictionary<string, byte[]> derived = new Dictionary<string, byte[]>(StringComparer.Ordinal);

            int index = 0;
            foreach (string saltedPassword in saltedPasswords)
            {
                HashAlgorithmName han;
                int iterations;
                byte[] salt;
                byte[] hash;

                if (GetPasswordHashV3.TryParse(saltedPassword, out han, out iterations, out salt, out hash))
                {
                    // 方式・回数・ソルトの組ごとに 1 回だけ導出する
                    string key = saltedPassword.Substring(0, saltedPassword.LastIndexOf('$'));
                    byte[] computed;
                    if (!derived.TryGetValue(key, out computed))
                    {
                        computed = GetPasswordHashV3.Derive(secretBytes, salt, iterations, han);
                        derived.Add(key, computed);
                    }

                    // 定数時間で比べる（#735）
                    if (FixedTimeComparer.AreEqual(computed, hash))
                    {
                        return index;
                    }
                }

                index++;
            }

            return -1;
        }

        #endregion

        #region private

        /// <summary>PHC の識別子（知らない方式は null）</summary>
        private static string IdOf(HashAlgorithmName han)
        {
            if (han == HashAlgorithmName.SHA256) return "pbkdf2-sha256";
            if (han == HashAlgorithmName.SHA384) return "pbkdf2-sha384";
            if (han == HashAlgorithmName.SHA512) return "pbkdf2-sha512";
            return null;
        }

        /// <summary>ハッシュの長さ（バイト。方式の出力の長さ）</summary>
        private static int LengthOf(HashAlgorithmName han)
        {
            if (han == HashAlgorithmName.SHA256) return 32;
            if (han == HashAlgorithmName.SHA384) return 48;
            return 64;
        }

        /// <summary>PBKDF2（RFC 8018 5.2）</summary>
        private static byte[] Derive(byte[] secret, byte[] salt, int iterations, HashAlgorithmName han)
        {
#if NETSTD
            return Rfc2898DeriveBytes.Pbkdf2(secret, salt, iterations, han, GetPasswordHashV3.LengthOf(han));
#else
            using (Rfc2898DeriveBytes kdf = new Rfc2898DeriveBytes(secret, salt, iterations, han))
            {
                return kdf.GetBytes(GetPasswordHashV3.LengthOf(han));
            }
#endif
        }

        /// <summary>保管の文字列を読む（読めなければ false）</summary>
        private static bool TryParse(string saltedPassword,
            out HashAlgorithmName han, out int iterations, out byte[] salt, out byte[] hash)
        {
            han = default(HashAlgorithmName);
            iterations = 0;
            salt = null;
            hash = null;

            if (saltedPassword == null)
            {
                return false;
            }

            Match m = PhcPattern.Match(saltedPassword);
            if (!m.Success)
            {
                return false;
            }

            switch (m.Groups["id"].Value)
            {
                case "pbkdf2-sha256": han = HashAlgorithmName.SHA256; break;
                case "pbkdf2-sha384": han = HashAlgorithmName.SHA384; break;
                default: han = HashAlgorithmName.SHA512; break;
            }

            if (!int.TryParse(m.Groups["i"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out iterations))
            {
                return false; // int を超える
            }

            salt = GetPasswordHashV3.FromB64(m.Groups["salt"].Value);
            hash = GetPasswordHashV3.FromB64(m.Groups["hash"].Value);

            return salt != null && salt.Length >= MinSaltLengthToVerify
                && hash != null && hash.Length == GetPasswordHashV3.LengthOf(han);
        }

        /// <summary>= を付けない Base64</summary>
        private static string ToB64(byte[] data)
        {
            return Convert.ToBase64String(data).TrimEnd('=');
        }

        /// <summary>= を付けない Base64 から戻す（長さが合わなければ null）</summary>
        private static byte[] FromB64(string b64)
        {
            switch (b64.Length % 4)
            {
                case 1: return null;
                case 2: b64 += "=="; break;
                case 3: b64 += "="; break;
            }

            try
            {
                byte[] data = Convert.FromBase64String(b64);

                // 余りのビットが 0 でない（同じ値に、別の文字列が当たる）ものは受けない
                return (GetPasswordHashV3.ToB64(data) == b64.TrimEnd('=')) ? data : null;
            }
            catch (FormatException)
            {
                return null;
            }
        }

        #endregion
    }
}
