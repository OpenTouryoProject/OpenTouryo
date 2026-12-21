// ---------------------------------------------------------------
// サインイン・サインアウト（#649）
//   サインインは、認可要求の URL へ移るだけ（応答は RedirectOfAuth が受ける）。
//   **表示名は UserInfo の email**（識別子は sub。WebApp のサンプルと同じ）。
//   **Hybrid（code id_token）のボタンを足した**（#668。クライアントは SPA_Hybrid）。**新しく使わない**（PKCE ＋ openid で代替できる）。
//   **E2E（Samples4SpRp/E2E/Spa2E2E.ps1）が読む目印（data-testid）と、状態の表示を足した**（#752）。
//   目印の名前は SpRp_React2 と同じ（state・claim-sub・claim-email・has-access-token・signin・signout）。
//   **トークンの更新（refresh_token）のボタンを足した**（#752。renew・has-refresh-token・message）。
//   **access_token の指紋（SHA-256 の先頭 8 桁）を出す**（access-token-hash。更新で入れ替わったことを、トークンを出さずに見る）。
//   **ログアウト（RP-Initiated Logout）のボタンを足した**（#843。logout。IdP のセッションも消す）。Sign Out（signout）は、アプリだけのサインアウトのまま。
// ---------------------------------------------------------------

import { useEffect, useState } from 'react';
import oauth_oidc, { type Flow } from '../touryo/oauth_oidc';

// access_token の指紋（SHA-256 の先頭 8 桁。#752）。**トークンそのものは画面に出さない**
async function fingerprint(token: string | null): Promise<string> {
  if (!token) { return ''; }
  const digest = new Uint8Array(await crypto.subtle.digest('SHA-256', new TextEncoder().encode(token)));
  return Array.from(digest.slice(0, 4), (b) => b.toString(16).padStart(2, '0')).join('');
}

export default function SignIn() {
  const [userInfo, setUserInfo] = useState(oauth_oidc.getUserInfo());
  const [message, setMessage] = useState('');
  const [notice, setNotice] = useState('');
  const [tokenVersion, setTokenVersion] = useState(0);
  const [tokenHash, setTokenHash] = useState('');

  useEffect(() => {
    fingerprint(oauth_oidc.getAccessToken()).then(setTokenHash);
  }, [userInfo, tokenVersion]);

  // flow : pkce（認可コード ＋ PKCE）/ hybrid（code id_token ＋ PKCE。#668）
  const signIn = async (flow: Flow) => {
    try {
      window.location.href = await oauth_oidc.createAuthorizationRequestUrl(flow);
    } catch (e) {
      setMessage((e as Error).message);
    }
  };

  // アプリだけのサインアウト（IdP のセッションは残る）
  const signOut = () => {
    oauth_oidc.clearSignInStatus();
    setUserInfo(null);
  };

  // ログアウト（RP-Initiated Logout。IdP の end_session へ移る。#843）
  const logout = () => {
    window.location.href = oauth_oidc.createLogoutRequestUrl();
  };

  // refresh_token で access_token を更新する（#752）
  const renew = async () => {
    setMessage('');
    setNotice('');
    try {
      const result = await oauth_oidc.refreshAccessToken();
      setTokenVersion((v) => v + 1);
      setNotice('更新しました（id_token ' + (result.idToken ? 'あり。iss・aud・exp・sub を確かめた' : 'なし') + '）');
    } catch (e) {
      setMessage((e as Error).message);
    }
  };

  return (
    <div>
      {userInfo
        ? <>
            <button type="button" data-testid="signout" onClick={signOut}>Sign Out（{userInfo.email ?? userInfo.sub}）</button>{' '}
            <button type="button" data-testid="renew" onClick={renew}>Refresh（refresh_token）</button>{' '}
            <button type="button" data-testid="logout" onClick={logout}>Logout（RP-Initiated Logout）</button>
          </>
        : <>
            <button type="button" data-testid="signin" onClick={() => signIn('pkce')}>Sign In</button>{' '}
            <button type="button" data-testid="signin-hybrid" onClick={() => signIn('hybrid')}>Sign In（Hybrid : code id_token。非推奨）</button>
          </>}
      {/* 状態（E2E が読む。#752） */}
      <p>
        状態 : <span data-testid="state">{userInfo ? 'SIGNED_IN' : 'SIGNED_OUT'}</span>
        {userInfo && <>
          {' '}・ sub : <span data-testid="claim-sub">{userInfo.sub}</span>
          {' '}・ email : <span data-testid="claim-email">{userInfo.email ?? ''}</span>
          {' '}・ access_token : <span data-testid="has-access-token">{oauth_oidc.getAccessToken() ? 'あり' : 'なし'}</span>
          {'（'}<span data-testid="access-token-hash">{tokenHash}</span>{'）'}
          {' '}・ refresh_token : <span data-testid="has-refresh-token">{oauth_oidc.hasRefreshToken() ? 'あり' : 'なし'}</span>
        </>}
      </p>
      {notice && <p data-testid="message">{notice}</p>}
      {message && <p data-testid="error">{message}</p>}
    </div>
  );
}
