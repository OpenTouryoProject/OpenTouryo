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
//* クラス名        ：EccPublicKeyConverter
//* クラス日本語名  ：EccPublicKeyConverterクラス
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2018/11/12  西野 大介         新規作成
//*  2019/01/16  西野 大介         X509KeyStorageFlags・名前付き引数対応
//*                                下位がExportableである必要性があった、
//*                                また、ASP.NET上で実行する可能性もある。
//*  2019/06/25  西野 大介         インスタンス・メソッド化（ES256, 384, 512対応）
//*  2026/08/01  玄人 幸道         jose-jwtへの依存を解消（JwkToCngをBCLのみで実装）
//*                                ※ 楕円曲線の決定にcrvを使用するため、jose-jwt非互換。
//*  2026/08/21  玄人 幸道         CA1416対応（JwkToCngにSupportedOSPlatformを付与）（#575）
//*  2026/12/16  玄人 幸道         JwkToCng(string) で、分からないメンバを値の型を問わず無視するようにした（RFC 7517 4。#817）
//*  2027/01/02  玄人 幸道         JwkToParam(string) で、JWK が JSON の文法に合わなければ JsonReaderException にした（StrictJson。RFC 7515 10.12。#890）
//**********************************************************************************

using System;
using System.Collections.Generic;
#if NETCOREAPP
using System.Runtime.Versioning;
#endif
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

//using Jose;
//using Security.Cryptography;

using Touryo.Infrastructure.Public.Str;

namespace Touryo.Infrastructure.Public.Security.Jwt
{
    /// <summary>
    /// ECC関係のカギ変換処理を実装する。
    /// 基本的に変換先は公開鍵。変換元は秘密鍵も扱える。
    /// X.509 → ECDsa（Cngkey, ECParameters）（公開鍵）⇔ Jwk 公開鍵
    /// </summary>
    public class EccPublicKeyConverter : EccKeyConverter
    {
        #region constructor
        /// <summary>constructor</summary>
        /// <param name="esNNN">JWS_ECDSA.ES</param>
        public EccPublicKeyConverter(JWS_ECDSA.ES esNNN = JWS_ECDSA.ES._256) : base(esNNN) { }
        #endregion

        #region method
        // X.509からの変換
        #region X.509 鍵 → ECDsaProvider(Cngkey, ECParameters) → Jwk

        // X.509 は、NET47以降
        #region *.cer

        #region Jwk
        /// <summary>X509CerToJwk</summary>
        /// <param name="certificateFilePath">X.509鍵(*.cer)</param>
        /// <param name="settings">JsonSerializerSettings</param>
        /// <returns>Jwk公開鍵</returns>
        public string X509CerToJwk(
            string certificateFilePath,
            JsonSerializerSettings settings = null)
        {
            return this.ParamToJwk( // *.cer is PublicKey -> ExportParameters(false)
                this.X509CerToProvider(certificateFilePath).ExportParameters(false), settings);
        }
        #endregion

        #region ECDsaProvider(Cngkey, ECParameters)
        /// <summary>X509CerToCngkey</summary>
        /// <param name="certificateFilePath">X.509鍵(*.cer)</param>
        /// <returns>CngKey（公開鍵）</returns>
        public CngKey X509CerToCngkey(string certificateFilePath)
        {
            return ((ECDsaCng)this.X509CerToProvider(certificateFilePath)).Key;
        }

        /// <summary>X509CerToECParam</summary>
        /// <param name="certificateFilePath">X.509鍵(*.cer)</param>
        /// <returns>ECParameters（公開鍵）</returns>
        public ECParameters X509CerToECParam(string certificateFilePath)
        {
            return this.X509CerToProvider(
                certificateFilePath).ExportParameters(false);
        }

        /// <summary>X509CerToProvider</summary>
        /// <param name="certificateFilePath">X.509鍵(*.cer)</param>
        /// <param name="flg">X509KeyStorageFlags</param>
        /// <returns>ECDsa（公開鍵）</returns>
        public ECDsa X509CerToProvider(
            string certificateFilePath, 
            X509KeyStorageFlags flg = X509KeyStorageFlags.DefaultKeySet)
        {
            // X509KeyStorageFlagsについて
            // PublicKey を取り出すため Exportableは不要
            // ASP.NET（サーバ）からの実行を想定しないため、MachineKeySetは不要
            DigitalSignECDsaX509 dsX509 = new DigitalSignECDsaX509(
                certificateFilePath, "", this.HashAlgorithmName, flg);

            AsymmetricAlgorithm aa = dsX509.PublicKey;
            if (aa is ECDsa)
            {
                return (ECDsa)aa;
            }

            return null;
        }
        #endregion

        #endregion

        #region *.pfx

        #region Jwk
        /// <summary>X509CerToJwk</summary>
        /// <param name="certificateFilePath">X.509鍵(*.pfx)</param>
        /// <param name="password">string</param>
        /// <param name="hashAlgorithmName">HashAlgorithmName</param>
        /// <param name="settings">JsonSerializerSettings</param>
        /// <returns>Jwk公開鍵</returns>
        public string X509PfxToJwk(
            string certificateFilePath, string password,
            HashAlgorithmName hashAlgorithmName,
            JsonSerializerSettings settings = null)
        {
            return this.ParamToJwk( // *.cer is PublicKey -> ExportParameters(false)
                this.X509PfxToProvider(certificateFilePath, password, hashAlgorithmName).ExportParameters(false), settings);
        }
        #endregion

        #region ECDsaProvider(ECParameters)
        /// <summary>X509PfxToParam</summary>
        /// <param name="certificateFilePath">X.509鍵(*.cer)</param>
        /// <param name="password">string</param>
        /// <param name="hashAlgorithmName">HashAlgorithmName</param>
        /// <returns>ECParameters（公開鍵）</returns>
        public ECParameters X509PfxToParam(string certificateFilePath, string password, HashAlgorithmName hashAlgorithmName)
        {
            return this.X509PfxToProvider(certificateFilePath, password, hashAlgorithmName).ExportParameters(false);
        }

        /// <summary>X509CerToProvider</summary>
        /// <param name="certificateFilePath">X.509鍵(*.pfx)</param>
        /// <param name="password">string</param>
        /// <param name="hashAlgorithmName">HashAlgorithmName</param>
        /// <param name="flg">X509KeyStorageFlags</param>
        /// <returns>ECDsa（公開鍵）</returns>
        public ECDsa X509PfxToProvider(
            string certificateFilePath, string password,
            HashAlgorithmName hashAlgorithmName,
            X509KeyStorageFlags flg = X509KeyStorageFlags.DefaultKeySet)
        {
            // X509KeyStorageFlagsについて
            // PublicKey を取り出すため Exportableは不要
            // ASP.NET（サーバ）からの実行を想定しないため、MachineKeySetは不要
            DigitalSignECDsaX509 dsX509 = new DigitalSignECDsaX509(
                certificateFilePath, password, hashAlgorithmName, flg);

            AsymmetricAlgorithm aa = dsX509.PublicKey; // Public
            if (aa is ECDsa)
            {
                return (ECDsa)aa;
            }

            return null;
        }
        #endregion

        #endregion

        #endregion

        // 実用鍵からの変換
        #region ECDsa(Cngkey, ECParameters) ⇔ Jwk 公開鍵

        // <参考>
        // JSON Web Key (JWK)
        // https://openid-foundation-japan.github.io/rfc7517.ja.html
        //   を、"kty":"EC"で検索するとイイ。
        //
        // A.1.  Example Public Keys
        // https://openid-foundation-japan.github.io/rfc7517.ja.html#PublicExample
        // A.2.  Example Private Keys
        // https://openid-foundation-japan.github.io/rfc7517.ja.html#PrivateExample

        // ECCurve support of EccKey.
        // https://github.com/dvsekhvalnov/jose-jwt/issues/105
        // CngKey ⇔ Jwt
        // https://github.com/dvsekhvalnov/jose-jwt/blob/master/jose-jwt/Security/Cryptography/EccKey.cs

        #region Cng

        #region CngToJwk
        /*
        /// <summary>CngToJwk</summary>
        /// <param name="cngkey">CngKey</param>
        /// <param name="settings">JsonSerializerSettings</param>
        /// <returns>Jwk公開鍵</returns>
        public string CngToJwk(
            CngKey cngkey,
            JsonSerializerSettings settings = null)
        {
            EccKey eccKey = EccKey.Generate(cngkey); // ★★ この使い方が誤りらしい。
            Dictionary<string, string> dic = new Dictionary<string, string>();

            dic[JwtConst.kty] = JwtConst.EC; // 必須
            dic[JwtConst.alg] = this.JwtConstESnnn;

            // 楕円曲線
            dic[JwtConst.crv] = this.GetCrvStringFromXCoordinate(eccKey.X);
            // 公開鍵の部分
            dic[JwtConst.x] = CustomEncode.ToBase64UrlString(eccKey.X);
            dic[JwtConst.y] = CustomEncode.ToBase64UrlString(eccKey.Y);
            //if (eccKey.D != null) // 秘密鍵の部分は処理しない
            //{
            //    dic[JwtConst.d] = CustomEncode.ToBase64UrlString(eccKey.D);
            //}
            return this.CreateJwkFromDictionary(dic, settings);
        }
        */
        #endregion

        #region JwkToCng
        /// <summary>JwkToCng</summary>
        /// <param name="jwkString">string</param>
        /// <returns>CngKey（公開鍵）</returns>
        // **CngKey / ECDsaCng は Windows 専用である。**（CA1416）
        //   隠さず、要求する OS を宣言する。net48 には属性が無いため囲む。
#if NETCOREAPP
        [SupportedOSPlatform("windows")]
#endif
        public CngKey JwkToCng(string jwkString)
        {
            // 分からないメンバは、値の型を問わず無視する（RFC 7517 4）。
            //   2026/12/16（#817）より前は、値が配列・オブジェクトのメンバ（key_ops など）があると JsonReaderException だった
            return this.JwkToCng(JwkOperator.ToStringMembers(jwkString));
        }

        /// <summary>JwkToCng</summary>
        /// <param name="jwk">JObject</param>
        /// <returns>CngKey（公開鍵）</returns>
        /// <remarks>
        /// 【jose-jwt 非互換】
        /// 以前は jose-jwt の EccKey.New(x, y) を使用していたが、
        /// jose-jwt への依存を解消するため、BCL のみの実装に変更した。
        /// これに伴い、楕円曲線の決定方法が変わっている。
        /// ・旧：x 座標のバイト長から推測（32→P-256、48→P-384、66→P-521）
        /// ・新：JWK の crv メンバを参照する
        /// 長さによる推測は secp256k1 や Brainpool と区別が付かず、
        /// 誤った曲線の鍵を生成し得るため、crv を必須とした。
        /// なお crv は RFC 7517／RFC 7518 において EC 鍵の必須メンバであり、
        /// 姉妹メソッドの JwkToParam も従来から crv を必須としている。
        /// </remarks>
        // **CngKey / ECDsaCng は Windows 専用である。**（CA1416）
        //   隠さず、要求する OS を宣言する。net48 には属性が無いため囲む。
#if NETCOREAPP
        [SupportedOSPlatform("windows")]
#endif
        public CngKey JwkToCng(Dictionary<string, string> jwk)
        {
            ECParameters ecParams = new ECParameters();

            // 楕円曲線
            ecParams.Curve = this.GetECCurveFromCrvString((string)jwk[JwtConst.crv]);

            // 公開鍵の部分
            ecParams.Q.X = CustomEncode.FromBase64UrlString((string)jwk[JwtConst.x]);
            ecParams.Q.Y = CustomEncode.FromBase64UrlString((string)jwk[JwtConst.y]);

            // ECParameters → CngKey
            ECDsaCng ecDsaCng = new ECDsaCng();
            ecDsaCng.ImportParameters(ecParams);

            return ecDsaCng.Key;
        }
        #endregion

        #endregion

        #region ECParameters

        // ECCurve and ECParameters to Jwt
        // https://github.com/psteniusubi/jose-jwt/blob/master/jose-jwt/jwk/JwkEc.cs

        #region ParamToJwk
        /// <summary>ParamToJwk</summary>
        /// <param name="ecParams">ECParameters</param>
        /// <param name="settings">JsonSerializerSettings</param>
        /// <returns>Jwk公開鍵</returns>
        public string ParamToJwk(
            ECParameters ecParams,
            JsonSerializerSettings settings = null)
        {
            Dictionary<string, string> dic = new Dictionary<string, string>();

            dic[JwtConst.kty] = JwtConst.EC; // 必須
            dic[JwtConst.alg] = this.JwtConstESnnn;

            // 楕円曲線
            dic[JwtConst.crv] = this.GetCrvStringFromECCurve(ecParams.Curve);
            // 公開鍵の部分
            dic[JwtConst.x] = CustomEncode.ToBase64UrlString(ecParams.Q.X);
            dic[JwtConst.y] = CustomEncode.ToBase64UrlString(ecParams.Q.Y);
            //if (ecParams.D != null) // 秘密鍵の部分は処理しない
            //{
            //    dic[JwtConst.d] = CustomEncode.ToBase64UrlString(ecParams.D);
            //}

            return this.CreateJwkFromDictionary(dic, settings);
        }
        #endregion

        #region JwkToParam
        /// <summary>JwkToParam</summary>
        /// <param name="jwkString">string</param>
        /// <returns>ECParameters（公開鍵）</returns>
        public ECParameters JwkToParam(string jwkString)
        {
            // JSON の文法に合わない JWK は断る（RFC 7515 10.12。#890）
            StrictJson.ThrowIfInvalid(jwkString);
            return this.JwkToParam(
                JsonConvert.DeserializeObject<JObject>(jwkString));
        }

        /// <summary>JwkToParam</summary>
        /// <param name="jwkObject">JObject</param>
        /// <returns>ECParameters（公開鍵）</returns>
        public ECParameters JwkToParam(JObject jwkObject)
        {            
            ECParameters ecParams = new ECParameters();

            // 楕円曲線
            ecParams.Curve = this.ECCurveDic[(string)jwkObject[JwtConst.crv]]; 

            // 公開鍵の部分
            ecParams.Q.X = CustomEncode.FromBase64UrlString((string)jwkObject[JwtConst.x]);
            ecParams.Q.Y = CustomEncode.FromBase64UrlString((string)jwkObject[JwtConst.y]);
            //if (jwk.ContainsKey(JwtConst.d)) // 秘密鍵の部分は処理しない
            //{
            //    ecParams.D = CustomEncode.FromBase64UrlString((string)jwk[JwtConst.d]);
            //}

            return ecParams;
        }
        #endregion

        #endregion

        #endregion
        #endregion
    }
}
