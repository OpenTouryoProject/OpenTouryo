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
//* クラス名        ：JWS_PS512_X509
//* クラス日本語名  ：X.509証明書によるJWS PS512生成クラス
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/03  玄人 幸道         新規作成（#596）
//*  2026/12/15  玄人 幸道         鍵が 2048 ビットより短ければ、コンストラクタで ArgumentException にした（RFC 7518 3.5。#816）
//**********************************************************************************

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Touryo.Infrastructure.Public.Security.Jwt
{
    /// <summary>X.509証明書によるJWS PS512生成クラス</summary>
    public class JWS_PS512_X509 : JWS_PS512
    {
        #region mem & prop & constructor

        /// <summary>CertificateFilePath</summary>
        public string CertificateFilePath { get; protected set; }

        /// <summary>CertificatePassword</summary>
        public string CertificatePassword { get; protected set; }

        /// <summary>DigitalSignX509</summary>
        public DigitalSignX509 DigitalSignX509 { get; protected set; }

        /// <summary>Constructor</summary>
        /// <param name="certificateFilePath">DigitalSignX509に渡すcertificateFilePathパラメタ</param>
        /// <param name="password">DigitalSignX509に渡すpasswordパラメタ</param>
        /// <param name="flag">X509KeyStorageFlags</param>
        /// <remarks>
        /// 証明書から取り出した鍵が RSACryptoServiceProvider の場合、
        /// PSS に対応しないため、署名・検証で CryptographicException になる。
        /// </remarks>
        /// <exception cref="System.ArgumentException">RSA の鍵が 2048 ビットより短い（RFC 7518 3.5。#816）</exception>
        public JWS_PS512_X509(string certificateFilePath, string password,
            X509KeyStorageFlags flag = X509KeyStorageFlags.Exportable | X509KeyStorageFlags.MachineKeySet)
        {
            this.CertificateFilePath = certificateFilePath;
            this.CertificatePassword = password;
            this.DigitalSignX509 = new DigitalSignX509(certificateFilePath, password, HashNameConst.SHA512, flag);
            this.DigitalSignX509.Padding = RSASignaturePadding.Pss;

            // 鍵の長さ（2048 ビット以上）を確かめる（RFC 7518 3.5。#816）
            JwsFactory.RequireAcceptableKeyLength(this.DigitalSignX509.AsymmetricAlgorithm, nameof(certificateFilePath));
        }

        #endregion

        #region PS512署名・検証

        /// <summary>Create2</summary>
        /// <param name="data">byte[]</param>
        /// <returns>byte[]</returns>
        protected override byte[] Create2(byte[] data)
        {
            return this.DigitalSignX509.Sign(data);
        }

        /// <summary>Verify2</summary>
        /// <param name="data">byte[]</param>
        /// <param name="sign">byte[]</param>
        /// <returns>bool</returns>
        protected override bool Verify2(byte[] data, byte[] sign)
        {
            return this.DigitalSignX509.Verify(data, sign);
        }

        #endregion
    }
}
