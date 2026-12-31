//**********************************************************************************
//* Copyright (C) 2007,2016 Hitachi Solutions,Ltd.
//*  2026/12/31  玄人 幸道         組の jwks_uri から引く検証の鍵を、kid と alg で選ぶようにした（RemoteJwkSetStore.GetJwkAsync(jwkSetUrl, kid, alg, httpClient)。#884）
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

//*  2026/12/17  玄人 幸道         ヘッダの typ が at+jwt であることを確かめる Verify（requireAtJwt を受ける版）を足し、
//*                                設定を読む版は OAuth2AndOidcRequireAtJwt が true なら確かめるようにした（RFC 9068 4。#805）
//**********************************************************************************
//* クラス名        ：AccessToken
//* クラス日本語名  ：AccessToken
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//* 
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2017/09/07  西野 大介         新規作成
//*  2017/11/29  西野 大介         DateTimeOffset.ToUnixTimeSecondsの前方互換メソッドの使用
//*  2018/03/28  西野 大介         .NET Standard対応で、幾らか、I/F変更あり。
//*  2018/11/28  西野 大介         証明書 & Jwk対応 + jkuチェック対応の追加
//*  2018/11/28  西野 大介         リネーム（JwtToken -> AccessToken）
//*  2020/06/23  西野 大介         audの検証を見直した（Keycloakコンパチ）
//*  2026/10/12  玄人 幸道         Verifyに、検証鍵（JWS）と期待するiss / audの集合を受けるオーバーロードを追加（#601）。
//*                                既存の版は鍵もissも自分の設定で判定し、audは確認しない。
//*  2026/11/05  玄人 幸道         Verifyで、exp を小数の NumericDate でも読み、無い・読めない値を例外にせず false にした（#647）
//*  2026/11/05  玄人 幸道         設定を読む Verify で、設定の client_id（ClientID / ClientIDs）が在れば aud を確かめるようにした（#655）。
//*                                設定が無ければ従来どおり確かめない（4.0 で断る予定）
//*  2026/11/05  玄人 幸道         設定を 1 回だけ読み、空白だけの値は無いもの、壊れた JSON は断るとした（#655 のレビュー）
//*  2026/12/12  玄人 幸道         設定を読む Verify で、期待する iss（SpRp_Issuer）が空なら false にした（iss の無いトークンを通していた。#779）
//*  2026/12/13  玄人 幸道         jws・iss・aud を受ける Verify：jws が null なら鍵を設定から選ぶことを remarks に書き、
//*                                aud がオブジェクトなどのとき、例外ではなく false にした（CmnJwtToken.ContainsAud で照合する。IdToken の横展開。#786）
//*  2026/12/15  玄人 幸道         nbf が在れば確かめるようにした（RFC 7519 4.1.5。#803）
//*  2026/12/19  玄人 幸道         結果（AccessTokenVerifyResult：理由・種類・主体・scope・cnf）を返す VerifyForResource と、
//*                                種類を真偽のクレームで見分ける KindByBooleanClaim を足した（RFC 9068 4・RFC 9700 4.15.1。#825）
//*  2026/12/19  玄人 幸道         typ（at+jwt）を確かめるとき、JWE なら外側のヘッダではなく、復号した中の JWS のヘッダを見るようにした（#825）
//*  2026/12/19  玄人 幸道         Verify（VerifyCore）でも、範囲を scope（空白区切り。RFC 9068 2.2.3）と scopes（配列）の両方から読み、
//*                                roles・scopes は文字列の配列のときだけ読むようにした（VerifyForResource と同じ読み方。ReadScopes。#838）
//*  2026/12/21  玄人 幸道         結果を返す VerifyForResource（未配布）を Verify のオーバーロードに戻し（7 引数の版。5 引数の版は、
//*                                bool を返す設定の版と引数の数が重なり CS0012 になるので落とした）、設定を読む版（2 引数）と、
//*                                種類を見分ける関数を作る KindByPresenceClaim・KindByRule を足し、bool を返す Verify を Obsolete にした（#851）
//*  2026/12/29  玄人 幸道         信頼する認可サーバの組（TrustedIssuer：iss・jwks_uri・aud・typ）の一覧を受ける Verify（4 引数）を足した。
//*                                トークンの iss で組を選び、その組の鍵・aud だけで確かめる（複数の認可サーバ。#855）
//*  2026/12/29  玄人 幸道         設定を読む Verify（2 引数）が、設定 OAuth2AndOidcTrustedIssuers が在れば、その組の一覧だけで確かめるようにした（#855）
//**********************************************************************************

using System;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

#if NETSTD
using Microsoft.Extensions.Configuration;
#endif

using Touryo.Infrastructure.Public.Util;
using Touryo.Infrastructure.Public.Security.Jwt;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>
    /// OAuth2やOIDC関連のAccessToken処理
    /// </summary>
    public class AccessToken
    {
        #region Create
        // AuthZに実装（パラメタ体系が違うため）
        #endregion

        #region Verify
        /// <summary>汎用認証サイトの発行したAccessTokenを検証する。</summary>
        /// <param name="access_token">
        /// AccessTokenで以下の項目が必要
        ///  - iss
        ///  - aud
        ///  - iat
        ///  - exp
        ///  - sub
        ///  - roles  (option)
        ///  - scope  (option。空白区切りの文字列。RFC 9068 2.2.3)
        ///  - scopes (option。文字列の配列。汎用認証サイト)
        ///  - その他 (option)
        /// </param>
        /// <param name="sub">out string</param>
        /// <param name="roles">out List(string)</param>
        /// <param name="scopes">out List(string)</param>
        /// <param name="jobj">out JObject</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 検証鍵・iss は、設定（CmnClientParams / OAuth2AndOIDCParams）から判定する。
        ///
        /// **範囲（out scopes）は、scope（空白区切り。RFC 9068 2.2.3）と scopes（文字列の配列。汎用認証サイト）の和で、重なりを除く**
        /// （結果を返す Verify と同じ。#838）。2026/12/19 までは scopes だけを読み、scope しか持たないトークン（Keycloak など）では空だった。
        /// roles・scopes は、文字列の配列のときだけ、その文字列の要素を読む（配列でない値は空。2026/12/19 までは、配列でない値で例外になりえた）。
        /// ほかのオーバーロード（jws / iss / auds を受ける版）も同じ。
        ///
        /// **期待する iss（CmnClientParams.Isser。設定 SpRp_Issuer、空なら改名前の SpRp_Isser）が空なら false**
        /// （照合できないため。iss の照合は RFC 9068 4 で MUST）。aud と違い、設定が無いときに確かめない扱いにはしない。
        /// 2026/12/12 まで、設定が無いと、iss の無いアクセス トークンを通していた（#779。iss の在るトークンは、以前から false）。
        ///
        /// **aud は、設定の client_id（OAuth2AndOIDCParams.ClientID / ClientIDs）が在れば、そのいずれかを含むことを確かめる**（#655）。
        /// IdToken の設定を読む版（#603）と同じ判定（CmnJwtToken.VerifyAudByClientIDs）で、aud に client_id が入る形式
        /// （汎用認証サイトなど）に合う。リソース サーバは、受け付けるクライアントの client_id を OAuth2AndOidcClientIDs に並べる。
        /// 2026/11/05 まで、aud は確かめていなかった（Keycloak コンパチ）。
        ///
        /// **ClientID も ClientIDs も設定されていなければ、従来どおり aud を確かめない**（壊さないため）。
        /// 4.0 で、設定が無いときも断る既定に変える予定である（#655）。
        /// Keycloak のトークンを受けるなら、Keycloak 側で aud を付ける設定（Audience mapper）が要る。
        ///
        /// 鍵・iss を指定する場合や、aud を別の値で確かめる場合は、jws / iss / auds を受けるオーバーロードを使う（#601）。
        ///
        /// **設定 OAuth2AndOidcRequireAtJwt が true なら、ヘッダの typ が at+jwt（application/at+jwt）でなければ false**（RFC 9068 4。#805）。
        /// JWE なら、復号して署名を確かめた中の JWS のヘッダを見る（#825）。
        /// 無ければ（既定）typ を見ない（従来どおり）。そのときは、同じ発行者の ID トークンなども、iss・aud・exp が合えば通る。
        /// </remarks>
        [Obsolete("This overload does not tell user tokens from client-only tokens (RFC 9700 4.15.1). Use Verify(string, Func<JObject, AccessTokenVerifyResult.Kinds>) or Verify(string, JWS, string, string[], Func<JObject, AccessTokenVerifyResult.Kinds>, Func<JObject, bool>, bool), which return AccessTokenVerifyResult.")]
        public static bool Verify(string access_token,
            out string sub, out List<string> roles, out List<string> scopes, out JObject jobj)
        {
            return AccessToken.VerifyCore(access_token,
                null, CmnClientParams.Isser,
                AccessToken.VerifyAudBySettings, OAuth2AndOIDCParams.RequireAtJwt,
                out sub, out roles, out scopes, out jobj);
        }

        /// <summary>aud を、設定の client_id で確かめる（設定を読む版の aud の判定。【4.0 で外す（#865）】：VerifyByClientSettings と、Obsolete の bool を返す設定の版が使う）</summary>
        /// <param name="aud">aud のクレーム</param>
        /// <returns>bool</returns>
        /// <remarks>
        /// 設定（OAuth2AndOIDCParams.ClientID / ClientIDs）が在れば、そのいずれかを含むことを確かめる（#655）。
        /// 判定は CmnJwtToken.VerifyAudByClientIDs と同じ（ContainsAud。文字列でない aud は false）。
        /// - どちらも無ければ（空白だけの値も無いものとする）、従来どおり確かめない（true）。4.0 で、無いときも断る既定に変える予定
        /// - **ClientIDs の JSON が壊れていれば、設定の誤りとして断る**（false。例外にしない）
        /// 設定は 1 回の検証で 1 回だけ読む（CmnJwtToken.ReadConfiguredClientIDs）。
        /// </remarks>
        private static bool VerifyAudBySettings(JToken aud)
        {
            List<string> clientIDs = CmnJwtToken.ReadConfiguredClientIDs();

            if (clientIDs == null)
            {
                // 設定の誤り（JSON が壊れている）：断る（#655 のレビュー）
                return false;
            }

            if (clientIDs.Count == 0)
            {
                // 設定が無い：従来どおり aud を確かめない（Keycloak コンパチ。4.0 で断る予定。#655）
                return true;
            }

            return CmnJwtToken.ContainsAud(aud, clientIDs);
        }

        /// <summary>AccessTokenを、指定した検証鍵・iss・audの集合で検証する。</summary>
        /// <param name="access_token">string</param>
        /// <param name="jws">
        /// 署名の検証に使う、発行者（認可サーバ）の鍵（JWS_RS256_Param, JWS_RS256_X509 など）。
        /// null なら、CmnJwtToken.Verify(jwtToken, out jwtPayload) と同じ方法で選ぶ。
        /// </param>
        /// <param name="iss">期待する iss（発行者の Issuer）</param>
        /// <param name="auds">
        /// 期待する aud の集合。access_token の aud が、このいずれかと一致すれば通す。
        /// aud に client_id が入る形式なら、受け付けるクライアント（SP・RP）の client_id の一覧。
        /// aud に RS の識別子が入る形式（RFC 9068）なら、RS 自身の識別子。
        /// </param>
        /// <param name="sub">out string</param>
        /// <param name="roles">out List(string)</param>
        /// <param name="scopes">out List(string)</param>
        /// <param name="jobj">out JObject</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 自由に利用できる。
        ///
        /// **iss・aud は、渡した値で確かめる**（設定の CmnClientParams.Isser / OAuth2AndOIDCParams.ClientID は見ない）。
        /// **検証鍵は、jws を渡せば設定を見ない。jws が null なら、CmnJwtToken.Verify(jwtToken, out jwtPayload) と同じく設定から選ぶ**
        /// （OAuth2AndOIDCParams.JwkSetFilePath・jwks_uri（JwkSetStore）・CmnClientParams の証明書。#786）。
        /// aud は必ず確認する（RFC 9700 2.3 / RFC 9068 4）。
        /// aud が array の場合は、期待する aud のいずれかを含むことを確認する。
        /// **aud が文字列でも文字列の配列でもない（オブジェクト・数値、配列にオブジェクトを含むなど）なら false**（RFC 7519 4.1.3）。
        /// 2026/12/13 まで、配列の中のオブジェクトで例外（ArgumentException など）を投げ、数値は文字列にして照合していた（#786）。
        /// **typ（at+jwt）は確認しない**（従来どおり）。同じ発行者の ID トークンなども、iss・aud・exp が合えば通る。
        /// **RFC 9068 4 のとおり typ を確かめるなら、requireAtJwt を受ける版に true を渡す**（#805）。
        /// Keycloakの access_token を検証する場合は、Keycloak 側で aud を付与する設定（Audience mapper）が要る。
        /// </remarks>
        [Obsolete("This overload does not tell user tokens from client-only tokens (RFC 9700 4.15.1). Use Verify(string, Func<JObject, AccessTokenVerifyResult.Kinds>) or Verify(string, JWS, string, string[], Func<JObject, AccessTokenVerifyResult.Kinds>, Func<JObject, bool>, bool), which return AccessTokenVerifyResult.")]
        public static bool Verify(string access_token,
            JWS jws, string iss, string[] auds,
            out string sub, out List<string> roles, out List<string> scopes, out JObject jobj)
        {
            return AccessToken.Verify(access_token, jws, iss, auds, false,
                out sub, out roles, out scopes, out jobj);
        }

        /// <summary>AccessTokenを、指定した検証鍵・iss・audの集合で検証する。typ（at+jwt）を確かめるかを指定できる。</summary>
        /// <param name="access_token">string</param>
        /// <param name="jws">署名の検証に使う、発行者（認可サーバ）の鍵。null なら設定から選ぶ（requireAtJwt を受けない版と同じ）</param>
        /// <param name="iss">期待する iss（発行者の Issuer）</param>
        /// <param name="auds">期待する aud の集合（requireAtJwt を受けない版と同じ）</param>
        /// <param name="requireAtJwt">
        /// true なら、ヘッダの typ が at+jwt（application/at+jwt）でなければ false（RFC 9068 4。#805）。
        /// JWE（Nested JWT）なら、外側の JWE のヘッダではなく、復号して署名を確かめた中の JWS のヘッダを見る（外側のヘッダは署名で守られていない。#825）。
        /// false なら typ を見ない（requireAtJwt を受けない版と同じ）
        /// </param>
        /// <param name="sub">out string</param>
        /// <param name="roles">out List(string)</param>
        /// <param name="scopes">out List(string)</param>
        /// <param name="jobj">out JObject</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 自由に利用できる。typ のほかは、requireAtJwt を受けない版と同じ。
        /// typ を確かめると、同じ発行者の ID トークン（typ が JWT・無い）を、アクセス トークンとして受けない。
        /// at+jwt を付けない認可サーバのトークンを受けるなら、false を渡す。
        /// typ の照合は JWS.HasTyp（大文字・小文字を区別しない。RFC 7515 4.1.9）。
        /// </remarks>
        [Obsolete("This overload does not tell user tokens from client-only tokens (RFC 9700 4.15.1). Use Verify(string, Func<JObject, AccessTokenVerifyResult.Kinds>) or Verify(string, JWS, string, string[], Func<JObject, AccessTokenVerifyResult.Kinds>, Func<JObject, bool>, bool), which return AccessTokenVerifyResult.")]
        public static bool Verify(string access_token,
            JWS jws, string iss, string[] auds, bool requireAtJwt,
            out string sub, out List<string> roles, out List<string> scopes, out JObject jobj)
        {
            if (string.IsNullOrEmpty(iss))
            {
                throw new ArgumentNullException(nameof(iss));
            }

            if (auds == null || auds.Length == 0)
            {
                throw new ArgumentNullException(nameof(auds));
            }

            return AccessToken.VerifyCore(access_token,
                jws, iss,
                // aud が無い、空の場合は、一致させない。文字列、または文字列の配列だけを受ける（RFC 7519 4.1.3）。
                // オブジェクトなどは、例外にせず false（#786）
                audToken => CmnJwtToken.ContainsAud(audToken, auds), requireAtJwt,
                out sub, out roles, out scopes, out jobj);
        }

        /// <summary>AccessTokenを検証する（共通部分）。</summary>
        /// <param name="access_token">string</param>
        /// <param name="jws">検証鍵（null なら設定から選ぶ）</param>
        /// <param name="expectedIss">期待する iss</param>
        /// <param name="verifyAud">aud の確認</param>
        /// <param name="requireAtJwt">ヘッダの typ が at+jwt であることを求めるか（RFC 9068 4。#805）</param>
        /// <param name="sub">out string</param>
        /// <param name="roles">out List(string)</param>
        /// <param name="scopes">out List(string)</param>
        /// <param name="jobj">out JObject</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// nbf が在れば、CmnJwtToken.VerifyNbfClaimWithClockSkew で確かめる（未来すぎる・読めない値は false。無ければ見ない。RFC 7519 4.1.5。#803）。
        /// 2026/12/15 まで nbf を読まず、先の時刻の nbf も通していた。
        /// </remarks>
        private static bool VerifyCore(string access_token,
            JWS jws, string expectedIss, Func<JToken, bool> verifyAud, bool requireAtJwt,
            out string sub, out List<string> roles, out List<string> scopes, out JObject jobj)
        {
            sub = "";
            roles = new List<string>();
            scopes = new List<string>();
            jobj = null;

            // typ（at+jwt）は、求められたときだけ確かめる（RFC 9068 4。#805）。素の JWS なら署名の前に確かめる。
            // JWE は、外側のヘッダが署名で守られていない（誰でも作れる）ので、復号した中の JWS で、署名の後に確かめる（#825。
            //   2026/12/19 までは外側の JWE のヘッダだけを見て、中の JWS の typ を見ていなかった）
            bool isJwe = AccessToken.IsJwe(access_token);
            if (requireAtJwt && !isJwe && !JWS.HasTyp(access_token, JwtConst.AT_JWT))
            {
                return false;
            }

            // JWS検証
            string jwtPayload = "";
            string alg;
            string verifiedJws;
            if (CmnJwtToken.Verify(access_token, jws, null, out jwtPayload, out alg, out verifiedJws)
                && (!requireAtJwt || !isJwe || JWS.HasTyp(verifiedJws, JwtConst.AT_JWT)))
            {
                jobj = ((JObject)JsonConvert.DeserializeObject(jwtPayload));

                #region クレーム検証

                string iss = (string)jobj[OAuth2AndOIDCConst.iss];
                JToken aud = jobj[OAuth2AndOIDCConst.aud];
                //string iat = (string)jobj[OAuth2AndOIDCConst.iat];

                sub = (string)jobj[OAuth2AndOIDCConst.sub];

                // roles・scopes は、結果を返す Verify と同じ読み方にする（文字列の配列だけ。scope と scopes の和。#838）。
                // ReadStrings は文字列 1 つも読むが、roles・scopes は as JArray で渡すので、文字列 1 つ（"admin" など）は空になる
                roles = AccessToken.ReadStrings(jobj[OAuth2AndOIDCConst.Scope_Roles] as JArray);
                scopes = AccessToken.ReadScopes(jobj);

                long unixTimeSeconds = DateTimeOffset.Now.ToUnixTimeSeconds();

                // exp は小数の NumericDate も読む。無い・読めない値は、例外にせず検証の失敗にする（RFC 7519 2。#647）
                // 期待する iss が空なら、照合できないので断る（設定を読む版で、SpRp_Issuer が無いとき。#779）。
                //   2026/12/12 まで、null どうしが一致し、iss の無いアクセス トークンを通していた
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
            }

            // 認証に失敗
            return false;
        }
        #endregion

        #region Verify（結果を返す。資源サーバ向け。#825・#851）

        /// <summary>
        /// アクセス トークンを、設定（鍵・iss・aud・typ）で確かめ、結果（理由・種類・主体・scope・cnf）を返す（#851）。
        /// </summary>
        /// <param name="access_token">アクセス トークン（JWS か、JWS を入れた JWE）</param>
        /// <param name="classifyKind">
        /// トークンの種類を見分ける関数。null なら種類は Unknown。
        /// 設定（OAuth2AndOidcTokenKindRule）で選ぶなら KindByRule() を渡す
        /// </param>
        /// <returns>検証の結果（使ってよいかは IsValid だけで判断する）</returns>
        /// <remarks>
        /// 自由に利用できる。
        ///
        /// **設定 OAuth2AndOidcTrustedIssuers（信頼する認可サーバの組の一覧）が在れば、それだけで確かめる**（#855。組の一覧を受ける 4 引数の版と同じ）。
        /// 下の表の設定（SpRp_Issuer・SpRp_JwkSetUri・OAuth2AndOidcClientID(s)・OAuth2AndOidcRequireAtJwt の typ の判定）は、アクセス トークンの確かめには使わない
        /// （OAuth2AndOidcRequireAtJwt は、組に require_at_jwt が無いときの既定になる）。**形が誤っていれば InvalidIssuer**（確かめない側に倒さない）。
        /// 書き方は TryReadConfiguredTrustedIssuers の remarks と 13_CONFIGURATION.md。
        /// **OAuth2AndOidcTrustedIssuers が無ければ、従来どおり下の表の設定で確かめる**（認可サーバは 1 つ。bool を返す設定の版（Obsolete）と同じ設定・同じ鍵）。
        /// この経路（クライアントの設定 SpRp_Issuer・SpRp_JwkSetUri を借りる形）は非推奨で、4.0 で外す予定（#865）。
        /// bool を返す設定の版（Obsolete）は、OAuth2AndOidcTrustedIssuers を読まない（従来どおり下の表の設定だけ）。
        /// | 項目 | 読むもの（OAuth2AndOidcTrustedIssuers が無いとき） |
        /// |---|---|
        /// | 検証鍵 | 設定から選ぶ（CmnJwtToken.Verify に jws を渡さない。kid で jwks_uri（SpRp_JwkSetUri）か JwkSetFilePath の JWK、引けなければ証明書。JWE は復号してから中の JWS で選ぶ） |
        /// | iss | CmnClientParams.Isser（設定 SpRp_Issuer）。**空なら InvalidIssuer**（#779） |
        /// | aud | 設定の client_id（OAuth2AndOIDCParams.ClientID / ClientIDs）のいずれかを含むこと。**どちらも無ければ確かめない**（従来どおり。4.0 で断る予定。#656）。ClientIDs の JSON が壊れていれば InvalidAudience |
        /// | typ（at+jwt） | 設定 OAuth2AndOidcRequireAtJwt（無ければ確かめない。従来どおり。#805） |
        ///
        /// 失効は確かめない（確かめるなら、引数で受ける版に isRevoked を渡す）。確かめる順と、種類の扱いは、引数で受ける版の remarks のとおり。
        /// **引数の数を 2 にしたのは、bool を返す版（5・8・9）と重ねないため**（同じ数だと、Public.Security を参照しない呼び出し側が CS0012 になる。#825・#851）。
        /// </remarks>
        public static AccessTokenVerifyResult Verify(string access_token,
            Func<JObject, AccessTokenVerifyResult.Kinds> classifyKind)
        {
            // 設定 OAuth2AndOidcTrustedIssuers が在れば、その組の一覧だけで確かめる（#855）。形が誤っていれば断る
            List<TrustedIssuer> trustedIssuers;
            if (!AccessToken.TryReadConfiguredTrustedIssuers(out trustedIssuers))
            {
                return AccessToken.Fail(AccessTokenVerifyResult.Reasons.InvalidIssuer);
            }

            if (trustedIssuers != null)
            {
                return AccessToken.VerifyByTrustedIssuersCore(access_token, trustedIssuers, classifyKind, null);
            }

            return AccessToken.VerifyByClientSettings(access_token, classifyKind);
        }

        /// <summary>
        /// 【4.0 で外す（#865）】設定を読む Verify の、OAuth2AndOidcTrustedIssuers が無いときの経路。
        /// クライアントの設定（SpRp_Issuer・SpRp_JwkSetUri・JwkSetFilePath・証明書）と、OAuth2AndOidcClientID(s) で確かめる（認可サーバは 1 つ）。
        /// </summary>
        /// <param name="access_token">アクセス トークン</param>
        /// <param name="classifyKind">種類を見分ける関数（null なら Unknown）</param>
        /// <returns>検証の結果</returns>
        /// <remarks>
        /// 非推奨（#855）。資源サーバの確かめが、クライアントの設定を借りる形で、OAuth2AndOidcClientID(s) が無ければ aud を確かめない（#656）。
        /// 4.0 で外すときは、このメソッドと、印を付けた VerifyResultCore の jws が null の分かれ・VerifyAudBySettings も見る。
        /// </remarks>
        private static AccessTokenVerifyResult VerifyByClientSettings(string access_token,
            Func<JObject, AccessTokenVerifyResult.Kinds> classifyKind)
        {
            return AccessToken.VerifyResultCore(access_token, null, CmnClientParams.Isser,
                AccessToken.VerifyAudBySettings, classifyKind, null, OAuth2AndOIDCParams.RequireAtJwt);
        }

        /// <summary>
        /// アクセス トークンを、資源サーバの側で確かめ、結果（理由・種類・主体・scope・cnf）を返す。
        /// 鍵・iss・aud・失効の確かめ・typ（at+jwt）を確かめるかを、引数で指定する。
        /// </summary>
        /// <param name="access_token">アクセス トークン（JWS か、JWS を入れた JWE）</param>
        /// <param name="jws">署名の検証に使う、発行者（認可サーバ）の鍵。**null は不可**（設定から選ばない。設定から選ぶなら、設定を読む版を使う）</param>
        /// <param name="iss">期待する iss（発行者の Issuer）。完全に一致させる</param>
        /// <param name="auds">期待する aud の集合（トークンの aud が、このいずれかを含めば通す）</param>
        /// <param name="classifyKind">トークンの種類を見分ける関数。null なら種類は Unknown</param>
        /// <param name="isRevoked">
        /// 失効を確かめる関数（確かめた後のペイロードを受け、失効していれば true。jti の失効の記録を引くなど）。
        /// null なら確かめない。**ほかの確かめがすべて通った後にだけ呼ぶ**
        /// </param>
        /// <param name="requireAtJwt">
        /// true なら、ヘッダの typ が at+jwt（application/at+jwt。大文字・小文字を区別しない）でなければ断る（RFC 9068 4）。
        /// at+jwt を付けない認可サーバ（Keycloak の既定など）のトークンを受けるときだけ false にする
        /// </param>
        /// <returns>検証の結果（使ってよいかは IsValid だけで判断する）</returns>
        /// <remarks>
        /// 自由に利用できる（#825。#851 で、名前を VerifyForResource から Verify に戻した）。
        ///
        /// **確かめる順**（最初に落ちた理由を Reason に入れる）
        /// | 順 | 確かめること | 落ちたときの Reason |
        /// |---|---|---|
        /// | 1 | typ が at+jwt（requireAtJwt が true のとき。RFC 9068 4。JWE（Nested JWT）なら、外側のヘッダではなく、署名の後に、復号した中の JWS のヘッダを見る（外側のヘッダは署名で守られていない）） | InvalidTyp |
        /// | 2 | 署名（none・HS*・鍵の alg と違う alg を受けない。JWE なら復号も。CmnJwtToken.Verify の remarks） | InvalidSignature |
        /// | 3 | ペイロードが JSON のオブジェクト | Malformed |
        /// | 4 | iss が、期待する値と完全に一致する文字列（RFC 9068 4） | InvalidIssuer |
        /// | 5 | exp が在り、過ぎていない（RFC 9068 4。CmnJwtToken.VerifyExpClaim。時計のずれの許容幅（ClockSkewSeconds）は掛けない。exp と同じ秒は通す（OTR-REQ-RFC7519-4.1.4-1）。RFC 9068 4 では許容幅は MAY） | Expired |
        /// | 6 | nbf が在れば、時計のずれの許容幅を超えて未来でない（RFC 7519 4.1.5。CmnJwtToken.VerifyNbfClaimWithClockSkew） | NotYetValid |
        /// | 7 | aud が、期待する値のいずれかを含む（RFC 9068 4。CmnJwtToken.ContainsAud） | InvalidAudience |
        /// | 8 | isRevoked が true を返さない | Revoked |
        ///
        /// 落ちたら、資源サーバは RFC 6750 3.1 の invalid_token（401）を返す。
        ///
        /// **種類（Kind）は、すべて通った後に classifyKind で見分ける。部品は sub から推測しない**
        /// （sub を利用者として引けたら利用者のトークンとみなす、とはしない。RFC 9700 4.15.1。MultiPurposeAuthSite#544 の取り違え）。
        /// classifyKind が Unknown を返したら、そのまま Unknown を返す（使ってよいかとは別。IsValid は true）。
        /// **利用者として扱うのは Kind が User のときだけにすること。**
        ///
        /// **署名の検証鍵は jws だけを使う。** 設定から選ぶのは設定を読む版（2 引数）だけで、この版は null を設定へ倒さない（Framework の ANALYSIS.md 11 節の 6）。
        /// JWE の復号は、bool を返す版と同じく、設定の秘密鍵（DecryptionAlg の alg）で行う（CmnJwtToken.Verify）。
        /// 鍵の入れ替えに備えるなら、呼び出し側が、ヘッダの kid（JwtReader.TryReadKid）で鍵を選んでから渡す。
        ///
        /// bool を返す版との違い：typ を既定で確かめる、理由・種類・client_id・jti・cnf を返す、失効を確かめられる、鍵の null を受けない。
        /// </remarks>
        public static AccessTokenVerifyResult Verify(string access_token,
            JWS jws, string iss, string[] auds,
            Func<JObject, AccessTokenVerifyResult.Kinds> classifyKind,
            Func<JObject, bool> isRevoked, bool requireAtJwt)
        {
            if (jws == null)
            {
                throw new ArgumentNullException(nameof(jws));
            }

            if (string.IsNullOrEmpty(iss))
            {
                throw new ArgumentNullException(nameof(iss));
            }

            if (auds == null || auds.Length == 0)
            {
                throw new ArgumentNullException(nameof(auds));
            }

            return AccessToken.VerifyResultCore(access_token, jws, iss,
                // aud は、期待する値のいずれかを含む（文字列でも文字列の配列でもなければ断る）
                audToken => CmnJwtToken.ContainsAud(audToken, auds),
                classifyKind, isRevoked, requireAtJwt);
        }

        /// <summary>
        /// アクセス トークンを、信頼する認可サーバの組（iss・jwks_uri・aud・typ）の一覧で確かめ、結果（理由・種類・主体・scope・cnf）を返す（#855）。
        /// 複数の認可サーバが出したトークンを受ける資源サーバ向け。
        /// </summary>
        /// <param name="access_token">アクセス トークン（JWS か、JWS を入れた JWE）</param>
        /// <param name="trustedIssuers">信頼する認可サーバの組の一覧（iss が重なってはいけない）</param>
        /// <param name="classifyKind">トークンの種類を見分ける関数。null なら種類は Unknown</param>
        /// <param name="isRevoked">失効を確かめる関数（null なら確かめない。ほかの確かめがすべて通った後にだけ呼ぶ）</param>
        /// <returns>検証の結果（使ってよいかは IsValid だけで判断する）</returns>
        /// <exception cref="ArgumentNullException">trustedIssuers が null</exception>
        /// <exception cref="ArgumentException">trustedIssuers が空、null の要素がある、iss が重なる</exception>
        /// <remarks>
        /// 自由に利用できる。
        ///
        /// **トークンの iss で組を 1 つ選び、その組の鍵・aud・typ だけで確かめる**（aud は iss の名前空間の中の値なので、
        /// 認可サーバ A のクライアントの値を、認可サーバ B のトークンが名乗っても通さない。RFC 7519 4.1.3）。
        /// | 順 | 確かめること | 落ちたときの Reason |
        /// |---|---|---|
        /// | 0 | 署名を確かめる前の iss が、一覧のいずれかの組の iss と完全に一致する（JWE なら、復号した中の JWS の iss） | InvalidIssuer |
        /// | 1 | 選んだ組が RequireAtJwt なら、typ が at+jwt（JWE なら、署名の後に、中の JWS のヘッダ） | InvalidTyp |
        /// | 2 | 署名。鍵は、選んだ組の jwks_uri から、ヘッダの kid で引く（RemoteJwkSetStore）。RS256・ES256 だけ。RSA は 2048 ビット以上 | InvalidSignature |
        /// | 3〜8 | 7 引数の版と同じ（ペイロード・**署名の後に、もう一度 iss**・exp・nbf・aud（選んだ組の Audiences のいずれかを含む）・失効） | 7 引数の版の remarks |
        ///
        /// **鍵は、選んだ組の jwks_uri からだけ引く**（設定の SpRp_JwkSetUri・JwkSetFilePath・証明書には倒さない）。
        /// ヘッダに kid が無いトークン・https（かループバックの http）でない jwks_uri は、鍵を引けないので InvalidSignature。
        /// キャッシュに鍵が無ければ、その場で取りに行き、取れるまで待つ（同じ URL の取り直しは、RemoteJwkSetStore.MinRefetchInterval に 1 回まで。
        /// kid を偽った要求で、取りに行かせ続けられない）。取りに行く HttpClient は RemoteJwkSetStore の決め方による。
        /// JWE の復号は、ほかの版と同じく、設定の秘密鍵（DecryptionAlg の alg）で行う。
        ///
        /// 引数の数を 4 にしたのは、ほかの版（2・5・7・8・9）と重ねないため（CS0012・CS0121 を避ける。#825・#851）。
        /// </remarks>
        public static AccessTokenVerifyResult Verify(string access_token,
            IEnumerable<TrustedIssuer> trustedIssuers,
            Func<JObject, AccessTokenVerifyResult.Kinds> classifyKind,
            Func<JObject, bool> isRevoked)
        {
            if (trustedIssuers == null)
            {
                throw new ArgumentNullException(nameof(trustedIssuers));
            }

            List<TrustedIssuer> issuers = trustedIssuers.ToList();
            if (issuers.Count == 0)
            {
                throw new ArgumentException("trustedIssuers must not be empty.", nameof(trustedIssuers));
            }

            if (issuers.Any(x => x == null))
            {
                throw new ArgumentException("trustedIssuers must not contain null.", nameof(trustedIssuers));
            }

            if (issuers.Select(x => x.Issuer).Distinct(StringComparer.Ordinal).Count() != issuers.Count)
            {
                throw new ArgumentException("trustedIssuers must not contain the same issuer twice.", nameof(trustedIssuers));
            }

            return AccessToken.VerifyByTrustedIssuersCore(access_token, issuers, classifyKind, isRevoked);
        }

        /// <summary>設定 OAuth2AndOidcTrustedIssuers（信頼する認可サーバの組の一覧）を読む（#855）</summary>
        /// <param name="issuers">組の一覧（設定が無ければ null）</param>
        /// <returns>読めたか（設定が無いときも true。形が誤っていれば false）</returns>
        /// <remarks>
        /// 値は、組（issuer・jwks_uri・audiences・require_at_jwt）の配列。net10.0 は appSettings の下に配列で、net48 は appSettings の値に JSON の文字列で書く。
        /// **形が誤っていれば false**（呼び出し側は断る。確かめない側に倒さない）：配列でない、要素がオブジェクトでない、
        /// issuer・jwks_uri が文字列でない・空、audiences が文字列の空でない配列でない、require_at_jwt が真偽でない、知らない名前がある（綴りの誤りに気付くため）、issuer が重なる。
        /// require_at_jwt が無ければ、設定 OAuth2AndOidcRequireAtJwt の値を使う。
        /// 設定は 1 回の検証で 1 回だけ読む。
        /// </remarks>
        internal static bool TryReadConfiguredTrustedIssuers(out List<TrustedIssuer> issuers)
        {
            issuers = null;
            const string key = "OAuth2AndOidcTrustedIssuers";

#if NETSTD
            JArray array;
            IConfigurationSection section = GetConfigParameter.GetAnyConfigSection("appSettings:" + key);
            List<IConfigurationSection> children = section.GetChildren().ToList();
            if (children.Count == 0)
            {
                if (string.IsNullOrWhiteSpace(section.Value))
                {
                    // 設定が無い
                    return true;
                }

                // 配列でなく 1 つの値
                return false;
            }

            // 構成の値は文字列なので、JSON の形に戻してから、net48 と同じ判定に通す
            // （要素の順は、構成のキー（0・1・…）の数の順。require_at_jwt は文字列の true / false）
            array = new JArray();
            foreach (IConfigurationSection child in children.OrderBy(x => AccessToken.IndexOf(x.Key)))
            {
                if (AccessToken.IndexOf(child.Key) < 0 || !child.GetChildren().Any())
                {
                    return false;
                }

                JObject item = new JObject();
                foreach (IConfigurationSection member in child.GetChildren())
                {
                    if (member.Key == "audiences")
                    {
                        List<IConfigurationSection> auds = member.GetChildren().ToList();
                        if (auds.Count == 0 || auds.Any(x => x.GetChildren().Any() || AccessToken.IndexOf(x.Key) < 0))
                        {
                            return false;
                        }

                        item[member.Key] = new JArray(auds.OrderBy(x => AccessToken.IndexOf(x.Key)).Select(x => x.Value));
                    }
                    else if (member.GetChildren().Any())
                    {
                        // 文字列でない（オブジェクト・配列）
                        return false;
                    }
                    else if (member.Key == "require_at_jwt")
                    {
                        bool require;
                        if (!bool.TryParse(member.Value, out require))
                        {
                            return false;
                        }

                        item[member.Key] = require;
                    }
                    else
                    {
                        item[member.Key] = member.Value;
                    }
                }

                array.Add(item);
            }

            return AccessToken.TryBuildTrustedIssuers(array, out issuers);
#else
            string value = GetConfigParameter.GetConfigValue(key);
            if (string.IsNullOrWhiteSpace(value))
            {
                // 設定が無い
                return true;
            }

            return AccessToken.TryParseTrustedIssuers(value, out issuers);
#endif
        }

        /// <summary>OAuth2AndOidcTrustedIssuers の値（JSON の文字列。net48 の書き方）を読む（#855）</summary>
        /// <param name="json">設定の値（空でない）</param>
        /// <param name="issuers">組の一覧</param>
        /// <returns>読めたか（壊れた JSON・配列でない値・同じ要素の中の名前の重なり・形の誤りは false）</returns>
        /// <remarks>net48 の設定の読み取りが使う。両方の TFM で単体テストから呼ぶため、#if の外に置く。</remarks>
        private static bool TryParseTrustedIssuers(string json, out List<TrustedIssuer> issuers)
        {
            issuers = null;
            JArray array;
            try
            {
                // 同じ要素の中の同じ名前（"issuer" が 2 回など）は、後ろの値で黙って上書きせず、誤りとして断る（綴りの誤りと同じく、書き誤りに気付くため）
                using (JsonTextReader reader = new JsonTextReader(new System.IO.StringReader(json)) { DateParseHandling = DateParseHandling.None })
                {
                    array = JToken.ReadFrom(reader,
                        new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error }) as JArray;
                    if (reader.Read())
                    {
                        // 値の後ろに、まだ JSON が続く
                        return false;
                    }
                }
            }
            catch (JsonException)
            {
                return false;
            }

            if (array == null)
            {
                return false;
            }

            return AccessToken.TryBuildTrustedIssuers(array, out issuers);
        }

        /// <summary>組の配列（JSON の形）から、TrustedIssuer の一覧を作る（net48・net10.0 で共通の判定。#855）</summary>
        /// <param name="array">組の配列</param>
        /// <param name="issuers">組の一覧</param>
        /// <returns>形が正しいか</returns>
        private static bool TryBuildTrustedIssuers(JArray array, out List<TrustedIssuer> issuers)
        {
            issuers = null;
            List<TrustedIssuer> list = new List<TrustedIssuer>();
            foreach (JToken token in array)
            {
                JObject item = token as JObject;
                if (item == null ||
                    item.Properties().Any(x => x.Name != "issuer" && x.Name != "jwks_uri" && x.Name != "audiences" && x.Name != "require_at_jwt"))
                {
                    return false;
                }

                JToken issuer = item["issuer"];
                JToken jwksUri = item["jwks_uri"];
                JArray audiences = item["audiences"] as JArray;
                JToken requireAtJwt = item["require_at_jwt"];

                if (issuer == null || issuer.Type != JTokenType.String || string.IsNullOrEmpty((string)issuer) ||
                    jwksUri == null || jwksUri.Type != JTokenType.String || string.IsNullOrEmpty((string)jwksUri) ||
                    audiences == null || audiences.Count == 0 ||
                    audiences.Any(x => x.Type != JTokenType.String || string.IsNullOrEmpty((string)x)) ||
                    (requireAtJwt != null && requireAtJwt.Type != JTokenType.Boolean))
                {
                    return false;
                }

                list.Add(new TrustedIssuer((string)issuer, (string)jwksUri,
                    audiences.Select(x => (string)x).ToArray(),
                    requireAtJwt == null ? OAuth2AndOIDCParams.RequireAtJwt : (bool)requireAtJwt));
            }

            if (list.Count == 0 || list.Select(x => x.Issuer).Distinct(StringComparer.Ordinal).Count() != list.Count)
            {
                // 空の配列・issuer の重なり
                return false;
            }

            issuers = list;
            return true;
        }

#if NETSTD
        /// <summary>構成の配列の要素のキー（0・1・…）を数にする（数でなければ -1）</summary>
        /// <param name="key">構成のキー</param>
        /// <returns>添字</returns>
        private static int IndexOf(string key)
        {
            int index;
            return int.TryParse(key, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out index) ? index : -1;
        }
#endif

        /// <summary>組の一覧を受ける Verify の本体（#855）</summary>
        /// <param name="access_token">アクセス トークン</param>
        /// <param name="issuers">信頼する認可サーバの組の一覧（確かめ済み）</param>
        /// <param name="classifyKind">種類を見分ける関数（null なら Unknown）</param>
        /// <param name="isRevoked">失効を確かめる関数（null なら確かめない）</param>
        /// <returns>検証の結果</returns>
        internal static AccessTokenVerifyResult VerifyByTrustedIssuersCore(string access_token,
            List<TrustedIssuer> issuers,
            Func<JObject, AccessTokenVerifyResult.Kinds> classifyKind,
            Func<JObject, bool> isRevoked)
        {
            bool isJwe = AccessToken.IsJwe(access_token);
            TrustedIssuer chosen = null;

            if (!isJwe)
            {
                // 0. 署名を確かめる前の iss で組を選ぶ（選ぶためだけに読む。署名の後に、もう一度照合する）
                chosen = AccessToken.FindTrustedIssuer(issuers, access_token);
                if (chosen == null)
                {
                    return AccessToken.Fail(AccessTokenVerifyResult.Reasons.InvalidIssuer);
                }

                // 1. typ（at+jwt）は、素の JWS なら署名の前に確かめる（RFC 9068 4）
                if (chosen.RequireAtJwt && !JWS.HasTyp(access_token, JwtConst.AT_JWT))
                {
                    return AccessToken.Fail(AccessTokenVerifyResult.Reasons.InvalidTyp);
                }
            }

            // 2. 署名（JWE なら復号も）。鍵は、署名を確かめる JWS（JWE なら復号した中の JWS）の iss で選んだ組の jwks_uri から引く
            bool selected = false;
            string jwtPayload;
            string alg;
            string verifiedJws;
            bool verified = CmnJwtToken.Verify(access_token, null, null,
                (jws, jwsAlg) =>
                {
                    selected = true;
                    chosen = AccessToken.FindTrustedIssuer(issuers, jws);
                    return chosen == null ? null : AccessToken.SelectVerificationKeyFromJwkSet(chosen.JwkSetUri, jws, jwsAlg);
                },
                out jwtPayload, out alg, out verifiedJws);

            if (!verified)
            {
                // JWE の中の JWS の iss が、どの組にも無かった（鍵を選べなかった）
                return AccessToken.Fail(selected && chosen == null ?
                    AccessTokenVerifyResult.Reasons.InvalidIssuer : AccessTokenVerifyResult.Reasons.InvalidSignature);
            }

            // 1'. JWE なら、署名を確かめた中の JWS の typ
            if (isJwe && chosen.RequireAtJwt && !JWS.HasTyp(verifiedJws, JwtConst.AT_JWT))
            {
                return AccessToken.Fail(AccessTokenVerifyResult.Reasons.InvalidTyp);
            }

            // 3〜8. iss は、署名を確かめたペイロードで、選んだ組の iss と、もう一度照合する。aud は、選んだ組の値だけで照合する
            TrustedIssuer issuer = chosen;
            return AccessToken.VerifyPayload(jwtPayload, issuer.Issuer,
                aud => CmnJwtToken.ContainsAud(aud, issuer.AudiencesInternal),
                classifyKind, isRevoked);
        }

        /// <summary>署名を確かめる前の JWS の iss で、信頼する組を選ぶ（#855）</summary>
        /// <param name="issuers">信頼する認可サーバの組の一覧</param>
        /// <param name="jws">JWS（署名を確かめる前）</param>
        /// <returns>iss が完全に一致する組（無ければ null）</returns>
        private static TrustedIssuer FindTrustedIssuer(List<TrustedIssuer> issuers, string jws)
        {
            JObject payload = JwtReader.TryReadPayload(jws);
            string iss = payload == null ? null : CmnJwtToken.ReadStringClaim(payload, OAuth2AndOIDCConst.iss);
            if (string.IsNullOrEmpty(iss))
            {
                return null;
            }

            return issuers.FirstOrDefault(x => string.Equals(x.Issuer, iss, StringComparison.Ordinal));
        }

        /// <summary>JWK Set の URL から、ヘッダの kid で検証鍵を引く（#855）</summary>
        /// <param name="jwkSetUrl">JWK Set の URL（jwks_uri）</param>
        /// <param name="jws">JWS（ヘッダの kid を読む）</param>
        /// <param name="alg">ヘッダの alg（RS256 か ES256。CmnJwtToken.Verify が絞ってから呼ぶ）</param>
        /// <returns>検証鍵（引けなければ null）</returns>
        /// <remarks>
        /// 鍵の扱いは、設定から選ぶとき（CmnJwtToken.SelectVerificationKey）と同じ：RSA は 2048 ビット以上（#754）、JWK を alg で使う（kty・crv が合わなければ null）、JWK は kid と alg で選ぶ（2 本以上なら曖昧として引けない。秘密の値を持つ鍵は使わない。#884）。
        /// 違うのは、kid が無いときと、引けなかったときに、証明書へ倒さないこと。
        /// </remarks>
        private static JWS SelectVerificationKeyFromJwkSet(string jwkSetUrl, string jws, string alg)
        {
            string kid = JwtReader.TryReadKid(jws);
            if (string.IsNullOrEmpty(kid) || !RemoteJwkSetStore.IsUsableKeySource(jwkSetUrl))
            {
                return null;
            }

            // 同期の経路なので、取れるまで待つ（要求のスレッドの同期コンテキストで待たないよう、スレッド プールで動かす）
            JObject jwk = Task.Run(() => RemoteJwkSetStore.GetJwkAsync(jwkSetUrl, kid, alg, null)).GetAwaiter().GetResult();
            if (jwk == null || !JwsFactory.HasAcceptableKeyLength(jwk))
            {
                return null;
            }

            return JwsFactory.CreateFromJwk(alg, jwk);
        }

        /// <summary>結果を返す Verify の共通部分（#825・#851）</summary>
        /// <param name="access_token">アクセス トークン</param>
        /// <param name="jws">検証鍵（null なら設定から選ぶ。VerifyByClientSettings だけが null を渡す。【4.0 で外す（#865）】：null の分かれ）</param>
        /// <param name="iss">期待する iss（空なら InvalidIssuer）</param>
        /// <param name="verifyAud">aud の確認</param>
        /// <param name="classifyKind">種類を見分ける関数（null なら Unknown）</param>
        /// <param name="isRevoked">失効を確かめる関数（null なら確かめない）</param>
        /// <param name="requireAtJwt">typ が at+jwt であることを求めるか</param>
        /// <returns>検証の結果</returns>
        private static AccessTokenVerifyResult VerifyResultCore(string access_token,
            JWS jws, string iss, Func<JToken, bool> verifyAud,
            Func<JObject, AccessTokenVerifyResult.Kinds> classifyKind,
            Func<JObject, bool> isRevoked, bool requireAtJwt)
        {
            // 1. typ（at+jwt）は、素の JWS なら署名の前に確かめる（RFC 9068 4。#805 と同じ判定）。
            //    JWE は、外側のヘッダが署名で守られていない（誰でも作れる）ので、復号した中の JWS で、署名の後に確かめる（#825）
            bool isJwe = AccessToken.IsJwe(access_token);
            if (requireAtJwt && !isJwe && !JWS.HasTyp(access_token, JwtConst.AT_JWT))
            {
                return AccessToken.Fail(AccessTokenVerifyResult.Reasons.InvalidTyp);
            }

            // 2. 署名（JWE なら復号も）。署名の検証鍵は渡されたもの（VerifyByClientSettings は null で、設定から選ぶ。【4.0 で外す（#865）】：null の分かれ）
            string jwtPayload;
            string alg;
            string verifiedJws;
            if (!CmnJwtToken.Verify(access_token, jws, null, out jwtPayload, out alg, out verifiedJws))
            {
                return AccessToken.Fail(AccessTokenVerifyResult.Reasons.InvalidSignature);
            }

            // 1'. JWE なら、署名を確かめた中の JWS の typ（#825）
            if (requireAtJwt && isJwe && !JWS.HasTyp(verifiedJws, JwtConst.AT_JWT))
            {
                return AccessToken.Fail(AccessTokenVerifyResult.Reasons.InvalidTyp);
            }

            return AccessToken.VerifyPayload(jwtPayload, iss, verifyAud, classifyKind, isRevoked);
        }

        /// <summary>署名を確かめた後のペイロードを確かめ、結果を作る（結果を返す Verify の共通部分の 3〜8。#855）</summary>
        /// <param name="jwtPayload">署名を確かめたペイロード</param>
        /// <param name="iss">期待する iss（空なら InvalidIssuer）</param>
        /// <param name="verifyAud">aud の確認</param>
        /// <param name="classifyKind">種類を見分ける関数（null なら Unknown）</param>
        /// <param name="isRevoked">失効を確かめる関数（null なら確かめない）</param>
        /// <returns>検証の結果</returns>
        private static AccessTokenVerifyResult VerifyPayload(string jwtPayload,
            string iss, Func<JToken, bool> verifyAud,
            Func<JObject, AccessTokenVerifyResult.Kinds> classifyKind,
            Func<JObject, bool> isRevoked)
        {
            // 3. ペイロードは JSON のオブジェクト（日付の形の文字列を DateTime にしない）
            JObject jobj = AccessToken.ParsePayloadObject(jwtPayload);
            if (jobj == null)
            {
                return AccessToken.Fail(AccessTokenVerifyResult.Reasons.Malformed);
            }

            // 4. iss は、文字列で、期待する値と完全に一致する（大文字・小文字を区別する）
            //    期待する iss が空なら、照合できないので断る（設定を読む版で SpRp_Issuer が無いとき。null どうしを一致させない。#779）
            string tokenIss = CmnJwtToken.ReadStringClaim(jobj, OAuth2AndOIDCConst.iss);
            if (string.IsNullOrEmpty(iss) || !string.Equals(tokenIss, iss, StringComparison.Ordinal))
            {
                return AccessToken.Fail(AccessTokenVerifyResult.Reasons.InvalidIssuer);
            }

            long unixTimeSeconds = DateTimeOffset.Now.ToUnixTimeSeconds();

            // 5. exp（無い・読めない・過ぎたものは断る）
            if (!CmnJwtToken.VerifyExpClaim(jobj[OAuth2AndOIDCConst.exp], unixTimeSeconds))
            {
                return AccessToken.Fail(AccessTokenVerifyResult.Reasons.Expired);
            }

            // 6. nbf（在れば。読めない値は断る）
            if (jobj[OAuth2AndOIDCConst.nbf] != null &&
                !CmnJwtToken.VerifyNbfClaimWithClockSkew(jobj[OAuth2AndOIDCConst.nbf], unixTimeSeconds))
            {
                return AccessToken.Fail(AccessTokenVerifyResult.Reasons.NotYetValid);
            }

            // 7. aud（引数で受ける版は、期待する値のいずれかを含む。設定を読む版は、設定の client_id で。#655）
            JToken aud = jobj[OAuth2AndOIDCConst.aud];
            if (!verifyAud(aud))
            {
                return AccessToken.Fail(AccessTokenVerifyResult.Reasons.InvalidAudience);
            }

            // 8. 失効（ほかがすべて通ったときだけ、呼び出し側に問う）
            if (isRevoked != null && isRevoked(jobj))
            {
                return AccessToken.Fail(AccessTokenVerifyResult.Reasons.Revoked);
            }

            #region 確かめた後の中身

            AccessTokenVerifyResult result = new AccessTokenVerifyResult
            {
                IsValid = true,
                Reason = AccessTokenVerifyResult.Reasons.Valid,
                // 種類は、呼び出し側の約束で見分ける（sub から推測しない。RFC 9700 4.15.1。#825）
                Kind = classifyKind == null ? AccessTokenVerifyResult.Kinds.Unknown : classifyKind(jobj),
                Subject = CmnJwtToken.ReadStringClaim(jobj, OAuth2AndOIDCConst.sub),
                ClientId = CmnJwtToken.ReadStringClaim(jobj, OAuth2AndOIDCConst.client_id),
                Issuer = tokenIss,
                Audiences = AccessToken.ReadStrings(aud),
                Roles = AccessToken.ReadStrings(jobj[OAuth2AndOIDCConst.Scope_Roles] as JArray),
                Jti = CmnJwtToken.ReadStringClaim(jobj, OAuth2AndOIDCConst.jti),
                IssuedAt = AccessToken.ReadNumericDate(jobj[OAuth2AndOIDCConst.iat]),
                ExpiresAt = AccessToken.ReadNumericDate(jobj[OAuth2AndOIDCConst.exp]),
                NotBefore = AccessToken.ReadNumericDate(jobj[OAuth2AndOIDCConst.nbf]),
                Payload = jobj
            };

            // scope（空白区切りの文字列。RFC 9068 2.2.3）と scopes（文字列の配列。汎用認証サイト）の両方を読む
            result.Scopes = AccessToken.ReadScopes(jobj);

            // cnf（送信者の縛り。RFC 8705 3.1 の x5t#S256・RFC 9449 6.1 の jkt）
            JObject cnf = jobj[OAuth2AndOIDCConst.cnf] as JObject;
            if (cnf != null)
            {
                result.CnfX5tS256 = CmnJwtToken.ReadStringClaim(cnf, OAuth2AndOIDCConst.x5t_S256);
                result.CnfJkt = CmnJwtToken.ReadStringClaim(cnf, OAuth2AndOIDCConst.jkt);
            }

            return result;

            #endregion
        }

        /// <summary>トークンの種類を、真偽のクレームで見分ける関数を作る（#825）</summary>
        /// <param name="clientTokenClaimName">
        /// クライアントだけのトークンに、認可サーバが true で書くクレームの名前
        /// （汎用認証サイトは urn:mpas:client_token。MultiPurposeAuthSite#544）
        /// </param>
        /// <returns>
        /// 結果を返す Verify の classifyKind に渡す関数。
        /// クレームが JSON の true なら Client、JSON の false か無ければ User、ほかの型（文字列の "true" など）なら Unknown
        /// </returns>
        /// <remarks>
        /// 自由に利用できる。
        ///
        /// **「無ければ User」は、認可サーバが、クライアントだけのトークンに必ずこのクレームを書くという約束に依る。**
        /// 書かない認可サーバのトークンに使うと、client_credentials のトークンを利用者のトークンとみなす
        /// （RFC 9700 4.15.1 の取り違え）。その認可サーバの約束に合った関数を、呼び出し側で作ること。
        /// </remarks>
        public static Func<JObject, AccessTokenVerifyResult.Kinds> KindByBooleanClaim(string clientTokenClaimName)
        {
            if (string.IsNullOrEmpty(clientTokenClaimName))
            {
                throw new ArgumentNullException(nameof(clientTokenClaimName));
            }

            return jobj =>
            {
                JToken value = jobj == null ? null : jobj[clientTokenClaimName];

                if (value == null)
                {
                    return AccessTokenVerifyResult.Kinds.User;
                }

                if (value.Type != JTokenType.Boolean)
                {
                    return AccessTokenVerifyResult.Kinds.Unknown;
                }

                return (bool)value ? AccessTokenVerifyResult.Kinds.Client : AccessTokenVerifyResult.Kinds.User;
            };
        }

        /// <summary>トークンの種類を、クレームが在るかで見分ける関数を作る（#851）</summary>
        /// <param name="clientTokenClaimName">
        /// クライアントだけのトークンに、認可サーバが書くクレームの名前（Keycloak は client credentials のトークンに client_id を書く）
        /// </param>
        /// <returns>結果を返す Verify の classifyKind に渡す関数。クレームが在れば（値によらず）Client、無ければ User</returns>
        /// <remarks>
        /// 自由に利用できる。
        ///
        /// **「無ければ User」は、認可サーバが、クライアントだけのトークンに必ずこのクレームを書き、利用者のトークンには書かないという約束に依る。**
        /// 利用者のトークンにも書く認可サーバ（client_id を常に書く RFC 9068 2.2 の形など）に使うと、利用者のトークンを Client とみなす。
        /// その認可サーバの約束に合った関数を、呼び出し側で作ること（KindByBooleanClaim の remarks と同じ）。
        /// </remarks>
        public static Func<JObject, AccessTokenVerifyResult.Kinds> KindByPresenceClaim(string clientTokenClaimName)
        {
            if (string.IsNullOrEmpty(clientTokenClaimName))
            {
                throw new ArgumentNullException(nameof(clientTokenClaimName));
            }

            return jobj => jobj != null && jobj[clientTokenClaimName] != null
                ? AccessTokenVerifyResult.Kinds.Client
                : AccessTokenVerifyResult.Kinds.User;
        }

        /// <summary>規則の文字列から、トークンの種類を見分ける関数を作る（#851）</summary>
        /// <param name="rule">
        /// "BooleanClaim:&lt;クレーム&gt;"（KindByBooleanClaim。汎用認証サイトは BooleanClaim:urn:mpas:client_token）か、
        /// "PresenceClaim:&lt;クレーム&gt;"（KindByPresenceClaim。Keycloak は PresenceClaim:client_id）。
        /// クレームの名前は、最初の ':' の後ろ全部（urn: の ':' を含められる）
        /// </param>
        /// <returns>結果を返す Verify の classifyKind に渡す関数。rule が null・空なら null（種類は Unknown）</returns>
        /// <remarks>
        /// 自由に利用できる。**形が違えば ArgumentException**（見分けないまま通すと、設定の誤りに気付けないため）。
        /// 規則の名前は、大文字・小文字を区別する。
        /// </remarks>
        public static Func<JObject, AccessTokenVerifyResult.Kinds> KindByRule(string rule)
        {
            if (string.IsNullOrEmpty(rule))
            {
                return null;
            }

            int i = rule.IndexOf(':');
            string name = i > 0 ? rule.Substring(0, i) : "";
            string claim = i > 0 ? rule.Substring(i + 1) : "";

            if (claim.Length != 0)
            {
                if (name == AccessToken.BooleanClaimRule)
                {
                    return AccessToken.KindByBooleanClaim(claim);
                }

                if (name == AccessToken.PresenceClaimRule)
                {
                    return AccessToken.KindByPresenceClaim(claim);
                }
            }

            throw new ArgumentException(
                "The rule must be \"" + AccessToken.BooleanClaimRule + ":<claim>\" or \"" + AccessToken.PresenceClaimRule + ":<claim>\".",
                nameof(rule));
        }

        /// <summary>設定（OAuth2AndOidcTokenKindRule）の規則から、トークンの種類を見分ける関数を作る（#851）</summary>
        /// <returns>結果を返す Verify の classifyKind に渡す関数。設定が無ければ null（種類は Unknown）</returns>
        /// <remarks>
        /// 自由に利用できる。KindByRule(OAuth2AndOIDCParams.TokenKindRule) と同じ。
        /// **設定の形が違えば FrameworkException**（OAuth2AndOIDCParams.TokenKindRule）。
        /// 基盤の Web API（MyBaseAsyncApiController）が、設定を読む Verify に渡す。
        /// </remarks>
        public static Func<JObject, AccessTokenVerifyResult.Kinds> KindByRule()
        {
            return AccessToken.KindByRule(OAuth2AndOIDCParams.TokenKindRule);
        }

        /// <summary>KindByRule の規則の名前：真偽のクレーム（KindByBooleanClaim）</summary>
        internal const string BooleanClaimRule = "BooleanClaim";

        /// <summary>KindByRule の規則の名前：クレームが在るか（KindByPresenceClaim）</summary>
        internal const string PresenceClaimRule = "PresenceClaim";

        /// <summary>JWE（Compact Serialization の 5 つの区切り）か（#825）</summary>
        /// <param name="access_token">アクセス トークン</param>
        /// <returns>JWE なら true</returns>
        private static bool IsJwe(string access_token)
        {
            return !string.IsNullOrEmpty(access_token) && access_token.Split('.').Length == 5;
        }

        /// <summary>落ちた結果を作る（理由のほかの値は入れない）</summary>
        /// <param name="reason">理由</param>
        /// <returns>結果</returns>
        private static AccessTokenVerifyResult Fail(AccessTokenVerifyResult.Reasons reason)
        {
            return new AccessTokenVerifyResult
            {
                IsValid = false,
                Reason = reason,
                Kind = AccessTokenVerifyResult.Kinds.Unknown
            };
        }

        /// <summary>ペイロードを JSON のオブジェクトとして読む（読めなければ null）</summary>
        /// <param name="jwtPayload">ペイロードの文字列</param>
        /// <returns>JObject</returns>
        private static JObject ParsePayloadObject(string jwtPayload)
        {
            try
            {
                return JsonConvert.DeserializeObject(jwtPayload,
                    new JsonSerializerSettings { DateParseHandling = DateParseHandling.None }) as JObject;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>範囲を読む：scope（空白区切りの文字列。RFC 9068 2.2.3）と scopes（文字列の配列。汎用認証サイト）の和（重なりを除く）</summary>
        /// <param name="jobj">ペイロード</param>
        /// <returns>範囲の一覧（無ければ空）</returns>
        /// <remarks>bool を返す Verify（VerifyCore）と、結果を返す Verify（VerifyResultCore）が使う（#825・#838）。scopes は配列のときだけ読み、文字列でない要素は読まない。</remarks>
        private static List<string> ReadScopes(JObject jobj)
        {
            List<string> scopes = new List<string>();
            string scope = CmnJwtToken.ReadStringClaim(jobj, OAuth2AndOIDCConst.scope);
            if (scope != null)
            {
                scopes.AddRange(scope.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
            }
            scopes.AddRange(AccessToken.ReadStrings(jobj[OAuth2AndOIDCConst.scopes] as JArray));
            return scopes.Distinct(StringComparer.Ordinal).ToList();
        }

        /// <summary>文字列か文字列の配列から、文字列だけを読む（ほかの型は読まない）</summary>
        /// <remarks>aud は文字列 1 つも読む（RFC 7519 4.1.3）。roles・scopes は as JArray で渡し、配列のときだけ読む（#825・#838）。</remarks>
        /// <param name="token">JToken</param>
        /// <returns>文字列の一覧（無ければ空）</returns>
        private static List<string> ReadStrings(JToken token)
        {
            List<string> list = new List<string>();

            if (token == null)
            {
                return list;
            }

            if (token.Type == JTokenType.String)
            {
                list.Add((string)token);
                return list;
            }

            JArray array = token as JArray;
            if (array != null)
            {
                foreach (JToken item in array)
                {
                    if (item.Type == JTokenType.String)
                    {
                        list.Add((string)item);
                    }
                }
            }

            return list;
        }

        /// <summary>NumericDate を UNIX 秒で読む（無い・読めなければ null。小数は切り捨てる）</summary>
        /// <param name="value">JToken</param>
        /// <returns>UNIX 秒</returns>
        private static long? ReadNumericDate(JToken value)
        {
            decimal seconds;
            if (value == null || !CmnJwtToken.TryReadNumericDate(value, true, out seconds))
            {
                return null;
            }

            if (seconds > long.MaxValue || seconds < long.MinValue)
            {
                return null;
            }

            return (long)decimal.Truncate(seconds);
        }

        #endregion
    }
}