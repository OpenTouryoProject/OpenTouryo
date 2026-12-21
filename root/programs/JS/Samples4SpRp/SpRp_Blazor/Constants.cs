namespace SpRp_Blazor;

/// <summary>接続先とクライアント（#649）</summary>
/// <remarks>
/// IdP は MPAS のスタブ、クライアントは MPAS の雛形の SPA_Application（Samples4SpRp/README.md の 3 節）。
/// **戻り先（RedirectUri）は、雛形の redirect_uri_code と 1 文字も違ってはならない。**
/// React 版と同じ戻り先なので、**5173 で動かす**（Properties/launchSettings.json）。同時には動かさない。
/// **IdP は、ビルドの環境名で Keycloak に替えられる**（#752。wwwroot/appsettings.KCK.json の SpRp 節。Program.cs が Configure で読む）。
/// .NET 10 の Blazor WebAssembly は、環境名をビルドで決める（-p:WasmApplicationEnvironmentName=KCK。E2E の Spa2E2E.ps1 -Idp KCK）。
/// Keycloak は口の URL の形が MPAS と違う（/protocol/openid-connect/auth など）ので、口ごとに替える。
/// </remarks>
public static class Constants
{
    /// <summary>このアプリのルート</summary>
    public const string FrontendHostRootUrl = "http://localhost:5173";

    /// <summary>IdP（MPAS のスタブ）のルート（設定に SpRp:Issuer が無いときの issuer）</summary>
    public const string AuthServerRootUrl = "https://localhost:44310";

    /// <summary>client_id（雛形の SPA_Application）</summary>
    public const string ClientId = "f374a155909d486a9234693c34e94479";

    /// <summary>client_id（Hybrid : code id_token。#668）</summary>
    /// <remarks>
    /// **別のクライアント SPA_Hybrid**（秘密なし）。MPAS は Hybrid の戻り先を redirect_uri_token から引き、
    /// 雛形の SPA_Application はそこが空のため。登録は Samples4SpRp/container/Stub/Samples4SpRp.stub.json（StubCompose.ps1 が既定で渡す）。
    /// </remarks>
    public const string HybridClientId = "2ee77c67c8624f39a423c9b6c319c106";

    /// <summary>求める scope</summary>
    public const string Scope = "openid profile email";

    /// <summary>戻り先</summary>
    public const string RedirectUri = FrontendHostRootUrl + "/RedirectEndpoint";

    /// <summary>期待する issuer（設定の SpRp:Issuer。#752）</summary>
    public static string Issuer { get; private set; } = AuthServerRootUrl;

    /// <summary>認可エンドポイント（設定の SpRp:AuthRequestUrl。#752）</summary>
    public static string AuthRequestUrl { get; private set; } = AuthServerRootUrl + "/authorize";

    /// <summary>トークン エンドポイント（設定の SpRp:TokenRequestUrl。#752）</summary>
    public static string TokenRequestUrl { get; private set; } = AuthServerRootUrl + "/token";

    /// <summary>UserInfo エンドポイント（設定の SpRp:UserInfoRequestUrl。#752）</summary>
    public static string UserInfoRequestUrl { get; private set; } = AuthServerRootUrl + "/userinfo";

    /// <summary>ログアウト（RP-Initiated Logout）の口（設定の SpRp:EndSessionRequestUrl。#843）</summary>
    public static string EndSessionRequestUrl { get; private set; } = AuthServerRootUrl + "/end_session";

    /// <summary>ログアウトの後の戻り先（IdP の SPA_Application・SPA_Hybrid に登録したもの。#843）</summary>
    public const string PostLogoutRedirectUri = FrontendHostRootUrl + "/";

    /// <summary>Discovery（Hybrid の id_token の署名を確かめる鍵は、ここの jwks_uri から引く。#668）</summary>
    /// <remarks>issuer ＋ /.well-known/openid-configuration（OpenID Connect Discovery 1.0 §4。IdP によらない）</remarks>
    public static string DiscoveryUrl => Issuer + "/.well-known/openid-configuration";

    /// <summary>リソース サーバ（Samples4NetCore/Backend/ASPNETWebService）。アクセス トークンを Bearer で送る</summary>
    public const string ResourcesServerRootUrl = "https://localhost:44335";

    /// <summary>Bearer の検証の結果（Claims）を返す口</summary>
    public const string ClaimsUrl = ResourcesServerRootUrl + "/api/json/claims";

    /// <summary>IdP の設定（SpRp 節）を読む（#752）。無いキーは、スタブの値のまま</summary>
    /// <param name="configuration">アプリの設定（wwwroot/appsettings.{環境名}.json）</param>
    public static void Configure(IConfiguration configuration)
    {
        Issuer = configuration["SpRp:Issuer"] ?? Issuer;
        AuthRequestUrl = configuration["SpRp:AuthRequestUrl"] ?? AuthRequestUrl;
        TokenRequestUrl = configuration["SpRp:TokenRequestUrl"] ?? TokenRequestUrl;
        UserInfoRequestUrl = configuration["SpRp:UserInfoRequestUrl"] ?? UserInfoRequestUrl;
        EndSessionRequestUrl = configuration["SpRp:EndSessionRequestUrl"] ?? EndSessionRequestUrl;
    }
}
