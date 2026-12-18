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

//*  2026/12/17  玄人 幸道         aud に信頼しない相手（渡した aud・設定の client_id 以外）が並んだ ID トークンを断るようにした（以前は含めば通した。
//*                                OpenID Connect Core 1.0 3.1.3.7 の 3。CmnJwtToken.AllAudsTrusted・VerifyAllAudsByClientIDs。#804）
//**********************************************************************************
//* クラス名        ：IdToken
//* クラス日本語名  ：IdToken
//*
//* 作成者          ：生技 西野
//* 更新履歴        ：
//* 
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2018/08/22  西野 大介         新規作成
//*  2018/11/28  西野 大介         証明書 & Jwk対応 + jkuチェック対応の追加
//*  2026/09/10  玄人 幸道         CreateHashが左半分でなく左右のXORを返していたのを修正（#584）
//*  2026/10/11  玄人 幸道         Verifyに、検証鍵（JWS）と期待するiss / audを受けるオーバーロードを追加（#601）。
//*                                認可サーバ兼クライアントでは、鍵もissも自分の設定で判定され、相手のid_tokenを検証できなかった。
//*  2026/10/12  玄人 幸道         設定で判定するVerifyでも、認可サーバを兼ねる配備でaudを確認するようにした（#603）。
//*  2026/11/05  玄人 幸道         Verifyで、exp を小数の NumericDate でも読み、無い・読めない値を例外にせず false にした（#647）
//*  2026/12/01  玄人 幸道         Verifyに、必須のハッシュ・クレーム（HashClaimType）を受けるオーバーロードを追加し、
//*                                無ければ false にした。HashClaimType に [Flags] を付けた（#734）
//*  2026/12/01  玄人 幸道         Verifyで、at_hash・c_hash・s_hash を ID トークンの alg のハッシュで照合するようにした。
//*                                alg を受ける CreateHash・VerifyHash を追加した（既存の版は SHA-256 のまま）（#730）
//*  2026/12/12  玄人 幸道         設定を読む Verify で、期待する iss（SpRp_Issuer）が空なら false にした（iss の無いトークンを通していた。#779）
//*  2026/12/13  玄人 幸道         jws・iss・aud を受ける Verify：jws が null なら鍵を設定から選ぶことを remarks に書き、
//*                                aud がオブジェクトなどのとき、例外ではなく false にした（CmnJwtToken.ContainsAud で照合する。#786）
//*  2026/12/15  玄人 幸道         nbf が在れば確かめるようにした（RFC 7519 4.1.5。#803）
//**********************************************************************************

using System;
using System.Linq;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

using Touryo.Infrastructure.Public.Str;
using Touryo.Infrastructure.Public.Util;
using Touryo.Infrastructure.Public.Security;
using Touryo.Infrastructure.Public.Security.Jwt;

namespace Touryo.Infrastructure.Framework.Authentication
{
    /// <summary>
    /// HashClaimのタイプ
    /// ・None
    /// ・at_hash
    /// ・c_hash
    /// ・s_hash
    /// </summary>
    /// <remarks>
    /// 組み合わせて使う（AtHash | CHash など）。IdToken.Verify の requiredHashes で、必須のハッシュを指定する（#734）。
    /// 2026/12/01 に [Flags] を付けた（値は変えていない。ToString の表示だけが、組み合わせを名前で並べるようになる）。
    /// </remarks>
    [Flags]
    public enum HashClaimType
    {
        /// <summary>HashClaim無し</summary>
        None = 0x000,

        /// <summary>
        /// at_hashを付与(OIDC Hybrid)
        /// id_token token
        /// </summary>
        AtHash = 0x001,

        /// <summary>
        /// c_hashを付与(OIDC Hybrid)
        /// code id_token
        /// </summary>
        CHash = 0x002,

        /// <summary>
        /// s_hashを付与(FAPI2)
        /// </summary>
        SHash = 0x004
    }

    /// <summary>
    /// OIDCのIdToken処理
    /// </summary>
    public class IdToken
    {
        #region Create
        // AuthZに実装（パラメタ体系が違うため）
        #endregion

        #region Verify

        // SPRP → (1) → 下流IdP → (2) → 上流IdP
        // SPRP ← (4) ← 下流IdP ← (3) ← 上流IdP
        // (3)で後者のVerifyを使い、(4)で前者のVerifyを使う。

        /// <summary>汎用認証サイトの発行したIdTokenを検証する。</summary>
        /// <param name="id_token">string</param>
        /// <param name="access_token">string</param>
        /// <param name="code">string</param>
        /// <param name="state">string</param>
        /// <param name="sub">out string</param>
        /// <param name="nonce">out string</param>
        /// <param name="jobj">out JObject</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 検証鍵・iss・aud は、設定（CmnClientParams / OAuth2AndOIDCParams）から判定する。
        /// **aud の値は、すべて OAuth2AndOIDCParams.ClientID / ClientIDs のいずれかでなければならない**（ほかの相手が並べば false。
        /// OpenID Connect Core 1.0 3.1.3.7 の 3。2026/12/17 までは、いずれかを含めば通していた。#804）。
        /// 2026/10/12 まで、OAuth2AndOIDCParams.JwkSetFilePath が在る配備（認可サーバ兼クライアント）では
        /// aud を確認していなかった（#603）。
        /// **期待する iss（CmnClientParams.Isser。設定 SpRp_Issuer、空なら改名前の SpRp_Isser）が空なら false**
        /// （照合できないため。iss の照合は OpenID Connect Core 1.0 3.1.3.7 の 2. で MUST）。
        /// 2026/12/12 まで、設定が無いと、iss の無い ID トークンを通していた（#779。iss の在るトークンは、以前から false）。
        /// 相手（OP）の id_token を検証する場合は、jws / iss / aud を受けるオーバーロードを使う（#601）。
        /// </remarks>
        public static bool Verify(string id_token,
            string access_token, string code, string state,
            out string sub, out string nonce, out JObject jobj)
        {
            return IdToken.Verify(id_token, access_token, code, state,
                HashClaimType.None, out sub, out nonce, out jobj);
        }

        /// <summary>汎用認証サイトの発行したIdTokenを、必須のハッシュ・クレームを指定して検証する。</summary>
        /// <param name="id_token">string</param>
        /// <param name="access_token">string（at_hash の照合の元）</param>
        /// <param name="code">string（c_hash の照合の元）</param>
        /// <param name="state">string（s_hash の照合の元）</param>
        /// <param name="requiredHashes">
        /// 必須のハッシュ・クレーム（組み合わせ可。None なら、在るときだけ照合する既存の版と同じ）。
        /// 必須にしたものの照合の元（access_token・code・state）が空なら ArgumentException。
        /// 定義に無いビットは ArgumentOutOfRangeException。
        /// </param>
        /// <param name="sub">out string</param>
        /// <param name="nonce">out string</param>
        /// <param name="jobj">out JObject</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 自由に利用できる。検証鍵・iss・aud は、設定から判定する（既存の版と同じ。期待する iss が空なら false。#779）。
        /// **必須にしたハッシュ・クレームが ID トークンに無ければ false**（#734）。在れば、既存の版と同じく照合する。
        /// 既存の版は、在るときだけ照合し、無ければ照合せずに通す（部品は応答の形を知らないため）。
        /// 応答の形と必須のハッシュは IdToken.VerifyCore の remarks を参照。
        /// </remarks>
        public static bool Verify(string id_token,
            string access_token, string code, string state, HashClaimType requiredHashes,
            out string sub, out string nonce, out JObject jobj)
        {
            IdToken.CheckRequiredHashInputs(requiredHashes, access_token, code, state);

            return IdToken.VerifyCore(id_token, access_token, code, state, requiredHashes,
                null, CmnClientParams.Isser,
                // 認可サーバを兼ねる配備（JwkSetFilePath が在る）でも aud を確認する（#603）。
                // aud の値は、すべて設定の client_id でなければならない（信頼しない相手が並べば断る。OIDC Core 3.1.3.7 の 3。#804）
                CmnJwtToken.VerifyAllAudsByClientIDs,
                out sub, out nonce, out jobj);
        }

        /// <summary>相手（OP）の発行したIdTokenを、指定した検証鍵・iss・audで検証する。</summary>
        /// <param name="id_token">string</param>
        /// <param name="access_token">string</param>
        /// <param name="code">string</param>
        /// <param name="state">string</param>
        /// <param name="jws">
        /// 署名の検証に使う、相手（OP）の鍵（JWS_RS256_Param, JWS_RS256_X509 など）。
        /// null なら、CmnJwtToken.Verify(jwtToken, out jwtPayload) と同じ方法で選ぶ。
        /// </param>
        /// <param name="iss">期待する iss（相手の Issuer）</param>
        /// <param name="aud">期待する aud（相手に登録した、自分の client_id）</param>
        /// <param name="sub">out string</param>
        /// <param name="nonce">out string</param>
        /// <param name="jobj">out JObject</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 自由に利用できる。
        ///
        /// **iss・aud は、渡した値で確かめる**（設定の CmnClientParams.Isser / OAuth2AndOIDCParams.ClientID は見ない）。
        /// **検証鍵は、jws を渡せば設定を見ない。jws が null なら、CmnJwtToken.Verify(jwtToken, out jwtPayload) と同じく設定から選ぶ**
        /// （OAuth2AndOIDCParams.JwkSetFilePath・jwks_uri（JwkSetStore）・CmnClientParams の証明書。#786）。
        /// aud は、認可サーバを兼ねる配備でも必ず確認する（#601）。
        /// **aud の値は、すべて渡した aud でなければならない**（array なら、要素がすべて aud。ほかの相手が並べば false。
        /// OpenID Connect Core 1.0 3.1.3.7 の 3）。2026/12/17 までは、aud を含めば、ほかの相手が並んでいても通していた（#804）。
        /// **aud が文字列でも文字列の配列でもない（オブジェクト・数値、配列にオブジェクトを含むなど）なら false**（RFC 7519 4.1.3）。
        /// 2026/12/13 まで、オブジェクトで例外（ArgumentException など）を投げていた（#786）。
        /// </remarks>
        public static bool Verify(string id_token,
            string access_token, string code, string state,
            JWS jws, string iss, string aud,
            out string sub, out string nonce, out JObject jobj)
        {
            return IdToken.Verify(id_token, access_token, code, state,
                jws, iss, aud, HashClaimType.None, out sub, out nonce, out jobj);
        }

        /// <summary>相手（OP）の発行したIdTokenを、指定した検証鍵・iss・aud と、必須のハッシュ・クレームで検証する。</summary>
        /// <param name="id_token">string</param>
        /// <param name="access_token">string（at_hash の照合の元）</param>
        /// <param name="code">string（c_hash の照合の元）</param>
        /// <param name="state">string（s_hash の照合の元）</param>
        /// <param name="jws">
        /// 署名の検証に使う、相手（OP）の鍵。null なら、CmnJwtToken.Verify(jwtToken, out jwtPayload) と同じ方法で選ぶ。
        /// </param>
        /// <param name="iss">期待する iss（相手の Issuer）</param>
        /// <param name="aud">期待する aud（相手に登録した、自分の client_id）</param>
        /// <param name="requiredHashes">
        /// 必須のハッシュ・クレーム（組み合わせ可。None なら、在るときだけ照合する既存の版と同じ）。
        /// 必須にしたものの照合の元（access_token・code・state）が空なら ArgumentException。
        /// 定義に無いビットは ArgumentOutOfRangeException。
        /// </param>
        /// <param name="sub">out string</param>
        /// <param name="nonce">out string</param>
        /// <param name="jobj">out JObject</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 自由に利用できる。jws・iss・aud の扱いは、requiredHashes を受けない版と同じ（#601）。
        /// **必須にしたハッシュ・クレームが ID トークンに無ければ false**（#734）。在れば、既存の版と同じく照合する。
        /// 応答の形と必須のハッシュは IdToken.VerifyCore の remarks を参照。
        /// </remarks>
        public static bool Verify(string id_token,
            string access_token, string code, string state,
            JWS jws, string iss, string aud, HashClaimType requiredHashes,
            out string sub, out string nonce, out JObject jobj)
        {
            if (string.IsNullOrEmpty(iss))
            {
                throw new ArgumentNullException(nameof(iss));
            }

            if (string.IsNullOrEmpty(aud))
            {
                throw new ArgumentNullException(nameof(aud));
            }

            IdToken.CheckRequiredHashInputs(requiredHashes, access_token, code, state);

            return IdToken.VerifyCore(id_token, access_token, code, state, requiredHashes,
                jws, iss,
                // 文字列、または文字列の配列だけを受ける（RFC 7519 4.1.3）。オブジェクトなどは、例外にせず false（#786）。
                // aud の値は、すべて渡した aud でなければならない（信頼しない相手が並べば断る。OIDC Core 3.1.3.7 の 3。#804）
                audToken => CmnJwtToken.AllAudsTrusted(audToken, new string[] { aud }),
                out sub, out nonce, out jobj);
        }

        /// <summary>IdTokenを検証する（共通部分）。</summary>
        /// <param name="id_token">string</param>
        /// <param name="access_token">string</param>
        /// <param name="code">string</param>
        /// <param name="state">string</param>
        /// <param name="requiredHashes">必須のハッシュ・クレーム（None なら、在るときだけ照合する）</param>
        /// <param name="jws">検証鍵（null なら設定から選ぶ）</param>
        /// <param name="expectedIss">期待する iss</param>
        /// <param name="verifyAud">aud の確認</param>
        /// <param name="sub">out string</param>
        /// <param name="nonce">out string</param>
        /// <param name="jobj">out JObject</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// nbf が在れば、CmnJwtToken.VerifyNbfClaimWithClockSkew で確かめる（未来すぎる・読めない値は false。無ければ見ない。RFC 7519 4.1.5。#803）。
        /// 2026/12/15 まで nbf を読まず、先の時刻の nbf も通していた。
        ///
        /// ハッシュ・クレームが必須になる応答の形（呼び出し側が requiredHashes を決める目安）：
        /// - at_hash：response_type が id_token token（OpenID Connect Core 1.0 3.2.2.10）・code id_token token（3.3.2.11）。
        ///   Code Flow（トークン エンドポイントから受ける）では任意（3.1.3.6）
        /// - c_hash：response_type が code id_token・code id_token token（3.3.2.11）
        /// - s_hash：ID トークンを detached signature に使う FAPI 1.0 Advanced（5.2.2.1 の 5・5.2.3.1 の 4）
        /// 照合のしかたは、必須かどうかによらず同じ（3.2.2.9・3.3.2.10）。
        ///
        /// **ハッシュは、署名を確かめた JWS の alg のハッシュで求める**（3.2.2.9：JWA で alg に対応するハッシュ。#730）。
        /// JWE なら中の JWS の alg である。2026/12/01 まで SHA-256 で固定していたため、
        /// jws を受ける版で RS384・ES512 などの ID トークンは、正しいハッシュでも一致しなかった。
        /// 逆に、alg が 256 以外なのに SHA-256 で求めたハッシュ（仕様に合わない）は、通らなくなった。
        /// </remarks>
        private static bool VerifyCore(string id_token,
            string access_token, string code, string state, HashClaimType requiredHashes,
            JWS jws, string expectedIss, Func<JToken, bool> verifyAud,
            out string sub, out string nonce, out JObject jobj)
        {
            sub = "";
            nonce = "";
            jobj = null;

            // JWS検証（ハッシュ・クレームの照合に使うため、署名を確かめた JWS の alg も受け取る。#730）
            string jwtPayload = "";
            string alg = "";
            if (CmnJwtToken.Verify(id_token, jws, null, out jwtPayload, out alg))
            {
                jobj = ((JObject)JsonConvert.DeserializeObject(jwtPayload));

                #region クレーム検証

                // out
                sub = (string)jobj[OAuth2AndOIDCConst.sub];
                nonce = (string)jobj[OAuth2AndOIDCConst.nonce];

                string iss = (string)jobj[OAuth2AndOIDCConst.iss];
                JToken aud = jobj[OAuth2AndOIDCConst.aud];
                //string iat = (string)jobj[OAuth2AndOIDCConst.iat];

                #region ハッシュ・クレーム検証

                // **必須にしたものが無ければ false**（#734）。在れば、必須かどうかによらず照合する（従来どおり）
                if (!IdToken.HasRequiredHashes(jobj, requiredHashes))
                {
                    return false;
                }

                // at_hash
                string at_hash = (string)jobj[OAuth2AndOIDCConst.at_hash];
                if (!string.IsNullOrEmpty(access_token) && !string.IsNullOrEmpty(at_hash))
                {
                    if (!IdToken.VerifyHash(access_token, at_hash, alg))
                    {
                        return false;
                    }
                }

                // c_hash
                string c_hash = (string)jobj[OAuth2AndOIDCConst.c_hash];
                if (!string.IsNullOrEmpty(code) && !string.IsNullOrEmpty(c_hash))
                {
                    if (!IdToken.VerifyHash(code, c_hash, alg))
                    {
                        return false;
                    }
                }

                // s_hash
                string s_hash = (string)jobj[OAuth2AndOIDCConst.s_hash];
                if (!string.IsNullOrEmpty(state) && !string.IsNullOrEmpty(s_hash))
                {
                    if (!IdToken.VerifyHash(state, s_hash, alg))
                    {
                        return false;
                    }
                }

                #endregion

                long unixTimeSeconds = DateTimeOffset.Now.ToUnixTimeSeconds();

                // exp は小数の NumericDate も読む。無い・読めない値は、例外にせず検証の失敗にする（RFC 7519 2。#647）
                // 期待する iss が空なら、照合できないので断る（設定を読む版で、SpRp_Issuer が無いとき。#779）。
                //   2026/12/12 まで、null どうしが一致し、iss の無い ID トークンを通していた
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

        /// <summary>必須にしたハッシュ・クレームの照合の元が在るかを確かめる（#734）</summary>
        /// <param name="requiredHashes">HashClaimType</param>
        /// <param name="access_token">string（at_hash の元）</param>
        /// <param name="code">string（c_hash の元）</param>
        /// <param name="state">string（s_hash の元）</param>
        /// <remarks>
        /// 必須と言いながら照合できないのは、呼び出し側の誤りなので ArgumentException にする。
        /// 定義に無いビットは ArgumentOutOfRangeException（ArgumentException の派生）。
        /// </remarks>
        private static void CheckRequiredHashInputs(
            HashClaimType requiredHashes, string access_token, string code, string state)
        {
            // 定義に無いビットは、黙って無視すると必須のつもりが効かない（検証を省く側に倒れる）ので、例外にする
            const HashClaimType defined = HashClaimType.AtHash | HashClaimType.CHash | HashClaimType.SHash;
            if ((requiredHashes & ~defined) != 0)
            {
                throw new ArgumentOutOfRangeException(nameof(requiredHashes), requiredHashes, "Undefined HashClaimType.");
            }

            if (requiredHashes.HasFlag(HashClaimType.AtHash) && string.IsNullOrEmpty(access_token))
            {
                throw new ArgumentException("at_hash is required, but access_token is empty.", nameof(access_token));
            }

            if (requiredHashes.HasFlag(HashClaimType.CHash) && string.IsNullOrEmpty(code))
            {
                throw new ArgumentException("c_hash is required, but code is empty.", nameof(code));
            }

            if (requiredHashes.HasFlag(HashClaimType.SHash) && string.IsNullOrEmpty(state))
            {
                throw new ArgumentException("s_hash is required, but state is empty.", nameof(state));
            }
        }

        /// <summary>必須にしたハッシュ・クレームが、ID トークンに在るか（#734）</summary>
        /// <param name="jobj">ID トークンのペイロード</param>
        /// <param name="requiredHashes">HashClaimType</param>
        /// <returns>すべて在れば true（文字列で、空でないこと）</returns>
        private static bool HasRequiredHashes(JObject jobj, HashClaimType requiredHashes)
        {
            return (!requiredHashes.HasFlag(HashClaimType.AtHash) || IdToken.HasStringClaim(jobj, OAuth2AndOIDCConst.at_hash))
                && (!requiredHashes.HasFlag(HashClaimType.CHash) || IdToken.HasStringClaim(jobj, OAuth2AndOIDCConst.c_hash))
                && (!requiredHashes.HasFlag(HashClaimType.SHash) || IdToken.HasStringClaim(jobj, OAuth2AndOIDCConst.s_hash));
        }

        /// <summary>空でない文字列のクレームが在るか</summary>
        /// <param name="jobj">JObject</param>
        /// <param name="name">クレーム名</param>
        /// <returns>bool</returns>
        private static bool HasStringClaim(JObject jobj, string name)
        {
            JToken token = jobj[name];
            return token != null && token.Type == JTokenType.String && !string.IsNullOrEmpty((string)token);
        }

        #endregion

        #region at_hash, c_hash, s_hash

        /// <summary>
        /// at_hash, c_hash, s_hashを作成
        /// （SHA256→HS256，RS256，ES256対応可能）
        /// </summary>
        /// <param name="input">string</param>
        /// <returns>hash</returns>
        /// <remarks>
        /// OIDC の定義（OpenID Connect Core 1.0 3.1.3.6 / 3.3.2.11）どおり、
        /// ハッシュの**左半分**（先頭 bytes.Length / 2 バイト）を base64url にする。
        ///
        /// 2026/09/10 まで ArrayOperator.ShortenByteArray で半分にしていたため、
        /// 左半分ではなく**左半分と右半分の XOR** になっていた（#584）。
        /// ShortenByteArray は切り詰めではなく XOR による畳み込みで、
        /// 鍵長の調整（GetKeyedHash）がその挙動に依存するため、あちらは直さない。
        ///
        /// VerifyHash も同じ CreateHash で作り直して比べるため、
        /// 本フレームワーク同士では誤っていても一致し、気付けなかった。
        /// **修正前の版で発行された値は、修正後の VerifyHash では検証に失敗する。**
        ///
        /// SHA-256 で固定である（alg が RS256・PS256・ES256・HS256 の ID トークン向け）。
        /// ほかの alg では、alg を受ける CreateHash(input, alg) を使う（#730）。
        /// </remarks>
        public static string CreateHash(string input)
        {
            // ID Token の JOSE Header にある
            // alg Header Parameterのアルゴリズムで使用されるハッシュアルゴリズムを用い、
            // input(access_token や code) のASCII オクテット列からハッシュ値を求め、
            byte[] bytes = GetHash.GetHashBytes(
                CustomEncode.StringToByte(input, CustomEncode.us_ascii),
                EnumHashAlgorithm.SHA256);

            // 左半分を base64url エンコードした値。
            // （ShortenByteArray は XOR で畳み込むため使わない。#584）
            return CustomEncode.ToBase64UrlString(
                ArrayOperator.CopyArray<byte>(bytes, (bytes.Length / 2)));
        }

        /// <summary>
        /// at_hash, c_hash, s_hashの検証
        /// （SHA256→HS256，RS256，ES256対応可能）
        /// </summary>
        /// <param name="input">string</param>
        /// <param name="hash">string</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// SHA-256 で固定である。ID トークンの alg が 256 以外なら、alg を受ける版を使う（#730）。
        /// </remarks>
        public static bool VerifyHash(string input, string hash)
        {
            return (hash == IdToken.CreateHash(input));
        }

        /// <summary>at_hash, c_hash, s_hashを、ID トークンの alg のハッシュで作成する（#730）</summary>
        /// <param name="input">string（access_token・code・state）</param>
        /// <param name="alg">ID トークンの JOSE ヘッダの alg（RS・PS・ES・HS の 256 / 384 / 512）</param>
        /// <returns>hash</returns>
        /// <remarks>
        /// 自由に利用できる。
        /// alg のハッシュ（JWA。256 は SHA-256、384 は SHA-384、512 は SHA-512）で input の ASCII のオクテット列のハッシュを求め、
        /// その**左半分**を base64url にする（OpenID Connect Core 1.0 3.1.3.6・3.3.2.11、FAPI 1.0 Advanced 5.1.1）。
        /// **扱わない alg（none・EdDSA・null・空など）は ArgumentException**（ハッシュが決まらないのは、呼び出し側の誤り）。
        /// alg を受けない CreateHash は、SHA-256 で固定である（RS256・PS256・ES256・HS256 なら、この版と同じ値）。
        /// HS* は、IdToken.Verify（非対称の alg だけを受ける）からは使われない。発行する側・自前で照合する側のために受ける。
        /// </remarks>
        public static string CreateHash(string input, string alg)
        {
            byte[] bytes = GetHash.GetHashBytes(
                CustomEncode.StringToByte(input, CustomEncode.us_ascii),
                IdToken.GetHashAlgorithm(alg));

            // 左半分を base64url エンコードした値（ShortenByteArray は XOR で畳み込むため使わない。#584）
            return CustomEncode.ToBase64UrlString(
                ArrayOperator.CopyArray<byte>(bytes, (bytes.Length / 2)));
        }

        /// <summary>at_hash, c_hash, s_hashを、ID トークンの alg のハッシュで検証する（#730）</summary>
        /// <param name="input">string（access_token・code・state）</param>
        /// <param name="hash">string（ID トークンの at_hash・c_hash・s_hash）</param>
        /// <param name="alg">ID トークンの JOSE ヘッダの alg</param>
        /// <returns>検証結果</returns>
        /// <remarks>
        /// 自由に利用できる。求め方は CreateHash(input, alg) と同じ（OpenID Connect Core 1.0 3.2.2.9・3.3.2.10）。
        /// 扱わない alg は ArgumentException。
        /// </remarks>
        public static bool VerifyHash(string input, string hash, string alg)
        {
            return (hash == IdToken.CreateHash(input, alg));
        }

        /// <summary>alg に対応するハッシュ（RFC 7518 3.1 の表。#730）</summary>
        /// <param name="alg">alg</param>
        /// <returns>EnumHashAlgorithm</returns>
        /// <remarks>扱わない alg は ArgumentException。</remarks>
        private static EnumHashAlgorithm GetHashAlgorithm(string alg)
        {
            switch (alg)
            {
                case JwtConst.HS256:
                case JwtConst.RS256:
                case JwtConst.PS256:
                case JwtConst.ES256:
                    return EnumHashAlgorithm.SHA256;

                case JwtConst.HS384:
                case JwtConst.RS384:
                case JwtConst.PS384:
                case JwtConst.ES384:
                    return EnumHashAlgorithm.SHA384;

                case JwtConst.HS512:
                case JwtConst.RS512:
                case JwtConst.PS512:
                case JwtConst.ES512:
                    return EnumHashAlgorithm.SHA512;

                default:
                    throw new ArgumentException("Unsupported alg for at_hash / c_hash / s_hash: " + (alg ?? "null"), nameof(alg));
            }
        }

        #endregion
    }
}
