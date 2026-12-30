//**********************************************************************************
//* Copyright (C) 2007,2016 Hitachi Solutions,Ltd.
//**********************************************************************************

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
//* クラス名        ：GetPasswordHashV1（旧 GetKeyedHashクラスの実装を内包）
//* クラス日本語名  ：Password Hashを取得するクラス（v1
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2013/02/15  西野 大介         新規作成
//*  2014/03/13  西野 大介         devps(1703):Createメソッドを使用してcryptoオブジェクトを作成します。
//*  2014/03/13  西野 大介         devps(1725):暗号クラスの使用終了時にデータをクリアする。
//*  2017/01/10  西野 大介         Stretch回数とsaltのpublic property procedureを追加
//*  2017/01/10  西野 大介         HMAC(HMACMD5、HMACRIPEMD160、HMACSHA256、HMACSHA384、HMACSHA512)を追加
//*  2017/01/10  西野 大介         全てHMACSHA1になる問題があったため、KeyedHashAlgorithm生成方法を変更。
//*  2017/01/10  西野 大介         GetSaltedPasswordとEqualSaltedPasswordを追加。
//*  2017/09/08  西野 大介         名前空間の移動（ ---> Security ）
//*  2018/03/28  西野 大介         .NET Standard対応で、HMACRIPEMD160, MACTripleDESのサポート無し。
//*  2018/10/31  西野 大介         クラスの再編（GetKeyedHash -> GetKeyedHash, GetPasswordHashVn, MsgAuthCode）
//*  2026/10/19  玄人 幸道         キー付き版の GetSaltedPassword に、ストレッチのかかり方を remarks で書いた
//*  2026/11/30  玄人 幸道         EqualSaltedPassword のハッシュの比較を、定数時間（FixedTimeComparer）にした（#735）
//*  2026/12/29  玄人 幸道         セキュリティの規則のアナライザ（AnalysisModeSecurity=All）の警告を、理由を書いて抑えた（#862）
//**********************************************************************************

using System;
using System.Security.Cryptography;

using Org.BouncyCastle.Crypto.Macs;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Engines;

using Touryo.Infrastructure.Public.Str;

namespace Touryo.Infrastructure.Public.Security.Pwd
{
    /// <summary>Password Hashを取得するクラス（v1</summary>
    [Obsolete("GetPasswordHashV1 is deprecated, please use GetPasswordHashV2 instead.")]
    public class GetPasswordHashV1
    {
        #region mem & prop

        /// <summary>salt</summary>
        private static string _salt = "Touryo.Infrastructure.Public.Util.GetKeyedHash.Salt";

        /// <summary>salt</summary>
        public static string Salt
        {
            get { return GetPasswordHashV1._salt; }
            set { GetPasswordHashV1._salt = value; }
        }

        /// <summary>Stretch回数</summary>
        private static int _stretchCount = 0;

        /// <summary>Stretch回数</summary>
        public static int StretchCount
        {
            get { return GetPasswordHashV1._stretchCount; }
            set { GetPasswordHashV1._stretchCount = value; }
        }

        #endregion
       
        #region GetHash

        /// <summary>
        /// Password entered by the userをDB保存する際、
        /// Salted and hashed passwordとして保存する必要がある。
        /// </summary>
        /// <param name="rawPassword">>Password entered by the user.</param>
        /// <param name="eha">Hashアルゴリズム列挙型</param>
        /// <param name="saltLength">saltの文字列長</param>
        /// <returns>Salted and hashed password.</returns>
        /// <see ref="http://www.atmarkit.co.jp/ait/articles/1110/06/news154_2.html"/>
        public static string GetSaltedPassword(string rawPassword, EnumHashAlgorithm eha, int saltLength)
        {
            // overloadへ
            return GetPasswordHashV1.GetSaltedPassword(rawPassword, eha, saltLength, 1);
        }

        /// <summary>
        /// Password entered by the userをDB保存する際、
        /// Salted and hashed passwordとして保存する必要がある。
        /// </summary>
        /// <param name="rawPassword">>Password entered by the user.</param>
        /// <param name="eha">Hashアルゴリズム列挙型</param>
        /// <param name="saltLength">saltの文字列長</param>
        /// <param name="stretchCount">Stretch回数</param>
        /// <returns>Salted and hashed password.</returns>
        public static string GetSaltedPassword(string rawPassword, EnumHashAlgorithm eha, int saltLength, int stretchCount)
        {
            // ランダムsalt文字列を生成（区切り記号は含まなくても良い）
            string salt = GetPassword.Generate(saltLength, 0); //Membership.GeneratePassword(saltLength, 0);

            // Salted and hashed password（文字列）を生成して返す。
            return
                CustomEncode.ToBase64String(CustomEncode.StringToByte(salt, CustomEncode.UTF_8))
                + "." + CustomEncode.ToBase64String(CustomEncode.StringToByte(stretchCount.ToString(), CustomEncode.UTF_8))
                + "." + CustomEncode.ToBase64String(CustomEncode.StringToByte(GetHash.GetHashString(salt + rawPassword, eha, stretchCount), CustomEncode.UTF_8));
        }

        /// <summary>パスワードを比較して認証する。</summary>
        /// <param name="rawPassword">Password entered by the user.</param>
        /// <param name="saltedPassword">Salted and hashed password.</param>
        /// <param name="eha">Hashアルゴリズム列挙型</param>
        /// <returns>
        /// true：パスワードは一致した。
        /// false：パスワードは一致しない。
        /// </returns>
        public static bool EqualSaltedPassword(string rawPassword, string saltedPassword, EnumHashAlgorithm eha)
        {
            // salt部分を取得
            string[] temp = saltedPassword.Split('.');
            string salt = CustomEncode.ByteToString(CustomEncode.FromBase64String(temp[0]), CustomEncode.UTF_8);
            int stretchCount = int.Parse(CustomEncode.ByteToString(CustomEncode.FromBase64String(temp[1]), CustomEncode.UTF_8));
            string hashedPassword = CustomEncode.ByteToString(CustomEncode.FromBase64String(temp[2]), CustomEncode.UTF_8);

            // 引数のsaltedPasswordと、rawPasswordから自作したsaltedPasswordを比較
            // 定数時間で比べる（#735）
            if (FixedTimeComparer.AreEqual(hashedPassword, GetHash.GetHashString(salt + rawPassword, eha, stretchCount)))
            {
                // 一致した。
                return true;
            }
            else
            {
                // 一致しなかった。
                return false;
            }
        }

        #endregion

        #region GetKeyedHash

        /// <summary>
        /// Password entered by the userをDB保存する際、
        /// Salted and hashed passwordとして保存する必要がある。
        /// </summary>
        /// <param name="rawPassword">Password entered by the user.</param>
        /// <param name="ekha">Hashアルゴリズム列挙型</param>
        /// <param name="key">キー（システム共通）</param>
        /// <param name="saltLength">saltの文字列長</param>
        /// <remarks>
        /// **キー付き版のストレッチ（stretchCount）は、HMAC の鍵（key と salt から PBKDF2 で導出）にだけかかる。**
        /// パスワードには HMAC が 1 回かかるだけで、また key は結果の文字列に含まれる。
        /// このため stretchCount を増やしても、パスワードの総当たりに対する耐性は上がらない。
        /// 総当たりへの耐性が要るなら、キー無し版（EnumHashAlgorithm を受ける GetSaltedPassword）で stretchCount を指定する。
        /// </remarks>
        /// <returns>Salted and hashed password.</returns>
        /// <see ref="http://www.atmarkit.co.jp/ait/articles/1110/06/news154_2.html"/>
        public static string GetSaltedPassword(string rawPassword, EnumKeyedHashAlgorithm ekha, string key, int saltLength)
        {
            // overloadへ
            return GetPasswordHashV1.GetSaltedPassword(rawPassword, ekha, key, saltLength, 1);
        }

        /// <summary>
        /// Password entered by the userをDB保存する際、
        /// Salted and hashed passwordとして保存する必要がある。
        /// </summary>
        /// <param name="rawPassword">Password entered by the user.</param>
        /// <param name="ekha">Hashアルゴリズム列挙型</param>
        /// <param name="key">キー</param>
        /// <param name="saltLength">saltの文字列長</param>
        /// <param name="stretchCount">Stretch回数</param>
        /// <remarks>
        /// **キー付き版のストレッチ（stretchCount）は、HMAC の鍵（key と salt から PBKDF2 で導出）にだけかかる。**
        /// パスワードには HMAC が 1 回かかるだけで、また key は結果の文字列に含まれる。
        /// このため stretchCount を増やしても、パスワードの総当たりに対する耐性は上がらない。
        /// 総当たりへの耐性が要るなら、キー無し版（EnumHashAlgorithm を受ける GetSaltedPassword）で stretchCount を指定する。
        /// </remarks>
        /// <returns>Salted and hashed password.</returns>
        public static string GetSaltedPassword(string rawPassword, EnumKeyedHashAlgorithm ekha, string key, int saltLength, int stretchCount)
        {
            // ランダムsalt文字列を生成（区切り記号は含まなくても良い）
            string salt = GetPassword.Generate(saltLength, 0); //Membership.GeneratePassword(saltLength, 0);
            byte[] saltByte = CustomEncode.StringToByte(salt, CustomEncode.UTF_8);

            // Salted and hashed password（文字列）を生成して返す。
            return
                CustomEncode.ToBase64String(CustomEncode.StringToByte(key, CustomEncode.UTF_8))
                + "." + CustomEncode.ToBase64String(saltByte)
                + "." + CustomEncode.ToBase64String(CustomEncode.StringToByte(stretchCount.ToString(), CustomEncode.UTF_8))
                + "." + CustomEncode.ToBase64String(CustomEncode.StringToByte(
                    GetPasswordHashV1.GetKeyedHashString(salt + rawPassword, ekha, key, saltByte, stretchCount), CustomEncode.UTF_8));
        }

        /// <summary>パスワードを比較して認証する。</summary>
        /// <param name="rawPassword">Password entered by the user.</param>
        /// <param name="saltedPassword">Salted and hashed password.</param>
        /// <param name="ekha">Hashアルゴリズム列挙型</param>
        /// <param name="han">Hashアルゴリズム名（Stretching用）</param>
        /// <returns>
        /// true：パスワードは一致した。
        /// false：パスワードは一致しない。
        /// </returns>
        public static bool EqualSaltedPassword(string rawPassword, string saltedPassword, EnumKeyedHashAlgorithm ekha, HashAlgorithmName han)
        {
            // salt部分を取得
            string[] temp = saltedPassword.Split('.');
            string key = CustomEncode.ByteToString(CustomEncode.FromBase64String(temp[0]), CustomEncode.UTF_8);
            byte[] saltByte = CustomEncode.FromBase64String(temp[1]);
            string salt = CustomEncode.ByteToString(saltByte, CustomEncode.UTF_8);
            int stretchCount = int.Parse(CustomEncode.ByteToString(CustomEncode.FromBase64String(temp[2]), CustomEncode.UTF_8));
            string hashedPassword = CustomEncode.ByteToString(CustomEncode.FromBase64String(temp[3]), CustomEncode.UTF_8);

            // 引数のsaltedPasswordと、rawPasswordから自作したsaltedPasswordを比較
            // 定数時間で比べる（#735）
            if (FixedTimeComparer.AreEqual(hashedPassword, GetPasswordHashV1.GetKeyedHashString(salt + rawPassword, ekha, key, saltByte, stretchCount, han)))
            {
                // 一致した。
                return true;
            }
            else
            {
                // 一致しなかった。
                return false;
            }
        }

        #region Lib

        #region String

        /// <summary>文字列のHash値を計算して返す。</summary>
        /// <param name="ss">文字列</param>
        /// <param name="ekha">Keyed Hashアルゴリズム列挙型</param>
        /// <param name="password">使用するパスワード</param>
        /// <returns>Hash値（文字列）</returns>
        private static string GetKeyedHashString(string ss, EnumKeyedHashAlgorithm ekha, string password)
        {
            return GetPasswordHashV1.GetKeyedHashString(
                ss, ekha, password, CustomEncode.StringToByte(GetPasswordHashV1._salt, CustomEncode.UTF_8), GetPasswordHashV1.StretchCount);
        }

        /// <summary>文字列のHash値を計算して返す。</summary>
        /// <param name="ss">文字列</param>
        /// <param name="ekha">Keyed Hashアルゴリズム列挙型</param>
        /// <param name="password">使用するパスワード</param>
        /// <param name="salt">salt</param>
        /// <returns>Hash値（文字列）</returns>
        private static string GetKeyedHashString(string ss, EnumKeyedHashAlgorithm ekha, string password, byte[] salt)
        {
            return GetPasswordHashV1.GetKeyedHashString(ss, ekha, password, salt, GetPasswordHashV1.StretchCount);
        }

        /// <summary>文字列のHash値を計算して返す。</summary>
        /// <param name="ss">文字列</param>
        /// <param name="ekha">Keyed Hashアルゴリズム列挙型</param>
        /// <param name="password">使用するパスワード</param>
        /// <param name="salt">salt</param>
        /// <param name="stretching">Stretch回数</param>
        /// <returns>Hash値（文字列）</returns>
        private static string GetKeyedHashString(string ss, EnumKeyedHashAlgorithm ekha, string password, byte[] salt, int stretching)
        {
            return GetPasswordHashV1.GetKeyedHashString(ss, ekha, password, salt, GetPasswordHashV1.StretchCount, HashAlgorithmName.SHA256);
        }

        /// <summary>文字列のHash値を計算して返す。</summary>
        /// <param name="ss">文字列</param>
        /// <param name="ekha">Keyed Hashアルゴリズム列挙型</param>
        /// <param name="password">使用するパスワード</param>
        /// <param name="salt">salt</param>
        /// <param name="stretching">Stretch回数</param>
        /// <param name="han">Hashアルゴリズム名（Stretching用）</param>
        /// <returns>Hash値（文字列）</returns>
        private static string GetKeyedHashString(
            string ss, EnumKeyedHashAlgorithm ekha, string password, byte[] salt, int stretching, HashAlgorithmName han)
        {
            return CustomEncode.ToBase64String(
                GetKeyedHashBytes(CustomEncode.StringToByte(ss, CustomEncode.UTF_8), ekha, password, salt, stretching, han));
        }

        #endregion

        #region Bytes

        /// <summary>Byte配列のHash値を計算して返す。</summary>
        /// <param name="asb">Byte配列</param>
        /// <param name="ekha">Keyed Hashアルゴリズム列挙型</param>
        /// <param name="password">使用するパスワード</param>
        /// <returns>Hash値（Byte配列）</returns>
        private static byte[] GetKeyedHashBytes(byte[] asb, EnumKeyedHashAlgorithm ekha, string password)
        {
            return GetPasswordHashV1.GetKeyedHashBytes(
                asb, ekha, password, CustomEncode.StringToByte(GetPasswordHashV1._salt, CustomEncode.UTF_8), GetPasswordHashV1.StretchCount);
        }

        /// <summary>Byte配列のHash値を計算して返す。</summary>
        /// <param name="asb">Byte配列</param>
        /// <param name="ekha">Keyed Hashアルゴリズム列挙型</param>
        /// <param name="password">使用するパスワード</param>
        /// <param name="salt">salt</param>
        /// <returns>Hash値（Byte配列）</returns>
        private static byte[] GetKeyedHashBytes(byte[] asb, EnumKeyedHashAlgorithm ekha, string password, byte[] salt)
        {
            return GetPasswordHashV1.GetKeyedHashBytes(asb, ekha, password, salt, GetPasswordHashV1.StretchCount);
        }

        /// <summary>Byte配列のHash値を計算して返す。</summary>
        /// <param name="asb">Byte配列</param>
        /// <param name="ekha">Keyed Hashアルゴリズム列挙型</param>
        /// <param name="password">使用するパスワード</param>
        /// <param name="salt">salt</param>
        /// <param name="stretchCount">Stretch回数</param>
        /// <returns>Hash値（Byte配列）</returns>
        private static byte[] GetKeyedHashBytes(byte[] asb, EnumKeyedHashAlgorithm ekha, string password, byte[] salt, int stretchCount)
        {
            return GetPasswordHashV1.GetKeyedHashBytes(asb, ekha, password, salt, stretchCount, HashAlgorithmName.SHA256);  
        }

        /// <summary>Byte配列のHash値を計算して返す。</summary>
        /// <param name="asb">Byte配列</param>
        /// <param name="ekha">Keyed Hashアルゴリズム列挙型</param>
        /// <param name="password">使用するパスワード</param>
        /// <param name="salt">salt</param>
        /// <param name="stretchCount">Stretch回数</param>
        /// <param name="han">Hashアルゴリズム名（Stretching用）</param>
        /// <returns>Hash値（Byte配列）</returns>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5379:Ensure Key Derivation Function algorithm is sufficiently strong", Justification = "ストレッチングのハッシュは呼び出し側が選ぶ（既定は SHA-256）。V1 は既存のハッシュを照合するために残している版である。#862")]
        private static byte[] GetKeyedHashBytes(
            byte[] asb, EnumKeyedHashAlgorithm ekha, string password, byte[] salt, int stretchCount, HashAlgorithmName han)
        {
            // キーを生成する。
            Rfc2898DeriveBytes passwordKey = new Rfc2898DeriveBytes(password, salt, stretchCount, han);
            // HMACMD5      ：どのサイズのキーでも受け入れる ◯
            // HMACRIPEMD160：どのサイズのキーでも受け入れる ◯
            // HMACSHA1     ：どのサイズのキーでも受け入れる ◯
            // HMACSHA256   ：どのサイズのキーでも受け入れる ◯
            // HMACSHA384   ：どのサイズのキーでも受け入れる ◯
            // HMACSHA512   ：どのサイズのキーでも受け入れる ◯
            // MACTripleDES ：長さが 16 または 24 Byteのキーを受け入れる

            // Keyed Hashサービスプロバイダを生成

#if NETSTD
            // NETSTDの場合の実装
            if (ekha == EnumKeyedHashAlgorithm.HMACRIPEMD160)
            {
                return GetKeyedHash.GetMacBytesByBC(
                    asb, passwordKey.GetBytes(24), new HMac(new RipeMD160Digest()));
            }
            else if (ekha == EnumKeyedHashAlgorithm.MACTripleDES)
            {
                return GetKeyedHash.GetMacBytesByBC(
                    asb, passwordKey.GetBytes(24), new CbcBlockCipherMac(new DesEdeEngine(), 64));
            }
#endif

            KeyedHashAlgorithm kha = HashAlgorithmCmnFunc.CreateKeyedHashAlgorithmSP(
                    ekha,
                    passwordKey.GetBytes(24) // 上記より、24 決め打ちとする。
                );

            // Keyed Hashを生成して返す。
            byte[] temp = kha.ComputeHash(asb);

            kha.Clear(); // devps(1725)

            return temp;
        }

        #endregion
        
        #endregion

        #endregion
    }
}