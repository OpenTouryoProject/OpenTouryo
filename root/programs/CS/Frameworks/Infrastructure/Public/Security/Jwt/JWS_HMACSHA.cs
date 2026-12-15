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
//* クラス名        ：JWS_HMACSHA
//* クラス日本語名  ：RSnnn JWS生成クラス
//*
//*                  RFC 7515 - JSON Web Signature (JWS)
//*                  > A.1.  Example JWS Using HMAC SHA-256
//*                  https://tools.ietf.org/html/rfc7515#appendix-A.1
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2019/06/25  西野 大介         新規作成（分割
//*  2026/10/15  玄人 幸道         JWSHeader を追加し typ を設定できるようにした。
//*                                Verify で typ を照合しないことを明示（照合は JWS.Verify(jwt, typ)。#611）
//*  2026/10/16  玄人 幸道         JWSHeader を基底（JWS）へ移し、Init で作るようにした（#615）
//*  2026/10/30  玄人 幸道         Verify・JWK を受けるコンストラクタで、alg・kty・use の大文字小文字を区別するようにした（RFC 7515 4.1.1・RFC 7517 4.1・4.2・4.4。#643）
//*  2026/11/30  玄人 幸道         Verify の署名の比較を、定数時間（FixedTimeComparer）にした（#735）
//*  2026/12/15  玄人 幸道         Verify で、ヘッダに crit が在れば false にした（RFC 7515 4.1.11。#813）
//*  2026/12/15  玄人 幸道         Verify で、Compact Serialization の形でなければ false にした（RFC 7515 5.2 の手順 1・2・6・7。#814）
//*  2026/12/15  玄人 幸道         鍵がハッシュの出力（HS256 は 32 バイト・HS384 は 48・HS512 は 64）より短ければ、Init で ArgumentException にした（RFC 7518 3.2。#816）
//*  2026/12/15  玄人 幸道         Verify で、ヘッダが UTF-8 として正しくなければ false にした（RFC 7515 5.2 の手順 3・RFC 8725 3.7。#820）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;

using Newtonsoft.Json;

using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Util;

namespace Touryo.Infrastructure.Public.Security.Jwt
{
    /// <summary>RSnnn JWS生成クラス</summary>
    public abstract class JWS_HMACSHA : JWS
    {
        #region mem & prop & constructor

        /// <summary>キー</summary>
        public byte[] Key { get; protected set; }

        /// <summary>検証用JWK</summary>
        /// <remarks>https://mkjwk.org</remarks>
        public string JWK { get; protected set; }

        /// <summary>JwtConst.HSnnn</summary>
        protected string JwtConstHSnnn = "";

        /// <summary>Init</summary>
        /// <param name="key">byte[]</param>
        public void Init(byte[] key)
        {
            // alg は派生のコンストラクタで決まるので、ここで作る（#615）。
            this.JWSHeader = new JWS_Header() { alg = this.JwtConstHSnnn };

            // 鍵の長さ（ハッシュの出力以上）を確かめる（RFC 7518 3.2。#816）
            JwsFactory.RequireAcceptableKeyLength(this.JwtConstHSnnn, key, nameof(key));
            this.Key = key;

            // mkjwk - JSON Web Key Generator
            // https://mkjwk.org
            // JWK - マイクロソフト系技術情報 Wiki > 詳細 > パラメタ(JWA) > Parameters for Symmetric Keys
            // https://techinfoofmicrosofttech.osscons.jp/index.php?JWK#r5be7fb8

            this.JWK = "{ 'kty': 'oct', 'use': 'sig', 'alg': '" + this.JwtConstHSnnn + "', 'k': 'password' }";
            this.JWK = this.JWK.Replace("password", CustomEncode.ToBase64UrlString(key));
        }

        /// <summary>Init</summary>
        /// <param name="jwkString">string</param>
        public void Init(string jwkString)
        {
            // alg は派生のコンストラクタで決まるので、ここで作る（#615）。
            this.JWSHeader = new JWS_Header() { alg = this.JwtConstHSnnn };

            Dictionary<string, string> jwk = new Dictionary<string, string>();
            jwk = JsonConvert.DeserializeObject<Dictionary<string, string>>(jwkString);

            if(jwk.ContainsKey(JwtConst.kty)
                && jwk.ContainsKey(JwtConst.use)
                && jwk.ContainsKey(JwtConst.alg)
                && jwk.ContainsKey(JwtConst.k))
            {
                // 正しいキー
                // kty・use・alg の大文字小文字を区別する（RFC 7517 4.1・4.2・4.4。#643）
                if (jwk[JwtConst.kty] == JwtConst.oct
                && jwk[JwtConst.use] == "sig"
                && jwk[JwtConst.alg] == this.JwtConstHSnnn
                && !string.IsNullOrEmpty(jwk[JwtConst.k]))
                {
                    // 正しい値
                    byte[] key = CustomEncode.FromBase64UrlString(jwk[JwtConst.k]);

                    // 鍵の長さ（ハッシュの出力以上）を確かめる（RFC 7518 3.2。#816）
                    JwsFactory.RequireAcceptableKeyLength(this.JwtConstHSnnn, key, nameof(jwkString));
                    this.JWK = jwkString;
                    this.Key = key;
                    return; // 正常終了
                }
                else { }
            }
            else { }

            // 異常終了
            throw new ArgumentException(
                PublicExceptionMessage.ARGUMENT_INCORRECT,
                "The JWK of " + this.JwtConstHSnnn + " is incorrect.");
        }

        #endregion

        #region HSXXX署名・検証

        /// <summary>HMACSHA生成</summary>
        /// <param name="key">byte[]</param>
        /// <returns>HMAC</returns>
        public abstract HMAC CreateHMACSHA(byte[] key);

        /// <summary>HSXXXのJWS生成メソッド</summary>
        /// <param name="payloadJson">ペイロード部のJson文字列</param>
        /// <returns>JWSの文字列表現</returns>
        public override string Create(string payloadJson)
        {
            // ヘッダー
            string headerJson = JsonConvert.SerializeObject(
                this.JWSHeader,
                new JsonSerializerSettings()
                {
                    Formatting = Formatting.None,
                    NullValueHandling = NullValueHandling.Ignore
                });

            byte[] headerBytes = CustomEncode.StringToByte(headerJson, CustomEncode.UTF_8);
            string headerEncoded = CustomEncode.ToBase64UrlString(headerBytes);

            // ペイロード
            byte[] payloadBytes = CustomEncode.StringToByte(payloadJson, CustomEncode.UTF_8);
            string payloadEncoded = CustomEncode.ToBase64UrlString(payloadBytes);

            // 署名
            byte[] data = CustomEncode.StringToByte(headerEncoded + "." + payloadEncoded, CustomEncode.UTF_8);
            HMAC sa = this.CreateHMACSHA(this.Key);
            string signEncoded = CustomEncode.ToBase64UrlString(sa.ComputeHash(data));

            return headerEncoded + "." + payloadEncoded + "." + signEncoded;
        }

        /// <summary>HSXXXのJWS検証メソッド</summary>
        /// <param name="jwtString">JWSの文字列表現</param>
        /// <returns>署名の検証結果</returns>
        public override bool Verify(string jwtString)
        {
            // 形の壊れた JWS は、読む前に断る（RFC 7515 5.2 の手順 1・2・6・7。#814）
            if (!JWS.IsCompactSerialization(jwtString, JWS.CompactSerializationParts))
            {
                return false;
            }

            string[] temp = jwtString.Split('.');

            // 検証
            // ヘッダは、UTF-8 として正しくなければ断る（RFC 7515 5.2 の手順 3・RFC 8725 3.7。#820）
            string headerJson;
            if (!JWS.TryDecodeUtf8(CustomEncode.FromBase64UrlString(temp[0]), out headerJson))
            {
                return false;
            }

            JWS_Header headerObject = (JWS_Header)JsonConvert.DeserializeObject(headerJson, typeof(JWS_Header));

            // crit に挙がった拡張を処理できなければ断る（RFC 7515 4.1.11。#813）
            if (!JWS.HasUnderstoodCritOrNone(headerJson))
            {
                return false;
            }

            // **typ は照合しない。**（#611）
            //   以前も JWS_Header.typ が readonly で読み込まれず、照合は常に真だった。
            //   その振る舞いを保つ。照合は JWS.Verify(jwtString, typ) で行う。
            // alg の大文字小文字を区別する（RFC 7515 4.1.1。#643）
            if (headerObject.alg == this.JwtConstHSnnn)
            {
                byte[] data = CustomEncode.StringToByte(temp[0] + "." + temp[1], CustomEncode.UTF_8);
                byte[] sign = CustomEncode.FromBase64UrlString(temp[2]);

                HMAC sa = this.CreateHMACSHA(this.Key);

                // 定数時間で比べる（#735。以前は Base64url の文字列にして == で比べていた）
                return FixedTimeComparer.AreEqual(sign, sa.ComputeHash(data));
            }
            else
            {
                return false;
            }
        }

        #endregion
    }
}
