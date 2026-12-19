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

//*  2026/12/17  玄人 幸道         ヘッダの typ だけを照合する HasTyp を足した（署名は見ない。RFC 9068 4 の at+jwt の照合に使う。#805）
//**********************************************************************************
//* クラス名        ：JWS
//* クラス日本語名  ：JWS抽象クラス
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2017/01/10  西野 大介         新規作成
//*  2017/09/08  西野 大介         名前空間の移動（ ---> Security ）
//*  2017/12/25  西野 大介         暗号化ライブラリ追加に伴うコード追加・修正
//*  2018/08/15  西野 大介         jwks_uri & kid 対応
//*  2026/10/15  玄人 幸道         typ を照合する Verify(jwtString, typ) を追加（#611）
//*  2026/10/15  玄人 幸道         typ の読み取りと正規化を JWE からも使えるよう internal にした（#615）
//*  2026/10/16  玄人 幸道         JWSHeader を派生（JWS_RSA / JWS_ECDSA / JWS_HMACSHA）から移した（#615）
//*  2026/12/15  玄人 幸道         ヘッダの crit を確かめる HasUnderstoodCritOrNone を足した（RFC 7515 4.1.11・RFC 7516 4.1.13。#813）
//*  2026/12/15  玄人 幸道         Compact Serialization の形を確かめる IsCompactSerialization を足し、Verify(jwtString, typ) で使うようにした（RFC 7515 5.2 の手順 1・2・6・7。#814）
//*  2026/12/15  玄人 幸道         UTF-8 として正しいときだけ読む TryDecodeUtf8 を足し、GetHeaderTyp で使うようにした（RFC 7515 5.2 の手順 3・RFC 8725 3.7。#820）
//*  2026/12/19  玄人 幸道         ペイロードをバイト列で扱う Create(byte[])・Verify(jwtString, out byte[])・Verify(jwtString, typ, out byte[]) を足した（RFC 7515 2。#826）
//*  2026/12/19  玄人 幸道         ヘッダの typ・cty を引数で渡す Create(payloadJson, typ, cty)・Create(payload, typ, cty) と、派生が署名する CreateWithHeaderJson を足した（#836）
//*  2026/12/19  玄人 幸道         ヘッダの jwk も引数で渡す Create(payloadJson, typ, cty, jwk)・Create(payload, typ, cty, jwk) を足した（DPoPProof が署名器のヘッダを書き換えないように。#837）
//*  2026/12/19  玄人 幸道         インスタンスはスレッドセーフでない前提を remarks に書き、「並行しても混ざらない」という書き方を改めた（#839）
//**********************************************************************************

using System;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Util;

namespace Touryo.Infrastructure.Public.Security.Jwt
{
    /// <summary>JWS</summary>
    /// <remarks>
    /// **インスタンスはスレッドセーフでない**（#839）。派生（JWS_RS*・JWS_PS*・JWS_ES*）は、作るときに作った鍵のオブジェクト（.NET の RSA・ECDsa）を
    /// 呼び出しの間で使い回し、.NET はそのインスタンスのメンバーをスレッドセーフと約束していない。JWSHeader も、書き換えられる共有の状態である。
    /// **並行して使うなら、スレッドごと（呼び出しごと）にインスタンスを作る**（鍵は JWK・RSAParameters などで持ち、そこから作る）。
    /// </remarks>
    public abstract class JWS
    {
        /// <summary>JWSHeader</summary>
        /// <remarks>
        /// 署名の前に typ などを設定できる（#611）。
        /// alg は方式ごとに決まるので、派生（JWS_RSA / JWS_ECDSA / JWS_HMACSHA）の Init で作る。
        /// 以前は派生ごとに持っていた（JWS_HMACSHA には無かった）のを、基底に移した（#615）。
        /// </remarks>
        public JWS_Header JWSHeader { get; protected set; }

        /// <summary>JWS生成メソッド</summary>
        /// <param name="payloadJson">ペイロード部のJson文字列</param>
        /// <returns>JWSの文字列表現</returns>
        public abstract string Create(string payloadJson);

        /// <summary>JWS生成メソッド（ペイロードをバイト列で渡す版）</summary>
        /// <param name="payload">ペイロード（任意のバイト列。RFC 7515 2 の JWS Payload）</param>
        /// <returns>JWSの文字列表現</returns>
        /// <remarks>
        /// 自由に利用できる（#826）。ペイロードは、UTF-8 の文字列でなくてもよい（RFC 7515 2：任意のオクテット列）。
        /// 部品の派生（JWS_RSA・JWS_ECDSA・JWS_HMACSHA）が実装し、Create(string) はこの版を呼ぶ。
        /// **ヘッダは JWSHeader のまま**で、typ の初期値は "JWT" である。JWT でないペイロードなら、署名の前に
        /// JWSHeader.typ を null（出さない）か用途の値にし、要るなら JWSHeader.cty（ペイロードの種類。RFC 7515 4.1.10）を設定する。
        /// **Create(null) は、Create(string) と Create(byte[]) のどちらか決まらずコンパイル エラーになる**（どちらも null は受けない）。
        /// 利用者が JWS を直に派生したクラスは、この版を実装しなければ NotSupportedException になる
        /// （抽象にすると、既存の派生がビルドできなくなるため。2026/12/19 に足した）。
        /// </remarks>
        public virtual string Create(byte[] payload)
        {
            throw new NotSupportedException(
                "Create(byte[]) is not implemented by " + this.GetType().FullName + ".");
        }

        /// <summary>JWS生成メソッド（ヘッダの typ・cty を引数で渡す版）</summary>
        /// <param name="payloadJson">ペイロード部のJson文字列（UTF-8 のバイト列にして署名する）</param>
        /// <param name="typ">ヘッダの typ（RFC 7515 4.1.9）。null なら出さない。値は確かめず、空文字列もそのまま出す（インスタンスのヘッダに設定したときと同じ）</param>
        /// <param name="cty">ヘッダの cty（RFC 7515 4.1.10）。null なら出さない。値は確かめず、空文字列もそのまま出す（インスタンスのヘッダに設定したときと同じ）</param>
        /// <returns>JWSの文字列表現</returns>
        /// <remarks>振る舞いは Create(payload, typ, cty) の remarks のとおり（#836）。</remarks>
        public string Create(string payloadJson, string typ, string cty)
        {
            if (payloadJson == null)
            {
                throw new ArgumentNullException(nameof(payloadJson));
            }

            return this.Create(CustomEncode.StringToByte(payloadJson, CustomEncode.UTF_8), typ, cty);
        }

        /// <summary>JWS生成メソッド（ペイロードをバイト列で、ヘッダの typ・cty を引数で渡す版）</summary>
        /// <param name="payload">ペイロード（任意のバイト列。RFC 7515 2 の JWS Payload）</param>
        /// <param name="typ">ヘッダの typ（RFC 7515 4.1.9）。null なら出さない。値は確かめず、空文字列もそのまま出す（インスタンスのヘッダに設定したときと同じ）</param>
        /// <param name="cty">ヘッダの cty（RFC 7515 4.1.10）。null なら出さない。値は確かめず、空文字列もそのまま出す（インスタンスのヘッダに設定したときと同じ）</param>
        /// <returns>JWSの文字列表現</returns>
        /// <remarks>
        /// 自由に利用できる（#836）。**JWSHeader（インスタンスのヘッダ）は書き換えない。**
        /// その写しの typ・cty を引数の値にして署名するので、値が後の呼び出しに残らない（ヘッダを書き換える形と違い、署名の間にほかの呼び出しへ値が漏れない）。
        /// インスタンスはスレッドセーフでない（クラスの remarks。#839）。並行して使うなら、スレッドごとに作る。
        /// typ・cty のほかの値（alg・kid・jku・jwk）は JWSHeader のとおり。JWSHeader の typ・cty を設定しておく従来の形も、そのまま使える。
        /// **Create(null, typ, cty) は、string と byte[] の版のどちらか決まらずコンパイル エラーになる**（どちらも null は受けない）。
        /// JWSHeader が null（利用者の派生が設定していない）なら InvalidOperationException。
        /// 部品の派生（JWS_RSA・JWS_ECDSA・JWS_HMACSHA）は CreateWithHeaderJson を実装する。
        /// 利用者が JWS を直に派生したクラスは、CreateWithHeaderJson を実装しなければ NotSupportedException になる。
        /// 部品の派生をさらに派生し、Create(byte[]) を上書きしているクラスでは、この版はその上書きを通らない。
        /// </remarks>
        public string Create(byte[] payload, string typ, string cty)
        {
            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            if (this.JWSHeader == null)
            {
                throw new InvalidOperationException("JWSHeader is not set.");
            }

            return this.CreateWithHeaderCopy(payload, typ, cty, false, null);
        }

        /// <summary>JWS生成メソッド（ヘッダの typ・cty・jwk を引数で渡す版）</summary>
        /// <param name="payloadJson">ペイロード部のJson文字列（UTF-8 のバイト列にして署名する）</param>
        /// <param name="typ">ヘッダの typ（RFC 7515 4.1.9）。null なら出さない。値は確かめず、空文字列もそのまま出す</param>
        /// <param name="cty">ヘッダの cty（RFC 7515 4.1.10）。null なら出さない。値は確かめず、空文字列もそのまま出す</param>
        /// <param name="jwk">ヘッダの jwk（RFC 7515 4.1.3。署名に使う鍵の公開鍵）。null なら出さない。秘密鍵の項目が在れば ArgumentException</param>
        /// <returns>JWSの文字列表現</returns>
        /// <remarks>振る舞いは Create(payload, typ, cty, jwk) の remarks のとおり（#837）。</remarks>
        public string Create(string payloadJson, string typ, string cty, JObject jwk)
        {
            if (payloadJson == null)
            {
                throw new ArgumentNullException(nameof(payloadJson));
            }

            return this.Create(CustomEncode.StringToByte(payloadJson, CustomEncode.UTF_8), typ, cty, jwk);
        }

        /// <summary>JWS生成メソッド（ペイロードをバイト列で、ヘッダの typ・cty・jwk を引数で渡す版）</summary>
        /// <param name="payload">ペイロード（任意のバイト列。RFC 7515 2 の JWS Payload）</param>
        /// <param name="typ">ヘッダの typ（RFC 7515 4.1.9）。null なら出さない。値は確かめず、空文字列もそのまま出す</param>
        /// <param name="cty">ヘッダの cty（RFC 7515 4.1.10）。null なら出さない。値は確かめず、空文字列もそのまま出す</param>
        /// <param name="jwk">ヘッダの jwk（RFC 7515 4.1.3。署名に使う鍵の公開鍵）。null なら出さない。秘密鍵の項目が在れば ArgumentException</param>
        /// <returns>JWSの文字列表現</returns>
        /// <remarks>
        /// 自由に利用できる（#837）。Create(payload, typ, cty) と同じく、**JWSHeader（インスタンスのヘッダ）は書き換えない**。
        /// その写しの typ・cty・jwk を引数の値にして署名するので、値が後の呼び出しに残らない（インスタンスはスレッドセーフでない：クラスの remarks。#839）
        /// （DPoP の証明（DPoPProof.Create）は、この版で typ と jwk を入れる）。
        /// typ・cty・jwk のほかの値（alg・kid・jku）は JWSHeader のとおり。JWSHeader.jwk は使わない。
        /// **jwk に秘密鍵の項目（d・p・q・dp・dq・qi・oth・k。JwkOperator.IsPublicOnly）が在れば ArgumentException**
        /// （RFC 7515 4.1.3 の jwk は公開鍵。秘密鍵をヘッダに出さない。JWSHeader.jwk に設定する従来の形は確かめない）。
        /// jwk が、署名に使う鍵と組かは確かめない（組でなければ、受ける側の検証で断られる）。jwk は書き換えずに JSON にする。
        /// **Create(null, typ, cty, jwk) は、string と byte[] の版のどちらか決まらずコンパイル エラーになる**（どちらも null は受けない）。
        /// JWSHeader が null なら InvalidOperationException、実装しない派生は NotSupportedException（Create(payload, typ, cty) と同じ）。
        /// </remarks>
        public string Create(byte[] payload, string typ, string cty, JObject jwk)
        {
            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            if (jwk != null && !JwkOperator.IsPublicOnly(jwk))
            {
                throw new ArgumentException(PublicExceptionMessage.ARGUMENT_INCORRECT, nameof(jwk));
            }

            if (this.JWSHeader == null)
            {
                throw new InvalidOperationException("JWSHeader is not set.");
            }

            return this.CreateWithHeaderCopy(payload, typ, cty, true, jwk);
        }

        /// <summary>ヘッダの写しに typ・cty（と jwk）を入れて、JWS を作る。</summary>
        /// <param name="payload">ペイロード（null でない）</param>
        /// <param name="typ">typ（null なら出さない）</param>
        /// <param name="cty">cty（null なら出さない）</param>
        /// <param name="replaceJwk">jwk を引数の値にするか（false なら JWSHeader.jwk のまま）</param>
        /// <param name="jwk">jwk（replaceJwk が true のとき。null なら出さない）</param>
        /// <returns>JWSの文字列表現</returns>
        private string CreateWithHeaderCopy(byte[] payload, string typ, string cty, bool replaceJwk, JObject jwk)
        {
            JWS_Header header = this.JWSHeader.ShallowCopy();
            header.typ = typ;
            header.cty = cty == null ? null : new JValue(cty);

            if (replaceJwk)
            {
                header.jwk = jwk;
            }

            return this.CreateWithHeaderJson(payload, JWS.SerializeHeader(header));
        }

        /// <summary>ヘッダの JSON とペイロードから、JWS を作る（派生が署名する）。</summary>
        /// <param name="payload">ペイロード（null でない）</param>
        /// <param name="headerJson">ヘッダの JSON（SerializeHeader で作ったもの）</param>
        /// <returns>JWSの文字列表現</returns>
        /// <remarks>
        /// 部品の派生（JWS_RSA・JWS_ECDSA・JWS_HMACSHA）が実装し、Create(byte[])・Create(payload, typ, cty) が呼ぶ（#836）。
        /// 抽象にすると、利用者が JWS を直に派生したクラスがビルドできなくなるので、既定は NotSupportedException にした。
        /// </remarks>
        protected virtual string CreateWithHeaderJson(byte[] payload, string headerJson)
        {
            throw new NotSupportedException(
                "CreateWithHeaderJson is not implemented by " + this.GetType().FullName + ".");
        }

        /// <summary>ヘッダを JSON にする（null の値は出さない）。</summary>
        /// <param name="header">JWS_Header か JWE_Header</param>
        /// <returns>ヘッダの JSON</returns>
        internal static string SerializeHeader(object header)
        {
            return JsonConvert.SerializeObject(
                header,
                new JsonSerializerSettings()
                {
                    Formatting = Formatting.None,
                    NullValueHandling = NullValueHandling.Ignore
                });
        }

        /// <summary>JWS検証メソッド</summary>
        /// <param name="jwtString">JWSの文字列表現</param>
        /// <returns>署名の検証結果</returns>
        /// <remarks>
        /// **typ は照合しない。**（#611）
        /// 以前は JWS_Header.typ が readonly で、ヘッダの typ が読み込まれず常に "JWT" に見えたため、
        /// typ の照合は実際には効いていなかった。その振る舞いをそのまま保つ。
        /// typ を照合したいときは Verify(jwtString, typ) を使う。
        /// **ヘッダに crit が在れば false**（部品が理解する拡張は無い。RFC 7515 4.1.11。#813。2026/12/15 までは crit を見ずに通していた）。
        /// 派生（JWS_RSA・JWS_ECDSA・JWS_HMACSHA）は、HasUnderstoodCritOrNone で確かめる。
        /// **Compact Serialization の形でなければ false**（区切りがちょうど 2 つでない、各部分が base64url の文字だけでない（末尾の = も）など。
        /// RFC 7515 5.2 の手順 1・2・6・7。#814。2026/12/15 までは、4 つ目から後の部分や、= の付いた署名を受け、形によっては例外を投げていた）。
        /// 派生は、IsCompactSerialization で確かめる。
        /// </remarks>
        public abstract bool Verify(string jwtString);

        /// <summary>
        /// JWS検証メソッド（typ の照合パート）
        /// 本体の検証は派生で定義されるVerify(string jwtString)で行う。
        /// </summary>
        /// <param name="jwtString">JWSの文字列表現</param>
        /// <param name="typ">
        /// 期待する typ（例: JwtConst.AT_JWT、JwtConst.JWT）。
        /// null または空文字なら照合せず、Verify(jwtString) と同じ。
        /// </param>
        /// <returns>署名と typ の検証結果</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// 照合の規則（RFC 7515 4.1.9）
        /// - 大文字・小文字を区別しない
        /// - "/" を含まない値は "application/" を前に付けて比べる
        /// - （"at+jwt" と "application/at+jwt" は同じ）
        /// - **ヘッダに typ が無ければ不一致**（期待値を指定したときだけ）
        /// RFC 9068 のリソース サーバは、access_token を JwtConst.AT_JWT で検証する。
        /// **ヘッダに crit が在れば false**（Verify(jwtString) と同じ。RFC 7515 4.1.11。#813）。
        /// **Compact Serialization の形でなければ、typ を読む前に false**（Verify(jwtString) と同じ。RFC 7515 5.2。#814）。
        /// </remarks>
        public bool Verify(string jwtString, string typ)
        {
            // 形の壊れた JWS は、ヘッダを読む前に断る（RFC 7515 5.2 の手順 1・2。#814）
            if (!JWS.IsCompactSerialization(jwtString, JWS.CompactSerializationParts))
            {
                return false;
            }

            if (string.IsNullOrEmpty(typ))
            {
                return this.Verify(jwtString);
            }

            string actual = JWS.GetHeaderTyp(jwtString);

            if (actual == null || JWS.NormalizeTyp(actual) != JWS.NormalizeTyp(typ))
            {
                return false;
            }

            return this.Verify(jwtString);
        }

        /// <summary>JWS検証メソッド（ペイロードをバイト列で返す版）</summary>
        /// <param name="jwtString">JWSの文字列表現</param>
        /// <param name="payload">署名を確かめたペイロードのバイト列（失敗なら空の配列）</param>
        /// <returns>署名の検証結果</returns>
        /// <remarks>
        /// 自由に利用できる（#826）。確かめは Verify(jwtString) と同じ（typ を照合しない）。
        /// **通ったときだけ、ペイロードを base64url から戻して返す**（UTF-8 としては確かめない。RFC 7515 2：任意のオクテット列）。
        /// 例外の扱いも Verify(jwtString) と同じ（派生によっては、読めない JWS で例外を投げる）。
        /// Verify(jwtString) が true でも、Compact Serialization の形でなければ false と空の配列を返す（形を確かめずに true を返す派生のため）。
        /// </remarks>
        public bool Verify(string jwtString, out byte[] payload)
        {
            return JWS.ReadPayloadIfVerified(this.Verify(jwtString), jwtString, out payload);
        }

        /// <summary>JWS検証メソッド（typ の照合付き。ペイロードをバイト列で返す版）</summary>
        /// <param name="jwtString">JWSの文字列表現</param>
        /// <param name="typ">期待する typ。null または空文字なら照合せず、Verify(jwtString, out payload) と同じ</param>
        /// <param name="payload">署名を確かめたペイロードのバイト列（失敗なら空の配列）</param>
        /// <returns>署名と typ の検証結果</returns>
        /// <remarks>自由に利用できる（#826）。確かめは Verify(jwtString, typ) と同じ。ペイロードの返し方は Verify(jwtString, out payload) と同じ。</remarks>
        public bool Verify(string jwtString, string typ, out byte[] payload)
        {
            return JWS.ReadPayloadIfVerified(this.Verify(jwtString, typ), jwtString, out payload);
        }

        /// <summary>検証が通ったときだけ、ペイロードを戻す</summary>
        /// <param name="verified">検証の結果</param>
        /// <param name="jwtString">JWSの文字列表現</param>
        /// <param name="payload">ペイロードのバイト列（通らなければ空の配列）</param>
        /// <returns>verified で、かつ Compact Serialization の形なら true</returns>
        private static bool ReadPayloadIfVerified(bool verified, string jwtString, out byte[] payload)
        {
            // 部品の派生は、検証の中で形を確かめる。利用者が直に派生したクラスは、確かめずに true を返しうる。
            if (!verified || !JWS.IsCompactSerialization(jwtString, JWS.CompactSerializationParts))
            {
                payload = new byte[0];
                return false;
            }

            payload = CustomEncode.FromBase64UrlString(jwtString.Split('.')[1]);
            return true;
        }

        /// <summary>ヘッダの typ が、期待する値か（署名は見ない）</summary>
        /// <param name="jwtString">JWS / JWE の文字列表現（Compact Serialization）</param>
        /// <param name="typ">期待する typ（例: JwtConst.AT_JWT）</param>
        /// <returns>ヘッダに typ が在り、期待する値と一致すれば true</returns>
        /// <remarks>
        /// 自由に利用できる。照合の規則は Verify(jwtString, typ) と同じ（RFC 7515 4.1.9。大文字・小文字を区別しない、
        /// "/" を含まない値は "application/" を前に付けて比べる。"at+jwt" と "application/at+jwt" は同じ）。
        /// **ヘッダに typ が無い・文字列でない、Compact Serialization（JWS の 3 つ・JWE の 5 つの区切り）でない、
        /// ヘッダが UTF-8 の JSON として読めないなら false**（例外にしない）。
        /// JWE（Nested JWT）なら、外側（JWE）のヘッダの typ を見る（中の JWS のヘッダは見ない）。
        /// 署名の検証は別に行うこと（鍵を選ぶ処理と組み合わせるため。AccessToken.Verify の requireAtJwt。#805）。
        /// </remarks>
        public static bool HasTyp(string jwtString, string typ)
        {
            if (string.IsNullOrEmpty(typ))
            {
                throw new ArgumentNullException(nameof(typ));
            }

            if (!JWS.IsCompactSerialization(jwtString, JWS.CompactSerializationParts)
                && !JWS.IsCompactSerialization(jwtString, JWE.CompactSerializationParts))
            {
                return false;
            }

            string actual;
            try
            {
                actual = JWS.GetHeaderTyp(jwtString);
            }
            catch (JsonException)
            {
                // ヘッダが JSON として読めない
                return false;
            }

            return actual != null && JWS.NormalizeTyp(actual) == JWS.NormalizeTyp(typ);
        }

        /// <summary>ヘッダの typ を、ヘッダの JSON から直接読む</summary>
        /// <param name="jwtString">JWS / JWE の文字列表現（先頭の区切りがヘッダ）</param>
        /// <returns>typ（無い、または文字列でなければ null）</returns>
        /// <remarks>
        /// JWS_Header に読み込むと、typ が無いときも初期値（"JWT"）に見えてしまうため、
        /// 「無い」を見分けるには JSON を直接読む必要がある。
        /// JWE.Decrypt(jwtString, typ, out payloadJson) からも使う（#615）。
        /// ヘッダが UTF-8 として正しくなければ null（照合は不一致になる。RFC 7515 5.2 の手順 3。#820）。
        /// </remarks>
        internal static string GetHeaderTyp(string jwtString)
        {
            string header = jwtString.Split('.')[0];
            string headerJson;
            if (!JWS.TryDecodeUtf8(CustomEncode.FromBase64UrlString(header), out headerJson))
            {
                return null;
            }

            JObject headerObject = JObject.Parse(headerJson);

            JToken typ = headerObject["typ"];
            return (typ != null && typ.Type == JTokenType.String) ? (string)typ : null;
        }

        /// <summary>壊れたバイト列で例外を投げる UTF-8（置き換え文字にしない）</summary>
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        /// <summary>バイト列を、UTF-8 として正しいときだけ文字列にする</summary>
        /// <param name="bytes">base64url を戻したバイト列（ヘッダ・本文・JWE の平文）</param>
        /// <param name="text">文字列（正しくなければ null）</param>
        /// <returns>UTF-8 として正しければ true</returns>
        /// <remarks>
        /// RFC 7515 5.2 の手順 3・RFC 7516 5.2 の手順 3（ヘッダは UTF-8 の JSON）、
        /// RFC 8725 3.7（UTF-8 だけを使い、ほかの符号化を認めない）。
        /// CustomEncode.ByteToString（Encoding.UTF8）は、正しくないバイト列を置き換え文字（U+FFFD）にして読むので、
        /// JOSE のヘッダ・本文には使わない（#820。ByteToString はほかの用途にも使うので変えない）。
        /// null は false。空のバイト列は空の文字列で true。
        /// </remarks>
        internal static bool TryDecodeUtf8(byte[] bytes, out string text)
        {
            text = null;
            if (bytes == null)
            {
                return false;
            }

            try
            {
                text = JWS.StrictUtf8.GetString(bytes);
                return true;
            }
            catch (DecoderFallbackException)
            {
                return false;
            }
        }

        /// <summary>JWS の Compact Serialization の部分の数（ヘッダ・本文・署名）</summary>
        internal const int CompactSerializationParts = 3;

        /// <summary>JWS・JWE の文字列が、Compact Serialization の形か</summary>
        /// <param name="compact">JWS・JWE の文字列表現</param>
        /// <param name="parts">部分の数（JWS は 3：JWS の検証から。JWE は 5：JWE.Decrypt から。#818）</param>
        /// <returns>形が正しければ true</returns>
        /// <remarks>
        /// RFC 7515 5.2 の手順 1（区切りはちょうど 2 つ）・手順 2・6・7（base64url は、改行・空白・ほかの文字を含まない）、
        /// RFC 7515 2（base64url は末尾の = を除く）。JWE の Compact Serialization は RFC 7516 7.1（5 つの部分）。
        /// 次のどれかに当たれば false（#814。JWE は #818）。
        /// - null・空
        /// - 部分の数（区切りの数 + 1）が parts でない
        /// - 部分に、A-Z・a-z・0-9・-・_ 以外の文字がある（=・+・/・空白・改行を含む）
        /// - 部分の長さを 4 で割って 1 余る（base64url として在りえない長さ）
        /// - 先頭（ヘッダ）の部分が空（ヘッダは JSON のオブジェクトなので空にならない）
        /// ほかの部分の空（本文が空の JWS など）は、形としては受け、署名の検証などで断る。
        /// CustomEncode.FromBase64UrlString は寛容に読む（=・空白などを受ける）ので、その前に確かめる。
        /// </remarks>
        internal static bool IsCompactSerialization(string compact, int parts)
        {
            if (string.IsNullOrEmpty(compact))
            {
                return false;
            }

            string[] segments = compact.Split('.');
            if (segments.Length != parts || segments[0].Length == 0)
            {
                return false;
            }

            foreach (string segment in segments)
            {
                if (segment.Length % 4 == 1)
                {
                    return false;
                }

                foreach (char c in segment)
                {
                    if (!(('A' <= c && c <= 'Z') || ('a' <= c && c <= 'z') || ('0' <= c && c <= '9') || c == '-' || c == '_'))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// 部品が理解して処理する、crit の拡張の名前（今は無い）
        /// </summary>
        /// <remarks>
        /// b64（RFC 7797）などを実装するときに足す。名前を足すだけでは処理にならないので、処理と一緒に足すこと（#813）。
        /// </remarks>
        private static readonly string[] UnderstoodCritical = new string[0];

        /// <summary>RFC 7515・7516・7518 が定義するヘッダのパラメタ（crit に挙げてはならない）</summary>
        private static readonly string[] DefinedHeaderParameters = new string[]
        {
            "alg", "jku", "jwk", "kid", "x5u", "x5c", "x5t", "x5t#S256", "typ", "cty", "crit",
            "enc", "zip", "epk", "apu", "apv", "iv", "tag", "p2s", "p2c"
        };

        /// <summary>ヘッダの crit が無いか、部品が理解する拡張だけを正しく挙げているか</summary>
        /// <param name="headerJson">ヘッダ（JOSE Header）の JSON</param>
        /// <returns>crit が無い、または受けてよい crit なら true。断るべきなら false</returns>
        /// <remarks>
        /// RFC 7515 4.1.11（JWE は RFC 7516 4.1.13）：受け手は、crit に挙がった拡張を理解して処理できなければ、
        /// JWS・JWE を無効として断る（MUST）。crit は空でない文字列の配列で、この仕様が定義する名前を挙げず、
        /// 挙げた名前はヘッダに在る（MUST）。
        /// 部品が理解する拡張は今は無いので、**crit が在れば、値の形に関わらず false**（#813）。
        /// 定義済みの名前・ヘッダに無い名前の確かめは、UnderstoodCritical に名前を足したときに初めて効く（今は、その前に false になる）。
        /// 名前を足すときは、それらの分岐を通るテストも足すこと。
        /// 名前の比較は大文字・小文字を区別する。
        /// </remarks>
        internal static bool HasUnderstoodCritOrNone(string headerJson)
        {
            JObject header = JObject.Parse(headerJson);
            JProperty crit = header.Property("crit");

            if (crit == null)
            {
                return true;
            }

            JArray names = crit.Value as JArray;

            if (names == null || names.Count == 0)
            {
                return false;
            }

            foreach (JToken name in names)
            {
                if (name.Type != JTokenType.String)
                {
                    return false;
                }

                string n = (string)name;

                if (System.Array.IndexOf(JWS.DefinedHeaderParameters, n) >= 0
                    || System.Array.IndexOf(JWS.UnderstoodCritical, n) < 0
                    || header.Property(n) == null)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>typ を比較用に正規化する（RFC 7515 4.1.9）</summary>
        /// <param name="typ">typ</param>
        /// <returns>正規化した typ</returns>
        internal static string NormalizeTyp(string typ)
        {
            string t = typ.Trim();
            if (t.IndexOf('/') < 0)
            {
                t = "application/" + t;
            }
            return t.ToLowerInvariant();
        }
    }
}
