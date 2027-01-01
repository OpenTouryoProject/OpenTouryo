# SpRp サンプル — 外部の IdP と連携する SP / RP を、アプリ・フローごとに示す

**Open棟梁 の SP / RP の部品（`Touryo.Infrastructure.Framework.Authentication`）を使って、
外部の IdP と連携するアプリを、アプリの種類とフローごとに示す**（#649）。
**IdP には、汎用認証サイト（MultiPurposeAuthSite、MPAS）のスタブを使う**（MPAS の `container\Stub\`）。
**名前の末尾が `2` のサンプル（`DotNet/MVC2` など）は、Open棟梁 の部品を使わず、別の実装（ASP.NET Core の OIDC など）で MPAS と相互運用できるかを確かめる**（#762。4.3〜4.7 節）。

**1 つのアプリに 1 つのプロジェクトを置き、フローは画面やコマンドで選ぶ。**
**net48 と net10.0 の両方に出す**（WebForms は net48 だけ）。

## 比較の早見表（Confidential：サーバ・CLI）

**詳しくは、2 版の比較は 4.9 節、IdP の比較は 2.5 節。** ここには、要求の作り方と、IdP の振る舞いの違いだけをまとめる。
**どちらの表も、ミラー（同じものを並べた比較）ではない。** 軸ごとに作った目的が違い、重なる所だけが比べられる（下の各表の頭）。
SPA（Public クライアント）は [`JS/Samples4SpRp/README.md`](../../JS/Samples4SpRp/README.md) の冒頭。

### 無印版と 2 版の、要求の作り方

**無印版**は Open棟梁 の部品（`Touryo.Infrastructure.Framework.Authentication`）を使う版（`SpRp_CLI`・`SpRp_MVC`、外部ログインの `MVC_Sample`）、
**2 版**はほかのライブラリを使う版（`SpRp_CLI2`：Duende.IdentityModel.OidcClient、`SpRp_MVC2`：ASP.NET Core の OpenIdConnect・ITfoxtec）。

**目的が違う。** 無印版は、Open棟梁 の部品の使い方を見せ、MPAS の自己テストにしか無いフロー（FAPI・ブラウザを使わないグラント）を本物のクライアントに移したもの（#668）。
2 版は、同じ部品どうしでは仕様の読み違いを共有するので、**別の実装を相手に MPAS との相互運用を確かめるもの**で、ライブラリを**既定のまま**使う（#762）。
そのため、**比べられるのは CLI の PKCE・Device と、MVC の一般の OIDC・SAML2 だけ**である。
**MVC の一般の OIDC は、無印版では `SpRp_MVC` の `Oidc`（#772）が受け持ち、flow とテストのケースを `SpRp_MVC2` と 1 対 1 にした**（ライブラリ 2 つ × IdP 2 つで対称。2.4.1 節）。SAML2 は `MVC_Sample` の外部ログインが受け持つ。

| 要求・段 | 無印版（Open棟梁 の部品） | 2 版（ほかのライブラリ） |
|---|---|---|
| 認可要求の送り方 | **自前で組み立てる**。CLI の PKCE・`MVC_Sample` は平文のクエリ（PAR なし）。**`SpRp_MVC`（FAPI）は、署名した Request Object（PS256）を PAR に預け、`client_id` ＋ `request_uri` だけで送る**（FAPI1 の `oauth2`・`oidc`、FAPI2。#767）。**`SpRp_MVC` の一般の OIDC（`Oidc`）は、パラメタをそのまま PAR に預ける**（`secret_nopar` は平文のクエリ。#772） | **ライブラリ**。**Discovery に PAR の口があれば PAR**（既定。`SpRp_MVC2` は PAR を止めた版も持つ）。Request Object は使わない |
| PKCE | CLI の PKCE・`SpRp_MVC`（FAPI・一般の OIDC）は S256。`MVC_Sample` は使わない | 既定で S256 |
| 認可応答の受け方 | クエリ（GET）。`SpRp_MVC` は JARM（`query.jwt`）も。state・iss（RFC 9207）の照合は自前 | CLI2：クエリ（ループバック）。MVC2：form_post（既定）。照合はライブラリ |
| クライアント認証（トークン要求） | `MVC_Sample`：`client_secret`。`SpRp_MVC`：`private_key_jwt`（PS256）・`tls_client_auth`、一般の OIDC は `client_secret_post`・`private_key_jwt`（#772）。CLI の PKCE・Device：無し。CLI のバッチ：`client_secret`・JWT Bearer | MVC2：`client_secret`・`private_key_jwt`（`client_assertion` は自前で作り、イベントで差し込む）。CLI2：無し |
| 送信者の拘束 | `SpRp_MVC`：**mTLS**（FAPI1 の `oauth2`・`oidc`（#859）と FAPI2 の `par_mtls`（#867）。アクセス トークンの `cnf.x5t#S256` が自分の証明書の指紋でなければ断る）・**DPoP**（FAPI2 の `par`。`token_type` が `DPoP` でなければ断る） | 無し |
| id_token の検証 | 部品（`IdToken.Verify`。鍵は `kid` で `jwks_uri` から引く）＋ `at_hash`・`c_hash`・nonce | MVC2：ライブラリ。CLI2：**自前**（`JsonWebTokenHandler`。OidcClient 7.x は検証器を持たない） |
| UserInfo（`sub` の一致） | 部品 ＋ `sub` の照合は自前 | ライブラリ（CLI2 の Device は自前） |
| refresh_token での更新 | CLI の ROPC（秘密を持つ。Basic で認証して更新。#752）と、CLI の Device・PKCE（秘密を持たない。`client_id` だけで更新し、取り消しも。#768）。ROPC は Keycloak の回だけ（スタブは ROPC に refresh_token を返さない）。Device・PKCE は両方の IdP（スタブの登録（`device`）にも、MultiPurposeAuthSite#634 から refresh_token が返る。#883）。`SpRp_MVC` の一般の OIDC（秘密を持つ。サインインと同じ方法で認証して更新。#845。両方の IdP）。**取り消し（RFC 7009）も、秘密を持つクライアントはサインインと同じ方法で認証する**（`SpRp_MVC`・`SpRp_MVC2`。取り消した後の更新が断られることで確かめる。#847。両方の IdP）。下の「クライアントの種別ごとの確かめ」 | CLI2：ライブラリ（`RefreshTokenAsync`）。MVC2：アプリがトークン要求を送る（ASP.NET Core の OIDC に更新の口が無い。#845） |
| ログアウト | `SpRp_MVC` の一般の OIDC：RP-Initiated Logout（`end_session` の URL は自前で組み立て、戻りの `state` も自前で照合する。#849）。FAPI と `MVC_Sample` はアプリのサインアウトだけ。CLI には無い | MVC2：RP-Initiated Logout |
| SAML2 | 部品（`SAML2Client`。署名した AuthnRequest、応答は `VerifyResponseWithReason`） | ITfoxtec（`Saml2RedirectBinding`・`Saml2PostBinding`） |

### MPAS（スタブ）と Keycloak の振る舞い

**サンプルの設定は変えず、IdP だけを替えて同じ E2E を回したときの違い**（Keycloak は 26.8.1。realm は [`container/KCK/realm/sprp-realm.json`](container/KCK/realm/sprp-realm.json)）。

**目的が違う。** Keycloak は、**サンプルと部品が MPAS だけに合わせた作りになっていないか**を見るために足した（#690）。
realm は「サンプルの設定を変えずに通る」ように作り、**MPAS の方針は写していない。** ただし **FAPI の強制は、client policy で写した**（#771。外した確かめは下の表と 2.5 節）。
判定は「サンプルが連携できたか」で、IdP どうしが揃っているかは見ない（違いは記録して、変わったら気付く。#726）。
**「違いの元」の列で、製品の仕様（Keycloak・MPAS がそう作られている）と、設定（realm・スタブの起動で変えられる）を分ける。**

| 項目 | MPAS（スタブ） | Keycloak | 違いの元 |
|---|---|---|---|
| FAPI の強制 | **登録の種類（`fapi1`・`fapi2`）で強制する**（MultiPurposeAuthSite#512。FAPI 1.0 Advanced §5.2.2、FAPI 2.0 Security Profile §5.3.2.2）。fapi1：JARM・署名した Request Object・送信者の拘束・クライアント認証。fapi2：PAR・送信者の拘束。**`SpRp_MVC` の FAPI1 の `pkce` と `query`、FAPI2 の `ros` は断られる** | **realm の client policy で強制する**（#771。2.5 節）。FAPI1 は独自のプロファイル（組み込みの `fapi-1-advanced` から、`response_mode=jwt` だけを受ける確かめを外した。送信者の拘束は組み込みと同じ mTLS。#859）、FAPI2 の `par` は組み込みの `fapi-2-dpop-security-profile`、`par_mtls` は組み込みの `fapi-2-security-profile`（#835）。**FAPI1 の `pkce` は断られ、`query` は通る** | **設定**（client policy。外した確かめ） |
| 送信者の拘束 | fapi1・fapi2 で、縛れないトークン要求を断る。`SpRp_MVC` の FAPI1 は、登録で証明書を必須にした（`tls_client_certificate_bound_access_tokens`。`StubCompose.ps1 -Mtls` で起動する。#859） | FAPI1 の `SpRp_MVC` は、登録で mTLS の拘束を必須にし（`tls.client.certificate.bound.access.tokens`）、client policy の `holder-of-key-enforcer` を当てた（#859）。FAPI2 の `SpRp_MVC_FAPI2` は、登録で DPoP を必須にし（`dpop.bound.access.tokens`）、`dpop-bind-enforcer` を当てた（#771）。証明・証明書の無い要求を断ることは、どちらの IdP も E2E の対照（`NoCert`・`NoDPoP`・`WrongCert`）で見る（#848。2.3・2.4 節） | **設定**（同上） |
| `/ros`（Request Object を預ける独自の口） | ある（fapi2 の登録では `/authorize` で断る） | **無い**（`ros` は回さない） | 製品の仕様（MPAS 独自の口） |
| JWT Bearer の認可グラント（CLI の `jwtbearer`） | ある | **無い**（回さない） | 製品の仕様 |
| ROPC の refresh_token | 出さない | 出す（E2E で更新まで確かめる） | 製品の仕様 |
| `private_key_jwt` の `kid` | 登録と違っても受ける | **`kid` で鍵を選ぶ**（MVC2 の登録は RFC 7638 の `kid`） | 製品の仕様 |
| Device の承認・拒否 | 確認画面（Allow / Deny） | ログインの後の同意画面。同意を利用者ごとに覚えるので、拒否は別の利用者で行う | 製品の仕様（画面） |
| Client Credentials の対照の理由 | `invalid_client` | `unauthorized_client` | 製品の仕様（エラーの選び方） |
| 認可コード フローの誤った秘密・鍵の理由（#845） | `invalid_client`（トークン要求・PAR の要求） | トークン要求は `unauthorized_client`、**PAR の要求は `invalid_request`（Authentication failed.）**（RFC 9126 2.3 は、RFC 6749 5.2 のエラー（`invalid_client`）を返すとする） | 製品の仕様（エラーの選び方） |
| FAPI2 の IdP の対照（Reuse・ClientId） | スタブのエラー画面 | 「Invalid Request」（400） | 製品の仕様（画面） |
| mTLS（`tls_client_auth`） | `StubCompose.ps1 -Mtls` で起動したとき | 常に受ける（`https-client-auth=request`） | 設定（起動の指定） |
| SAML2 の応答の Binding | HTTP-POST だけ | 要求の `ProtocolBinding` に従う（`saml.force.post.binding` は `false`） | MPAS は製品の仕様（MultiPurposeAuthSite#445）、Keycloak は設定 |
| `SpRp_MVC2` の SAML2 | 回す | **回さない**（realm に登録していない） | 設定 |

### 表から分かる、足りないところ

| # | 足りないところ | 扱い |
|---|---|---|
| A | **Keycloak の回の FAPI の E2E は、FAPI を確かめていなかった**（FAPI を強制しないので、サンプルが FAPI の要求をやめても通った）。#771 で client policy を入れ、#835 で `par_mtls` の mTLS の拘束も入れた。**ただし、FAPI1 の JARM（`query` を断ること）は、Keycloak では確かめていない** | #771・#835（一部） |
| B | **FAPI1 の `pkce`（公開クライアント）は、FAPI 1.0 Advanced §5.2.2 の 16 に反する形** | #771 で、どの IdP でも断られる例として残した（E2E は対照 `PublicClient`） |
| C | **一般の OIDC の無印版（`MVC_Sample`）は、PKCE も PAR も使わない**（2 版は既定で使う）。`nonce` を照合しているので違反ではないが、RFC 9700 §2.1.1 はコンフィデンシャル クライアントにも PKCE を推奨する | #772 で、`SpRp_MVC` に一般の OIDC ＋ PKCE ＋ PAR（`Oidc`）を足した。`MVC_Sample` は変えていない（外部ログインの例として残す） |
| D | **FAPI には 2 版が無い**（.NET の一般的なライブラリは JAR・JARM・DPoP を持たない） | 扱わない |

### クライアントの種別ごとの確かめ（#845）

**クライアントの種別（秘密を持つ＝コンフィデンシャル、持たない＝パブリック。RFC 6749 2.1）ごとに、どの E2E が何を確かめているか**をまとめる。
**種別で違うのは、クライアント認証の有無と、更新の要求の形**（RFC 6749 6：コンフィデンシャルは更新でも認証する、パブリックは `client_id` だけ）。
「—」は確かめていないもの（理由は「扱い」の列）。IdP は、スタブ・Keycloak の両方で回るものを「両方」と書く。

| 確かめること | コンフィデンシャル | パブリック | 扱い |
|---|---|---|---|
| クライアント認証（正常） | `client_secret_post`（`MvcOidcE2E.ps1`・`Mvc2E2E.ps1`）、`private_key_jwt`（`MvcFapi1E2E.ps1`・`MvcFapi2E2E.ps1`・`MvcOidcE2E.ps1`・`Mvc2E2E.ps1`）、`tls_client_auth`（`MvcFapi2E2E.ps1 -Mtls`）、`client_secret_basic`（`CliLoginE2E.ps1` の cc・ropc）。両方。JWT Bearer の認可グラントはスタブだけ | （認証しない）CLI・CLI2 の Device・PKCE、4 つの SPA。両方 | — |
| クライアント認証（誤った秘密・鍵の対照） | CLI の cc（秘密の書き換え。両方）・jwtbearer（鍵の取り違え。スタブだけ）。**認可コード フロー**：`MvcOidcE2E.ps1` の `WrongSecret`（`secret_nopar` のトークン要求）・`WrongKey`（`pkjwt` の PAR の要求）と、`Mvc2E2E.ps1` の同じ 2 件（`oidc-nopar`・`oidc-pkjwt`）。両方（#845） | 公開クライアントを FAPI の登録で断る（`MvcFapi1E2E.ps1` の `PublicClient`。両方） | 設定を差し替えてアプリを起こし直す。理由は IdP によって違う（2.5 節） |
| PKCE の書き換えの対照 | `MvcOidcE2E.ps1` の `secret_nopar`・`Mvc2E2E.ps1` の `oidc-nopar`（両方） | 4 つの SPA、`SpRp_CLI` の PKCE（`CliLoginE2E.ps1` の `対照（code_challenge）`。#845）。両方 | `SpRp_CLI2` は回さない（ライブラリの既定で PAR を使い、`code_challenge` が URL に載らない） |
| PKCE を付けない要求（格下げ） | — | `SpRp_CLI` の PKCE（`対照（PKCE なし）`。#845）。両方。**スタブも Keycloak も、認可要求には code を返し、`code_verifier` を付けたトークン要求を断る**（RFC 9700 2.1.1） | コンフィデンシャルは回さない（PKCE の要否は、クライアントの認証とは別の扱い） |
| refresh_token の更新 | ROPC の 1 件（Basic で認証。Keycloak だけ）。**認可コード フロー**：`MvcOidcE2E.ps1` の `secret / refresh`・`pkjwt / refresh` と、`Mvc2E2E.ps1` の `oidc / refresh`・`oidc-pkjwt / refresh`（サインインと同じ方法で認証して更新する。両方。#845）。認証を付けない更新・誤った秘密での更新が断られる対照は回さない（アプリを起こし直すと、`SpRp_MVC` はサーバのセッションごと refresh_token が消える） | 4 つの SPA のうち 3 つ（`client_id` だけ。両方。`SpRp_Blazor2` は口が無い）、CLI の Device・PKCE と CLI2 の PKCE（両方。スタブの登録（device）にも、MultiPurposeAuthSite#634 から refresh_token が返る。#883） | — |
| 取り消し（RFC 7009） | **認可コード フロー**：`MvcOidcE2E.ps1` の `secret / revoke`・`pkjwt / revoke` と、`Mvc2E2E.ps1` の `oidc / revoke`・`oidc-pkjwt / revoke`（サインインと同じ方法で認証して取り消し、**その後の更新を IdP が `invalid_grant` で断る**。両方。#847） | `SpRp_CLI` の Device・PKCE（両方。スタブの登録（device）にも、MultiPurposeAuthSite#634 から refresh_token が返る。#883） | 取り消しの応答は、無効なトークンでも 200（RFC 7009 §2.2）なので、更新が断られることで確かめる |
| 送信者の拘束（DPoP・mTLS） | `MvcFapi1E2E.ps1`・`MvcFapi2E2E.ps1`：正常の側（アプリが拘束を確かめる）と、**IdP が断る対照**（証明書を載せない `NoCert`、DPoP の証明を付けない `NoDPoP`、登録と違う証明書の `WrongCert`。両方。#848） | （拘束を登録したクライアントが無い） | 縛ったトークンを資源サーバに送るケースは無い（`RsBearerE2E.ps1` は Bearer だけ） |
| 資源サーバに Bearer で呼ぶ | `RsBearerE2E.ps1`（`SpRp_CLI_Batch`。断る側も。両方。信頼する認可サーバの組 2 つ（`-TrustedIssuers`）も。2.9 節） | 4 つの SPA（両方。断る側は `RsBearerE2E.ps1` が受け持つ） | — |
| ログアウト（RP-Initiated Logout） | `MvcOidcE2E.ps1` の `secret / logout`（戻りの `state` を書き換える対照 `LogoutState` も）と、`Mvc2E2E.ps1` の `oidc / logout`（`end_session` から戻ると、アプリの状態が消える。両方。#849） | 4 つの SPA（両方。2.8 節）。CLI には無い | **CLI は扱わない**（アプリの側に、ログアウトで消すサインインの状態（Cookie・セッション）が無い。#849） |

## 1. 計画と進み具合

| 系統 | アプリ | フロー | 状態 | 場所 |
|---|---|---|---|---|
| net | **EXE（CLI）** | **Device**・**PKCE** | **済** | [`DotNet/CLI/`](DotNet/CLI/) |
| net | **EXE（CLI。サーバで動くバッチを模す）** | **Client Credentials**・**JWT Bearer**・**ROPC**（非推奨） | **済**（#668。MPAS の自己テストから移した。4 節。#752 で、ROPC の refresh_token での更新を足した） | 同上 |
| net | **EXE（CLI2。net10.0 のみ。Open棟梁 の部品を使わない）** | **Device**・**PKCE**（Duende.IdentityModel.OidcClient） | **済**（#762。PAR・refresh_token の更新もライブラリの既定のまま。4.6 節） | [`DotNet/CLI2/`](DotNet/CLI2/) |
| net | EXE（CLI） | SAML2・AuthZCode・AuthNCode | 未（CLI には向かない。下記） | — |
| net | EXE（CLI、旧サンプル・net10.0 のみ） | Device・PKCE（LIR） | **済**（スタブに合わせた。4 節） | `Samples4NetCore/Legacy/CLI_sample/` |
| net | MVC | SAML2・AuthZCode・AuthNCode・PKCE・Device | **一部**：既存の `MVC_Sample`（C#・VB の net48、C# の net10.0）の外部ログイン（OIDC・SAML2）をスタブで通す（2.1 節）。専用のサンプルは未 | `Samples/`・`Samples4NetCore/` の `MVC_Sample` |
| net | **MVC（net10.0 のみ）** | **FAPI 1.0**（PAR ＋ 署名した Request Object ＋ 認可コード ＋ `private_key_jwt` ＋ PKCE ＋ mTLS の拘束（#859） / PKCE だけ（MPAS では断られる）、JARM）、**FAPI 2.0**（PAR・`/ros`（MPAS では断られる）＋ `private_key_jwt` ＋ PKCE、PAR ＋ `tls_client_auth`（MTLS）＋ PKCE、JARM）、**一般の OIDC**（PAR ＋ PKCE、`client_secret`・`private_key_jwt`。PAR なしも） | **済**（#668。MPAS の自己テストから移した。`private_key_jwt` と PKCE の併用は #670。FAPI 2.0 は #668 の追加。MultiPurposeAuthSite#512 の FAPI の強制への追随は #767。一般の OIDC は #772。4.2 節）。net48 は未 | [`DotNet/MVC/`](DotNet/MVC/) |
| net | **MVC2（net10.0 のみ。Open棟梁 の部品を使わない）** | **OIDC**（ASP.NET Core の OpenIdConnect。PAR ＋ PKCE、`client_secret`・`private_key_jwt`、RP-Initiated Logout）・**SAML2**（ITfoxtec。SP 起点） | **済**（#762。SAML2 は、Open棟梁 の部品の不適合を #763 で直して通った。4.3 節） | [`DotNet/MVC2/`](DotNet/MVC2/) |
| net | WebForms（net48 のみ） | 同上 | **一部**：既存の `WebForms_Sample`（C#・VB）の外部ログイン（OIDC・SAML2）をスタブで通す（2.1 節）。専用のサンプルは未 | `Samples/` の `WebForms_Sample` |
| net | WinForms | 同上 | **一部**：既存の WS クライアント（`WSClientWin_sample`・`WSClientWinCone_sample`、VB・.NET 10 版）の外部ログインを、ROPC から PKCE（LIR）に替えた。専用のサンプルは未 | `Samples/WS_sample/WSClient_sample/` ほか |
| browser | SPA（React・Blazor） | PKCE、RP-Initiated Logout | **済**（Bearer でのリソース アクセスを含む。4.1 節。#752 で、E2E（2.8.1 節）と refresh_token での更新を足した。#843 で RP-Initiated Logout を足した） | [`JS/Samples4SpRp/`](../../JS/Samples4SpRp/) |
| browser | **SPA（React。Open棟梁 の部品を使わない）** | **認可コード ＋ PKCE**（oidc-client-ts）、RP-Initiated Logout | **済**（#762。refresh_token での更新を含む。4.4 節） | [`JS/Samples4SpRp/SpRp_React2/`](../../JS/Samples4SpRp/SpRp_React2/) |
| browser | **SPA（Blazor。Open棟梁 の部品を使わない）** | **認可コード ＋ PKCE**（Blazor 標準の認証）、RP-Initiated Logout | **済**（#762。トークンの更新は、アプリから明示する口が無いので確かめていない（E2E も回さない。#843。見直しは #845）。4.5 節） | [`JS/Samples4SpRp/SpRp_Blazor2/`](../../JS/Samples4SpRp/SpRp_Blazor2/) |
| browser | SPA（React・Blazor） | **Hybrid（`code id_token`）**（**新しく使わない**） | **済**（#668。MPAS の自己テストから移した。4.1 節）。`code token`・`code id_token token` は扱わない（Implicit 相当） | 同上 |

> **CLI に SAML2・AuthZCode・AuthNCode を載せていないのは、秘密を守れないからである。**
> 認可コードを秘密（`client_secret`）で引き換えるのはコンフィデンシャル クライアント（サーバ側のアプリ）で、
> **CLI のようなネイティブ アプリは PKCE を使う**（RFC 8252 §8.4・§8.5）。SAML2 の SP もサーバ側に置くものである。
>
> **CLI の `cc`・`jwtbearer`・`ropc` だけは、秘密と鍵を設定ファイルに持つ**（コンフィデンシャル クライアント）。
> **利用者の端末に配る CLI ではなく、サーバで動くバッチを模したもの**である（4 節）。

## 2. IdP（MPAS スタブ）を動かす

**IdP のコンテナは `container\` の下に並べる。** 既定は MPAS のスタブ（`container\Stub`）。
**同じサンプル・同じ E2E を、Keycloak（`container\KCK`）でも通せる**（2.5 節）。

**スタブの定義は MPAS 側に在り、ここには起動の手順（[`container/Stub/StubCompose.ps1`](container/Stub/StubCompose.ps1)）と、
雛形に無いクライアントの設定（[`container/Stub/Samples4SpRp.stub.json`](container/Stub/Samples4SpRp.stub.json)）だけを置く。**
**`StubCompose.ps1` は、既定で `Samples4SpRp.stub.json` を渡す**（#668）。**雛形（`_appsettings.json`）のクライアントも、そのまま残る**（3 節）。
**スタブの使い方の一次情報は、MPAS の `container\Stub\README.md`** である。

**前提** : Docker（compose v2）、.NET 10 SDK、MPAS のリポジトリ（場所は `-MpasRoot` ＞ 環境変数 `OT_MPAS_PATH` ＞ `root\files\tools\PowerShell\RepoPaths\RepoPaths.csv`（無ければ雛形の `_RepoPaths.csv`）の既定。雛形は `C:\MultiPurposeAuthSite`。#652）、
リソース（`C:\root\files\resource`。`root\Readme.ja.md` の手順）。

```powershell
# 1. MPAS 側で、最初に一度だけ（publish と証明書。MPAS を更新したときも）
C:\MultiPurposeAuthSite\container\Stub\1_PublishStub.ps1

# 2. このリポジトリ側で、起動・停止する
cd root\programs\CS\Samples4SpRp\container\Stub
.\StubCompose.ps1                  # 起動（Samples4SpRp.stub.json を渡す）
.\StubCompose.ps1 -Action Config   # 設定の解決だけを見る（起動しない）
.\StubCompose.ps1 -Action Down     # 止めて消す（状態は残らない）
.\StubCompose.ps1 -MpasDefault     # MPAS の既定（appsettings.Stub.sample.json）で起動する（雛形に無いクライアントは居ない）
.\StubCompose.ps1 -Mtls            # クライアント証明書（MTLS）も受け付ける（FAPI2 の par_mtls。テスト専用。MultiPurposeAuthSite#351）
```

> **`-Settings` を付けずに MPAS 側の `2_DockerComposeUp.bat` や `docker compose` で起動すると、MPAS の既定の設定になる。**
> **雛形に無いクライアント（`SpRp_MVC`・`SPA_Hybrid` など）が居らず、スタブのエラー画面に「unauthorized_client / Invalid client_id.」が出る。**
> **起動は `StubCompose.ps1` で行う。** 起動の表示（`設定 : …`）で、どの設定を渡したかが分かる。

**起動の確認** : `https://localhost:44310/.well-known/openid-configuration` が 200 を返せばよい。

| 値 | 内容 |
|---|---|
| issuer・公開 URL | `https://localhost:44310`（MPAS のスタブの既定） |
| テスト利用者 | `tanaka@example.com` / `super_tanaka@example.com`（パスワードは、スタブの土台の `appsettings.json` の `TestUserPWD`。既定は MPAS の手元の `MultiPurposeAuthSiteCore/appsettings.json`） |
| クライアント | **MPAS の雛形に在るもの ＋ `Samples4SpRp.stub.json` で足したもの**（下の 3 節） |

- **起動・停止は、MPAS の `container\Stub\2_DockerComposeUp.bat`・`3_DockerComposeDown.bat` に任せる**（MPAS#340）。
  **publish の成果物が MPAS のソースより古ければ、起動のときに警告が出る**（起動は止めない）。出たら 1 をやり直す
- **MPAS のスタブと同じプロジェクト名（`mpas-stub`）で動く。** MPAS 側でスタブを別の設定で動かしているなら、先に止める
- **状態は残らない**（利用者・同意・セッションは、再起動で消える）
- **スタブの土台は、MPAS の手元の `appsettings.json`**（`STUB_APPSETTINGS`。**無ければ起動しない**）。
  クライアントの登録（`redirect_uri_saml` など）は、**雛形（`_appsettings.json`）と手元の `appsettings.json` の両方**に要る

## 2.1 外部ログインの E2E（[`E2E/ExternalLoginE2E.ps1`](E2E/ExternalLoginE2E.ps1)）

**WebApp のサンプル（C#・VB の MVC・WebForms）の外部ログイン（OIDC・SAML2）を、スタブで通す。**
**疎通テスト（`3_SmokeTest.ps1`）はフォーム ログインしか見ない**ので、外部ログインはここで見る。

```powershell
cd root\programs\CS\Samples4SpRp\E2E
.\ExternalLoginE2E.ps1                              # 5 対象 × 2 フロー（10 件）
.\ExternalLoginE2E.ps1 -Lang CS -Flow OIDC          # 絞る（-Only "net10.0" のように対象名の部分一致でも）
.\ExternalLoginE2E.ps1 -KeyRotation                 # 鍵の入れ替え（MVC_Sample net10.0 の OIDC。スタブを起こし直す。4.7 節）
.\ExternalLoginE2E.ps1 -Tamper                      # 書き換えた SAML の応答を ACS へ届ける（5 対象 × 8 件。SAML2 だけ。4.8 節）
.\ExternalLoginE2E.ps1 -Idp KCK -AssertionSigned    # Assertion だけを署名した応答でサインインする（5 対象 × 1 件。SAML2 だけ。Keycloak だけ。4.8 節）
```

| 対象 | 待ち受け | ホスト |
|---|---|---|
| `MVC_Sample (net48)`・`MVC_Sample (VB net48)` | `https://localhost:44334` | IIS Express（構成を生成する） |
| `MVC_Sample (net10.0)` | `https://localhost:44334` | Kestrel |
| `WebForms_Sample (net48)`・`WebForms_Sample (VB net48)` | `https://localhost:44333` | IIS Express（構成を生成する） |

**1 件で確かめること**
1. **対照**：ログインの前は、認証が要る画面（MVC `/Crud1/Index`、WebForms `Aspx/start/menu.aspx`）が 200 を返さない
2. 外部ログインのボタン（OIDC `external` / `btnButton2`、SAML2 `saml2` / `btnButton3`）で、スタブの `/authorize` / `/saml2request` へリダイレクトする
3. スタブのログイン画面・同意画面を、テスト利用者で通す
4. アプリへ戻り、**認証が要る画面が 200 を返す**

- **前提（起動はしない）** : スタブ、ASP.NET 状態サービス（WebForms）、ビルド。**SQL Server は要らない**（辿る画面は DB を読まない。#703）。
  **足りなければ終了コード 2**（0 = すべて OK、1 = NG あり）
- **戻り先は MPAS に登録された URL なので、アプリをその URL で動かす。** **ポートが使用中なら、その対象は NG**（Visual Studio で動かしていないか）
- **ブラウザの代わりは HttpClient**（リダイレクトは自分で辿る。**Cookie の入れ物は 1 つ** — スタブとアプリは同じ localhost なので、ブラウザと同じく Cookie を共有する）
- **SAML2 は、MPAS のクライアント（`MVC_Sample`・`WebForms_Sample`）に `redirect_uri_saml` が要る**（無いと「スタブから戻らない」で NG）
- **SAML2 の応答は、HTTP-POST Binding で返ることを確かめる**（#737）。IdP が返す自動送信のフォームを、その `action`（ACS）へ POST する（ブラウザなら onload で送られる）。
  **サンプルは要求で POST を求める**（SAML Profiles §4.1.2 の手順 5 は、応答の HTTP-Redirect を禁じる。MPAS は MultiPurposeAuthSite#445 から、要求によらず POST だけで返す）。
  Redirect で返ったら NG。**ACS に残した GET の経路は、どちらの IdP も通らない**（確かめていない）
- **IdP が別のサイトにある形を作る**（#738）。ボタンの応答で、途中の状態の Cookie（`exlogin_state`）が `SameSite=None; Secure` で出ることを確かめ、
  ボタンの後に、アプリのセッションの Cookie（MVC `mvc_session`、WebForms `ASP.NET_SessionId`）を捨てる（別のサイトからの戻りでは送られない）。
  **途中の状態をセッションに置いていると、戻りに失敗する。** HttpClient は `SameSite` を見ないので、**`SameSite` による振る舞いそのものは確かめていない**（ブラウザでは 2.6 節で確かめる。#743）。
  **セッション タイムアウトの検出用の Cookie は捨てない**ので、MVC の戻りの口が画面の基底クラスの中にあると、タイムアウトと誤って判定されて NG になる
  （戻りの口は、基底クラスを継がない `ExternalLoginController` に置いてある。#738）。**これは Keycloak でだけ表に出た。**
  スタブでは、MPAS（これも Open棟梁 の基盤で作られている）がサインインで同じ名前の検出用の Cookie を空にし、Cookie はポートで分かれないので、隠れていたと見ている。
  **2.6 節のブラウザの E2E は、アプリを `127.0.0.1` で開くので、スタブでも Cookie を共有せず、この型を拾う**（#745 で、戻りの口を戻して確かめた）

## 2.2 CLI のログインの E2E（[`E2E/CliLoginE2E.ps1`](E2E/CliLoginE2E.ps1)）

**CLI のサンプル（`SpRp_CLI`・`SpRp_CLI2` と、旧サンプルの `DAG_Login_CLI`・`LIR_Login_CLI`）のログインを、スタブで通す。**
CLI を起動し、表示された URL を、ブラウザの代わりに HTTP で辿る。
**ブラウザを使わないグラント（`cc`・`jwtbearer`・`ropc`。#668）は、CLI を起動して終わるのを待つだけ**である。

```powershell
cd root\programs\CS\Samples4SpRp\E2E
.\CliLoginE2E.ps1                                   # 14 対象 × 正常・対照（28 件）＋ SpRp_CLI の pkce の対照 2 件 × 2（#845）
.\CliLoginE2E.ps1 -Flow pkce -Only "net48"          # 絞る（-Flow は device / pkce / cc / jwtbearer / ropc / All。-SkipControl で対照を省く）
```

**`cc`・`jwtbearer`・`ropc` は、`Samples4SpRp.stub.json` を渡したスタブが要る**（クライアント `SpRp_CLI_Batch` と、ROPC を開ける設定。`StubCompose.ps1` の既定）。
`device`・`pkce` は、どちらの起動でも通る。

| 対象 | フロー | 起動のしかた |
|---|---|---|
| `SpRp_CLI (net48)`・`SpRp_CLI (net10.0)` | `device` | `device`（正常で refresh_token が返れば、client_id だけで更新・取り消しできることも見る。#768。スタブの登録には返らないので、Keycloak で確かめる） |
| `SpRp_CLI (net48)`・`SpRp_CLI (net10.0)` | `pkce` | `pkce --no-browser`（正常で refresh_token が返れば、client_id だけで更新・取り消しできることも見る。#768。スタブの登録には返らないので、Keycloak で確かめる） |
| `DAG_Login_CLI (net10.0)` | `device` | `login --yes` |
| `LIR_Login_CLI (net10.0)` | `pkce` | `login --no-browser` |
| `SpRp_CLI2 (net10.0)`（#762） | `device`・`pkce` | `device`・`pkce --no-browser`（`-Idp KCK` でも回る。PAR はライブラリの既定のまま。pkce の正常で refresh_token が返れば、更新まで通ることも見る） |
| `SpRp_CLI (net48)`・`SpRp_CLI (net10.0)` | `cc` | `cc` |
| `SpRp_CLI (net48)`・`SpRp_CLI (net10.0)` | `jwtbearer` | `jwtbearer` |
| `SpRp_CLI (net48)`・`SpRp_CLI (net10.0)` | `ropc` | `ropc tanaka`（パスワードは標準入力） |

**1 件で確かめること**

| フロー | 辿り方 | 正常 | 対照 |
|---|---|---|---|
| `device` | 表示された `verification_uri_complete` を開き、ログインして承認する | 終了コード 0、id_token の検証と UserInfo の行 | **拒否（Deny）する** → 終了コード 1、`access_denied` |
| `pkce` | 表示された認可要求の URL を開き、ログイン・同意する。**戻り（`http://localhost:12345/?code=…`）を、E2E が CLI の待ち受けへ届ける** | 同上 | **戻りの `state` を書き換える** → 終了コード 1、state の不一致 |
| `cc` | （辿らない） | 終了コード 0、access_token の行 | **秘密を書き換えた設定で動かす** → 終了コード 1、`invalid_client` |
| `jwtbearer` | （辿らない） | 同上 | **別の鍵（`SHA256RSA_Server.pfx`）で署名させる** → 終了コード 1、`invalid_client` |
| `ropc` | （辿らない） | 終了コード 0、access_token の行、id_token の検証と UserInfo の行。**refresh_token が返れば、更新して、新しい access_token で UserInfo を得た行**（更新の応答に id_token があれば、検証して `sub` が同じかも見る。OpenID Connect Core 1.0 §12.2。#752） | **違うパスワードを入れる** → 終了コード 1、`invalid_grant`（RFC 6749 §5.2。MPAS#443 より前のスタブは `access_denied`） |

- **対照が要るのは、確かめる処理を省いた実装でも、正常の側は通ってしまうため**
- **`SpRp_CLI` の `pkce` には、対照をもう 2 件回す**（秘密を持たないクライアントの PKCE。#845）。どちらも、E2E が認可要求の URL を書き換えてから開く。
  `SpRp_CLI2` は回さない（ライブラリの既定で PAR を使い、`code_challenge` が URL に載らない）。旧サンプルの `LIR_Login_CLI` も回さない
  | 対照 | すること | 期待 |
  |---|---|---|
  | `対照（code_challenge）` | `code_challenge` を別の値に替える | 終了コード 1、トークン要求が `invalid_grant`（RFC 7636 4.6） |
  | `対照（PKCE なし）` | `code_challenge`・`code_challenge_method` を除く（PKCE の格下げ） | 終了コード 1。IdP が、認可要求か、`code_verifier` を付けたトークン要求を断る（RFC 9700 2.1.1）。**スタブも Keycloak も、認可要求には code を返し、トークン要求を `invalid_grant` で断る** |
- **`cc`・`jwtbearer` の対照は、出力フォルダを `-OutputDir` に写し、設定ファイルだけを書き換えて動かす**（ビルドの成果物は変えない）。
  `jwtbearer` の別の鍵のパスワードは、スタブの土台の `appsettings.json` の `RsaPfxPassword`
- **対照は正常の後に回す。** MPAS は、クライアント認証と利用者のパスワードの**連続した**失敗を数え、5 回で断る（成功で消える。MPAS#305）
- **`ropc` の前に、スタブのログイン画面を一度開く。** MPAS は、アカウントの画面を初めて開いたときにテスト利用者を作るので、
  **スタブを起動した直後は、利用者が居ない**（`invalid_grant` になる。MPAS#443 より前は `access_denied`）
- **CLI の標準入力に BOM を書かせない**（Windows PowerShell 5.1 は、子プロセスの標準入力に BOM を書くことがある。`[Console]::InputEncoding` を BOM 無しにしている）
- **ブラウザを開かせない・対話をさせない**ために、サンプルのオプション（`--no-browser`・`--yes`）を使う（4 節）
- **前提（起動はしない）** : スタブ、ビルド（`CS\11_Build_SpRp_sample.bat`・`CS\5_Build_CLICore_sample.bat`）、
  **ポート 12345 が空いている**（どの CLI も同じ戻り先で待ち受けるので、**1 件ずつ動かす**）。SQL Server は要らない。
  **足りなければ終了コード 2**（0 = すべて OK、1 = NG あり）
- **CLI の出力は、1 件ごとに `-OutputDir`（既定 `%TEMP%\OpenTouryoE2E`）の `cli_*.log` に残す**
- **HTTP の部品（`New-Browser` など）は `ExternalLoginE2E.ps1` と同じ作り**だが、こちらは**戻り先（12345）へのリダイレクトの手前で止まる**

## 2.3 MVC（FAPI 1.0）の E2E（[`E2E/MvcFapi1E2E.ps1`](E2E/MvcFapi1E2E.ps1)）

**`SpRp_MVC`（4.2 節）の FAPI 1.0 のフローを、スタブで通す**（#668）。**スタブには、`SpRp_MVC` のクライアントを登録して起動する。**

```powershell
cd root\programs\CS\Samples4SpRp\container\Stub
.\StubCompose.ps1 -Mtls                               # 既定で Samples4SpRp.stub.json を渡す（SpRp_MVC ほか。雛形のクライアントも残る）。FAPI1 は mTLS で縛るので -Mtls が要る（#859）

cd ..\E2E
.\MvcFapi1E2E.ps1                                  # 5 つのフロー × 正常・対照（スタブ 8 件。Keycloak は 10 件。2.5 節）
.\MvcFapi1E2E.ps1 -Only "pkce" -SkipControl        # 絞る（ケース名の部分一致）
```

| flow / response_mode | 正常 | 対照（書き換えると NG になること） |
|---|---|---|
| `oauth2` / `query` | access_token を得る（**スタブでは、IdP が断ることを見る**。対照 `NonJarm`） | `state` を書き換える |
| `oidc` / `query` | ＋ id_token の検証・UserInfo（`sub` の一致）（スタブでは同上） | `state` を書き換える |
| `oidc` / `query.jwt`（JARM） | 同上 | 応答（JWT）の署名を書き換える / **素の応答（`code`・`state`）に落とす** |
| `pkce` / `query` | 同上（**どの IdP でも、IdP が断ることを見る**。対照 `PublicClient`。#771） | 無し（code まで進まない） |
| `pkce` / `query.jwt` | 同上 | 同上 |
| `oidc` / `query.jwt`（`NoCert`） | **IdP が断ることを見る**：証明書を載せずにアプリを起こし直し、トークン要求が断られる（証明書に縛れない。FAPI 1.0 Advanced §5.2.2 の 5。#848） | — |

- **戻り（スタブ → アプリ）のリダイレクトの手前で止め、URL を書き換えてからアプリへ届ける**
- **`oauth2`・`oidc` は、署名した Request Object を PAR に預ける**ので、**認可要求が `client_id`・`request_uri` だけであることを見る**（2.4 節と同じ。#767）。
  トークンはクライアント証明書に縛られる（mTLS。アプリが `cnf.x5t#S256` を自分の証明書の指紋と比べ、結果の画面に出す。E2E は、その表示も確かめる。#859）
- **PKCE（#670）：どの flow も `code_challenge`（S256）を送る。** `pkce` は、認可要求に付くことを見る（`oauth2`・`oidc` では、Request Object の中にある）。
  対照の `code_challenge` の書き換えは、アプリ → IdP の認可要求で行う（code が別の値に結び付くので、アプリが正しい `code_verifier` を送っても `invalid_grant` で断られる）。
  **`oauth2`・`oidc` には、この対照が無い**（署名した Request Object の中なので、書き換えると署名が合わない。#767 で外した）。
  **`pkce` も、どの IdP でも認可要求の段で断られるので、今は回らない**（#771）。
  **アプリが `code_verifier` を送らなくなれば、正常の側が落ちる**（IdP は、`code_challenge` 付きの code の引き換えに `code_verifier` を求める。`private_key_jwt` でも同じ）
- **スタブの IdP の対照**（MultiPurposeAuthSite#512 からの MPAS は、fapi1 の登録に FAPI 1.0 Advanced §5.2.2 を強制する。#767）
  - `NonJarm`（`oauth2`・`oidc` の `query`）：JARM でない認可要求を、**PAR の口で** `invalid_request` で断る（MPAS#381）。アプリは預けられず、結果の画面で NG を出す
  - `PublicClient`（`pkce`）：署名した Request Object を伴わない認可要求を、`/authorize` が `invalid_request` で断る（MPAS#498。公開クライアントは鍵を持たない。
    FAPI 1.0 Advanced は公開クライアントを認めない（16））。**Keycloak も、realm の client policy で `invalid_client` で断る**（#771。2.5 節）
- **対照は、NG になり、しかも狙った確認（理由の文言）で落ちたことを見る**（別の理由で落ちたのなら、狙いは確かめられていない）
- **設定を替える対照（`NoCert` など）は、正常のケースの後に、アプリを起こし直して回す**（#848。`MvcOidcE2E.ps1` の #845 と同じ形）。
  替える値はコマンド ラインの引数（`--appSettings:<キー>=<値>`）で渡す（環境変数より優先する。PowerShell 5.1 では、環境変数に空の値を入れると変数ごと消えるので、証明書を載せない設定を渡せない）。
  断ったときのエラーは IdP ごとに違う（スタブ：`invalid_request A client certificate is required`。Keycloak：`invalid_grant Client Certification missing for MTLS HoK Token Binding`）
- **前提（起動はしない）** : スタブ（`StubCompose.ps1` の既定 = `Samples4SpRp.stub.json`）、ビルド（`CS\11_Build_SpRp_sample.bat`）、**ポート 44336 が空いている**。
  SQL Server は要らない。**足りなければ終了コード 2**（0 = すべて OK、1 = NG あり）
- **スタブを `-MpasDefault`（または MPAS 側のバッチ）で起動していると、`SpRp_MVC` のクライアントが無いので「スタブのエラー画面」で NG**。
  2.1・2.2 の E2E は、どちらの起動でも通る（雛形のクライアントは残る）
- **アプリのログは `-OutputDir`（既定 `%TEMP%\OpenTouryoE2E`）の `app_SpRp_MVC.log`**

## 2.4 MVC（FAPI 2.0）の E2E（[`E2E/MvcFapi2E2E.ps1`](E2E/MvcFapi2E2E.ps1)）

**`SpRp_MVC`（4.2 節）の FAPI 2.0 のフローを、スタブで通す**（#668 の追加）。前提と起動は 2.3 節と同じ。

```powershell
cd root\programs\CS\Samples4SpRp\E2E
.\MvcFapi2E2E.ps1                                  # 4 つのフロー × 正常・対照（9 件）
.\MvcFapi2E2E.ps1 -Only "par" -SkipControl         # 絞る（ケース名の部分一致）
.\MvcFapi2E2E.ps1 -Mtls                            # par_mtls（tls_client_auth）も回す（14 件。スタブは StubCompose.ps1 -Mtls で起動する）
```

| flow / response_mode | 正常 | 対照（NG になること） |
|---|---|---|
| `par` / `query` | id_token の検証・UserInfo（`sub` の一致） | `state` を書き換える / **使った `request_uri` を使い回す** / **認可要求の `client_id` を書き換える** |
| `par` / `query.jwt`（JARM） | 同上 | 応答（JWT）の署名を書き換える / 素の応答に落とす |
| `ros` / `query` | **IdP が断ることを見る**（対照 `Ros`。fapi2 の登録は、PAR を使わない認可要求を `invalid_request` で断る。MultiPurposeAuthSite#497。#767） | — |
| `par_mtls` / `query`・`query.jwt`（**`-Mtls` のときだけ**） | 同上 | `state` を書き換える |
| `par` / `query`（`NoDPoP`） | **IdP が断ることを見る**：DPoP の証明を付けずにトークン要求を送る（サンプルの E2E 用の設定 `SpRp_Fapi2OmitDPoPForE2E`。4.2 節。FAPI 2.0 Security Profile §5.3.2.1。#848） | — |
| `par_mtls` / `query`（`NoCert`・`WrongCert`。**`-Mtls` のときだけ**） | **IdP が断ることを見る**：証明書を載せない / 登録と違う証明書（`SHA256RSA_Client.pfx`。`CN=x`）でアプリを起こし直し、PAR のクライアント認証（`tls_client_auth`）が断られる（RFC 8705 §2。#848） | — |

- **`par_mtls` は、スタブが証明書を受け付けるときだけ通る**（`StubCompose.ps1 -Mtls`）。**既定のスタブでは、PAR が `invalid_client` で断られる**（証明書で認証していることの確かめになる。2026/11/10 に確かめた）
- **正常の側で、認可要求が `client_id`・`request_uri` だけであることを見る**（値は、預けた署名付きの Request Object の中にある。RFC 9126 §4）
- **IdP の側の対照**（Reuse・ClientId）は、**`code` を持った戻りがアプリに届かなければ OK**（スタブのエラー画面か、`error` を持った戻り）。
  `request_uri` は 1 回だけ使うべき（RFC 9126 §4）。`client_id` は、預けたものと一致しなければならない
- **設定を替える対照（`NoDPoP`・`NoCert`・`WrongCert`）は、2.3 節と同じく、正常のケースの後に、アプリを起こし直して回す**。断ったときのエラーは IdP ごとに違う
  （`NoDPoP`：スタブは `invalid_request A sender-constrained access token …`、Keycloak は `invalid_request DPoP proof is missing`。
  `NoCert`・`WrongCert`：スタブは `invalid_client`、Keycloak は `invalid_request Authentication failed.`）
- **アプリのログは `-OutputDir` の `app_SpRp_MVC_Fapi2.log`**

- **スタブは、OpenTouryoProject/MultiPurposeAuthSite#352（fapi2 の id_token の中の JWS の `kid`）を直した作りが要る**（2026/11/10 以降。MPAS の `container\Stub\1_PublishStub.ps1` で作り直す）。
  それより前の作りでは、中の JWS の `kid` がクライアントの鍵を指し、正常の側が「id_token の kid の鍵を、jwks_uri から引けません」で NG になる

### 2.4.1 MVC（一般の OIDC）の E2E（[`E2E/MvcOidcE2E.ps1`](E2E/MvcOidcE2E.ps1)）

**`SpRp_MVC`（4.2 節）の一般の OIDC（`Oidc`。FAPI でない、コンフィデンシャル クライアント ＋ PKCE ＋ PAR）を、スタブで通す**（#772）。前提と起動は 2.3 節と同じ。

```powershell
cd root\programs\CS\Samples4SpRp\E2E
.\MvcOidcE2E.ps1                     # 3 つのフロー × 正常・対照・更新・取り消し・ログアウト（14 件。Keycloak も同じ）
.\MvcOidcE2E.ps1 -Only pkjwt         # 絞る（ケース名の部分一致）
.\MvcOidcE2E.ps1 -Idp KCK            # Keycloak で回す（2.5 節）
```

**ケースは、Open棟梁 の部品を使わない `SpRp_MVC2` の E2E（`Mvc2E2E.ps1`。2.7 節）の OIDC のケースと 1 対 1 にした**（ライブラリ 2 つ × IdP 2 つで対称にする。#772）。

| `SpRp_MVC`（`MvcOidcE2E.ps1`） | `SpRp_MVC2`（`Mvc2E2E.ps1`） | 正常 | 対照（NG になること） |
|---|---|---|---|
| `secret`（PAR ＋ `client_secret_post`） | `oidc` | id_token の検証・UserInfo（`sub` の一致） | 戻りの `state` を書き換える（アプリが断る）/ 認可要求の `request_uri` を書き換える（IdP が断る） |
| `pkjwt`（PAR ＋ `private_key_jwt`） | `oidc-pkjwt` | 同上 | 登録と違う鍵で `client_assertion` に署名する（PAR の要求を IdP が断る。`WrongKey`。#845） |
| `secret_nopar`（PAR なし ＋ `client_secret_post`） | `oidc-nopar` | 同上（認可要求に `code_challenge`（S256）が載る） | `code_challenge` を書き換える（トークン要求が `invalid_grant` で断られる）/ 秘密を書き換える（トークン要求を IdP が断る。`WrongSecret`。#845） |
| `secret / refresh`・`pkjwt / refresh` | `oidc / refresh`・`oidc-pkjwt / refresh` | サインインの後、結果の画面の「更新」で、サインインと同じ方法で認証して refresh_token で更新する（access_token が入れ替わり、新しい access_token の UserInfo の `sub` が同じ。RFC 6749 §6。#845） | —（更新の対照は回さない。冒頭の「クライアントの種別ごとの確かめ」） |
| `secret / revoke`・`pkjwt / revoke` | `oidc / revoke`・`oidc-pkjwt / revoke` | サインインの後、結果の画面の「取り消し」で、サインインと同じ方法で認証して refresh_token を取り消す（`token_type_hint=refresh_token`。RFC 7009 §2.1）。**その後の「更新」を IdP が `invalid_grant` で断る**（取り消しの応答は、無効なトークンでも 200 なので、更新で確かめる。§2.2。#847） | — |
| `secret / logout` | `oidc / logout` | サインインの後、結果の画面の「ログアウト」で、IdP の `end_session` へ行き（`id_token_hint`・`post_logout_redirect_uri`・`state`）、戻ると、アプリの状態が消えている（`SpRp_MVC` は、その後の「更新」がセッションに refresh_token が無いので断られる。OpenID Connect RP-Initiated Logout 1.0 §2・§3。#849） | `SpRp_MVC` だけ：ログアウトの戻りの `state` を書き換える（アプリが断る。`LogoutState`。`SpRp_MVC2` はライブラリが照合する） |

| E2E | スタブ | Keycloak |
|---|---|---|
| `MvcOidcE2E.ps1`（`SpRp_MVC`） | 14 件 | 14 件 |
| `Mvc2E2E.ps1 -Only oidc`（`SpRp_MVC2`） | 13 件 | 13 件 |

- **対称でないところ**：`SpRp_MVC2` の SAML2 は、`SpRp_MVC` に無い。ログアウトの `state` の対照は、`SpRp_MVC` にだけある（`SpRp_MVC2` はライブラリが照合する。#849）。
  **応答の受け方**も違う（`SpRp_MVC` はクエリ、`SpRp_MVC2` は form_post。ライブラリの既定）
- **正常の側で、PAR の認可要求が `client_id`・`request_uri` だけであること、PAR なしの認可要求に `code_challenge`（S256）が載ることを見る**
- **`code_challenge` の対照は PAR なしで行う**（PAR では、PKCE は裏の通信に載るので、ブラウザの側から書き換えられない。`Mvc2E2E.ps1` と同じ）
- **誤った秘密・鍵の対照（`WrongSecret`・`WrongKey`。#845）は、設定を環境変数で差し替えて、アプリを起こし直して回す**（秘密を持つクライアントの認証。
  秘密は `secret_nopar` のトークン要求で、鍵は `pkjwt` の PAR の要求で断られる）。**理由は IdP によって違う**（スタブは `invalid_client`。
  Keycloak は、トークン要求では `unauthorized_client`、PAR の要求では `invalid_request`（Authentication failed.）。2.5 節）。
  `SpRp_MVC2` は、PAR が断られると ASP.NET Core の OIDC が例外にするので（`Login` が 500）、理由をアプリのログから読む
- **アプリのログは `-OutputDir` の `app_SpRp_MVC_Oidc.log`**

## 2.5 IdP を Keycloak にする（[`container/KCK/`](container/KCK/)）

**MPAS のスタブで通している E2E を、別の IdP（Keycloak）でも通す。** MPAS だけに合わせた作りになっていないかを確かめるためである。
**スクリプトは同じで、`-Idp KCK` を付けるだけ**（URL・画面・サンプルの設定の違いは [`E2E/Idp.ps1`](E2E/Idp.ps1) にまとめた）。
**ケースと対照は、IdP によって違うところがある。** 一覧は下の「スタブとの違い」の表と「IdP ごとのケースの数」（#726）。

```powershell
cd root\programs\CS\Samples4SpRp\container\KCK
.\KckCompose.ps1                   # 起動（証明書を書き出し、Discovery が 200 になるまで待つ）
.\KckCompose.ps1 -Action Down      # 止めて消す（状態は残らない）

cd ..\..\E2E
.\CliLoginE2E.ps1 -Idp KCK         # device・pkce・cc・ropc（jwtbearer は回さない。下記）
.\MvcFapi1E2E.ps1 -Idp KCK         # FAPI 1.0（10 件）
.\MvcFapi2E2E.ps1 -Idp KCK -Mtls   # FAPI 2.0（par 8 件 ＋ par_mtls 5 件。ros は回さない。下記）
.\MvcOidcE2E.ps1 -Idp KCK         # 一般の OIDC（6 件。2.4.1 節）
.\ExternalLoginE2E.ps1 -Idp KCK    # 外部ログイン（OIDC・SAML2 の 10 件）
.\BrowserLoginE2E.ps1 -Idp KCK     # 外部ログインの戻りを、ヘッドレス ブラウザで（2.6 節。3 対象 × 3 件）
.\Mvc2E2E.ps1 -Idp KCK            # Open棟梁 の部品を使わない RP（2.7 節。OIDC の 7 件。SAML2 は回さない）
.\Spa2E2E.ps1 -Idp KCK             # SPA（2.8 節。React2・Blazor2・React・Blazor × chromium の 48 件。リソース サーバも起動する）
.\RsBearerE2E.ps1 -Idp KCK         # 資源サーバを Bearer で呼ぶ（2.9 節。5 件。ブラウザは使わない）
```

| 値 | 内容 |
|---|---|
| 版 | `quay.io/keycloak/keycloak:26.8.1`（**固定**。`docker-compose.yml`）。`start-dev`、メモリは 1 GiB まで（起動して約 600 MiB） |
| issuer | `https://localhost:44320/realms/sprp`（Discovery は `…/.well-known/openid-configuration`） |
| 証明書 | **ASP.NET Core の開発用証明書**（`dotnet dev-certs https`）を `cert\` に書き出して使う（この PC で信頼済み。`cert\` は `.gitignore` の対象） |
| クライアント証明書（MTLS） | **常に受け付ける**（`https-client-auth=request`。求めるが、無くても通す）。信頼するのは、テスト用の `SHA256RSAClientCert.cer`（自己署名の `CN=MPAS Test Client`）と、E2E の対照 `WrongCert` の `SHA256RSA_Client.cer`（自己署名の `CN=x`）だけ（後者は、TLS で断らずに通し、登録の Subject DN と合わないことで断られるのを見るため。#848） |
| 利用者・クライアント | [`realm/sprp-realm.json`](container/KCK/realm/sprp-realm.json)。**クライアントは、スタブと同じ client_id・戻り先・秘密・公開鍵**で登録してある |
| テスト利用者 | `tanaka`（`tanaka@example.com`）と、**Device の拒否に使う `deny_tanaka`**。パスワードは realm の定義（**テスト専用**）。**既定のロール（`default-roles-sprp`）を明示して付けてある**（realm の JSON で取り込む利用者には付かず、`offline_access` を求める `SpRp_MVC2` が `not_allowed`（Offline tokens not allowed for the user or client）で断られた。#762） |
| 管理コンソール | `https://localhost:44320/admin/`（`admin` / `admin`。**テスト専用**） |

**サンプルの設定は変えない。** E2E が、`SpRp_Issuer`・`SpRp_DiscoveryUri` だけを差し替えて動かす。
**外部ログインのサンプル（`MVC_Sample`・`WebForms_Sample`）は、口を Discovery ではなく設定から読む**ので、口（認可・トークン・UserInfo・JWK・SAML2 のメタデータ）も差し替える（値は [`E2E/Idp.ps1`](E2E/Idp.ps1) の `WebConfig`）。

| サンプル | 差し替え方 |
|---|---|
| CLI（`SpRp_CLI`・`DAG_Login_CLI`・`LIR_Login_CLI`） | 出力フォルダを `-OutputDir` に写し、設定ファイル（`appsettings.json` / `SpRp_CLI.exe.config`）の 2 つの値を書き換える（**対照の写しと同じ仕組み**） |
| MVC（`SpRp_MVC`） | 環境変数 `appSettings__SpRp_Issuer`・`appSettings__SpRp_DiscoveryUri`（ASP.NET Core の構成は、環境変数が `appsettings.json` より優先する） |
| 外部ログイン（net48。IIS Express） | サイトのフォルダ（`obj` を除く）を `-OutputDir` に写し、写しの `app.config` の値を書き換える（IIS Express はソースのフォルダで動くため） |
| 外部ログイン（net10.0 の `MVC_Sample`） | 環境変数 `appSettings__<キー>`（`Host.CreateDefaultBuilder` が環境変数を構成に含める） |
| MVC2・CLI2（`SpRp_MVC2`・`SpRp_CLI2`。#762） | 環境変数 `SpRp__Authority`（IdP の issuer だけ。`SpRp_CLI2` は `Settings.Load` が読む） |
| SPA2（`SpRp_React2`。#762） | **ビルドの mode** で選ぶ（`npm run build -- --mode kck` で `.env.kck` の `VITE_SPRP_AUTHORITY`） |
| SPA2（`SpRp_Blazor2`。#762） | **ビルドの環境名** で選ぶ（`dotnet build -p:WasmApplicationEnvironmentName=KCK` で `wwwroot/appsettings.KCK.json` の `SpRp:Authority`）。**.NET 10 は環境名をビルドで決める**（既定は `Development`。開発サーバの `ASPNETCORE_ENVIRONMENT` は効かない） |
| SPA（`SpRp_React`。#752） | **ビルドの mode** で選ぶ（`npm run build -- --mode kck` で `.env.kck`。**口の URL ごと**：`VITE_SPRP_ISSUER`・`VITE_SPRP_AUTHORIZE`・`VITE_SPRP_TOKEN`・`VITE_SPRP_USERINFO`。Keycloak は口の形が MPAS と違う） |
| SPA（`SpRp_Blazor`。#752） | **ビルドの環境名** で選ぶ（`-p:WasmApplicationEnvironmentName=KCK` で `wwwroot/appsettings.KCK.json` の `SpRp` 節。口の URL ごと。`Constants.Configure` が読む） |
| リソース サーバ（`ASPNETWebService`。SPA が Bearer で呼ぶ。#752） | 環境変数 `appSettings__SpRp_Issuer`・`appSettings__SpRp_JwkSetUri`（`Spa2E2E.ps1` が起動するときに渡す） |

**スタブとの違い**（E2E が IdP ごとに分けているところ）

| 違い | スタブ | Keycloak |
|---|---|---|
| 画面 | `LoginForm`・`submit.Grant` | `kc-form-login`・`/login-actions/consent`（`accept` / `cancel`） |
| Device の承認・拒否 | 確認画面（Allow / Deny） | **ログインの後の同意画面**。**Keycloak は同意を利用者ごとに覚える**ので、拒否（対照）は同意したことの無い `deny_tanaka` で行う |
| cc の対照の理由 | `invalid_client` | **`unauthorized_client`**（Keycloak の応答） |
| ropc の対照の理由 | `invalid_grant`（MPAS#443 から。以前は `access_denied`） | `invalid_grant`（**同じ**） |
| ropc の refresh_token（#752） | **出さない**（MPAS の ROPC の応答は refresh_token を付けない。RFC 6749 §4.3.3 で任意。更新は確かめない） | **出す**（E2E は、Open棟梁 の部品の `UpdateAccessTokenByRefreshTokenAsync`（Basic）で更新し、UserInfo まで呼べることを確かめる） |
| `jwtbearer` | 回す | **回さない**（Keycloak に、JWT Bearer の認可グラント（RFC 7523 §2.1）が無い。クライアント認証の `private_key_jwt` はある） |
| `SpRp_MVC2` の SAML2（#762） | 回す | **回さない**（realm に、`SpRp_MVC2` の SAML2 の client を登録していない） |
| PKCE の対照（`code_challenge` の書き換え）の応答（`SpRp_React2`・`SpRp_Blazor2`・`SpRp_React`・`SpRp_Blazor`） | 400、`invalid_grant`・`Invalid code_verifier.` | 400、`invalid_grant`・`PKCE verification failed: Code mismatch`（E2E は `invalid_grant` で見る） |
| SPA の access_token の `aud`（`SPA_Application`・`SPA_Hybrid`。#752） | client_id が入る（リソース サーバは `aud` を `OAuth2AndOidcClientIDs` と照合する） | **既定では入らない**ので、realm の 2 つのクライアントに audience mapper（`aud` ＝ client_id）を足した |
| 資源サーバに送る access_token の `typ`（#844） | `at+jwt`（RFC 9068 2.1） | **既定では `JWT`** なので、資源サーバを呼ぶクライアント（`SPA_Application`・`SPA_Hybrid`・`SpRp_React2`・`SpRp_Blazor2`・`SpRp_CLI_Batch`・`SpRp_RS_Outsider`）に属性 `access.token.header.type.rfc9068` を付けた（資源サーバは `typ` を確かめる。2.9 節） |
| `SpRp_CLI_Batch` の access_token の `aud`（#844） | client_id が入る | **既定では入らない**ので、audience mapper（`aud` ＝ client_id）を足した（`SpRp_RS_Outsider` も同じ） |
| SPA の Hybrid（`SPA_Hybrid`。#752） | `redirect_uri_token` に戻り先を登録（`Samples4SpRp.stub.json`） | **Implicit を開ける**（`implicitFlowEnabled`。Keycloak は、`response_type` に `id_token` を含む要求に、それを求める） |
| form_post の画面（`SpRp_MVC2`） | 小文字のタグ | **大文字のタグ**（`<FORM METHOD="POST" …>`。E2E は大文字・小文字を区別せずに読む） |
| `private_key_jwt` の `kid`（`SpRp_MVC2`） | `kid` が登録と違っても受ける（登録の `kid` は、`SpRp_MVC` と同じ `EsH_…` で、RFC 7638 の値ではない） | **`kid` で鍵を選ぶ**（realm の `SpRp_MVC2_PKJWT` は、同じ公開鍵を、サンプルが付ける RFC 7638 の `kid` で登録した） |
| `Device_Client` の PKCE | — | **強制しない**（Keycloak は、PKCE を強制したクライアントには、Device の要求にも `code_challenge` を求める。`pkce` は S256 を付けて送る） |
| FAPI1 の `response_mode=query`（JARM でない認可要求） | **IdP が断ることを見る**（対照 `NonJarm`。MPAS#381 から、fapi1 の登録は JARM の認可要求だけを受ける。FAPI 1.0 Advanced §5.2.2 の 2。`oauth2`・`oidc` は PAR の口で断られる。state・code_challenge の書き換えは省く） | 正常に通す（client policy から、`response_mode=jwt` だけを受ける確かめ（`secure-response-type`）を外した。サンプルは JARM を `query.jwt` で求めるが、Keycloak の確かめは `jwt` しか受けない。FAPI 1.0 Advanced §5.2.2 の 2 は `jwt` と書き、JARM §2.3.4 では、`code` の `jwt` は `query.jwt` と同じ。#771） |
| FAPI1 の `pkce`（公開クライアント。平文のクエリ） | **IdP が断ることを見る**（対照 `PublicClient`。MultiPurposeAuthSite#498 から、fapi1 の登録は署名した Request Object を求める。#767。書き換えの対照は省く） | **IdP が断ることを見る**（対照 `PublicClient`。client policy の `confidential-client`。エラーは `invalid_client`。#771） |
| FAPI1 の PAR・mTLS の拘束（`oauth2`・`oidc`。#767・#859） | 署名した Request Object・送信者の拘束・クライアント認証を強制する（MPAS#498・#499・#500） | **client policy で強制する**（署名した Request Object・`private_key_jwt`・PS256 など。#771）。**送信者の拘束は、組み込みと同じ mTLS**（`holder-of-key-enforcer`。登録で `tls.client.certificate.bound.access.tokens` を `true` にした。client policy の自動設定は realm の取り込みでは働かないので、FAPI2 の `par_mtls` と同じく登録に書く。FAPI 1.0 Advanced §5.2.2 の 5。#771 では DPoP にしていたが、#859 で仕様の形に戻した） |
| 同意画面の送信先 | **フォームの `action`（`<認可の口>/consent`）**（MPAS#359 から。認可の URL へ送ると `invalid_request`（A parameter is included more than once.）。E2E は `Idp.ps1` の `Get-StubConsentUrl` で読む。#710） | `kc-form-login`・`/login-actions/consent` |
| FAPI2 の `ros` | **IdP が断ることを見る**（対照 `Ros` 1 件。MultiPurposeAuthSite#497 から、fapi2 の登録は PAR を求める。#767） | **回さない**（`/ros` は MPAS 独自。Keycloak の Discovery に `request_object_endpoint` が無い） |
| FAPI2 の DPoP（`par`） | **縛れないトークン要求を断る**（fapi2 の登録。`invalid_request`。MultiPurposeAuthSite#429）。`SpRp_MVC` は DPoP の証明を付けるので通る（#725） | **組み込みの `fapi-2-dpop-security-profile` を当て、登録で DPoP を必須にした**（#771）。UserInfo は、DPoP の証明の無い要求を断る（`dpop-bind-enforcer`）。**証明の無いトークン要求は `invalid_request`（DPoP proof is missing）で断る**（E2E の対照 `NoDPoP`。#848） |
| FAPI2 の `par_mtls` | `StubCompose.ps1 -Mtls` で起動したとき | **常に**（`-Mtls` を付けるだけ）。登録は `client-x509`（Subject DN と発行者の DN を照合）。client policy は組み込みの `fapi-2-security-profile`（mTLS の拘束を含む）。**登録で `tls.client.certificate.bound.access.tokens` を `true` にした**（client policy の自動設定は realm の取り込みでは働かず、無いとトークンに `cnf` が付かないので、UserInfo の拘束の確かめで断られる。#835。DPoP の `dpop.bound.access.tokens` と同じ。#771）。証明書を載せない UserInfo の要求は 401 で断られる（26.8.1 で、手元で確かめた。E2E のケースの外）。証明書を載せない・登録と違う証明書の PAR は、クライアント認証で断られる（E2E の対照 `NoCert`・`WrongCert`。#848） |
| FAPI2 の id_token | 暗号化（JWE。RSA-OAEP・A256GCM） | **同じく暗号化させる**（同じ公開鍵を `use=enc` でも登録した）。PAR は必須にしてある |
| FAPI2 の IdP の対照（Reuse・ClientId） | スタブのエラー画面 | Keycloak の「Invalid Request」（400）。理由はサーバのログ（`PAR not found, not issued or used multiple times`・`PAR was issued for a different client`） |
| 外部ログインの SAML2 の Audience | **SP の entityID**（MPAS#389 から。以前は ACS の URL）。サンプルの既定の `SpRp_Saml2SpEntityId`（`http://` ＋ client_id）のままで通る | **SP の entityID**（SAML 2.0 Profiles §4.1.4.2）。E2E が、対象ごとに `SpRp_Saml2SpEntityId` を `http://` ＋ client_id に差し替える（#693。既定値と同じ） |
| 外部ログインの SAML2 の SP の登録 | — | `http://` ＋ client_id。要求の署名を確かめ、`mail` の属性を出す。**`saml.authnstatement` を `true` にする**（JSON で取り込むと既定で入らず、assertion に `AuthnStatement` が無くなる。Profiles §4.1.4.2 で必須） |
| 外部ログインの SAML2 の応答の Binding | **HTTP-POST だけ**（MultiPurposeAuthSite#445 から。要求の `ProtocolBinding` によらない） | **要求の `ProtocolBinding` に従う**（`saml.force.post.binding` は `false`）。サンプルが POST を求めるので POST で返る。ACS は `saml_assertion_consumer_url_post` にも登録した（#737） |

**IdP ごとのケースの数**（CI の run 46185688565。どれも NG は 0 件。数は E2E の結果の表の件数で、前提の確かめを含まない。**FAPI の 2 行は #848 の後、`Mvc2E2E.ps1` は #847 の後、`MvcOidcE2E.ps1` は #849 の後に、手元で回した数**）

| E2E（ジョブ） | スタブ | Keycloak | 差の理由（上の表） |
|---|---|---|---|
| `MvcFapi1E2E.ps1`（linux-stub・linux-kck） | 8 件 | 10 件 | FAPI1 の `response_mode=query`（スタブは、`oauth2`・`oidc` の query の正常 2 件を対照 `NonJarm` に替え、query の `State` の対照 2 件を省く）。`pkce` は、どちらも対照 `PublicClient` 2 件（#771）。`NoCert` は、どちらも 1 件（#848） |
| `MvcFapi2E2E.ps1 -Mtls`（同上） | 14 件 | 13 件 | FAPI2 の `ros`（スタブだけ、IdP が断る対照 1 件。Keycloak では回さない） |
| `MvcOidcE2E.ps1`（同上。この run の後に足した。#772） | 14 件 | 14 件 | 無し（誤った秘密・鍵の対照 2 件と更新 2 件は #845、取り消し 2 件は #847、ログアウト 2 件は #849） |
| `CliLoginE2E.ps1`（同上。net10.0） | 20 件 | 18 件 | `jwtbearer`（2 件。Keycloak では回さない）。**この run の後に `SpRp_CLI2`（#762。スタブ・Keycloak とも 4 件）と、`SpRp_CLI` の PKCE の対照 2 件（#845）を足した** |
| `Mvc2E2E.ps1`（同上。この run の後に足した。#762） | 18 件 | 13 件 | `SpRp_MVC2` の SAML2（5 件。Keycloak では回さない） |
| `ExternalLoginE2E.ps1 -Lang CS`（同上。net10.0） | 2 件 | 2 件 | 無し |
| `RsBearerE2E.ps1`（同上。この run の後に足した。#844） | 5 件 | 5 件 | 無し |
| `ExternalLoginE2E.ps1 -Only 'net48'`（win-stub・win-kck） | 8 件 | 8 件 | 無し |
| `CliLoginE2E.ps1 -Only 'net48'`（win-stub だけ） | 12 件 | — | win-kck では回さない（CLI の Keycloak の回は linux-kck の net10.0） |

- **件数が同じでも、対照の理由が違うことがある**（cc の `invalid_client` / `unauthorized_client`。上の表）
- **ケースの数に出ない違いもある**（FAPI1 の送信者の拘束の方式。上の表）。E2E が見るのは、サンプルが連携できるかであって、IdP どうしが揃っているかではない

**IdP どうしの結果を比べる**（[`E2E/CompareIdpE2E.ps1`](E2E/CompareIdpE2E.ps1)。#726）

```powershell
cd root\programs\CS\Samples4SpRp\E2E
.\MvcFapi2E2E.ps1 -Mtls -OutputDir $env:TEMP\e2e_stub            # スタブで回す（結果は e2e_MvcFapi2E2E.json にも残る）
.\MvcFapi2E2E.ps1 -Mtls -Idp KCK -OutputDir $env:TEMP\e2e_kck    # Keycloak で回す（コンテナは 1 つずつ起動する）
.\CompareIdpE2E.ps1 -StubDir $env:TEMP\e2e_stub -KckDir $env:TEMP\e2e_kck
```

- **E2E の 4 本は、結果を `-OutputDir` の `e2e_<E2E>.json` にも書く**（`Idp.ps1` の `Write-E2EResult`。ケースの名前・結果・絞り込み・OS）
- **片方の回にしか無いケースは、[`E2E/IdpCaseDiff.psd1`](E2E/IdpCaseDiff.psd1) に決めたものなら想定どおり、無ければ警告する。** 決めてあるのに出なかったもの・両方で回したのに結果が違うもの・絞り込み（`-Only` など）が違うものも警告する。**上の 2 つの表と `IdpCaseDiff.psd1` は合わせる**
- **終了コードは 0**（`-Strict` で、警告があれば 1）。**CI では `linux-idp-compare` が、`linux-stub`・`linux-kck` の結果を `-Strict` で回す**（警告は注釈とジョブのまとめに出て、**ジョブを落とす**。#870。決めていない違いが入ったら、`IdpCaseDiff.psd1` に書くか、直すかを決める）

- **要求の `Destination`**（SAML 2.0 Bindings §3.4.5.2）は、サンプルが常に入れる（#693）。Keycloak は、無いと `missing_required_destination` で断る。スタブも、MPAS#392 から、メタデータの口と合わなければ捨てる（署名した要求に無くても捨てる）
- **MPAS のスタブとは、ポート（44320）もプロジェクト名（`sprp-kck`）も分けてあるが、同時には起動しない**（メモリ。`14_TESTING.md` の冒頭）
- **realm を変えたら、`-Action Down` してから起動し直す**（取り込みは、realm が無いときだけ行われる）
- **外部ログインの前提はスタブのときと同じ**（ASP.NET 状態サービス・ビルド。2.1 節）。`-OutputDir` に、net48 のサイトの写し（1 サイト約 58MB）ができる

## 2.6 外部ログインの戻りを、ブラウザで確かめる（[`E2E/BrowserLoginE2E.ps1`](E2E/BrowserLoginE2E.ps1)）

**Cookie の `SameSite` による振る舞いを、ヘッドレス ブラウザ（Playwright）で確かめる**（#743）。
2.1 節の E2E（HttpClient）は `SameSite` を見ないので、#738・#740・#741 の不具合は、Keycloak の E2E と手元のブラウザで、遅れて見つかった。

```powershell
cd root\programs\CS\Samples4SpRp\container\Stub
.\StubCompose.ps1                                   # MPAS のスタブを起動する（既定の Samples4SpRp.stub.json で。2 節）

cd ..\..\E2E
.\BrowserLoginE2E.ps1                               # スタブで 3 対象 × 3 件（Chromium）
.\BrowserLoginE2E.ps1 -Browser all -Only "net10.0"  # Firefox も（参考）。対象名の部分一致で絞る
.\BrowserLoginE2E.ps1 -Headed -Only "net48"         # 画面を出して見ながら

cd ..\container\KCK
.\KckCompose.ps1                                    # Keycloak を起動する（スタブは止めてから。realm を変えたら -Action Down してから）
cd ..\..\E2E
.\BrowserLoginE2E.ps1 -Idp KCK                      # Keycloak で 3 対象 × 3 件（SAML2 を含む）
```

**IdP が別のサイトにある形で回す。** **`SameSite` の「サイト」はポートを含まない**ので、アプリ（`https://localhost:44334`）と IdP（`https://localhost:44320`）は同じサイトであり、
**`localhost` どうしでは、ブラウザで確かめても問題が出ない**。そこで、**アプリを `https://127.0.0.1:<ポート>`、IdP を `https://localhost:<ポート>` で開く**
（スタブ `44310`・Keycloak `44320`。どちらも issuer が `localhost` に固定され、証明書も `localhost` 用なので、アプリの側の名前を変える。hosts の編集や管理者権限は要らない）。
**アプリとスタブが Cookie を共有しなくなる**ので、2.1 節の「スタブでだけ隠れる」（MPAS が同じ名前の Cookie を空にする）ことも無くなる（#745）。

| 対象 | 待ち受け | ホスト |
|---|---|---|
| `MVC_Sample (net10.0)` | `https://127.0.0.1:44334` | Kestrel（`localhost` で待ち受け、`127.0.0.1` も受ける） |
| `MVC_Sample (net48)` | `https://127.0.0.1:44334` | IIS Express（**バインドを `*:44334:127.0.0.1` にする**。`localhost` のままだと 400。管理者は要らない） |
| `WebForms_Sample (net48)` | `https://127.0.0.1:44333` | IIS Express（同上） |

**1 件で確かめること**（ケースは OIDC の初回・OIDC の IdP にログイン済み・SAML2 の HTTP-POST Binding）
1. **対照**：ログインの前は、認証が要る画面（MVC `/Crud1/Index`、WebForms `Aspx/start/menu.aspx`）でログイン済みに見えない
2. 外部ログインのボタンから IdP を通って戻った**直後の画面で**、ログイン済みに見える（MVC は Sign-out のボタンが出る、WebForms はログインの画面へ戻されない）
3. 次の画面（認証が要る画面）でも同じ
4. 2・3 の画面の要求で、**アプリのアクセス ログの利用者の欄が email**（戻りの口で作ったセッションの表示名が残っている）。
   表示名はセッションの `MyUserInfo` にあり、画面には出ない（MVC のヘッダの「signed-in as」は、認証の Cookie の `Name`＝識別子）

- **IdP は `-Idp Stub`（MPAS のスタブ。既定）か `-Idp KCK`（Keycloak）**（#745。ほかの E2E と同じ）。
  **前提（起動はしない）** : IdP、ASP.NET 状態サービス（WebForms）、ビルド、テスト利用者のパスワード（スタブは `TestUserPWD`。2.1 節と同じく `-MpasRoot`・`-StubAppSettings`）。
  **足りなければ終了コード 2**（0 = すべて OK、1 = NG あり）
- **戻り先の `127.0.0.1` は、IdP に登録してある。**
  - スタブ：`container/Stub/Samples4SpRp.stub.json` で、`MVC_Sample`・`WebForms_Sample` の `redirect_uri_code`（OIDC）と `redirect_uri_saml`（SAML2 の ACS）を、
    `localhost` と `127.0.0.1` の空白区切りにしてある（MPAS#306・MultiPurposeAuthSite#463。#745）。2.1 節の E2E と同じスタブで回せる。
    **SAML2 は、要求の ACS URL と一致した登録値へ返り、要求に無ければ先頭へ返る**ので、`localhost` を先頭に置いてある。
    **MultiPurposeAuthSite#463 より前の MPAS で publish したスタブでは、SAML2 が通らない**（2 つの URL を 1 つの値として扱う）。MPAS を更新したら publish をやり直す（2 節）
  - Keycloak：realm（`container/KCK/realm/sprp-realm.json`）の `MVC_Sample`・`WebForms_Sample` のクライアントに足してある（OIDC・SAML2。#743）。
    SAML2 は、要求に ACS の URL が入るので、戻り先の一覧に在れば、そちらへ返る
- **アプリの設定は、2.1 節と同じ作りで差し替える**（戻り先（`SpRp_RedirectUri`・`SpRp_Saml2AcsUri`）を `127.0.0.1` に。`-Idp KCK` なら IdP の口も Keycloak に。
  net10.0 は環境変数、net48 は `-OutputDir` のサイトの写しの `app.config`）
- **ブラウザの操作は [`E2E/BrowserE2E`](E2E/BrowserE2E)**（net10.0 のコンソール。`Microsoft.Playwright`）。**このスクリプトがビルドし、ブラウザ本体を取得する**
  （`%LOCALAPPDATA%\ms-playwright`。初回は数百 MB。`playwright.ps1` は使わない）。**`1_BuildAll.ps1` には入れていない**
- **合否は Chromium で見る。** Firefox（`-Browser firefox` / `all`）は参考：Playwright の Firefox は手を入れたビルドで、市販の Firefox と判定が同じとは限らない
- **ヘッドレスでも `SameSite` の判定は効く**（#743 で確かめた）。#741 の中継のページを外した版では、Chromium で 2 件（OIDC の初回・SAML2）、Firefox で 3 件が NG になり、
  #741 で手元のブラウザ（Chrome・Firefox）で確かめた結果と一致した（Chromium は、IdP にログイン済みで素通りして戻ると送る）
- **net48 は、Forms 認証・セッションの Cookie が `Lax` なので、#741 の不具合は出ない**（#743 で確かめた）。**VB は回さない**（Cookie の構成は C# と同じ）
- **#738 の戻りの口（基底クラスの外）を戻すと、SAML2 でだけ NG になる。スタブでも Keycloak でも拾える**（#745 で確かめた）。
  net48 の `MVC_Sample` の SAML2 が、Chromium・Firefox とも、戻りの口でセッション タイムアウト（`SessionTimeOut`）と判定され、エラーの画面になる。
  OIDC（スタブ・Keycloak）と net10.0 は、戻しても OK のまま。OIDC の戻りは GET のトップレベルの移動なので、`Lax`（と指定なし）の Cookie が送られると見ている。
  **2.1 節の HttpClient の E2E では、スタブでだけ隠れていた型**（MPAS が同じ名前の Cookie を空にする）で、ブラウザの E2E はスタブでも拾う
- **CI の `linux-stub`・`linux-kck` が、net10.0 の対象（`-Only "net10.0"`）を chromium で回す**（#764。Playwright の chromium と OS の依存は、ジョブで `playwright.ps1 install --with-deps chromium` が入れる）。
  **net48（`MVC_Sample`・`WebForms_Sample`）は、CI の `win-kck`・`win-stub` が chromium で回す**（`-Only "net48"`。IIS Express。#870）。
  **firefox は CI で回さない**（手元だけ。合否は chromium で見る。Playwright の Firefox は手を入れたビルドで、市販の Firefox と判定が同じとは限らないので、参考に留める。#870）。外部ログインの戻りの口・Cookie を変えたら、手元で firefox も回す（6 節）
- NG の画面は `-OutputDir` に `browser_<種類>_<ブラウザ>_<ケース>.png` で残る

## 2.7 MVC2（Open棟梁 の部品を使わない RP）の E2E（[`E2E/Mvc2E2E.ps1`](E2E/Mvc2E2E.ps1)）

**SpRp_MVC2（4.3 節）のサインインを、ブラウザの代わりに HTTP で辿り、MPAS（スタブ）と相互運用できるかを確かめる**（#762）。
**`-Idp KCK` で、Keycloak でも回せる**（OIDC のケースだけ。SAML2 のケースは回さない。2.5 節）。
**OIDC のケースは、`SpRp_MVC` の一般の OIDC（`MvcOidcE2E.ps1`。2.4.1 節）と 1 対 1 にしてある**（#772。ログアウトは #849 で対にした）。

```powershell
cd root\programs\CS\Samples4SpRp\E2E
.\Mvc2E2E.ps1                     # 全ケース
.\Mvc2E2E.ps1 -Only pkjwt         # 部分一致で絞る
.\Mvc2E2E.ps1 -SkipControl        # 対照を省く
.\Mvc2E2E.ps1 -KeyRotation        # 鍵の入れ替え（スタブを止めて、新しい鍵で起こし直す。終われば元の鍵に戻す。4.7 節）
```

| ケース | 確かめること |
|---|---|
| `oidc`（正常） | 認可要求が PAR（`request_uri`）、form_post で戻り、id_token を検証し、UserInfo を得てサインインする（`sub`・`email`） |
| `oidc`（対照：State・RequestUri） | 戻りの `state` を書き換えると、アプリが断る。認可要求の `request_uri` を書き換えると、IdP が断る |
| `oidc / refresh`・`oidc-pkjwt / refresh`（#845） | サインインの後、結果の画面の「更新」（`POST /Home/Refresh`）で、サインインと同じ方法（`client_secret_post`・`private_key_jwt`）で認証して更新する。ASP.NET Core の OIDC は更新の口を持たないので、アプリがトークン要求を送る。access_token が入れ替わり、新しい access_token の UserInfo の `sub` が同じ |
| `oidc / revoke`・`oidc-pkjwt / revoke`（#847） | サインインの後、結果の画面の「取り消し」（`POST /Home/Revoke`）で、サインインと同じ方法で認証して refresh_token を取り消す。ASP.NET Core の OIDC は取り消しの口を持たないので、アプリが要求を送る（取り消しの口は、ライブラリが読んだ Discovery の `revocation_endpoint`）。**その後の「更新」を IdP が `invalid_grant` で断る**（RFC 7009 §2.1・§2.2） |
| `oidc / logout` | RP-Initiated Logout：`end_session` に `id_token_hint`・`post_logout_redirect_uri` が付き、IdP から戻ると、アプリの Cookie が消える |
| `oidc-pkjwt`（正常・対照：WrongKey） | `private_key_jwt` で、PAR の要求とトークン要求を認証して、サインインする。登録と違う鍵で署名すると、PAR の要求が断られる（#845） |
| `oidc-nopar`（正常・対照：Challenge・WrongSecret） | 認可要求に `code_challenge`（S256）が載る。それを書き換えると、トークン要求が `invalid_grant` で断られる。秘密を書き換えると、トークン要求が断られる（#845） |
| `saml2`（正常） | 署名した AuthnRequest（HTTP-Redirect）を送り、HTTP-POST の応答の署名・Issuer・Audience・有効期限・Destination をライブラリが、InResponseTo をアプリが確かめて、サインインする（4.3 節） |
| `saml2`（対照：Unsigned） | 署名しない AuthnRequest を、MPAS が断る（Requester。メタデータで `WantAuthnRequestsSigned="true"` を広告している） |
| `saml2`（対照：Response・InResponseTo） | 応答の属性の値を書き換えると、署名の検証でライブラリが断る。要求の ID を控えた Cookie を消すと、InResponseTo の照合でアプリが断る |
| `saml2 / NameIDPolicy なし`（正常） | `NameIDPolicy` の無い AuthnRequest（SAML 2.0 Core 3.4.1 では任意）でも、サインインする（4.3 節） |


**前提** : スタブ（`StubCompose.ps1`。`Samples4SpRp.stub.json` を渡す。`-Idp KCK` なら Keycloak（`KckCompose.ps1`））、ビルド（`DotNet\MVC2\1_Build.bat` か `CS\11_Build_SpRp_sample.bat`）、ポート 44337 が空いている。
**PowerShell 5.1 と 7 の両方で通ることを確かめた**（#762）。
**CI の `linux-stub` は全ケース（OIDC・SAML2）、`linux-kck` は OIDC のケースを回す**（`-Only` で絞らない。SAML2 のケースは `-Idp KCK` で回らない。`linux-idp-compare` は、その差を `IdpCaseDiff.psd1` で決めた違いとして数える）。

**`-KeyRotation`** は、上のケースの代わりに、`oidc` のサインインを鍵の入れ替えの前後で 2 回（後は、通らなければもう 1 回）行う。
**このときだけ、スタブを止めて起こし直す**（`StubCompose.ps1` を別のプロセスで動かす。ログは `-OutputDir` の `stub_KeyRotation_*`）。
新しい鍵の作り方と、分かったことは 4.7 節。`-Idp Stub` だけ。

## 2.8 SPA の E2E（[`E2E/Spa2E2E.ps1`](E2E/Spa2E2E.ps1)。SPA2 と、Open棟梁 の形の SPA）

**SpRp_React2（4.4 節）・SpRp_Blazor2（4.5 節）のサインインを、ヘッドレス ブラウザ（Playwright）で通し、MPAS（スタブ）と相互運用できるかを確かめる**（#762）。
**SPA はトークンをブラウザの中で扱う**（CORS・sessionStorage・画面のスクリプト）ので、2.7 節のような HttpClient の E2E では辿れない。
ブラウザの操作は `E2E/BrowserE2E` の `spa` のコマンド（`SpaRunner.cs`。`--kind react2|blazor2`）。
スクリプトは、SPA のビルドと起動・停止（React2 は `vite preview`、Blazor2 は WebAssembly の開発サーバ）を受け持つ。

```powershell
cd root\programs\CS\Samples4SpRp\E2E
.\Spa2E2E.ps1                     # React2・Blazor2・React・Blazor、chromium
.\Spa2E2E.ps1 -App Blazor2        # 1 つに絞る（React2 / Blazor2 / React / Blazor）
.\Spa2E2E.ps1 -Browser all        # chromium・firefox
.\Spa2E2E.ps1 -Headed             # 窓を出して見る
.\Spa2E2E.ps1 -Idp KCK           # IdP を Keycloak に（SPA を、Keycloak を向くようにビルドし直す。2.5 節）
.\Spa2E2E.ps1 -KeyRotation       # 鍵の入れ替え（SpRp_React の 2.8.1 節のケースを、入れ替えの前後で。リソース サーバは動かしたまま。4.7 節）
```

| ケース | 確かめること |
|---|---|
| 対照：サインインの前 | `SIGNED_OUT` |
| 対照：トークン無しで API を呼ぶ | リソース サーバの `UserName` が「未認証」（#843） |
| サインイン（認可コード ＋ PKCE） | IdP の画面（ログイン・同意）を通って戻り、`SIGNED_IN`。クレームに `sub`・`email`（UserInfo）、access_token がある |
| 再読み込み | `SIGNED_IN` のまま（利用者を sessionStorage に持つ） |
| API を Bearer で呼ぶ | 2.8.1 節と同じ（`UserName` が `sub`、送った Bearer の指紋が画面の指紋と同じ。#843） |
| トークンの更新（refresh_token） | 公開クライアントの更新（RFC 6749 6。クライアント認証を求めない）を、IdP が受け、access_token の指紋が変わる（MPAS は MultiPurposeAuthSite#506 で受けるようになった）。4.4 節。**Blazor2 は回さない**（更新をアプリから明示する口が無い。4.5 節。確かめていないものを OK と数えない。#843） |
| API を Bearer で呼ぶ（更新した access_token） | 2.8.1 節と同じ（Blazor2 は回さない。#843） |
| ログアウト（RP-Initiated Logout） | `end_session` から戻り `SIGNED_OUT`。もう一度サインインすると、IdP がログインを求める（IdP のセッションも消えた） |
| 対照：認可要求の `state` を書き換える | ライブラリが断り、**トークン要求を送らない**（React2 は `No matching state found in storage`、Blazor2 は戻り先に留まり何もしない。4.5 節）。IdP はそのまま返すので、戻りの `state` を書き換えたのと同じ |
| 対照：認可要求の `code_challenge` を書き換える | **トークン要求を IdP が断る**（400、`invalid_grant`。MPAS は `Invalid code_verifier.`、Keycloak は `PKCE verification failed: Code mismatch`） |

**ライブラリ 2 つ（Open棟梁 の形の部品・使わない版）× IdP 2 つ（スタブ・Keycloak）で、ケースを対称（ミラー）にした**（#843。MVC の 2.4.1 節と同じ考え方）。
IdP による違いは無い（`CompareIdpE2E.ps1`。`IdpCaseDiff.psd1` の `Spa2E2E` は空）。

| ケース | `SpRp_React`・`SpRp_Blazor`（2.8.1 節） | `SpRp_React2` | `SpRp_Blazor2` |
|---|---|---|---|
| 対照：サインインの前・トークン無しで API を呼ぶ | ○ | ○ | ○ |
| サインイン（認可コード ＋ PKCE）・再読み込み・API を Bearer で呼ぶ | ○ | ○ | ○ |
| トークンの更新・更新した access_token で API を呼ぶ | ○ | ○ | **—**（更新をアプリから明示する口が無い。#845） |
| ログアウト（RP-Initiated Logout） | ○（Hybrid の後。#843） | ○ | ○ |
| 対照：`state`・`code_challenge` を書き換える | ○ | ○ | ○ |
| サインアウト（アプリだけ） | ○ | **—**（ライブラリの口は RP-Initiated Logout だけ） | **—**（同左） |
| Hybrid（`code id_token`）のサインイン・API・更新 | ○ | **—**（oidc-client-ts は認可コード ＋ PKCE だけ。`response_type` が `code` でなければ断る） | **—**（Blazor 標準の認証は Hybrid を断る） |

| E2E（chromium） | スタブ | Keycloak |
|---|---|---|
| `SpRp_React2` | 10 件 | 10 件 |
| `SpRp_Blazor2` | 8 件 | 8 件 |
| `SpRp_React`・`SpRp_Blazor` | 各 15 件 | 各 15 件 |

- **対照は、画面の文言ではなく、ブラウザが IdP のトークン要求に送ったものと、その応答で判定する**（Blazor 標準の認証は、失敗の理由を「There was an error signing in.」とぼかす）
- **戻り先は IdP の 302 で着くので、そこでは書き換えられない**（Playwright のルートが掛かるのは、リダイレクトの最初の URL だけ）。対照は、認可要求の側で書き換える
- NG の画面は `-OutputDir` に `spa_<ブラウザ>_<ケース>.png` で残る

**前提** : スタブ（`StubCompose.ps1`。`Samples4SpRp.stub.json` を渡す。`-Idp KCK` なら Keycloak（`KckCompose.ps1`））、`JS\Samples4SpRp\SpRp_React2` の `node_modules`（`StartUp.bat` が `npm ci` する）、ポート 5177・5178 が空いている（React・Blazor は 2.8.1 節）。
**PowerShell 5.1 と 7 の両方で通ることを確かめた**（#762・#843）。
**CI の `linux-stub`・`linux-kck` が、4 つの SPA を chromium で回す**（#764。`-UseBuiltResourceServer`：リソース サーバをビルドせず、ビルドのジョブが作った `ASPNETWebService` の出力を使う。
SPA の `npm ci`・`BrowserE2E` のビルド・chromium の導入は、ジョブの「Set up browser E2E」が行う）。**`-KeyRotation` は、CI の `linux-stub` がジョブの最後で回す**（4.7 節。#870）。**firefox（`-Browser all`）は手元だけ**（合否は chromium で見る。Playwright の Firefox は市販のものと判定が同じとは限らず、CI の SPA の時間がほぼ倍になる。#870）。

### 2.8.1 Open棟梁 の形の SPA（`SpRp_React`・`SpRp_Blazor`。#752）

**サンプルの中の部品（`src/touryo`・`Touryo/`。4.1 節）で、サインインからリソース サーバの呼び出しまでを確かめる**（`--kind react|blazor`）。
**部品は Hybrid と、アプリだけのサインアウトも持つ**ので、ケースが上より多い（上の 2×2 の表）。

| ケース | 確かめること |
|---|---|
| 対照：サインインの前 | `SIGNED_OUT` |
| 対照：トークン無しで API を呼ぶ | リソース サーバの `UserName` が「未認証」 |
| サインイン（認可コード ＋ PKCE） | IdP の画面を通って戻り、`SIGNED_IN`。`sub`・`email`（UserInfo）、access_token がある |
| 再読み込み | `SIGNED_IN` のまま（利用者を sessionStorage に持つ） |
| API を Bearer で呼ぶ | リソース サーバ（`ASPNETWebService` の `GET api/json/claims`）が Bearer を受け付け、`UserName` が `sub` と同じ。**送った Bearer の指紋**（SHA-256 の先頭 8 桁）が、画面の access_token の指紋と同じ |
| トークンの更新（refresh_token） | **秘密を持たないクライアントの更新**（`client_id` と `refresh_token` だけ。RFC 6749 §6）で、access_token が入れ替わる（指紋が変わる）。更新の応答の id_token は、`iss`・`aud`・`exp` と、**`sub` がサインインのときと同じか**（OpenID Connect Core 1.0 §12.2。`nonce` は見ない）。**refresh_token が無ければ NG**（スタブ・Keycloak とも出す） |
| API を Bearer で呼ぶ（更新した access_token） | 新しい access_token（指紋）を送り、受け付けられる |
| サインアウト（アプリだけ） | `SIGNED_OUT`。再読み込みしても `SIGNED_OUT`（部品は sessionStorage を消すだけ。IdP のセッションは残る） |
| サインイン（Hybrid : `code id_token`） | `SIGNED_IN`（認可応答の id_token の署名・`c_hash` を部品が確かめる）。**IdP のセッションが残るので、IdP は 302 ですぐ戻す**（E2E は、戻り先を開いたことで見る） |
| API を Bearer で呼ぶ（Hybrid） | 同上（client_id は `SPA_Hybrid`） |
| トークンの更新（Hybrid）・その後の呼び出し | 同上（**更新に使う client_id は、サインインに使った `SPA_Hybrid`**。部品が保存しておく） |
| ログアウト（RP-Initiated Logout） | 上と同じ（`end_session` から戻り `SIGNED_OUT`、もう一度サインインすると IdP がログインを求める）。部品は `id_token_hint`（更新で受けた id_token）・`client_id`（`SPA_Hybrid`）・`post_logout_redirect_uri` を送る（#843） |
| 対照（`state`・`code_challenge`） | 上と同じ（`state` は部品が「state が一致しません」で断り、トークン要求を送らない） |

- **画面に、E2E が読む目印（`data-testid`）と状態の行を足した**（`state`・`claim-sub`・`claim-email`・`has-access-token`・`has-refresh-token`・`access-token-hash`・`signin`・`signin-hybrid`・`signout`・`logout`・`renew`・`message`・`callapi`・`api-result`・`error`）。名前は SPA2 と揃えた（SPA2 のログアウトは `signout`）。
  **access_token そのものは出さず、指紋（SHA-256 の先頭 8 桁）を出す**（更新で入れ替わったことと、Bearer に使ったものを見るため）
- **リソース サーバの結果は、画面ではなく、ブラウザが受けた応答で読む**（前の結果が画面に残っていると、描き直しの前に読んで取り違える）
- **リソース サーバは、スクリプトが起動し、終わったら止める**（ビルドしてから `dotnet ASPNETWebService.dll --urls https://localhost:44335`）。
  `-Idp KCK` なら、Bearer を確かめる発行者と鍵を、環境変数 `appSettings__SpRp_Issuer`・`appSettings__SpRp_JwkSetUri` で Keycloak に替える
- **React と Blazor は同じポート（5173）なので、順に動かす**（React は `vite preview`。`vite.config.ts` で 5173 に固定した）

**前提** : 上の前提に加えて、**ポート 5173・44335 が空いている**、`JS\Samples4SpRp\SpRp_React` の `node_modules`、
**リソース サーバが参照する DLL**（`root\programs` で `1_BuildAll.ps1`。基盤と `WSServer_sample`）、開発用の HTTPS の証明書（`dotnet dev-certs https`）。
**PowerShell 5.1 と 7 の両方で、スタブ・Keycloak とも通ることを確かめた**（#752・#843）。

## 2.9 資源サーバの E2E（[`E2E/RsBearerE2E.ps1`](E2E/RsBearerE2E.ps1)。SpRp → IdP → RS。#844）

**資源サーバ（`Samples4NetCore/Backend/ASPNETWebService`。基盤の Web API の Bearer）が、IdP の実際のトークンで、受けるものを受け、断るものを断るか**を確かめる。
断る側は、単体テスト（`Framework.Authentication` の `AccessToken.Verify`）が受け持つ確かめを、通しで見る。
**ブラウザは使わない**（HttpClient）。**テストのトークンは、IdP から直に取る**（`SpRp_CLI_Batch` の ROPC と、`SpRp_RS_Outsider` の client credentials。**サンプルの書き方としては勧めない**）。

```powershell
cd root\programs\CS\Samples4SpRp\E2E
.\RsBearerE2E.ps1                 # スタブ（12 件）
.\RsBearerE2E.ps1 -Idp KCK        # Keycloak（12 件。2.5 節）
```

| ケース | トークン | 確かめること |
|---|---|---|
| 対照：トークン無し | 付けない | `UserName` が「未認証」 |
| 正常：アクセス トークン | `SpRp_CLI_Batch` の ROPC（利用者 `tanaka`。`scope` は `openid profile email`） | `UserName` がアクセス トークンの `sub`、`Scopes` に要求した範囲（`profile`・`email`）がある（RFC 9068 2.2.3 の `scope` を読む。#838） |
| 正常：クライアントだけのトークン | `SpRp_CLI_Batch` の client credentials | `UserName` が「未認証」（確かめには通るが、`sub` はクライアントを表すので、利用者の名前にしない。RFC 9700 4.15.1。#851） |
| 対照：署名を書き換える | 上のアクセス トークンの署名の 1 文字を替える | `UserName` が「未認証」（RFC 7515 5.2） |
| 対照：ID トークンを送る | 上の ROPC の応答の id_token（`aud` は同じ client_id。`typ` は `JWT`） | `UserName` が「未認証」（`typ` が `at+jwt` でない。RFC 9068 4。#805） |
| 対照：一覧に無いクライアント | `SpRp_RS_Outsider` の client credentials（`aud` はその client_id） | `UserName` が「未認証」（`aud` が資源サーバの `OAuth2AndOidcClientIDs` に無い。RFC 9068 4。#655） |

- **資源サーバは、確かめに通らないトークンも通し、`UserName` を「未認証」にする**（`JsonController` の属性が `None | Bearer`）。**#844 で、このままにすると決めた**（SPA のトークン無しの対照（2.8 節）と、Bearer を付けない疎通が、この形に頼る）。
  なので、断ったかは状態コードではなく `UserName` で見る
- **資源サーバのサンプルは、`typ` を確かめる**（設定 `OAuth2AndOidcRequireAtJwt` = `true`。#844）。**基盤の既定は `false`**（後方互換。#805）で、
  そのままだと ID トークンが利用者として通る（設定を `false` にして回し、「ID トークンを送る」が NG になることを確かめた）。MPAS は `at+jwt` を出し、Keycloak はクライアントの属性で出す（2.5 節）
- **期限の切れたトークンは見ない**（待つか IdP の設定を替えることになる。単体テストが受け持つ。#803）
- **トークンの種類（利用者か、クライアントだけか）は、設定 `OAuth2AndOidcTokenKindRule` で見分ける**（基盤の Web API と、下の直に使う口の両方が読む。#851）。
  見分け方は IdP の約束で決める：**MPAS は `BooleanClaim:urn:mpas:client_token`**（`appsettings.json`）、**Keycloak は `PresenceClaim:client_id`**（`-Idp KCK` のとき、スクリプトが環境変数で替える。
  Keycloak は client credentials のトークンにだけ `client_id` を書くことを、この E2E で確かめた。#846）。設定が無ければ見分けず、基盤の Web API は従来どおり `sub` を `UserName` にする

**部品を直に使う口**（`GET api/resource/claims`。`Controllers/ResourceController.cs`。#846）にも、同じトークンを当てる（結果の表の対象「ASPNETWebService（直に）」）。
基盤の Web API の属性に乗らず、結果を返す `AccessToken.Verify`（引数で受ける版）を直に使う手本で、**断ると 401** を返す（`WWW-Authenticate: Bearer error="invalid_token"`。RFC 6750 3.1）。
検証鍵は、ヘッダの `alg`（RS256・ES256 だけ）と `kid` で、`SpRp_JwkSetUri` から引いた鍵をこの口が選んで渡す。期待する `iss`・`aud`・`typ`・種類の見分け方は、属性に乗る口と同じ設定から読む。

| ケース（直に） | トークン | 確かめること |
|---|---|---|
| 対照：トークン無し | 付けない | 401、`WWW-Authenticate` が `Bearer`（`error` を付けない。RFC 6750 3.1） |
| 正常：アクセス トークン | 上の ROPC のアクセス トークン | 200、`kind` が `User`、`userName` が `sub`、`scopes` に `profile`・`email` |
| 正常：クライアントだけのトークン | `SpRp_CLI_Batch` の client credentials | 200、`kind` が `Client`、`userName` が無く、`clientId` が `SpRp_CLI_Batch`（RFC 9700 4.15.1） |
| 対照：署名を書き換える | 上と同じ | 401 `invalid_token`、`reason` が `InvalidSignature` |
| 対照：ID トークンを送る | 上と同じ | 401 `invalid_token`、`reason` が `InvalidTyp` |
| 対照：一覧に無いクライアント | 上と同じ | 401 `invalid_token`、`reason` が `InvalidAudience` |

- 応答の `reason` は、E2E が断った理由を見るために返す（サンプルだから）。実際の資源サーバでは、理由はログに書き、相手には `invalid_token` だけを返す方がよい
- **扱わないもの**：JWE（Nested JWT）、失効の確かめ、送信者の拘束（`cnf`）
- **資源サーバは、スクリプトが起動し、終わったら止める**（2.8.1 節と同じ。`-UseBuiltResourceServer` も同じ）

### 2.9.1 信頼する認可サーバの組（`-TrustedIssuers`。#855・#866）

**設定 `OAuth2AndOidcTrustedIssuers`（信頼する認可サーバの組の一覧。各要素は `issuer`・`jwks_uri`・`audiences`・`require_at_jwt`）が在れば、資源サーバは、トークンの `iss` で組を 1 つ選び、その組の鍵・`aud`・`typ` だけで確かめる**（#855）。
クライアントの設定（`SpRp_Issuer`・`SpRp_JwkSetUri`・`OAuth2AndOidcClientIDs`）は使わない。属性に乗る口（設定を読む `AccessToken.Verify`）も、直に使う口も、同じ設定を読む（直に使う口は、設定が在れば設定を読む版（2 引数）で確かめる。#866）。

```powershell
.\RsBearerE2E.ps1 -TrustedIssuers              # スタブ（16 件）
.\RsBearerE2E.ps1 -Idp KCK -TrustedIssuers     # Keycloak（16 件）
```

**組は 2 つ書く**：この IdP の組と、**もう一方の IdP の組**（スタブの回なら Keycloak、Keycloak の回ならスタブ）。**もう一方の IdP は動いていなくてよい**
（部品は、トークンの `iss` で組を 1 つ選び、その組の `jwks_uri` からだけ鍵を引く。一覧に無い `iss`・選ばれない組の鍵は取りに行かない）。
**2 つの IdP を同時に起動しなくても、組を 2 つ書いた 1 つの資源サーバが、`iss` ごとに正しい組で確かめることを見られる**ので、CI の `linux-stub`・`linux-kck` も回す（#866）。

| 組 | `audiences` | トークンの種類の見分け方（`ResourceTokenKindRules`） |
|---|---|---|
| この IdP | `SpRp_CLI_Batch` | この IdP の規則 |
| もう一方の IdP | `SpRp_CLI_Batch`・`SpRp_RS_Outsider` | もう一方の IdP の規則 |

- `require_at_jwt` は書かない（組に無ければ、設定 `OAuth2AndOidcRequireAtJwt`（`true`）を使う）。「`typ` を求めない組」の回だけ書く
- **組の一覧だけで確かめていることを見るため、`OAuth2AndOidcClientIDs` にも `SpRp_RS_Outsider` を足す**

| ケース（`-TrustedIssuers` で変わる・足すもの。両方の口） | 確かめること |
|---|---|
| 対照：組の取り違え（この IdP の `SpRp_RS_Outsider`） | もう一方の IdP の組の `audiences` と `OAuth2AndOidcClientIDs` には在るが、この IdP の組に無いので、「未認証」・401 `InvalidAudience`（認可サーバ A の組の値を、B のトークンが名乗っても通さない。RFC 7519 4.1.3） |
| 正常：`typ` を求めない組 | この IdP の組だけ `require_at_jwt` を `false` にして資源サーバを起動し直し（もう一方の組と `OAuth2AndOidcRequireAtJwt` は `true`）、この IdP の ID トークンが通る（`UserName` が `sub`・200）。`typ` を求めるかが、`iss` で選んだ組の値で決まることの対照（断る側は、2.9 節の「ID トークンを送る」。**この形を勧めるのではない**） |
| 対照：一覧に無い IdP | 組をもう一方の IdP だけにして資源サーバを起動し直し、この IdP のアクセス トークンは「未認証」・401 `InvalidIssuer` |

- ほかのケース（正常の 2 件、署名・ID トークンの対照）は、2.9 節と同じ（組の一覧の経路で通る）
- **トークンの種類の見分け方は、IdP ごとに違う**：MPAS は利用者のトークンにも `client_id` を書く（RFC 9068 2.2）ので `PresenceClaim:client_id` では利用者のトークンを `Client` とみなし、
  Keycloak は `urn:mpas:client_token` を書かないので `BooleanClaim:urn:mpas:client_token` ではクライアントだけのトークンを `User` とみなす。設定 `OAuth2AndOidcTokenKindRule` は 1 つの規則なので、規則の違う認可サーバを並べると、どちらかを見誤る
- **部品は `iss` で組を選んで基本の確かめ（署名・`iss`・`aud`・`typ`・`exp`）をし、`iss` ごとに違う追加の判断は、呼び出し側が足す**（部品の不具合ではない。#866 の人の判断）。
  足す口は、結果を返す `AccessToken.Verify` の `classifyKind`（確かめた後のペイロードが渡り、`iss` を読める）である。
  **直に使う口（`ResourceController.KindByIssuer`）は、サンプルだけが読む設定 `ResourceTokenKindRules`**（要素は `issuer` と `rule`。`rule` は `OAuth2AndOidcTokenKindRule` と同じ形）から、`iss` の一致する規則を選んで渡す（一致しなければ `OAuth2AndOidcTokenKindRule`。形が誤っていれば `InvalidOperationException`）
- **属性に乗る口は、基盤の親クラス 2（`MyBaseAsyncApiController`）が `OAuth2AndOidcTokenKindRule` の規則 1 つで見分ける**（この E2E では、回の IdP の規則にする）。
  規則の違う認可サーバを属性に乗る口で受けるなら、親クラス 2 を改造して、`iss` で切り替える関数を渡す
- **資源サーバを起動し直すので、戻す環境変数の消し方に注意する**：PowerShell 7 では、`SetEnvironmentVariable` に `$null` を渡すと空の値で残る（前の回の組の要素を空の値で読む）ので、無かった変数は `Remove-Item "Env:<名前>"` で消す（ほかの E2E の #744 と同じ。`Spa2E2E.ps1` も同じ形に直した。#866・#869）
- **PowerShell 5.1 と 7 の両方で、スタブ・Keycloak とも通ることを確かめた**（#866）。CI は、結果を E2E の下に置かない（`linux-idp-compare` が比べるのは、`-TrustedIssuers` を付けない回）

**前提** : スタブ（`StubCompose.ps1`。`Samples4SpRp.stub.json` を渡す。`SpRp_CLI_Batch`・`SpRp_RS_Outsider` と、ROPC を開ける設定）か Keycloak（`KckCompose.ps1`）、
テスト利用者のパスワード（スタブは MPAS の `appsettings.json` の `TestUserPWD`。`-MpasRoot` か環境変数 `OT_MPAS_PATH`）、**ポート 44335 が空いている**、資源サーバが参照する DLL（2.8.1 節と同じ）。
**PowerShell 5.1 と 7 の両方で、スタブ・Keycloak とも通ることを確かめた**（#844）。**CI の `linux-stub`・`linux-kck` も回す**。

## 3. 設定（サンプルと IdP で揃える値）

**サンプル側の設定と、IdP のクライアントの登録は、1 文字も違ってはならない。**
**登録は、MPAS の雛形（`root\programs\MultiPurposeAuthSiteCore\MultiPurposeAuthSiteCore\_appsettings.json` の `OAuth2ClientsInformation`）を使う。**
スタブの `appsettings.json` は、この雛形そのものである（MPAS の `container\Stub\README.md` 3 節）。

| サンプル | 雛形のクライアント | client_id | 戻り先（`redirect_uri_code`） |
|---|---|---|---|
| CLI（`DotNet/CLI`） | `Device_Client`（`client_mode` = `device`。秘密なし。旧 `TestClient3`） | `ae5a179813234ca290c8de93ef2e31dc` | `http://localhost:12345/` |
| SPA（`JS/Samples4SpRp/SpRp_React`・`JS/Samples4SpRp/SpRp_Blazor`） | `SPA_Application`（**秘密を外して使う**。4.1 節） | `f374a155909d486a9234693c34e94479` | `http://localhost:5173/RedirectEndpoint` |
| WS クライアントの外部ログイン（`Samples/WS_sample/WSClient_sample/WSClientWin_sample`・`WSClientWinCone_sample`、VB・.NET 10 版の `WSClientWin_sample`） | 同上（LIR で使う） | 同上 | 同上 |
| MVC（`DotNet/MVC`）の `oauth2`・`oidc` | **雛形に無い**：`SpRp_MVC`（[`container/Stub/Samples4SpRp.stub.json`](container/Stub/Samples4SpRp.stub.json)。`fapi1`、`private_key_jwt`） | `75d74cb5a4ae44e3afec154623f0cbb4` | `https://localhost:44336/Fapi1/Callback` |
| MVC（`DotNet/MVC`）の `pkce` | **雛形に無い**：`SpRp_MVC_PKCE`（同上。`fapi1`、秘密なし） | `9e53bded5e7d4ee4bc9e7e30f7a9f0a6` | 同上 |
| MVC（`DotNet/MVC`）の FAPI2（`par`・`ros`） | **雛形に無い**：`SpRp_MVC_FAPI2`（同上。`fapi2`、`private_key_jwt`） | `0cb517873cca4afd86098316373eaffc` | `https://localhost:44336/Fapi2/Callback` |
| MVC（`DotNet/MVC`）の FAPI2（`par_mtls`） | **雛形に無い**：`SpRp_MVC_FAPI2_MTLS`（同上。`fapi2`、`tls_client_auth`、`tls_client_auth_subject_dn` = `CN=MPAS Test Client`） | `a5a72235cf4946b58927dbf42b0d94a5` | 同上 |
| MVC（`DotNet/MVC`）の一般の OIDC（`secret`・`secret_nopar`。#772） | **雛形に無い**：`SpRp_MVC_OIDC`（同上。normal、`client_secret`） | `f554a6bb256678d3e04fa51c7dee4a84` | `https://localhost:44336/Oidc/Callback`（ログアウトの後の戻り先（`post_logout_redirect_uri`）は `https://localhost:44336/Oidc/SignedOut`。#849） |
| MVC（`DotNet/MVC`）の一般の OIDC（`pkjwt`。#772） | **雛形に無い**：`SpRp_MVC_OIDC_PKJWT`（同上。normal、`private_key_jwt`。鍵は `SpRp_MVC` と同じ） | `e6edac08bcb687298340e3e05322e5c2` | 同上 |
| CLI（`DotNet/CLI`）の `cc`・`jwtbearer`・`ropc` | **雛形に無い**：`SpRp_CLI_Batch`（同上。normal、秘密と `jwk_rsa_publickey`） | `b9582fe575bf4ba9984f3fc81147408c` | （使わない） |
| 資源サーバの E2E（`E2E/RsBearerE2E.ps1`。#844）の対照 | **雛形に無い**：`SpRp_RS_Outsider`（同上。normal、`client_secret`、client credentials だけ）。**資源サーバの `OAuth2AndOidcClientIDs` に、わざと入れない** | `f0b591fa93d4be65c87d292c8a515090` | （使わない） |
| SPA（`JS/Samples4SpRp/`）の Hybrid | **雛形に無い**：`SPA_Hybrid`（同上。normal、秘密なし） | `2ee77c67c8624f39a423c9b6c319c106` | **`redirect_uri_token`** = `http://localhost:5173/RedirectEndpoint`（Hybrid はこちらを使う） |
| MVC2（`DotNet/MVC2`。#762）の `oidc`・`oidc-nopar` | **雛形に無い**：`SpRp_MVC2_OIDC`（同上。normal、`client_secret`、`post_logout_redirect_uri`） | `451b773771194b45a06f251ff7f99e07` | `https://localhost:44337/signin-oidc`・`https://localhost:44337/signin-oidc-nopar`（2 つ） |
| MVC2（`DotNet/MVC2`。#762）の `oidc-pkjwt` | **雛形に無い**：`SpRp_MVC2_PKJWT`（同上。normal、`private_key_jwt`） | `053988dc8e0442e7a0890a074580ff0d` | `https://localhost:44337/signin-oidc-pkjwt` |
| SPA2（`JS/Samples4SpRp/SpRp_React2`。#762） | **雛形に無い**：`SpRp_React2`（同上。normal、**秘密なし**、`post_logout_redirect_uri` = `http://localhost:5177/`） | `82380c378ee848f49fbec812a8e068aa` | `http://localhost:5177/callback` |
| SPA2（`JS/Samples4SpRp/SpRp_Blazor2`。#762） | **雛形に無い**：`SpRp_Blazor2`（同上。normal、**秘密なし**、`post_logout_redirect_uri` = `http://localhost:5178/authentication/logout-callback`） | `6c0db9723553420c983f1785a6439a4e` | `http://localhost:5178/authentication/login-callback` |
| CLI2（`DotNet/CLI2`。#762） | **雛形に無い**：`SpRp_CLI2`（同上。`client_mode` = `device`、**秘密なし**。雛形の `Device_Client` と同じ形） | `d121a0484fd8423eb6bf8d1df6bc0d35` | `http://localhost:12345/` |
| MVC2（`DotNet/MVC2`。#762）の SAML2 | **雛形に無い**：`SpRp_MVC2_SAML`（同上。SP の entityID は `http://<client_id>`、AuthnRequest の署名の検証鍵は `jwk_rsa_publickey`） | `f863b821bd7d486c97a04362da74bac0` | **`redirect_uri_saml`** = `https://localhost:44337/Saml2/Acs` |

**`container/Stub/Samples4SpRp.stub.json` は、雛形に無いクライアントと設定を 1 つに集めたもの**（スタブに渡せる JSON は 1 つ）。
**ROPC も、ここで開けている**（雛形は `EnableResourceOwnerPasswordCredentialsGrantType` = false）。

**雛形には、ほかのフェーズで使えそうなものも在る**（`MVC_Sample`・`WebForms_Sample`・`SPA_Application`・`Native_Application`・
`IdFederation`（SAML2））。**どれを使うかは、そのフェーズで決める。**
**雛形に無いクライアントが要るときは、`container/Stub/Samples4SpRp.stub.json` に足す**（`StubCompose.ps1` が既定で渡す。別のファイルを渡すなら `-Settings <パス>`）
（書き方は MPAS の `container\Stub\appsettings.Stub.sample.json`）。

| サンプル側のキー | 意味 | IdP 側（雛形） |
|---|---|---|
| `SpRp_Issuer` | 期待する issuer | （スタブの `STUB_ISSUER`） |
| `SpRp_DiscoveryUri` | Discovery の URL。**エンドポイントと `jwks_uri` はここから引く** | — |
| `OAuth2AndOidcClientID` | client_id | `OAuth2ClientsInformation` のキー |
| `SpRp_RedirectUri` | 戻り先 | `redirect_uri_code` |
| `SpRp_Scope` | 求める scope（サンプル独自のキー） | — |

**キーは部品が読むもの**（`CmnClientParams`・`OAuth2AndOIDCParams`）をそのまま使う。
**値の置き場は net48 が `App.config`、net10.0 が `appsettings.json`**（両方を同じ値にする）。

## 4. CLI（`DotNet/CLI/SpRp_CLI`）

```powershell
cd root\programs\CS\Samples4SpRp\DotNet\CLI
dotnet build SpRp_CLI.sln                         # net48 と net10.0 の両方が出る

.\SpRp_CLI\bin\Debug\net48\SpRp_CLI.exe device     # net48
dotnet .\SpRp_CLI\bin\Debug\net10.0\SpRp_CLI.dll pkce   # net10.0
```

**前提** : 基盤のビルド（`root\programs\1_BuildAll.ps1`）。`Build_net48` と `Build_netcore100` の DLL を参照する。

**ダブルクリックで回すなら、`DotNet\CLI\` のバッチを使う**（中身は上と同じ。ASCII のみ）。

| バッチ | 何をするか |
|---|---|
| `1_Build.bat` | 基盤の DLL が在るかを見てから、`dotnet build`（net48 と net10.0） |
| `2_Device.bat [net48\|net10.0]` | `device` を実行する（既定 net10.0） |
| `3_Pkce.bat [net48\|net10.0]` | `pkce` を実行する（既定 net10.0） |
| `4_ClientCredentials.bat [net48\|net10.0]` | `cc` を実行する（既定 net10.0） |
| `5_JwtBearer.bat [net48\|net10.0]` | `jwtbearer` を実行する（既定 net10.0） |
| `6_Ropc.bat [利用者名] [net48\|net10.0]` | `ropc` を実行する（既定 `tanaka`・net10.0。パスワードは表示せずに読む） |
| `z_Run.bat <device\|pkce\|cc\|jwtbearer\|ropc> [net48\|net10.0] [利用者名]` | 2〜6 が呼ぶ共通部分（`pause` しない。**終了コードは `SpRp_CLI` と同じ**） |

| サブコマンド | フロー | 何が起きるか |
|---|---|---|
| `device` | Device Authorization Grant（RFC 8628） | URL とコードを表示する。**別のブラウザで開いてコードを入れ、承認する**と、端末が UserInfo を表示する |
| `pkce` | 認可コード ＋ PKCE（RFC 7636）、ループバック（RFC 8252 §7.3） | **既定のブラウザが開く。** ログインして承認すると、`http://localhost:12345/` で応答を受け、UserInfo を表示する |
| `cc` | Client Credentials（RFC 6749 §4.4） | `client_secret`（Basic）で access_token を得る |
| `jwtbearer` | JWT Bearer（RFC 7523 §2.1） | **クライアントの鍵（`SpRp_RsaPfxFilePath`）で署名したアサーション**で access_token を得る（`iss`・`sub` は client_id、`aud` はトークン エンドポイント、有効期間 1 分） |
| `ropc <利用者名>` | Resource Owner Password Credentials（RFC 6749 §4.3）。**非推奨**（RFC 9700 §2.4） | **パスワードを標準入力から読み**（端末なら表示しない）、`client_secret`（Basic）と一緒に送る。id_token を検証し、UserInfo を表示する |

**`cc`・`jwtbearer`・`ropc` は、サーバで動くバッチを模したコンフィデンシャル クライアント**（`SpRp_BatchClientID`。秘密 `SpRp_BatchClientSecret` と鍵を設定ファイルに持つ）。
**利用者の端末に配る CLI に、この形を使ってはならない**（秘密を守れない）。**スタブには `Samples4SpRp.stub.json` が要る**（`StubCompose.ps1` の既定。2.2 節）。
- **`ropc` の利用者名は、MPAS のログイン画面で入れるメール アドレスではない**（テスト利用者は `tanaka`）。
  **パスワードは、コマンド ラインに書かない**（プロセスの一覧から見える）。**先頭の BOM は読み飛ばす**（Windows PowerShell 5.1 から流し込むと付くことがある）
- **`ropc` は、スタブを起動した直後には通らない**（テスト利用者は、スタブのアカウントの画面を初めて開いたときに作られる。ログイン画面を一度開く）
- **ROPC は新しく使わない。** MPAS の自己テストから移したもので、**利用者がパスワードをクライアントに渡す**形である。`device` か `pkce` にする

**`pkce --no-browser` なら、ブラウザを開かない**（認可要求の URL を表示するだけ。手で、または別の端末で開く）。E2E（2.2 節）はこれを使う。

**終了コード** : 0 = 成功、1 = 失敗（拒否・期限切れ・検証の失敗・IdP に繋がらない）、2 = 引数の誤り。

**確かめていること**（サンプルとして、省かずに書いてある）

| フロー | 確かめること |
|---|---|
| 共通 | **Discovery の `issuer` が `SpRp_Issuer` と一致するか**（OpenID Connect Discovery 1.0 §4.3） |
| `device` | **ポーリングの間隔は IdP の指示に従う**（`interval`、`slow_down` で 5 秒延ばす。§3.5）。`expires_in` を過ぎたらやめる。id_token が来れば、署名・`iss`・`aud`・`exp` を見る（nonce は無い） |
| 共通 | **UserInfo のエラー（`insufficient_scope` など）を失敗にする**（エラーも JSON で返るので、表示するだけでは成功と区別できない） |
| `pkce` | `state`、応答の `iss`（在れば。RFC 9207）、**id_token の署名・`iss`・`aud`・`exp`・`at_hash`・`c_hash`・`nonce`** |
| `device`・`pkce` | **refresh_token が返れば、client_id だけで更新し**（`UpdateAccessTokenByRefreshTokenAsync` の `authMethod` を受ける版に、空の秘密と `client_secret_post`。RFC 6749 §2.3.1・§6）、更新の id_token（在れば）と新しい access_token の UserInfo の `sub` を見る。**続けて、その refresh_token を取り消し**（`RevokeTokenAsync`。`revocation_endpoint` を広告していれば。RFC 7009 §2.1・§5）、**取り消したもので更新できないこと**を見る（§2.1）（#768。`PublicClientTokens`） |
| `cc`・`jwtbearer` | トークン応答の `error` を失敗にする。`access_token` が在るか（**トークンそのものは表示しない**） |
| `ropc` | 同上。**id_token の署名・`iss`・`aud`・`exp`・`at_hash`**、**UserInfo の `sub` が id_token と同じか**（OpenID Connect Core 1.0 §5.3.2）。**refresh_token が返れば、更新し（`UpdateAccessTokenByRefreshTokenAsync`。client_secret の Basic）、新しい access_token で UserInfo を呼ぶ**（#752。MPAS は ROPC に refresh_token を出さないので、Keycloak で確かめた） |

- **id_token の鍵は、ヘッダの `kid` で `jwks_uri` から引く**（`RemoteJwkSetStore.GetJwkByDiscoveryAsync`）。
  **`alg` は非対称のもの（`JwsFactory.SupportedAlgs`）に限る**（`none`・HS* を受けない）
- **`device`・`pkce` は、パブリック クライアントとして振る舞う**（秘密は持たず、送らない）。`Device_Client` は秘密を登録しておらず、
  `token_endpoint_auth_method` も書いていないので、MPAS は **PKCE だけでの引き換え**と、**client_id だけの Device AuthZ** を受ける
- **旧サンプル（`DAG_Login_CLI`・`LIR_Login_CLI`）と、同じクライアント・同じ戻り先を使う。** 同時には動かさないこと（ポート 12345 を取り合う）
- **デバイス認可要求には `scope`（`SpRp_Scope`）を付ける**（`DeviceAuthZRequestAsync` の `scope` を受ける版。#650）。
  **`openid` を含めないと、id_token が返らず、UserInfo も `insufficient_scope` で断られる**（認証に使えない）

- **外部のパッケージは `Newtonsoft.Json` だけ。** `System.CommandLine`（beta）・`Sharprompt` を使わないのは、
  **net48 の CLI サンプルが落とされた原因**だったため（`5_Build_CLI_sample.bat`）

**MPAS スタブでの確認（2026/11/04）** : `device` と `pkce` を、net48・net10.0 の両方で通した
（テスト利用者 `tanaka@example.com` でログインし、承認・同意して、id_token の検証と UserInfo まで）。
`device` で拒否（Deny）すると、`access_denied` で終了コード 1 になることも確かめた。
**雛形の `Device_Client`（当時の名前は `TestClient3`）に切り替えた後も、`device`・`pkce` を net48・net10.0 で通した**（スタブは MPAS の既定の設定のまま）。

**旧サンプル（`Samples4NetCore/Legacy/CLI_sample/DAG_Login_CLI`・`LIR_Login_CLI`）との違い**

**旧サンプルの認証処理も、`SpRp_CLI` に合わせた（2026/11/05）。** 設定（`appsettings.json`）のキーも同じで、接続先はスタブである。
Discovery から引く・`scope` を送る・`verification_uri` をそのまま使う・ポーリングを IdP の指示に従わせる・
`state`・応答の `iss`・`nonce`・id_token を確かめる・終了コードを返す、の各点は同じになった。**残る違いは次のとおり。**

| | 旧 | `SpRp_CLI` |
|---|---|---|
| 対象 | net10.0 のみ | **net48 と net10.0** |
| 外部のパッケージ | `System.CommandLine`（beta）・`Sharprompt` | `Newtonsoft.Json` だけ |
| 対話 | `DAG` はポーリングの前に `Sharprompt` で確認する（**対話環境でしか動かない。`--yes` で飛ばせる**） | 確認しない |
| ビルド | `CS\5_Build_CLICore_sample.bat` | `CS\11_Build_SpRp_sample.bat` |

## 4.1 SPA（`JS/Samples4SpRp/SpRp_React`・`JS/Samples4SpRp/SpRp_Blazor`）

**SPA 用の PKCE プロファイル**（認可コード ＋ PKCE S256、`response_mode=fragment`、**秘密なし**）でサインインし、
**アクセス トークンを Bearer で付けて、`Samples4NetCore/Backend/ASPNETWebService` の `GET api/json/claims` を呼ぶ**
（検証に通れば sub、通らなければ「未認証」が返る）。
**簡素なサンプルである。** 正式なものは [FrontendTemplates](https://github.com/OpenTouryoProject/FrontendTemplates) にある。

**動かし方と確かめ方は [`JS/Samples4SpRp/README.md`](../../JS/Samples4SpRp/README.md)。** 起動は各フォルダの `StartUp.bat`（どちらも `http://localhost:5173`）。
**E2E は 2.8.1 節**（`E2E/Spa2E2E.ps1 -App React|Blazor`。スタブ・Keycloak。#752）。

| | React | Blazor（WebAssembly スタンドアロン） |
|---|---|---|
| 認証の部品 | `src/touryo/`（FrontendTemplates の `vite-react-ts/src/touryo` を取り込み、手を入れた） | `Touryo/OAuthOidc.cs`（React 版を C# に移した） |
| 接続先 | `src/const.ts`（**Keycloak は `.env.kck`**。#752） | `Constants.cs`（**Keycloak は `wwwroot/appsettings.KCK.json`**。#752） |
| 戻り先の画面 | `src/components/RedirectOfAuth.tsx` | `Pages/RedirectEndpoint.razor` |

**確かめていること** : state、応答の `iss`（在れば。RFC 9207）、**id_token の `iss`・`aud`・`exp`・`nonce`**、
UserInfo の `sub` が id_token と同じか。**乱数は Web Crypto API / `RandomNumberGenerator`**（RFC 7636 §7.1）。
**id_token の署名は確かめない**（トークン エンドポイントから TLS で直接受けるため。OpenID Connect Core 1.0 §3.1.3.7 の 6）。

**トークンの更新（refresh_token。#752）** : **Refresh（refresh_token）** のボタン。**秘密を持たないので、クライアント認証をせずに更新する**（`client_id` と `refresh_token` だけ。RFC 6749 §6。MPAS は MultiPurposeAuthSite#506 から受ける）。
更新の応答の refresh_token は入れ替える（RFC 9700 §4.14.2）。id_token があれば `iss`・`aud`・`exp` と、**`sub` がサインインのときと同じか**（OpenID Connect Core 1.0 §12.2。`nonce` は見ない）。
**更新に使う client_id は、サインインに使ったもの**（`SPA_Application` か `SPA_Hybrid`。sessionStorage に置く）。画面には access_token の指紋（SHA-256 の先頭 8 桁）を出す（更新で入れ替わったことを見る）。
**基盤の `OAuth2AndOIDCClient` には、秘密を持たないクライアントの更新の口が無い**（秘密が空でも Basic のヘッダか空の `client_secret` を送る）ので、部品が自前で送る。基盤に口を足すのは #768。

**Hybrid（`code id_token`。#668）** : MPAS の自己テストから移した。**ボタンを分けた**（**Sign In（Hybrid : code id_token。非推奨）**）。

> **Hybrid は新しく使わない**（ROPC と同じ扱い）。**認可コード ＋ PKCE に `openid` を付ければ、ほぼ代替できる**（上の PKCE のボタン）。
> Hybrid が `c_hash`・`nonce` で守っていたもの（code の差し替え・リプレイ）は、PKCE と `nonce`・応答の `iss`（RFC 9207）で守られる。
> 逆に、**id_token が URL のフラグメントに載り**（履歴に残りうる）、**ブラウザで署名を確かめる必要がある**（Blazor は JS 相互運用が要った）。
> **`code token`・`code id_token token` は、access_token をフロント チャネルで返す Implicit 相当なので、扱わない。**
> **このサンプルは、ブラウザで JWS の署名を確かめる例として残す。**

| | 内容 |
|---|---|
| クライアント | **`SPA_Hybrid`**（`2ee77c67c8624f39a423c9b6c319c106`。秘密なし）。**雛形に無い**（MPAS は Hybrid の戻り先を `redirect_uri_token` から引き、`SPA_Application` はそこが空）。`container/Stub/Samples4SpRp.stub.json` に登録 |
| code の引き換え | **PKCE**（`code_verifier`。秘密は送らない） |
| 認可応答の id_token | **署名を確かめる**（フロント チャネルで届くので、TLS で発行者を確かめられない。§3.3.2.12 → §3.2.2.11）。鍵は `jwks_uri` から `kid` で引き、**alg は RS256・ES256・ES384・ES512 だけ**。**検証は Web Crypto**（Blazor は `wwwroot/js/jwsVerify.js` を JS 相互運用で呼ぶ。ブラウザでは .NET の RSA・ECDSA を使えない） |
| | `iss`・`aud`・`exp`・`nonce`、**`c_hash`（必須。§3.3.2.11）** |
| トークン応答の id_token | 上の PKCE と同じクレーム、**認可応答の id_token と同じ `iss`・`sub` か**（§3.3.3.6） |
| 扱わないもの | **`code token`・`code id_token token`**（access_token をフロント チャネルで返す **Implicit 相当**。MPAS の雛形も Implicit を閉じており、通らない） |

- **リソース サーバ（`ASPNETWebService`）の `OAuth2AndOidcClientIDs` に `SPA_Hybrid` を足した**（`aud` を確かめるため。#655）

- **前提 : MPAS の `SPA_Application` から `client_secret` を外す**（雛形 `_appsettings.json` と手元の `appsettings.json` の両方）。
  **MPAS は、`/token`・`/userinfo` の CORS で許すオリジンを、秘密を持たないクライアントの戻り先から導く**ため、
  秘密があると `http://localhost:5173` からの要求がブラウザで止まる（プリフライトに `Access-Control-Allow-Origin` が付かない）
- **React と Blazor は、同じ戻り先（5173）を使う。** 同時には動かさない
- **Blazor の `Properties/launchSettings.json` は、リポジトリの `.gitignore` の対象**（`**/Properties/launchSettings.json`）。
  ポートを 5173 にしてあるので、**コミットするなら `git add -f`**（net10.0 の MVC_Sample と同じ）
- **保存先は sessionStorage**（state・nonce・code_verifier は往復だけに使い、使ったら消す）。
  access_token も置くので、**XSS があれば読まれる**（簡素さを優先した。実運用では BFF などを検討する）

## 4.2 MVC（`DotNet/MVC/SpRp_MVC`、FAPI 1.0・2.0、一般の OIDC）

**MPAS の自己テストの FAPI1・FAPI2（CIBA を除く）を、別の配備で動く本物のクライアントに移したもの**（#668。FAPI2 は #668 の追加）。
**自己テストは 1 つの環境でサーバとクライアントを兼ねるので、クライアント役の設定（`SpRp_*`）だけで通ることは、ここで確かめる**（#666・MPAS#339）。
**net10.0（ASP.NET Core MVC）だけ。** DB と、Open棟梁 の P 層の基底クラスは使わない（SP / RP の部品の使い方だけを見せる）。

```powershell
cd root\programs\CS\Samples4SpRp\DotNet\MVC
.\1_Build.bat        # dotnet build SpRp_MVC.sln
.\2_Run.bat          # https://localhost:44336 で待ち受ける。ブラウザで開き、フローを選ぶ
```

**前提** : 基盤のビルド（`Build_netcore100`）、**スタブには `Samples4SpRp.stub.json` が要る**（`StubCompose.ps1` の既定。2.3 節）。
**待ち受けの URL は `appsettings.json` の `Kestrel` の節**（戻り先は登録と 1 文字も違ってはならないので、`launchSettings.json` に頼らない）。

| flow | client_id（設定のキー） | 認可要求 | トークン要求のクライアント認証 |
|---|---|---|---|
| `oauth2`（openid なし。`SpRp_Fapi1OAuth2Scope`） | `OAuth2AndOidcClientID` | **署名した Request Object（PS256）を PAR に預け（`private_key_jwt`）、`client_id` ＋ `request_uri` だけで送る**（#767） | **`private_key_jwt`（RFC 7523 §2.2。鍵は `SpRp_RsaPfxFilePath`）＋ PKCE S256 ＋ mTLS の拘束**（証明書は HttpClient が TLS で示す。#670・#767・#859） |
| `oidc`（`SpRp_Scope`） | 同上 | 同上 | 同上 |
| `pkce`（`SpRp_Scope`） | **`SpRp_Fapi1PkceClientID`**（サンプル独自のキー） | 平文のクエリ | **無し**（PKCE S256 の `code_verifier` だけ） |

**response_mode は `query`（既定）か `query.jwt`（JARM）。** 画面のリンクで選ぶ。**どの flow も code_challenge（S256）を送る**（`oauth2`・`oidc` は Request Object の中に入れる。E2E も確かめる）。
**`oauth2`・`oidc` は、アクセス トークンの `cnf.x5t#S256` が自分のクライアント証明書の指紋（SHA-256）でなければ NG にし、UserInfo も同じ証明書の mTLS で呼ぶ**（RFC 8705 §3。#859。署名は確かめない。トークン エンドポイントから TLS で直に受けた値で、確かめは自分の設定の診断であり、トークンを確かめるのは資源サーバの役目。`Fapi1Controller.VerifyCertificateBinding` の remarks）。DPoP の鍵・Request Object の署名鍵は `Fapi1Controller` の internal で FAPI2 と共有する。
PAR にしたのは、MPAS 独自の `/ros` と違い、Keycloak にもあるため（FAPI 1.0 Advanced では PAR は任意（§5.2.2 の 11））。

**FAPI 2.0（`Fapi2Controller`。`client_mode = fapi2`）** : **署名した Request Object（JAR。RFC 9101）を先に預け、`client_id` ＋ `request_uri` だけでリダイレクトする。**

| flow | 預け先 | 預けるときのクライアント認証 | トークン要求のクライアント認証 |
|---|---|---|---|
| `par` | **PAR**（RFC 9126。Discovery の `pushed_authorization_request_endpoint`） | `private_key_jwt` | **`private_key_jwt` ＋ PKCE S256 ＋ DPoP**（DPoP の証明を付ける版の `TokenRequestWithDPoPAsync`。#725） |
| `ros` | **MPAS 独自の `/ros`**（Discovery の `request_object_endpoint`。**後方互換の口**で、RFC の口は PAR）。**MultiPurposeAuthSite#497 から、MPAS の fapi2 の登録では `/authorize` で断られる**（PAR が必須。FAPI 2.0 Security Profile §5.3.2.2 の 2・3。#767） | 無し（Request Object の署名だけ） | 同上 |
| `par_mtls` | PAR | **`tls_client_auth`**（RFC 8705 §2。クライアント証明書。本文には `client_id` だけ） | **`tls_client_auth` ＋ PKCE S256**（方式を問わない版の `GetAccessTokenByCodeAsync`。#676。トークンは証明書に縛られる） |

- **`ros` は、今はどの IdP でも正常には通らない。断られる例として残している**（#767）。MPAS の fapi2 の登録は PAR を必須にし（MultiPurposeAuthSite#497。FAPI 2.0 Security Profile §5.3.2.2 の 2・3）、Keycloak には `/ros` が無い。
  E2E は、スタブで断られること（対照 `Ros`）だけを見る（2.4 節）。`/ros` は、MPAS の fapi2 以外の登録（normal や fapi1）でなら使える
- client_id は **`SpRp_Fapi2ClientID`**（`par_mtls` は **`SpRp_Fapi2MtlsClientID`**）、戻り先は **`SpRp_Fapi2RedirectUri`**（`/Fapi2/Callback`）。どれもサンプル独自のキーで、FAPI1 とは別の登録（`SpRp_MVC_FAPI2`・`SpRp_MVC_FAPI2_MTLS`）
- **クライアント証明書は `SpRp_ClientCertPfxFilePath`**（テスト用の `SHA256RSAClientCert.pfx`。Subject は `CN=MPAS Test Client`）。**起動のときに、部品の `HttpClient` に載せる**（`Program.CreateHttpClient`）。
  **証明書は、サーバが求めたときだけ送られる**ので、既定のスタブにはこれまでどおり届く。**`HttpClient` は静的でプロセス全体に効く**ので、`-Mtls` のスタブでは、ほかの flow の要求にも証明書が付く（FAPI1・FAPI2 の E2E は、どちらのスタブでも通ることを確かめた）
- **Request Object には、`code_challenge`（S256）と `exp`・`nbf`・`iat` を入れる**（`RequestObject.Create` の有効期間・PKCE を受ける版。#660・#675。FAPI 2.0 Security Profile §5.3.2.2、Message Signing §5.3.1）。署名鍵は `SpRp_RsaPfxFilePath`
- **アクセス トークンは送信者に縛る**（FAPI 2.0 Security Profile §5.3.2.1）。**`par`・`ros`（MPAS では `/authorize` で断られる）は DPoP**（RFC 9449。鍵はプロセスごとに作る EC の P-256。登録は要らない）、`par_mtls` は証明書（RFC 8705）。
  **`par`・`ros` は、`token_type` が `DPoP` でなければ NG にし**（RFC 9449 §5）、UserInfo も同じ鍵の証明を付けて呼ぶ（§7.1）。
  **`par_mtls` は、アクセス トークンの `cnf.x5t#S256` が自分の証明書の指紋でなければ NG にし**（RFC 8705 §3.1。FAPI1 の `oauth2`・`oidc` と同じ `Fapi1Controller.VerifyCertificateBinding`。署名は確かめない。#867）、結果の画面に縛った証明書を出す（E2E もその表示を確かめる）。
  MPAS は、fapi2 の登録で縛れないトークン要求を `invalid_request` で断る（MultiPurposeAuthSite#429。#725 で、それに合わせた）。結果の画面の `token_type` は `DPoP` になる
- **E2E 用の設定 `SpRp_Fapi2OmitDPoPForE2E`**（既定は無し＝`false`。`appsettings.json` には書いていない）：`true` なら、`par`・`ros` のトークン要求に DPoP の証明を付けない。
  `MvcFapi2E2E.ps1` の対照 `NoDPoP` が、IdP が縛れないトークン要求を断ることを見るためだけに使う（#848）。`token_type` を確かめるアプリの処理は省かない。**配備では使わない**
- **`aud` は、Request Object も `client_assertion` も IdP の issuer**（RFC 9101 §4、FAPI 2.0 Security Profile §5.3.2.1。MPAS は fapi2 の登録の `client_assertion` の `aud` を issuer に限る）
- **預けられなければ、リダイレクトせずに結果の画面で NG を出す**（IdP の `error` を見せる）
- **id_token は、暗号化されて返る**（MPAS は、fapi2 の登録に公開鍵があると Nested JWT にする。外側が JWE（RSA-OAEP・A256GCM。クライアントの公開鍵）、中が IdP の署名した JWS）。
  **自分の秘密鍵（`SpRp_RsaPfxFilePath`）での復号（`JWE_RsaOaepAesGcm_X509`）は、署名の鍵を引くため（中の JWS のヘッダの `kid`）だけに行い、
  検証には JWE のまま渡す**（`IdToken.Verify` が復号してから検証する）。結果の画面に「id_token の形」（中の JWS の `alg`）を出す
  - **復号した JWS を `IdToken.Verify` に渡すと断られる**（`CmnJwtToken.Verify` は、JWE の中なら ES256、素なら RS256 だけを受ける）
- 戻りの確かめは FAPI1 と同じ（下の表）。response_mode は Request Object に入れる

**一般の OIDC（`OidcController`。#772）** : **FAPI でない、コンフィデンシャル クライアントの認可コード ＋ PKCE（S256）＋ PAR。**
Open棟梁 の部品で、`SpRp_MVC2`（ASP.NET Core の OIDC）と同じことをする版で、**flow は `SpRp_MVC2` のスキームと 1 対 1 にした**（2.4.1 節）。

| flow（`SpRp_MVC2` のスキーム） | client_id（設定のキー） | 認可要求 | クライアント認証（PAR・トークン要求） |
|---|---|---|---|
| `secret`（`oidc`） | `SpRp_OidcClientID` | **パラメタ（`code_challenge` を含む）をそのまま PAR に預け**（RFC 9126 §2.1。Request Object は使わない）、`client_id` ＋ `request_uri` だけで送る | `client_secret_post`（`SpRp_OidcClientSecret`）＋ PKCE S256 |
| `pkjwt`（`oidc-pkjwt`） | `SpRp_OidcPkjwtClientID` | 同上 | `private_key_jwt`（PS256。鍵は `SpRp_RsaPfxFilePath`）＋ PKCE S256 |
| `secret_nopar`（`oidc-nopar`） | `SpRp_OidcClientID` | 平文のクエリ（`code_challenge` が載る） | `client_secret_post` ＋ PKCE S256 |

- 戻り先は **`SpRp_OidcRedirectUri`**（`/Oidc/Callback`）。登録は `SpRp_MVC_OIDC`・`SpRp_MVC_OIDC_PKJWT`（normal。3 節）。**Keycloak は PKCE S256 を必須にし、PAR は必須にしない**（`SpRp_MVC2` の登録と同じ形）
- **DPoP・JARM・暗号化した id_token は使わない。** 戻りの確かめ（`state`・`iss`・id_token・UserInfo の `sub`）は FAPI と同じ（下の表）。補助（`client_assertion` の作成・id_token の検証）は `Fapi1Controller` のものを共有する
- **`client_secret_post` にしたのは、`SpRp_MVC2`（ASP.NET Core の OIDC の既定）と揃えるため**
- **refresh_token が返れば、結果の画面から更新（`Refresh`。#845）と取り消し（`Revoke`。RFC 7009。#847）ができる。** どちらも、サインインと同じ方法で認証する（RFC 6749 §6・RFC 7009 §2.1）。
  refresh_token はサーバのセッションに置き、画面には出さない。**取り消した refresh_token は、セッションにわざと残す**（取り消しの応答は、無効なトークンでも 200 なので（RFC 7009 §2.2）、その後の「更新」が断られることで、取り消しが効いたことを見る。E2E が見る）。
  取り消しの口は Discovery の `revocation_endpoint`（無ければ取り消さずに NG。RFC 8414 §2 で任意）
- **結果の画面から、ログアウトできる**（`Logout`・`SignedOut`。OpenID Connect RP-Initiated Logout 1.0。#849。`SpRp_MVC2` と対）。
  「ログアウト」（`POST /Oidc/Logout`。状態を変える要求なので、POST にし、CSRF の対策（`ValidateAntiForgeryToken`）を付けた。`SpRp_MVC2` はライブラリに合わせた GET のリンク）で、
  **アプリのセッション（refresh_token・id_token）を消してから**、Discovery の `end_session_endpoint` へ、`id_token_hint`（サインインのときの id_token）・`post_logout_redirect_uri`・`state`・`client_id` を付けてリダイレクトする（§2。無ければ NG）。
  戻り（`GET /Oidc/SignedOut`。設定 `SpRp_OidcPostLogoutRedirectUri`。IdP に登録した値と同じ。3 節）では、`state` が送った値と同じかを確かめる（§3）。
  **id_token は、refresh_token の有無によらずセッションに置く**（更新・取り消しは、refresh_token が無ければ断る）

**確かめていること**（サンプルとして、省かずに書いてある）

| 段 | 確かめること |
|---|---|
| 共通 | **Discovery の `issuer` が `SpRp_Issuer` と一致するか**（OpenID Connect Discovery 1.0 §4.3） |
| 戻り（JARM） | **署名・`iss`・`aud`・`exp`**（`ResponseObject.Verify`。JARM §4.4）。**JARM を求めたのに素の応答なら断る**（署名の無い応答に落とさせない）。使うのは、検証した応答の中の `code`・`state` だけ |
| 戻り | `state`（RFC 6749 §10.12）、応答の `iss`（在れば。RFC 9207） |
| トークン | `error` を失敗にする。`access_token` が在るか |
| `oidc`・`pkce`・FAPI2・一般の OIDC | **id_token の署名・`iss`・`aud`・`exp`・`at_hash`・`c_hash`（在れば）・`nonce`**。**UserInfo の `sub` が id_token と同じか**（OpenID Connect Core 1.0 §5.3.2） |

- **id_token・JARM の鍵は、ヘッダの `kid` で `jwks_uri` から引く**（`RemoteJwkSetStore`）。**`alg` は非対称のもの（`JwsFactory.SupportedAlgs`）に限る**
- **state・nonce・code_verifier は、セッションに置き、戻りで 1 回だけ使って消す**
- **トークンそのものは画面に出さない**（id_token のクレームと UserInfo だけ）

**MPAS の fapi1 の登録について（スタブで確かめたこと）**
- **MultiPurposeAuthSite#512 から、FAPI 1.0 Advanced §5.2.2 を、登録の項目によらず強制する**（#767 で追随した）：
  署名した Request Object（1。PAR の `request` か `/ros`。MPAS#498）、送信者に縛ったアクセス トークン（5。DPoP か mTLS。MPAS#499）、
  クライアント認証（14・16。`private_key_jwt` か mTLS。**PKCE だけの引き換えは通らない**。MPAS#500）
- **`client_secret` では通らない。** Hybrid（`code id_token`）も通らない
- **`private_key_jwt` は、登録に `token_endpoint_auth_method` の明示が要る**（鍵を登録しただけでは、その方法で通らない。MPAS#307）
- **`pkce` の flow（秘密も鍵も持たない別のクライアント `SpRp_MVC_PKCE`）は、MPAS では認可要求の段で断られる**（Request Object に署名する鍵が無い）。
  **Keycloak も、realm の client policy で断る**（#771）。**どの IdP でも断られる例として残す**（E2E は、どちらの IdP でも断られることを見る。FAPI2 の `ros` と同じ扱い）

**扱っていないもの**（#668。FAPI 2.0 は #668 では見送ったが、部品（#670・#675・#676）がそろったので #668 の追加で入れた）

| もの | 理由 |
|---|---|
| **CIBA**（FAPI2） | 認証デバイスの登録が要る（MPAS の E2E でも Skip） |
| **net48**（ASP.NET MVC 5） | 後の段で、別のプロジェクトとして足す |

## 4.3 MVC2（`DotNet/MVC2/SpRp_MVC2`。Open棟梁 の部品を使わない RP・SP）

**Open棟梁 の部品（`Touryo.Infrastructure.Framework.Authentication`）を使わず、広く使われている別の実装で、MPAS にサインインする**（#762）。
**MPAS も同じ部品を使っているので、同じ部品どうしでは、仕様の読み違いを共有しうる。別の実装を相手にして、相互運用を確かめる。**
**net10.0（ASP.NET Core MVC）だけ。** Open棟梁 の DLL を参照しないので、基盤のビルドは要らない。

| 種別 | ライブラリ | ライセンス |
|---|---|---|
| OIDC（コンフィデンシャル クライアント） | ASP.NET Core の `Microsoft.AspNetCore.Authentication.OpenIdConnect`（10.0.x） | MIT |
| SAML2（SP） | `ITfoxtec.Identity.Saml2.MvcCore`（4.23.x。依存の `Microsoft.IdentityModel.Tokens.Saml` は MIT） | BSD-3-Clause |

```powershell
cd root\programs\CS\Samples4SpRp\DotNet\MVC2
.\1_Build.bat        # dotnet build SpRp_MVC2.sln
.\2_Run.bat          # https://localhost:44337 で待ち受ける。ブラウザで開き、方式を選ぶ
```

**前提** : **スタブには `Samples4SpRp.stub.json` が要る**（`StubCompose.ps1` の既定。クライアント `SpRp_MVC2_OIDC`・`SpRp_MVC2_PKJWT`。3 節）。
**待ち受けの URL は `appsettings.json` の `Kestrel` の節**（戻り先は登録と 1 文字も違ってはならないので、`launchSettings.json` に頼らない）。

| 方式（スキーム） | 認可要求 | クライアント認証 |
|---|---|---|
| `oidc` | **PAR**（ライブラリの既定。下記）＋ PKCE（S256）、応答は `form_post` | `client_secret_post`（ライブラリの既定） |
| `oidc-pkjwt` | 同上 | **`private_key_jwt`**（PAR の要求とトークン要求の両方。`aud` は issuer） |
| `oidc-nopar` | PAR を使わない（認可要求に `code_challenge` が載る）、応答は `form_post` | `client_secret_post` |

- 結果の画面に、id_token と UserInfo のクレームと、トークン（`SaveTokens`）を出す。**ログアウトは RP-Initiated Logout**（`end_session`。`id_token_hint`・`post_logout_redirect_uri` はライブラリが付ける）
- **refresh_token の更新（`Refresh`。#845）と取り消し（`Revoke`。RFC 7009。#847）は、ライブラリに口が無いので、アプリが要求を送る。** どちらも、サインインと同じ方法で認証する（クライアント認証の付け方は `HomeController.AddClientAuthentication` で共通）。
  取り消した refresh_token は Cookie にわざと残す（`SpRp_MVC` と同じ作り。その後の「更新」が断られることで、取り消しが効いたことを見る）

**ライブラリの既定のまま通すことを先に確かめた。** 既定から変えたものと、その理由（`Program.cs` の remarks にも書いた）。

| 設定 | 既定 | このサンプル | 理由 |
|---|---|---|---|
| `GetClaimsFromUserInfoEndpoint` | false | true | UserInfo を引き、`sub` の一致を確かめる（ライブラリが確かめる） |
| `SaveTokens` | false | true | トークンを画面に出し、refresh_token を見る |
| `MapInboundClaims` | true | false | `sub` などを WS-Fed の長い名前に読み替えない |
| `private_key_jwt` | 無い | 足した（`OnPushAuthorization`・`OnAuthorizationCodeReceived` で `client_assertion` を付ける） | **ASP.NET Core の OIDC は `private_key_jwt` を持たない** |

**MPAS を相手にして分かったこと**（#762）
- **.NET 9 以降の ASP.NET Core の OIDC は、Discovery に PAR の口があれば、既定で PAR を使う**（`PushedAuthorizationBehavior.UseIfAvailable`）。
  MPAS は PAR の口を出しているので、何も設定しなくても PAR で通る。PKCE は PAR の要求（裏の通信）に載るので、ブラウザ側から `code_challenge` は見えない
- **`private_key_jwt` は、PAR の要求にも付ける必要がある**（RFC 9126 2.1）。付けないと PAR が `invalid_client` で断られる。
  **PAR の要求のときは、`context.Options.Configuration` がまだ null** なので、`aud` には設定の Authority（＝ issuer）を使う
- `offline_access` は MPAS の Discovery の `scopes_supported` に無いが、求めても断られず、refresh_token が返る
- **E2E を PowerShell 5.1 で回すと、相関の Cookie が捨てられる**（.NET Framework の `CookieContainer` は、Path が要求の URL の頭と一致しない Cookie を捨てる。
  ASP.NET Core の相関・nonce の Cookie は Path が戻り先）。アプリの既定は変えず、E2E の側で `Set-Cookie` を読んで足している（`E2E/Mvc2E2E.ps1`）

**SAML2（`Saml2Controller`。ITfoxtec）**：SP 起点で、AuthnRequest を HTTP-Redirect Binding で送り（署名は `SigAlg`・`Signature` のクエリ）、応答を HTTP-POST Binding で受ける（ACS は `/Saml2/Acs`）。

- **SP の entityID は `http://<client_id>`**（`SpRp:Saml2:Issuer`。MPAS は「http://」を除いた値で登録を引く）。AuthnRequest の署名鍵は、OIDC の `private_key_jwt` と同じテスト用の鍵（登録の `jwk_rsa_publickey`）
- **応答の検証（署名・Issuer・Audience・有効期限・Destination）はライブラリ**、**InResponseTo（どの要求への応答か）はアプリ**（要求の ID を Cookie に控えて照合する）
- ライブラリの既定から変えたもの：**`SignAuthnRequest = true`**（署名の鍵を渡しただけでは署名しない）、
  **`CertificateValidationMode = None`・`RevocationMode = NoCheck`**（IdP の署名の証明書はテスト用の自己署名で、信頼はメタデータに載った証明書そのもので決める。本番では配り方に合わせて決める）
- **SLO は扱っていない**（ログアウトは、アプリの Cookie を消すだけ）

**MPAS を相手にして見つけた、Open棟梁 の部品の不適合**（#762。#763 で直し、MultiPurposeAuthSite#512 で MPAS が取り込んだ）

| 不適合 | 部品 | 原典 | 直す前のサンプルの扱い |
|---|---|---|---|
| **AuthnRequest の `NameIDPolicy` を必須にしている**（無い要求は、署名が正しくても断る） | `Framework/Authentication/SAML2Bindings.cs` の `VerifyByXPath` | SAML 2.0 Core 3.4.1（`NameIDPolicy` は任意） | **回避した**：`NameIDPolicy` を付けて送る（`Saml2Controller.Login` の `nameIdPolicy`。`false` で再現できる） |
| **応答の署名の `SignedInfo` の正規化が Inclusive C14N**（.NET の `SignedXml` の既定のまま） | `Public/Security/Xml/SignedXml2.cs` の `Create` | SAML 2.0 Core 5.4.3（Exclusive C14N を SHOULD） | **回避できない**：ITfoxtec は Exclusive C14N しか受けず、広げる設定も無い。応答の検証で断る |

- **どちらも、Open棟梁 の部品どうし（MPAS と、Open棟梁 の SP）では気付けない。** 別の実装を相手にして、初めて見つかった
- **#763 の直しで作ったスタブ（MultiPurposeAuthSite#512）で、サインインと NameIDPolicy の無い要求が通ることを、E2E の正常のケースで確かめる**（2.7 節）。`Saml2Controller.Login` は、いまも既定で `NameIDPolicy` を付けて送る

E2E は 2.7 節。

## 4.4 SPA2（`JS/Samples4SpRp/SpRp_React2`。Open棟梁 の部品を使わない SPA）

**Open棟梁 の部品（`SpRp_React` の `src/touryo`）を使わず、`oidc-client-ts`（3.5.x。Apache-2.0）で MPAS にサインインする**（#762）。
React 19・Vite・TypeScript。**秘密を持たない公開クライアント**で、code は PKCE で引き換える。

```powershell
cd root\programs\JS\Samples4SpRp\SpRp_React2
.\StartUp.bat       # npm ci（node_modules が無ければ）と npm run dev。http://localhost:5177
```

**前提** : **スタブには `Samples4SpRp.stub.json` が要る**（クライアント `SpRp_React2`。3 節）。
**ポートは 5177 に固定**（`vite.config.ts` の `strictPort`。戻り先は登録と 1 文字も違ってはならない）。
**MPAS は、秘密を持たないクライアントの戻り先から、`/token`・`/userinfo` の CORS で許すオリジン（`http://localhost:5177`）を導く**ので、CORS の設定は要らない。

| 画面 | 中身 |
|---|---|
| `/` | サインイン・結果（id_token と UserInfo のクレーム、トークンの有無）・トークンの更新・リソース サーバ（`/api/json/claims`）の呼び出し・ログアウト |
| `/callback` | 認可応答の戻り先（`signinRedirectCallback`。終わったら `/` へ） |

**ライブラリの既定のまま通すことを先に確かめた。** 既定から変えたもの（`src/oidc.ts` にも書いた）。

| 設定 | 既定 | このサンプル | 理由 |
|---|---|---|---|
| `loadUserInfo` | false | true | UserInfo を引いて、クレームに足す（`sub` の一致はライブラリが確かめる） |
| `automaticSilentRenew` | true | false | 更新を、ボタン（と E2E）で明示して確かめる |
| `userStore` | sessionStorage | sessionStorage（明示） | 既定と同じ。タブを閉じると消える |

- **`main.tsx` で `StrictMode` にしない**（開発時に effect が 2 回走ると、戻りの処理が同じ code・state を 2 回使い、2 回目が失敗する）
- リソース サーバの呼び出しは、E2E（2.8 節）でも見る（#843。リソース サーバの `OAuth2AndOidcClientIDs` に client_id を足し、Keycloak のクライアントに audience mapper を足した。ASPNETWebService の CORS は `AllowAnyOrigin`）

**MPAS を相手にして分かったこと**（#762）

- **MPAS は、公開クライアントにも refresh_token を出す。** 以前は refresh_token のグラントにクライアント認証を求め、SPA は更新できなかった（`invalid_client`・`Invalid credential.`）。
  RFC 6749 6 は、秘密を持たないクライアントの更新に認証を求めない（**MultiPurposeAuthSite#506 に起票し、MPAS が直した**）。
  **E2E は、更新できることを確かめる**（スタブ・Keycloak とも）。`scope` に `offline_access` を入れなくても refresh_token が返る
- **PKCE（S256）・`state`・`nonce`・UserInfo・RP-Initiated Logout は、既定のまま通った**
- **oidc-client-ts は、id_token の署名・`iss`・`aud`・`exp` を確かめない**（3.5 のソースで確かめた。id_token はデコードするだけで、確かめるのは `nonce`・`sub` の有無と、UserInfo の `sub` の照合）。
  トークン エンドポイントから TLS で直に受けるので、署名の検証は省いてよい（OIDC Core 3.1.3.7 の 6）が、`iss`・`aud`・`exp` は省けない（同 2・3・9）。
  **そのため、MPAS の鍵を入れ替えても、このサンプルには影響が無い**（4.7 節）。以前の版のこの節は「id_token の検証」が通ったと書いていたが、誤りだった

E2E は 2.8 節。

## 4.5 SPA2（`JS/Samples4SpRp/SpRp_Blazor2`。Open棟梁 の部品を使わない SPA）

**Open棟梁 の部品（`SpRp_Blazor` の `Touryo`）を使わず、Blazor WebAssembly 標準の認証（`Microsoft.AspNetCore.Components.WebAssembly.Authentication` 10.0.x。MIT）で MPAS にサインインする**（#762）。
**秘密を持たない公開クライアント**で、code は PKCE で引き換える。中身は oidc-client-js（1.x 系）を包んだ `AuthenticationService.js` である。

```powershell
cd root\programs\JS\Samples4SpRp\SpRp_Blazor2
.\StartUp.bat       # dotnet run。http://localhost:5178
```

**前提** : **スタブには `Samples4SpRp.stub.json` が要る**（クライアント `SpRp_Blazor2`。3 節）。**ポートは 5178**（`StartUp.bat` の `--urls`。`Settings.cs` の `AppRootUrl` と同じ）。

| 画面 | 中身 |
|---|---|
| `/` | サインイン・結果（id_token と UserInfo のクレーム、access_token の有無・scope）・リソース サーバの呼び出し・ログアウト |
| `/authentication/{action}` | ライブラリの口（`login`・`login-callback`・`logout`・`logout-callback`・`logged-out`）。失敗の理由を出す |

**ライブラリの既定のまま通すことを先に確かめた。** 既定から変えたもの（`Program.cs` にも書いた）。

| 設定 | 既定 | このサンプル | 理由 |
|---|---|---|---|
| `DefaultScopes` | `openid`・`profile` | `email` を足す | UserInfo の `email` を得る |
| `RedirectUri`・`PostLogoutRedirectUri` | 基底の URL ＋ `authentication/login-callback`・`logout-callback` | 同じ値を明示 | IdP の登録と 1 文字も違ってはならないので、読んで分かるようにする |

**分かったこと**（#762）

- **トークンの更新を、アプリから明示する口が無い**（`IAccessTokenProvider.RequestAccessToken` は、期限が近いときだけライブラリが更新する）。refresh_token も見せない。
  E2E の「トークンの更新」は対象外にした。更新は refresh_token で行う作りである（秘密を持たないクライアントの更新は、MultiPurposeAuthSite#506 で MPAS が受けるようになった。期限を待って確かめてはいない）
- **保存した `state` に無い戻りは、別の操作の残りとみなして何もしない**（`AuthenticationService.js` の `completeSignIn` が `operationCompleted` を返す）。
  戻り先に「Completing login...」のまま留まり、トークン要求は送らない。断り方は静かだが、サインインはしない
- **失敗の理由を「There was an error signing in.」とぼかす**（IdP の `error_description` を画面に出さない）。E2E の対照は、ブラウザが受けたトークン要求の応答で判定する
- **PKCE（S256）・id_token の検証・UserInfo・RP-Initiated Logout は、既定のまま通った**

E2E は 2.8 節。

## 4.6 CLI2（`DotNet/CLI2/SpRp_CLI2`。Open棟梁 の部品を使わない CLI）

**Open棟梁 の部品を使わず、`Duende.IdentityModel.OidcClient` 7.1.x（Apache-2.0）で MPAS にサインインする**（#762）。net10.0 だけ。**秘密を持たない公開クライアント**。

```powershell
cd root\programs\CS\Samples4SpRp\DotNet\CLI2
.\1_Build.bat        # dotnet build SpRp_CLI2.sln（CS\11_Build_SpRp_sample.bat にも入っている）
.\2_Device.bat       # device : 表示された URL を別の端末のブラウザで開き、ログインして承認する
.\3_Pkce.bat         # pkce   : 既定のブラウザが開く。戻りは http://localhost:12345/ で受ける
```

**前提** : **スタブには `Samples4SpRp.stub.json` が要る**（クライアント `SpRp_CLI2`。3 節）。設定は出力フォルダの `appsettings.json` の `SpRp` の節。

| コマンド | 中身 |
|---|---|
| `pkce [--no-browser]` | 認可コード ＋ PKCE（`OidcClient.LoginAsync`）。戻りはループバック（RFC 8252。`LoopbackBrowser.cs`）。state・nonce・PKCE・UserInfo はライブラリ。refresh_token が返れば、続けて更新する |
| `device` | Device Authorization Grant（RFC 8628）。**OidcClient に無いので、`Duende.IdentityModel` の要求の部品で組む**（デバイス認可要求・ポーリング）。id_token の検証と UserInfo（`sub` の一致）は、pkce と同じ部品 |

**ライブラリの既定から変えたもの**（`Program.cs` にも書いた）

| 設定 | 既定 | このサンプル | 理由 |
|---|---|---|---|
| `IdentityTokenValidator` | **無い**（渡さないと、id_token を受けたところで例外） | `JwtIdentityTokenValidator`（Microsoft の `JsonWebTokenHandler`。MIT） | **OidcClient 7.x は id_token の検証器を持たない**（以前の別パッケージ `IdentityModel.OidcClient.IdentityTokenValidator` は、名前空間が `Duende.` に替わる前の 6.0.0 まで） |
| `Browser` | 無い | `LoopbackBrowser`（`HttpListener`） | OidcClient はブラウザを持たない |

**MPAS を相手にして分かったこと**（#762）

- **MPAS の PAR の口は、以前は資格情報でのクライアント認証を必須にしており、秘密を持たないクライアントの要求を `invalid_client`（401）で断った。**
  RFC 9126 2 は、PAR の口のクライアント認証を「トークン エンドポイントと同じ規則」とし、MPAS のトークン エンドポイントは秘密なし ＋ PKCE の引き換えを受けるので、口によって食い違っていた。
  サンプルは PAR を止めて回避していたが、**MultiPurposeAuthSite#507 で MPAS が直したので、ライブラリの既定（PAR を使う）に戻した**
- **登録（`client_mode` = `device`）にも、refresh_token が返る**（MultiPurposeAuthSite#634 で MPAS が返すようにした。それまでは `ClientModePolicy` の refresh_token の行が `device` を通さなかった）。スタブでも PKCE の更新まで進む（秘密を持たないクライアントの更新は、MultiPurposeAuthSite#506 で MPAS が受けるようになった。#883）
- **state・PKCE・nonce・id_token の検証・UserInfo、Device の拒否（`access_denied`）は、ライブラリの既定のまま通った**
- **`-Idp KCK` でも回る**（IdP は環境変数 `SpRp__Authority` で差し替える。2.5 節）。Keycloak も PAR と refresh_token の更新を受ける

E2E は 2.2 節。

## 4.7 鍵の入れ替え

**MPAS が id_token・access_token の署名の鍵を入れ替えたとき、RP が `jwks_uri` を読み直して受けるか**を確かめた（Open棟梁 の部品を使わないサンプルは #762、Open棟梁 の部品は #752）。

**新しい鍵の作り方**（MPAS のファイルは変えない。手順は `E2E/StubKeyRotation.ps1` にまとめた）：スタブが読むリソース（`STUB_RESOURCE_DIR`。既定は `C:/root/files/resource`）の `X509` と `MultiPurposeAuthSite`（`Log` を除く）を `-OutputDir` に写し、

| 差し替えるファイル | 差し替える元 |
|---|---|
| `X509\SHA256RSA_Server.pfx`・`.cer`（署名の鍵） | `X509\SHA256RSA_Upstream.pfx`・`.cer`（kid `ZB2dUcdK…`） |
| `MultiPurposeAuthSite\JwkSet.json`（`jwks_uri` の中身） | `MultiPurposeAuthSite\JwkSet_Upstream.json`（**新しい鍵と、元の鍵（kid `W8YPrSZD…`）を並べた**もの） |

その写しを `STUB_RESOURCE_DIR` にして、スタブを起こし直す。**利用者などの状態は、起こし直すと消える**（スタブはメモリに持つ）。**終われば、元の鍵で起こし直す。**
**`-KeyRotation` は `-Idp Stub` だけ**。**CI の `linux-stub` が、3 本（`ExternalLoginE2E.ps1`・`Mvc2E2E.ps1`・`Spa2E2E.ps1`）をジョブの最後で回す**（#870）。起こし直すときに `-Mtls` を付けないので、ほかの E2E のすべての後に置く。結果は IdP の比較に入れない（artifact `stub-logs-linux-keyrotation`）。

### Open棟梁 の部品（#752）

**長く動き、鍵をキャッシュする RP で確かめた。** 起動のたびに取り直す RP（`SpRp_CLI`）と、サインインのたびに取り直す SPA の部品（Hybrid の id_token）は、入れ替えの影響を受けない。

| RP（部品） | E2E | 結果 | 分かったこと |
|---|---|---|---|
| リソース サーバ `ASPNETWebService`（access_token。`JwkSetStore`） | `Spa2E2E.ps1 -KeyRotation`（`SpRp_React` の 2.8.1 節のケースを、入れ替えの前後で。**リソース サーバは動かしたまま**） | **入れ替えの後も、すべて通る** | 知らない kid が来て、前の取得から `JwkSetUpdateIntervalInSeconds`（既定 10 秒）を過ぎていれば、`jwks_uri` を取り直す。**送った access_token の kid が、前 `W8YPrSZD…` → 後 `ZB2dUcdK…` に替わった**ことも見る |
| 外部ログインの `MVC_Sample`（net10.0。id_token。`RemoteJwkSetStore`） | `ExternalLoginE2E.ps1 -KeyRotation`（OIDC） | **前の取得から 1 分以内なら断り、過ぎれば通る** | 同じ URL の取り直しを `MinRefetchInterval`（既定 1 分）に 1 回までに抑える（取り直しを使った負荷を避けるため）。E2E は、入れ替えの直後（前のログインから 10 秒ほど）の 1 回目が断られ、65 秒後の 2 回目で通ったことを記録する |

- **E2E の入れ替えは、前の取得の直後に行う**ので、`MVC_Sample` の 1 回目が断られる。**実際の入れ替えは、前の取得から 1 分より後になることが多く、そのときは最初のサインインで取り直して通る**
- それでも、**新しい鍵を JWK Set に先に並べ、RP が読み直した後に、署名の鍵を替える**のが安全である（下の MVC2 と同じ）
- PowerShell 5.1・7 で確かめた。**net48 の外部ログインのサンプルは、まだ確かめていない**

### Open棟梁 の部品を使わないサンプル（#762）

| サンプル | 結果 | 分かったこと |
|---|---|---|
| MVC2（ASP.NET Core の OIDC。`Mvc2E2E.ps1 -KeyRotation`） | **入れ替えの直後の 1 回目は断り、2 回目で通る** | 知らない kid の id_token を `IDX10503`（署名の検証の失敗）で断り、そのとき JWK Set の読み直しを頼む（`RefreshOnIssuerKeyNotFound`。既定で true）。**その回のサインインは失敗し、次から通る**。PowerShell 5.1・7 で確かめた |
| Blazor2（oidc-client-js 1.x） | 新しい鍵のスタブで、全ケースが通る（chromium・firefox） | **画面を読み込むたびに JWK Set を取る**ので、入れ替えの影響を受けない（署名は検証している） |
| React2（oidc-client-ts） | 同上 | **id_token の署名を検証しない**ので、もともと鍵に依らない（4.4 節） |
| CLI2（Duende.IdentityModel.OidcClient） | 新しい鍵のスタブで、全ケースが通る | 起動するたびに Discovery と JWK Set を取る |

- **ASP.NET Core の RP を相手にするなら、新しい鍵を JWK Set に先に並べ、RP が読み直した後に、署名の鍵を替える**（MPAS の `appsettings.json` の `PreviousSigningCerFilePaths` の説明と同じ順）。
  RP が JWK Set を自分から読み直す間隔は、ライブラリの既定（`ConfigurationManager` の `AutomaticRefreshInterval`）による。**一度に替えると、RP ごとに 1 回、サインインが失敗する**
- **SAML2（ITfoxtec）の鍵の入れ替えは、まだ確かめていない**（`-KeyRotation` は OIDC のサインインで見る）
- Blazor2・React2・CLI2 は、E2E のスクリプトに入れ替えの手順を持たない（新しい鍵のスタブを手で起こし、`Spa2E2E.ps1`・`CliLoginE2E.ps1` を回した）

## 4.8 書き換えた SAML の応答（XML への攻撃。#753）

**SAML2 の SP の役（WebApp のサンプルの外部ログイン）に、IdP が正しく署名した応答を書き換えて届け、別の利用者でサインインさせないか**を確かめる。
攻撃する側は、自分の利用者で IdP から正しい応答を 1 つ受け取り、それを書き換えて ACS へ送る、という形である。

```powershell
cd root\programs\CS\Samples4SpRp\E2E
.\ExternalLoginE2E.ps1 -Tamper            # スタブ。5 対象 × 8 件（基準 1 ＋ 書き換えの型 7）
.\ExternalLoginE2E.ps1 -Tamper -Idp KCK   # Keycloak
```

**CI の `linux-stub`・`linux-kck` が回す**（Linux の上では net10.0 の `MVC_Sample` だけ。結果は IdP の比較に入れない。#870）。net48・WebForms の対象は、手元で回す。

**IdP が返す自動送信のフォームを ACS へ POST する手前で、`SAMLResponse` を書き換える**（書き換えるのはスクリプトの中。スタブ・Keycloak は変えない）。
対象ごとに、まず書き換えない応答でサインインし（基準）、画面の「You has signed-in as "…"」から利用者の名前を控える。

| 書き換えの型 | 期待 | 部品の単体テスト |
|---|---|---|
| 署名の付け替え：署名した Assertion の前に、別の Assertion（利用者 `evil-753@example.com`） | サインインしない | `SAML2AttackTests.Wrapping_EvilAssertionInResponse_Rejected` |
| 署名の付け替え：Response の署名を外し、Assertion を差し替える | サインインしない | `SAML2AttackTests.ResponseSigned_StripSignature_Rejected` |
| 署名の付け替え：Response の署名の `ds:Object` に、別の Assertion | **署名は通る**（署名の要素は署名の対象から外れる）。基準と同じ利用者でサインインする | `SAML2AttackTests.Wrapping_EvilAssertionInSignatureObject_SignedValues` |
| コメントの挿入：NameID・属性の値の途中（CERT/CC VU#475445） | **署名は通る**。基準と同じ利用者（値の全体）でサインインする | `SAML2XmlParsingTests.CommentInjection_ReadsWholeValue` |
| DTD の追加：使わない内部の実体 | サインインしない（署名は合うが、部品が DTD を含む応答を読まない。2026/12/11 までは、基準と同じ利用者でサインインした。#770） | `SAML2XmlParsingTests.Doctype_SignedResponse_Rejected` |
| XML 爆弾：Billion Laughs | サインインしない | `SAML2XmlParsingTests.Bomb_WithReason_Unreadable` |
| XXE：外部の一般実体（URL） | サインインしない。**外へ取りに行かない**（スクリプトの中で待ち受け、接続が来ないこと） | `SAML2XmlParsingTests.Xxe_Url_NotFetched` |

**どの型も、ACS と戻った先が 500 番台でないこと**を見る。**部品の単体テストの判定と、サンプルの画面での結果が一致する**（サンプルが部品の外で値を読み直していない）。
**一致を見るのは結果（サインインしたか・誰で）までで、断った理由は見ていない**（サンプルの画面には出ない）。理由は部品の単体テストで見る（署名の検証 `SAML2Bindings.VerifyPost` で断ることも確かめている）。

**結果**（2026/12/11。PowerShell 7。スタブは C# の 3 対象を 5.1 でも）：スタブ・Keycloak とも、5 対象（C#・VB の MVC・WebForms の net48、MVC の net10.0）× 8 件がすべて OK。
DTD の追加は、どの対象もサインインしない（部品が DTD を含む応答を読まなくなった。#770。2026/12/10 の結果では、基準と同じ利用者でサインインした）。

- **起動済みの MPAS（net48・net10.0）を IdP にはしていない**（#752 と同じく、スタブ（MPAS の net10.0 版）と Keycloak）
- **Assertion だけを署名した応答**（Response を署名しない。SAML 2.0 Profiles 4.1.4.5 が求める形）は、部品が受ける（#769。2026/12/10 までは断っていた）。
  スタブと Keycloak の既定のクライアントは Response を署名するので、**Keycloak に「Assertion だけを署名する」SAML のクライアント**（`http://SpRp_Saml2_AssertionSigned_MVC`・`…_WebForms`）を置き、
  `ExternalLoginE2E.ps1 -Idp KCK -AssertionSigned` が、サンプルの `OAuth2AndOidcClientID`・`SpRp_Saml2SpEntityId` をそれに差し替えてサインインする
  （**IdP の応答が本当に Assertion だけを署名した形かも確かめる**。CI の `linux-kck` でも回る）。付け替えの型は、部品の単体テスト（`SAML2AttackTests`）が Assertion だけを署名した応答にも当てる
- MVC2（ITfoxtec。Open棟梁 の部品を使わない SP）には当てていない

## 4.9 Open棟梁 の部品を使う版と、使わない版（2 版）の比較（CLI・MVC）

**同じ MPAS に、Open棟梁 の部品でサインインする版と、ほかのライブラリでサインインする版（名前の末尾が 2）を比べる。**
2 版は、ライブラリだけでなく、**扱うフロー・プロファイルと、ファイルの分け方が違う**ので、ソースを突き合わせても、ほとんど一致しない（2026-12-10 に WinMerge で確かめた）。
**違いは、重なるフローに絞り、段ごとにどちらが受け持つかで見る。** SPA（React・Blazor）は [`JS/Samples4SpRp/README.md`](../../JS/Samples4SpRp/README.md) の 8 節。

### 4.9.1 扱うフロー・プロファイル

| 組 | Open棟梁 の部品を使う版 | 使わない版 | 重なるフロー |
|---|---|---|---|
| CLI | `SpRp_CLI`：Device・PKCE。サーバのバッチを模した Client Credentials・JWT Bearer・ROPC | `SpRp_CLI2`：Device・PKCE だけ（Duende.IdentityModel.OidcClient） | **Device・PKCE** |
| MVC | `SpRp_MVC`：**FAPI 1.0・FAPI 2.0**（`private_key_jwt`・PKCE・PAR・MTLS・JARM）、**一般の OIDC**（PAR＋PKCE、`client_secret`・`private_key_jwt`。#772） | `SpRp_MVC2`：**OIDC**（ASP.NET Core 標準。PAR＋PKCE、`client_secret`・`private_key_jwt`、RP-Initiated Logout）・**SAML2**（ITfoxtec。SP 起点） | **一般の OIDC**（ログアウトを除く） |

- **MVC2 と同じ OIDC を Open棟梁 の部品で行っているのは、`SpRp_MVC` の `Oidc`**（#772。flow と E2E のケースを 1 対 1 にした。2.4.1 節）。
  **SAML2 は、WebApp の `MVC_Sample`（net10.0。`Samples4NetCore/Backend/MVC_Sample`）の外部ログイン**である（OIDC も行うが、PKCE・PAR を使わない）。4.9.2 節の表は、OIDC を `SpRp_MVC`、SAML2 を `MVC_Sample` にした
- MPAS に登録したクライアント（`client_id`）も、版ごとに別である

### 4.9.2 段ごとの受け持ち

**「自前」はサンプル（と Open棟梁 の部品の呼び出し）が書いている所、「ライブラリ」はライブラリの既定に任せている所。**

#### CLI の PKCE・Device

| 段 | `SpRp_CLI`（Open棟梁 の部品） | `SpRp_CLI2`（Duende.IdentityModel.OidcClient） |
|---|---|---|
| Discovery・issuer の照合 | 自前（`Discovery.cs`。`OAuth2AndOIDCClient.GetDiscoveryDocumentAsync`） | ライブラリ（`OidcClient`。Device は `GetDiscoveryDocumentAsync`） |
| state・nonce・code_verifier を作る | 自前（`PkceFlow.cs`。`GetPassword.Base64UrlSecret`・`OAuth2AndOIDCClient.PKCE_S256_CodeChallengeMethod`） | ライブラリ（`LoginAsync`） |
| 認可要求（PAR） | 自前で URL を組み立てる。**PAR は使わない** | ライブラリ。**Discovery に PAR の口があれば PAR**（既定） |
| ブラウザ・ループバックの戻り | 自前（`PkceFlow.cs` の `HttpListener`） | **自前**（`LoopbackBrowser.cs`。ライブラリはブラウザを持たない） |
| state の照合 | 自前 | ライブラリ |
| トークン要求 | 部品（`OAuth2AndOIDCClient.GetAccessTokenByCodeAsync`） | ライブラリ |
| id_token の検証（署名・iss・aud・exp） | 部品（`IdToken.Verify`。鍵は `RemoteJwkSetStore` で kid から引く）＋ at_hash・c_hash | **自前**（`JwtIdentityTokenValidator.cs`。Microsoft の `JsonWebTokenHandler`。OidcClient 7.x は検証器を持たない） |
| nonce の照合 | 自前（`IdTokenVerifier.cs`） | ライブラリ |
| UserInfo（sub の一致） | 部品（`UserInfo.cs`） | ライブラリ（PKCE）・自前（Device） |
| Device の要求・ポーリング | 部品（`DeviceAuthZRequestAsync`・`GetAccessTokenByDeviceAuthZAsync`） | Duende.IdentityModel の要求の部品（`RequestDeviceAuthorizationAsync`・`RequestDeviceTokenAsync`） |
| refresh_token での更新 | **PKCE では行わない**（ROPC で行う。#752） | ライブラリ（`RefreshTokenAsync`） |

#### MVC の一般の OIDC（`SpRp_MVC` の `Oidc` と `SpRp_MVC2`。#772）

| 段 | `SpRp_MVC` の `Oidc`（Open棟梁 の部品） | `SpRp_MVC2`（ASP.NET Core） |
|---|---|---|
| Discovery・issuer の照合 | 自前（`Discovery.cs`） | ライブラリ |
| state・nonce・code_verifier を作る | 自前（`OidcController.cs`。セッションに置き、戻りで 1 回だけ使う） | ライブラリ（相関・nonce の Cookie） |
| 認可要求（PAR） | 自前（`PushAuthorizationRequestAsync` にパラメタを渡す）。PAR なしの版（`secret_nopar`）も持つ | ライブラリ（Discovery に PAR の口があれば PAR）。PAR を止めた版も持つ |
| クライアント認証 | `client_secret_post`・`private_key_jwt`（`client_assertion` は自前。PS256） | `client_secret_post`・`private_key_jwt`（`client_assertion` は自前で作り、イベントで差し込む） |
| 応答の受け方・state・iss の照合 | クエリ（GET）。照合は自前 | form_post（既定）。照合はライブラリ |
| トークン要求 | 部品（`GetAccessTokenByCodeAsync`） | ライブラリ |
| id_token の検証・nonce | 部品（`IdToken.Verify`）＋ nonce の照合は自前 | ライブラリ |
| UserInfo（sub の一致） | 部品（`GetUserInfoAsync`）＋ sub の照合は自前 | ライブラリ |
| ログアウト | RP-Initiated Logout（`end_session` の URL と、戻りの `state` の照合は自前。#849） | RP-Initiated Logout（ライブラリ） |

#### MVC の OIDC・SAML2（`MVC_Sample` net10.0 と `SpRp_MVC2`）

| 段 | `MVC_Sample`（Open棟梁 の部品） | `SpRp_MVC2`（ASP.NET Core・ITfoxtec） |
|---|---|---|
| OIDC：認可要求 | 自前（`HomeController.cs`。state・nonce を作り、Cookie に控える。#738）。**PKCE・PAR は使わない** | ライブラリ（`AddOpenIdConnect`）。**PKCE・PAR は既定**（PAR を止めた版も持つ） |
| OIDC：クライアント認証 | `client_secret` | `client_secret`・`private_key_jwt`（自前で `client_assertion` を作り、イベントで差し込む） |
| OIDC：応答の受け方 | クエリ（GET）。state・iss（RFC 9207）の照合は自前 | form_post（既定）。照合はライブラリ |
| OIDC：トークン要求 | 部品（`OAuth2AndOIDCClient.GetAccessTokenByCodeAsync`） | ライブラリ |
| OIDC：id_token の検証・nonce | 部品（`IdToken.Verify`）＋ nonce の照合は自前 | ライブラリ |
| OIDC：UserInfo（sub の一致） | 部品（`GetUserInfoAsync`）＋ sub の照合は自前 | ライブラリ（`GetClaimsFromUserInfoEndpoint = true`） |
| OIDC：ログアウト | アプリのサインアウトだけ | RP-Initiated Logout（ライブラリ） |
| SAML2：AuthnRequest | 部品（`SAML2Client.CreateRedirectRequest`。署名つき）。RelayState・要求の ID を Cookie に控える | ライブラリ（`Saml2RedirectBinding`） |
| SAML2：応答の検証 | 部品（`SAML2Client.VerifyResponseWithReason`：署名・Issuer・Audience・Recipient・InResponseTo・RelayState・期限） | ライブラリ（`Saml2PostBinding.ReadSamlResponse`：署名・Issuer・Audience・期限・Destination） |
| サインイン（Cookie） | 自前（`SignInAsync`・`UserInfoHandle`） | 自前（SAML2）・ライブラリ（OIDC） |

## 5. サンプルを足すとき

1. **MPAS の雛形から、使うクライアントを選ぶ**（3 節の表に足す）。**無ければ、`container/Stub/Samples4SpRp.stub.json` に足す**
2. サンプル側の設定（3 節）を、その値に揃える
3. **1 節の表の状態を更新する**

**サーバ側のアプリ（MVC・WebForms）は、`client_secret` を持つコンフィデンシャル クライアントを使う。**
**FAPI の登録（`fapi1`）は `client_secret` を通さないので、`private_key_jwt` にする**（4.2 節。`token_endpoint_auth_method` の明示が要る）。
**ブラウザ（SPA）・ネイティブ（WinForms・CLI）は、秘密を持たないクライアント ＋ PKCE にする。**

## 6. エージェントが気を付けること

- **コンテナを勝手に起動・停止しない**（`AGENTS.md`）。`StubCompose.ps1 -Action Config` は起動しないので、設定の確認に使える
- **ビルドは `CS\11_Build_SpRp_sample.bat` に詰める**（`1_BuildAll.ps1` の `SpRp_sample`、`CS\0_ExecAllBat.bat` から呼ばれる）。
  **SpRp のサンプルを足したら、このバッチに足す**（net48 と net10.0 の両方。`SpRp_MVC` は、いまは net10.0 だけ）
- **単体テスト（`2_RunAllTests.ps1`）・疎通テスト（`3_SmokeTest.ps1`）には載っていない。**
  外部の IdP（スタブ）が要るため。
  **CI では、Linux のジョブ `linux-kck` が、E2E の 4 本（と `Mvc2E2E.ps1`・`MvcOidcE2E.ps1`・ヘッドレス ブラウザの `Spa2E2E.ps1`・`BrowserLoginE2E.ps1`。#764）の net10.0 の対象を、IdP を Keycloak（`-Idp KCK`）にして回し、`linux-stub` が、IdP を MPAS のスタブにして回す**（スタブでだけ回る CLI の jwtbearer・FAPI2 の ros（IdP が断る対照。#767）を含む。#703。[`12_BUILDING.md`](../../12_BUILDING.md) 9 節）。
  **net48・WebForms のうち、外部ログインの E2E（`ExternalLoginE2E.ps1 -Idp KCK -Only net48`。C#・VB の MVC・WebForms。OIDC・SAML2）は、Windows ランナー＋WSL2 の Docker のジョブ `win-kck` が、Keycloak（`KckCompose.ps1 -Wsl2`）で回す**（#712）。
  **MPAS のスタブでの外部ログイン・CLI の E2E の net48（`ExternalLoginE2E.ps1 -Only net48`・`CliLoginE2E.ps1 -Only net48`）は、ジョブ `win-stub` が、スタブ（`StubCompose.ps1 -Wsl2`）で回す**（#713）。
  FAPI の E2E は、SpRp_MVC が net10.0 だけなので `linux-stub` が回す。`linux-idp-compare` が、`linux-stub`・`linux-kck` の結果を比べる（2.5 節。#726）。
  **E2E は Linux の上でも動く**（`E2E/Idp.ps1`）。net10.0 の対象だけに絞り、サンプルの設定の `C:/root/...` を、ソースを変えずにこのリポジトリの `root/...` へ読み替えて渡す。**WebApp のサンプルの外部ログインは `E2E/ExternalLoginE2E.ps1` で確かめる**（2.1 節。
  スタブの起動が要るので、**施主に確かめてから回す**）。**CLI は `E2E/CliLoginE2E.ps1` で確かめる**（2.2 節。スタブだけが要る。`cc`・`jwtbearer`・`ropc` は `Samples4SpRp.stub.json` を渡したスタブ）。
  **MVC（FAPI 1.0）は `E2E/MvcFapi1E2E.ps1` で確かめる**（2.3 節。スタブには `Samples4SpRp.stub.json` が要る）。
  **MVC（FAPI 2.0）は `E2E/MvcFapi2E2E.ps1`**（2.4 節。MultiPurposeAuthSite#352 が直るまで、正常の側は NG）。
  **MVC（一般の OIDC）は `E2E/MvcOidcE2E.ps1`**（2.4.1 節。#772。ケースは `Mvc2E2E.ps1` の OIDC と対。CI の `linux-stub`・`linux-kck` でも回る）。
  **CLI2（Open棟梁 の部品を使わない CLI）は `E2E/CliLoginE2E.ps1` の対象 `SpRp_CLI2`**（2.2 節。#762。スタブ・Keycloak とも。CI の `linux-stub`・`linux-kck` でも回る）。
  **MVC2（Open棟梁 の部品を使わない RP）は `E2E/Mvc2E2E.ps1`**（2.7 節。#762。CI の `linux-stub` が OIDC・SAML2 のケースを、`linux-kck` が OIDC のケースを回す。`-KeyRotation` は `linux-stub` がジョブの最後で回す。#870）。
  **SPA2（Open棟梁 の部品を使わない SPA。React2・Blazor2）と、Open棟梁 の形の SPA（React・Blazor）は `E2E/Spa2E2E.ps1`**（2.8 節。#762・#752。`-Idp KCK` でも回る。CI の `linux-stub`・`linux-kck` が chromium で回す。#764）
  **refresh_token の更新**（#752）：秘密を持つクライアント（`SpRp_CLI` の `ropc`）は、CI の `linux-kck` の `CliLoginE2E.ps1` で回る（MPAS は ROPC の応答に refresh_token を付けないので、`linux-stub` では更新まで進まない。2.2 節）。
  SPA（React・Blazor）の更新は `Spa2E2E.ps1` が確かめ、CI の `linux-stub`・`linux-kck` でも回る（#764）。
  **資源サーバ（`ASPNETWebService`）が受けるもの・断るものは `E2E/RsBearerE2E.ps1`**（2.9 節。#844。CI の `linux-stub`・`linux-kck` も回す）。
  **資源サーバの設定（`OAuth2AndOidcClientIDs`・`OAuth2AndOidcRequireAtJwt`）を変えたら、これと `Spa2E2E.ps1` を、スタブと Keycloak で回す**
  **鍵の入れ替え（`-KeyRotation`。`Spa2E2E.ps1`・`ExternalLoginE2E.ps1`・`Mvc2E2E.ps1`）は、CI の `linux-stub` がジョブの最後で回す**（4.7 節。#870）。手元で回すときは、スタブを止めて起こし直すので、**施主に確かめてから回す**
  **書き換えた SAML の応答（`ExternalLoginE2E.ps1 -Tamper`。#753）は、CI の `linux-stub`・`linux-kck` が net10.0 で回す**（4.8 節。#870。net48・WebForms は手元）
  **Assertion だけを署名した応答（`ExternalLoginE2E.ps1 -Idp KCK -AssertionSigned`。#769）は、CI の `linux-kck` が net10.0 で回す**（結果は IdP の比較に入れない）
- **外部ログインの戻りの口・Cookie（`SameSite`・セッション・認証）を変えたら、`E2E/BrowserLoginE2E.ps1` も回す**（2.6 節。#743）。
  HttpClient の E2E は `SameSite` を見ず、**`localhost` どうしの構成では、ブラウザで確かめても別のサイトの条件にならない**。
  CI は、`linux-stub`・`linux-kck` が net10.0 を、`win-kck`・`win-stub` が net48 を chromium で回す（#764・#870）。firefox は手元で回す（スタブか Keycloak の起動が要るので、**施主に確かめてから回す**。#745）
- **`SelectTargets.ps1` は、ここを変えると「バッチ : 11_Build_SpRp_sample.bat ＋ 手で確かめる（SpRp）」に分ける**
  （ビルドだけを回し、通しにはしない）。**手で確かめるものが残るので、検証の記録は進まない**（確かめたら `-Record`）
- **スタブは MPAS の net10.0 版**である。net48 版の MPAS に固有の振る舞いは再現しない
