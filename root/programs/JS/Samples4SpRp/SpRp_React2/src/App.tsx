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
// SpRp_React2 の画面（#762）
//   /          : サインイン・結果（クレーム・トークン）・更新・リソース サーバの呼び出し・ログアウト
//   /callback  : 認可応答の戻り先（signinRedirectCallback。終わったら / へ）
// E2E（Samples4SpRp/E2E/Spa2E2E.ps1）は、data-testid の要素を読む。
//   **目印の名前は、Open棟梁 の形の SPA（SpRp_React）と揃える**（callapi・access-token-hash。#843）。
//   リソース サーバの呼び出しは、サインインの前（トークン無しの対照）にも出す（#843）。
// ---------------------------------------------------------------

import { useCallback, useEffect, useState } from 'react';
import type { User } from 'oidc-client-ts';
import { ClaimsUrl, userManager } from './oidc';

/** 失敗の理由（Error なら message） */
function reason(e: unknown): string {
  return e instanceof Error ? e.message : String(e);
}

/**
 * access_token の指紋（SHA-256 の先頭 8 桁）。**トークンそのものは画面に出さない**（#843）。
 * E2E は、更新で入れ替わったことと、Bearer に使ったものを、これで見る（SpRp_React と同じ形）
 */
async function fingerprint(token: string | undefined): Promise<string> {
  if (!token) return '';
  const digest = new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(token)));
  return Array.from(digest.slice(0, 4), (b) => b.toString(16).padStart(2, '0')).join('');
}

export default function App() {
  const [user, setUser] = useState<User | null>(null);
  const [message, setMessage] = useState('');
  const [error, setError] = useState('');
  const [ready, setReady] = useState(false);
  const [tokenHash, setTokenHash] = useState('');

  // access_token が変わったら、指紋を求め直す
  useEffect(() => {
    let alive = true;
    void fingerprint(user?.access_token).then((h) => {
      if (alive) setTokenHash(h);
    });
    return () => {
      alive = false;
    };
  }, [user]);

  // 開いたら：戻り先なら応答を処理し、そうでなければ保存済みの利用者を読む
  useEffect(() => {
    let alive = true;
    const run = async () => {
      try {
        if (window.location.pathname === '/callback') {
          const u = await userManager.signinRedirectCallback();
          // URL から code・state を消す（再読み込みで、同じ応答を使い回さない）
          window.history.replaceState(null, '', '/');
          if (alive) setUser(u);
        } else {
          const u = await userManager.getUser();
          if (alive) setUser(u);
        }
      } catch (e) {
        if (alive) setError(reason(e));
      } finally {
        if (alive) setReady(true);
      }
    };
    void run();
    return () => {
      alive = false;
    };
  }, []);

  const signIn = () => {
    setError('');
    userManager.signinRedirect().catch((e: unknown) => setError(reason(e)));
  };

  /** トークンを更新する（refresh_token があれば、それで更新する。ライブラリの signinSilent） */
  const renew = useCallback(async () => {
    setError('');
    setMessage('');
    try {
      const before = user?.access_token;
      const u = await userManager.signinSilent();
      setUser(u);
      setMessage(u && u.access_token !== before ? 'トークンを更新しました。' : 'トークンが変わりませんでした。');
    } catch (e) {
      setError(reason(e));
    }
  }, [user]);

  /** リソース サーバを呼ぶ（サインインしていれば Bearer を付ける。サインインの前は付けない＝トークン無しの対照。#843） */
  const callApi = async () => {
    setError('');
    setMessage('');
    try {
      const token = user && !user.expired ? user.access_token : '';
      const response = await fetch(ClaimsUrl, token ? { headers: { Authorization: `Bearer ${token}` } } : {});
      if (!response.ok) throw new Error(`${response.status} ${response.statusText}`);
      setMessage(JSON.stringify(await response.json()));
    } catch (e) {
      // CORS で止まったときも、ここに来る（理由は DevTools の Console に出る）
      setError(reason(e));
    }
  };

  const signOut = () => {
    setError('');
    userManager.signoutRedirect().catch((e: unknown) => setError(reason(e)));
  };

  if (!ready) return <p>…</p>;

  return (
    <main style={{ fontFamily: 'system-ui, sans-serif', margin: 16 }}>
      <h1>SpRp_React2（Open棟梁 の部品を使わない SPA）</h1>
      <p>OIDC は oidc-client-ts。IdP は MPAS のスタブ（クライアントの登録は Samples4SpRp\container\Stub\Samples4SpRp.stub.json）。</p>

      {error && (
        <p>
          結果 : <span data-testid="result">NG</span>　理由 : <span data-testid="error">{error}</span>
        </p>
      )}
      {message && <pre data-testid="message">{message}</pre>}

      {!user || user.expired ? (
        <>
          <p>
            状態 : <span data-testid="state">SIGNED_OUT</span>
          </p>
          <button type="button" data-testid="signin" onClick={signIn}>
            サインイン（認可コード ＋ PKCE）
          </button>{' '}
          <button type="button" data-testid="callapi" onClick={() => void callApi()}>
            リソース サーバを呼ぶ（トークン無し）
          </button>
        </>
      ) : (
        <>
          <p>
            状態 : <span data-testid="state">SIGNED_IN</span>
          </p>
          <div>
            <button type="button" data-testid="renew" onClick={() => void renew()}>
              トークンを更新
            </button>{' '}
            <button type="button" data-testid="callapi" onClick={() => void callApi()}>
              リソース サーバを呼ぶ（Bearer）
            </button>{' '}
            <button type="button" data-testid="signout" onClick={signOut}>
              ログアウト（RP-Initiated Logout）
            </button>
          </div>

          <h2>クレーム（id_token と UserInfo）</h2>
          <table data-testid="claims" border={1}>
            <tbody>
              {Object.entries(user.profile).map(([k, v]) => (
                <tr key={k}>
                  <th>{k}</th>
                  <td data-testid={`claim-${k}`}>{typeof v === 'string' ? v : JSON.stringify(v)}</td>
                </tr>
              ))}
            </tbody>
          </table>

          <h2>トークン</h2>
          <ul>
            <li>
              access_token : <span data-testid="has-access-token">{user.access_token ? 'あり' : 'なし'}</span>
              {'（'}<span data-testid="access-token-hash">{tokenHash}</span>{'）'}
            </li>
            <li>
              refresh_token : <span data-testid="has-refresh-token">{user.refresh_token ? 'あり' : 'なし'}</span>
            </li>
            <li>
              scope : <span data-testid="scope">{user.scope}</span>
            </li>
          </ul>
        </>
      )}
    </main>
  );
}
