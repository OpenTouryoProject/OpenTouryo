// Apache License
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

// ---------------------------------------------------------------
// SpRp_React2 の OIDC（#762）
//
// **Open棟梁 の部品（src/touryo）を使わず、oidc-client-ts（Apache-2.0）で、MPAS にサインインする。**
// MPAS も Open棟梁 の部品を使っているので、同じ部品どうしでは仕様の読み違いを共有しうる。別の実装を相手にして、相互運用を確かめる。
//
// **ライブラリの既定のまま通すことを先に確かめる。** 既定から変えたものは、ここに理由を書く（Samples4SpRp/README.md 4.4 節にも）。
//   - 認可コード ＋ PKCE（S256）は既定。応答は query（既定）。状態（state・code_verifier）は sessionStorage（既定）
//   - ライブラリが確かめるのは、state・id_token の nonce と sub の有無・UserInfo の sub の照合（#762 の ph6 でソースを読んで確かめた）。
//     **id_token の署名・iss・aud・exp は確かめない**（デコードするだけ。トークン エンドポイントから TLS で直に受けるので、
//     署名の検証は省いてよい（OIDC Core 3.1.3.7 の 6）が、iss・aud・exp は省けない（同 2・3・9）。Samples4SpRp/README.md 4.4 節）
//   - 変えたもの：loadUserInfo（既定は false。UserInfo を引いて、クレームに足すため、true にする）
//                 automaticSilentRenew（既定は true。E2E で更新を明示して確かめるため、false にする）
// ---------------------------------------------------------------

import { UserManager, WebStorageStateStore, type UserManagerSettings } from 'oidc-client-ts';

/**
 * IdP（既定は MPAS のスタブ）。
 * **ビルドの mode で差し替える**（`npm run build -- --mode kck` で、.env.kck の VITE_SPRP_AUTHORITY（Keycloak）を使う。E2E の Spa2E2E.ps1 -Idp KCK）
 */
export const Authority: string = import.meta.env.VITE_SPRP_AUTHORITY || 'https://localhost:44310';

/** このアプリの URL（IdP に登録した戻り先の頭と同じ） */
export const AppRootUrl = 'http://localhost:5177';

/** リソース サーバ（CS/Samples4NetCore/Backend/ASPNETWebService）の、Bearer を見る口 */
export const ClaimsUrl = 'https://localhost:44335/api/json/claims';

const settings: UserManagerSettings = {
  authority: Authority,
  // **IdP の登録（Samples4SpRp/container/Stub/Samples4SpRp.stub.json の SpRp_React2）と、1 文字も違ってはならない**
  client_id: '82380c378ee848f49fbec812a8e068aa',
  redirect_uri: `${AppRootUrl}/callback`,
  post_logout_redirect_uri: `${AppRootUrl}/`,
  response_type: 'code',
  scope: 'openid profile email',
  loadUserInfo: true,
  automaticSilentRenew: false,
  // 利用者（トークン）も、既定と同じ sessionStorage に置く（タブを閉じると消える）
  userStore: new WebStorageStateStore({ store: window.sessionStorage }),
};

/** UserManager（1 つを使い回す） */
export const userManager = new UserManager(settings);
