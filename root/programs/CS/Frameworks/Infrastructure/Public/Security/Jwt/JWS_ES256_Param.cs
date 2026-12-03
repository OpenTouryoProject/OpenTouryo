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
//* クラス名        ：JWS_ES256_Param
//* クラス日本語名  ：ParamによるJWS ES256生成クラス
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2019/01/28  西野 大介         新規作成
//*  2019/01/29  西野 大介         リファクタリング（プロバイダ処理を末端に）
//*  2026/10/03  玄人 幸道         Windows（Cng）のダイジェストを明示（既定と同じ SHA-256。挙動は不変）（#595）
//*  2026/12/02  玄人 幸道         OS の分岐を EcdsaParamSigner に寄せた（#729。Windows は CNG、Linux は OpenSSL、それ以外は NotImplementedException。Windows・Linux の振る舞いは不変）
//**********************************************************************************

using System.Security.Cryptography;

namespace Touryo.Infrastructure.Public.Security.Jwt
{
    /// <summary>ParamによるJWS ES256生成クラス</summary>
    /// <remarks>
    /// Windows は CNG、Linux は OpenSSL（net10.0 だけ）で署名・検証する。
    /// **それ以外の OS（macOS など）では、どの構築子も NotImplementedException**（#729。振り分けは EcdsaParamSigner）。
    /// </remarks>
    public class JWS_ES256_Param : JWS_ES256
    {
        #region mem & prop & constructor

        /// <summary>OS ごとの ECDSA の実装</summary>
        private readonly EcdsaParamSigner Signer;

        /// <summary>秘密鍵のECParameters</summary>
        public ECParameters ECDsaPrivateParameters
        {
            get
            {
                return this.Signer.ExportParameters(true);
            }
        }

        /// <summary>公開鍵のECParameters</summary>
        public ECParameters ECDsaPublicParameters
        {
            get
            {
                return this.Signer.ExportParameters(false);
            }
        }

        /// <summary>Constructor</summary>
        /// <remarks>鍵を生成する。Windows・Linux 以外では NotImplementedException（#729）。</remarks>
        public JWS_ES256_Param()
        {
            this.Signer = new EcdsaParamSigner(JWS_ES256.DigitalSignAlgorithm, SHA256.Create());
        }

        /// <summary>Constructor</summary>
        /// <param name="param">ECParameters</param>
        /// <param name="isPrivate">bool</param>
        /// <remarks>Windows・Linux 以外では NotImplementedException（#729）。</remarks>
        public JWS_ES256_Param(ECParameters param, bool isPrivate)
        {
            this.Signer = new EcdsaParamSigner(param, isPrivate, SHA256.Create());
        }

        #endregion

        #region ES256署名・検証

        /// <summary>Create2</summary>
        /// <param name="data">byte[]</param>
        /// <returns>byte[]</returns>
        protected override byte[] Create2(byte[] data)
        {
            return this.Signer.Sign(data);
        }

        /// <summary>Verify2</summary>
        /// <param name="data">byte[]</param>
        /// <param name="sign">byte[]</param>
        /// <returns>bool</returns>
        protected override bool Verify2(byte[] data, byte[] sign)
        {
            return this.Signer.Verify(data, sign);
        }

        #endregion
    }
}
