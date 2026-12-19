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
//* クラス名        ：JWS_RSnnn
//* クラス日本語名  ：JWS RSnnn生成クラス
//*
//*                  RFC 7515 - JSON Web Signature (JWS)
//*                  > A.2.  Example JWS Using RSASSA-PKCS1-v1_5 SHA-256
//*                  https://tools.ietf.org/html/rfc7515#appendix-A.2
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2019/06/25  西野 大介         新規作成（分割
//*  2026/10/03  玄人 幸道         RSASSA-PSS（PS256 / PS384 / PS512）用の列挙型 PS を追加（#596）
//*  2026/10/15  玄人 幸道         Verify で typ を照合しないことを明示（照合は JWS.Verify(jwt, typ)。#611）
//*  2026/10/16  玄人 幸道         JWSHeader を基底（JWS）へ移した（#615）
//*  2026/10/30  玄人 幸道         Verify で、alg の大文字小文字を区別するようにした（RFC 7515 4.1.1。#643）
//*  2026/12/15  玄人 幸道         Verify で、ヘッダに crit が在れば false にした（RFC 7515 4.1.11。#813）
//*  2026/12/15  玄人 幸道         Verify で、Compact Serialization の形でなければ false にした（RFC 7515 5.2 の手順 1・2・6・7。#814）
//*  2026/12/15  玄人 幸道         Verify で、ヘッダが UTF-8 として正しくなければ false にした（RFC 7515 5.2 の手順 3・RFC 8725 3.7。#820）
//*  2026/12/19  玄人 幸道         ペイロードをバイト列で渡す Create(byte[]) を足し、Create(string) はそれを呼ぶようにした（RFC 7515 2。#826）
//*  2026/12/19  玄人 幸道         署名の本体を CreateWithHeaderJson に移し、Create(byte[]) と、JWS の Create(payload, typ, cty) から呼ぶようにした（#836）
//**********************************************************************************

using System;

using Newtonsoft.Json;

using Touryo.Infrastructure.Public.Str;

namespace Touryo.Infrastructure.Public.Security.Jwt
{
    /// <summary>
    /// JWS RSnnn生成クラス
    /// - RS256 | RSASSA-PKCS1-v1_5 using SHA-256
    /// - RS384 | RSASSA-PKCS1-v1_5 using SHA-384
    /// - RS512 | RSASSA-PKCS1-v1_5 using SHA-512
    /// - PS256 | RSASSA-PSS using SHA-256 and MGF1 with SHA-256
    /// - PS384 | RSASSA-PSS using SHA-384 and MGF1 with SHA-384
    /// - PS512 | RSASSA-PSS using SHA-512 and MGF1 with SHA-512
    /// </summary>
    public abstract class JWS_RSA : JWS
    {
        /// <summary>RS</summary>
        public enum RS : int
        {
            /// <summary>256</summary>
            _256,

            /// <summary>384</summary>
            _384,

            /// <summary>512</summary>
            _512
        }

        /// <summary>PS（RSASSA-PSS）</summary>
        /// <remarks>
        /// 鍵は RS と同じ RSA 鍵で、パディングだけが違う。
        /// RS に足さず分けたのは、既存の RS の switch に PS が紛れ込まないようにするため。
        /// </remarks>
        public enum PS : int
        {
            /// <summary>256</summary>
            _256,

            /// <summary>384</summary>
            _384,

            /// <summary>512</summary>
            _512
        }

        #region mem & prop & constructor

        /// <summary>JwtConst.RSnnn</summary>
        protected string JwtConstRSnnn = "";

        /// <summary>Init</summary>
        /// <param name="jwtConstRSnnn">string</param>
        public void Init(string jwtConstRSnnn)
        {
            this.JwtConstRSnnn = jwtConstRSnnn;
            this.JWSHeader = new JWS_Header() { alg = jwtConstRSnnn };
        }

        #endregion

        #region RSnnn署名・検証

        /// <summary>RSnnnのJWS生成メソッド</summary>
        /// <param name="payloadJson">ペイロード部のJson文字列</param>
        /// <returns>JWSの文字列表現</returns>
        /// <remarks>ペイロードは、文字列を UTF-8 にしたバイト列（Create(byte[]) と同じ道で署名する。#826）。</remarks>
        public override string Create(string payloadJson)
        {
            return this.Create(CustomEncode.StringToByte(payloadJson, CustomEncode.UTF_8));
        }

        /// <summary>RSnnnのJWS生成メソッド（ペイロードをバイト列で渡す版）</summary>
        /// <param name="payload">ペイロード（任意のバイト列。RFC 7515 2 の JWS Payload）</param>
        /// <returns>JWSの文字列表現</returns>
        /// <remarks>自由に利用できる（#826）。振る舞いは JWS.Create(byte[]) の remarks のとおり。</remarks>
        public override string Create(byte[] payload)
        {
            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            return this.CreateWithHeaderJson(payload, JWS.SerializeHeader(this.JWSHeader));
        }

        /// <summary>RSnnnのJWS生成の本体（ヘッダの JSON を受ける）</summary>
        /// <param name="payload">ペイロード（null でない）</param>
        /// <param name="headerJson">ヘッダの JSON</param>
        /// <returns>JWSの文字列表現</returns>
        /// <remarks>Create(byte[]) と、JWS.Create(payload, typ, cty) が呼ぶ（#836）。</remarks>
        protected override string CreateWithHeaderJson(byte[] payload, string headerJson)
        {
            byte[] headerBytes = CustomEncode.StringToByte(headerJson, CustomEncode.UTF_8);
            string headerEncoded = CustomEncode.ToBase64UrlString(headerBytes);

            // ペイロード
            string payloadEncoded = CustomEncode.ToBase64UrlString(payload);

            // 署名
            byte[] temp = CustomEncode.StringToByte(headerEncoded + "." + payloadEncoded, CustomEncode.UTF_8);
            string signEncoded = CustomEncode.ToBase64UrlString(this.Create2(temp)); // 派生を呼ぶ

            return headerEncoded + "." + payloadEncoded + "." + signEncoded;
        }

        /// <summary>RSnnnのJWS検証メソッド</summary>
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
            if (headerObject.alg == this.JwtConstRSnnn)
            {
                byte[] data = CustomEncode.StringToByte(temp[0] + "." + temp[1], CustomEncode.UTF_8);
                byte[] sign = CustomEncode.FromBase64UrlString(temp[2]);
                return this.Verify2(data, sign); // 派生を呼ぶ
            }
            else
            {
                return false;
            }
        }

        /// <summary>Create2</summary>
        /// <param name="data">byte[]</param>
        /// <returns>byte[]</returns>
        protected abstract byte[] Create2(byte[] data);

        /// <summary>Verify2</summary>
        /// <param name="data">byte[]</param>
        /// <param name="sign">byte[]</param>
        /// <returns>bool</returns>
        protected abstract bool Verify2(byte[] data, byte[] sign);

        #endregion
    }
}
