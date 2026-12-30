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

//*  2026/12/17  玄人 幸道         既定のソルト・ストレッチングを使うコンストラクタ（引数なし・algorithm だけ・algorithm と salt）を [Obsolete] にし、
//*                                安全な使い方（乱数のソルトと十分なストレッチングを渡し、ソルトを暗号文と一緒に保存する）を remarks に書いた（#821）
//**********************************************************************************
//* クラス名        ：SymmetricCryptography
//* クラス日本語名  ：対称アルゴリズムによる暗号化・復号化
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//* 
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2011/xx/xx  西野 大介         新規作成
//*  2011/10/09  西野 大介         国際化対応
//*  2013/02/11  西野 大介         Aes系プロバイダ対応（2.0ではサポートされず）
//*  2013/02/12  西野 大介         ソルト、ストレッチング可変のオーバーロード追加
//*  2013/02/18  西野 大介         CustomEncode使用に統一
//*  2014/03/13  西野 大介         devps(1703):Createメソッドを使用してcryptoオブジェクトを作成します。
//*  2014/03/13  西野 大介         devps(1725):暗号クラスの使用終了時にデータをクリアする。
//*  2017/01/10  西野 大介         stretch回数の指定方法をPropertyからConstructorに変更した。
//*  2017/01/10  西野 大介         AesCryptoServiceProviderを削除（.NET3.5から実装されたAesManagedを残す）
//*  2017/09/08  西野 大介         名前空間の移動（ ---> Security ）
//*  2017/12/25  西野 大介         暗号化ライブラリ追加に伴うコード追加・修正
//*  2018/10/30  西野 大介         各種プロバイダのサポートを追加
//*  2018/10/30  西野 大介         CipherMode, PaddingMode指定の追加（CipherModeによってはIVを無視する）。
//*  2018/11/09  西野 大介         インスタンス・メソッド化
//*  2026/08/10  玄人 幸道         CipherMode_ECB 非推奨化に伴う CS0618 の抑止（CodeQL 対応）
//*  2026/10/14  玄人 幸道         GenerateKeyFromPasswordが自分自身を呼び、StackOverflowExceptionで
//*                                プロセスが落ちていたのを修正（#608）。ハッシュは従来の既定のSHA1を渡す。
//*                                合わせて、.NET側で共有キーと初期化ベクタを別々に導出しており、
//*                                初期化ベクタが共有キーの先頭と同じになっていたのを、従来どおり連続して取り出すようにした。
//*  2026/12/29  玄人 幸道         セキュリティの規則のアナライザ（AnalysisModeSecurity=All）の警告を、理由を書いて抑えた（#862）
//**********************************************************************************

using System;
using System.Text;
using System.Security.Cryptography;

using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Util;

namespace Touryo.Infrastructure.Public.Security
{
    /// <summary>対称アルゴリズムによる暗号化・復号化クラス</summary>
    /// <remarks>
    /// 自由に利用できる。
    /// http://dobon.net/vb/dotnet/string/encryptstring.html
    ///
    /// **共有キーと初期化ベクタ（IV）は、どちらもパスワードとソルトから導出する**（PBKDF2-HMAC-SHA1。既存の暗号文のため変えない。#608）。
    /// そのため、**同じパスワード・同じソルトなら、鍵と IV は毎回同じ**になり、同じ平文は同じ暗号文になる（IV の使い回し。#821）。
    ///
    /// **安全に使うには、3 引数のコンストラクタ（algorithm, salt, stretching）で、次のように渡す**（#821）。
    /// ・ソルト：暗号化のたびに、暗号論的な乱数で作る（16 バイト以上。GetPassword.RandomByte など。NIST SP 800-132 5.1）。
    ///   鍵と IV も、暗号化のたびに変わる
    /// ・ストレッチング：1,000 以上で、できるだけ大きく（NIST SP 800-132 5.2）
    /// ・**ソルトとストレッチングは、暗号文と一緒に保存し、復号のときに同じ値で作る**（秘密にしなくてよい）
    ///
    /// 改ざんの検知が要る・新しく作るなら、認証付き暗号（Aead 名前空間の AeadA256Gcm など。IV は暗号化のたびに乱数で作る）を使う。
    /// 既定のソルト（固定の文字列）・ストレッチング（1 回）を使うコンストラクタは [Obsolete]（既存の暗号文を復号するために残す）。
    /// </remarks>
    public class SymmetricCryptography
    {
        #region mem & prop & constructor

        /// <summary>ソルト（既定値）</summary>
        public static byte[] DefaultSalt = 
            CustomEncode.StringToByte("OpenTouryo", CustomEncode.UTF_8); // 最低8バイト

        /// <summary>ストレッチング（既定値）</summary>
        public static int DefaultStretching = 1; // 1以上の値（正の整数、自然数）

        /// <summary>EnumSymmetricAlgorithm</summary>
        private EnumSymmetricAlgorithm Algorithm = 0;

        /// <summary>ソルト</summary>
        private byte[] Salt = null;

        /// <summary>ストレッチング</summary>
        private int Stretching = 0;

        /// <summary>Constructor</summary>
        /// <remarks>AES、既定のソルト（固定）・ストレッチング（1 回）。**鍵と IV を使い回す**ので非推奨（クラスの remarks。#821）。</remarks>
        [Obsolete("The default salt and stretching are fixed. Use SymmetricCryptography(algorithm, salt, stretching) with a random salt per encryption and a large stretching (store the salt with the ciphertext), or the Aead classes. (#821)")]
        public SymmetricCryptography() :
            this(EnumSymmetricAlgorithm.AES, SymmetricCryptography.DefaultSalt, SymmetricCryptography.DefaultStretching) { }

        /// <summary>Constructor</summary>
        /// <param name="algorithm">対称アルゴリズム</param>
        /// <remarks>既定のソルト（固定）・ストレッチング（1 回）。**鍵と IV を使い回す**ので非推奨（クラスの remarks。#821）。</remarks>
        [Obsolete("The default salt and stretching are fixed. Use SymmetricCryptography(algorithm, salt, stretching) with a random salt per encryption and a large stretching (store the salt with the ciphertext), or the Aead classes. (#821)")]
        public SymmetricCryptography(EnumSymmetricAlgorithm algorithm) :
            this(algorithm, SymmetricCryptography.DefaultSalt, SymmetricCryptography.DefaultStretching) { }
        /// <summary>Constructor</summary>
        /// <param name="algorithm">対称アルゴリズム</param>
        /// <param name="salt">ソルト</param>
        /// <remarks>既定のストレッチング（1 回）。鍵の導出が弱いので非推奨（クラスの remarks。#821）。</remarks>
        [Obsolete("The default salt and stretching are fixed. Use SymmetricCryptography(algorithm, salt, stretching) with a random salt per encryption and a large stretching (store the salt with the ciphertext), or the Aead classes. (#821)")]
        public SymmetricCryptography(EnumSymmetricAlgorithm algorithm, byte[] salt) :
            this(algorithm, salt, SymmetricCryptography.DefaultStretching) { }

        /// <summary>Constructor</summary>
        /// <param name="algorithm">対称アルゴリズム</param>
        /// <param name="salt">ソルト（暗号化のたびに乱数で作り、暗号文と一緒に保存する。#821）</param>
        /// <param name="stretching">ストレッチング（PBKDF2 の反復。1,000 以上で、できるだけ大きく。#821）</param>
        public SymmetricCryptography(EnumSymmetricAlgorithm algorithm, byte[] salt, int stretching)
        {
            this.Algorithm = algorithm;
            this.Salt = salt;
            this.Stretching = stretching;
        }

        #endregion

        #region Encrypt

        /// <summary>文字列を暗号化する</summary>
        /// <param name="sourceString">暗号化する文字列</param>
        /// <param name="password">暗号化に使用するパスワード</param>
        /// <returns>暗号化された文字列</returns>
        public string EncryptString(string sourceString, string password)
        {
            // 元文字列をbyte型配列に変換する（UTF-8 Enc）
            byte[] source = CustomEncode.StringToByte(sourceString, CustomEncode.UTF_8);

            // 暗号化（Base64）
            return CustomEncode.ToBase64String(this.EncryptBytes(source, password));
        }

        /// <summary>バイト配列を暗号化する</summary>
        /// <param name="source">暗号化するバイト配列</param>
        /// <param name="password">暗号化に使用するパスワード</param>
        /// <returns>暗号化されたバイト配列</returns>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5401:Do not use CreateEncryptor with non-default IV", Justification = "パスワードとソルトから鍵と IV を導出する設計で、同じパスワード・ソルトでは IV が同じになる。安全な使い方を remarks に書いている（#821）。#862")]
        public byte[] EncryptBytes(byte[] source, string password)
        {
            // 暗号化サービスプロバイダを生成
            SymmetricAlgorithm sa = this.CreateSymmetricAlgorithm(this.Algorithm);

            // パスワードから共有キーと初期化ベクタを作成
            byte[] key, iv;

            this.GenerateKeyFromPassword(
                password, sa.KeySize, out key, sa.BlockSize, out iv, this.Salt, this.Stretching);

            sa.Key = key;
            sa.IV = iv;

            // 暗号化
            byte[] temp = sa.CreateEncryptor().TransformFinalBlock(source, 0, source.Length);
            sa.Clear(); // devps(1725)
            return temp;
        }

        #endregion

        #region Decrypt

        /// <summary>暗号化された文字列を復号化する</summary>
        /// <param name="sourceString">暗号化された文字列</param>
        /// <param name="password">暗号化に使用したパスワード</param>
        /// <returns>復号化された文字列</returns>
        public string DecryptString(
            string sourceString, string password)
        {
            // 暗号化文字列をbyte型配列に変換する（Base64）
            byte[] source = CustomEncode.FromBase64String(sourceString);

            // 復号化（UTF-8 Enc）
            return CustomEncode.ByteToString(this.DecryptBytes(source, password), CustomEncode.UTF_8);
        }

        /// <summary>暗号化されたバイト配列を復号化する</summary>
        /// <param name="source">暗号化されたバイト配列</param>
        /// <param name="password">暗号化に使用したパスワード</param>
        /// <returns>復号化されたバイト配列</returns>
        public byte[] DecryptBytes(byte[] source, string password)
        {
            // 暗号化サービスプロバイダを生成
            SymmetricAlgorithm sa = this.CreateSymmetricAlgorithm(this.Algorithm);

            // パスワードから共有キーと初期化ベクタを作成
            byte[] key, iv;

            this.GenerateKeyFromPassword(
                password, sa.KeySize, out key, sa.BlockSize, out iv, this.Salt, this.Stretching);

            sa.Key = key;
            sa.IV = iv;

            // 復号化
            byte[] temp = sa.CreateDecryptor().TransformFinalBlock(source, 0, source.Length);
            sa.Clear(); // devps(1725)
            return temp;
        }

        #endregion

        #region 内部関数

        /// <summary>パスワードから共有キーと初期化ベクタを生成する</summary>
        /// <param name="password">基になるパスワード</param>
        /// <param name="keySize">共有キーのサイズ（ビット）</param>
        /// <param name="key">作成された共有キー</param>
        /// <param name="blockSize">初期化ベクタのサイズ（ビット）</param>
        /// <param name="iv">作成された初期化ベクタ</param>
        /// <param name="salt">ソルト</param>
        /// <param name="stretching">ストレッチング</param>
        private void GenerateKeyFromPassword(string password,
            int keySize, out byte[] key, int blockSize, out byte[] iv, byte[] salt, int stretching)
        {
            // overloadへ
            // ハッシュは、Rfc2898DeriveBytes の従来の既定（SHA1）。変えると、既存の暗号文を復号できなくなる（#608）。
            this.GenerateKeyFromPassword(
                password, keySize, out key, blockSize, out iv, salt, stretching, HashAlgorithmName.SHA1);
        }

        /// <summary>パスワードから共有キーと初期化ベクタを生成する</summary>
        /// <param name="password">基になるパスワード</param>
        /// <param name="keySize">共有キーのサイズ（ビット）</param>
        /// <param name="key">作成された共有キー</param>
        /// <param name="blockSize">初期化ベクタのサイズ（ビット）</param>
        /// <param name="iv">作成された初期化ベクタ</param>
        /// <param name="salt">ソルト</param>
        /// <param name="stretching">ストレッチング</param>
        /// <param name="hashAlgorithmName">Hashアルゴリズム名</param>
        private void GenerateKeyFromPassword(string password,
            int keySize, out byte[] key, int blockSize, out byte[] iv, byte[] salt, int stretching, HashAlgorithmName hashAlgorithmName)
        {
            //パスワードから共有キーと初期化ベクタを作成する

            ////.NET Framework 1.1以下の時は、PasswordDeriveBytesを使用する
            ////PasswordDeriveBytes deriveBytes = new PasswordDeriveBytes(password, salt);

#if NETSTD
            // 共有キーと初期化ベクタを、続けて生成する。
            // 別々に導出すると、初期化ベクタが共有キーの先頭と同じになり、
            // GetBytes を続けて呼ぶ net48 側とも結果が変わる（#608）。
            byte[] derived = Rfc2898DeriveBytes.Pbkdf2(
                password: Encoding.UTF8.GetBytes(password),
                salt: salt,
                iterations: stretching,
                hashAlgorithm: hashAlgorithmName,
                outputLength: keySize / 8 + blockSize / 8);

            // 共有キー
            key = new byte[keySize / 8];
            Buffer.BlockCopy(derived, 0, key, 0, key.Length);

            // 初期化ベクタ
            iv = new byte[blockSize / 8];
            Buffer.BlockCopy(derived, key.Length, iv, 0, iv.Length);
#else
            //Rfc2898DeriveBytesオブジェクトを作成する
            Rfc2898DeriveBytes deriveBytes = new Rfc2898DeriveBytes(password, salt, stretching, hashAlgorithmName);

            //共有キーと初期化ベクタを生成する
            key = deriveBytes.GetBytes(keySize / 8);
            iv = deriveBytes.GetBytes(blockSize / 8);
#endif      
        }

        /// <summary>
        /// 対称アルゴリズムによる
        /// 暗号化サービスプロバイダを生成
        /// </summary>
        /// <param name="esa">
        /// 対称アルゴリズムによる
        /// 暗号化サービスプロバイダの種類
        /// </param>
        /// <returns>
        /// 対称アルゴリズムによる
        /// 暗号化サービスプロバイダ
        /// </returns>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5358:Review cipher mode usage with cryptography experts", Justification = "暗号モードは、列挙型で利用者が選べる。選べなくすると公開 API の振る舞いが変わる（後方互換性）。#862")]
        private SymmetricAlgorithm CreateSymmetricAlgorithm(EnumSymmetricAlgorithm esa)
        {
            //esa = EnumSymmetricAlgorithm.AesManaged
            //    | EnumSymmetricAlgorithm.CipherMode_CBC
            //    | EnumSymmetricAlgorithm.PaddingMode_PKCS7;

            // CipherMode, PaddingMode指定の追加
            CipherMode cm = 0;
            PaddingMode pm = 0;

            // CipherMode
            if (esa.HasFlag(EnumSymmetricAlgorithm.CipherMode_CBC))
            {
                cm = CipherMode.CBC;
            }
            else if (esa.HasFlag(EnumSymmetricAlgorithm.CipherMode_CFB))
            {
                cm = CipherMode.CFB;
            }
            else if (esa.HasFlag(EnumSymmetricAlgorithm.CipherMode_CTS))
            {
                cm = CipherMode.CTS;
            }
            // CipherMode_ECB は非推奨だが、指定された場合は従来どおり動作させる（下位互換）。
            // 参照するだけで CS0618 が出るため、この分岐に限って抑止する。
#pragma warning disable CS0618
            else if (esa.HasFlag(EnumSymmetricAlgorithm.CipherMode_ECB))
            {
                cm = CipherMode.ECB;
            }
#pragma warning restore CS0618
            else if (esa.HasFlag(EnumSymmetricAlgorithm.CipherMode_OFB))
            {
                cm = CipherMode.OFB;
            }

            // PaddingMode
            if (esa.HasFlag(EnumSymmetricAlgorithm.PaddingMode_None))
            {
                pm = PaddingMode.None;
            }
            else if (esa.HasFlag(EnumSymmetricAlgorithm.PaddingMode_Zeros))
            {
                pm = PaddingMode.Zeros;
            }
            else if (esa.HasFlag(EnumSymmetricAlgorithm.PaddingMode_ANSIX923))
            {
                pm = PaddingMode.ANSIX923;
            }
            else if (esa.HasFlag(EnumSymmetricAlgorithm.PaddingMode_ISO10126))
            {
                pm = PaddingMode.ISO10126;
            }
            else if (esa.HasFlag(EnumSymmetricAlgorithm.PaddingMode_PKCS7))
            {
                pm = PaddingMode.PKCS7;
            }

            return CreateSymmetricAlgorithm(esa, cm, pm);
        }

        /// <summary>対称アルゴリズム暗号化サービスプロバイダ生成</summary>
        /// <param name="esa">EnumSymmetricAlgorithm</param>
        /// <param name="cm">CipherMode</param>
        /// <param name="pm">PaddingMode</param>
        /// <returns>SymmetricAlgorithm</returns>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "列挙型で利用者が選べる方式の 1 つで、相互運用と既存のデータのために残している。選べなくすると公開 API の振る舞いが変わる（後方互換性）。#862")]
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "列挙型で利用者が選べる方式の 1 つで、相互運用と既存のデータのために残している。選べなくすると公開 API の振る舞いが変わる（後方互換性）。#862")]
        private SymmetricAlgorithm CreateSymmetricAlgorithm(EnumSymmetricAlgorithm esa, CipherMode cm, PaddingMode pm)
        {
            #region Constructor
            SymmetricAlgorithm sa = null;

            #region Aes
            if (esa.HasFlag(EnumSymmetricAlgorithm.AES))
            {
                // Aes
                sa = Aes.Create(); // devps(1703)
            }
            /*  PF依存排除
            else if (esa.HasFlag(EnumSymmetricAlgorithm.AES_CSP))
            {
                // AesCryptoServiceProvider
                sa = AesCryptoServiceProvider.Create(); // devps(1703)
            }
            else if (esa.HasFlag(EnumSymmetricAlgorithm.AES_M))
            {
                // AesManaged
                sa = AesManaged.Create(); // devps(1703)
            }*/
            else if (esa.HasFlag(EnumSymmetricAlgorithm.AES_CNG))
            {
                // AesCng
                sa = AesCng.Create(); // devps(1703)
            }
            #endregion

            #region TripleDES
            else if (esa.HasFlag(EnumSymmetricAlgorithm.TDES))//_CSP))
            {
                // TripleDES PF依存排除
                sa = TripleDES.Create();//TripleDESCryptoServiceProvider.Create(); // devps(1703)
            }

            else if (esa.HasFlag(EnumSymmetricAlgorithm.TDES_CNG))
            {
                // TripleDESCng
                sa = TripleDESCng.Create(); // devps(1703)
            }

            #endregion

            #region Others
            else if (esa.HasFlag(EnumSymmetricAlgorithm.DES))//_CSP))
            {
                // DES PF依存排除
                sa = DES.Create();//DESCryptoServiceProvider.Create(); // devps(1703)
            }

            else if (esa.HasFlag(EnumSymmetricAlgorithm.RC2))//_CSP))
            {
                // RC2 PF依存排除
                sa = RC2.Create();//RC2CryptoServiceProvider.Create(); // devps(1703)
            }
            /* PF依存 & 旧規格
            else if (esa.HasFlag(EnumSymmetricAlgorithm.Rijndael_M))
            {
                // RijndaelManagedサービスプロバイダ
                sa = RijndaelManaged.Create(); // devps(1703)
            }
            */
            #endregion

            else
            {
                throw new ArgumentException(
                    PublicExceptionMessage.ARGUMENT_INCORRECT, "EnumSymmetricAlgorithm esa");
            }
            #endregion

            #region Options
            // cmが設定されている場合。
            if (cm != 0)
            {
                sa.Mode = cm;
            }

            // pmが設定されている場合。
            if (pm != 0)
            {
                sa.Padding = pm;
            }
            #endregion

            return sa;
        }

        #endregion
    }
}