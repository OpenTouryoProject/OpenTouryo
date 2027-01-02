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
//*  2026/12/16  玄人 幸道         鍵から作る JWK を JSON にした（以前は一重引用符で JSON でなかった）。JWK から作るとき、use・alg を任意にし、
//*                                分からないメンバを値の型を問わず無視するようにした（RFC 7517 4・4.2・4.4。#817）
//*  2026/12/19  玄人 幸道         ペイロードをバイト列で渡す Create(byte[]) を足し、Create(string) はそれを呼ぶようにした（RFC 7515 2。#826）
//*  2027/01/02  玄人 幸道         Verify・Init で、ヘッダ・JWK が JSON の文法に合わなければ断るようにした（StrictJson。RFC 7515 10.12。#890）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Cryptography;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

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

            // **JWK は JSON のオブジェクトで作る**（RFC 7517 4・RFC 8259 7。RSA・EC の変換器の ParamToJwk と同じ形）。
            //   以前は名前と値を一重引用符で囲んだ文字列で、JSON でなかった（Newtonsoft.Json は読むが、厳しい読み手は読めない。#817）。
            //   kid（RFC 7638 の指紋）は付けない（共通鍵の JWK は、kid で引かせる相手に配るものではない。#817）
            this.JWK = JsonConvert.SerializeObject(new Dictionary<string, string>()
            {
                { JwtConst.kty, JwtConst.oct },
                { JwtConst.use, "sig" },
                { JwtConst.alg, this.JwtConstHSnnn },
                { JwtConst.k, CustomEncode.ToBase64UrlString(key) }
            });
        }

        /// <summary>Init</summary>
        /// <param name="jwkString">string</param>
        /// <remarks>
        /// **kty（oct）と k は必須。use・alg は任意**で、在れば use は sig、alg はこの方式（HS256 など）と一致すること（RFC 7517 4.2・4.4）。
        /// 分からないメンバは、値の型を問わず無視する（RFC 7517 4）。
        /// 2026/12/16（#817）より前は、use・alg も必須で、文字列でない値のメンバ（key_ops の配列など）があると JsonReaderException だった。
        /// JSON として読めない文字列は、以前と同じく JsonReaderException。
        /// **JSON の文法（RFC 8259）に合わない文字列（一重引用符・引用符の無い名前・末尾のカンマ・コメント）も JsonReaderException**（以前は読めた。RFC 7515 10.12。#890）。
        /// </remarks>
        public void Init(string jwkString)
        {
            // alg は派生のコンストラクタで決まるので、ここで作る（#615）。
            this.JWSHeader = new JWS_Header() { alg = this.JwtConstHSnnn };

            // JSON のオブジェクトとして読む（分からないメンバは、値の型を問わず無視する。RFC 7517 4。#817）
            // JSON の文法に合わない入力（一重引用符・引用符の無い名前・末尾のカンマ・コメント）は断る（RFC 7515 10.12。#890）
            StrictJson.ThrowIfInvalid(jwkString);
            JObject jwk = JToken.Parse(jwkString) as JObject;

            if (jwk != null)
            {
                // kty・use・alg の大文字小文字を区別する（RFC 7517 4.1・4.2・4.4。#643）
                // use・alg は任意（RFC 7517 4.2・4.4）。在れば、値が合うこと（#817）
                string kty = JwkOperator.GetString(jwk, JwtConst.kty);
                string k = JwkOperator.GetString(jwk, JwtConst.k);

                if (kty == JwtConst.oct
                    && !string.IsNullOrEmpty(k)
                    && JWS_HMACSHA.IsAbsentOrEqual(jwk, JwtConst.use, "sig")
                    && JWS_HMACSHA.IsAbsentOrEqual(jwk, JwtConst.alg, this.JwtConstHSnnn))
                {
                    // 正しい値
                    byte[] key = CustomEncode.FromBase64UrlString(k);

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

        /// <summary>JWK の任意のメンバが、無いか、文字列で値が一致するか（#817）</summary>
        /// <param name="jwk">JObject</param>
        /// <param name="name">メンバの名前（use・alg）</param>
        /// <param name="expected">在るときに求める値（大文字小文字を区別する。#643）</param>
        /// <returns>無いか一致するなら true。在って文字列でない・値が違うなら false</returns>
        private static bool IsAbsentOrEqual(JObject jwk, string name, string expected)
        {
            if (jwk[name] == null)
            {
                return true;
            }
            return JwkOperator.GetString(jwk, name) == expected;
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
        /// <remarks>ペイロードは、文字列を UTF-8 にしたバイト列（Create(byte[]) と同じ道で署名する。#826）。</remarks>
        public override string Create(string payloadJson)
        {
            return this.Create(CustomEncode.StringToByte(payloadJson, CustomEncode.UTF_8));
        }

        /// <summary>HSXXXのJWS生成メソッド（ペイロードをバイト列で渡す版）</summary>
        /// <param name="payload">ペイロード（任意のバイト列。RFC 7515 2 の JWS Payload）</param>
        /// <returns>JWSの文字列表現</returns>
        /// <remarks>自由に利用できる（#826）。振る舞いは JWS.Create(byte[]) の remarks のとおり。</remarks>
        public override string Create(byte[] payload)
        {
            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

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
            string payloadEncoded = CustomEncode.ToBase64UrlString(payload);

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

            // JSON の文法に合わない入力（一重引用符・引用符の無い名前・末尾のカンマ・コメント）は断る（RFC 7515 10.12。#890）
            StrictJson.ThrowIfInvalid(headerJson);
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
