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
//* クラス名        ：JwkSet
//* クラス日本語名  ：JwkSet
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2018/08/16  西野 大介         新規作成
//*  2018/11/28  西野 大介         kid不一致問題の解消
//*  2026/12/16  玄人 幸道         ParseJwkSet を足し、keys が重なれば最後の keys だけを使うようにした（以前は連ねて読んでいた。RFC 7517 5。#817）
//*  2026/12/31  玄人 幸道         検証の鍵を kid と alg で選ぶ GetJwkObject(jwkSetObject, kid, alg)・SelectJwkForVerify を追加（2 本以上が当たれば曖昧として使わない。秘密の値を持つ鍵は候補にしない。RFC 7517 4.5。#884）
//*  2027/01/02  玄人 幸道         ParseJwkSet で、JWK Set が JSON の文法に合わなければ JsonReaderException にした（StrictJson。RFC 7515 10.12。#890）
//**********************************************************************************

using System.IO;
using System.Text;
using System.Collections.Generic;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

using Touryo.Infrastructure.Public.IO;
using Touryo.Infrastructure.Public.Str;

namespace Touryo.Infrastructure.Public.Security.Jwt
{
    /// <summary>JwkSet</summary>
    public class JwkSet
    {
        /// <summary>keys</summary>
        public List<JObject> keys = new List<JObject>();

        /// <summary>LoadJwkSet</summary>
        /// <param name="jwkSetFilePath">string</param>
        /// <returns>JwkSet</returns>
        /// <remarks>読み方は ParseJwkSet（keys が重なれば、最後の keys だけを使う。#817）。</remarks>
        public static JwkSet LoadJwkSet(string jwkSetFilePath)
        {
            return JwkSet.ParseJwkSet(
                ResourceLoader.LoadAsString(jwkSetFilePath, Encoding.GetEncoding(CustomEncode.UTF_8)));
        }

        /// <summary>JWK Set の JSON を読む</summary>
        /// <param name="jwkSetString">JWK Set の JSON</param>
        /// <returns>JwkSet（JSON が null なら null）</returns>
        /// <remarks>
        /// **keys が重なれば、字句の上で最後の keys だけを使う**（RFC 7517 5：重なる名前を断るか、最後の値だけを返す読み手を使う）。
        /// 2026/12/16（#817）より前は、JsonConvert.DeserializeObject が初期値の keys のリストに足していき、
        /// **重なる keys の JWK を連ねて読んでいた**（前の keys の JWK も GetJwkObject で引けた）。
        /// 各 JWK の中で重なる名前は、JObject が最後の値を使う（RFC 7517 4）。
        /// **JSON の文法（RFC 8259）に合わない文字列（一重引用符・引用符の無い名前・末尾のカンマ・コメント）は JsonReaderException**（以前は読めた。RFC 7515 10.12。#890）。
        /// </remarks>
        public static JwkSet ParseJwkSet(string jwkSetString)
        {
            // JSON の文法に合わない入力（一重引用符・引用符の無い名前・末尾のカンマ・コメント）は断る（RFC 7515 10.12。#890）
            StrictJson.ThrowIfInvalid(jwkSetString);
            return JsonConvert.DeserializeObject<JwkSet>(
                jwkSetString,
                new JsonSerializerSettings()
                {
                    // 既に在るリストに足さず、置き換える（重なる keys は、最後のものだけが残る。#817）
                    ObjectCreationHandling = ObjectCreationHandling.Replace
                });
        }

        /// <summary>SaveJwkSet</summary>
        /// <param name="jwkSetFilePath">string</param>
        /// <param name="jwkSetObject">JwkSet</param>
        /// <returns>JwkSetString</returns>
        public static void SaveJwkSet(string jwkSetFilePath, JwkSet jwkSetObject)
        {
            // jwkSetObjectのセーブ
            using (StreamWriter sr = File.CreateText(jwkSetFilePath))
            {
                sr.Write(
                    JsonConvert.SerializeObject(
                        jwkSetObject,
                        new JsonSerializerSettings
                        {
                            Formatting = Formatting.Indented,
                            ContractResolver = new CamelCasePropertyNamesContractResolver()
                        }));
            }
        }

        /// <summary>GetJwkObject</summary>
        /// <param name="jwkSetObject">JwkSet</param>
        /// <param name="kid">string</param>
        /// <returns>JObject</returns>
        public static JObject GetJwkObject(JwkSet jwkSetObject, string kid)
        {
            foreach (JObject key in jwkSetObject.keys)
            {
                if ((string)key[JwtConst.kid] == kid)
                {
                    return key;
                }
            }

            return null;
        }

        /// <summary>署名の検証に使う鍵を、kid と alg で選ぶ</summary>
        /// <param name="jwkSetObject">JwkSet</param>
        /// <param name="kid">JWS のヘッダの kid</param>
        /// <param name="alg">JWS のヘッダの alg</param>
        /// <returns>JWK（選べなければ null）</returns>
        /// <remarks>
        /// 自由に利用できる。選び方は SelectJwkForVerify（#884）。
        /// GetJwkObject(jwkSetObject, kid) は、kid が最初に合った鍵を、種類・使い方を問わずに返す（従来どおり）。
        /// </remarks>
        public static JObject GetJwkObject(JwkSet jwkSetObject, string kid, string alg)
        {
            return jwkSetObject == null ? null : JwkSet.SelectJwkForVerify(jwkSetObject.keys, kid, alg);
        }

        /// <summary>署名の検証に使う鍵を、JWK の並びから kid と alg で選ぶ</summary>
        /// <param name="keys">JWK の並び（JWK Set の keys）</param>
        /// <param name="kid">JWS のヘッダの kid</param>
        /// <param name="alg">JWS のヘッダの alg</param>
        /// <returns>JWK（選べなければ null）</returns>
        /// <remarks>
        /// 自由に利用できる（#884）。次のすべてに当たる鍵が**ちょうど 1 本**なら、それを返す。
        /// - kid が同じ（大文字小文字を区別する。RFC 7517 4.5）
        /// - 鍵の種類が alg に合う（JwsFactory.IsSameKeyType。EC は crv まで）
        /// - use・key_ops が署名の検証を表す（JwsFactory.IsUsableForVerify。無ければ受ける）
        /// - 秘密の値を持たない（JwkOperator.IsPublicOnly。公開された鍵の組に秘密鍵・共通鍵が載っていれば、誰でも署名できるので信じない）
        /// **2 本以上が当たれば、曖昧として null**（どれで検証したかを決められない）。
        /// RFC 7517 4.5 は、鍵の組の中では鍵ごとに違う kid を使うべき（SHOULD）とし、kty の違う鍵が同じ kid を持つ例を挙げる。
        /// kty の違う鍵は alg で絞れるので、選べる。
        /// kid・alg が空なら null。HMAC（HS*）の alg は、鍵の種類が合わないので選ばない（公開の鍵の組の共通鍵は使わない）。
        /// </remarks>
        public static JObject SelectJwkForVerify(IEnumerable<JObject> keys, string kid, string alg)
        {
            if (keys == null || string.IsNullOrEmpty(kid) || string.IsNullOrEmpty(alg))
            {
                return null;
            }

            JObject found = null;
            foreach (JObject key in keys)
            {
                JToken token = key == null ? null : key[JwtConst.kid];
                if (token == null || token.Type != JTokenType.String || (string)token != kid)
                {
                    continue;
                }

                if (!JwsFactory.IsSameKeyType(key, alg) || !JwsFactory.IsUsableForVerify(key) || !JwkOperator.IsPublicOnly(key))
                {
                    continue;
                }

                if (found != null)
                {
                    // 曖昧（RFC 7517 4.5）
                    return null;
                }

                found = key;
            }

            return found;
        }

        /// <summary>AddJwkToJwkSet</summary>
        /// <param name="jwkSetObject">JwkSet</param>
        /// <param name="jwkObject">JObject</param>
        /// <returns>jwkSetObject</returns>
        public static JwkSet AddJwkToJwkSet(JwkSet jwkSetObject, JObject jwkObject)
        {
            // kidの重複確認
            bool exist = false;
            foreach (JObject key in jwkSetObject.keys)
            {
                // JObject値、.ToString()しないと一致しない。
                if (key[JwtConst.kid].ToString()
                    == jwkObject[JwtConst.kid].ToString())
                {
                    exist = true;
                }
            }

            if (exist)
            {
                // 既存
            }
            else
            {
                // 追加
                jwkSetObject.keys.Add(jwkObject);
            }

            return jwkSetObject;
        }
    }
}
