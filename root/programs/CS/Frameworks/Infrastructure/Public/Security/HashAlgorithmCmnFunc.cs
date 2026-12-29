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
//* クラス名        ：HashAlgorithmCmnFunc
//* クラス日本語名  ：HashCmnFuncクラス
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2018/10/31  西野 大介         新規作成
//*  2018/11/09  西野 大介         RSAOpenSsl、DSAOpenSsl、HashAlgorithmName対応
//*  2026/12/29  玄人 幸道         セキュリティの規則のアナライザ（AnalysisModeSecurity=All）の警告を、理由を書いて抑えた（#862）
//**********************************************************************************

using System;
using System.Security.Cryptography;

using Touryo.Infrastructure.Public.Util;

namespace Touryo.Infrastructure.Public.Security
{
    /// <summary>HashAlgorithmCmnFuncクラス</summary>
    public class HashAlgorithmCmnFunc
    {
        #region Algorithm <---> AlgorithmName

        /// <summary>GetHashAlgorithmName</summary>
        /// <param name="ha">HashAlgorithm</param>
        /// <returns>HashAlgorithmName</returns>
        public static string GetHashAlgorithmName(HashAlgorithm ha)
        {
            string haName = "";

            if (ha is MD5)
            {
                haName = HashNameConst.MD5;
            }
            else if (ha is SHA1)
            {
                haName = HashNameConst.SHA1;
            }
            else if (ha is SHA256)
            {
                haName = HashNameConst.SHA256;
            }
            else if (ha is SHA384)
            {
                haName = HashNameConst.SHA384;
            }
            else if (ha is SHA512)
            {
                haName = HashNameConst.SHA512;
            }
            else
            {
                throw new ArgumentException(
                    PublicExceptionMessage.ARGUMENT_INCORRECT,
                    "HashAlgorithm parameter is incorrect.");
            }

            return haName;
        }

        /// <summary>GetHashAlgorithmFromNameString</summary>
        /// <returns>HashAlgorithm</returns>
        public static HashAlgorithm GetHashAlgorithmFromNameString()
        {
            // 既定は何なのか？という話
            // - HashAlgorithm.Create throws PNSE on .NET Core 2
            //   https://github.com/dotnet/corefx/issues/22626#issuecomment-319141782
            //     HashAlgorithm.CreateはSHA1の実装を作成します。
            //     これは、最近の進歩のために推奨されていません。
            return HashAlgorithmCmnFunc.GetHashAlgorithmFromNameString(HashNameConst.SHA256);
        }

        /// <summary>GetHashAlgorithmFromNameString</summary>
        /// <param name="hashAlgorithmName">string</param>
        /// <returns>HashAlgorithm</returns>
        public static HashAlgorithm GetHashAlgorithmFromNameString(string hashAlgorithmName)
        {
#if NETSTD
            return (HashAlgorithm)CryptoConfig.CreateFromName(hashAlgorithmName);
#else
            return HashAlgorithm.Create(hashAlgorithmName);
#endif
        }

        #endregion

        #region CreateAlgorithmSP

        /// <summary>ハッシュ（キー無し）サービスプロバイダの生成</summary>
        /// <param name="eha">ハッシュ（キー無し）サービスプロバイダの列挙型</param>
        /// <returns>ハッシュ（キー無し）サービスプロバイダ</returns>
        /// <remarks>
        /// EnumHashAlgorithmから、HashAlgorithmを生成するために追加。
        /// HashAlgorithm.Create(HashNameConst.SHA256) は .NET Core 2 で動作せず。
        /// - KeyedHashAlgorithm.Create("HMACSHA1") throw PNSE (on .NET Core 2
        ///   https://github.com/dotnet/standard/issues/530#issuecomment-375043416
        /// </remarks>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "列挙型で利用者が選べる方式の 1 つで、相互運用と既存のデータのために残している。選べなくすると公開 API の振る舞いが変わる（後方互換性）。#862")]
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "列挙型で利用者が選べる方式の 1 つで、相互運用と既存のデータのために残している。選べなくすると公開 API の振る舞いが変わる（後方互換性）。#862")]
        public static HashAlgorithm CreateHashAlgorithmSP(EnumHashAlgorithm eha)
        {
            // ハッシュ（キー無し）サービスプロバイダ
            HashAlgorithm ha = null;

            if (eha == EnumHashAlgorithm.Default)
            {
                // 既定の暗号化サービスプロバイダ
                ha = HashAlgorithmCmnFunc.GetHashAlgorithmFromNameString(); // devps(1703)
            }

            #region MD5
            else if (eha == EnumHashAlgorithm.MD5)//_CSP)
            {
                // MD5
                ha = MD5.Create();//MD5CryptoServiceProvider.Create(); // devps(1703)
            }
#if NETSTD
#else
            else if (eha == EnumHashAlgorithm.MD5_CNG)
            {
                // MD5Cng
                ha = MD5Cng.Create(); // devps(1703)
            }
#endif
            #endregion

            #region RIPEMD160
            else if (eha == EnumHashAlgorithm.RIPEMD160_M)
            {
#if NETSTD
                ha = null; // BouncyCastleを使用する。
#else            
                // RIPEMD160Managed
                ha = RIPEMD160Managed.Create(); // devps(1703)            
#endif
            }
            #endregion

            #region SHA1
            else if (eha == EnumHashAlgorithm.SHA1)//_CSP)
            {
                // SHA1
                ha = SHA1.Create();//SHA1CryptoServiceProvider.Create(); // devps(1703)
            }
#if NETSTD
#else
            else if (eha == EnumHashAlgorithm.SHA1_CNG)
            {
                // SHA1Cng
                ha = SHA1Cng.Create(); // devps(1703)
            }
#endif
            /*else if (eha == EnumHashAlgorithm.SHA1_M)
            {
                // SHA1Managed
                ha = SHA1Managed.Create(); // devps(1703)
            }*/
            #endregion

            #region SHA256
            else if (eha == EnumHashAlgorithm.SHA256)//_CSP)
            {
                // SHA256
                ha = SHA256.Create(); //SHA256CryptoServiceProvider.Create(); // devps(1703)
            }
#if NETSTD
#else
            else if (eha == EnumHashAlgorithm.SHA256_CNG)
            {
                // SHA256Cng
                ha = SHA256Cng.Create(); // devps(1703)
            }
#endif
            /*else if (eha == EnumHashAlgorithm.SHA256_M)
            {
                // SHA256Managed
                ha = SHA256Managed.Create(); // devps(1703)
            }*/
            #endregion

            #region SHA384
            else if (eha == EnumHashAlgorithm.SHA384)//_CSP)
            {
                // SHA384
                ha = SHA384.Create(); //SHA384CryptoServiceProvider.Create(); // devps(1703)
            }
#if NETSTD
#else
            else if (eha == EnumHashAlgorithm.SHA384_CNG)
            {
                // SHA384Cng
                ha = SHA384Cng.Create(); // devps(1703)
            }
#endif
            else if (eha == EnumHashAlgorithm.SHA384)//_M)
            {
                // SHA384
                ha = SHA384.Create(); //SHA384Managed.Create(); // devps(1703)
            }
            #endregion

            #region SHA512
            else if (eha == EnumHashAlgorithm.SHA512)//_CSP)
            {
                // SHA512
                ha = SHA512.Create(); // SHA512CryptoServiceProvider.Create(); // devps(1703)
            }
#if NETSTD
#else
            else if (eha == EnumHashAlgorithm.SHA512_CNG)
            {
                // SHA512Cng
                ha = SHA512Cng.Create(); // devps(1703)
            }
#endif
            else if (eha == EnumHashAlgorithm.SHA512)//_M)
            {
                // SHA512
                ha = SHA512.Create(); // SHA512Managed.Create(); // devps(1703)
            }
            #endregion

            else
            {
                // 既定の暗号化サービスプロバイダ
                ha = HashAlgorithmCmnFunc.GetHashAlgorithmFromNameString(); // devps(1703)
            }

            return ha;
        }

        /// <summary>ハッシュ（キー付き）サービスプロバイダの生成</summary>
        /// <param name="ekha">ハッシュ（キー付き）サービスプロバイダの列挙型</param>
        /// <param name="key">キー</param>
        /// <returns>ハッシュ（キー付き）サービスプロバイダ</returns>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5350:Do Not Use Weak Cryptographic Algorithms", Justification = "列挙型で利用者が選べる方式の 1 つで、相互運用と既存のデータのために残している。選べなくすると公開 API の振る舞いが変わる（後方互換性）。#862")]
        [System.Diagnostics.CodeAnalysis.SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "列挙型で利用者が選べる方式の 1 つで、相互運用と既存のデータのために残している。選べなくすると公開 API の振る舞いが変わる（後方互換性）。#862")]
        public static KeyedHashAlgorithm CreateKeyedHashAlgorithmSP(EnumKeyedHashAlgorithm ekha, byte[] key)
        {
            // ハッシュ（キー付き）サービスプロバイダ
            KeyedHashAlgorithm kha = null;

            // HMACSHA1.Create(); だと、全部、HMACSHA1になってしまう現象があったので、
            // 全部、= new HMACSHA1(key); のスタイルに変更した。

            if (ekha == EnumKeyedHashAlgorithm.Default)
            {
                // 既定の暗号化サービスプロバイダ
                kha = new HMACSHA1(key); // devps(1703)
            }

            else if (ekha == EnumKeyedHashAlgorithm.HMACSHA1)
            {
                // HMACSHA1
                kha = new HMACSHA1(key); // devps(1703)
            }
            // -- ▼追加▼ --
            else if (ekha == EnumKeyedHashAlgorithm.HMACMD5)
            {
                // HMACMD5
                kha = new HMACMD5(key);
            }
            else if (ekha == EnumKeyedHashAlgorithm.HMACRIPEMD160)
            {
#if NETSTD
                kha = null; // BouncyCastleを使用する。
#else       
                // HMACRIPEMD160
                kha = new HMACRIPEMD160(key);            
#endif
            }
            else if (ekha == EnumKeyedHashAlgorithm.HMACSHA256)
            {
                // HMACSHA256
                kha = new HMACSHA256(key);
            }
            else if (ekha == EnumKeyedHashAlgorithm.HMACSHA384)
            {
                // HMACSHA384
                kha = new HMACSHA384(key);
            }
            else if (ekha == EnumKeyedHashAlgorithm.HMACSHA512)
            {
                // HMACSHA512
                kha = new HMACSHA512(key);
            }
            // -- ▲追加▲ --
            else if (ekha == EnumKeyedHashAlgorithm.MACTripleDES)
            {
#if NETSTD
                kha = null; // BouncyCastleを使用する。
#else       
                // MACTripleDES
                kha = new MACTripleDES(key); // devps(1703)            
#endif
            }
            else
            {
                throw new ArgumentException(
                    PublicExceptionMessage.ARGUMENT_INCORRECT, "EnumKeyedHashAlgorithm ekha");
            }

            return kha;
        }

        #endregion
    }
}
