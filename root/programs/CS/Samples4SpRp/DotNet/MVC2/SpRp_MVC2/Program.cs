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
//* クラス名        ：Program
//* クラス日本語名  ：SpRp サンプル（MVC2）の起動。ASP.NET Core の OIDC の構成
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/09  玄人 幸道         新規作成（#762）
//*  2026/12/09  玄人 幸道         client_assertion の kid の説明を直した（Keycloak は kid で鍵を選ぶ。#762）
//**********************************************************************************

using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace SpRp_MVC2
{
    /// <summary>起動</summary>
    /// <remarks>
    /// **Open棟梁 の部品を使わず、ASP.NET Core の OIDC（Microsoft.AspNetCore.Authentication.OpenIdConnect）で、MPAS にサインインする**（#762）。
    ///
    /// **ライブラリの既定のまま通すことを先に確かめる。** 既定から変えたものは、ここに理由を書く（README の 4.3 節にも）。
    ///   - 認可コード ＋ PKCE（UsePkce の既定は true）、応答は form_post（ResponseMode の既定）
    ///   - **PAR**（RFC 9126）：.NET 9 以降の既定は UseIfAvailable で、MPAS の Discovery に PAR の口があるので、PAR を使う。
    ///     PAR を止めた版のスキーム（oidc-nopar）も置き、認可要求に PKCE が載る形も確かめる
    ///   - id_token の検証（iss・aud・nonce・署名・有効期限）は、ライブラリの既定
    ///   - 変えたもの：GetClaimsFromUserInfoEndpoint（既定は false。UserInfo の sub の一致を確かめるため、true にする）、
    ///                 SaveTokens（既定は false。トークンを画面に出し、refresh_token を使うため、true にする）、
    ///                 MapInboundClaims（既定は true。sub などを WS-Fed の長い名前に読み替えないよう、false にする）
    ///
    /// **待ち受けは appsettings.json の Kestrel の節**（https://localhost:44337）。戻り先は IdP に登録した値と 1 文字も違ってはならない。
    /// </remarks>
    public class Program
    {
        /// <summary>client_secret で認証するスキーム</summary>
        public const string OidcScheme = "oidc";

        /// <summary>private_key_jwt で認証するスキーム</summary>
        public const string OidcPrivateKeyJwtScheme = "oidc-pkjwt";

        /// <summary>client_secret で認証し、PAR を使わないスキーム</summary>
        public const string OidcNoParScheme = "oidc-nopar";

        /// <summary>サインインしたスキームを控える、AuthenticationProperties の項目名</summary>
        public const string SchemeItemKey = "sprp.scheme";

        /// <summary>Main</summary>
        /// <param name="args">引数</param>
        public static void Main(string[] args)
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            IConfiguration config = builder.Configuration;

            builder.Services.AddControllersWithViews();

            // SAML2（ITfoxtec）。IdP のメタデータは、初めて使うときに読む（Saml2Settings）
            builder.Services.AddHttpClient();
            builder.Services.AddSingleton<SpRp_MVC2.Saml2.Saml2Settings>();

            builder.Services
                .AddAuthentication(options =>
                {
                    options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                })
                .AddCookie(options =>
                {
                    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                    options.LoginPath = "/";
                })
                .AddOpenIdConnect(OidcScheme, "OIDC（client_secret）", options =>
                {
                    Program.ConfigureCommon(options, config, config.GetSection("SpRp:Oidc"));
                    options.ClientSecret = config["SpRp:Oidc:ClientSecret"];
                })
                .AddOpenIdConnect(OidcPrivateKeyJwtScheme, "OIDC（private_key_jwt）", options =>
                {
                    IConfigurationSection section = config.GetSection("SpRp:OidcPrivateKeyJwt");
                    Program.ConfigureCommon(options, config, section);

                    // **ASP.NET Core の OIDC は private_key_jwt を持たない。** トークン要求の直前に client_assertion を足す（RFC 7523 2.2）。
                    //   client_secret は設定しない（設定すると、client_secret_post も一緒に送られる）。
                    X509Certificate2 cert = X509CertificateLoader.LoadPkcs12FromFile(
                        section["RsaPfxFilePath"], section["RsaPfxPassword"],
                        X509KeyStorageFlags.EphemeralKeySet);
                    //   **aud は issuer**（RFC 7523 3 の「認可サーバを示す値」。MPAS は、トークン エンドポイントでは issuer とその URL、
                    //   PAR の口では issuer とその URL を受ける。どちらにも通る issuer にする）。
                    //   **PAR の要求にも付ける。** .NET 9 以降は、Discovery に PAR の口があれば既定で PAR を使い（PushedAuthorizationBehavior.UseIfAvailable）、
                    //   PAR の要求もクライアント認証が要る（RFC 9126 2.1）。
                    //   **aud には Authority（＝ issuer）を使う。** PAR の要求のときは、context.Options.Configuration がまだ null である。
                    options.Events.OnPushAuthorization = context =>
                    {
                        context.ProtocolMessage.ClientAssertionType = OidcConstants.ClientAssertionTypeJwtBearer;
                        context.ProtocolMessage.ClientAssertion = Program.CreateClientAssertion(
                            context.Options.ClientId, context.Options.Authority.TrimEnd('/'), cert);
                        context.HandleClientAuthentication();
                        return Task.CompletedTask;
                    };
                    options.Events.OnAuthorizationCodeReceived = context =>
                    {
                        context.TokenEndpointRequest.ClientAssertionType = OidcConstants.ClientAssertionTypeJwtBearer;
                        context.TokenEndpointRequest.ClientAssertion = Program.CreateClientAssertion(
                            context.Options.ClientId, context.Options.Authority.TrimEnd('/'), cert);
                        return Task.CompletedTask;
                    };
                })
                .AddOpenIdConnect(OidcNoParScheme, "OIDC（client_secret、PAR を使わない）", options =>
                {
                    // **PAR を止めた版**（PushedAuthorizationBehavior.Disable）。認可要求に PKCE（code_challenge）がそのまま載る形も確かめる。
                    //   クライアントの登録は oidc と同じ（戻り先だけが違う。IdP には両方を登録してある）
                    Program.ConfigureCommon(options, config, config.GetSection("SpRp:Oidc"));
                    options.ClientSecret = config["SpRp:Oidc:ClientSecret"];
                    options.CallbackPath = config["SpRp:Oidc:NoParCallbackPath"];
                    options.SignedOutCallbackPath = config["SpRp:Oidc:NoParSignedOutCallbackPath"];
                    options.PushedAuthorizationBehavior = PushedAuthorizationBehavior.Disable;
                });

            WebApplication app = builder.Build();

            app.UseStaticFiles();
            app.UseRouting();
            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}");

            app.Run();
        }

        /// <summary>2 つのスキームに共通の設定</summary>
        /// <param name="options">OpenIdConnectOptions</param>
        /// <param name="config">構成</param>
        /// <param name="section">スキームの節</param>
        private static void ConfigureCommon(OpenIdConnectOptions options, IConfiguration config, IConfigurationSection section)
        {
            options.Authority = config["SpRp:Authority"];
            options.ClientId = section["ClientId"];
            options.CallbackPath = section["CallbackPath"];
            options.SignedOutCallbackPath = section["SignedOutCallbackPath"];

            options.ResponseType = OpenIdConnectResponseType.Code;
            options.Scope.Clear();
            foreach (string s in (config["SpRp:Scope"] ?? "openid").Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                options.Scope.Add(s);
            }

            options.GetClaimsFromUserInfoEndpoint = true;
            options.SaveTokens = true;
            options.MapInboundClaims = false;
            options.TokenValidationParameters.NameClaimType = "sub";

            // どのスキームでサインインしたかを、Cookie の中に控える（ログアウトで、同じスキームの end_session へ行く）
            options.Events.OnTicketReceived = context =>
            {
                context.Properties.Items[Program.SchemeItemKey] = context.Scheme.Name;
                return Task.CompletedTask;
            };

            // 失敗（IdP のエラー・検証の失敗）は、理由を画面に出す（E2E が理由を読む）
            options.Events.OnRemoteFailure = context =>
            {
                context.Response.Redirect("/Home/Error?message=" +
                    Uri.EscapeDataString(context.Failure?.GetBaseException().Message ?? "(unknown)"));
                context.HandleResponse();
                return Task.CompletedTask;
            };
        }

        /// <summary>private_key_jwt の client_assertion を作る（RFC 7523 3）</summary>
        /// <param name="clientId">client_id（iss・sub）</param>
        /// <param name="audience">認可サーバ（aud。issuer）</param>
        /// <param name="cert">署名鍵を持つ証明書</param>
        /// <returns>JWT</returns>
        /// <remarks>
        /// kid は、公開鍵の JWK Thumbprint（RFC 7638）。**Keycloak は kid で鍵を選ぶ**ので、realm（container/KCK/realm/sprp-realm.json）の JWK の kid はこの値にした。
        /// スタブ（MPAS）の登録の JWK の kid（EsH_…。SpRp_MVC と同じ）は RFC 7638 の値ではないが、MPAS は kid が違っても受けた（#762 の ph8）。
        /// </remarks>
        public static string CreateClientAssertion(string clientId, string audience, X509Certificate2 cert)
        {
            RSA rsa = cert.GetRSAPrivateKey();
            RsaSecurityKey key = new RsaSecurityKey(rsa);
            JsonWebKey jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(cert.GetRSAPublicKey()));
            key.KeyId = Base64UrlEncoder.Encode(jwk.ComputeJwkThumbprint());

            DateTime now = DateTime.UtcNow;
            SecurityTokenDescriptor descriptor = new SecurityTokenDescriptor
            {
                Issuer = clientId,
                Audience = audience,
                Subject = new ClaimsIdentity(new[] { new Claim("sub", clientId) }),
                Claims = new Dictionary<string, object> { { "jti", Guid.NewGuid().ToString("N") } },
                IssuedAt = now,
                NotBefore = now,
                Expires = now.AddMinutes(1),
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.RsaSha256),
            };
            return new JsonWebTokenHandler().CreateToken(descriptor);
        }
    }

    /// <summary>OAuth 2.0 の定数（このサンプルで使うものだけ）</summary>
    internal static class OidcConstants
    {
        /// <summary>private_key_jwt の client_assertion_type（RFC 7523 2.2）</summary>
        public const string ClientAssertionTypeJwtBearer = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer";
    }
}
