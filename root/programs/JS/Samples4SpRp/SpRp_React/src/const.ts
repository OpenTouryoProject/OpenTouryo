// ---------------------------------------------------------------
// 接続先とクライアント（#649）
//   IdP は MPAS のスタブ、クライアントは MPAS の雛形の SPA_Application（Samples4SpRp/README.md の 3 節）。
//   **戻り先（RedirectUri）は、雛形の redirect_uri_code と 1 文字も違ってはならない。**
//   Vite の既定のポート（5173）で動かす。
//
//   **Hybrid（code id_token）は、別のクライアント SPA_Hybrid で送る**（#668）。
//   MPAS は Hybrid の戻り先を redirect_uri_token から引き、雛形の SPA_Application はそこが空のため。
//   登録は Samples4SpRp/container/Stub/Samples4SpRp.stub.json（StubCompose.ps1 が既定で渡す）。
//
//   **IdP は、ビルドの mode で Keycloak に替えられる**（#752。npm run build -- --mode kck で .env.kck を読む）。
//   Keycloak は口の URL の形が MPAS と違う（/protocol/openid-connect/auth など）ので、口ごとに替える。
//   Discovery は issuer ＋ /.well-known/openid-configuration（OpenID Connect Discovery 1.0 §4。IdP によらない）。
//   クライアントは、Keycloak の realm（container/KCK/realm/sprp-realm.json）にも同じ client_id で登録してある。
// ---------------------------------------------------------------

const env = import.meta.env;

export const FrontendHostRootUrl = 'http://localhost:5173';
export const AuthServerRootUrl: string = env.VITE_SPRP_ISSUER || 'https://localhost:44310';

// リソース サーバ（Samples4NetCore/Backend/ASPNETWebService）。アクセス トークンを Bearer で送る
export const ResourcesServerRootUrl = 'https://localhost:44335';

const constants = Object.freeze({
    ClientId: 'f374a155909d486a9234693c34e94479',
    HybridClientId: '2ee77c67c8624f39a423c9b6c319c106',
    Scope: 'openid profile email',
    FrontendHostRootUrl,
    RedirectUri: `${FrontendHostRootUrl}/RedirectEndpoint`,
    Issuer: AuthServerRootUrl,
    AuthRequestUrl: (env.VITE_SPRP_AUTHORIZE || `${AuthServerRootUrl}/authorize`) as string,
    TokenRequestUrl: (env.VITE_SPRP_TOKEN || `${AuthServerRootUrl}/token`) as string,
    UserInfoRequestUrl: (env.VITE_SPRP_USERINFO || `${AuthServerRootUrl}/userinfo`) as string,
    // ログアウト（RP-Initiated Logout。#843）。戻り先は、IdP の SPA_Application・SPA_Hybrid に登録したもの
    EndSessionRequestUrl: (env.VITE_SPRP_END_SESSION || `${AuthServerRootUrl}/end_session`) as string,
    PostLogoutRedirectUri: `${FrontendHostRootUrl}/`,
    // Hybrid の id_token（フロント チャネル）の署名を確かめる鍵は、Discovery の jwks_uri から引く
    DiscoveryUrl: `${AuthServerRootUrl}/.well-known/openid-configuration`,
    ResourcesServerRootUrl,
    ClaimsUrl: `${ResourcesServerRootUrl}/api/json/claims`,
} as const);

export default constants;
