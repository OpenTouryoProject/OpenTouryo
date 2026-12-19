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
//* クラス名        ：JWE
//* クラス日本語名  ：JWE抽象クラス
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2019/01/29  西野 大介         新規作成
//*  2026/10/15  玄人 幸道         JWEHeader を公開し typ を設定できるようにした。
//*                                typ を照合する Decrypt(jwtString, typ, out payloadJson) を追加し、
//*                                既存の Decrypt では typ を照合しないことを明示（#615）
//*  2026/10/30  玄人 幸道         Decrypt で、alg・enc の大文字小文字を区別するようにした（RFC 7516 4.1.1・4.1.2。#643）
//*  2026/12/15  玄人 幸道         Decrypt で、ヘッダに crit が在れば false にした（RFC 7516 4.1.13。#813）
//*  2026/12/15  玄人 幸道         Decrypt で、Compact Serialization の形でない・ヘッダに zip が在れば false にし、
//*                                CEK の長さが違えば乱数の CEK に差し替えるようにした（RFC 7516 5.2・4.1.3・11.5。#818）
//*  2026/12/15  玄人 幸道         Decrypt で、ヘッダ・復号した平文が UTF-8 として正しくなければ false にした（RFC 7516 5.2 の手順 3・RFC 8725 3.7。#820）
//*  2026/12/15  玄人 幸道         Decrypt で、鍵の復号が例外を投げても、乱数の CEK に差し替えて進め、認証タグで false にするようにした（RFC 7516 11.5。#819）
//*  2026/12/19  玄人 幸道         平文をバイト列のまま暗号化・復号する Create(byte[])・Decrypt(jwtString, out byte[])・Decrypt(jwtString, typ, out byte[]) を足した。
//*                                確かめの本体を、バイト列を返す DecryptCore に切り出した（文字列の口の振る舞いは変えない。RFC 7516 1・5.1 の手順 11。#826）
//*  2026/12/19  玄人 幸道         ヘッダの typ・cty を引数で渡す Create(payloadJson, typ, cty)・Create(payload, typ, cty) を足した（#836）
//*  2026/12/19  玄人 幸道         インスタンスはスレッドセーフでない前提を remarks に書き、「並行しても混ざらない」という書き方を改めた（#839）
//**********************************************************************************

using System;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Security.Pwd;
using Touryo.Infrastructure.Public.Security.Aead;

namespace Touryo.Infrastructure.Public.Security.Jwt
{
    /// <summary>JWE</summary>
    /// <remarks>
    /// **インスタンスはスレッドセーフでない**（#839）。派生（JWE_RsaOaepAesGcm・JWE_Rsa15A128CbcHS256）は、作るときに作った鍵のオブジェクト
    /// （ASymmetricCryptography の RSA）を呼び出しの間で使い回し、.NET はそのインスタンスのメンバーをスレッドセーフと約束していない。
    /// **並行して使うなら、スレッドごと（呼び出しごと）にインスタンスを作る。**
    /// </remarks>
    public abstract class JWE
    {
        #region mem & prop & constructor

        /// <summary>JWEHeader</summary>
        /// <remarks>
        /// 暗号化の前に typ などを設定できる（JWS の JWSHeader と同じ口。#615）。
        /// 以前は protected のフィールドで、外から設定できなかった。
        /// </remarks>
        public JWE_Header JWEHeader { get; protected set; }

        /// <summary>CekByteLength</summary>
        protected int CekByteLength = 0;

        /// <summary>IvByteLength</summary>
        protected int IvByteLength = 0;

        /// <summary>ASymmetricCryptography</summary>
        public ASymmetricCryptography ASymmetricCryptography { get; protected set; }

        #endregion

        #region JWE 生成・復号

        /// <summary>JWE生成メソッド</summary>
        /// <param name="payloadJson">ペイロード部のJson文字列</param>
        /// <returns>JWEの文字列表現</returns>
        /// <remarks>平文は、文字列を UTF-8 にしたバイト列（Create(byte[]) と同じ道で暗号化する。#826）。</remarks>
        public string Create(string payloadJson)
        {
            return this.Create(CustomEncode.StringToByte(payloadJson, CustomEncode.UTF_8));
        }

        /// <summary>JWE生成メソッド（平文をバイト列で渡す版）</summary>
        /// <param name="payload">平文（任意のバイト列。RFC 7516 1・5.1 の手順 11）</param>
        /// <returns>JWEの文字列表現</returns>
        /// <remarks>
        /// 自由に利用できる（#826）。平文は、UTF-8 の文字列でなくてもよい（RFC 7516 1：任意のオクテット列を暗号化する。5.1 の手順 11）。
        /// **ヘッダは JWEHeader のまま**で、typ の初期値は "JWT" である。JWT でない平文なら、暗号化の前に
        /// JWEHeader.typ を null（出さない）か用途の値にし、要るなら JWEHeader.cty（中身の種類。RFC 7516 4.1.12）を設定する。
        /// **Create(null) は、Create(string) と Create(byte[]) のどちらか決まらずコンパイル エラーになる**（どちらも null は受けない）。
        /// </remarks>
        public string Create(byte[] payload)
        {
            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            return this.CreateCore(payload, JWS.SerializeHeader(this.JWEHeader));
        }

        /// <summary>JWE生成メソッド（ヘッダの typ・cty を引数で渡す版）</summary>
        /// <param name="payloadJson">ペイロード部のJson文字列（UTF-8 のバイト列にして暗号化する）</param>
        /// <param name="typ">ヘッダの typ（RFC 7516 4.1.11）。null なら出さない。値は確かめず、空文字列もそのまま出す（インスタンスのヘッダに設定したときと同じ）</param>
        /// <param name="cty">ヘッダの cty（RFC 7516 4.1.12）。null なら出さない。値は確かめず、空文字列もそのまま出す（インスタンスのヘッダに設定したときと同じ）</param>
        /// <returns>JWEの文字列表現</returns>
        /// <remarks>振る舞いは Create(payload, typ, cty) の remarks のとおり（#836）。</remarks>
        public string Create(string payloadJson, string typ, string cty)
        {
            if (payloadJson == null)
            {
                throw new ArgumentNullException(nameof(payloadJson));
            }

            return this.Create(CustomEncode.StringToByte(payloadJson, CustomEncode.UTF_8), typ, cty);
        }

        /// <summary>JWE生成メソッド（平文をバイト列で、ヘッダの typ・cty を引数で渡す版）</summary>
        /// <param name="payload">平文（任意のバイト列。RFC 7516 1・5.1 の手順 11）</param>
        /// <param name="typ">ヘッダの typ（RFC 7516 4.1.11）。null なら出さない。値は確かめず、空文字列もそのまま出す（インスタンスのヘッダに設定したときと同じ）</param>
        /// <param name="cty">ヘッダの cty（RFC 7516 4.1.12）。null なら出さない。値は確かめず、空文字列もそのまま出す（インスタンスのヘッダに設定したときと同じ）</param>
        /// <returns>JWEの文字列表現</returns>
        /// <remarks>
        /// 自由に利用できる（#836）。**JWEHeader（インスタンスのヘッダ）は書き換えない。**
        /// その写しの typ・cty を引数の値にして暗号化するので、値が後の呼び出しに残らない。
        /// インスタンスはスレッドセーフでない（クラスの remarks。#839）。並行して使うなら、スレッドごとに作る。
        /// typ・cty のほかの値（alg・enc）は JWEHeader のとおり。JWEHeader の typ・cty を設定しておく従来の形も、そのまま使える。
        /// **Create(null, typ, cty) は、string と byte[] の版のどちらか決まらずコンパイル エラーになる**（どちらも null は受けない）。
        /// JWEHeader が null（利用者の派生が設定していない）なら InvalidOperationException。
        /// </remarks>
        public string Create(byte[] payload, string typ, string cty)
        {
            if (payload == null)
            {
                throw new ArgumentNullException(nameof(payload));
            }

            if (this.JWEHeader == null)
            {
                throw new InvalidOperationException("JWEHeader is not set.");
            }

            JWE_Header header = this.JWEHeader.ShallowCopy();
            header.typ = typ;
            header.cty = cty == null ? null : new JValue(cty);

            return this.CreateCore(payload, JWS.SerializeHeader(header));
        }

        /// <summary>JWE生成の本体（ヘッダの JSON を受ける）</summary>
        /// <param name="payload">平文（null でない）</param>
        /// <param name="headerJson">ヘッダの JSON</param>
        /// <returns>JWEの文字列表現</returns>
        private string CreateCore(byte[] payload, string headerJson)
        {

            byte[] headerBytes = CustomEncode.StringToByte(headerJson, CustomEncode.UTF_8);
            string headerEncoded = CustomEncode.ToBase64UrlString(headerBytes);

            // コンテンツ暗号化キー（CEK）
            byte[] cekBytes = GetPassword.RandomByte(this.CekByteLength); 
            byte[] encryptedCekBytes = this.CreateKey(cekBytes); // 派生を呼ぶ
            string encryptedCekEncoded = CustomEncode.ToBase64UrlString(encryptedCekBytes);

            // 初期化ベクトル
            byte[] ivBytes = GetPassword.RandomByte(this.IvByteLength); 
            string ivEncoded = CustomEncode.ToBase64UrlString(ivBytes);

            // 追加認証データ（AAD）
            byte[] aadBytes = CustomEncode.StringToByte(headerEncoded, CustomEncode.us_ascii);

            // ペイロード（認証付き暗号（AEAD）による暗号化）
            AeadResult result = this.CreateBody(cekBytes, ivBytes, aadBytes, payload); // 派生を呼ぶ
            byte[] encryptedPayloadBytes = result.Ciphert;
            string encryptedPayloadEncoded = CustomEncode.ToBase64UrlString(encryptedPayloadBytes);

            // 認証タグ（MAC）
            byte[] macBytes = result.Tag;
            string macEncoded = CustomEncode.ToBase64UrlString(macBytes);

            // return JWE
            return headerEncoded + "." +
                encryptedCekEncoded + "." + ivEncoded + "." +
                encryptedPayloadEncoded + "." + macEncoded;
        }

        /// <summary>JWE復号メソッド</summary>
        /// <param name="jwtString">JWEの文字列表現</param>
        /// <param name="payloadJson">ペイロード部のJson文字列</param>
        /// <returns>復号の結果</returns>
        /// <remarks>
        /// **typ は照合しない。**（#615）
        /// 以前は JWE_Header.typ が readonly で、ヘッダの typ が読み込まれず常に "JWT" に見えたため、
        /// typ の照合は実際には効いていなかった。その振る舞いをそのまま保つ。
        /// typ を照合したいときは Decrypt(jwtString, typ, out payloadJson) を使う。
        /// **ヘッダに crit が在れば false**（部品が理解する拡張は無い。RFC 7516 4.1.13。#813。2026/12/15 までは crit を見ずに復号していた）。
        /// **Compact Serialization の形でなければ false**（区切りがちょうど 4 つでない、各部分が base64url の文字だけでない（末尾の = も）など。
        /// RFC 7516 5.2 の手順 1・2、7.1。#818。2026/12/15 までは、6 つ目から後の部分や、= の付いた部分を受けていた）。
        /// **ヘッダに zip が在れば false**（部品は圧縮を戻さない。RFC 7516 4.1.3。#818。2026/12/15 までは zip を見ず、圧縮したままのバイト列を平文として返していた）。
        /// **復号した CEK の長さが enc の求める長さでなければ、同じ長さの乱数の CEK に差し替えて進め、認証タグで false にする**
        /// （RFC 7516 5.2 の手順 9、11.5 節の勧め。結果は、ほかの誤りと同じ false と空の平文。#818。2026/12/15 までは、長い CEK の先頭だけを使って復号していた）。
        /// **鍵の復号（DecryptKey）が例外を投げる誤り（RSA1_5 の詰め物の誤りなど）も、同じく乱数の CEK に差し替えて進める**
        /// （RFC 7516 11.5 節。RSA1_5 は、詰め物の誤りを区別できると、平文の CEK を推し量られる（RFC 3218）。#819。
        /// 2026/12/15 までは、その場で false にしていた。結果は同じだが、かかる時間で区別しえた）。
        /// 暗号の実装（.NET・OS）の中の時間の差は、この部品では消せない。RSA1_5 を受けないで済むなら、受けない（RFC 8725 3.2）。
        /// **ヘッダ・復号した平文が UTF-8 として正しくなければ false**（RFC 7516 5.2 の手順 3・RFC 8725 3.7。#820。
        /// 2026/12/15 までは、正しくないバイト列を置き換え文字（U+FFFD）にして読み、平文もそのまま true で返していた）。
        /// </remarks>
        public bool Decrypt(string jwtString, out string payloadJson)
        {
            byte[] payloadBytes;
            if (!this.DecryptCore(jwtString, out payloadBytes))
            {
                payloadJson = "";
                return false;
            }

            // 平文は文字列で返すので、UTF-8 として正しくなければ断る（置き換え文字にしない。RFC 8725 3.7。#820）
            string plain;
            if (!JWS.TryDecodeUtf8(payloadBytes, out plain))
            {
                payloadJson = "";
                return false;
            }

            payloadJson = plain;
            return true;
        }

        /// <summary>JWE復号メソッド（平文をバイト列で返す版）</summary>
        /// <param name="jwtString">JWEの文字列表現</param>
        /// <param name="payload">平文のバイト列（失敗なら空の配列）</param>
        /// <returns>復号の結果</returns>
        /// <remarks>
        /// 自由に利用できる（#826）。**平文を UTF-8 として確かめない**（RFC 7516 1：任意のオクテット列を暗号化する。5.1 の手順 11）。そのほかの確かめ
        /// （typ を照合しないこと・Compact Serialization の形・crit・zip・alg と enc・CEK の長さ・鍵の復号の誤り・認証タグ）は、
        /// Decrypt(jwtString, out payloadJson) と同じ道を通る。
        /// **Decrypt(jwtString, out var p)・out _ で呼ぶと、Decrypt(jwtString, out payloadJson) とのどちらか決まらずコンパイル エラーになる。**
        /// out string / out byte[] と型を書いて呼ぶ（2026/12/19 にこの版を足す前は、out var で呼べた。#826）。
        /// </remarks>
        public bool Decrypt(string jwtString, out byte[] payload)
        {
            return this.DecryptCore(jwtString, out payload);
        }

        /// <summary>JWE の確かめと復号の本体（平文をバイト列で返す）</summary>
        /// <param name="jwtString">JWEの文字列表現</param>
        /// <param name="payloadBytes">平文のバイト列（失敗なら空の配列）</param>
        /// <returns>復号の結果</returns>
        /// <remarks>文字列の口とバイト列の口が、同じ確かめを通るように 1 つにした（#826）。平文の UTF-8 の確かめは、文字列の口が行う。</remarks>
        private bool DecryptCore(string jwtString, out byte[] payloadBytes)
        {
            try
            {
                // Compact Serialization の形を確かめる（RFC 7516 5.2 の手順 1・2。#818）
                if (!JWS.IsCompactSerialization(jwtString, JWE.CompactSerializationParts))
                {
                    payloadBytes = new byte[0];
                    return false;
                }

                string[] temp = jwtString.Split('.');

                // 検証
                // ヘッダは、UTF-8 として正しくなければ断る（RFC 7516 5.2 の手順 3・RFC 8725 3.7。#820）
                string headerJson;
                if (!JWS.TryDecodeUtf8(CustomEncode.FromBase64UrlString(temp[0]), out headerJson))
                {
                    payloadBytes = new byte[0];
                    return false;
                }

                JWE_Header headerObject = (JWE_Header)JsonConvert.DeserializeObject(headerJson, typeof(JWE_Header));

                // crit に挙がった拡張を処理できなければ断る（RFC 7516 4.1.13。#813）
                if (!JWS.HasUnderstoodCritOrNone(headerJson))
                {
                    payloadBytes = new byte[0];
                    return false;
                }

                // zip は戻さないので、在れば断る（RFC 7516 4.1.3。#818）
                if (!JWE.HasNoZip(headerJson))
                {
                    payloadBytes = new byte[0];
                    return false;
                }

                // **typ は照合しない。**（#615）
                //   以前も JWE_Header.typ が readonly で読み込まれず、照合は常に真だった。
                //   その振る舞いを保つ。照合は Decrypt(jwtString, typ, out payloadJson) で行う。
                // alg・enc の大文字小文字を区別する（RFC 7516 4.1.1・4.1.2。#643）
                if (headerObject.alg == JWEHeader.alg &&
                    headerObject.enc == JWEHeader.enc)
                {
                    // コンテンツ暗号化キー（CEK）
                    byte[] encryptedCekBytes = CustomEncode.FromBase64UrlString(temp[1]);
                    byte[] cekBytes;
                    try
                    {
                        cekBytes = this.DecryptKey(encryptedCekBytes); // 派生を呼ぶ
                    }
                    catch
                    {
                        // 鍵の復号の誤り（RSA1_5 の詰め物の誤りなど）も、下で乱数の CEK に差し替える（RFC 7516 11.5 節。#819）
                        cekBytes = null;
                    }

                    // CEK の長さが enc の求める長さでなければ、乱数の CEK に差し替えて進める。
                    // 認証タグが合わずに false になる（RFC 7516 5.2 の手順 9、11.5 節。#818）。
                    // その場で断ると、長さ・鍵の復号の誤りだけが、認証タグの誤りより早く失敗する。
                    if (cekBytes == null || cekBytes.Length != this.CekByteLength)
                    {
                        cekBytes = GetPassword.RandomByte(this.CekByteLength);
                    }

                    // 初期化ベクトル
                    byte[] ivBytes = CustomEncode.FromBase64UrlString(temp[2]);

                    // 追加認証データ（AAD）
                    byte[] aadBytes = CustomEncode.StringToByte(temp[0], CustomEncode.us_ascii);

                    // ペイロード（認証付き暗号（AEAD）による暗号化）
                    byte[] encryptedPayloadBytes = CustomEncode.FromBase64UrlString(temp[3]);

                    // 認証タグ（MAC）
                    byte[] macBytes = CustomEncode.FromBase64UrlString(temp[4]);

                    // 復号化
                    byte[] plainBytes = this.DecryptBody( // 派生を呼ぶ
                        cekBytes, ivBytes, aadBytes, new AeadResult()
                        {
                            Ciphert = encryptedPayloadBytes,
                            Tag = macBytes
                        });

                    // 認証タグが合わなければ、AES-CBC-HMAC は null を返し、AES-GCM は例外を投げる（下の catch）。
                    // 以前は、null を UTF-8 の確かめ（#820）で false にしていた。バイト列の口のため、ここで断る（#826）
                    if (plainBytes == null)
                    {
                        payloadBytes = new byte[0];
                        return false;
                    }

                    payloadBytes = plainBytes;
                    return true;
                }
                else
                {
                    payloadBytes = new byte[0];
                    return false;
                }
            }
            catch
            {
                payloadBytes = new byte[0];
                return false;
            }
        }

        /// <summary>JWE復号メソッド（typ の照合付き）</summary>
        /// <param name="jwtString">JWEの文字列表現</param>
        /// <param name="typ">
        /// 期待する typ（例: JwtConst.JWT）。
        /// null または空文字なら照合せず、Decrypt(jwtString, out payloadJson) と同じ。
        /// </param>
        /// <param name="payloadJson">ペイロード部のJson文字列</param>
        /// <returns>復号と typ の検証結果</returns>
        /// <remarks>
        /// 照合の規則は JWS.Verify(jwtString, typ) と同じ（RFC 7515 4.1.9）。
        /// - 大文字・小文字を区別しない
        /// - "/" を含まない値は "application/" を前に付けて比べる
        /// - **ヘッダに typ が無ければ不一致**（期待値を指定したときだけ）
        /// **ヘッダに crit が在れば false**（Decrypt(jwtString, out payloadJson) と同じ。RFC 7516 4.1.13。#813）。
        /// Compact Serialization の形・zip・CEK の長さの扱いも、Decrypt(jwtString, out payloadJson) と同じ（#818）。
        /// ヘッダ・平文が UTF-8 として正しくなければ false になるのも同じ（#820）。
        /// </remarks>
        public bool Decrypt(string jwtString, string typ, out string payloadJson)
        {
            if (!JWE.HasExpectedTypOrNone(jwtString, typ))
            {
                payloadJson = "";
                return false;
            }

            return this.Decrypt(jwtString, out payloadJson);
        }

        /// <summary>JWE復号メソッド（typ の照合付き。平文をバイト列で返す版）</summary>
        /// <param name="jwtString">JWEの文字列表現</param>
        /// <param name="typ">
        /// 期待する typ。null または空文字なら照合せず、Decrypt(jwtString, out payload) と同じ。
        /// </param>
        /// <param name="payload">平文のバイト列（失敗なら空の配列）</param>
        /// <returns>復号と typ の検証結果</returns>
        /// <remarks>
        /// 自由に利用できる（#826）。typ の照合の規則は Decrypt(jwtString, typ, out payloadJson) と同じ。
        /// 平文を UTF-8 として確かめないこと、out var で呼べないこと（Decrypt(jwtString, typ, out var p)・out _ は、
        /// Decrypt(jwtString, typ, out payloadJson) とのどちらか決まらずコンパイル エラー）は Decrypt(jwtString, out payload) と同じ。
        /// </remarks>
        public bool Decrypt(string jwtString, string typ, out byte[] payload)
        {
            if (!JWE.HasExpectedTypOrNone(jwtString, typ))
            {
                payload = new byte[0];
                return false;
            }

            return this.DecryptCore(jwtString, out payload);
        }

        /// <summary>ヘッダの typ が期待する値か（期待する値が null・空なら照合しない）</summary>
        /// <param name="jwtString">JWEの文字列表現</param>
        /// <param name="typ">期待する typ</param>
        /// <returns>照合しないか、一致すれば true</returns>
        /// <remarks>照合の規則は JWS.Verify(jwtString, typ) と同じ（RFC 7515 4.1.9）。ヘッダが読めなければ false（#615。#826 で切り出した）。</remarks>
        private static bool HasExpectedTypOrNone(string jwtString, string typ)
        {
            if (string.IsNullOrEmpty(typ))
            {
                return true;
            }

            string actual;
            try
            {
                actual = JWS.GetHeaderTyp(jwtString);
            }
            catch
            {
                // ヘッダが読めなければ、Decrypt と同じく失敗とする。
                actual = null;
            }

            return actual != null && JWS.NormalizeTyp(actual) == JWS.NormalizeTyp(typ);
        }

        /// <summary>JWE の Compact Serialization の部分の数（ヘッダ・暗号化した CEK・IV・暗号文・認証タグ。RFC 7516 7.1）</summary>
        internal const int CompactSerializationParts = 5;

        /// <summary>ヘッダに zip が無いか</summary>
        /// <param name="headerJson">ヘッダ（JOSE Header）の JSON</param>
        /// <returns>zip が無ければ true。在れば false</returns>
        /// <remarks>
        /// RFC 7516 4.1.3：zip は、理解して処理する（MUST）。DEF なら、復号の後に DEFLATE を戻す（5.2 の手順 17）。
        /// 部品は圧縮を戻さない（JWE.Create も圧縮しない。RFC 8725 3.6 は、圧縮してから暗号化しないよう勧める）ので、
        /// **zip が在れば、値に関わらず false**（#818）。名前の比較は大文字・小文字を区別する。
        /// Compact Serialization のヘッダはすべて保護されたヘッダなので、zip の置き場所（保護されたヘッダだけ）は確かめなくてよい。
        /// </remarks>
        internal static bool HasNoZip(string headerJson)
        {
            return JObject.Parse(headerJson).Property("zip") == null;
        }

        #endregion

        #region 暗号化・復号化

        #region CEK 暗号化・復号化
        /// <summary>CEK 暗号化</summary>
        /// <param name="data">byte[]</param>
        /// <returns>byte[]</returns>
        protected abstract byte[] CreateKey(byte[] data);

        /// <summary>CEK 復号化</summary>
        /// <param name="data">byte[]</param>
        /// <returns>byte[] </returns>
        protected abstract byte[] DecryptKey(byte[] data);
        #endregion

        #region 本文 暗号化・復号化
        /// <summary>認証付き暗号（AEAD）による本文 暗号化</summary>
        /// <param name="cekBytes">コンテンツ暗号化キー（CEK）</param>
        /// <param name="ivBytes">初期化ベクトル</param>
        /// <param name="aadBytes">追加認証データ（AAD）</param>
        /// <param name="payloadBytes">ペイロード</param>
        /// <returns>AeadResult</returns>
        protected abstract AeadResult CreateBody(byte[] cekBytes, byte[] ivBytes, byte[] aadBytes, byte[] payloadBytes);

        /// <summary>認証付き暗号（AEAD）による本文 復号化</summary>
        /// <param name="cekBytes"></param>
        /// <param name="ivBytes"></param>
        /// <param name="aadBytes"></param>
        /// <param name="aeadResult"></param>
        /// <returns>byte[] </returns>
        protected abstract byte[] DecryptBody(byte[] cekBytes, byte[] ivBytes, byte[] aadBytes, AeadResult aeadResult);
        #endregion

        #endregion
    }
}
