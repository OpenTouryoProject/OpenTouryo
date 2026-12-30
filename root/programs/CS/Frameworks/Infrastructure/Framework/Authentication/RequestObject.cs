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
//* クラス名        ：RequestObject
//* クラス日本語名  ：RequestObject
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//* 
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2019/06/19  西野 大介         新規作成
//*  2020/03/03  西野 大介         CIBA対応
//*  2026/11/05  玄人 幸道         Verify・VerifyCiba：必須のクレームが欠けていたら false にし、exp・nbf の値を確かめる（#653）。
//*                                必須の範囲を仕様に合わせた（Verify は state・nonce を外し、VerifyCiba は iat・jti を足して
//*                                client_notification_token・binding_message を外し、ヒントはちょうど 1 つ）
//*  2026/11/05  玄人 幸道         ペイロードを、日付の形の文字列を日付に変えずに読む（DateParseHandling.None）。
//*                                iat の確認を VerifyTimeClaims にまとめた（#653 ph1 のレビューの指摘 1・2）
//*  2026/11/05  玄人 幸道         Verify・VerifyCiba に、期待する aud を受けて照合するオーバーロードを追加（#653 ph2）
//*  2026/11/05  玄人 幸道         aud を受ける版の remarks に、正規化しないことを書いた（#653 ph2 のレビューの指摘 3）
//*  2026/11/05  玄人 幸道         aud を受けない Verify・VerifyCiba を Obsolete（警告）にした（#653）
//*  2026/11/05  玄人 幸道         クレームの読み取りを CmnJwtToken に移した（JwtAssertion と共有する。#654。振る舞いは変えていない）
//*  2026/11/05  玄人 幸道         形の壊れた入力でも、例外にせず false を返す（CmnJwtToken.TryVerifySignature。#654 のレビューの指摘 5）
//*  2026/11/06  玄人 幸道         Create に、有効期間を受けて exp・nbf・iat を入れるオーバーロードを追加（#660）
//*  2026/11/06  玄人 幸道         remarks に、時計のずれの余裕を取らないこと・上限で溢れないことを書いた（#660 のレビューの指摘 2・3）
//*  2026/11/06  玄人 幸道         Verify・VerifyCiba に、検証鍵（JWS）を受けて署名の alg を選べるオーバーロードを追加（#664）
//*  2026/11/06  玄人 幸道         remarks に、登録どおりの鍵の型だけを渡すことを書いた（#664 のレビューの指摘 2）
//*  2026/11/08  玄人 幸道         Create に、code_challenge・code_challenge_method（PKCE）を入れるオーバーロードを追加（#675）
//*  2026/11/08  玄人 幸道         有効期間の検査を CreateCore にまとめた（#675 のレビューの指摘 1。例外の型・引数名・メッセージは変えていない）
//*  2026/11/19  玄人 幸道         Create に、署名の alg（RS* / PS*）を選べるオーバーロードを追加（FAPI の登録は PS256・ES256 に限る。#709）
//*  2026/11/20  玄人 幸道         Verify・VerifyCiba：nbf の時計のずれを許容し（CmnJwtToken.ClockSkewSeconds。既定 10 秒）、未来の iat を断る（#689）
//*  2026/12/07  玄人 幸道         Verify（RSAParameters の新旧。JWK を受ける版も通る）：RSA の鍵が 2048 ビットより短ければ false（RFC 7518 3.3。#754）
//*  2026/12/12  玄人 幸道         Verify・VerifyCiba に、期待する client_id を受ける版を追加（Verify はペイロードの client_id、VerifyCiba は iss と照合する。
//*                                RFC 9101 6.3・CIBA Core 7.1.1）。今の版の remarks に、照合は呼び出し側で行うことを書いた（#780）
//*  2026/12/13  玄人 幸道         jti を、綴りの違う CreateJitClaim ではなく CreateJtiClaim で作るようにした（#786）
//*  2026/12/17  玄人 幸道         CreateCiba が exp・iat・nbf を JSON の数値で入れるようにした（RFC 7519 4.1.4〜4.1.6・CIBA Core 7.1.1。#809）
//*  2026/12/30  玄人 幸道         CreateCore の XML コメントに、足りなかった param を足した（CS1573。#871）
//**********************************************************************************

using System;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using System.Security.Cryptography;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Touryo.Infrastructure.Public.Util;
using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Jwt;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>
    /// OpenID Connect > RequestObject
    /// </summary>
    public class RequestObject
    {
        #region FAPI2 CC

        // OpenID Connect Core 1.0 incorporating errata set 1
        // 6.1.  Passing a Request Object by Value
        // https://openid.net/specs/openid-connect-core-1_0.html#RequestObject
        //  {
        //   "iss": "s6BhdRkqt3",
        //   "aud": "https://server.example.com",
        //   "response_type": "code id_token",
        //   "client_id": "s6BhdRkqt3",
        //   "redirect_uri": "https://client.example.org/cb",
        //   "scope": "openid",
        //   "state": "af0ifjsldkj",
        //   "nonce": "n-0S6_WzA2Mj",
        //   "max_age": 86400,
        //   "claims": ... see : ClaimsInRO.cs
        //  }

        // 以下はI/F上に含めない。
        // - display ... promptの形式
        // - ui_locales ... UICulture的な
        // - id_token_hint ... 以前のid_token（再認証）

        #region Create
        /// <summary>Create</summary>
        /// <param name="iss">string</param>
        /// <param name="aud">string</param>
        /// <param name="response_type">string</param>
        /// <param name="response_mode">string</param>
        /// <param name="redirect_uri">string</param>
        /// <param name="scopes">string</param>
        /// <param name="state">string</param>
        /// <param name="nonce">string</param>
        /// <param name="max_age">string</param>
        /// <param name="prompt">string</param>
        /// <param name="login_hint">string</param>
        /// <param name="claims">ClaimsInRO</param>
        /// <param name="jwkPrivateKey">RS256用のJWK秘密鍵</param>
        /// <returns>RequestObject</returns>
        public static string Create(
            string iss, string aud, string response_type, string response_mode,
            string redirect_uri, string scopes, string state, string nonce,
            string max_age, string prompt, string login_hint, ClaimsInRO claims, string jwkPrivateKey)
        {
            RsaPrivateKeyConverter rpkc = new RsaPrivateKeyConverter();
            return RequestObject.Create(
                iss, aud, response_type, response_mode,
                redirect_uri, scopes, state, nonce,
                max_age, prompt, login_hint, claims,
                rpkc.JwkToParam(jwkPrivateKey));
        }

        /// <summary>Create</summary>
        /// <param name="iss">string</param>
        /// <param name="aud">string</param>
        /// <param name="response_type">string</param>
        /// <param name="response_mode">string</param>
        /// <param name="redirect_uri">string</param>
        /// <param name="scopes">string</param>
        /// <param name="state">string</param>
        /// <param name="nonce">string</param>
        /// <param name="max_age">string</param>
        /// <param name="prompt">string</param>
        /// <param name="login_hint">string</param>
        /// <param name="claims">ClaimsInRO</param>
        /// <param name="rsaPrivateKey">RS256用のRSAParameters秘密鍵</param>
        /// <returns>RequestObject</returns>
        public static string Create(
            string iss, string aud, string response_type, string response_mode,
            string redirect_uri, string scopes, string state, string nonce,
            string max_age, string prompt, string login_hint, ClaimsInRO claims, RSAParameters rsaPrivateKey)
        {
            // exp・nbf・iat は入れない（従来どおり）
            return RequestObject.CreateCore(
                iss, aud, response_type, response_mode,
                redirect_uri, scopes, state, nonce,
                max_age, prompt, login_hint, claims,
                "", "", null, rsaPrivateKey);
        }

        /// <summary>Create（exp・nbf・iat を入れる）</summary>
        /// <param name="iss">string</param>
        /// <param name="aud">string</param>
        /// <param name="response_type">string</param>
        /// <param name="response_mode">string</param>
        /// <param name="redirect_uri">string</param>
        /// <param name="scopes">string</param>
        /// <param name="state">string</param>
        /// <param name="nonce">string</param>
        /// <param name="max_age">string</param>
        /// <param name="prompt">string</param>
        /// <param name="login_hint">string</param>
        /// <param name="claims">ClaimsInRO</param>
        /// <param name="lifetime">有効期間（1 秒以上。exp = nbf + 有効期間）</param>
        /// <param name="jwkPrivateKey">RS256用のJWK秘密鍵</param>
        /// <returns>RequestObject</returns>
        /// <remarks>
        /// 振る舞いは RSAParameters を受ける版（有効期間を受けるもの）の remarks を参照。
        /// </remarks>
        public static string Create(
            string iss, string aud, string response_type, string response_mode,
            string redirect_uri, string scopes, string state, string nonce,
            string max_age, string prompt, string login_hint, ClaimsInRO claims,
            TimeSpan lifetime, string jwkPrivateKey)
        {
            RsaPrivateKeyConverter rpkc = new RsaPrivateKeyConverter();
            return RequestObject.Create(
                iss, aud, response_type, response_mode,
                redirect_uri, scopes, state, nonce,
                max_age, prompt, login_hint, claims,
                lifetime, rpkc.JwkToParam(jwkPrivateKey));
        }

        /// <summary>Create（exp・nbf・iat を入れる）</summary>
        /// <param name="iss">string</param>
        /// <param name="aud">string</param>
        /// <param name="response_type">string</param>
        /// <param name="response_mode">string</param>
        /// <param name="redirect_uri">string</param>
        /// <param name="scopes">string</param>
        /// <param name="state">string</param>
        /// <param name="nonce">string</param>
        /// <param name="max_age">string</param>
        /// <param name="prompt">string</param>
        /// <param name="login_hint">string</param>
        /// <param name="claims">ClaimsInRO</param>
        /// <param name="lifetime">有効期間（1 秒以上。exp = nbf + 有効期間）</param>
        /// <param name="rsaPrivateKey">RS256用のRSAParameters秘密鍵</param>
        /// <returns>RequestObject</returns>
        /// <remarks>
        /// - **nbf・iat に今の時刻（UTC）、exp に nbf + 有効期間を入れる**（#660）。
        ///   FAPI（1.0 Advanced 5.2.3-11・14）は、クライアントに exp・nbf を送ることを求めている。
        ///   有効期間を受けない版は、どれも入れない（従来どおり）
        /// - 値は **JSON の数値**（秒。小数は切り捨て）で入れる（RFC 7519 2 の NumericDate）。
        ///   CmnJwtToken.CreateExpClaim は文字列を返すが、こちらは数値にした（CreateCiba も 2026/12/17 から数値。#809）
        /// - **有効期間の上限は見ない。** FAPI の「60 分以内」はプロファイルの制約なので、呼び出し側が決める。
        ///   TimeSpan.MaxValue（約 9.2 × 10^11 秒）でも long は溢れない
        /// - **nbf は今の時刻ちょうどで、時計のずれの余裕を取らない。** 認可サーバの時計がクライアントより遅れていて、
        ///   nbf を許容幅なしで確かめる相手なら、nbf で断られうる
        ///   （この基盤の Verify・VerifyCiba は、既定で 10 秒先までの nbf を受ける。CmnJwtToken.ClockSkewSeconds。#689）
        /// - 1 秒未満の有効期間は ArgumentOutOfRangeException
        /// </remarks>
        public static string Create(
            string iss, string aud, string response_type, string response_mode,
            string redirect_uri, string scopes, string state, string nonce,
            string max_age, string prompt, string login_hint, ClaimsInRO claims,
            TimeSpan lifetime, RSAParameters rsaPrivateKey)
        {
            // 1 秒未満の有効期間は、CreateCore で断る
            return RequestObject.CreateCore(
                iss, aud, response_type, response_mode,
                redirect_uri, scopes, state, nonce,
                max_age, prompt, login_hint, claims,
                "", "", lifetime, rsaPrivateKey);
        }

        /// <summary>Create（code_challenge・code_challenge_method（PKCE）と、exp・nbf・iat を入れる）</summary>
        /// <param name="iss">string</param>
        /// <param name="aud">string</param>
        /// <param name="response_type">string</param>
        /// <param name="response_mode">string</param>
        /// <param name="redirect_uri">string</param>
        /// <param name="scopes">string</param>
        /// <param name="state">string</param>
        /// <param name="nonce">string</param>
        /// <param name="max_age">string</param>
        /// <param name="prompt">string</param>
        /// <param name="login_hint">string</param>
        /// <param name="claims">ClaimsInRO</param>
        /// <param name="code_challenge">code_challenge（空なら PKCE のクレームを入れない）</param>
        /// <param name="code_challenge_method">code_challenge_method（空なら S256）</param>
        /// <param name="lifetime">有効期間（1 秒以上。exp = nbf + 有効期間）</param>
        /// <param name="jwkPrivateKey">RS256用のJWK秘密鍵</param>
        /// <returns>RequestObject</returns>
        /// <remarks>
        /// 振る舞いは RSAParameters を受ける版（code_challenge を受けるもの）の remarks を参照。
        /// </remarks>
        public static string Create(
            string iss, string aud, string response_type, string response_mode,
            string redirect_uri, string scopes, string state, string nonce,
            string max_age, string prompt, string login_hint, ClaimsInRO claims,
            string code_challenge, string code_challenge_method,
            TimeSpan lifetime, string jwkPrivateKey)
        {
            RsaPrivateKeyConverter rpkc = new RsaPrivateKeyConverter();
            return RequestObject.Create(
                iss, aud, response_type, response_mode,
                redirect_uri, scopes, state, nonce,
                max_age, prompt, login_hint, claims,
                code_challenge, code_challenge_method,
                lifetime, rpkc.JwkToParam(jwkPrivateKey));
        }

        /// <summary>Create（code_challenge・code_challenge_method（PKCE）と、exp・nbf・iat を入れる）</summary>
        /// <param name="iss">string</param>
        /// <param name="aud">string</param>
        /// <param name="response_type">string</param>
        /// <param name="response_mode">string</param>
        /// <param name="redirect_uri">string</param>
        /// <param name="scopes">string</param>
        /// <param name="state">string</param>
        /// <param name="nonce">string</param>
        /// <param name="max_age">string</param>
        /// <param name="prompt">string</param>
        /// <param name="login_hint">string</param>
        /// <param name="claims">ClaimsInRO</param>
        /// <param name="code_challenge">code_challenge（空なら PKCE のクレームを入れない）</param>
        /// <param name="code_challenge_method">code_challenge_method（空なら S256）</param>
        /// <param name="lifetime">有効期間（1 秒以上。exp = nbf + 有効期間）</param>
        /// <param name="rsaPrivateKey">RS256用のRSAParameters秘密鍵</param>
        /// <returns>RequestObject</returns>
        /// <remarks>
        /// - **code_challenge・code_challenge_method を、Request Object のクレームとして入れる**（#675）。
        ///   PAR と Request Object を使うとき、PKCE のパラメタは Request Object の中に入る（RFC 9101 4）。
        ///   FAPI 2.0（Security Profile 5.3.3.2）は、クライアントに PAR と、S256 の PKCE を求めている
        /// - code_challenge は、OAuth2AndOIDCClient.PKCE_S256_CodeChallengeMethod(code_verifier) で作る
        /// - **code_challenge_method が空なら S256 を入れる。** RFC 7636 4.3 では、省くと plain として扱われるので、明示して入れる
        /// - **code_challenge_method は、渡された値をそのまま入れる**（plain も断らない）。
        ///   受けるかは認可サーバが決める。FAPI 2.0・OAuth 2.1 は S256 だけを認める（有効期間の上限と同じく、プロファイルの制約は呼び出し側が決める）
        /// - code_challenge・code_challenge_method が両方空なら、どちらも入れない
        /// - **code_challenge が空で code_challenge_method だけがあれば ArgumentException**（code_challenge の作り忘れ）
        /// - exp・nbf・iat と、1 秒未満の有効期間の扱いは、有効期間を受ける版（code_challenge を受けないもの）と同じ
        /// - **code_challenge と有効期間の両方が誤っていれば、先に code_challenge の ArgumentException を投げる**（有効期間は CreateCore で検査する）
        /// </remarks>
        public static string Create(
            string iss, string aud, string response_type, string response_mode,
            string redirect_uri, string scopes, string state, string nonce,
            string max_age, string prompt, string login_hint, ClaimsInRO claims,
            string code_challenge, string code_challenge_method,
            TimeSpan lifetime, RSAParameters rsaPrivateKey)
        {
            // 1 秒未満の有効期間は、CreateCore で断る
            if (string.IsNullOrEmpty(code_challenge))
            {
                if (!string.IsNullOrEmpty(code_challenge_method))
                {
                    throw new ArgumentException("The code_challenge is required when the code_challenge_method is specified.", "code_challenge");
                }
            }
            else if (string.IsNullOrEmpty(code_challenge_method))
            {
                // 省くと plain として扱われる（RFC 7636 4.3）ので、S256 を明示する
                code_challenge_method = OAuth2AndOIDCConst.PKCE_S256;
            }

            return RequestObject.CreateCore(
                iss, aud, response_type, response_mode,
                redirect_uri, scopes, state, nonce,
                max_age, prompt, login_hint, claims,
                code_challenge, code_challenge_method,
                lifetime, rsaPrivateKey);
        }

        /// <summary>Create（署名の alg を選ぶ。code_challenge（PKCE）と、exp・nbf・iat を入れる）</summary>
        /// <param name="iss">string</param>
        /// <param name="aud">string</param>
        /// <param name="response_type">string</param>
        /// <param name="response_mode">string</param>
        /// <param name="redirect_uri">string</param>
        /// <param name="scopes">string</param>
        /// <param name="state">string</param>
        /// <param name="nonce">string</param>
        /// <param name="max_age">string</param>
        /// <param name="prompt">string</param>
        /// <param name="login_hint">string</param>
        /// <param name="claims">ClaimsInRO</param>
        /// <param name="code_challenge">code_challenge（空なら PKCE のクレームを入れない）</param>
        /// <param name="code_challenge_method">code_challenge_method（空なら S256）</param>
        /// <param name="lifetime">有効期間（1 秒以上。exp = nbf + 有効期間）</param>
        /// <param name="rsaPrivateKey">RSAParameters秘密鍵</param>
        /// <param name="alg">署名の alg（JwtConst の RS256・RS384・RS512・PS256・PS384・PS512）</param>
        /// <returns>RequestObject</returns>
        /// <remarks>
        /// - **署名の alg 以外は、alg を受けない版（RSAParameters を受ける、code_challenge を受けるもの）と同じ**。
        ///   alg に JwtConst.RS256 を渡せば、その版と同じ Request Object ができる（既存の版は変えていない）
        /// - **FAPI は、JWS の署名に PS256 か ES256 を使うとする**（FAPI 1.0 Advanced 8.6、FAPI 2.0 Security Profile 5.4.1）。
        ///   汎用認証サイト（MPAS）は、FAPI の登録の Request Object の署名を、それに限る。
        ///   RSA の鍵なら、JwtConst.PS256（RSASSA-PSS using SHA-256。RFC 7518 3.5）を渡す。同じ RSA の鍵で、RS256 と PS256 を使い分けられる
        /// - **この版は RSA の鍵だけ**（ES256 の口は無い。ES256 が要るなら、別に足す。JwtAssertion には CreateByECDsa がある）
        /// - **alg が RSA の alg（RS* / PS*）でなければ ArgumentException**（null・空・ES256・HS256 など。黙って RS256 にしない）
        /// </remarks>
        public static string Create(
            string iss, string aud, string response_type, string response_mode,
            string redirect_uri, string scopes, string state, string nonce,
            string max_age, string prompt, string login_hint, ClaimsInRO claims,
            string code_challenge, string code_challenge_method,
            TimeSpan lifetime, RSAParameters rsaPrivateKey, string alg)
        {
            // 1 秒未満の有効期間は、CreateCore で断る
            if (string.IsNullOrEmpty(code_challenge))
            {
                if (!string.IsNullOrEmpty(code_challenge_method))
                {
                    throw new ArgumentException("The code_challenge is required when the code_challenge_method is specified.", "code_challenge");
                }
            }
            else if (string.IsNullOrEmpty(code_challenge_method))
            {
                // 省くと plain として扱われる（RFC 7636 4.3）ので、S256 を明示する
                code_challenge_method = OAuth2AndOIDCConst.PKCE_S256;
            }

            return RequestObject.CreateCore(
                iss, aud, response_type, response_mode,
                redirect_uri, scopes, state, nonce,
                max_age, prompt, login_hint, claims,
                code_challenge, code_challenge_method,
                lifetime, rsaPrivateKey, alg);
        }

        /// <summary>Create の本体</summary>
        /// <param name="iss">iss（クライアントの client_id）</param>
        /// <param name="aud">aud（認可サーバの Issuer）</param>
        /// <param name="response_type">response_type</param>
        /// <param name="response_mode">response_mode</param>
        /// <param name="redirect_uri">redirect_uri</param>
        /// <param name="scopes">scope</param>
        /// <param name="state">state</param>
        /// <param name="nonce">nonce</param>
        /// <param name="max_age">max_age</param>
        /// <param name="prompt">prompt</param>
        /// <param name="login_hint">login_hint</param>
        /// <param name="claims">claims（ClaimsInRO）</param>
        /// <param name="code_challenge">空なら code_challenge・code_challenge_method を入れない</param>
        /// <param name="code_challenge_method">code_challenge が空でないときに入れる（呼び出し側で既定を決めておく）</param>
        /// <param name="lifetime">有効期間。null なら exp・nbf・iat を入れない。1 秒未満なら ArgumentOutOfRangeException</param>
        /// <param name="rsaPrivateKey">署名の RSAParameters 秘密鍵</param>
        /// <param name="alg">署名の alg（JwtConst の RS256・RS384・RS512・PS256・PS384・PS512）</param>
        /// <returns>Request Object（JWS）</returns>
        private static string CreateCore(
            string iss, string aud, string response_type, string response_mode,
            string redirect_uri, string scopes, string state, string nonce,
            string max_age, string prompt, string login_hint, ClaimsInRO claims,
            string code_challenge, string code_challenge_method,
            TimeSpan? lifetime, RSAParameters rsaPrivateKey, string alg = JwtConst.RS256)
        {
            // **署名の alg は RSA のものだけ**（黙って RS256 にしない。Create の前に確かめ、不正な alg で署名の鍵を作らない）
            JWS jws = JwsFactory.CreateFromRsaParameters(alg, rsaPrivateKey);
            if (jws == null)
            {
                throw new ArgumentException("The alg must be an RSA alg (RS256, RS384, RS512, PS256, PS384 or PS512).", "alg");
            }

            // **有効期間の検査は、ここ 1 か所で行う**（有効期間を受ける版のすべてが通る。#675 のレビューの指摘 1）
            if (lifetime.HasValue && lifetime.Value < TimeSpan.FromSeconds(1))
            {
                throw new ArgumentOutOfRangeException("lifetime", lifetime.Value, "The lifetime must be at least one second.");
            }

            string json = "";

            #region ClaimSetの生成

            Dictionary<string, object> requestObjectClaimSet = new Dictionary<string, object>();

            requestObjectClaimSet.Add(OAuth2AndOIDCConst.iss, iss); // client_id
            requestObjectClaimSet.Add(OAuth2AndOIDCConst.aud, aud); // ROS EndPointのuri。

            if (lifetime.HasValue)
            {
                // NumericDate（JSON の数値）で入れる
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                requestObjectClaimSet.Add(OAuth2AndOIDCConst.exp, now + (long)lifetime.Value.TotalSeconds);
                requestObjectClaimSet.Add(OAuth2AndOIDCConst.nbf, now);
                requestObjectClaimSet.Add(OAuth2AndOIDCConst.iat, now);
            }

            requestObjectClaimSet.Add(OAuth2AndOIDCConst.response_type, response_type);
            requestObjectClaimSet.Add(OAuth2AndOIDCConst.client_id, iss);

            if (!string.IsNullOrEmpty(response_mode))
                requestObjectClaimSet.Add(OAuth2AndOIDCConst.response_mode, response_mode);
            if (!string.IsNullOrEmpty(redirect_uri))
                requestObjectClaimSet.Add(OAuth2AndOIDCConst.redirect_uri, redirect_uri);

            requestObjectClaimSet.Add(OAuth2AndOIDCConst.scope, scopes);
            requestObjectClaimSet.Add(OAuth2AndOIDCConst.state, state);

            if (!string.IsNullOrEmpty(nonce))
                requestObjectClaimSet.Add(OAuth2AndOIDCConst.nonce, nonce);
            if (!string.IsNullOrEmpty(max_age))
                requestObjectClaimSet.Add(OAuth2AndOIDCConst.max_age, max_age);
            if (!string.IsNullOrEmpty(prompt))
                requestObjectClaimSet.Add(OAuth2AndOIDCConst.prompt, prompt);
            if (!string.IsNullOrEmpty(login_hint))
                requestObjectClaimSet.Add(OAuth2AndOIDCConst.login_hint, login_hint);

            // PKCE（#675）
            if (!string.IsNullOrEmpty(code_challenge))
            {
                requestObjectClaimSet.Add(OAuth2AndOIDCConst.code_challenge, code_challenge);
                requestObjectClaimSet.Add(OAuth2AndOIDCConst.code_challenge_method, code_challenge_method);
            }

            requestObjectClaimSet.Add(OAuth2AndOIDCConst.claims, claims.Claims);

            json = JsonConvert.SerializeObject(requestObjectClaimSet);

            #endregion

            #region JWT化

            return jws.Create(json);

            #endregion
        }
        #endregion

        #region Verify
        /// <summary>Verify</summary>
        /// <param name="ro">string</param>
        /// <param name="iss">string</param>
        /// <param name="jwkPublicKey">RS256用のJWK公開鍵</param>
        /// <returns>検証結果</returns>
        /// <remarks>**RSA の鍵が 2048 ビットより短ければ false**（RFC 7518 3.3。#754。RSAParameters の版を通る）。</remarks>
        [Obsolete("This overload does not verify the aud claim, please use the overload that takes the expected aud instead.")]
        public static bool Verify(string ro, out string iss, string jwkPublicKey)
        {
            RsaPublicKeyConverter rpkc = new RsaPublicKeyConverter();
            return RequestObject.Verify(ro, out iss,
                rpkc.JwkToParam(jwkPublicKey));
        }

        /// <summary>Verify</summary>
        /// <param name="ro">string</param>
        /// <param name="iss">string</param>
        /// <param name="rsaPublicKey">RS256用のRSAParameters公開鍵</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// **署名に加えて、必須のクレームと、時刻のクレームを確かめる**（#653）。
        /// 2026/11/05 までは、署名が正しければクレームによらず true を返していた。
        /// - 必須：iss・aud（RFC 9101 4 : 署名した Request Object は iss・aud を含める）、
        ///   response_type・client_id（RFC 6749 4.1.1。RFC 9101 6.3 : AS は Request Object の中のパラメタだけを使う）、
        ///   scope（OIDC Core 3.1.2.1）。**空の文字列は無いのと同じ**に扱う
        /// - **state・nonce は必須にしない**（どちらも RFC 6749・OIDC Core の認可コード フローでは任意。Create も空なら入れない）
        /// - exp・nbf は、**在れば**値を確かめる（RFC 7519 4.1.4・4.1.5。読み方は CmnJwtToken.TryReadNumericDate。#647）。
        ///   **nbf は、時計のずれの許容幅（CmnJwtToken.ClockSkewSeconds。既定 10 秒）までは、未来でも受ける**。
        ///   iat も、**在れば**、読めて「いま＋許容幅」以前であること（どれだけ古いかは見ない）（#689）
        ///   有効期間を受けない Create は exp を入れないので、無くてもよい（受ける版は入れる。#660）
        /// - **aud の値は照合しない**（期待する値を受けない版のため）。**照合するなら aud を受ける版を使う**（#653 ph2）
        /// 欠けている・読めない・期限の過ぎたものは false（例外にしない）。iss は、署名が正しければ読めた値を返す。
        /// **RSA の鍵が 2048 ビットより短ければ false**（署名を見る前に断る。RFC 7518 3.3。#754）。JWK を受ける版も、ここを通る。
        /// **認可要求のパラメタの client_id との照合（RFC 9101 6.3 : MUST）はしない**（client_id は在ることだけを見る）。
        /// 呼び出し側（認可サーバ）が照合するか、clientId を受ける版を使う（#780）。
        /// clientId を受ける版は検証鍵（JWS）を受けるので、RSAParameters なら new JWS_RS256_Param(rsaPublicKey) を渡す
        /// （その版は鍵の長さを見ないので、JwsFactory.HasAcceptableKeyLength で確かめてから渡す。#754）。
        /// </remarks>
        [Obsolete("This overload does not verify the aud claim, please use the overload that takes the expected aud instead.")]
        public static bool Verify(string ro, out string iss, RSAParameters rsaPublicKey)
        {
            // RSA の鍵は 2048 ビット以上（RFC 7518 3.3・3.5。#754）
            if (!JwsFactory.HasAcceptableKeyLength(rsaPublicKey))
            {
                iss = "";
                return false;
            }

            return RequestObject.VerifyCore(ro, null, null, out iss, new JWS_RS256_Param(rsaPublicKey));
        }

        /// <summary>Verify（期待する aud と照合する）</summary>
        /// <param name="ro">string</param>
        /// <param name="aud">期待する aud（認可サーバの issuer。RFC 9101 4）</param>
        /// <param name="iss">string</param>
        /// <param name="jwkPublicKey">RS256用のJWK公開鍵</param>
        /// <returns>検証結果</returns>
        /// <remarks>aud を受けない版と同じ確認に加えて、aud を照合する（RSAParameters の版を参照。**RSA の鍵が 2048 ビットより短ければ false**。#754）。</remarks>
        public static bool Verify(string ro, string aud, out string iss, string jwkPublicKey)
        {
            RsaPublicKeyConverter rpkc = new RsaPublicKeyConverter();
            return RequestObject.Verify(ro, aud, out iss,
                rpkc.JwkToParam(jwkPublicKey));
        }

        /// <summary>Verify（期待する aud と照合する）</summary>
        /// <param name="ro">string</param>
        /// <param name="aud">期待する aud（認可サーバの issuer。RFC 9101 4）</param>
        /// <param name="iss">string</param>
        /// <param name="rsaPublicKey">RS256用のRSAParameters公開鍵</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// aud を受けない版と同じ確認に加えて、**aud が期待する値と一致する**（配列なら、それを含む）ことを確かめる（#653 ph2）。
        /// 比較は大文字・小文字を区別する完全一致（RFC 7519 4.1.3 : StringOrURI の比較）。
        /// **正規化はしない**（末尾のスラッシュの有無も別物）ので、メタデータの issuer の文字列をそのまま渡す。
        /// RFC 9101 4 は、aud を認可サーバの issuer（RFC 8414）にすると書く。何を期待するかは呼び出し側が決める。
        /// **RSA の鍵が 2048 ビットより短ければ false**（署名を見る前に断る。RFC 7518 3.3。#754）。JWK を受ける版も、ここを通る。
        /// **認可要求のパラメタの client_id との照合（RFC 9101 6.3 : MUST）はしない**（client_id は在ることだけを見る）。
        /// 呼び出し側（認可サーバ）が照合するか、clientId を受ける版を使う（#780）。
        /// clientId を受ける版は検証鍵（JWS）を受けるので、RSAParameters なら new JWS_RS256_Param(rsaPublicKey) を渡す
        /// （その版は鍵の長さを見ないので、JwsFactory.HasAcceptableKeyLength で確かめてから渡す。#754）。
        /// </remarks>
        /// <exception cref="ArgumentNullException">aud が null か空</exception>
        public static bool Verify(string ro, string aud, out string iss, RSAParameters rsaPublicKey)
        {
            if (string.IsNullOrEmpty(aud))
            {
                throw new ArgumentNullException(nameof(aud));
            }

            // RSA の鍵は 2048 ビット以上（RFC 7518 3.3・3.5。#754）
            if (!JwsFactory.HasAcceptableKeyLength(rsaPublicKey))
            {
                iss = "";
                return false;
            }

            return RequestObject.VerifyCore(ro, aud, null, out iss, new JWS_RS256_Param(rsaPublicKey));
        }

        /// <summary>Verify（期待する aud と照合する。署名の alg は、渡した検証鍵で選ぶ）</summary>
        /// <param name="ro">string</param>
        /// <param name="aud">期待する aud（認可サーバの issuer。RFC 9101 4）</param>
        /// <param name="iss">string</param>
        /// <param name="jws">
        /// 署名の検証に使う、クライアントの鍵（JWS_PS256_Param など）。
        /// JWK からなら JwsFactory.CreateFromJwk(alg, jwk) で作る
        /// </param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// RSAParameters の版と同じ確認をする。違いは、**署名の alg を呼び出し側が選べる**ことだけである（#664）。
        /// FAPI 1.0 Advanced 8.6 は、PS256 か ES256 を使うとする（RS256 は使わないほうがよい）。
        /// 認可要求の client_id との照合（RFC 9101 6.3）はしない。照合するなら clientId を受ける版を使う（#780）。
        /// - **ヘッダの alg が、渡した鍵の alg と違えば false**（大文字・小文字を区別する。RFC 8725 3.1）
        /// - **受ける alg は、呼び出し側が決める**（クライアントの登録など）。ヘッダの alg を読んで鍵を作ると、照合の意味が無くなる
        /// - 渡せる鍵の型は制限しない
        /// - **鍵の型は、クライアントの登録どおりのものだけを渡す。** 公開鍵の値を HS* の鍵に使うと、alg の取り違えになる（RFC 8725 3.1 : 鍵は 1 つの alg だけで使う）
        /// </remarks>
        /// <exception cref="ArgumentNullException">aud が null か空、jws が null</exception>
        public static bool Verify(string ro, string aud, out string iss, JWS jws)
        {
            if (string.IsNullOrEmpty(aud))
            {
                throw new ArgumentNullException(nameof(aud));
            }

            if (jws == null)
            {
                throw new ArgumentNullException(nameof(jws));
            }

            return RequestObject.VerifyCore(ro, aud, null, out iss, jws);
        }

        /// <summary>Verify（期待する aud・client_id と照合する。署名の alg は、渡した検証鍵で選ぶ）</summary>
        /// <param name="ro">string</param>
        /// <param name="aud">期待する aud（認可サーバの issuer。RFC 9101 4）</param>
        /// <param name="clientId">期待する client_id（認可要求のパラメタの client_id。RFC 9101 6.3）</param>
        /// <param name="iss">string</param>
        /// <param name="jws">
        /// 署名の検証に使う、クライアントの鍵（JWS_PS256_Param など）。
        /// JWK からなら JwsFactory.CreateFromJwk(alg, jwk) で作る
        /// </param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 自由に利用できる。jws を受ける版と同じ確認に加えて、
        /// **ペイロードの client_id が、clientId と同じ**（大文字・小文字を区別する完全一致）ことを確かめる（#780）。
        /// RFC 9101 6.3 は、認可要求のパラメタの client_id と、Request Object の client_id が同じでなければならない（MUST）とし、
        /// 認可サーバがそれを確かめるとする。clientId には、認可要求のパラメタの client_id を渡す。
        /// **iss は照合しない**（RFC 9101 4 で iss は SHOULD。OpenID Connect Core 1.0 6.1 は、RP 以外が署名したなら
        /// iss が client_id と違ってよいとする）。読めた値を iss で返すので、照合するなら呼び出し側で行う。
        /// </remarks>
        /// <exception cref="ArgumentNullException">aud・clientId が null か空、jws が null</exception>
        public static bool Verify(string ro, string aud, string clientId, out string iss, JWS jws)
        {
            if (string.IsNullOrEmpty(aud))
            {
                throw new ArgumentNullException(nameof(aud));
            }

            if (string.IsNullOrEmpty(clientId))
            {
                throw new ArgumentNullException(nameof(clientId));
            }

            if (jws == null)
            {
                throw new ArgumentNullException(nameof(jws));
            }

            return RequestObject.VerifyCore(ro, aud, clientId, out iss, jws);
        }

        /// <summary>Verify の本体</summary>
        /// <param name="ro">string</param>
        /// <param name="expectedAud">期待する aud。null なら照合しない</param>
        /// <param name="expectedClientId">期待する client_id。null なら照合しない（#780）</param>
        /// <param name="iss">string</param>
        /// <param name="jws">検証鍵（ヘッダの alg と、この鍵の alg が一致すること。#664）</param>
        /// <returns>検証結果</returns>
        private static bool VerifyCore(string ro, string expectedAud, string expectedClientId, out string iss, JWS jws)
        {
            iss = "";

            if (!CmnJwtToken.TryVerifySignature(jws, ro))
            {
                // JWTの署名検証に失敗
                return false;
            }

            JObject jobj = RequestObject.ReadPayload(ro);

            if (jobj == null)
            {
                // ペイロードが JSON のオブジェクトでない
                return false;
            }

            iss = RequestObject.ReadString(jobj, OAuth2AndOIDCConst.iss) ?? "";

            if (string.IsNullOrEmpty(iss) ||
                !RequestObject.HasAud(jobj[OAuth2AndOIDCConst.aud], expectedAud) ||
                RequestObject.ReadString(jobj, OAuth2AndOIDCConst.response_type) == null ||
                RequestObject.ReadString(jobj, OAuth2AndOIDCConst.client_id) == null ||
                RequestObject.ReadString(jobj, OAuth2AndOIDCConst.scope) == null)
            {
                // 必須項目の不足
                return false;
            }

            // 認可要求の client_id と同じか（RFC 9101 6.3。期待する値を受けた版だけ。#780）
            if (expectedClientId != null &&
                !string.Equals(RequestObject.ReadString(jobj, OAuth2AndOIDCConst.client_id), expectedClientId, StringComparison.Ordinal))
            {
                return false;
            }

            // 時刻のクレーム（在れば確かめる）
            return RequestObject.VerifyTimeClaims(jobj, false);
        }
        #endregion

        #endregion

        #region FAPI CIBA

        // - OpenID Connect Client Initiated Backchannel Authentication Flow - Core 1.0 draft-01
        //   https://openid.net/specs/openid-client-initiated-backchannel-authentication-core-1_0.html
        // - Financial-grade API: Client Initiated Backchannel Authentication Profile
        //   https://openid.net/specs/openid-financial-api-ciba-ID1.html

        #region Create
        ///// <summary>CreateCiba</summary>
        ///// <param name="iss">string</param>
        ///// <param name="aud">string</param>
        ///// <param name="exp">string</param>
        ///// <param name="nbf">string</param>
        ///// <param name="scopes">string</param>
        ///// <param name="client_notification_token">string</param>
        ///// <param name="binding_message">string</param>
        ///// <param name="user_code">string</param>
        ///// <param name="requested_expiry">string</param>
        ///// <param name="login_hint">string</param>
        ///// <param name="requestContextAndIntent">Dictionary(string, object)</param>
        ///// <param name="jwkPrivateKey">ES256用のJWK秘密鍵</param>
        ///// <returns>RequestObject</returns>
        //public static string CreateCiba(
        //    string iss, string aud, string exp, string nbf, string scopes,
        //    string client_notification_token, string binding_message,
        //    string user_code, string requested_expiry, string login_hint,
        //    Dictionary<string, object> requestContextAndIntent, string jwkPrivateKey)
        //{   
        //    EccPrivateKeyConverter epkc = new EccPrivateKeyConverter();
        //    return RequestObject.CreateCiba(
        //        iss, aud, exp, nbf, scopes, 
        //        client_notification_token, binding_message,
        //        user_code, requested_expiry, login_hint,
        //        requestContextAndIntent, epkc.JwkToParam(jwkPrivateKey));
        //}

        /// <summary>CreateCiba</summary>
        /// <param name="iss">string</param>
        /// <param name="aud">string</param>
        /// <param name="exp">exp（UNIX 時刻の秒。0 以上の整数の文字列。CmnJwtToken.CreateExpClaim で作れる）</param>
        /// <param name="nbf">nbf（UNIX 時刻の秒。0 以上の整数の文字列。CmnJwtToken.CreateIatClaim で作れる）</param>
        /// <param name="scopes">string</param>
        /// <param name="client_notification_token">string</param>
        /// <param name="binding_message">string</param>
        /// <param name="user_code">string</param>
        /// <param name="requested_expiry">string</param>
        /// <param name="login_hint">string</param>
        /// <param name="requestContextAndIntent">Dictionary(string, object)</param>
        /// <param name="ecdsaX509FilePath">ES256用の X.509秘密鍵 の File Path</param>
        /// <param name="ecdsaX509Password">ES256用の X.509秘密鍵 の Password</param>
        /// <returns>RequestObject</returns>
        /// <remarks>
        /// - **exp・iat・nbf を JSON の数値（NumericDate）で入れる**（RFC 7519 4.1.4〜4.1.6・CIBA Core 7.1.1）。
        ///   2026/12/17 より前は、JSON の文字列（"exp":"1797223605"）で入れていた（#809）。
        ///   受ける側が (string) で読めば、以前と同じ値になる
        /// - **exp・nbf は、0 以上の整数の文字列**（符号・空白・小数点・全角の数字を含まない。先頭の 0 は受ける）。
        ///   そうでなければ ArgumentException。以前は、どんな文字列もそのまま入れていた（数値として読めない値なら、VerifyCiba が断る JWT になった）。
        ///   RFC 7519 2 の NumericDate は小数の秒も許すが、この版は整数の秒だけを受ける（小数の文字列も ArgumentException）
        /// - iat は、今の時刻（CmnJwtToken.CreateIatClaim）を数値で入れる
        /// - **requested_expiry は、渡された文字列のまま入れる**（CIBA Core 7.1.1 は、文字列でも数値でもよいとする）
        /// - client_notification_token・binding_message・login_hint は、従来どおり渡された値のまま入れる（空の文字列は空の文字列、null は JSON の null）
        /// - exp・nbf と、requestContextAndIntent の値とを、合わせて見ることはしない
        ///   （requestContextAndIntent に同じ名前のキーがあれば、従来どおり ArgumentException（Dictionary.Add の重複））
        /// </remarks>
        public static string CreateCiba(
            string iss, string aud, string exp, string nbf, string scopes,
            string client_notification_token, string binding_message,
            string user_code, string requested_expiry, string login_hint,
            Dictionary<string, object> requestContextAndIntent,
            string ecdsaX509FilePath, string ecdsaX509Password)
        ///// <param name="ecPrivateKey">ES256用のECParameters秘密鍵</param>
        //ECParameters ecPrivateKey) // ECDsa.ExportParameters(true)が動かねぇ。
        {
            string json = "";

            // exp・nbf は JSON の数値で入れる（RFC 7519 4.1.4・4.1.5。#809）。読めなければ、作る前に断る
            long expValue = RequestObject.ToNumericDate(exp, nameof(exp));
            long nbfValue = RequestObject.ToNumericDate(nbf, nameof(nbf));

            #region ClaimSetの生成

            Dictionary<string, object> requestObjectClaimSet = new Dictionary<string, object>();

            requestObjectClaimSet.Add(OAuth2AndOIDCConst.iss, iss); // client_id
            requestObjectClaimSet.Add(OAuth2AndOIDCConst.aud, aud); // ROS EndPointのuri。
            requestObjectClaimSet.Add(OAuth2AndOIDCConst.exp, expValue);
            requestObjectClaimSet.Add(OAuth2AndOIDCConst.iat, DateTimeOffset.UtcNow.ToUnixTimeSeconds()); // RFC 7519 4.1.6
            requestObjectClaimSet.Add(OAuth2AndOIDCConst.nbf, nbfValue);
            requestObjectClaimSet.Add(OAuth2AndOIDCConst.jti, CmnJwtToken.CreateJtiClaim());
            
            requestObjectClaimSet.Add(OAuth2AndOIDCConst.scope, scopes);
            requestObjectClaimSet.Add(OAuth2AndOIDCConst.client_notification_token, client_notification_token);
            requestObjectClaimSet.Add(OAuth2AndOIDCConst.binding_message, binding_message);
            
            if (!string.IsNullOrEmpty(user_code))
                requestObjectClaimSet.Add(OAuth2AndOIDCConst.user_code, user_code);
            if (!string.IsNullOrEmpty(requested_expiry))
                requestObjectClaimSet.Add(OAuth2AndOIDCConst.requested_expiry, requested_expiry);

            requestObjectClaimSet.Add(OAuth2AndOIDCConst.login_hint, login_hint);

            if (requestContextAndIntent != null)
            {
                foreach (string key in requestContextAndIntent.Keys)
                {
                    requestObjectClaimSet.Add(key, requestContextAndIntent[key]);
                }   
            }   

            json = JsonConvert.SerializeObject(requestObjectClaimSet);

            #endregion

            #region JWT化

            JWS_ES256_X509 jwtES256 = new JWS_ES256_X509(ecdsaX509FilePath, ecdsaX509Password);
            return jwtES256.Create(json);

            #endregion
        }

        /// <summary>CreateCiba の exp・nbf（文字列）を、NumericDate（0 以上の整数の秒）に読む</summary>
        /// <param name="value">0 以上の整数の文字列</param>
        /// <param name="paramName">引数の名前</param>
        /// <returns>秒</returns>
        /// <remarks>
        /// 符号・空白・小数点・桁区切り・全角の数字は受けない（NumberStyles.None）。long に収まらなければ断る（#809）
        /// </remarks>
        private static long ToNumericDate(string value, string paramName)
        {
            long seconds;
            if (string.IsNullOrEmpty(value)
                || !long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out seconds))
            {
                throw new ArgumentException(
                    "The value of '" + paramName + "' must be a non-negative integer of seconds (RFC 7519 2 NumericDate).", paramName);
            }
            return seconds;
        }
        #endregion

        #region Verify
        /// <summary>VerifyCiba</summary>
        /// <param name="ro">string</param>
        /// <param name="iss">string</param>
        /// <param name="jwkPublicKey">ES256用のJWK公開鍵</param>
        /// <returns>検証結果</returns>
        [Obsolete("This overload does not verify the aud claim, please use the overload that takes the expected aud instead.")]
        public static bool VerifyCiba(string ro, out string iss, string jwkPublicKey)
        {
            EccPublicKeyConverter epkc = new EccPublicKeyConverter();
            return RequestObject.VerifyCiba(ro, out iss,
                epkc.JwkToParam(jwkPublicKey));
        }

        /// <summary>VerifyCiba</summary>
        /// <param name="ro">string</param>
        /// <param name="iss">string</param>
        /// <param name="ecPublicKey">ES256用のECParameters公開鍵</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// **署名に加えて、必須のクレームと、時刻のクレームを確かめる**（#653）。
        /// 2026/11/05 までは、署名が正しければクレームによらず true を返していた。
        /// - 必須：aud・iss・exp・iat・nbf・jti（CIBA Core 7.1.1 : 署名した認証要求の JWT のクレーム）、
        ///   scope（CIBA Core 7.1）。**空の文字列は無いのと同じ**に扱う
        /// - **ヒントは、login_hint_token・id_token_hint・login_hint のうち、ちょうど 1 つ**（CIBA Core 7.1 : one (and only one)）
        /// - exp・nbf は値を確かめる（RFC 7519 4.1.4・4.1.5。読み方は CmnJwtToken.TryReadNumericDate。#647）。
        ///   **nbf は、時計のずれの許容幅（CmnJwtToken.ClockSkewSeconds。既定 10 秒）までは、未来でも受ける**（#689）。
        ///   iat は NumericDate として読めて、「いま＋許容幅」以前であることを見る（どれだけ古いかは見ない）
        /// - **client_notification_token・binding_message は必須にしない**（CIBA Core 7.1 : 前者は Ping・Push のときだけ必須、後者は任意。
        ///   どの方式で登録されたクライアントかは、この関数には分からない）
        /// - **aud の値は照合しない**（期待する値を受けない版のため）。**照合するなら aud を受ける版を使う**（#653 ph2）
        /// 欠けている・読めない・期限の過ぎたものは false（例外にしない）。iss は、署名が正しければ読めた値を返す。
        /// **iss が、認証したクライアントの client_id かは照合しない**（CIBA Core 7.1.1 : MUST。iss は在ることだけを見る）。
        /// 呼び出し側（OP）が照合するか、clientId を受ける版を使う（#780）。
        /// clientId を受ける版は検証鍵（JWS）を受けるので、ECParameters なら new JWS_ES256_Param(ecPublicKey, false) を渡す。
        /// </remarks>
        [Obsolete("This overload does not verify the aud claim, please use the overload that takes the expected aud instead.")]
        public static bool VerifyCiba(string ro, out string iss, ECParameters ecPublicKey)
        {
            return RequestObject.VerifyCibaCore(ro, null, null, out iss, new JWS_ES256_Param(ecPublicKey, false));
        }

        /// <summary>VerifyCiba（期待する aud と照合する）</summary>
        /// <param name="ro">string</param>
        /// <param name="aud">期待する aud（OP の Issuer Identifier。CIBA Core 7.1.1）</param>
        /// <param name="iss">string</param>
        /// <param name="jwkPublicKey">ES256用のJWK公開鍵</param>
        /// <returns>検証結果</returns>
        /// <remarks>aud を受けない版と同じ確認に加えて、aud を照合する（ECParameters の版を参照）。</remarks>
        public static bool VerifyCiba(string ro, string aud, out string iss, string jwkPublicKey)
        {
            EccPublicKeyConverter epkc = new EccPublicKeyConverter();
            return RequestObject.VerifyCiba(ro, aud, out iss,
                epkc.JwkToParam(jwkPublicKey));
        }

        /// <summary>VerifyCiba（期待する aud と照合する）</summary>
        /// <param name="ro">string</param>
        /// <param name="aud">期待する aud（OP の Issuer Identifier。CIBA Core 7.1.1）</param>
        /// <param name="iss">string</param>
        /// <param name="ecPublicKey">ES256用のECParameters公開鍵</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// aud を受けない版と同じ確認に加えて、**aud が期待する値と一致する**（配列なら、それを含む）ことを確かめる（#653 ph2）。
        /// 比較は大文字・小文字を区別する完全一致（RFC 7519 4.1.3 : StringOrURI の比較）。
        /// **正規化はしない**（末尾のスラッシュの有無も別物）ので、メタデータの issuer の文字列をそのまま渡す。
        /// CIBA Core 7.1.1 は、aud に OP の Issuer Identifier を入れるとする。
        /// **iss が、認証したクライアントの client_id かは照合しない**（CIBA Core 7.1.1 : MUST。iss は在ることだけを見る）。
        /// 呼び出し側（OP）が照合するか、clientId を受ける版を使う（#780）。
        /// clientId を受ける版は検証鍵（JWS）を受けるので、ECParameters なら new JWS_ES256_Param(ecPublicKey, false) を渡す。
        /// </remarks>
        /// <exception cref="ArgumentNullException">aud が null か空</exception>
        public static bool VerifyCiba(string ro, string aud, out string iss, ECParameters ecPublicKey)
        {
            if (string.IsNullOrEmpty(aud))
            {
                throw new ArgumentNullException(nameof(aud));
            }

            return RequestObject.VerifyCibaCore(ro, aud, null, out iss, new JWS_ES256_Param(ecPublicKey, false));
        }

        /// <summary>VerifyCiba（期待する aud と照合する。署名の alg は、渡した検証鍵で選ぶ）</summary>
        /// <param name="ro">string</param>
        /// <param name="aud">期待する aud（OP の Issuer Identifier。CIBA Core 7.1.1）</param>
        /// <param name="iss">string</param>
        /// <param name="jws">
        /// 署名の検証に使う、クライアントの鍵（JWS_PS256_Param・JWS_ES256_Param など）。
        /// JWK からなら JwsFactory.CreateFromJwk(alg, jwk) で作る
        /// </param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// ECParameters の版と同じ確認をする。違いは、**署名の alg を呼び出し側が選べる**ことだけである（#664）。
        /// iss が、認証したクライアントの client_id かは照合しない（CIBA Core 7.1.1）。照合するなら clientId を受ける版を使う（#780）。
        /// FAPI CIBA 7.6 は、FAPI 1.0 Advanced 8.6 に従うとする（PS256 か ES256。RS256 は使わないほうがよい）。
        /// - **ヘッダの alg が、渡した鍵の alg と違えば false**（大文字・小文字を区別する。RFC 8725 3.1）
        /// - **受ける alg は、呼び出し側が決める**（クライアントの登録など）。ヘッダの alg を読んで鍵を作ると、照合の意味が無くなる
        /// - 渡せる鍵の型は制限しない
        /// - **鍵の型は、クライアントの登録どおりのものだけを渡す。** 公開鍵の値を HS* の鍵に使うと、alg の取り違えになる（RFC 8725 3.1 : 鍵は 1 つの alg だけで使う）
        /// </remarks>
        /// <exception cref="ArgumentNullException">aud が null か空、jws が null</exception>
        public static bool VerifyCiba(string ro, string aud, out string iss, JWS jws)
        {
            if (string.IsNullOrEmpty(aud))
            {
                throw new ArgumentNullException(nameof(aud));
            }

            if (jws == null)
            {
                throw new ArgumentNullException(nameof(jws));
            }

            return RequestObject.VerifyCibaCore(ro, aud, null, out iss, jws);
        }

        /// <summary>VerifyCiba（期待する aud・client_id と照合する。署名の alg は、渡した検証鍵で選ぶ）</summary>
        /// <param name="ro">string</param>
        /// <param name="aud">期待する aud（OP の Issuer Identifier。CIBA Core 7.1.1）</param>
        /// <param name="clientId">期待する client_id（Backchannel Authentication Endpoint で認証したクライアントの client_id。CIBA Core 7.1・7.2）</param>
        /// <param name="iss">string</param>
        /// <param name="jws">
        /// 署名の検証に使う、クライアントの鍵（JWS_PS256_Param・JWS_ES256_Param など）。
        /// JWK からなら JwsFactory.CreateFromJwk(alg, jwk) で作る
        /// </param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 自由に利用できる。jws を受ける版と同じ確認に加えて、
        /// **iss が、clientId と同じ**（大文字・小文字を区別する完全一致）ことを確かめる（#780）。
        /// CIBA Core 7.1.1 は、署名した認証要求の iss を、クライアントの client_id でなければならない（MUST）とする。
        /// ペイロードに client_id のクレームは無い（CIBA Core 7.1.1 のクレームの一覧に無い）ので、iss で照合する。
        /// </remarks>
        /// <exception cref="ArgumentNullException">aud・clientId が null か空、jws が null</exception>
        public static bool VerifyCiba(string ro, string aud, string clientId, out string iss, JWS jws)
        {
            if (string.IsNullOrEmpty(aud))
            {
                throw new ArgumentNullException(nameof(aud));
            }

            if (string.IsNullOrEmpty(clientId))
            {
                throw new ArgumentNullException(nameof(clientId));
            }

            if (jws == null)
            {
                throw new ArgumentNullException(nameof(jws));
            }

            return RequestObject.VerifyCibaCore(ro, aud, clientId, out iss, jws);
        }

        /// <summary>VerifyCiba の本体</summary>
        /// <param name="ro">string</param>
        /// <param name="expectedAud">期待する aud。null なら照合しない</param>
        /// <param name="expectedIss">期待する iss（クライアントの client_id）。null なら照合しない（#780）</param>
        /// <param name="iss">string</param>
        /// <param name="jws">検証鍵（ヘッダの alg と、この鍵の alg が一致すること。#664）</param>
        /// <returns>検証結果</returns>
        private static bool VerifyCibaCore(string ro, string expectedAud, string expectedIss, out string iss, JWS jws)
        {
            iss = "";

            if (!CmnJwtToken.TryVerifySignature(jws, ro))
            {
                // JWTの署名検証に失敗
                return false;
            }

            JObject jobj = RequestObject.ReadPayload(ro);

            if (jobj == null)
            {
                // ペイロードが JSON のオブジェクトでない
                return false;
            }

            iss = RequestObject.ReadString(jobj, OAuth2AndOIDCConst.iss) ?? "";

            if (string.IsNullOrEmpty(iss) ||
                !RequestObject.HasAud(jobj[OAuth2AndOIDCConst.aud], expectedAud) ||
                RequestObject.ReadString(jobj, OAuth2AndOIDCConst.jti) == null ||
                RequestObject.ReadString(jobj, OAuth2AndOIDCConst.scope) == null)
            {
                // 必須項目の不足
                return false;
            }

            // iss が、認証したクライアントの client_id か（CIBA Core 7.1.1。期待する値を受けた版だけ。#780）
            if (expectedIss != null && !string.Equals(iss, expectedIss, StringComparison.Ordinal))
            {
                return false;
            }

            int hints = 0;
            foreach (string hint in new string[] {
                OAuth2AndOIDCConst.login_hint_token, OAuth2AndOIDCConst.id_token_hint, OAuth2AndOIDCConst.login_hint })
            {
                if (RequestObject.ReadString(jobj, hint) != null)
                {
                    hints++;
                }
            }

            if (hints != 1)
            {
                // ヒントが無い、または複数
                return false;
            }

            // 時刻のクレーム（exp・nbf・iat は必須）
            return RequestObject.VerifyTimeClaims(jobj, true);
        }
        #endregion

        #endregion

        #region 共通部分（#653）

        /// <summary>ペイロードを読む（署名を確かめた後に呼ぶ。CmnJwtToken.ReadPayloadObject）</summary>
        /// <param name="ro">要求オブジェクト（JWS）</param>
        /// <returns>JSON のオブジェクト。オブジェクトでなければ null</returns>
        private static JObject ReadPayload(string ro)
        {
            return CmnJwtToken.ReadPayloadObject(ro);
        }

        /// <summary>文字列のクレームを読む（CmnJwtToken.ReadStringClaim）</summary>
        /// <param name="jobj">ペイロード</param>
        /// <param name="name">クレーム名</param>
        /// <returns>空でない文字列なら、その値。無い・空・文字列でないなら null</returns>
        private static string ReadString(JObject jobj, string name)
        {
            return CmnJwtToken.ReadStringClaim(jobj, name);
        }

        /// <summary>aud が在るか。期待する値があれば照合する（CmnJwtToken.ContainsAud）</summary>
        /// <param name="aud">aud のクレーム</param>
        /// <param name="expectedAud">期待する aud。null なら照合しない（在ることだけを見る）</param>
        /// <returns>bool</returns>
        private static bool HasAud(JToken aud, string expectedAud)
        {
            return CmnJwtToken.ContainsAud(aud, (expectedAud == null) ? null : new string[] { expectedAud });
        }

        /// <summary>exp・nbf（と iat）を確かめる</summary>
        /// <param name="jobj">ペイロード</param>
        /// <param name="required">
        /// true なら、exp・nbf・iat を必須とし、無いものも失敗にする（VerifyCiba）。iat は読めて、未来すぎないことだけを見る（どれだけ古いかは見ない）。
        /// false なら、exp・nbf・iat のうち在るものだけを確かめる（Verify）
        /// </param>
        /// <returns>bool</returns>
        /// <remarks>
        /// **nbf と iat は、時計のずれを許容する**（CmnJwtToken.ClockSkewSeconds。既定 10 秒。#689）。
        /// iat は、在れば（読めて）「いま＋許容幅」以前でなければ false（どれだけ古いかは見ない）。
        /// exp は許容しない（許容幅 0。IdToken などの Verify と同じ。#647）。
        /// </remarks>
        private static bool VerifyTimeClaims(JObject jobj, bool required)
        {
            long now = DateTimeOffset.Now.ToUnixTimeSeconds();

            JToken exp = jobj[OAuth2AndOIDCConst.exp];
            if ((required || exp != null) && !CmnJwtToken.VerifyExpClaim(exp, now))
            {
                // 期限切れ・読めない（・無い）
                return false;
            }

            JToken nbf = jobj[OAuth2AndOIDCConst.nbf];
            if ((required || nbf != null) && !CmnJwtToken.VerifyNbfClaimWithClockSkew(nbf, now))
            {
                // まだ使えない（時計のずれの許容幅を超えて未来）・読めない（・無い）
                return false;
            }

            // iat：必須なら無いものも false（読めることを見る）。在れば、未来すぎないこと（#689）
            JToken iat = jobj[OAuth2AndOIDCConst.iat];
            if ((required || iat != null) && !CmnJwtToken.VerifyIatClaim(iat, now))
            {
                // iat が無い・読めない・未来すぎる
                return false;
            }

            return true;
        }

        #endregion
    }
}
