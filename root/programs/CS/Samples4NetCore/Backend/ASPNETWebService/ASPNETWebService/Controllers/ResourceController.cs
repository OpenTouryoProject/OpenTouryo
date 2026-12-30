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
//* クラス名        ：ResourceController
//* クラス日本語名  ：部品（結果を返す AccessToken.Verify）を直に使って、Bearer を確かめる資源サーバの例
//*
//* 作成日時        ：－
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/21  玄人 幸道         新規作成（#846）
//*  2026/12/21  玄人 幸道         部品の名前が VerifyForResource から Verify に戻ったのに追随し、種類を見分ける関数を、
//*                                部品の KindByRule()（設定 OAuth2AndOidcTokenKindRule）で作るようにした（#851）
//*  2026/12/21  玄人 幸道         期待する aud を、属性に乗る口と同じく OAuth2AndOidcClientID と OAuth2AndOidcClientIDs を合わせて読み、
//*                                無い・形が誤っていれば、設定の誤りとして InvalidOperationException にした（#851）
//*  2026/12/30  玄人 幸道         設定 OAuth2AndOidcTrustedIssuers が在れば、設定を読む AccessToken.Verify（2 引数）で、組の一覧だけで確かめ、
//*                                トークンの種類の見分け方を、iss ごとに設定 ResourceTokenKindRules で選ぶようにした（#866）
//**********************************************************************************

using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Util;

namespace ASPNETWebService.Controllers
{
    /// <summary>
    /// 部品（結果を返す AccessToken.Verify の、引数で受ける版）を直に使って、Bearer を確かめる資源サーバの例（#846）。
    /// </summary>
    /// <remarks>
    /// **基盤の Web API の属性（MyBaseAsyncApiController）には乗らない。** 属性に頼らず、資源サーバが自分で確かめる形の手本である。
    /// 属性に乗る口（JsonController の claims）とは、次が違う。
    ///
    /// | | この口（api/resource/claims） | JsonController の claims |
    /// |---|---|---|
    /// | 確かめに通らないとき | **401 と WWW-Authenticate: Bearer error="invalid_token"**（RFC 6750 3.1） | 200 で、UserName が「未認証」 |
    /// | トークンが無いとき | 401 と WWW-Authenticate: Bearer（error を付けない。RFC 6750 3.1） | 200 で、UserName が「未認証」 |
    /// | 検証鍵 | ヘッダの kid で、jwks_uri（SpRp_JwkSetUri）から引いた鍵を、この口が選んで渡す | 部品が設定から選ぶ |
    /// | トークンの種類（利用者か、クライアントだけか） | **設定 OAuth2AndOidcTokenKindRule で見分け（属性に乗る口と同じ設定）、利用者として扱うのは Kind が User のときだけ** | 同じ設定で見分け、Client なら UserName を「未認証」にする（#851） |
    ///
    /// **期待する値は、属性に乗る口と同じ設定から読み、引数で渡す**：iss は SpRp_Issuer、aud は OAuth2AndOidcClientID と OAuth2AndOidcClientIDs を合わせたもの（ReadExpectedAuds。**無い・形が誤っていれば設定の誤り**で、属性に乗る口のように確かめずに通すことはしない）、
    /// typ（at+jwt）を確かめるかは OAuth2AndOidcRequireAtJwt、トークンの種類の見分け方は OAuth2AndOidcTokenKindRule（AccessToken.KindByRule()）。
    ///
    /// **設定 OAuth2AndOidcTrustedIssuers（信頼する認可サーバの組の一覧。#855）が在れば、設定を読む版（2 引数）で確かめる**（#866）。
    /// 部品が、トークンの iss で組を 1 つ選び、その組の jwks_uri の鍵・audiences・require_at_jwt だけで確かめる（上の SpRp_Issuer・SpRp_JwkSetUri・
    /// OAuth2AndOidcClientID(s)・OAuth2AndOidcRequireAtJwt は使わない）。
    /// **トークンの種類の見分け方は、認可サーバの約束なので、iss ごとにこの口が選んで部品に渡す**（KindByIssuer。設定 ResourceTokenKindRules。このサンプルだけが読む）。
    /// 部品は iss で組を選んで基本の確かめをし、iss ごとに違う追加の判断は、呼び出し側が classifyKind で足す形である
    /// （設定 OAuth2AndOidcTokenKindRule は 1 つの規則で、規則の違う認可サーバ（汎用認証サイトと Keycloak）を並べると、どちらかを見誤る）。
    ///
    /// **扱わないもの**：JWE（Nested JWT）の kid（外側のヘッダは署名で守られていないので、この例は素の JWS だけを受ける）、
    /// 失効の確かめ（isRevoked を null にする）、送信者の拘束（cnf。結果の CnfJkt・CnfX5tS256 を見ない）。
    ///
    /// **ValidateAntiForgeryToken は付けない**（JsonController の remarks と同じ。非ブラウザのクライアントが Bearer で呼ぶ）。
    /// </remarks>
    [ApiController]
    [Route("api/[controller]/[action]")]
    public class ResourceController : ControllerBase
    {
        /// <summary>JsonSerializerSettings</summary>
        private static readonly JsonSerializerSettings JSS = new JsonSerializerSettings
        {
            ContractResolver = new CamelCasePropertyNamesContractResolver()
        };

        /// <summary>
        /// Bearer を部品で直に確かめ、結果を返す。
        /// GET http(s)://hostName:portNum/api/resource/claims
        /// </summary>
        /// <returns>
        /// 通れば 200 と { isValid, kind, userName, clientId, scopes }（userName は Kind が User のときだけ、clientId は Client のときだけ）。
        /// 通らなければ 401 と { isValid, reason }。**トークンそのものは返さない。**
        /// </returns>
        /// <remarks>
        /// 応答の reason は、E2E が断った理由を見るために返す（サンプルだから）。
        /// 実際の資源サーバでは、理由はログに書き、相手には invalid_token だけを返す方がよい（RFC 6750 3.1 の error_description は任意）。
        /// </remarks>
        [HttpGet]
        public async Task<IActionResult> claims()
        {
            // 1. Authorization: Bearer <token>（RFC 6750 2.1）。無ければ、error を付けずに 401（RFC 6750 3.1）
            string token = ResourceController.ReadBearerToken(this.Request.Headers.Authorization.ToString());
            if (token == null)
            {
                this.Response.Headers.WWWAuthenticate = "Bearer";
                return this.Unauthorized();
            }

            AccessTokenVerifyResult result;
            if (ResourceController.HasTrustedIssuers())
            {
                // 2'. 設定 OAuth2AndOidcTrustedIssuers が在れば、設定を読む版（2 引数）で、組の一覧だけで確かめる（#855・#866）。
                //     鍵は、iss で選んだ組の jwks_uri から部品が引く。**種類の見分け方は、iss ごとにこの口が選ぶ**（KindByIssuer）。
                //     形が誤っていれば、部品が InvalidIssuer にする（確かめない側に倒さない）
                result = AccessToken.Verify(token, ResourceController.KindByIssuer());
            }
            else
            {
                // 2. 検証鍵を選ぶ：ヘッダの alg と kid を読み、jwks_uri（SpRp_JwkSetUri）から kid の JWK を引く。
                //    **受ける alg は、この資源サーバが決めた非対称の alg だけ**（none・HS* を受けない。RFC 8725 3.1）。
                //    **ヘッダは、まだ署名で確かめていない。** ここで読んだ値は鍵を選ぶのにだけ使い、確かめは AccessToken.Verify に任せる
                JWS jws = await ResourceController.SelectVerificationKeyAsync(token);
                if (jws == null)
                {
                    return this.InvalidToken("NoVerificationKey");
                }

                // 3. 部品で確かめる（typ・署名・iss・exp・nbf・aud の順。AccessToken.Verify の remarks）
                result = AccessToken.Verify(
                    token, jws,
                    CmnClientParams.Isser,
                    ResourceController.ReadExpectedAuds(),
                    AccessToken.KindByRule(),
                    null,
                    OAuth2AndOIDCParams.RequireAtJwt);
            }

            if (!result.IsValid)
            {
                return this.InvalidToken(result.Reason.ToString());
            }

            // 4. **利用者として扱うのは Kind が User のときだけ**（RFC 9700 4.15.1。Unknown の Subject を利用者にしない）
            return this.Content(JsonConvert.SerializeObject(new
            {
                IsValid = true,
                Kind = result.Kind.ToString(),
                UserName = result.Kind == AccessTokenVerifyResult.Kinds.User ? result.Subject : null,
                ClientId = result.Kind == AccessTokenVerifyResult.Kinds.Client ? (result.ClientId ?? result.Subject) : null,
                Scopes = result.Scopes
            }, ResourceController.JSS), "application/json");
        }

        /// <summary>401 と WWW-Authenticate: Bearer error="invalid_token"（RFC 6750 3.1）</summary>
        /// <param name="reason">断った理由（AccessTokenVerifyResult.Reasons の名前など）</param>
        /// <returns>IActionResult</returns>
        private IActionResult InvalidToken(string reason)
        {
            this.Response.Headers.WWWAuthenticate = "Bearer error=\"invalid_token\"";
            return new ContentResult
            {
                StatusCode = 401,
                ContentType = "application/json",
                Content = JsonConvert.SerializeObject(new { IsValid = false, Reason = reason }, ResourceController.JSS)
            };
        }

        /// <summary>Authorization ヘッダから、Bearer のトークンを取り出す（RFC 6750 2.1）</summary>
        /// <param name="authorization">Authorization ヘッダの値</param>
        /// <returns>トークン（Bearer でない・空なら null）</returns>
        /// <remarks>方式の名前は、大文字・小文字を区別しない（RFC 9110 11.1）。</remarks>
        private static string ReadBearerToken(string authorization)
        {
            const string scheme = "Bearer ";
            if (string.IsNullOrEmpty(authorization) ||
                !authorization.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            string token = authorization.Substring(scheme.Length).Trim();
            return token.Length == 0 ? null : token;
        }

        /// <summary>期待する aud（この資源サーバが受ける client_id）を、設定から読む</summary>
        /// <returns>期待する aud の一覧（空白だけの値は除く）</returns>
        /// <remarks>
        /// 属性に乗る口（設定を読む AccessToken.Verify）と同じく、OAuth2AndOidcClientID（単数）と OAuth2AndOidcClientIDs（一覧）を合わせる。
        /// **一覧が文字列の配列の形でなければ、設定の誤り**とする（net10.0 の構成のバインドは、形が違っても例外にせず、要素を飛ばすため。
        /// 部品の CmnJwtToken.ReadConfiguredClientIDs と同じ判定）。
        /// **どちらも無ければ、設定の誤り**とする（属性に乗る口は、後方互換で aud を確かめずに通すが、手本としては aud を確かめない資源サーバを勧めない。RFC 9068 4）。
        /// </remarks>
        /// <exception cref="InvalidOperationException">設定が無い・形が誤っている</exception>
        private static string[] ReadExpectedAuds()
        {
            List<string> auds = new List<string>();

            string clientID = OAuth2AndOIDCParams.ClientID;
            if (!string.IsNullOrWhiteSpace(clientID))
            {
                auds.Add(clientID);
            }

            IConfigurationSection section = GetConfigParameter.GetAnyConfigSection("appSettings:OAuth2AndOidcClientIDs");
            if (section.GetChildren().Any(x => x.GetChildren().Any()) ||
                (!string.IsNullOrWhiteSpace(section.Value) && !section.GetChildren().Any()))
            {
                throw new InvalidOperationException("OAuth2AndOidcClientIDs must be an array of strings.");
            }

            auds.AddRange(OAuth2AndOIDCParams.ClientIDs.Where(x => !string.IsNullOrWhiteSpace(x)));

            if (auds.Count == 0)
            {
                throw new InvalidOperationException("OAuth2AndOidcClientID or OAuth2AndOidcClientIDs is required.");
            }

            return auds.ToArray();
        }

        /// <summary>設定 OAuth2AndOidcTrustedIssuers（信頼する認可サーバの組の一覧。#855）が在るか</summary>
        /// <returns>在れば true（配列でない 1 つの値も true にし、形の誤りは部品に断らせる）</returns>
        /// <remarks>部品（AccessToken.TryReadConfiguredTrustedIssuers）の「無い」の判定と同じ（子が無く、値が空白だけ）。</remarks>
        private static bool HasTrustedIssuers()
        {
            IConfigurationSection section = GetConfigParameter.GetAnyConfigSection("appSettings:OAuth2AndOidcTrustedIssuers");
            return section.GetChildren().Any() || !string.IsNullOrWhiteSpace(section.Value);
        }

        /// <summary>トークンの種類を、iss ごとに選んだ規則で見分ける関数を作る（#866）</summary>
        /// <returns>設定を読む AccessToken.Verify の classifyKind に渡す関数</returns>
        /// <remarks>
        /// **規則は、設定 ResourceTokenKindRules（このサンプルだけが読む）の、iss が完全に一致する要素の rule**（AccessToken.KindByRule の形。
        /// 汎用認証サイトは BooleanClaim:urn:mpas:client_token、Keycloak は PresenceClaim:client_id）。
        /// 一致する要素が無ければ、設定 OAuth2AndOidcTokenKindRule（属性に乗る口と同じ。無ければ Unknown）。
        /// 部品は、署名と iss を確かめた後のペイロードでこの関数を呼ぶ（AccessToken.Verify の remarks）ので、ここで読む iss は確かめた値である。
        /// </remarks>
        /// <exception cref="InvalidOperationException">ResourceTokenKindRules の形が誤っている</exception>
        private static Func<JObject, AccessTokenVerifyResult.Kinds> KindByIssuer()
        {
            Dictionary<string, Func<JObject, AccessTokenVerifyResult.Kinds>> byIssuer = ResourceController.ReadTokenKindRules();
            Func<JObject, AccessTokenVerifyResult.Kinds> fallback = AccessToken.KindByRule();

            return jobj =>
            {
                JToken iss = jobj == null ? null : jobj[OAuth2AndOIDCConst.iss];
                Func<JObject, AccessTokenVerifyResult.Kinds> kindOf;
                if (iss != null && iss.Type == JTokenType.String && byIssuer.TryGetValue((string)iss, out kindOf))
                {
                    return kindOf(jobj);
                }
                return fallback == null ? AccessTokenVerifyResult.Kinds.Unknown : fallback(jobj);
            };
        }

        /// <summary>設定 ResourceTokenKindRules（iss ごとの、トークンの種類の見分け方）を読む（#866）</summary>
        /// <returns>iss → 種類を見分ける関数（設定が無ければ空）</returns>
        /// <remarks>
        /// 形は、要素ごとに issuer と rule を持つ配列（appsettings.json の remarks）。
        /// **形が誤っていれば、設定の誤り**とする（issuer・rule が無い、issuer が重なる、rule が AccessToken.KindByRule の形でない）。
        /// 見分けないまま通すと、クライアントだけのトークンを利用者として扱いうる（RFC 9700 4.15.1）。
        /// </remarks>
        /// <exception cref="InvalidOperationException">形が誤っている</exception>
        private static Dictionary<string, Func<JObject, AccessTokenVerifyResult.Kinds>> ReadTokenKindRules()
        {
            Dictionary<string, Func<JObject, AccessTokenVerifyResult.Kinds>> byIssuer =
                new Dictionary<string, Func<JObject, AccessTokenVerifyResult.Kinds>>(StringComparer.Ordinal);

            IConfigurationSection section = GetConfigParameter.GetAnyConfigSection("appSettings:ResourceTokenKindRules");
            if (!section.GetChildren().Any())
            {
                if (!string.IsNullOrWhiteSpace(section.Value))
                {
                    throw new InvalidOperationException("ResourceTokenKindRules must be an array of { issuer, rule }.");
                }
                return byIssuer;
            }

            foreach (IConfigurationSection item in section.GetChildren())
            {
                string issuer = item["issuer"];
                string rule = item["rule"];
                if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(rule) ||
                    item.GetChildren().Any(x => x.Key != "issuer" && x.Key != "rule"))
                {
                    throw new InvalidOperationException("Each ResourceTokenKindRules item must have only issuer and rule.");
                }
                if (byIssuer.ContainsKey(issuer))
                {
                    throw new InvalidOperationException("ResourceTokenKindRules must not contain the same issuer twice.");
                }

                try
                {
                    byIssuer[issuer] = AccessToken.KindByRule(rule);
                }
                catch (ArgumentException ex)
                {
                    throw new InvalidOperationException("ResourceTokenKindRules has an invalid rule: " + ex.Message, ex);
                }
            }

            return byIssuer;
        }

        /// <summary>トークンのヘッダの kid で、jwks_uri から検証鍵を選ぶ</summary>
        /// <param name="token">アクセス トークン（素の JWS）</param>
        /// <returns>検証鍵（選べなければ null）</returns>
        /// <remarks>
        /// **alg は RS256・ES256 だけを受ける**（この資源サーバの決め。IdP（MPAS のスタブ・Keycloak）が使う alg）。
        /// JWK は RemoteJwkSetStore.GetJwkAsync(kid) が、設定 SpRp_JwkSetUri から引く（知らない kid なら取り直す。取り直しの下限は 1 分）。
        /// JwsFactory.CreateFromJwk は、JWK の鍵の種類が alg と合わない・RSA が 2048 ビットより短いときに null を返す（#816）。
        /// </remarks>
        private static async Task<JWS> SelectVerificationKeyAsync(string token)
        {
            string alg = JwtReader.TryReadAlg(token);
            if (alg != JwtConst.RS256 && alg != JwtConst.ES256)
            {
                return null;
            }

            string kid = JwtReader.TryReadKid(token);
            if (string.IsNullOrEmpty(kid))
            {
                return null;
            }

            JObject jwk = await RemoteJwkSetStore.GetJwkAsync(kid);
            return jwk == null ? null : JwsFactory.CreateFromJwk(alg, jwk);
        }
    }
}
