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
//* クラス日本語名  ：SpRp サンプル（CLI2）。Open棟梁 の部品を使わない CLI（Duende.IdentityModel.OidcClient）
//*
//* 作成者          ：玄人 幸道
//* 更新履歴        ：
//*
//*  日時        更新者            内容
//*  ----------  ----------------  -------------------------------------------------
//*  2026/12/09  玄人 幸道         新規作成（#762）
//**********************************************************************************

using System;
using System.Linq;
using System.Net.Http;
using System.Security.Claims;
using System.Threading.Tasks;

using Duende.IdentityModel;
using Duende.IdentityModel.Client;
using Duende.IdentityModel.OidcClient;
using Duende.IdentityModel.OidcClient.Results;

namespace SpRp_CLI2
{
    /// <summary>
    /// SpRp サンプル（CLI2）：**Open棟梁 の部品を使わず、Duende.IdentityModel.OidcClient（Apache-2.0）で、MPAS にサインインする**（#762）。
    /// </summary>
    /// <remarks>
    /// MPAS も Open棟梁 の部品を使っているので、同じ部品どうしでは仕様の読み違いを共有しうる。別の実装を相手にして、相互運用を確かめる。
    /// コマンド：
    ///   pkce [--no-browser] [--par] : 認可コード ＋ PKCE（OidcClient）。戻りはループバック（RFC 8252）。
    ///                         **PAR は止めている**（下の CreateOptions）。--par で、ライブラリの既定（Discovery に PAR の口があれば使う）に戻す
    ///   device              : Device Authorization Grant（RFC 8628。OidcClient に無いので、Duende.IdentityModel の要求の部品で組む）
    /// どちらも、id_token を検証し（JwtIdentityTokenValidator）、UserInfo を得る。pkce は、続けて refresh_token で更新する。
    /// 終了コード：0 = 成功、1 = 失敗（理由を NG の行に出す）、2 = 引数の誤り。
    /// 出力の「id_token を検証しました」「OK   UserInfo」の行は、E2E（Samples4SpRp/E2E/CliLoginE2E.ps1）が読む。
    /// </remarks>
    public static class Program
    {
        /// <summary>入口</summary>
        public static async Task<int> Main(string[] args)
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            if (args.Length == 0 || (args[0] != "pkce" && args[0] != "device"))
            {
                Console.Error.WriteLine("使い方：SpRp_CLI2 pkce [--no-browser] [--par] | device");
                return 2;
            }

            Settings settings = Settings.Load();
            Console.WriteLine("IdP : " + settings.Authority + "（client_id " + settings.ClientId + "）");
            try
            {
                return args[0] == "pkce"
                    ? await PkceAsync(settings, !args.Contains("--no-browser"), args.Contains("--par"))
                    : await DeviceAsync(settings);
            }
            catch (Exception ex)
            {
                Console.WriteLine("NG   " + ex.GetType().Name + " : " + ex.Message);
                return 1;
            }
        }

        /// <summary>OidcClient の設定（ライブラリの既定のまま。検証器を渡し、PAR を止める）</summary>
        /// <param name="s">設定</param>
        /// <param name="openBrowser">既定のブラウザで開くか</param>
        /// <param name="par">PAR を使うか（ライブラリの既定は、使う）</param>
        private static OidcClientOptions CreateOptions(Settings s, bool openBrowser, bool par = false)
        {
            return new OidcClientOptions
            {
                Authority = s.Authority,
                ClientId = s.ClientId,
                RedirectUri = s.RedirectUri,
                Scope = s.Scope,
                Browser = new LoopbackBrowser(openBrowser),
                // **既定では検証器が無い**（渡さないと、id_token を受けたところで例外）
                IdentityTokenValidator = new JwtIdentityTokenValidator(),
                // **既定（false）では、Discovery に PAR の口があれば PAR を使う。** MPAS は、秘密を持たないクライアントの PAR の要求を
                //   invalid_client（401）で断る（既知の不適合。RFC 9126 2 はトークン エンドポイントと同じ規則で認証するとし、
                //   MPAS のトークン エンドポイントは秘密なし ＋ PKCE を受ける。MultiPurposeAuthSite#507）。サンプルは PAR を止めて回避する（--par で再現できる）
                DisablePushedAuthorization = !par,
            };
        }

        #region pkce

        private static async Task<int> PkceAsync(Settings s, bool openBrowser, bool par)
        {
            Console.WriteLine("PAR : " + (par ? "使う（ライブラリの既定）" : "使わない（MPAS が、秘密を持たないクライアントの PAR を断るため）"));
            OidcClient client = new OidcClient(CreateOptions(s, openBrowser, par));

            // 認可コード ＋ PKCE（S256）。state・nonce・PKCE・id_token の検証・UserInfo（LoadProfile）は、ライブラリが行う
            LoginResult login = await client.LoginAsync();
            if (login.IsError)
            {
                // state の不一致は「Invalid state.」（E2E の対照が読む）
                Console.WriteLine("NG   ログイン : " + login.Error + (string.IsNullOrEmpty(login.ErrorDescription) ? "" : "（" + login.ErrorDescription + "）"));
                return 1;
            }

            Console.WriteLine("OK   id_token を検証しました（sub " + login.User.FindFirst(JwtClaimTypes.Subject)?.Value + "）");
            string email = login.User.FindFirst(JwtClaimTypes.Email)?.Value;
            if (string.IsNullOrEmpty(email))
            {
                Console.WriteLine("NG   UserInfo に email が無い");
                return 1;
            }
            Console.WriteLine("OK   UserInfo（email " + email + "）");
            Console.WriteLine("     access_token " + (string.IsNullOrEmpty(login.AccessToken) ? "なし" : "あり")
                + "、refresh_token " + (string.IsNullOrEmpty(login.RefreshToken) ? "なし" : "あり"));

            // **refresh_token で更新する**（秘密を持たないクライアント。RFC 6749 6 は認証を求めない）
            if (!string.IsNullOrEmpty(login.RefreshToken))
            {
                RefreshTokenResult refresh = await client.RefreshTokenAsync(login.RefreshToken);
                if (refresh.IsError)
                {
                    // **既知の不適合**：MPAS は refresh_token のグラントにクライアント認証を求める（MultiPurposeAuthSite#506）。
                    //   終了コードには数えない（E2E が、この行で、直ったかを見る）
                    Console.WriteLine("KNOWN refresh_token の更新を MPAS が断った（" + refresh.Error + "。MultiPurposeAuthSite#506）");
                }
                else
                {
                    Console.WriteLine("OK   refresh_token で更新しました");
                }
            }
            return 0;
        }

        #endregion

        #region device

        private static async Task<int> DeviceAsync(Settings s)
        {
            using HttpClient http = new HttpClient();
            DiscoveryDocumentResponse disco = await http.GetDiscoveryDocumentAsync(s.Authority);
            if (disco.IsError) { Console.WriteLine("NG   Discovery : " + disco.Error); return 1; }

            // 1. デバイス認可要求（RFC 8628 3.1）
            DeviceAuthorizationResponse auth = await http.RequestDeviceAuthorizationAsync(new DeviceAuthorizationRequest
            {
                Address = disco.DeviceAuthorizationEndpoint,
                ClientId = s.ClientId,
                Scope = s.Scope,
            });
            if (auth.IsError) { Console.WriteLine("NG   デバイス認可要求 : " + auth.Error); return 1; }

            Console.WriteLine("別の端末のブラウザで開いてください : " + auth.VerificationUriComplete);
            Console.WriteLine("（または " + auth.VerificationUri + " で、コード " + auth.UserCode + " を入れる）");

            // 2. トークン要求をポーリングする（RFC 8628 3.4・3.5）
            int interval = auth.Interval > 0 ? auth.Interval : 5;
            DateTime until = DateTime.UtcNow.AddSeconds(auth.ExpiresIn ?? 300);
            TokenResponse token;
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(interval));
                token = await http.RequestDeviceTokenAsync(new DeviceTokenRequest
                {
                    Address = disco.TokenEndpoint,
                    ClientId = s.ClientId,
                    DeviceCode = auth.DeviceCode,
                });
                if (!token.IsError) { break; }
                if (token.Error == OidcConstants.TokenErrors.AuthorizationPending) { continue; }
                if (token.Error == OidcConstants.TokenErrors.SlowDown) { interval += 5; continue; }
                // access_denied（拒否）・expired_token など（E2E の対照が読む）
                Console.WriteLine("NG   トークン要求 : " + token.Error);
                return 1;
            }
            if (DateTime.UtcNow > until) { Console.WriteLine("NG   トークン要求 : expired_token"); return 1; }

            // 3. id_token を検証する（OidcClient と同じ検証器。鍵は Discovery の jwks_uri）
            OidcClientOptions options = CreateOptions(s, false);
            options.ProviderInformation = new ProviderInformation
            {
                IssuerName = disco.Issuer,
                KeySet = disco.KeySet,
                TokenEndpoint = disco.TokenEndpoint,
                AuthorizeEndpoint = disco.AuthorizeEndpoint,
                UserInfoEndpoint = disco.UserInfoEndpoint,
            };
            IdentityTokenValidationResult id = await options.IdentityTokenValidator.ValidateAsync(token.IdentityToken, options);
            if (id.IsError) { Console.WriteLine("NG   id_token : " + id.Error + "（" + id.ErrorDescription + "）"); return 1; }
            string sub = id.User.FindFirst(JwtClaimTypes.Subject)?.Value;
            Console.WriteLine("OK   id_token を検証しました（sub " + sub + "）");

            // 4. UserInfo（sub が id_token と一致すること。OIDC Core 5.3.2）
            UserInfoResponse userInfo = await http.GetUserInfoAsync(new UserInfoRequest { Address = disco.UserInfoEndpoint, Token = token.AccessToken });
            if (userInfo.IsError) { Console.WriteLine("NG   UserInfo : " + userInfo.Error); return 1; }
            if (userInfo.Claims.FirstOrDefault(c => c.Type == JwtClaimTypes.Subject)?.Value != sub) { Console.WriteLine("NG   UserInfo の sub が id_token と違う"); return 1; }
            Console.WriteLine("OK   UserInfo（email " + userInfo.Claims.FirstOrDefault(c => c.Type == JwtClaimTypes.Email)?.Value + "）");
            return 0;
        }

        #endregion
    }
}
