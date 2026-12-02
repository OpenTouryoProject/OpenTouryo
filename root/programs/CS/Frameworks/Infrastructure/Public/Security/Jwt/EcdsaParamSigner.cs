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
//* クラス名        ：EcdsaParamSigner
//* クラス日本語名  ：JWS_ESnnn_Param の、OS ごとの ECDSA の実装の振り分け
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/02  玄人 幸道         新規作成（#729。JWS_ES256_Param・ES384_Param・ES512_Param の OS の分岐を 1 か所にした）
//**********************************************************************************

using System;
using System.Security.Cryptography;

using Touryo.Infrastructure.Public.Util;

namespace Touryo.Infrastructure.Public.Security.Jwt
{
    /// <summary>JWS_ESnnn_Param の、OS ごとの ECDSA の実装の振り分け</summary>
    /// <remarks>
    /// **Windows は CNG（DigitalSignECDsaCng）、Linux は OpenSSL（DigitalSignECDsaOpenSsl。net10.0 だけ）、
    /// それ以外は、どの構築子も NotImplementedException**（#729）。
    /// OpenSSL の実装（ECDsaOpenSsl）は、.NET 10 から macOS では使えない（Microsoft の Cross-platform cryptography の ECDSA の節）。
    /// net48 には OpenSSL の実装が無いので、Windows 以外は NotImplementedException。
    /// どちらの実装を持つかは構築子で決まり、署名・検証・鍵の取り出しは、持っている実装を使う。
    /// 2026/12/02 まで、ES384・ES512 の署名・検証だけが「Linux だけ」で、ほかは「Windows 以外は OpenSSL」だった（#729）。
    /// </remarks>
    internal sealed class EcdsaParamSigner
    {
        /// <summary>CNG の実装（Windows）</summary>
        private readonly DigitalSignECDsaCng _cng;

#if NETSTD
        /// <summary>OpenSSL の実装（Linux）</summary>
        private readonly DigitalSignECDsaOpenSsl _openSsl;
#endif

        /// <summary>鍵を生成する</summary>
        /// <param name="eaa">
        /// EnumDigitalSignAlgorithm（JWS_ESnnn.DigitalSignAlgorithm。Windows では ECDsaCng_Pnnn、それ以外では ECDsaOpenSsl_Pnnn。
        /// ECDsaOpenSsl_Pnnn は net10.0 にしか無い）
        /// </param>
        /// <param name="hashAlgorithm">ダイジェスト</param>
        internal EcdsaParamSigner(EnumDigitalSignAlgorithm eaa, HashAlgorithm hashAlgorithm)
        {
#if NETSTD
            if (OperatingSystem.IsWindows())
            {
                this._cng = new DigitalSignECDsaCng(eaa, hashAlgorithm);
            }
            else if (OperatingSystem.IsLinux())
            {
                this._openSsl = new DigitalSignECDsaOpenSsl(eaa, hashAlgorithm);
            }
            else
            {
                throw new NotImplementedException(PublicExceptionMessage.NOT_IMPLEMENTED);
            }
#else
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                this._cng = new DigitalSignECDsaCng(eaa, hashAlgorithm);
            }
            else
            {
                throw new NotImplementedException(PublicExceptionMessage.NOT_IMPLEMENTED);
            }
#endif
        }

        /// <summary>鍵を取り込む</summary>
        /// <param name="param">ECParameters</param>
        /// <param name="isPrivate">秘密鍵か否か（Windows だけが見る。Linux は param.D の有無で決まる）</param>
        /// <param name="hashAlgorithm">ダイジェスト</param>
        internal EcdsaParamSigner(ECParameters param, bool isPrivate, HashAlgorithm hashAlgorithm)
        {
#if NETSTD
            if (OperatingSystem.IsWindows())
            {
                this._cng = new DigitalSignECDsaCng(param, isPrivate, hashAlgorithm);
            }
            else if (OperatingSystem.IsLinux())
            {
                this._openSsl = new DigitalSignECDsaOpenSsl(param, hashAlgorithm);
            }
            else
            {
                throw new NotImplementedException(PublicExceptionMessage.NOT_IMPLEMENTED);
            }
#else
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                this._cng = new DigitalSignECDsaCng(param, isPrivate, hashAlgorithm);
            }
            else
            {
                throw new NotImplementedException(PublicExceptionMessage.NOT_IMPLEMENTED);
            }
#endif
        }

        /// <summary>鍵を ECParameters として取り出す</summary>
        /// <param name="includePrivateParameters">秘密鍵も取り出すか</param>
        /// <returns>ECParameters</returns>
        internal ECParameters ExportParameters(bool includePrivateParameters)
        {
            if (this._cng != null)
            {
                return ((ECDsa)this._cng.AsymmetricAlgorithm).ExportParameters(includePrivateParameters);
            }
#if NETSTD
            return ((ECDsa)this._openSsl.AsymmetricAlgorithm).ExportParameters(includePrivateParameters);
#else
            throw new NotImplementedException(PublicExceptionMessage.NOT_IMPLEMENTED);
#endif
        }

        /// <summary>署名する</summary>
        /// <param name="data">byte[]</param>
        /// <returns>byte[]</returns>
        internal byte[] Sign(byte[] data)
        {
            if (this._cng != null)
            {
                return this._cng.Sign(data);
            }
#if NETSTD
            return this._openSsl.Sign(data);
#else
            throw new NotImplementedException(PublicExceptionMessage.NOT_IMPLEMENTED);
#endif
        }

        /// <summary>検証する</summary>
        /// <param name="data">byte[]</param>
        /// <param name="sign">byte[]</param>
        /// <returns>bool</returns>
        internal bool Verify(byte[] data, byte[] sign)
        {
            if (this._cng != null)
            {
                return this._cng.Verify(data, sign);
            }
#if NETSTD
            return this._openSsl.Verify(data, sign);
#else
            throw new NotImplementedException(PublicExceptionMessage.NOT_IMPLEMENTED);
#endif
        }
    }
}
