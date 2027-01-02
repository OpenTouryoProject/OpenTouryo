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
//* クラス名        ：JwkOperator
//* クラス日本語名  ：JWK の操作（RFC 7638 の指紋・公開鍵だけか）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/10/22  玄人 幸道         新規作成（汎用認証サイトから移した。#634 の A-4）
//*  2026/10/22  玄人 幸道         指紋の JSON のキー名の直書きを JwtConst に寄せた
//*  2026/12/16  玄人 幸道         ToStringMembers を足し、GetString を internal にした（分からないメンバを値の型を問わず無視して読む。RFC 7517 4。#817）
//*  2026/12/31  玄人 幸道         ToPublic が、key_ops の秘密鍵の操作（sign・decrypt・unwrapKey）を、対になる公開鍵の操作（verify・encrypt・wrapKey）に写すようにした（RFC 7517 4.3。#884）
//*  2027/01/02  玄人 幸道         ToStringMembers で、JWK が JSON の文法に合わなければ JsonReaderException にした（StrictJson。RFC 7515 10.12。#890）
//**********************************************************************************

using System;
using System.Collections.Generic;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Touryo.Infrastructure.Public.Str;

namespace Touryo.Infrastructure.Public.Security.Jwt
{
    /// <summary>JWK の操作（RFC 7638 の指紋・公開鍵だけか）</summary>
    /// <remarks>
    /// 指紋は *KeyConverter も kid を作るときに計算しているが、
    /// 自分の JWK を作るときだけで、「この JWK の指紋を取る」口が無かった（#634）。
    /// </remarks>
    public class JwkOperator
    {
        /// <summary>秘密鍵の項目（RFC 7518 6.2.2 / 6.3.2 / 6.4.1）</summary>
        private static readonly string[] PrivateMembers = new string[]
        {
            JwtConst.d, JwtConst.p, JwtConst.q, JwtConst.dp, JwtConst.dq, JwtConst.qi, JwtConst.oth, JwtConst.k
        };

        #region Thumbprint

        /// <summary>JWK の指紋（RFC 7638。ハッシュは SHA-256）</summary>
        /// <param name="jwk">JWK</param>
        /// <returns>BASE64URL(SHA-256(正規化した JSON))。作れなければ空文字</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// DPoP の jkt（RFC 9449 6）は、常にこの SHA-256 の値である。
        /// *KeyConverter が作る kid は、変換器のハッシュに連動する（RS384 なら SHA-384）ので、
        /// kid をそのまま jkt として使ってはならない（照合が黙って落ちる）。
        /// </remarks>
        public static string Thumbprint(JObject jwk)
        {
            return JwkOperator.Thumbprint(jwk, EnumHashAlgorithm.SHA256);
        }

        /// <summary>JWK の指紋（RFC 7638。ハッシュを指定する）</summary>
        /// <param name="jwk">JWK</param>
        /// <param name="hashAlgorithm">ハッシュ</param>
        /// <returns>BASE64URL(hash(正規化した JSON))。作れなければ空文字</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// 必須の項目だけを、辞書順・空白なしの JSON にしてハッシュする（RFC 7638 3.2）。
        ///
        /// | kty | 正規化する項目 |
        /// |---|---|
        /// | RSA | e / kty / n |
        /// | EC | crv / kty / x / y |
        /// | oct | k / kty |
        ///
        /// 秘密鍵の JWK を渡しても、公開鍵の項目だけで計算する（RFC 7638 3.2.1）。
        /// 読めない値でも例外にせず、空文字を返す（外から来る値を扱うため）。
        /// </remarks>
        public static string Thumbprint(JObject jwk, EnumHashAlgorithm hashAlgorithm)
        {
            string canonical = JwkOperator.Canonicalize(jwk);

            if (string.IsNullOrEmpty(canonical))
            {
                return "";
            }

            return CustomEncode.ToBase64UrlString(
                GetHash.GetHashBytes(
                    CustomEncode.StringToByte(canonical, CustomEncode.UTF_8), hashAlgorithm));
        }

        /// <summary>指紋の対象にする JSON を作る（RFC 7638 3.2）</summary>
        /// <param name="jwk">JWK</param>
        /// <returns>正規化した JSON（作れなければ null）</returns>
        private static string Canonicalize(JObject jwk)
        {
            if (jwk == null)
            {
                return null;
            }

            string kty = JwkOperator.GetString(jwk, JwtConst.kty);

            if (kty == JwtConst.RSA)
            {
                string e = JwkOperator.GetString(jwk, JwtConst.e);
                string n = JwkOperator.GetString(jwk, JwtConst.n);

                if (string.IsNullOrEmpty(e) || string.IsNullOrEmpty(n))
                {
                    return null;
                }

                return "{" + JwkOperator.Member(JwtConst.e, e)
                    + "," + JwkOperator.Member(JwtConst.kty, kty)
                    + "," + JwkOperator.Member(JwtConst.n, n) + "}";
            }
            else if (kty == JwtConst.EC)
            {
                string crv = JwkOperator.GetString(jwk, JwtConst.crv);
                string x = JwkOperator.GetString(jwk, JwtConst.x);
                string y = JwkOperator.GetString(jwk, JwtConst.y);

                if (string.IsNullOrEmpty(crv) || string.IsNullOrEmpty(x) || string.IsNullOrEmpty(y))
                {
                    return null;
                }

                return "{" + JwkOperator.Member(JwtConst.crv, crv)
                    + "," + JwkOperator.Member(JwtConst.kty, kty)
                    + "," + JwkOperator.Member(JwtConst.x, x)
                    + "," + JwkOperator.Member(JwtConst.y, y) + "}";
            }
            else if (kty == JwtConst.oct)
            {
                string k = JwkOperator.GetString(jwk, JwtConst.k);

                if (string.IsNullOrEmpty(k))
                {
                    return null;
                }

                return "{" + JwkOperator.Member(JwtConst.k, k)
                    + "," + JwkOperator.Member(JwtConst.kty, kty) + "}";
            }

            // 扱わない鍵の種類
            return null;
        }

        /// <summary>正規化した JSON の 1 メンバ（"名前":"値"）</summary>
        /// <param name="name">メンバ名</param>
        /// <param name="value">値</param>
        /// <returns>"名前":"値"</returns>
        /// <remarks>メンバの並び（辞書順。RFC 7638 3.3）は、呼び出し側の連結の順で決まる。</remarks>
        private static string Member(string name, string value)
        {
            return JsonConvert.ToString(name) + ":" + JsonConvert.ToString(value);
        }

        #endregion

        #region 公開鍵

        /// <summary>公開鍵だけの JWK か（秘密鍵の項目が無いか）</summary>
        /// <param name="jwk">JWK</param>
        /// <returns>秘密鍵の項目が無ければ true（null は false）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// RFC 9449 4.3 : DPoP の証明の jwk に、秘密鍵が入っていてはならない。
        /// 共通鍵（oct の k）も秘密なので、入っていれば false を返す。
        /// </remarks>
        public static bool IsPublicOnly(JObject jwk)
        {
            if (jwk == null)
            {
                return false;
            }

            foreach (string member in JwkOperator.PrivateMembers)
            {
                if (jwk[member] != null)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>key_ops の秘密鍵の操作と、対になる公開鍵の操作（RFC 7517 4.3）</summary>
        private static readonly Dictionary<string, string> PublicKeyOps = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "sign", JwtConst.key_ops_verify }, { "decrypt", "encrypt" }, { "unwrapKey", "wrapKey" }
        };

        /// <summary>秘密鍵の項目を落とした JWK を作る</summary>
        /// <param name="jwk">JWK（秘密鍵でもよい）</param>
        /// <returns>公開鍵の JWK（引数は変えない）</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// 秘密鍵の JWK から、DPoP の証明のヘッダに入れる公開鍵を作るときに使う。
        /// **key_ops の秘密鍵の操作は、対になる公開鍵の操作に写す**（sign → verify、decrypt → encrypt、unwrapKey → wrapKey。
        /// 公開鍵の操作とほかの値はそのまま。写して重なった値は 1 つにする。RFC 7517 4.3。#884）。
        /// 写さないと、秘密鍵の ["sign"] がそのまま残り、受け手（JwsFactory.CreateFromJwk）が検証に使えない鍵になる。
        /// 2026/12/31 までは、key_ops をそのまま残していた。key_ops が配列でなければ、そのまま残す。
        /// </remarks>
        public static JObject ToPublic(JObject jwk)
        {
            if (jwk == null)
            {
                throw new ArgumentNullException(nameof(jwk));
            }

            JObject ret = (JObject)jwk.DeepClone();

            foreach (string member in JwkOperator.PrivateMembers)
            {
                ret.Remove(member);
            }

            JArray ops = ret[JwtConst.key_ops] as JArray;
            if (ops != null)
            {
                JArray mapped = new JArray();
                HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

                foreach (JToken op in ops)
                {
                    JToken value = op;
                    if (op.Type == JTokenType.String && JwkOperator.PublicKeyOps.ContainsKey((string)op))
                    {
                        value = JwkOperator.PublicKeyOps[(string)op];
                    }

                    if (value.Type != JTokenType.String || seen.Add((string)value))
                    {
                        mapped.Add(value);
                    }
                }

                ret[JwtConst.key_ops] = mapped;
            }

            return ret;
        }

        #endregion

        #region internal

        /// <summary>JWK の文字列を読み、値が文字列のメンバだけを辞書にする（#817）</summary>
        /// <param name="jwkString">JWK の JSON</param>
        /// <returns>メンバの名前と値（値が文字列のものだけ）</returns>
        /// <remarks>
        /// **分からないメンバは、値の型（配列・オブジェクト・数）を問わず無視する**（RFC 7517 4）。
        /// 変換器の Dictionary を受ける口に渡すために使う。
        /// JsonConvert.DeserializeObject&lt;Dictionary&lt;string, string&gt;&gt; で読むと、値が配列・オブジェクトのメンバ（key_ops など）で JsonReaderException になる。
        /// 名前が重なれば、最後の値を使う（JObject の既定。RFC 7517 4）。
        /// JSON のオブジェクトでなければ ArgumentException、JSON として読めなければ JsonReaderException。
        /// JSON の文法（RFC 8259）に合わない文字列（一重引用符・引用符の無い名前・末尾のカンマ・コメント）も JsonReaderException（以前は読めた。RFC 7515 10.12。#890）。
        /// **値が文字列でない必須のメンバ（数・配列の crv・x など）も、無いメンバと同じく落とす。**
        /// 使う側（変換器の Dictionary を受ける口）は、無いメンバとして断る（KeyNotFoundException など）。
        /// 以前（Dictionary&lt;string, string&gt; で読んでいたとき）は、値が配列・オブジェクトなら JsonReaderException、数なら文字列にして読んでいた（#817）。
        /// </remarks>
        internal static Dictionary<string, string> ToStringMembers(string jwkString)
        {
            // JSON の文法に合わない入力（一重引用符・引用符の無い名前・末尾のカンマ・コメント）は断る（RFC 7515 10.12。#890）
            StrictJson.ThrowIfInvalid(jwkString);
            JObject jwk = JToken.Parse(jwkString) as JObject;
            if (jwk == null)
            {
                throw new ArgumentException("The JWK is not a JSON object.", nameof(jwkString));
            }

            Dictionary<string, string> ret = new Dictionary<string, string>();
            foreach (JProperty member in jwk.Properties())
            {
                if (member.Value.Type == JTokenType.String)
                {
                    ret[member.Name] = (string)member.Value;
                }
            }
            return ret;
        }

        /// <summary>文字列の項目を読む（文字列でなければ null）</summary>
        /// <param name="jwk">JWK</param>
        /// <param name="name">項目名</param>
        /// <returns>値</returns>
        /// <remarks>JWS_HS* の Init(jwkString) も使う（#817）。</remarks>
        internal static string GetString(JObject jwk, string name)
        {
            JToken token = jwk[name];
            return (token != null && token.Type == JTokenType.String) ? (string)token : null;
        }

        #endregion
    }
}
