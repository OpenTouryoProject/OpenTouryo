# SPA のサンプル（SpRp_React・SpRp_Blazor）

**SPA 用の PKCE プロファイル**（認可コード ＋ PKCE S256、`response_mode=fragment`、**秘密なし**）で、MPAS（のスタブ）にサインインし、
**得たアクセス トークンを Bearer で付けて、リソース サーバ（`CS/Samples4NetCore/Backend/ASPNETWebService`）を呼ぶ**（6 節）。
**簡素なサンプルである。** 正式なものは [FrontendTemplates](https://github.com/OpenTouryoProject/FrontendTemplates) にある。

作りと、確かめていることは [`CS/Samples4SpRp/README.md`](../../CS/Samples4SpRp/README.md) の 4.1 節。本書は**動かし方と、確かめ方**を書く。
**ブラウザでの確かめ（サインイン・Hybrid・トークンの更新（「Refresh（refresh_token）」のボタン）・リソース サーバの呼び出し）は、E2E で自動にした**（同書の 2.8.1 節。`Spa2E2E.ps1 -App React|Blazor`。#752）。本書の手順は、手で見るときのもの。

> **`SpRp_React2`・`SpRp_Blazor2` は別物である**（#762）。Open棟梁 の部品を使わず、`oidc-client-ts`・Blazor 標準の認証で MPAS と相互運用できるかを確かめる。
> 5177・5178 で動かし、クライアントも別（`SpRp_React2`・`SpRp_Blazor2`）なので、本書の 1 節の準備（`SPA_Application` の秘密を外す）は要らない。
> 作りと動かし方は [`CS/Samples4SpRp/README.md`](../../CS/Samples4SpRp/README.md) の 4.4・4.5 節、E2E は 2.8 節。

| | React | Blazor（WebAssembly スタンドアロン） |
|---|---|---|
| フォルダ | `SpRp_React` | `SpRp_Blazor` |
| 起動 | `StartUp.bat`（`npm run dev`） | `StartUp.bat`（`dotnet run`） |
| 待ち受け | `http://localhost:5173` | `http://localhost:5173` |

**どちらも 5173 で動かす**（MPAS の雛形の `SPA_Application` の戻り先が `http://localhost:5173/RedirectEndpoint`）。
**同時には動かせない。** `StartUp.bat` は、5173 が使用中なら起動せずに止まる。

## 比較の早見表（Public：SPA）

**詳しくは、2 版の比較は 8 節、IdP の比較は [`CS/Samples4SpRp/README.md`](../../CS/Samples4SpRp/README.md) の 2.5 節。**
サーバ・CLI（Confidential クライアント）は、同書の冒頭。

### 無印版と 2 版の、要求の作り方

**無印版**は Open棟梁 の形の部品をソースで持つ版（`SpRp_React`・`SpRp_Blazor`）、**2 版**はほかのライブラリを使う版（`SpRp_React2`：oidc-client-ts、`SpRp_Blazor2`：Blazor 標準の認証）。
**どれも秘密を持たない**（認可コード ＋ PKCE S256）。
**ミラーではない。** 無印版は Open棟梁 の形の部品の使い方を見せるもの、2 版は別の実装を相手に MPAS との相互運用を確かめるもので、ライブラリを既定のまま使う（#762）。
**比べられるのは PKCE だけ**で、id_token の確かめの深さなどは、版ごとに違う（下の表。どれも原典の範囲の中）。

| 要求・段 | 無印版（`SpRp_React`・`SpRp_Blazor`） | `SpRp_React2`（oidc-client-ts） | `SpRp_Blazor2`（Blazor 標準の認証） |
|---|---|---|---|
| フロー | PKCE と Hybrid（`code id_token`。新しく使わない） | PKCE | PKCE |
| 認可要求 | **自前で URL を組み立てる**（PAR なし）。state・nonce・code_verifier は sessionStorage に置き、使ったら消す | ライブラリ（`signinRedirect`） | ライブラリ（`RemoteAuthenticatorView`） |
| 認可応答の受け方 | fragment。state・iss（RFC 9207）の照合は自前 | query。state の照合はライブラリ | ライブラリ |
| トークン要求（秘密は送らない） | 自前（`fetch`・`HttpClient`） | ライブラリ | ライブラリ |
| id_token の検証 | 署名は確かめない（トークン エンドポイントから TLS で直に受ける。OIDC Core 3.1.3.7 の 6。Hybrid の認可応答の id_token だけ確かめる）。iss・aud・exp・nonce は自前 | 署名・iss・aud・exp は確かめない。**nonce だけ** | ライブラリ |
| UserInfo（`sub` の一致） | 自前 | ライブラリ（`loadUserInfo: true`） | ライブラリ |
| refresh_token での更新 | 自前（クライアント認証なし。#752） | ライブラリ（`signinSilent`） | ライブラリ（`RequestAccessToken` が期限の近いときに更新する）。アプリから明示する口は無い |
| リソース サーバの呼び出し（Bearer） | 自前 | 自前（`fetch` に付ける） | 取得はライブラリ、付けて送るのは自前 |
| ログアウト | アプリの状態を消すだけ（Sign Out）と、RP-Initiated Logout（Logout。自前。#843） | RP-Initiated Logout | RP-Initiated Logout |

### MPAS（スタブ）と Keycloak の振る舞い

**サンプルは、IdP に合わせてビルドし直す**（React は `npm run build -- --mode kck`、Blazor は `-p:WasmApplicationEnvironmentName=KCK`。E2E は `Spa2E2E.ps1 -Idp KCK`）。

**ミラーではない。** Keycloak は、サンプルと部品が MPAS だけに合わせた作りになっていないかを見るために足した（#690）。realm は「サンプルの設定を変えずに通る」ように作った。
**「違いの元」の列で、製品の仕様と、設定（realm で変えられる）を分ける。**

| 項目 | MPAS（スタブ） | Keycloak | 違いの元 |
|---|---|---|---|
| `/token`・`/userinfo` の CORS | **秘密を持たないクライアントの戻り先から、許すオリジンを導く**（`SPA_Application` に秘密があると止まる。1.1 節） | クライアントの `webOrigins`（realm に登録した `http://localhost:5173`・`5177`・`5178`） | MPAS は製品の仕様、Keycloak は設定 |
| 口の URL の形 | MPAS の口（無印版は口の URL ごと設定する） | `…/realms/sprp/protocol/openid-connect/…`（無印版は `.env.kck`・`appsettings.KCK.json` で口ごと替える。2 版は issuer だけ） | 製品の仕様 |
| access_token の `aud` | client_id が入る（リソース サーバが照合する） | **既定では入らない**ので、realm の `SPA_Application`・`SPA_Hybrid` に audience mapper を足した | 設定 |
| Hybrid（`SPA_Hybrid`） | `redirect_uri_token` に戻り先を登録 | **Implicit を開ける**（`implicitFlowEnabled`） | 設定 |
| 秘密を持たないクライアントの refresh_token での更新 | 受ける（MultiPurposeAuthSite#506 から） | 受ける | 製品の仕様（どちらも同じ） |
| PKCE の対照（`code_challenge` の書き換え）の応答 | 400、`invalid_grant`・`Invalid code_verifier.` | 400、`invalid_grant`・`PKCE verification failed: Code mismatch` | 製品の仕様（エラーの文言） |

- サーバ・CLI の側で見つかった足りないところ（Keycloak の FAPI の強制が無い #771、無印版の一般の OIDC に PKCE が無い #772）は、[`CS/Samples4SpRp/README.md`](../../CS/Samples4SpRp/README.md) の冒頭。SPA は、どの版も PKCE で、FAPI は扱わない

---

## 1. 前提

### 1.1 MPAS 側（スタブ）

1. **`SPA_Application`（`f374a155…`）から `client_secret` を外す。** 雛形（`_appsettings.json`）と手元の `appsettings.json` の両方。
   **MPAS は、`/token`・`/userinfo` の CORS で許すオリジンを、秘密を持たないクライアントの戻り先から導く**ため、
   秘密があると `http://localhost:5173` からの要求がブラウザで止まる
2. **スタブを起動し直す**（土台の設定は起動時に読む）

   ```powershell
   cd root\programs\CS\Samples4SpRp\container\Stub
   .\StubCompose.ps1 -Action Down
   .\StubCompose.ps1 -Action Up
   ```

3. **CORS が通ったかを確かめる**（任意）。`http://localhost:5173` と出れば通っている。
   何も出なければ、秘密が残っているか、スタブが古い設定のまま

   ```powershell
   Invoke-WebRequest -Method Options https://localhost:44310/token -SkipHttpErrorCheck -Headers @{
     Origin='http://localhost:5173'; 'Access-Control-Request-Method'='POST'; 'Access-Control-Request-Headers'='content-type' } |
     % { $_.Headers['Access-Control-Allow-Origin'] }
   ```

### 1.2 手元

| | React | Blazor |
|---|---|---|
| 要るもの | Node.js（npm） | .NET 10 SDK |
| 初回 | `StartUp.bat` が `npm ci` を流す（`node_modules` が無い・壊れているときだけ。`package-lock.json` どおりに入る。7 節） | 無し（`dotnet run` が復元する） |

---

## 2. 起動する

**各フォルダの `StartUp.bat` をダブルクリックする**（止めるのは Ctrl+C）。

| | 中でしていること | 気を付けること |
|---|---|---|
| React | `npm run dev -- --port 5173 --strictPort` | **`--strictPort` で、5173 が使えなければ失敗させる**（Vite は既定で 5174 などに逃げ、戻り先と合わなくなる） |
| Blazor | `dotnet run --no-launch-profile --urls http://localhost:5173` | **URL を bat で渡す。** `Properties/launchSettings.json` はリポジトリの `.gitignore` の対象で、取得した手元に無いことがある |

- 起動の表示に `Local: http://localhost:5173/`（React）／`Now listening on: http://localhost:5173`（Blazor）と出れば OK
- Visual Studio から Blazor を起動するなら、プロファイルは `http`（`launchSettings.json` が在る場合）

---

## 3. サインインする

1. **新しいタブ**（またはプライベート ウィンドウ）で `http://localhost:5173` を開く
   - **React と Blazor は同じオリジンなので、sessionStorage を共有する**（キー名も同じ）。
     **もう一方で確かめたタブを使い回すと、その結果（サインイン済み）が見える**
   - Blazor は、初回は WebAssembly の読み込みに数秒かかる
2. **Sign In** を押す（React は左上、Blazor は上の帯の右、「About」の左）。スタブのログイン画面に移る
3. **テスト利用者 `tanaka@example.com` でログインする。** パスワードは、スタブの土台の `appsettings.json` の `TestUserPWD`。
   同意画面が出たら許可する（**同意済みなら出ない**。MPAS は利用者 × クライアントで同意を覚える）
4. `/RedirectEndpoint` に戻り、トップへ移る。**ボタンが Sign Out（tanaka@example.com）になれば成功**

**失敗したら、`/RedirectEndpoint` の画面に理由が出る**（「state が一致しません」「トークン要求が断られました : …」など）。

> **2 回目のサインインで、スタブのログイン画面が出ないことがある。**
> ブラウザにスタブのログインのセッション（Cookie）が残っていると、ログイン画面を飛ばして戻るためである。
> ログイン画面から確かめたいときは、プライベート ウィンドウを使う。

### 3.1 Hybrid（code id_token）でサインインする（#668）

**Sign In（Hybrid : code id_token。非推奨）** を押す。手順は 3 節と同じ（ログイン・同意 → `/RedirectEndpoint` → トップ）。

> **Hybrid は新しく使わない。** 3 節の **Sign In**（認可コード ＋ PKCE。`openid` を付けている）で、ほぼ代替できる。
> MPAS の自己テストから移したもので、**ブラウザで JWS の署名を確かめる例**として残している（理由は [`CS/Samples4SpRp/README.md`](../../CS/Samples4SpRp/README.md) の 4.1 節）。

- **前提 : スタブには `Samples4SpRp.stub.json` が要る**（`StubCompose.ps1` の既定）。 クライアントは `SPA_Hybrid`（`2ee77c67…`。秘密なし）で、
  雛形には無い（MPAS は Hybrid の戻り先を `redirect_uri_token` から引き、雛形の `SPA_Application` はそこが空のため）
- **リソース サーバ（6 節）も、`SPA_Hybrid` のトークンを受ける**（`OAuth2AndOidcClientIDs` に足してある）。**ビルドし直して起動する**
- **同意は、クライアントごと**なので、`SPA_Application` で同意済みでも、初回は同意画面が出る

| 見る場所（DevTools） | 確かめること |
|---|---|
| Network の `authorize` | `response_type=code id_token`、`client_id=2ee77c67…`、`code_challenge`（S256）・`nonce` が付いている |
| Network の `.well-known/openid-configuration`・`jwkcerts` | **戻った後に読みに行っている**（認可応答の id_token の署名を、`kid` の鍵で確かめるため） |
| Network の `token`（POST） | `client_secret` が無く、`code_verifier` がある（**code も PKCE で引き換える**） |
| アドレス バー | 戻ってきたとき、`#code=…&id_token=…` が残っていない |

**失敗する側を確かめる（任意）**

**戻り（`/RedirectEndpoint`）を開かせずに止め、その URL を書き換えてから開く。** そのまま戻ると state が使われてしまい、書き換えた URL では「state が一致しません」になる。

1. DevTools の Network で **Preserve log** を有効にし、**Network request blocking** に `localhost:5173/RedirectEndpoint` を足す
2. **Sign In（Hybrid : code id_token。非推奨）** を押し、ログイン・同意する。戻りが止められる
3. Network の `authorize`（または `Account/...`）の応答 302 の **`Location`** をコピーし、下の表のとおり 1 文字だけ変える
4. blocking を外し、**同じタブ**のアドレス バーに貼って開く（sessionStorage はタブごと）

| 書き換えるもの | 期待（`/RedirectEndpoint` に出る） |
|---|---|
| `id_token` の最後の部分（署名）の 1 文字 | 「認可応答の id_token の署名を確かめられません。」 |
| `code` の 1 文字 | 「認可応答の id_token の c_hash が、届いた code と合いません（または c_hash がありません）。」 |
| `&id_token=…` を丸ごと消す | 「Hybrid（code id_token）なのに、認可応答に id_token がありません。」 |

---

## 4. 中身を確かめる（DevTools。任意）

| 見る場所 | 確かめること |
|---|---|
| Network の `authorize` | `code_challenge`・`code_challenge_method=S256`・`response_mode=fragment`・`nonce`・`redirect_uri` が付いている |
| Network の `token`（POST） | **`client_secret` が無く**、`code_verifier` がある |
| Network の `token`・`userinfo` の応答 | `Access-Control-Allow-Origin: http://localhost:5173` が付いている |
| Application → Session Storage（`http://localhost:5173`） | `access_token`・`user_info` が在る。**`state`・`nonce`・`code_verifier` は消えている**（使ったら消す） |
| アドレス バー | 戻ってきたとき、**`#code=…` が残っていない**（履歴から消す） |

---

## 5. 失敗する側を確かめる（任意）

| すること | 期待 |
|---|---|
| 戻ったときの URL（`/RedirectEndpoint#code=…`）を Network で拾い、**もう一度開く** | 「state が一致しません」（state は 1 度しか使わない） |
| **Sign Out** を押す | **Sign In** に戻り、Session Storage の `access_token`・`user_info` が消える（IdP のセッションは残る） |
| **Logout（RP-Initiated Logout）** を押す | IdP の `end_session` を通って戻り、**Sign In** に戻る。もう一度 Sign In を押すと、IdP がログインを求める（IdP のセッションも消えた。#843） |
| 同じ URL を**新しいタブ**で開く | 未サインイン（sessionStorage はタブごと） |

---

## 6. リソース サーバを Bearer で呼ぶ

**サインインで得たアクセス トークンを `Authorization: Bearer` に付けて、
`CS/Samples4NetCore/Backend/ASPNETWebService` の `GET api/json/claims` を呼ぶ。**
リソース サーバは、**検証に通れば `userName` に sub を、通らなければ「未認証」を返す**（トークンが無くても 200 で通す）。

| | React | Blazor |
|---|---|---|
| 呼ぶ部品 | `src/components/CallApi.tsx` | `Pages/CallApi.razor`（`Home` に置いた） |
| ヘッダを作る | `oauth_oidc.createHttpRequestHeader` | `OAuthOidc.CreateHttpRequestAsync` |
| 接続先 | `src/const.ts` の `ClaimsUrl` | `Constants.cs` の `ClaimsUrl` |

### 6.1 リソース サーバを起動する

```powershell
cd root\programs\CS
.\6_Build_WSSrvCore_sample.bat        # 初回・変更の後（WSServer_sample を建ててから、ASPNETWebService を建てる）

cd Samples4NetCore\Backend\ASPNETWebService\ASPNETWebService
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --no-build --no-launch-profile --urls https://localhost:44335
```

- **ポートを明示する。** `Properties/launchSettings.json`（44335）は、リポジトリの `.gitignore` の対象で、取得した手元に無いことがある
- **`https` で待ち受けるので、開発用の証明書をブラウザが信頼している必要がある**（`dotnet dev-certs https --trust`）。
  信頼していないと、SPA の `fetch` が失敗する（`https://localhost:44335/api/json/test` を一度ブラウザで開くと分かる）
- **SQL Server は要らない**（`claims` は DB を読まない）
- **検証の設定**（`appsettings.json`）: `SpRp_Issuer` = `https://localhost:44310`、鍵は `SpRp_JwkSetUri` = `/jwkcerts`（スタブ）
- CORS は、どのオリジンも許す（`AllowAnyOrigin`。資格情報は送らない構成）

### 6.2 確かめる

| すること | 期待（画面の下に JSON が出る） |
|---|---|
| **サインインの前**に **Call API（トークン無し）** を押す | `"userName": "未認証"` |
| **サインインの後**に **Call API（Bearer）** を押す | `"userName": "<sub>"`、`"scopes": "openid,profile,email"` |
| Sign Out の後に押す | `"userName": "未認証"` に戻る |

- **sub は、UserInfo の sub と同じ値**（MPAS はクライアントごとに sub が違うことがある。WS クライアントの sub とは違ってよい）
- DevTools の Network : `claims` の要求に `Authorization: Bearer …` が付いている。**その前にプリフライト（OPTIONS）が出る**
  （`Authorization` ヘッダを付けるため）

---

## 7. 困ったとき

| 症状 | 見ること |
|---|---|
| `StartUp.bat` が「Port 5173 is already in use」で止まる | もう一方（React / Blazor）や、他のアプリが 5173 を使っていないか |
| サインインの後、`/RedirectEndpoint` で止まる（トークン要求が通らない） | **CORS**（1.1 節の 3）。DevTools の Console に CORS のエラーが出ている |
| スタブの画面で「redirect_uri が違う」などのエラー | **5173 以外で動いていないか**（戻り先は 1 文字も違ってはならない） |
| Blazor で、ビルドし直したのに古い版が出る | WebAssembly のファイルはキャッシュされる。**Ctrl+Shift+R** で読み込み直す |
| **Call API** で `Failed to fetch`（React）／`TypeError: Failed to fetch`（Blazor） | リソース サーバが動いているか（6.1 節）。**開発用の証明書をブラウザが信頼しているか** |
| **サインインしたのに `"未認証"`** | リソース サーバの `SpRp_Issuer`・`SpRp_JwkSetUri` がスタブを向いているか。**スタブを起動し直すと鍵が変わる**ことがあるので、サインインし直す |
| **Hybrid** でスタブがエラー画面（redirect_uri・client が違う） | スタブを **`StubCompose.ps1`（既定で `Samples4SpRp.stub.json` を渡す）** で起動したか。`-MpasDefault` や MPAS 側のバッチでは居ない（`SPA_Hybrid` は雛形に無い） |
| **Hybrid** で「署名を確かめられません」（書き換えていないのに） | Blazor : `wwwroot/js/jwsVerify.js` が読み込まれているか（Console に `sprpJws` のエラー）。**Ctrl+Shift+R** |
| `StartUp.bat`（React）が `[WARN] node_modules is broken` と出して `npm ci` を流す | **`node_modules` の中が欠けている**（`npm ci` が途中で止まった、手で消した、など）。**`StartUp.bat` が `vite\bin\vite.js` の有無で見分け、入れ直す**（#668）。ネットワークが要る。**以前はビルドのクリーン（`CS\1_DeleteDir.bat`）が `node_modules` の中の `bin` を消していた**が、#669 で直した |
| それでも `Cannot find module …\vite\bin\vite.js` | `npm run dev` を直接動かしていないか（`StartUp.bat` を使う）。または `node_modules` を消して `StartUp.bat` をやり直す |
| Blazor の画面の下に黄色い帯（An unhandled error has occurred） | DevTools の Console に C# の例外が出ている（サインインの失敗は例外にせず、`/RedirectEndpoint` に出す） |

## 8. Open棟梁 の形の部品を使う版と、使わない版（2 版）の比較

**同じ MPAS に、Open棟梁 の形の部品でサインインする SPA と、ほかのライブラリでサインインする SPA（名前の末尾が 2）を比べる。**
2 版は、ライブラリだけでなく、**扱うフローとファイルの分け方が違う**ので、ソースを突き合わせても、ほとんど一致しない（2026-12-10 に WinMerge で確かめた）。
**違いは、重なるフロー（PKCE）に絞り、段ごとにどちらが受け持つかで見る。** CLI・MVC は [`CS/Samples4SpRp/README.md`](../../CS/Samples4SpRp/README.md) の 4.9 節。

### 8.1 扱うフロー

| 組 | Open棟梁 の形の部品を使う版 | 使わない版 | 重なるフロー |
|---|---|---|---|
| React | `SpRp_React`：PKCE と Hybrid（`code id_token`。新しく使わない）、RP-Initiated Logout（#843）。部品は **`src/touryo` にソースで持つ**（FrontendTemplates から取り込んだもの。npm の依存は react だけ） | `SpRp_React2`：PKCE と RP-Initiated Logout（oidc-client-ts） | **PKCE**、RP-Initiated Logout（#843） |
| Blazor | `SpRp_Blazor`：PKCE と Hybrid、RP-Initiated Logout（#843）。部品は **`Touryo/OAuthOidc.cs` にソースで持つ** | `SpRp_Blazor2`：PKCE と RP-Initiated Logout（Blazor 標準の認証。中で oidc-client-js が動く） | **PKCE**、RP-Initiated Logout（#843） |

- MPAS に登録したクライアント（`client_id`）も、版ごとに別である

### 8.2 段ごとの受け持ち（PKCE）

**「自前」はサンプル（の部品）が書いている所、「ライブラリ」はライブラリの既定に任せている所。** React と Blazor の Open棟梁 の形の部品は、同じ作り（言語が違うだけ）である。

| 段 | `SpRp_React`・`SpRp_Blazor`（Open棟梁 の形の部品） | `SpRp_React2`（oidc-client-ts） | `SpRp_Blazor2`（Blazor 標準の認証） |
|---|---|---|---|
| state・nonce・code_verifier を作る・控える | 自前（sessionStorage。使ったら消す） | ライブラリ（sessionStorage） | ライブラリ |
| 認可要求 | 自前で URL を組み立てる（応答は fragment） | ライブラリ（`signinRedirect`。応答は query） | ライブラリ（`RemoteAuthenticatorView`） |
| state・応答の iss（RFC 9207）の照合 | 自前 | ライブラリ（state） | ライブラリ |
| トークン要求（秘密は送らない） | 自前（`fetch`・`HttpClient`） | ライブラリ（`signinRedirectCallback`） | ライブラリ |
| id_token の署名 | **確かめない**（トークン エンドポイントから TLS で直に受けるので省いてよい。OIDC Core 3.1.3.7 の 6）。Hybrid の認可応答の id_token だけ確かめる | **確かめない** | ライブラリ（oidc-client-js） |
| id_token の iss・aud・exp・nonce | 自前 | **nonce だけ**（iss・aud・exp は確かめない。[`CS/Samples4SpRp/README.md`](../../CS/Samples4SpRp/README.md) の 4.4 節） | ライブラリ |
| UserInfo（sub の一致） | 自前 | ライブラリ（`loadUserInfo: true`） | ライブラリ |
| refresh_token での更新 | 自前（クライアント認証なし。#752） | ライブラリ（`signinSilent`。自動の更新は止めてある） | ライブラリ（`RequestAccessToken` が、期限が近ければ更新してから返す）。**アプリから明示する口は無い** |
| API の呼び出し（Bearer） | 自前 | 自前（`fetch` に access_token を付ける） | 取得はライブラリ（`RequestAccessToken`）、付けて送るのは自前（`HttpClient`） |
| ログアウト | 自前（RP-Initiated Logout。`id_token_hint`・`client_id`・`post_logout_redirect_uri` を送る。#843）。アプリの状態を消すだけのサインアウトも残す | RP-Initiated Logout（`signoutRedirect`） | RP-Initiated Logout（`NavigateToLogout`） |
