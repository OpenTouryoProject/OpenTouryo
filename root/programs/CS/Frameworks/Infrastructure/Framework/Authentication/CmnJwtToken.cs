//**********************************************************************************
//* Copyright (C) 2007,2016 Hitachi Solutions,Ltd.
//*  2026/12/31  玄人 幸道         jws を渡されないときの検証鍵を、kid と alg で選ぶようにした（JwkSet.SelectJwkForVerify。#884）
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

//*  2026/12/17  玄人 幸道         aud の値がすべて信頼する相手かを見る AllAudsTrusted・VerifyAllAudsByClientIDs を足した（ID トークン用。OpenID Connect Core 1.0 3.1.3.7 の 3。#804）
//**********************************************************************************
//* クラス名        ：CmnJwtToken
//* クラス日本語名  ：CmnJwtTokenクラス
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//* 
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2018/11/28  西野 大介         新規作成（分割）
//*  2020/03/02  西野 大介         検証メソッドの追加
//*  2020/03/04  西野 大介         Claim生成メソッドの追加
//*  2020/06/20  西野 大介         jku無しでもjwks_uriを使うように変更
//*  2026/10/11  玄人 幸道         Verifyに、検証鍵（JWS）を受けるオーバーロードを追加（#601）。
//*                                JwkSetFilePathの有無で鍵を選ぶため、認可サーバ兼クライアントでは相手の鍵を引けなかった。
//*  2026/10/12  玄人 幸道         設定のclient_idでaudを確認するVerifyAudByClientIDsを追加（#603）
//*  2026/11/05  玄人 幸道         exp・nbf・iat（NumericDate）を、小数・指数表記でも読めるようにした（RFC 7519 2。#647）。
//*                                読み方を TryReadNumericDate にまとめ、無い・読めない値は例外にせず検証の失敗にした
//*  2026/11/05  玄人 幸道         TryReadNumericDate：小数の double を 17 桁（G17）で読み（net48 の 15 桁の丸めを避ける）、
//*                                long の範囲を超える値を読めないとした（#647 のレビューの指摘 1・2）
//*  2026/11/05  玄人 幸道         nbf のクレームを確かめる VerifyNbfClaim を追加（RequestObject が使う。#653）
//*  2026/11/05  玄人 幸道         クレームの読み取り（ReadPayloadObject・ReadStringClaim・ContainsAud）を、
//*                                RequestObject から移した（JwtAssertion と共有する。#654）
//*  2026/11/05  玄人 幸道         形の壊れた JWS でも例外にしない TryVerifySignature を追加（#654 のレビューの指摘 5）
//*  2026/11/05  玄人 幸道         VerifyAudByClientIDs：aud を ContainsAud で照合し（文字列でないものは false。例外にしない）、
//*                                設定は ReadConfiguredClientIDs で 1 回だけ読む（空白だけの値は無いもの、壊れた JSON は false）（#655 のレビュー）
//*  2026/11/05  玄人 幸道         ReadConfiguredClientIDs：net10.0 で ClientIDs が文字列の配列の形でないとき（要素がオブジェクト、
//*                                配列でない 1 つの値）も、設定の誤りとした。バインドは形が違っても例外にしないため（#655 の 2 回目のレビュー）
//*  2026/11/06  玄人 幸道         TryReadNumericDate・VerifyExpClaim・VerifyNbfClaim を公開した（JToken を持つ呼び出し側が、
//*                                同じ読み方で exp・nbf を確かめられるようにする。#661。引数と振る舞いは変えていない）
//*  2026/11/06  玄人 幸道         CheckClaims：値がオブジェクト・配列でも例外にせず false にし、Obsolete（警告）にした。
//*                                無い・読めないクレームを invalid_request で返す TryGetStringClaim を追加（#662）
//*  2026/11/06  玄人 幸道         TryVerifySignature：ヘッダの alg が、検証鍵の alg と違えば false にする（RFC 8725 3.1。#664）
//*  2026/11/10  玄人 幸道         Verify：署名の alg を JWE の有無で決め打ちしない。鍵（jws）を渡せば、扱う非対称の alg（JwsFactory.IsSupported）で鍵と同じものを受け、
//*                                渡さなければ RS256・ES256 だけ。受けない alg・復号できない JWE は、例外ではなく false にした。
//*                                復号の鍵（JWE）を受ける版を追加し、それを渡したときは素の JWS を受けない（#683）
//*  2026/11/20  玄人 幸道         未来の nbf・iat を受ける時計のずれの許容幅（ClockSkewSeconds。既定 10 秒）と、VerifyNbfClaimWithClockSkew・VerifyIatClaim を追加（#689）
//*  2026/12/01  玄人 幸道         Verify：署名を確かめたペイロードを、us_ascii ではなく UTF-8 で読むようにした（RFC 7519 7.2。#732）
//*  2026/12/01  玄人 幸道         署名を確かめた JWS の alg も返す internal の Verify を追加（IdToken の at_hash 等のハッシュの選択に使う。#730）
//*  2026/12/07  玄人 幸道         kid で引いた RSA の JWK が 2048 ビットより短ければ、検証鍵にしない（RFC 7518 3.3・3.5。#754）
//*  2026/12/13  玄人 幸道         Verify の summary・remarks に、確かめるのは署名だけで、クレーム（exp・iss・aud など）は見ないことを書いた。
//*                                jti を作る CreateJtiClaim を足し、綴りの違う CreateJitClaim を Obsolete（警告）にした（#786）
//*  2026/12/15  玄人 幸道         Verify の XML コメントに、設定の証明書の鍵が短いと ArgumentException になることを書いた（#816）
//*  2026/12/15  玄人 幸道         Verify・ReadPayloadObject で、ペイロードが UTF-8 として正しくなければ断るようにした（TryReadPayloadString。RFC 7519 7.2 の 10・RFC 8725 3.7。#820）
//*  2026/12/15  玄人 幸道         Verify（jwe を渡さない版）が受ける JWE の alg を、DecryptionAlg（既定 RSA-OAEP）の 1 つにした（RFC 8725 3.1・3.2。#819）
//*  2026/12/19  玄人 幸道         署名を確かめた JWS（JWE なら復号した中の JWS）も返す、内部の Verify を足した（AccessToken の typ の確かめ。#825）
//*  2026/12/29  玄人 幸道         jws を渡さないときの検証鍵の選び方を、呼び出し側が渡せる Verify（internal）を足した（AccessToken の組の一覧を受ける版。#855）
//*  2027/01/02  玄人 幸道         TryReadPayloadString で、ペイロードが JSON の文法に合わなければ断るようにした（Verify・ReadPayloadObject・JwtAssertion が通る。StrictJson。RFC 7519 7.2 の 10。#890）
//**********************************************************************************

using System;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Security.Cryptography;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

#if NETSTD
using Microsoft.Extensions.Configuration;
#endif

using Touryo.Infrastructure.Public.IO;
using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Util;
using Touryo.Infrastructure.Public.Security.Jwt;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>
    /// OAuth2やOIDC関連のJwtToken処理
    /// </summary>
    public class CmnJwtToken
    {
        /// <summary>汎用認証サイトの発行したJWT形式のTokenの、署名を検証する（クレームは見ない）。</summary>
        /// <param name="jwtToken">JWT形式のToken</param>
        /// <param name="jwtPayload">
        /// JWS, JWS + JEWの場合があるのでペイロードを返す。
        /// </param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// **確かめるのは署名（JWE なら復号も）だけで、exp・iss・aud などのクレームは見ない**（呼び出し側が確かめる。#786）。
        /// クレームまで確かめるなら、IdToken・AccessToken・ResponseObject の Verify を使う。
        /// 検証鍵は、kid の有無と OAuth2AndOIDCParams.JwkSetFilePath の有無で選ぶ。
        /// JwkSetFilePath が在る（＝認可サーバを兼ねる）と、自分の JWK Set で引くため、
        /// 相手（OP）の鍵で検証する場合は、jws を受けるオーバーロードを使う（#601）。
        /// **kid で引いた RSA の JWK が 2048 ビットより短ければ false**（RFC 7518 3.3・3.5。#754。証明書の経路は長さを見ない）。
        /// </remarks>
        public static bool Verify(string jwtToken, out string jwtPayload)
        {
            return CmnJwtToken.Verify(jwtToken, null, out jwtPayload);
        }

        /// <summary>JWT形式のTokenの署名を、指定した検証鍵で検証する（クレームは見ない）。</summary>
        /// <param name="jwtToken">JWT形式のToken</param>
        /// <param name="jws">
        /// 署名の検証に使う、相手（署名者）の鍵（JWS_RS256_Param, JWS_RS256_X509 など）。
        /// null なら、Verify(jwtToken, out jwtPayload) と同じ方法で選ぶ。
        /// </param>
        /// <param name="jwtPayload">
        /// JWS, JWS + JEWの場合があるのでペイロードを返す。
        /// </param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 自由に利用できる。
        ///
        /// JWE の復号には、従来どおり CmnClientParams.RsaPfxFilePath（自分の秘密鍵）を使う。
        /// jws で替わるのは、署名の検証鍵だけである（#601）。復号の鍵も渡すなら、jwe を受ける版を使う（#683）。
        /// 受ける alg・失敗の扱いは、jwe を受ける版の remarks のとおり。
        /// </remarks>
        public static bool Verify(string jwtToken, JWS jws, out string jwtPayload)
        {
            return CmnJwtToken.Verify(jwtToken, jws, null, out jwtPayload);
        }

        /// <summary>JWT形式のTokenの署名を、指定した検証鍵（と復号の鍵）で検証する（クレームは見ない）。</summary>
        /// <param name="jwtToken">JWT形式のToken（JWS か、JWS を入れた JWE（Nested JWT））</param>
        /// <param name="jws">
        /// 署名の検証に使う、相手（署名者）の鍵（JWS_RS256_Param, JWS_ES256_Param など）。
        /// null なら、Verify(jwtToken, out jwtPayload) と同じ方法で選ぶ。
        /// </param>
        /// <param name="jwe">
        /// JWE の復号に使う、自分の鍵（秘密鍵を持つ JWE_RsaOaepAesGcm_Param など）。
        /// null なら、CmnClientParams.RsaPfxFilePath（自分の秘密鍵）で、DecryptionAlg（既定 RSA-OAEP）の JWE だけを受ける（#819）。
        /// </param>
        /// <param name="jwtPayload">ペイロード（JWE なら、復号した中の JWS のペイロード）。失敗なら空</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 自由に利用できる（#683）。
        ///
        /// **確かめるのは署名と復号だけで、exp・nbf・iss・aud などのクレームは見ない**（#786）。
        /// 呼び出し側が、受け取った jwtPayload のクレームを確かめる（VerifyExpClaim など）。
        ///
        /// **受ける署名の alg**（JWE の中か素の JWS かでは決めない。OpenID Connect Core 1.0 §2：id_token は署名し、任意で暗号化する。
        /// §3.1.3.7 の 7：alg は既定の RS256 か、登録の id_token_signed_response_alg）
        /// - **jws を渡したとき：扱う非対称の alg（JwsFactory.IsSupported。RS・PS・ES の 256/384/512）で、しかも jws の alg と同じもの。**
        ///   呼ぶ側が、鍵と一緒に受ける alg を 1 つに決める（RFC 8725 §3.1。TryVerifySignature）。PS256 などは、この経路で受ける
        /// - **jws を渡さないとき：RS256・ES256 だけ**（従来の 2 つ。鍵を jwks から kid で引くとき、1 本の RSA の鍵を RS*・PS* のどれでも通さないため。RFC 8725 §3.1）
        /// - **実装していない alg（EdDSA など）・none・HS*（共有鍵）は、どちらでも受けない**
        /// 2026/11/10 までは、JWE の中なら ES256、素の JWS なら RS256 だけを受け、ほかは NotSupportedException を投げていた
        /// （jws を渡しても同じで、呼ぶ側が PS256 などの鍵を渡せなかった）。
        ///
        /// **jwe を渡したときは、暗号化されていない（素の）JWS を受けない**（OpenID Connect Core 1.0 §3.1.3.7 の 1：暗号化を取り決めたのに暗号化されていなければ、断る）。
        ///
        /// **次はすべて、例外ではなく false を返す**（2026/11/10 までは、2 つ目までは NotSupportedException だった）。
        /// - 扱わない alg（署名。上の「受ける署名の alg」に無いもの）
        /// - 扱わない alg（JWE。jwe を渡さないとき、DecryptionAlg（既定 RSA-OAEP）以外。#819。
        ///   2026/12/15 までは、ヘッダの alg を見て、RSA-OAEP と RSA1_5 のどちらも、同じ秘密鍵で復号していた）
        /// - jwe を渡したのに、素の JWS（3 つに分かれる）
        /// - 復号できない JWE（以前は、復号の失敗を見ていなかった）。中が JWS（3 つに分かれる）でない JWE
        /// - 区切りの数が 3（JWS）でも 5（JWE）でもないもの
        /// - **ヘッダの alg が、検証鍵（jws）の alg と違うもの**（RFC 8725 §3.1。TryVerifySignature。#664）
        /// - 形の壊れた JWS（TryVerifySignature）
        /// - **ヘッダ・ペイロード（JWE なら、ヘッダと復号した平文も）が UTF-8 として正しくないもの**（RFC 7519 7.2 の 10・RFC 8725 3.7。#820。
        ///   2026/12/15 までは、正しくないバイト列を置き換え文字（U+FFFD）にして読み、true を返していた）
        /// 設定の誤り（jwe を渡さず、CmnClientParams.RsaPfxFilePath の鍵を読めない、など）は、従来どおり例外になる。
        /// **設定の証明書（RsaCerFilePath・RsaPfxFilePath）の RSA の鍵が 2048 ビットより短いのも、設定の誤りとして ArgumentException**（RFC 7518 3.3・4.2・4.3。#816。2026/12/15 までは、短い鍵でも検証・復号した）。
        ///
        /// **JWE のヘッダの cty は見ない。** RFC 7519 §7.2 の 8 は、cty が JWT なら Nested JWT とする。
        /// この実装は、復号した中が JWS（3 つに分かれる）なら、cty に依らず検証する（以前から同じ）。
        ///
        /// **jws を渡さないときの鍵の選び方**（SelectVerificationKey）
        /// - **受ける alg は RS256・ES256 だけ**（上の「受ける署名の alg」）。以前は JWE の有無で 1 つに決めていたので、素の RS256・JWE の中の ES256 の振る舞いは変わらない
        /// - ヘッダの kid で JWK を引けたら、**その JWK を alg で使う**（JwsFactory.CreateFromJwk。kty・crv が alg と合わなければ false）
        /// - 引けなければ（kid が無い・JWK Set に無い）、証明書を使う：**RS256 は CmnClientParams.RsaCerFilePath、ES256 は EcdsaCerFilePath**
        /// </remarks>
        public static bool Verify(string jwtToken, JWS jws, JWE jwe, out string jwtPayload)
        {
            string alg;
            return CmnJwtToken.Verify(jwtToken, jws, jwe, out jwtPayload, out alg);
        }

        /// <summary>JWT形式のTokenを検証し、署名を確かめた JWS の alg も返す（#730）。</summary>
        /// <param name="jwtToken">JWT形式のToken（JWS か、JWS を入れた JWE（Nested JWT））</param>
        /// <param name="jws">署名の検証鍵（null なら設定から選ぶ）</param>
        /// <param name="jwe">復号の鍵（null なら設定から選ぶ）</param>
        /// <param name="jwtPayload">ペイロード（JWE なら、復号した中の JWS のペイロード）。失敗なら空</param>
        /// <param name="alg">
        /// 署名を確かめた JWS のヘッダの alg（JWE なら、中の JWS の alg）。失敗なら空。
        /// IdToken が at_hash・c_hash・s_hash のハッシュを選ぶのに使う（OpenID Connect Core 1.0 3.2.2.9）。
        /// </param>
        /// <returns>検証結果</returns>
        /// <remarks>受ける alg・失敗の扱いは、alg を返さない版と同じ。</remarks>
        internal static bool Verify(string jwtToken, JWS jws, JWE jwe, out string jwtPayload, out string alg)
        {
            string verifiedJws;
            return CmnJwtToken.Verify(jwtToken, jws, jwe, out jwtPayload, out alg, out verifiedJws);
        }

        /// <summary>JWT形式のTokenを検証し、署名を確かめた JWS（JWE なら、復号した中の JWS）も返す（#825）。</summary>
        /// <param name="jwtToken">JWT形式のToken（JWS か、JWS を入れた JWE（Nested JWT））</param>
        /// <param name="jws">署名の検証鍵（null なら設定から選ぶ）</param>
        /// <param name="jwe">復号の鍵（null なら設定から選ぶ）</param>
        /// <param name="jwtPayload">ペイロード（JWE なら、復号した中の JWS のペイロード）。失敗なら空</param>
        /// <param name="alg">署名を確かめた JWS のヘッダの alg。失敗なら空</param>
        /// <param name="verifiedJws">
        /// 署名を確かめた JWS（素の JWS ならそのもの、JWE なら復号した中の JWS）。失敗なら空。
        /// **署名で守られたヘッダ（typ など）は、これから読む**（JWE の外側のヘッダは、誰でも作れる。AccessToken の requireAtJwt。#825）
        /// </param>
        /// <returns>検証結果</returns>
        /// <remarks>受ける alg・失敗の扱いは、alg を返さない版と同じ。</remarks>
        internal static bool Verify(string jwtToken, JWS jws, JWE jwe, out string jwtPayload, out string alg, out string verifiedJws)
        {
            return CmnJwtToken.Verify(jwtToken, jws, jwe, null, out jwtPayload, out alg, out verifiedJws);
        }

        /// <summary>JWT形式のTokenを検証する。jws を渡さないときの検証鍵の選び方を、呼び出し側が渡す（#855）。</summary>
        /// <param name="jwtToken">JWT形式のToken（JWS か、JWS を入れた JWE（Nested JWT））</param>
        /// <param name="jws">署名の検証鍵（null なら selectKey で選ぶ）</param>
        /// <param name="jwe">復号の鍵（null なら設定から選ぶ）</param>
        /// <param name="selectKey">
        /// jws が null のときに、検証鍵を選ぶ関数（署名を確かめる JWS（JWE なら復号した中の JWS）と、ヘッダの alg を受ける。選べなければ null）。
        /// null なら設定から選ぶ（SelectVerificationKey）。**受ける alg を RS256・ES256 に絞った後に呼ぶ**
        /// </param>
        /// <param name="jwtPayload">ペイロード。失敗なら空</param>
        /// <param name="alg">署名を確かめた JWS のヘッダの alg。失敗なら空</param>
        /// <param name="verifiedJws">署名を確かめた JWS。失敗なら空</param>
        /// <returns>検証結果</returns>
        internal static bool Verify(string jwtToken, JWS jws, JWE jwe, Func<string, string, JWS> selectKey,
            out string jwtPayload, out string alg, out string verifiedJws)
        {
            jwtPayload = "";
            alg = "";
            verifiedJws = "";

            if (string.IsNullOrEmpty(jwtToken))
            {
                return false;
            }

            #region 復号化（JWE の場合）

            int parts = jwtToken.Split('.').Length;
            if (parts == 5)
            {
                if (jwe == null)
                {
                    // **設定の鍵（自分の秘密鍵）は、DecryptionAlg の 1 つの alg でだけ使う**（RFC 8725 3.1・3.2。#819）。
                    //   2026/12/15 までは、ヘッダの alg で RSA-OAEP・RSA1_5 のどちらも選んでいた
                    string jweAlg = JwtReader.TryReadAlg(jwtToken);
                    if (jweAlg != CmnJwtToken.DecryptionAlg)
                    {
                        return false;
                    }

                    // DecryptionAlg は RSA-OAEP か RSA1_5（設定するときに確かめている）
                    if (jweAlg == JwtConst.RSA_OAEP)
                    {
                        jwe = new JWE_RsaOaepAesGcm_X509(
                            CmnClientParams.RsaPfxFilePath,
                            CmnClientParams.RsaPfxPassword);
                    }
                    else
                    {
                        jwe = new JWE_Rsa15A128CbcHS256_X509(
                            CmnClientParams.RsaPfxFilePath,
                            CmnClientParams.RsaPfxPassword);
                    }
                }

                // **復号できなければ false**（以前は、Decrypt の戻り値を見ていなかった）
                string innerJws;
                if (!jwe.Decrypt(jwtToken, out innerJws) || string.IsNullOrEmpty(innerJws))
                {
                    return false;
                }

                // **中は JWS（Nested JWT。RFC 7519 §7.2 の 7・8）**。JWE の中の JWE などは受けない
                if (innerJws.Split('.').Length != 3)
                {
                    return false;
                }

                jwtToken = innerJws;
            }
            else if (parts != 3)
            {
                return false;
            }
            else if (jwe != null)
            {
                // **jwe を渡した（暗号化を求めた）のに、素の JWS なら断る**（OpenID Connect Core 1.0 §3.1.3.7 の 1）
                return false;
            }

            #endregion

            #region 検証

            // **受ける alg は、扱う非対称の alg だけ**（none・HS*・実装していない alg を受けない。RFC 8725 §3.1）
            string jwsAlg = JwtReader.TryReadAlg(jwtToken);
            if (!JwsFactory.IsSupported(jwsAlg))
            {
                return false;
            }

            if (jws == null)
            {
                // **鍵を渡されないときは、RS256・ES256 だけ**（jwks から kid で引いた 1 本の鍵を、RS*・PS* のどれでも通さない。RFC 8725 §3.1）
                if (jwsAlg != JwtConst.RS256 && jwsAlg != JwtConst.ES256)
                {
                    return false;
                }

                jws = selectKey == null ?
                    CmnJwtToken.SelectVerificationKey(jwtToken, jwsAlg) : selectKey(jwtToken, jwsAlg);
                if (jws == null)
                {
                    return false;
                }
            }

            // **ヘッダの alg が、検証鍵の alg と違えば false。形が壊れていても例外にしない**（TryVerifySignature。#654・#664）
            if (!CmnJwtToken.TryVerifySignature(jws, jwtToken))
            {
                return false;
            }

            // **ペイロードは UTF-8 で読む**（RFC 7519 7.2 の 10。ReadPayloadObject・JwtAssertion と同じ読み方。#732）。
            // 2026/12/01 まで us_ascii で読み、ASCII 以外の文字（名前などのクレーム）が "?" に潰れ、iss・aud も潰れた値で照合していた
            // UTF-8 として正しくなければ断る（置き換え文字にしない。RFC 7519 7.2 の 10・RFC 8725 3.7。#820）
            string payload;
            if (!CmnJwtToken.TryReadPayloadString(jwtToken, out payload))
            {
                return false;
            }

            jwtPayload = payload;

            // TryVerifySignature が、ヘッダの alg と検証鍵の alg が同じことを確かめている（#730）
            alg = jwsAlg;
            verifiedJws = jwtToken;
            return true;

            #endregion
        }

        /// <summary>jws を渡されないときの検証鍵を選ぶ（#683）</summary>
        /// <param name="jwtToken">JWS</param>
        /// <param name="alg">ヘッダの alg（RS256 か ES256。Verify が絞ってから呼ぶ）</param>
        /// <returns>検証鍵（選べなければ null）</returns>
        /// <remarks>
        /// **kid で JWK を引けたら、その JWK を alg で使う**（JwsFactory.CreateFromJwk。kty・crv が alg と合わなければ null）。
        /// **JWK は kid と alg で選ぶ**（JwkSet.SelectJwkForVerify。合う鍵が 2 本以上なら曖昧として引けない。秘密の値を持つ鍵は使わない。#884）。
        /// 2026/12/31 までは、kid が最初に合った鍵を引いていた。
        /// **RSA の JWK は 2048 ビット以上でなければ null**（JwsFactory.HasAcceptableKeyLength。RFC 7518 3.3・3.5。#754）。
        /// JWK は、OAuth2AndOIDCParams.JwkSetFilePath が無ければ jwks_uri（JwkSetStore）から、在れば自分の JWK Set から引く（従来どおり）。
        /// **引けなければ、証明書を使う**（RS256 は RsaCerFilePath、ES256 は EcdsaCerFilePath。ほかの alg は null）。
        /// </remarks>
        private static JWS SelectVerificationKey(string jwtToken, string alg)
        {
            string kid = JwtReader.TryReadKid(jwtToken);
            JObject jwkObject = null;

            if (!string.IsNullOrEmpty(kid))
            {
                if (string.IsNullOrEmpty(OAuth2AndOIDCParams.JwkSetFilePath))
                {
                    // jku(jwks_uri)使用のカバレッジ（Client側）。jku は使わない（廃止）
                    jwkObject = JwkSetStore.GetInstance().GetJwkObject(kid, alg);
                    if (jwkObject == null)
                    {
                        jwkObject = JwkSetStore.GetInstance().SetJwkSetObject(kid, alg);
                    }
                }
                else if (ResourceLoader.Exists(OAuth2AndOIDCParams.JwkSetFilePath, false))
                {
                    // JwkSet使用のカバレッジ（AuthZ側でClient側テストを行うためのカバレージ）
                    JwkSet jwkSet = JwkSet.LoadJwkSet(OAuth2AndOIDCParams.JwkSetFilePath);
                    jwkObject = JwkSet.GetJwkObject(jwkSet, kid, alg);
                }
            }

            if (jwkObject != null)
            {
                // **RSA の鍵は 2048 ビット以上**（RFC 7518 3.3・3.5。短ければ検証鍵を作らない＝検証の失敗。#754）
                if (!JwsFactory.HasAcceptableKeyLength(jwkObject))
                {
                    return null;
                }

                // **JWK を alg で使う**（kty・crv が alg と合わなければ null。アルゴリズムの取り違えを防ぐ）
                return JwsFactory.CreateFromJwk(alg, jwkObject);
            }

            // 証明書を使用（旧バージョン・JWK Set に無い）
            if (alg == JwtConst.RS256)
            {
                return new JWS_RS256_X509(CmnClientParams.RsaCerFilePath, "");
            }

            if (alg == JwtConst.ES256)
            {
                return new JWS_ES256_X509(CmnClientParams.EcdsaCerFilePath, "");
            }

            return null;
        }

        /// <summary>
        /// OAuth2AndOIDCConst.jti の値を作る（GUID の 32 桁の 16 進）
        /// </summary>
        /// <returns>jti の値</returns>
        /// <remarks>自由に利用できる（#786。綴りの違う CreateJitClaim の代わり）。</remarks>
        public static string CreateJtiClaim()
        {
            return Guid.NewGuid().ToString("N");
        }

        /// <summary>
        /// OAuth2AndOIDCConst.jti の値を作る（名前の綴りが違う古い版。CreateJtiClaim を使う）
        /// </summary>
        /// <returns>jti の値</returns>
        /// <remarks>
        /// 振る舞いは CreateJtiClaim と同じ。**名前が jti ではなく Jit になっていたので、CreateJtiClaim を足し、この版は Obsolete にした**
        /// （4.0 で消す。#786）。
        /// </remarks>
        [Obsolete("The name of this method is misspelled, please use CreateJtiClaim instead.")]
        public static string CreateJitClaim()
        {
            return CmnJwtToken.CreateJtiClaim();
        }

        /// <summary>
        /// OAuth2AndOIDCConst.iat
        /// </summary>
        /// <returns>
        /// IatClaim
        /// </returns>
        public static string CreateIatClaim()
        {
            return DateTimeOffset.Now.ToUnixTimeSeconds().ToString();
        }

        /// <summary>
        /// OAuth2AndOIDCConst.exp
        /// </summary>
        /// <param name="forExp">TimeSpan</param>
        /// <returns>
        /// ExpClaim
        /// </returns>
        public static string CreateExpClaim(TimeSpan forExp)
        {
            return DateTimeOffset.Now.Add(forExp).ToUnixTimeSeconds().ToString();
        }

        /// <summary>CheckClaims</summary>
        /// <param name="json">JObject</param>
        /// <param name="key">string</param>
        /// <param name="value">string</param>
        /// <param name="err">string</param>
        /// <param name="errDescription">string</param>
        /// <param name="nullable">bool</param>
        /// <returns>bool</returns>
        /// <remarks>
        /// - **無いクレームは server_error で返す**（従来どおり）。外から来た要求の不備なので、本来は invalid_request である。
        ///   **TryGetStringClaim を使う**（#662。このメソッドは Obsolete（警告）にした。振る舞いは下の 1 点を除いて変えていない）
        /// - **値がオブジェクト・配列なら false**（err は server_error）。2026/11/06 までは ArgumentException を投げていた（#662）
        /// - 数値・真偽値は文字列にして返し、明示的な null は value を null にして true を返す（従来どおり）
        /// </remarks>
        [Obsolete("This method returns server_error for a missing claim, please use TryGetStringClaim instead.")]
        public static bool CheckClaims(
            JObject json, string key, out string value,
            out string err, out string errDescription, bool nullable = false)
        {
            value = "";
            err = "";
            errDescription = "";

            if (json.ContainsKey(key))
            {
                if (json[key] is JContainer)
                {
                    // オブジェクト・配列は、文字列にできない（以前は ArgumentException。#662）
                    err = "server_error";
                    errDescription = "the value correspond this key is not a string: " + key;
                    return false;
                }

                value = (string)json[key];
                return true;
            }
            else
            {
                if (nullable)
                {
                    return true;
                }
                else
                {
                    err = "server_error";
                    errDescription = "the value correspond this key is not contained: " + key;
                    return false;
                }
            }
        }

        /// <summary>クレームの値を、文字列として取り出す（外から来た要求の検証に使う）</summary>
        /// <param name="json">ペイロード（JObject）</param>
        /// <param name="key">クレーム名</param>
        /// <param name="required">必須か。false なら、無くても true（value は null）</param>
        /// <param name="value">値（無ければ null）</param>
        /// <param name="err">取り出せなければ invalid_request。取り出せれば空文字</param>
        /// <param name="errDescription">取り出せなければ、その理由。取り出せれば空文字</param>
        /// <returns>取り出せたら true（必須でないクレームが無いときも true）</returns>
        /// <remarks>
        /// - **無い・読めないクレームは invalid_request**（CIBA Core 13・RFC 6749 5.2 : 必須のパラメタが無い、値が不正）。
        ///   CheckClaims は server_error を返していた（#662）
        /// - **文字列・数値・真偽値を、文字列として返す**（数値はカルチャに依らない字面）。
        ///   CIBA の requested_expiry のように、文字列でも数値でも来るクレームがある（CIBA Core 7.1.1）
        /// - **オブジェクト・配列・日付などは、読めないもの**として false。例外にしない（外から来た値なので）。
        ///   日付の形の文字列を日付に変えないよう、ペイロードは DateParseHandling.None で読んでおく
        /// - **明示的な null は、無いのと同じ**に扱う（必須なら false）
        /// - 空文字は、在るものとして返す（中身の妥当性は呼び出し側で見る）
        /// - json・key が null なら ArgumentNullException（呼び出し側の誤り）
        /// </remarks>
        public static bool TryGetStringClaim(
            JObject json, string key, bool required,
            out string value, out string err, out string errDescription)
        {
            if (json == null)
            {
                throw new ArgumentNullException("json");
            }
            if (key == null)
            {
                throw new ArgumentNullException("key");
            }

            value = null;
            err = "";
            errDescription = "";

            JToken token = json[key];

            if (token == null || token.Type == JTokenType.Null)
            {
                if (!required)
                {
                    return true;
                }

                err = OAuth2AndOIDCConst.invalid_request;
                errDescription = "the value correspond this key is not contained: " + key;
                return false;
            }

            switch (token.Type)
            {
                case JTokenType.String:
                case JTokenType.Integer:
                case JTokenType.Float:
                case JTokenType.Boolean:
                    value = Convert.ToString(((JValue)token).Value, CultureInfo.InvariantCulture);
                    return true;

                default:
                    err = OAuth2AndOIDCConst.invalid_request;
                    errDescription = "the value correspond this key is not a string: " + key;
                    return false;
            }
        }

        #region ClaimVerifier
        /// <summary>VerifyExp</summary>
        /// <param name="exp">exp（NumericDate。整数・小数・指数表記）</param>
        /// <returns>いまが exp より前（または同じ秒）なら true。無い・読めない値は false</returns>
        /// <remarks>
        /// **小数の NumericDate も読む**（RFC 7519 2。#647）。2026/11/05 までは整数しか読めず、
        /// 小数や読めない値は例外（long.Parse）になっていた。
        /// </remarks>
        public static bool VerifyExp(string exp)
        {
            decimal seconds;
            return CmnJwtToken.TryParseNumericDate(exp, out seconds)
                && CmnJwtToken.IsNotExpired(seconds, DateTimeOffset.Now.ToUnixTimeSeconds());
        }

        /// <summary>VerifyNbf</summary>
        /// <param name="nbf">nbf（NumericDate。整数・小数・指数表記）</param>
        /// <returns>いまが nbf 以後なら true。無い・読めない値は false</returns>
        /// <remarks>VerifyExp と同じ（#647）。</remarks>
        public static bool VerifyNbf(string nbf)
        {
            decimal seconds;
            return CmnJwtToken.TryParseNumericDate(nbf, out seconds)
                && CmnJwtToken.IsNotBefore(seconds, DateTimeOffset.Now.ToUnixTimeSeconds());
        }

        /// <summary>時計のずれの許容幅（秒）の既定</summary>
        public const int DefaultClockSkewSeconds = 10;

        /// <summary>時計のずれの許容幅（秒）の上限</summary>
        public const int MaxClockSkewSeconds = 60;

        /// <summary>時計のずれの許容幅（秒）</summary>
        private static volatile int _clockSkewSeconds = CmnJwtToken.DefaultClockSkewSeconds;

        /// <summary>未来の nbf・iat を受ける、時計のずれの許容幅（秒。既定 10。0〜60。#689）</summary>
        /// <remarks>
        /// 自由に利用できる。**JwtAssertion.Verify（iss・aud を受ける版）・RequestObject.Verify・VerifyCiba が使う**
        /// （VerifyNbfClaimWithClockSkew・VerifyIatClaim）。**プロセス全体に効く。**
        /// 0 にすると、従来どおり許容しない（nbf が 1 秒でも先なら断る）。
        ///
        /// FAPI 2.0 Security Profile 5.3.2.1 の 13：認可サーバは、**iat・nbf が 0〜10 秒先の JWT を受け付けなければならず**、
        /// **60 秒より先の JWT を断らなければならない**（10〜60 秒は受けてもよい。Note 3）。既定の 10 秒は前者、上限の 60 秒は後者に合わせた。
        ///
        /// 時計のずれは相互運用の問題で、許容は断る側の緩みになる。**必要より大きくしない。**
        /// exp は、この値の対象外（過ぎた exp は、ずれで救わない。VerifyExpClaim は従来どおり）。
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException">0〜60 の範囲外</exception>
        public static int ClockSkewSeconds
        {
            get { return CmnJwtToken._clockSkewSeconds; }
            set
            {
                if (value < 0 || value > CmnJwtToken.MaxClockSkewSeconds)
                {
                    throw new ArgumentOutOfRangeException("value", value, "The clock skew must be between 0 and 60 seconds.");
                }
                CmnJwtToken._clockSkewSeconds = value;
            }
        }

        /// <summary>jwe を渡さない Verify が受ける、JWE の alg</summary>
        private static volatile string _decryptionAlg = JwtConst.RSA_OAEP;

        /// <summary>jwe を渡さない Verify が受ける、JWE の alg（JwtConst.RSA_OAEP か JwtConst.RSA1_5。既定 RSA-OAEP。#819）</summary>
        /// <remarks>
        /// 自由に利用できる。**プロセス全体に効く。**
        /// Verify（jwe を渡さない版。IdToken.Verify・AccessToken.Verify・ResponseObject.Verify などが通る）は、
        /// CmnClientParams.RsaPfxFilePath（自分の秘密鍵）で、**この alg の JWE だけを復号する**。ほかの alg の JWE は false。
        ///
        /// **1 つの鍵は、1 つの alg でだけ使う**（RFC 8725 3.1）。同じ秘密鍵で RSA1_5 も受けると、RSA1_5 の詰め物の誤りから、
        /// RSA-OAEP で暗号化した CEK まで推し量られうる（RFC 8725 3.2 は RSA1_5 を避けるよう勧める）。
        /// **2026/12/15 までは、ヘッダの alg を見て、RSA-OAEP と RSA1_5 のどちらも受けていた。**
        /// RSA1_5 の JWE を受けているなら、JwtConst.RSA1_5 にする（そのときは RSA-OAEP の JWE を受けない）。
        /// 両方を受けるなら、鍵を分け、Verify に jwe を渡す。
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException">RSA-OAEP・RSA1_5 のほか</exception>
        public static string DecryptionAlg
        {
            get { return CmnJwtToken._decryptionAlg; }
            set
            {
                if (value != JwtConst.RSA_OAEP && value != JwtConst.RSA1_5)
                {
                    throw new ArgumentOutOfRangeException("value", value, "The decryption alg must be RSA-OAEP or RSA1_5.");
                }
                CmnJwtToken._decryptionAlg = value;
            }
        }

        /// <summary>exp のクレームを確かめる（トークンの検証の共通部分）</summary>
        /// <param name="exp">exp のクレーム（JToken。無ければ null）</param>
        /// <param name="unixTimeSeconds">いまの UNIX 時刻（秒）</param>
        /// <returns>いまが exp より前（または同じ秒）なら true。無い・読めない値は false</returns>
        /// <remarks>
        /// IdToken・AccessToken・JwtAssertion・ResponseObject の Verify が使う（#647）。
        /// **JWT のペイロード（JToken）を持つ呼び出し側も、これを使う**（#661 で公開した。文字列に直して VerifyExp に渡さない）。
        /// 読み方は TryReadNumericDate（acceptString は true）。**時計のずれの許容幅は取らない**（必要なら unixTimeSeconds で調整する）。
        /// **exp と同じ秒は通す**（RFC 7519 4.1.4 より 1 秒緩い。従来どおり）。
        /// </remarks>
        public static bool VerifyExpClaim(JToken exp, long unixTimeSeconds)
        {
            decimal seconds;
            return CmnJwtToken.TryReadNumericDate(exp, true, out seconds)
                && CmnJwtToken.IsNotExpired(seconds, unixTimeSeconds);
        }

        /// <summary>nbf のクレームを確かめる（トークンの検証の共通部分）</summary>
        /// <param name="nbf">nbf のクレーム（JToken。無ければ null）</param>
        /// <param name="unixTimeSeconds">いまの UNIX 時刻（秒）</param>
        /// <returns>いまが nbf 以後なら true。無い・読めない値は false</returns>
        /// <remarks>
        /// RequestObject の Verify・VerifyCiba が使う（#653）。読み方は VerifyExpClaim と同じ（#661 で公開した）。
        /// **無い nbf も false** なので、nbf を任意とするなら、呼び出し側で null を先に見る。
        /// </remarks>
        public static bool VerifyNbfClaim(JToken nbf, long unixTimeSeconds)
        {
            decimal seconds;
            return CmnJwtToken.TryReadNumericDate(nbf, true, out seconds)
                && CmnJwtToken.IsNotBefore(seconds, unixTimeSeconds);
        }

        /// <summary>nbf のクレームを、時計のずれの許容幅（ClockSkewSeconds）を見て確かめる</summary>
        /// <param name="nbf">nbf のクレーム（JToken。無ければ null）</param>
        /// <param name="unixTimeSeconds">いまの UNIX 時刻（秒）</param>
        /// <returns>nbf が「いま＋許容幅」以前なら true。無い・読めない値は false</returns>
        /// <remarks>
        /// 自由に利用できる（#689）。VerifyNbfClaim に「いま＋ClockSkewSeconds」を渡すのと同じ。
        /// **無い nbf も false** なので、nbf を任意とするなら、呼び出し側で null を先に見る。
        /// </remarks>
        public static bool VerifyNbfClaimWithClockSkew(JToken nbf, long unixTimeSeconds)
        {
            return CmnJwtToken.VerifyNbfClaim(nbf, unixTimeSeconds + CmnJwtToken.ClockSkewSeconds);
        }

        /// <summary>iat のクレームが、未来すぎないことを確かめる（時計のずれの許容幅 ClockSkewSeconds を見る）</summary>
        /// <param name="iat">iat のクレーム（JToken。無ければ null）</param>
        /// <param name="unixTimeSeconds">いまの UNIX 時刻（秒）</param>
        /// <returns>iat が「いま＋許容幅」以前なら true。無い・読めない値は false</returns>
        /// <remarks>
        /// 自由に利用できる（#689）。**どれだけ古いかは見ない**（FAPI 2.0 Security Profile 5.3.2.1 の 13 は、未来の iat だけを求める）。
        /// 読み方は VerifyNbfClaim と同じ（数値の文字列も受ける）。**無い iat も false** なので、iat を任意とするなら、呼び出し側で null を先に見る。
        /// </remarks>
        public static bool VerifyIatClaim(JToken iat, long unixTimeSeconds)
        {
            decimal seconds;
            return CmnJwtToken.TryReadNumericDate(iat, true, out seconds)
                && seconds <= unixTimeSeconds + CmnJwtToken.ClockSkewSeconds;
        }

        /// <summary>いまが exp より前（または同じ秒）か</summary>
        /// <remarks>
        /// **小数はそのまま比べる。** いまの時刻は整数の秒なので、exp を切り捨ててから比べるのと同じ結果になり、
        /// 小数を受けても有効期間は広がらない（RFC 7519 4.1.4。以前の long の比較と同じく、同じ秒は通す）。
        /// </remarks>
        private static bool IsNotExpired(decimal exp, long unixTimeSeconds)
        {
            return exp >= unixTimeSeconds;
        }

        /// <summary>いまが nbf 以後か</summary>
        /// <remarks>
        /// **小数はそのまま比べる。** nbf を切り上げてから比べるのと同じ結果になる（RFC 7519 4.1.5）。
        /// </remarks>
        private static bool IsNotBefore(decimal nbf, long unixTimeSeconds)
        {
            return nbf <= unixTimeSeconds;
        }

        /// <summary>NumericDate（RFC 7519 2）を読む</summary>
        /// <param name="value">クレームの値（JToken。無ければ null）</param>
        /// <param name="acceptString">
        /// 数値の文字列も受けるか。**NumericDate は JSON の数値**だが、exp・nbf は従来から文字列でも読んでいた
        /// （CreateExpClaim などが文字列を返す）ので、互換のために受ける。DPoP の iat は数値だけを受ける（false）
        /// </param>
        /// <param name="seconds">UNIX 時刻（秒。小数を含みうる）</param>
        /// <returns>読めたら true</returns>
        /// <remarks>
        /// **整数・小数・指数表記を読む**（RFC 7519 2 : NumericDate は JSON の数値で、整数でない値も表せる。#647）。
        /// **カルチャに依らない**（CultureInfo.InvariantCulture）。long の範囲を超える値・数値でない値は読めない（false）。
        /// **net48 と net10.0 で結果を揃える**（小数の double を 17 桁で読む）。
        /// 読めなければ seconds は 0。exp・nbf・iat を自前で読む呼び出し側も、これを使う（#661 で公開した）。
        /// </remarks>
        public static bool TryReadNumericDate(JToken value, bool acceptString, out decimal seconds)
        {
            seconds = 0;

            if (value == null)
            {
                return false;
            }

            switch (value.Type)
            {
                case JTokenType.Integer:
                case JTokenType.Float:
                    // JSON の数値を、カルチャに依らない字面にしてから decimal で読み直す。
                    //   **小数は double で届くので、double の値を落とさない 17 桁（"G17"）で字面にする。**
                    //   既定の書式は net48 では 15 桁で、10 桁の秒だと小数が丸まり、exp が最大 1 秒長く通っていた
                    //   （net10.0 の既定は最短の往復できる書式。"G17" で両者を揃える。
                    //    .NET Framework の "R" には往復できない値があるので使わない）。
                    object raw = ((JValue)value).Value;
                    string text = (raw is double)
                        ? ((double)raw).ToString("G17", CultureInfo.InvariantCulture)
                        : ((JValue)value).ToString(CultureInfo.InvariantCulture);
                    return CmnJwtToken.TryParseNumericDate(text, out seconds);

                case JTokenType.String:
                    return acceptString && CmnJwtToken.TryParseNumericDate((string)value, out seconds);

                default:
                    return false;
            }
        }

        /// <summary>NumericDate の文字列を読む（整数・小数・指数表記。カルチャに依らない）</summary>
        /// <param name="value">文字列</param>
        /// <param name="seconds">UNIX 時刻（秒）</param>
        /// <returns>読めたら true</returns>
        /// <remarks>
        /// **long の範囲を超える値は読めない（false）とする。** 以前（long.Parse）は例外で受けなかった範囲で、
        /// 受ける範囲を以前と同じにするため（極端に遠い未来の exp を通さない）。
        /// </remarks>
        private static bool TryParseNumericDate(string value, out decimal seconds)
        {
            if (!decimal.TryParse(value,
                NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite |
                NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                CultureInfo.InvariantCulture, out seconds))
            {
                return false;
            }

            if (seconds > long.MaxValue || seconds < long.MinValue)
            {
                seconds = 0;
                return false;
            }

            return true;
        }

        /// <summary>
        /// aud が、設定の client_id（OAuth2AndOIDCParams.ClientID / ClientIDs）の
        /// いずれかを含むことを確認する。
        /// </summary>
        /// <param name="aud">aud（string か array）</param>
        /// <returns>bool</returns>
        /// <remarks>
        /// 設定で判定する IdToken.Verify / ResponseObject.Verify / AccessToken.Verify が使う（#603・#655）。
        /// 認可サーバを兼ねるか（JwkSetFilePath の有無）によらず、同じ判定をする。
        ///
        /// - **aud は文字列か、文字列の配列に限る**（ContainsAud。RFC 7519 4.1.3）。数値・オブジェクト・入れ子の配列、
        ///   文字列でない要素を含む配列は false（例外にしない）。2026/11/05 までは、数値は文字列に変えて照合し、
        ///   オブジェクトや入れ子の配列は例外（InvalidCastException）になっていた（#655 のレビュー）
        /// - 設定の読み方は ReadConfiguredClientIDs（空白だけの値は無いものとし、設定の JSON が壊れていれば false）
        /// - 設定が無ければ、一致するものが無いので false
        /// </remarks>
        internal static bool VerifyAudByClientIDs(JToken aud)
        {
            List<string> clientIDs = CmnJwtToken.ReadConfiguredClientIDs();

            if (clientIDs == null)
            {
                // 設定の誤り（JSON が壊れている）
                return false;
            }

            return CmnJwtToken.ContainsAud(aud, clientIDs);
        }

        /// <summary>設定の client_id（OAuth2AndOIDCParams.ClientID と ClientIDs を合わせたもの）を読む</summary>
        /// <returns>
        /// client_id の一覧（空白だけの値は除く。どちらも無ければ空）。
        /// ClientIDs が読めなければ null（設定の誤り。net48 は JSON が壊れている、net10.0 は文字列の配列としてバインドできない。呼び出し側は断る）
        /// </returns>
        /// <remarks>
        /// **1 回の検証で 1 回だけ読む**（net48 は、読むたびに JSON を読み直すため。#655 のレビュー）。
        /// 空白だけの値（環境変数の置き換えで空になった値など）は、設定が無いのと同じに扱う。
        /// </remarks>
        internal static List<string> ReadConfiguredClientIDs()
        {
            List<string> clientIDs = new List<string>();

            string clientID = OAuth2AndOIDCParams.ClientID;
            if (!string.IsNullOrWhiteSpace(clientID))
            {
                clientIDs.Add(clientID);
            }

#if NETSTD
            // **net10.0 の構成のバインドは、形が違っても例外にしない**（文字列の配列でない要素は飛ばし、
            //   配列でない値は null になる）。そのままでは「設定が無い」と同じになり、確かめない側に倒れるので、
            //   形を先に見て、文字列の配列でなければ設定の誤りとする（#655 の 2 回目のレビュー）。
            IConfigurationSection section = GetConfigParameter.GetAnyConfigSection("appSettings:OAuth2AndOidcClientIDs");
            if (section.GetChildren().Any(x => x.GetChildren().Any()) ||
                (!string.IsNullOrWhiteSpace(section.Value) && !section.GetChildren().Any()))
            {
                // 要素がオブジェクト・配列、または配列でなく 1 つの値
                return null;
            }
#endif

            List<string> configured;
            try
            {
                configured = OAuth2AndOIDCParams.ClientIDs;
            }
            catch (JsonException)
            {
                // OAuth2AndOidcClientIDs の JSON が壊れている（net48）
                return null;
            }
            catch (InvalidOperationException)
            {
                // OAuth2AndOidcClientIDs を、文字列の一覧としてバインドできない（net10.0）
                return null;
            }

            clientIDs.AddRange(configured.Where(x => !string.IsNullOrWhiteSpace(x)));
            return clientIDs;
        }
        #endregion

        #region クレームの読み取り（RequestObject・JwtAssertion。#653・#654）

        /// <summary>JWS の署名を確かめる（形の壊れた入力でも例外にしない）</summary>
        /// <param name="jws">検証鍵</param>
        /// <param name="jwt">JWS（コンパクト形式。3 区切り）</param>
        /// <returns>署名が正しければ true。形が壊れていれば false</returns>
        /// <remarks>
        /// JWS.Verify は、区切りが足りない・Base64url でない・ヘッダが JSON のオブジェクトでない入力で、
        /// 例外（IndexOutOfRangeException・FormatException・JsonException・NullReferenceException）を投げる。
        /// 外から来る値を検証する口（要求オブジェクト・アサーション）は、それを false にそろえる（#654 のレビュー）。
        ///
        /// **ヘッダの alg が、検証鍵の alg（JWS.JWSHeader.alg）と違えば false**（大文字・小文字を区別する。RFC 8725 3.1。#664）。
        /// 基盤の JWS の型（JWS_RSA・JWS_ECDSA・JWS_HMACSHA）は、Verify の中でも同じ照合をしている。
        /// 呼び出し側が JWS を渡せる版（#664）で、照合しない派生を渡されても、alg の取り違えを通さないために、ここでも見る。
        /// </remarks>
        internal static bool TryVerifySignature(JWS jws, string jwt)
        {
            if (string.IsNullOrEmpty(jwt) || jwt.Split('.').Length != 3)
            {
                return false;
            }

            if (JwtReader.TryReadHeader(jwt) == null)
            {
                // ヘッダが読めない（JSON のオブジェクトでない）
                return false;
            }

            if (jws == null || jws.JWSHeader == null || string.IsNullOrEmpty(jws.JWSHeader.alg) ||
                !string.Equals(JwtReader.TryReadAlg(jwt), jws.JWSHeader.alg, StringComparison.Ordinal))
            {
                // ヘッダの alg が、検証鍵の alg と違う（無い・文字列でないものも）
                return false;
            }

            try
            {
                return jws.Verify(jwt);
            }
            catch (FormatException)
            {
                // Base64url でない
                return false;
            }
            catch (JsonException)
            {
                // ヘッダの値の型が違う
                return false;
            }
            catch (CryptographicException)
            {
                // 署名の長さが違うなど
                return false;
            }
        }

        /// <summary>壊れたバイト列で例外を投げる UTF-8（置き換え文字にしない）</summary>
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        /// <summary>JWS のペイロードを、UTF-8 の JSON として正しいときだけ文字列にする（署名を確かめた後に呼ぶ）</summary>
        /// <param name="jws">JWS</param>
        /// <param name="jwtPayload">ペイロードの文字列（正しくなければ null）</param>
        /// <returns>UTF-8 として正しく、JSON の文法に合えば true</returns>
        /// <remarks>
        /// RFC 7519 7.2 の 10（クレームは UTF-8 の JSON）、RFC 8725 3.7（UTF-8 だけを使い、ほかの符号化を認めない）。
        /// CustomEncode.ByteToString（Encoding.UTF8）は、正しくないバイト列を置き換え文字（U+FFFD）にして読むので使わない（#820）。
        /// Public の JWS.TryDecodeUtf8 と同じ読み方（アセンブリが違うので、ここにも置く）。
        /// **JSON の文法（RFC 8259）に合わないペイロード（一重引用符・引用符の無い名前・末尾のカンマ・コメント）も false**
        /// （RFC 7519 7.2 の 10：完全に有効な JSON のオブジェクト。Newtonsoft.Json は受けるので、StrictJson で確かめる。#890）。
        /// </remarks>
        internal static bool TryReadPayloadString(string jws, out string jwtPayload)
        {
            try
            {
                jwtPayload = CmnJwtToken.StrictUtf8.GetString(
                    CustomEncode.FromBase64UrlString(jws.Split('.')[1]));

                // JSON の文法に合わなければ断る（RFC 7519 7.2 の 10・RFC 7515 10.12。#890）
                if (!StrictJson.IsValid(jwtPayload))
                {
                    jwtPayload = null;
                    return false;
                }

                return true;
            }
            catch (DecoderFallbackException)
            {
                jwtPayload = null;
                return false;
            }
        }

        /// <summary>JWS のペイロードを読む（署名を確かめた後に呼ぶ）</summary>
        /// <param name="jws">JWS</param>
        /// <returns>JSON のオブジェクト。オブジェクトでなければ null</returns>
        /// <remarks>
        /// **日付の形の文字列を、日付に変えずに読む**（DateParseHandling.None）。
        /// 既定（DateTime）では "2026-11-05T00:00:00Z" のような値が JTokenType.Date になり、
        /// 文字列のクレーム（ReadStringClaim）として読めず、正しい JWT を断ってしまう（#653 ph1 のレビュー）。
        /// </remarks>
        internal static JObject ReadPayloadObject(string jws)
        {
            try
            {
                // UTF-8 として正しくなければ読めない（RFC 7519 7.2 の 10・RFC 8725 3.7。#820）
                string jwtPayload;
                if (!CmnJwtToken.TryReadPayloadString(jws, out jwtPayload))
                {
                    return null;
                }

                return JsonConvert.DeserializeObject(jwtPayload,
                    new JsonSerializerSettings { DateParseHandling = DateParseHandling.None }) as JObject;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>文字列のクレームを読む</summary>
        /// <param name="jobj">ペイロード</param>
        /// <param name="name">クレーム名</param>
        /// <returns>空でない文字列なら、その値。無い・空・文字列でないなら null</returns>
        internal static string ReadStringClaim(JObject jobj, string name)
        {
            JToken value = jobj[name];

            if (value == null || value.Type != JTokenType.String)
            {
                return null;
            }

            string text = (string)value;
            return string.IsNullOrEmpty(text) ? null : text;
        }

        /// <summary>aud の値が、すべて信頼する相手か（文字列、または文字列の配列。RFC 7519 4.1.3）</summary>
        /// <param name="aud">aud のクレーム</param>
        /// <param name="trustedAuds">信頼する aud の集合（自分の client_id）</param>
        /// <returns>
        /// 文字列なら、それが trustedAuds のいずれかと一致すれば true。
        /// 配列なら、空でなく、要素がすべて文字列で、すべて trustedAuds のいずれかと一致すれば true（大文字・小文字を区別する完全一致）。
        /// それ以外（null・数値・オブジェクト・空の配列）は false
        /// </returns>
        /// <remarks>
        /// ID トークンの aud の照合に使う：OpenID Connect Core 1.0 3.1.3.7 の 3
        /// 「aud が自分の client_id を含まない、または**信頼しない相手を含む**なら断る」（#804）。
        /// ContainsAud（含めば通す）は、アクセス トークン・JARM など、含むことだけを求める仕様の照合に使う。
        /// </remarks>
        internal static bool AllAudsTrusted(JToken aud, IEnumerable<string> trustedAuds)
        {
            if (aud == null || trustedAuds == null)
            {
                return false;
            }
            else if (aud.Type == JTokenType.String)
            {
                return CmnJwtToken.ContainsAud(aud, trustedAuds);
            }
            else if (aud.Type == JTokenType.Array)
            {
                JArray values = (JArray)aud;
                if (values.Count == 0)
                {
                    return false;
                }

                foreach (JToken item in values)
                {
                    // 文字列でない要素・信頼しない値が 1 つでもあれば断る
                    if (item.Type != JTokenType.String || !CmnJwtToken.ContainsAud(item, trustedAuds))
                    {
                        return false;
                    }
                }
                return true;
            }
            else
            {
                return false;
            }
        }

        /// <summary>
        /// aud の値が、すべて設定の client_id（OAuth2AndOIDCParams.ClientID / ClientIDs）か（ID トークン用。#804）
        /// </summary>
        /// <param name="aud">aud のクレーム</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 設定で判定する IdToken.Verify が使う。設定の読み方は VerifyAudByClientIDs と同じ（ReadConfiguredClientIDs）。
        /// ClientIDs を自分の client_id として扱うのは、認可サーバを兼ねる配備の自己テストのため（#603）。
        /// </remarks>
        internal static bool VerifyAllAudsByClientIDs(JToken aud)
        {
            List<string> clientIDs = CmnJwtToken.ReadConfiguredClientIDs();

            if (clientIDs == null)
            {
                // 設定の誤り（JSON が壊れている）
                return false;
            }

            return CmnJwtToken.AllAudsTrusted(aud, clientIDs);
        }

        /// <summary>aud が在るか（文字列、または文字列の配列。RFC 7519 4.1.3）。期待する値があれば照合する</summary>
        /// <param name="aud">aud のクレーム</param>
        /// <param name="expectedAuds">期待する aud の集合。null なら照合しない（在ることだけを見る）</param>
        /// <returns>
        /// expectedAuds が null なら、空でない値を 1 つ以上含めば true。
        /// expectedAuds があれば、そのいずれかと一致する値を含めば true（大文字・小文字を区別する完全一致。正規化しない）。
        /// 配列に文字列でない要素があれば false
        /// </returns>
        internal static bool ContainsAud(JToken aud, IEnumerable<string> expectedAuds)
        {
            Func<string, bool> match = value => (expectedAuds == null)
                ? !string.IsNullOrEmpty(value)
                : expectedAuds.Any(x => !string.IsNullOrEmpty(x) && string.Equals(value, x, StringComparison.Ordinal));

            if (aud == null)
            {
                return false;
            }
            else if (aud.Type == JTokenType.String)
            {
                return match((string)aud);
            }
            else if (aud.Type == JTokenType.Array)
            {
                bool any = false;
                foreach (JToken item in (JArray)aud)
                {
                    if (item.Type != JTokenType.String)
                    {
                        // 文字列でない要素は受けない
                        return false;
                    }

                    any |= match((string)item);
                }
                return any;
            }
            else
            {
                return false;
            }
        }

        #endregion
    }
}
