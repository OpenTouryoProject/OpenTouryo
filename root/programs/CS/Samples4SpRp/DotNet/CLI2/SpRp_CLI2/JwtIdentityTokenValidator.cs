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
//* クラス名        ：JwtIdentityTokenValidator
//* クラス日本語名  ：id_token の検証器（Microsoft.IdentityModel.JsonWebTokens）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/09  玄人 幸道         新規作成（#762）
//**********************************************************************************

using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using Duende.IdentityModel.OidcClient;
using Duende.IdentityModel.OidcClient.Results;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace SpRp_CLI2
{
    /// <summary>
    /// id_token の署名・iss・aud・有効期限を確かめる（#762）。
    /// </summary>
    /// <remarks>
    /// **Duende.IdentityModel.OidcClient（7.x）は、id_token の検証器を持たない**（IIdentityTokenValidator を利用者が渡す。渡さないと例外）。
    /// ここでは Microsoft の JsonWebTokenHandler（MIT）で実装する（Open棟梁 の部品は使わない）。
    /// 鍵は、ライブラリが Discovery の jwks_uri から読んだもの（ProviderInformation.KeySet）を使う。
    /// nonce・at_hash・c_hash は、ライブラリが、この結果を受けてから確かめる。
    /// </remarks>
    public sealed class JwtIdentityTokenValidator : IIdentityTokenValidator
    {
        /// <inheritdoc />
        public async Task<IdentityTokenValidationResult> ValidateAsync(string identityToken, OidcClientOptions options, CancellationToken cancellationToken = default)
        {
            // Duende の JsonWebKey を、Microsoft の JsonWebKey へ写す（どちらも RFC 7517 の JSON）
            List<SecurityKey> keys = options.ProviderInformation.KeySet.Keys
                .Select(k => (SecurityKey)new Microsoft.IdentityModel.Tokens.JsonWebKey(JsonSerializer.Serialize(k)))
                .ToList();

            TokenValidationParameters parameters = new TokenValidationParameters
            {
                ValidIssuer = options.ProviderInformation.IssuerName,
                ValidateIssuer = options.Policy.ValidateTokenIssuerName,
                ValidAudience = options.ClientId,
                IssuerSigningKeys = keys,
                RequireSignedTokens = options.Policy.RequireIdentityTokenSignature,
                ClockSkew = options.ClockSkew,
                // **alg は、ライブラリの方針の一覧に限る**（none などを受けない）
                ValidAlgorithms = options.Policy.ValidSignatureAlgorithms,
                // クレームの名前を読み替えない（sub は sub のまま）
                NameClaimType = "name",
                RoleClaimType = "role",
            };

            TokenValidationResult result = await new JsonWebTokenHandler { MapInboundClaims = false }.ValidateTokenAsync(identityToken, parameters);
            if (!result.IsValid)
            {
                return new IdentityTokenValidationResult { Error = "invalid_id_token", ErrorDescription = result.Exception?.Message };
            }

            JsonWebToken jwt = (JsonWebToken)result.SecurityToken;
            return new IdentityTokenValidationResult
            {
                User = new ClaimsPrincipal(result.ClaimsIdentity),
                SignatureAlgorithm = jwt.Alg,
            };
        }
    }
}
