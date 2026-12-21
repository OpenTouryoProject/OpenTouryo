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
//* クラス日本語名  ：部品（AccessToken.VerifyForResource）を直に使って、Bearer を確かめる資源サーバの例
//*
//* 作成日時        ：－
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/21  玄人 幸道         新規作成（#846）
//**********************************************************************************

using System;
using System.Linq;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Mvc;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;

using Touryo.Infrastructure.Framework.Authentication;
using Touryo.Infrastructure.Public.Security.Jwt;
using Touryo.Infrastructure.Public.Util;

namespace ASPNETWebService.Controllers
{
    /// <summary>
    /// 部品（AccessToken.VerifyForResource）を直に使って、Bearer を確かめる資源サーバの例（#846）。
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
    /// | トークンの種類（利用者か、クライアントだけか） | **設定 SpRp_TokenKindRule で見分け、利用者として扱うのは Kind が User のときだけ** | 見分けない（sub を UserName にする） |
    ///
    /// **期待する値は、属性に乗る口と同じ設定から読み、引数で渡す**：iss は SpRp_Issuer、aud は OAuth2AndOidcClientIDs、
    /// typ（at+jwt）を確かめるかは OAuth2AndOidcRequireAtJwt（VerifyForResource の既定は確かめる）。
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

            // 2. 検証鍵を選ぶ：ヘッダの alg と kid を読み、jwks_uri（SpRp_JwkSetUri）から kid の JWK を引く。
            //    **受ける alg は、この資源サーバが決めた非対称の alg だけ**（none・HS* を受けない。RFC 8725 3.1）。
            //    **ヘッダは、まだ署名で確かめていない。** ここで読んだ値は鍵を選ぶのにだけ使い、確かめは VerifyForResource に任せる
            JWS jws = await ResourceController.SelectVerificationKeyAsync(token);
            if (jws == null)
            {
                return this.InvalidToken("NoVerificationKey");
            }

            // 3. 部品で確かめる（typ・署名・iss・exp・nbf・aud の順。VerifyForResource の remarks）
            AccessTokenVerifyResult result = AccessToken.VerifyForResource(
                token, jws,
                CmnClientParams.Isser,
                (OAuth2AndOIDCParams.ClientIDs ?? new System.Collections.Generic.List<string>()).ToArray(),
                ResourceController.CreateKindClassifier(GetConfigParameter.GetConfigValue("SpRp_TokenKindRule")),
                null,
                OAuth2AndOIDCParams.RequireAtJwt);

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

        /// <summary>設定 SpRp_TokenKindRule から、トークンの種類を見分ける関数を作る</summary>
        /// <param name="rule">
        /// "BooleanClaim:&lt;クレーム&gt;"：クレームが JSON の true なら Client（部品の AccessToken.KindByBooleanClaim。MPAS は urn:mpas:client_token）。
        /// "PresenceClaim:&lt;クレーム&gt;"：クレームが在れば Client、無ければ User（この例が作る関数。Keycloak は client credentials のトークンに client_id を書く）。
        /// 空・ほかの形なら null（種類は Unknown。利用者としては扱わない）
        /// </param>
        /// <returns>VerifyForResource の classifyKind に渡す関数</returns>
        /// <remarks>
        /// **見分け方は、認可サーバの約束で決める**（部品は sub から推測しない。RFC 9700 4.15.1）。
        /// 「無ければ User」は、認可サーバが、クライアントだけのトークンに必ずそのクレームを書くという約束に依る。
        /// </remarks>
        private static Func<JObject, AccessTokenVerifyResult.Kinds> CreateKindClassifier(string rule)
        {
            if (string.IsNullOrEmpty(rule))
            {
                return null;
            }

            int i = rule.IndexOf(':');
            if (i <= 0 || i == rule.Length - 1)
            {
                return null;
            }

            string kind = rule.Substring(0, i);
            string claim = rule.Substring(i + 1);

            if (kind == "BooleanClaim")
            {
                return AccessToken.KindByBooleanClaim(claim);
            }

            if (kind == "PresenceClaim")
            {
                return jobj => jobj != null && jobj[claim] != null
                    ? AccessTokenVerifyResult.Kinds.Client
                    : AccessTokenVerifyResult.Kinds.User;
            }

            return null;
        }
    }
}
