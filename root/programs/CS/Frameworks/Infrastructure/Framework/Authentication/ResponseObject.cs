
//**********************************************************************************
//* Copyright (C) 2007,2016 Hitachi Solutions,Ltd.
//*  2026/12/17  玄人 幸道         Create が expires_in を JSON の数値で入れるようにし、値の型を持つ Create（Dictionary<string, object>）を足した（JARM 2.1。#797）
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

//*  2026/12/15  玄人 幸道         Create（設定を読む版）の XML コメントに、設定の鍵が短いと ArgumentException になることを書いた（#816）
//**********************************************************************************
//* クラス名        ：ResponseObject
//* クラス日本語名  ：ResponseObject
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//* 
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2019/06/26  西野 大介         新規作成
//*  2026/10/12  玄人 幸道         Verifyに、検証鍵（JWS）と期待するiss / audを受けるオーバーロードを追加（#601）。
//*  2026/10/12  玄人 幸道         設定で判定するVerifyでも、認可サーバを兼ねる配備でaudを確認するようにした（#603）。
//*  2026/10/22  玄人 幸道         Verifyの対となるCreateを追加（汎用認証サイトから移した。#634）
//*  2026/10/22  玄人 幸道         Createに、iss と鍵を設定（CmnServerParams）から読む版を追加
//*  2026/10/30  玄人 幸道         Verifyで、error の応答も iss / aud / exp を確かめるようにした（JARM 2.4。#644）
//*  2026/10/30  玄人 幸道         Verifyで、exp が無い・読めない応答を、例外にせず false にした
//*  2026/11/05  玄人 幸道         Verifyで、exp を小数の NumericDate でも読むようにした（#647）
//*  2026/12/12  玄人 幸道         設定を読む Verify で、期待する iss（SpRp_Issuer）が空なら false にした（iss の無い応答を通していた。#779）
//*  2026/12/13  玄人 幸道         jws・iss・aud を受ける Verify：jws が null なら鍵を設定から選ぶことを remarks に書き、
//*                                aud がオブジェクトなどのとき、例外ではなく false にした（CmnJwtToken.ContainsAud で照合する。#786）
//*  2026/12/15  玄人 幸道         nbf が在れば確かめるようにした（error の応答も。RFC 7519 4.1.5。#803）
//**********************************************************************************

using System;
using System.Globalization;
using System.Text;
using System.Linq;
using System.Collections.Generic;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Touryo.Infrastructure.Public.Util;
using Touryo.Infrastructure.Public.Security.Jwt;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>
    /// OAuth2やOIDC(FAPI2)関連のResponseObject処理
    /// 正確には、JWT Secured Authorization Response Mode for OAuth 2.0 (JARM)
    /// </summary>
    public class ResponseObject
    {
        #region Create

        /// <summary>ResponseObject（JARM の response パラメタの値）を作る（設定を読む版）。</summary>
        /// <param name="responseParams">Dictionary（認可応答のパラメタ。code / state、または error など）</param>
        /// <param name="aud">aud（応答を受け取るクライアントの client_id）</param>
        /// <param name="expires">exp（有効期限）</param>
        /// <returns>ResponseObject（JWS）</returns>
        /// <remarks>
        /// 自由に利用できる。iss は CmnServerParams.IssuerId、
        /// 鍵は CmnServerParams.RsaPfxFilePath / RsaPfxPassword（RS256。kid は、その鍵の JWK の kid）。
        /// IssuerId / RsaPfxFilePath が無ければ FrameworkException。
        /// RsaPfxFilePath の RSA の鍵が 2048 ビットより短ければ ArgumentException（RFC 7518 3.3。#816）。
        /// 鍵を替えるなら、jws を受ける版を使う。
        /// expires_in の扱いは、jws を受ける版と同じ（JSON の数値で入れる。#797）。
        /// </remarks>
        public static string Create(Dictionary<string, string> responseParams, string aud, DateTimeOffset expires)
        {
            return ResponseObject.Create(ResponseObject.ToObjectParams(responseParams), aud, expires);
        }

        /// <summary>ResponseObject（JARM の response パラメタの値）を作る（設定を読む版。値の型を持つ）。</summary>
        /// <param name="responseParams">Dictionary（認可応答のパラメタ。値は string か整数）</param>
        /// <param name="aud">aud（応答を受け取るクライアントの client_id）</param>
        /// <param name="expires">exp（有効期限）</param>
        /// <returns>ResponseObject（JWS）</returns>
        /// <remarks>
        /// 自由に利用できる。値の扱いは jws を受ける版（Dictionary&lt;string, object&gt;）と、設定の扱いは
        /// Dictionary&lt;string, string&gt; を受ける版と同じ（#797）。
        /// **第 1 引数に null のリテラルを書くと、Dictionary&lt;string, string&gt; の版と区別できず、コンパイル エラーになる**
        /// （(Dictionary&lt;string, object&gt;)null と書く）。
        /// </remarks>
        public static string Create(Dictionary<string, object> responseParams, string aud, DateTimeOffset expires)
        {
            string iss = CmnServerParams.IssuerId;
            string pfxFilePath = CmnServerParams.RsaPfxFilePath;
            string pfxPassword = CmnServerParams.RsaPfxPassword;

            JWS_RS256_X509 jws = new JWS_RS256_X509(pfxFilePath, pfxPassword);

            // jku は入れない。鍵は kid で引かせる。
            Dictionary<string, string> jwk = JsonConvert.DeserializeObject<Dictionary<string, string>>(
                new RsaPublicKeyConverter(JWS_RSA.RS._256).X509PfxToJwk(pfxFilePath, pfxPassword));
            jws.JWSHeader.kid = jwk[JwtConst.kid];

            return ResponseObject.Create(responseParams, jws, iss, aud, expires);
        }

        /// <summary>ResponseObject（JARM の response パラメタの値）を作る。</summary>
        /// <param name="responseParams">Dictionary（認可応答のパラメタ。code / state、または error など）</param>
        /// <param name="jws">署名に使う、自分（認可サーバ）の鍵。kid は呼び出し側で JWSHeader に入れておく</param>
        /// <param name="iss">iss（自分の Issuer）</param>
        /// <param name="aud">aud（応答を受け取るクライアントの client_id）</param>
        /// <param name="expires">exp（有効期限）</param>
        /// <returns>ResponseObject（JWS）</returns>
        /// <remarks>
        /// 自由に利用できる。Verify の対である（汎用認証サイトから移した。#634）。
        ///
        /// - 応答のパラメタは文字列のまま入れ、iss / aud / exp を足す（JARM 2.1）
        /// - **expires_in は JSON の数値で入れる**（JARM 2.1：数値は JSON の数値で入れる。認可応答で数値のパラメタは expires_in だけ。RFC 6749 4.2.2）。
        ///   値は 0 以上の整数の文字列（"3600"）に限り、そうでなければ ArgumentException。
        ///   2026/12/17 まで、expires_in も文字列（"3600"）で入れていた（#797）
        /// - exp は NumericDate（JSON の数値）で入れる（RFC 7519 2。文字列にしない）
        /// - jku はヘッダに入れない（鍵は kid で引かせる）
        /// - 引数の Dictionary は変えない。iss / aud / exp を持っていても、引数の値で上書きする
        /// 鍵の選び方（どの alg・どの証明書）は、配備の決めなので呼び出し側で持つ。
        /// ほかの数値の（拡張の）パラメタを入れるなら、値の型を持つ版（Dictionary&lt;string, object&gt;）を使う。
        /// </remarks>
        public static string Create(Dictionary<string, string> responseParams,
            JWS jws, string iss, string aud, DateTimeOffset expires)
        {
            return ResponseObject.Create(ResponseObject.ToObjectParams(responseParams), jws, iss, aud, expires);
        }

        /// <summary>ResponseObject（JARM の response パラメタの値）を作る（値の型を持つ）。</summary>
        /// <param name="responseParams">
        /// Dictionary（認可応答のパラメタ）。値は string か整数（int・long など）で、その型のまま JSON に入れる（JARM 2.1）
        /// </param>
        /// <param name="jws">署名に使う、自分（認可サーバ）の鍵。kid は呼び出し側で JWSHeader に入れておく</param>
        /// <param name="iss">iss（自分の Issuer）</param>
        /// <param name="aud">aud（応答を受け取るクライアントの client_id）</param>
        /// <param name="expires">exp（有効期限）</param>
        /// <returns>ResponseObject（JWS）</returns>
        /// <remarks>
        /// 自由に利用できる（#797）。Dictionary&lt;string, string&gt; を受ける版と同じく、iss / aud / exp を足し、引数の Dictionary は変えない。
        /// - **値は string・null・整数（sbyte・byte・short・ushort・int・uint・long・ulong）だけ**。ほか（小数・bool・オブジェクトなど）は ArgumentException
        /// - **expires_in は JSON の数値で入れる**。0 以上の整数か、その文字列（"3600"）に限り、そうでなければ ArgumentException
        /// **第 1 引数に null のリテラルを書くと、Dictionary&lt;string, string&gt; の版と区別できず、コンパイル エラーになる**
        /// （(Dictionary&lt;string, object&gt;)null と書けば ArgumentNullException）。
        /// </remarks>
        public static string Create(Dictionary<string, object> responseParams,
            JWS jws, string iss, string aud, DateTimeOffset expires)
        {
            if (responseParams == null)
            {
                throw new ArgumentNullException(nameof(responseParams));
            }

            if (jws == null)
            {
                throw new ArgumentNullException(nameof(jws));
            }

            if (string.IsNullOrEmpty(iss))
            {
                throw new ArgumentNullException(nameof(iss));
            }

            if (string.IsNullOrEmpty(aud))
            {
                throw new ArgumentNullException(nameof(aud));
            }

            Dictionary<string, object> payload = new Dictionary<string, object>();

            foreach (KeyValuePair<string, object> item in responseParams)
            {
                if (item.Key == OAuth2AndOIDCConst.expires_in)
                {
                    // 数値は JSON の数値で入れる（JARM 2.1。#797）
                    payload[item.Key] = ResponseObject.ToExpiresIn(item.Value, nameof(responseParams));
                }
                else if (item.Value == null || item.Value is string || ResponseObject.IsInteger(item.Value))
                {
                    payload[item.Key] = item.Value;
                }
                else
                {
                    throw new ArgumentException(
                        "The value of '" + item.Key + "' must be a string or an integer.", nameof(responseParams));
                }
            }

            payload[OAuth2AndOIDCConst.iss] = iss;
            payload[OAuth2AndOIDCConst.aud] = aud;
            payload[OAuth2AndOIDCConst.exp] = expires.ToUnixTimeSeconds();

            return jws.Create(JsonConvert.SerializeObject(payload));
        }

        /// <summary>Dictionary&lt;string, string&gt; を、値の型を持つ Dictionary に写す（null はそのまま）</summary>
        /// <param name="responseParams">Dictionary&lt;string, string&gt;</param>
        /// <returns>Dictionary&lt;string, object&gt;</returns>
        private static Dictionary<string, object> ToObjectParams(Dictionary<string, string> responseParams)
        {
            if (responseParams == null)
            {
                return null;
            }

            Dictionary<string, object> objectParams = new Dictionary<string, object>();
            foreach (KeyValuePair<string, string> item in responseParams)
            {
                objectParams[item.Key] = item.Value;
            }
            return objectParams;
        }

        /// <summary>整数の型か</summary>
        /// <param name="value">値</param>
        /// <returns>sbyte・byte・short・ushort・int・uint・long・ulong なら true</returns>
        private static bool IsInteger(object value)
        {
            return value is sbyte || value is byte || value is short || value is ushort
                || value is int || value is uint || value is long || value is ulong;
        }

        /// <summary>expires_in の値を、JSON の数値にする値（0 以上の整数）にする</summary>
        /// <param name="value">値（0 以上の整数か、その文字列）</param>
        /// <param name="paramName">例外に書く引数の名前</param>
        /// <returns>値（ulong）</returns>
        /// <remarks>
        /// expires_in は、秒の数（RFC 6749 4.2.2・5.1）。文字列は、符号も空白も無い 10 進の数字だけを受ける。
        /// 読めない値は ArgumentException（#797）。
        /// </remarks>
        private static ulong ToExpiresIn(object value, string paramName)
        {
            string text = value as string;
            ulong seconds;

            if (text != null)
            {
                if (ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out seconds))
                {
                    return seconds;
                }
            }
            else if (ResponseObject.IsInteger(value))
            {
                long signed;
                if (value is ulong)
                {
                    return (ulong)value;
                }

                signed = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                if (0 <= signed)
                {
                    return (ulong)signed;
                }
            }

            throw new ArgumentException(
                "The value of 'expires_in' must be a non-negative integer (JARM 2.1, RFC 6749 4.2.2).", paramName);
        }

        #endregion

        #region Verify

        // SPRP → (1) → 下流IdP → (2) → 上流IdP
        // SPRP ← (4) ← 下流IdP ← (3) ← 上流IdP
        // (3)で後者のVerifyを使い、(4)で前者のVerifyを使う。
        // （JARM を要求した場合のみ。error の応答も iss / aud / exp を確かめる。JARM 2.4。#644）

        /// <summary>汎用認証サイトの発行したResponseObjectを検証する。</summary>
        /// <param name="response">string</param>
        /// <param name="jobj">out JObject</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 検証鍵・iss・aud は、設定（CmnClientParams / OAuth2AndOIDCParams）から判定する。
        /// aud は、OAuth2AndOIDCParams.ClientID / ClientIDs のいずれかを含むことを確認する（JARM 4.4）。
        /// 2026/10/12 まで、OAuth2AndOIDCParams.JwkSetFilePath が在る配備（認可サーバ兼クライアント）では
        /// aud を確認していなかった（#603）。
        /// **期待する iss（CmnClientParams.Isser。設定 SpRp_Issuer、空なら改名前の SpRp_Isser）が空なら false**
        /// （照合できないため。JARM 2.4 は、iss が期待する発行者であることを確かめ、違えば応答を拒否するとしている）。
        /// 2026/12/12 まで、設定が無いと、iss の無い応答を通していた（#779。iss の在る応答は、以前から false）。
        /// 相手（認可サーバ）の ResponseObject を検証する場合は、jws / iss / aud を受けるオーバーロードを使う（#601）。
        ///
        /// **error の応答も、iss・aud・exp を確かめる**（JARM 2.1・2.4）。通れば true で、エラーの内容は jobj で受け取る。
        /// 2026/10/30 まで、error の応答は署名だけを確かめ、iss・aud・exp を見ずに true を返していた（#644）。
        /// exp が無い・読めない応答は false（例外にしない）。nbf は、在れば確かめる（#803）。
        /// 署名が正しければ、false のときも jobj を返す。**その値は検証されていない**（iss・aud・exp のどれかが合わない）。
        /// </remarks>
        public static bool Verify(string response, out JObject jobj)
        {
            return ResponseObject.VerifyCore(response,
                null, CmnClientParams.Isser,
                // 認可サーバを兼ねる配備（JwkSetFilePath が在る）でも aud を確認する（#603）
                CmnJwtToken.VerifyAudByClientIDs,
                out jobj);
        }

        /// <summary>相手（認可サーバ）の発行したResponseObjectを、指定した検証鍵・iss・audで検証する。</summary>
        /// <param name="response">string</param>
        /// <param name="jws">
        /// 署名の検証に使う、相手（認可サーバ）の鍵（JWS_RS256_Param, JWS_RS256_X509 など）。
        /// null なら、CmnJwtToken.Verify(jwtToken, out jwtPayload) と同じ方法で選ぶ。
        /// </param>
        /// <param name="iss">期待する iss（相手の Issuer）</param>
        /// <param name="aud">期待する aud（相手に登録した、自分の client_id）</param>
        /// <param name="jobj">out JObject</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 自由に利用できる。
        ///
        /// **iss・aud は、渡した値で確かめる**（設定の CmnClientParams.Isser / OAuth2AndOIDCParams.ClientID は見ない）。
        /// **検証鍵は、jws を渡せば設定を見ない。jws が null なら、CmnJwtToken.Verify(jwtToken, out jwtPayload) と同じく設定から選ぶ**
        /// （OAuth2AndOIDCParams.JwkSetFilePath・jwks_uri（JwkSetStore）・CmnClientParams の証明書。#786）。
        /// aud は、認可サーバを兼ねる配備でも必ず確認する（JARM 4.4）。
        /// aud が array の場合は、期待する aud を含むことを確認する。
        /// **aud が文字列でも文字列の配列でもない（オブジェクト・数値、配列にオブジェクトを含むなど）なら false**（RFC 7519 4.1.3）。
        /// 2026/12/13 まで、オブジェクトで例外（ArgumentException など）を投げていた（#786）。
        /// error の応答・exp・false のときの jobj の扱いは、Verify(response, out jobj) と同じ（#644）。
        /// </remarks>
        public static bool Verify(string response,
            JWS jws, string iss, string aud, out JObject jobj)
        {
            if (string.IsNullOrEmpty(iss))
            {
                throw new ArgumentNullException(nameof(iss));
            }

            if (string.IsNullOrEmpty(aud))
            {
                throw new ArgumentNullException(nameof(aud));
            }

            return ResponseObject.VerifyCore(response,
                jws, iss,
                // 文字列、または文字列の配列だけを受ける（RFC 7519 4.1.3）。オブジェクトなどは、例外にせず false（#786）
                audToken => CmnJwtToken.ContainsAud(audToken, new string[] { aud }),
                out jobj);
        }

        /// <summary>ResponseObjectを検証する（共通部分）。</summary>
        /// <param name="response">string</param>
        /// <param name="jws">検証鍵（null なら設定から選ぶ）</param>
        /// <param name="expectedIss">期待する iss</param>
        /// <param name="verifyAud">aud の確認</param>
        /// <param name="jobj">out JObject</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// nbf が在れば、CmnJwtToken.VerifyNbfClaimWithClockSkew で確かめる（未来すぎる・読めない値は false。無ければ見ない。RFC 7519 4.1.5。#803）。
        /// 2026/12/15 まで nbf を読まず、先の時刻の nbf も通していた。 error の応答も同じ。
        /// </remarks>
        private static bool VerifyCore(string response,
            JWS jws, string expectedIss, Func<JToken, bool> verifyAud,
            out JObject jobj)
        {
            // JWS検証
            string jwtPayload = "";
            if (CmnJwtToken.Verify(response, jws, out jwtPayload))
            {
                jobj = ((JObject)JsonConvert.DeserializeObject(jwtPayload));

                #region クレーム検証

                // error の応答も、iss・aud・exp を確かめる（JARM 2.1・2.4。#644）。
                //   2026/10/30 まで、error の応答は署名だけを確かめて true を返していた。
                //   それでは、別のクライアント宛て（aud）・期限の過ぎた（exp）error の応答も受けてしまう。
                // error の応答なら、エラーの内容は jobj で呼び出し側に渡す。

                string iss = (string)jobj[OAuth2AndOIDCConst.iss];
                JToken aud = jobj[OAuth2AndOIDCConst.aud];
                //string iat = (string)jobj[OAuth2AndOIDCConst.iat];

                long unixTimeSeconds = DateTimeOffset.Now.ToUnixTimeSeconds();

                // exp が無い・読めない場合は、例外にせず検証の失敗にする（以前は long.Parse が例外を投げた）。
                // exp は小数の NumericDate も読む（RFC 7519 2。#647）
                // 期待する iss が空なら、照合できないので断る（設定を読む版で、SpRp_Issuer が無いとき。#779）。
                //   2026/12/12 まで、null どうしが一致し、iss の無い応答を通していた
                if (!string.IsNullOrEmpty(expectedIss) && iss == expectedIss &&
                    CmnJwtToken.VerifyExpClaim(jobj[OAuth2AndOIDCConst.exp], unixTimeSeconds) &&
                    // nbf は、在れば時計のずれの許容幅（ClockSkewSeconds）を見て確かめる。読めない値は断る（RFC 7519 4.1.5。#803）。
                    //   2026/12/15 まで nbf を読まず、先の時刻の nbf も通していた
                    (jobj[OAuth2AndOIDCConst.nbf] == null ||
                        CmnJwtToken.VerifyNbfClaimWithClockSkew(jobj[OAuth2AndOIDCConst.nbf], unixTimeSeconds)))
                {
                    if (verifyAud(aud))
                    {
                        return true;
                    }
                    else
                    {
                        // JWTの内容検証に失敗
                    }
                }
                else
                {
                    // JWTの内容検証に失敗
                }

                #endregion
            }
            else
            {
                // JWTの署名検証に失敗
                jobj = null;
            }

            // 認証に失敗
            return false;
        }
        #endregion
    }
}
