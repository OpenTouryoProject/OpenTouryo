# 13_CONFIGURATION.md — 設定ファイルの扱い

対象: `root/programs` 配下（CS / VB、net48 / net10.0）
配置: `root/programs`

本書は**「設定がどう読まれ、どう上書きされ、どこで踏むか」**を扱う。
**個々のキーが何を意味するかは書かない。**それは値の隣（各設定ファイルのコメント）にある。

---

## 0. どこに何を書くか

設定ファイルは **86 個**ある。全部に同じ説明を書くことはできないし、書けば必ずずれる。

| | 書く場所 | 例 |
|---|---|---|
| **仕組み**（読み込み順・上書き・展開・落とし穴） | **本書だけ** | 「環境変数は `__` 区切りで上書きする」 |
| **そのキーが何か**（値の意味・既定値・選択肢） | **値の隣のコメント** | 「`FxSqlTraceLog` : Ｄ層のパフォーマンス ログ出力の on / off」 |
| **そのサンプル固有の事情** | そのサンプルの `ANALYSIS.md` / `README.md` | 「`Legacy/*` は相対パスで書く」 |
| **使うポート**（例外：値の索引） | **本書の 13 節**（値の一次情報は、そこに挙げた定義する場所） | 「44334 は `MVC_Sample`（CS・VB・net10.0）」 |

**設定ファイルに仕組みを書き足したくなったら、本書に書いて、そこから参照する。**
一部のファイルにだけ詳しい説明がある状態は、**書かれていないファイルを「該当しない」と
誤読させる。**（実際、86 個中 3 個にだけ詳細が書かれている状態になっていた）

---

## 1. 設定ファイルの種類

| | net48 | net10.0 |
|---|---|---|
| デスクトップ・バッチ・CLI | `app.config` | `appsettings.json` |
| Web | `Web.config`（＋ `app.config`） | `appsettings.json`（＋ `appsettings.{環境名}.json`） |

net48 の Web では、`Web.config` が `appSettings` を**別ファイルへ委譲**していることがある。

```xml
<appSettings file="app.config"/>
```

このとき**キーの実体は `app.config` 側**にある。`Web.config` だけ見て「無い」と判断しない。

### net10.0 では初期化が要る

```csharp
GetConfigParameter.InitConfiguration(configuration);   // Startup のコンストラクタ
```

**これが無いと `Fx*` 系の設定がすべて null になる。** net48 は暗黙に読まれるので不要。

---

## 2. セクション名の流儀

**`appSettings` / `connectionStrings` というセクション名を、JSON でもそのまま使う。**

```json
{
  "connectionStrings": { "ConnectionString_SQL": "..." },
  "appSettings":       { "FxXMLSPDefinition": "..." }
}
```

ASP.NET Core の標準（`ConnectionStrings` / 任意のセクション）とは綴りが違う。
`GetConfigParameter` がこの名前で引くため、**変えると読めなくなる。**

> **`appsettings.json` はコメント付き JSON（JSONC）で書いてよい。**
> `Microsoft.Extensions.Configuration.Json` は `//` を許容する。
> ただし**厳密な JSON パーサで読むと壊れる**ので、外部ツールに食わせるときは注意。

---

## 3. 読み込み順と優先順位（net10.0）

`Host.CreateDefaultBuilder` が次の順に読む。**後が勝つ。**

```
appsettings.json → appsettings.{環境名}.json → user-secrets（Development のみ）
  → 環境変数 → コマンドライン
```

`{環境名}` は `ASPNETCORE_ENVIRONMENT` の値。未指定なら `Production`。

**`appsettings.{環境名}.json` は「キー単位」の上書きであって、丸ごと差し替えではない。**
書いたキーだけが上書きされ、書いていないキーは `appsettings.json` の値が生きる（実測）。

| 実験 | 結果 |
|---|---|
| `appsettings.Container.json` 無し（Production） | 200 |
| 有り ＋ `ASPNETCORE_ENVIRONMENT=Container` | **500**（1 キーだけ壊した値を書いた。読まれている） |
| 同じファイル ＋ 環境名なし | 200（読まれない） |

> **環境名を変えると副作用がある。** `Development` にすると `env.IsDevelopment()` が真になり、
> 開発者例外ページが出る（本番向けの `UseExceptionHandler` / `UseHsts` 側に入らない）。
> 実例では `Container` という名前を使っている。

---

## 4. 環境変数で上書きする

### 4-1. `__`（下線 2 つ）区切り

```
appSettings__FxXMLSPDefinition=/app/files/resource/Xml/SPDefinition.xml
connectionStrings__ConnectionString_SQL=Data Source=db;...
```

`__` が `:`（セクション区切り）に読み替えられる。**上の 3 節のとおり、環境変数は
`appsettings.json` にも `appsettings.{環境名}.json` にも勝つ。**

`Startup` が受け取った `IConfiguration` をそのまま `InitConfiguration` へ渡しているため、
**フレームワーク側から読む値にも効く。**

> **Docker / Kubernetes の secrets も同じキー名で渡せる。**
> `Microsoft.Extensions.Configuration.KeyPerFile` を足し、
> `builder.Configuration.AddKeyPerFile("/run/secrets", optional: true)` とすると、
> **ファイル名がそのまま構成キーになる**（`__` がセクション区切りとして効く）。
> `Host.CreateDefaultBuilder` は既定では読まないので、1 行足す必要がある。

### 4-2. `FxContainerization` は別の仕組み

**混同しないこと。** こちらは ON のとき、**接頭辞なしのキー名**で環境変数を読む。

```csharp
// Public/Util/GetConfigParameter.cs : CheckContainerization
if (containerization.ToUpper() == PubLiteral.ON)
{
    return System.Environment.GetEnvironmentVariable(key);   // 例: FxXMLSPDefinition
}
```

| | 読むもの | 有効化 |
|---|---|---|
| `appSettings__` 方式 | `appSettings__FxXMLSPDefinition` | **不要**（既定で効く） |
| `FxContainerization` | `FxXMLSPDefinition` | `FxContainerization=ON` |

**net10.0 のコンテナで使っているのは前者。** `FxContainerization` は使っていない。

### 4-3. 改名した設定キーは、環境変数の名前も合わせる（#666）

**改名したキーは、新しい名前を優先し、空なら改名前の名前を読む。** 4-1・4-2 の上書きも、**名前ごとに**効く。
したがって、改名前の名前を環境変数で上書きしていた配備で、設定ファイルだけを新しい名前にすると、
**設定ファイルの値が使われ、環境変数は読まれない。** エラーにはならない。

- 環境変数の名前も、新しい名前にする（例：`appSettings__SpRp_Isser` → `appSettings__SpRp_Issuer`）
- 気付くための関数がある（`CmnClientParams.RenamedKeysInConflict`）。改名したキーの一覧と使い方は、
  [`Framework/ANALYSIS.md`](CS/Frameworks/Infrastructure/Framework/ANALYSIS.md) 8.1

---

## 5. 設定値の中の `%変数%` はフレームワークが展開する

**OS の機能ではない。Open棟梁 が自前で展開している。**

```csharp
// Public/IO/ResourceLoader.cs : ResolveFilePath
loadfilepath = StringVariableOperator.BuiltStringIntoEnvironmentVariable(loadfilepath);
```

`%` で分割して `Environment.GetEnvironmentVariable(名前, Process)` を引くだけの実装で、
**Windows の書式に依存しない。Linux コンテナでも効く。**

```json
"FxXMLSPDefinition": "%OT_RESOURCE_ROOT%/Xml/SPDefinition.xml"
```

### 効く範囲

**`ResourceLoader` を経由してファイルを開くパスは、すべて展開される**
（`ResolveFilePath` / `Exists` / `LoadAsString` のいずれも `ResolveFilePath` を通る）。

- 定義 XML（`FxXML*Definition`）
- log4net / NLog の定義ファイルの**場所**（`FxLog4NetConfFile`）
- SQL ファイル（`SqlTextFilePath` ＋ ファイル名。`BaseDam.Load2` → `ResourceLoader.LoadAsString`）

`TransactionControl` / `BaseController` / `*NameService` は、`BuiltStringIntoEnvironmentVariable` を
明示的に呼んでいる。

> **`ResourceLoader` を経由しない読み方をしている箇所では効かない。**
> 新しいパス系キーを足すときは、どちらの経路かを確かめること。

### 定義ファイルの「中身」は展開しない

**Open棟梁 が展開するのは設定ファイルの「場所」までで、中身はライブラリへそのまま渡す。**
したがって、ログ定義の中の変数は**ログ ライブラリの書式**で書く。

```xml
<!-- log4net : PatternString の %env{}。<param name="File"> ではなく型付きの <file> -->
<file type="log4net.Util.PatternString" value="%env{OT_LOG_ROOT}/ACCESS" />
```

```xml
<!-- NLog : ${...} -->
<target xsi:type="File" name="ACCESS" fileName="${OT_LOG_ROOT}/ACCESS..." />
```

---

## 6. コンテンツ ルート（＝プロセスの作業ディレクトリ）

**`appsettings*.json` は、実行ファイルの場所ではなく「作業ディレクトリ」から読まれる。**

作業ディレクトリが違うと、**設定ファイルが一度も読まれないまま起動する。**
それでも画面は出るので気付きにくい。起動ログで確かめられる。

```
info: Microsoft.Hosting.Lifetime[0]
      Content root path: C:\OpenTouryo\root\programs      ← 意図した場所か？
```

- コンテナでは `Dockerfile` に **`WORKDIR /app`** を置く
- `dotnet <パス>\App.dll` で起動するときは、**出力フォルダを作業ディレクトリにする**

---

## 7. パスの落とし穴

### 7-1. 大文字小文字（#550）

**実フォルダは `Xml` / `Log` / `Sql` / `Test` / `X509`。**
`XML` や `test` と書いても **Windows では通り、Linux では開けない。**

### 7-2. 絶対パス

サンプルは `C:/root/files/resource/...` を直書きしている（リポジトリを `C:\root\` に
展開する前提）。**別の場所に置くならビルドは通るが実行時に落ちる。**
環境変数（4 節）か `%変数%`（5 節）で差し替える。

### 7-3. 相対パスの基準

相対パスは**まず作業ディレクトリ基準**で探し、見つからなければ
**`AppContext.BaseDirectory`（実行ファイルの場所）基準**で再探索する
（`ResolveFilePath`）。CLI が任意の場所から起動される場合への対応。

`Samples4NetCore/Legacy/*` は、この仕組みに乗って**ファイル名だけ**を書いている。

```json
"FxXMLSPDefinition": "SPDefinition.xml"
```

csproj の `CopyToOutputDirectory` で出力フォルダへ配る前提なので、
**`%変数%` 化すると壊れる。**

---

## 8. HTTPS 関連 — 「検知」と「宣言」

リバース プロキシで TLS を終端すると、**アプリから見た接続は HTTP になる**。
`Request.IsHttps`（net48 は `IsSecureConnection`）は false のままで、
**ブラウザは HTTPS なのに Cookie に `Secure` が付かない**（#549）。

対処は 2 通りある。

| 方針 | 手段（net10.0） | 手段（net48） |
|---|---|---|
| **検知**（実態を知らせる） | `UseForwardedHeaders` | IIS の URL Rewrite で `HTTPS` を立てる |
| **宣言**（そう決め打つ） | `CookieSecurePolicy=always` | `forms` の `requireSSL="true"` |

**どちらも実測してある**（`X-Forwarded-Proto: https` を付けた要求で `Set-Cookie` を見る）。

| | 検知 | 宣言 |
|---|---|---|
| net10.0 | 4 件中 **3 件** | 4 件中 **4 件** |
| net48 | 6 件中 **2 件**（＝フレームワークが立てる `SessionTimeOut` の生成・削除の両方） | — |

net10.0 の検知が 3 件止まりなのは、**削除用 Cookie が
`CookieExtensions.Delete(key)`（オプション無し）を通る**ため。
net48 側は削除も `newCookie.Secure` を明示しているので、両方に付く。

> **net48 では `allowedServerVariables` への登録も要る。**
> `Web.config` からは設定できず（`overrideModeDefault="Deny"`）、
> `applicationHost.config` に書く。**忘れると要求ごとに HTTP 500.50 になる。**

**宣言の方が依存が少なく確実。** `CookiePolicy` はすべての `Set-Cookie` を後段で
上書きするため、個々の箇所が何を判断しているかに依存しない。

### 検知を選ぶなら 3 点が要る

| | 内容 | 欠けると |
|---|---|---|
| ① 前段が伝播する | `X-Forwarded-Proto: https` を付ける | 何も起きない |
| ② **アプリが受け取る設定になっている** | `UseForwardedHeaders` | **付いていても捨てられる** |
| ③ 付けられるのが前段だけ | ネットワークで閉じる／`KnownProxies` | クライアントが詐称できる |

> **`KnownIPNetworks` / `KnownProxies` を設定しないと黙って無視される。**
> 既定ではループバックからの転送しか信用しない。
> 「on にしたのに直らない」の原因はほぼこれ。

### 何を矯正でき、何ができないか

**分かれ目は「リクエストごとに変わるか」。**

| 情報 | 性質 | 内部パラメタで矯正できるか |
|---|---|---|
| スキーム（HTTPS か） | 環境ごとに固定 | **できる**（`CookieSecurePolicy` / `requireSSL`） |
| 配置パス（サブパス） | 環境ごとに固定 | **できる**（`app.UsePathBase`） |
| 外部から見た URL | 環境ごとに固定 | **できる**（設定に絶対 URL を書く） |
| **クライアント IP** | リクエストごとに変わる | **できない**（伝播が必須） |
| **クライアント証明書** | リクエストごとに変わる | **できない**（伝播が必須） |

**クライアント IP は既に動く。** `GetClientIpAddress` と `MyBaseAsyncApiController` が
`X-Forwarded-For` を**ヘッダから直読み**しており、`UseForwardedHeaders` に依存しない。

### 宣言のトレードオフ

**間違えるとはっきり壊れる。** 本当に平文 HTTP の環境で `always` にすると、
Antiforgery の Cookie が返らず**ログインの POST が 400** になる（実測）。

**ただしこれは利点でもある。**

| | 間違えたときの現れ方 |
|---|---|
| 検知 | **静かに効かない。** 画面は動き、`Secure` だけが付かない |
| 宣言 | **はっきり壊れる。** すぐ気付いて直せる |

---

### net48 で「検知」する — IIS の URL Rewrite

**`Request.IsSecureConnection` はコードから変えられない**（読み取り専用）。
IIS 側で `HTTPS` サーバ変数を立てる。

**MVC でも Web Forms でも同じ**である。設定するのは IIS であって、アプリの実装ではない。

#### ① `Web.config` に受信規則を書く

```xml
<system.webServer>
  <rewrite>
    <rules>
      <rule name="ForwardedProto">
        <match url=".*" />
        <conditions>
          <add input="{HTTP_X_FORWARDED_PROTO}" pattern="^https$" />
        </conditions>
        <serverVariables>
          <set name="HTTPS" value="on" />
        </serverVariables>
        <action type="None" />
      </rule>
    </rules>
  </rewrite>
</system.webServer>
```

`action type="None"` は「書き換えも転送もしない」。**サーバ変数を立てるためだけの規則**である。

#### ② `applicationHost.config` に `HTTPS` を登録する

**これを忘れると、すべての要求が HTTP 500.50 になる。**

```
HTTP Error 500.50 - URL Rewrite Module Error.
The server variable "HTTPS" is not allowed to be set.
Add the server variable name to the allowed server variable list.
```

```xml
<rewrite>
  <allowedServerVariables>
    <add name="HTTPS" />
  </allowedServerVariables>
</rewrite>
```

**`Web.config` からは設定できない。** `allowedServerVariables` は
`overrideModeDefault="Deny"` で、`applicationHost.config` にしか書けない。
アプリが勝手にサーバ変数を書き換えられないための関門である。

#### 実測（IIS Express、`Samples/WebApp_sample/MVC_Sample`）

| 送ったヘッダ | `secure` が付いた Cookie |
|---|---|
| `X-Forwarded-Proto: https` | **6 件中 2 件**（`SessionTimeOut` の生成・削除の両方） |
| （ヘッダ無し） | 0 件 |
| `X-Forwarded-Proto: http` | 0 件（条件の `^https$` が弾く） |

`SessionTimeOut` は `FxCmnFunction` が立てる Cookie なので、
`IsSecureConnection` が true になったことの直接の確認になる。

> **ARR は要らない。** ARR は IIS 自身を**リバース プロキシにする**機能で、
> ここで要るのは URL Rewrite だけ。前段が既にある構成なら ARR は無関係。

> **IIS Express で試すときの注意。**
> `/path:` 起動は `%ProgramFiles%\IIS Express\AppServer\applicationhost.config` を読む
> （`%USERPROFILE%\Documents\IISExpress\config\...` ではない）。
> `/config:` は `/path:` と併用できず、`/site:` が要る。

### net48 で鍵を揃える — `machineKey`

**Web サーバを複数台にするなら要る。** セッションを StateServer や SQLServer へ
外出ししても、それだけでは足りない。

**認証 Cookie（`forms`）と ViewState は `machineKey` で保護されている。**
指定しないと**サーバごとに別の鍵が自動生成される**ため、台数を増やした途端、
片方が発行したものをもう片方が復号できず、
ログインし直しや「ビューステートの検証に失敗しました」になる。

```xml
<machineKey validationKey="＜同じ値＞" decryptionKey="＜同じ値＞"
            validation="HMACSHA256" decryption="AES" />
```

**ViewState を使う Web Forms では、より当たりやすい。**
netcore 側の対応物は DataProtection（10 節）。

### 同じホストに複数配備すると、Cookie 名が衝突する（#594）

**Cookie のスコープにポートは入らない**（RFC 6265 §8.5）。
`https://localhost:44300` と `https://localhost:44301` は、ブラウザから見て同じ入れ物である。

フレームワークが発行するセッション タイムアウト検出用 Cookie（`SessionTimeOut`）は、
`Path` をアプリケーションのパスにしている。

| 配備 | `Path` | 別アプリとは |
|---|---|---|
| IIS の仮想パス（`/WebForms_Sample` など） | `/WebForms_Sample/` | 分かれる |
| **root 配信（コンテナなど）** | **`/`** | **分かれない** |

**root 配信のアプリを同じホストに 2 つ立てると、同じ Cookie を奪い合う。**
`FxSessionTimeOutCheck` が `on` なら、別アプリの値を読んで**タイムアウトと誤検出しうる。**

**`FxCookieNamePrefix` に、配備ごとに違う接頭辞を設定する。** 空なら従来どおり。

```
appSettings__FxCookieNamePrefix=app1_
```

- **対象は `SessionTimeOut` だけ。** `BackButtonControl`（net48 の Web Forms）は、
  クライアントの JavaScript（`common.js`）が固定の名前で読み書きしているため対象外
- **ASP.NET のセッション Cookie や認証 Cookie は対象外**である。
  それらの名前は、アプリ側の構成（`Startup` / `Web.config`）で決まる
- **`__Host-` / `__Secure-` で始めてもよい**（#831）。ブラウザが特別扱いするので、フレームワークがそれに合わせて書く。
  接頭辞は `__Host-`・`__Secure-` と書く（RFC 6265bis 4.1.3）。ブラウザは大文字・小文字を区別せずに照らす（5.4）ので、フレームワークも区別せずに見る
  - **`__Host-`**：`Path=/`・`Secure` で書く（RFC 6265bis 4.1.3.2。`Domain` は付けない）。**仮想パスに配備しても `Path` は `/` になる**ので、
    同じホストのアプリどうしは、**接頭辞の残りで分ける**（`__Host-app1_` など）
  - **`__Secure-`**：`Secure` で書く（4.1.3.1）。`Path` はアプリケーションのパスのまま
  - どちらも、要求が HTTP でも `Secure` を付ける。**HTTP で開いた画面では、ブラウザが Cookie を保存しない**
    （`localhost` は例外にするブラウザがある）。リバース プロキシで TLS を終端していても `Secure` が付く（#549 の対処が要らない）
- **接頭辞を変えても、誤ってタイムアウトにはならない。** 古い名前の Cookie は読まれず、
  新規のアクセスとして扱われる

### 別のサイトから来る要求で、タイムアウトと誤検出しうる（#740）

`FxSessionTimeOutCheck` が `on` のとき、画面の基底クラス（`BaseController`・`BaseMVController`・`BaseMVControllerCore`）は、
**新しいセッションに、値の入った `SessionTimeOut` の Cookie が届いたら、タイムアウトとみなす**（`SessionTimeOut` の例外）。

| 届いたもの | 判定 |
|---|---|
| セッションが続いている | 何もしない |
| 新しいセッション、`SessionTimeOut` の Cookie が無い | 新規のアクセス（Cookie を作る） |
| 新しいセッション、`SessionTimeOut` の Cookie が空 | ログアウト・エラーの後の新規のアクセス（作り直す） |
| **新しいセッション、`SessionTimeOut` の Cookie に値がある** | **タイムアウト** |

**フレームワークは、`SessionTimeOut` の Cookie の `SameSite` を指定していない。**
セッションの Cookie と `SameSite` が揃っていないと、**別のサイトから始まる要求**（外部の IdP からの戻り・決済の戻りなど）で、
**セッションの Cookie だけが届かず、`SessionTimeOut` の Cookie だけが届く**ことがあり、タイムアウトではないのに例外になる。

| | `SessionTimeOut` の Cookie | セッションの Cookie |
|---|---|---|
| net48 | **付かない**（`HttpCookie` の既定。`<httpCookies sameSite>` の既定も同じ） | **`Lax`**（`sessionState` の `cookieSameSite` の既定） |
| net10.0 | 付かない（`CookieOptions` の既定） | `Lax`（`SessionOptions.Cookie` の既定）。アプリが `UseSession` で決める |

- `SameSite` の付かない Cookie は、Chrome は `Lax` として扱う（付けてから 2 分以内は、別のサイトからの POST にも送る）。
  **Firefox・Safari は、別のサイトからの要求にも送る**
- 当たるのは、**別のサイトから POST される画面**（SAML2 の HTTP-POST Binding の ACS など）。
  別のサイトからのトップ レベルの GET は、`Lax` のセッションの Cookie も送られるので当たらない（セッションの Cookie を `Strict` にしていれば当たる）

**基盤の振る舞いは変えていない**（#740 で、文書で扱うことにした）。外から要求を受ける画面を持つアプリは、次のどれかにする。

| 対処 | 効き方 | 例 |
|---|---|---|
| **外から要求を受ける口を、画面の基底クラスの外に置く** | 検出が走らない | サンプルの外部ログインの戻り（WebForms は `System.Web.UI.Page` の派生、MVC は `ExternalLoginController`。#738） |
| **2 つの Cookie の `SameSite` を揃える** | 一緒に届くか、一緒に届かない | net10.0：Cookie ポリシー（`MinimumSameSitePolicy`）で引き上げる（`Samples4NetCore/Backend/MVC_Sample` は `Strict`）。net48：`<httpCookies sameSite="Lax" />`（`SameSite` を指定しない `HttpCookie` の既定が `Lax` になる。**アプリのほかの Cookie にも効く**） |
| 検出を切る | `FxSessionTimeOutCheck` を `off` | 汎用認証サイト（「外部ログイン不具合対応」） |

- `<httpCookies sameSite="Lax" />` で既定が `Lax` になることは、net48 の小さなコンソール（`app.config` に書いたものと、書かないもの）で確かめた（2026-12-03）
- **`SameSite=None` を指定している Cookie は、どの対処でも変わらない**（サンプルの外部ログインの途中の状態の Cookie `exlogin_state` など）

---

## 9. 秘密の扱い

サンプルは**パスワードを直書きしている**（すぐ動かせることを優先しているため）。
実際の環境では、次のいずれかで渡す。

| | net48 | net10.0 |
|---|---|---|
| 別ファイルへ逃がす | `<connectionStrings configSource="..."/>` | `appsettings.{環境名}.json` |
| 暗号化する | `aspnet_regiis -pef connectionStrings <パス>` | — |
| 環境変数 | — | `connectionStrings__ConnectionString_SQL=...` |
| 開発機のみ | — | `dotnet user-secrets`（Development のみ読まれる） |
| コンテナ | — | secrets ＋ `AddKeyPerFile`（4-1 節） |
| そもそも持たない | `Integrated Security=SSPI` | 同左 |

**証明書は「パスワードを無くす」選択肢がある。** PFX ＋ パスワードではなく
PEM ＋ 秘密鍵ファイルにすると、管理対象が 1 つ減る。

```
dotnet dev-certs https --format Pem -ep ./https/aspnetapp.pem -np
```

---

## 10. net48 / net10.0 の対応表

| | net48 | net10.0 |
|---|---|---|
| ファイル | `app.config` / `Web.config` | `appsettings.json` |
| 環境別 | （なし。`configSource` で分ける） | `appsettings.{環境名}.json` |
| 初期化 | 暗黙 | **`InitConfiguration()` が必須** |
| 環境変数での上書き | （標準では無い） | `__` 区切り |
| Cookie の `Secure` を必ず立てる | `requireSSL="true"` | `CookieSecurePolicy=always` |
| 転送ヘッダの取り込み | IIS の URL Rewrite | `UseForwardedHeaders` |
| 鍵の共有（複数台） | `machineKey` | DataProtection（`DataProtectionKeyPath`） |
| セッションの外出し | `sessionState mode="StateServer"` ほか | `AddDistributedSqlServerCache` ほか |
| 一覧の値（`OAuth2AndOidcClientIDs`・`OAuth2AndOidcTrustedIssuers`。#855） | `appSettings` の値に **JSON の文字列**で書く | `appSettings` の下に**配列**で書く（読んだ後の判定は同じ。形が誤っていれば断る） |

---

## 11. CS 版と VB 版で、どこが違ってよいか（#553）

**`Samples` の設定ファイルは CS / VB でほぼ同じだが、完全には同じでない。**
**「同じはずだから」とコピーすると、VB 固有の記述が消える。**（実際に消した。#549 の作業中）

### 突き合わせの結果（#553 時点の実測）

対応する設定ファイル **25 組**を、XML の要素・属性で比較した
（コメント・空白・改行・BOM の差は無視）。

| | 組数 |
|---|---|
| 完全一致 | **8** |
| 差分あり | **17** |

> **組数は必ず見ること。**
> 対応づけは「CS からの相対パスを VB に当てる」方式なので、
> **階層が一致しないプロジェクトは 1 組も対象に入らない。**
> **「差分 0 件」と「対象に入っていない」は、出力の上では区別がつかない。**

差分の種類は次のとおり（1 組が複数に該当することがある）。

| 種類 | 組数 | 判断 |
|---|---|---|
| `startup` / `supportedRuntime`（**VB のみ**） | 10 | **違ってよい**（VS が VB プロジェクトに自動で入れる） |
| `runtime/assemblyBinding` の `bindingRedirect` | 8 | **違ってよい**（NuGet が生成。参照するパッケージの版で変わる） |
| `packages.config` の構成 | 2 | **揃える**（下記） |
| `ClientSettingsProvider.ServiceUri`（VB のみ） | 1 | **違ってよい**（VS のテンプレート由来） |
| `SqlTextFilePath` の値 | 1 | **違わないといけない**（下記） |
| `compilation/assemblies`（VB のみ） | 1 | **違ってよい**（VB は明示参照が要ることがある） |
| 接続文字列の末尾の `;` | 1 | **要確認**（`ConnectionString_MCN`。CS だけ `;` が付く） |
| 要素の順序だけ | 1 | 無視してよい（`MVC_Sample/app.config`） |
| `FxLog4NetConfFile` の値（#722 で生じた） | 4 | **違わないといけない**（下記「ログの出力先」） |

### **違わないといけない**もの — 埋め込みリソースの名前

`Samples/2CS_sample/GenDaoAndBatUpd_sample/app.config`

```
CS : <add key="SqlTextFilePath" value="GenDaoAndBatUpd_sample.Dao" />
VB : <add key="SqlTextFilePath" value="GenDaoAndBatUpd_sample" />
```

**同じにすると壊れる。** 埋め込みリソースの名前の作られ方が、言語で違うため。

| | マニフェスト名 |
|---|---|
| C# | `＜RootNamespace＞.＜フォルダ＞.＜ファイル名＞` |
| **VB** | `＜RootNamespace＞.＜ファイル名＞`（**フォルダ名が入らない**） |

`RootNamespace` はどちらも `GenDaoAndBatUpd_sample`、`EmbeddedResource Include="Dao\..."` も
同じである。**違うのはコンパイラの規則の方**なので、設定値で吸収するしかない。

> `SqlTextFilePath` は「埋め込みリソースなら名前空間、通常のファイルならフォルダのパス」
> という二役を持つ（`MyBaseDao.SetSqlByFile2`）。5 節・7-3 節も参照。

### **違わないといけない**もの — ログの出力先（#722）

`C:\root\files\resource\Log` に書く Web 系のサンプルは、**ランタイム（net48 / net10.0）・言語（CS / VB）と、
ResourceServer かどうかで、log4net の定義を分けている。** 同じ名前のファイルに 2 つのプロセスが書くと、
後に開いた方が `<名前>.<日付>.log.<日付>.log` に書く（日付のローリングが二重になる。手元で実測）。

| 定義（`resource/Log`） | 使うもの | ログの名前 |
|---|---|---|
| `SampleLogConf.xml` | MVC_Sample・WebForms_Sample（CS。net48） | `ACCESS` など |
| `SampleLogConf.Core.xml` | MVC_Sample（net10.0） | `ACCESS_Core` など |
| `SampleLogConf.VB.xml` | MVC_Sample・WebForms_Sample（VB。net48） | `ACCESS_VB` など |
| `SampleLogConfWebService.xml` | ServiceInterface の ASPNETWebService・WCFService（CS。net48） | `ACCESS_WS`・`SERVICE-IF` など |
| `SampleLogConfWebService.VB.xml` | ServiceInterface の ASPNETWebService・WCFService（VB。net48） | `ACCESS_WS_VB`・`SERVICE-IF_VB` など |
| `SampleLogConfResourceServer.xml` | ResourceServer（`WS_sample/ASPNETWebService`。net48） | `ACCESS_RS`・`SERVICE-IF_RS` など |
| `SampleLogConfResourceServer.Core.xml` | ResourceServer（`Samples4NetCore/Backend/ASPNETWebService`。net10.0） | `ACCESS_RS_Core`・`SERVICE-IF_RS_Core` など |

- 派生の定義は、元（`SampleLogConf.xml`・`SampleLogConfWebService.xml`）と**ファイル名だけ**が違う。形を変えるときは、すべて直す
- 2CS・バッチ・Golden は、実行ファイルからの相対パス（`ACCESS_2CS`・`./Log/ACCESS`）に書くので、`bin\Debug\<tfm>` ごとに分かれている。
  コンテナは定義が別（`container/*/conf`）。**アーキテクチャ（x86 / x64）では分けない**（固定したプロジェクトが無い）
- `resource/Log` は `.gitignore` の `[Ll]og/` に当たる。**定義を足すときは `git add -f`**

### `packages.config` も突き合わせの対象である

拡張子が `.config` なので元から対象に入っている。**`$allowed` には入れていない。**

見るのは、**陳腐化した宣言**（`packages.config` にしか出てこないパッケージ）と
**`targetFramework` の残留**（プロジェクトの `TargetFrameworkVersion` と食い違う宣言）である。

**どちらもビルドは通る。** だから検査でしか見つからない。

> `packages.config` の見方（サテライト・コンテンツ・メタ パッケージの区別）は
> [`12_BUILDING.md`](12_BUILDING.md) 11 節。**「参照が無い＝不要」ではない。**

### 揃えるときの原則

**丸ごとコピーしない。** 上のとおり、丸ごと同じにしてよいファイルは 25 組中 8 組しかない。

**差分の行数を必ず見る。** コメントを 16 行足したはずが `+23/−53` になっていたことで、
実際に事故に気付けた。

```
git diff --numstat
```

**値が変わっていないことは、機械的に確かめられる。**
[`CompareConfig.ps1`](../files/tools/PowerShell/Verify/CompareConfig.ps1) が、XML の要素・属性だけを取り出して突き合わせる。
コメント・空白・改行・BOM の差は落ちるので、**値の差だけが残る。**

```powershell
cd root\programs
..\files\tools\PowerShell\Verify\CompareConfig.ps1                               # 一覧
..\files\tools\PowerShell\Verify\CompareConfig.ps1 -Detail -Only "WebApp_sample" # 内訳
..\files\tools\PowerShell\Verify\CompareConfig.ps1 -Check                        # 合否（想定外の差分があれば 1）
```

**`-Check` は「差分の有無」ではなく「想定外の差分の有無」を見る。**
上の表で「違ってよい」とした種類（`startup` / `runtime` / `compilation/assemblies` /
`SqlTextFilePath` / `ClientSettingsProvider.*`）は、当てはまれば想定内として扱う。

```
================ 判定 ================
  **想定外の差分 2 件**

  Samples\WebApp_sample\WebForms_Sample\WebForms_Sample\Web.config
    /configuration/connectionStrings/... [connectionString=...Database=test2;...]
```

**許容する種類を増やすときは、なぜ違ってよいのかをこの節にも書くこと。**
スクリプトの `$allowed` だけに足すと、**理由が残らない。**

**そして、足す前に「なぜ違うのか」を履歴で確かめること。**
**「差がある」ことと「違ってよい」ことは別である。**
理由が「片側だけ作業が済んでいない」なら、**許容ではなく、作業を終わらせるのが答え**になる。
`$allowed` に入れてしまうと、**やり残しが「仕様」として固定される。**

`compilation/assemblies` の欠落と接続文字列の `;` は、この方法で見つけた。

> **CI は代わりにならない。**
> VB の疎通テストは 6 対象しか動かさないため、**差分のあるファイルの半分以上は
> 一度も実行されない。** 実行される分でも `compilation/assemblies` の欠落は
> `0_RunAll.ps1 -Lang Both` を通過した（実測）。
> **CI は「壊れていないこと」の証拠にはなるが、「意図どおり」の証拠にはならない。**

---

## 12. 実例はどこにあるか

| 見たいもの | 場所 |
|---|---|
| net10.0 の Web（本番向けの切り替えを含む） | `CS/Samples4NetCore/Backend/MVC_Sample/MVC_Sample/appsettings.json` |
| 環境変数・`%変数%`・環境別ファイルの実運用 | リポジトリ直下の `container/`（対象ごとに分かれる。[`MVC_Sample`](../../container/MVC_Sample/README.md) / [`ASPNETWebService`](../../container/ASPNETWebService/README.md)） |
| net48 の Web（`machineKey` / 転送ヘッダの注記） | `CS/Samples/WebApp_sample/MVC_Sample/MVC_Sample/Web.config` |
| 相対パスで自己完結させる書き方 | `CS/Samples4NetCore/Legacy/Bat_sample/*/appsettings.json` |
| 領域ごとの事情 | 各 `ANALYSIS.md`（[Frameworks](CS/Frameworks/ANALYSIS.md) / [Samples](CS/Samples/ANALYSIS.md) / [Samples4NetCore](CS/Samples4NetCore/ANALYSIS.md)） |

---

## 13. 使うポート

**ポートは、本書の 0 節の例外として、値の一覧（索引）をここに置く。**
ポートは、プロジェクト（`IISUrl`）・`launchSettings.json`・設定ファイル（戻り先・IdP の URL）・スクリプト（疎通・E2E）・`docker-compose.yml`・**IdP の登録**に散らばる。
**値の隣だけを見て 1 か所を変えると、ほかが食い違う**（戻り先が登録と合わない、別の対象とぶつかる）。それを避けるための索引である。

- **値の一次情報は「定義する場所」の列**（ここは写し）。**ポートを足す・変えるときは、ここも直す**
- 用途ごとの詳しい事情は「詳しくは」の列の文書にある

### 13-1. 変える・足すときに踏むところ

| 踏むところ | すること |
|---|---|
| **戻り先は IdP に登録してある** | 変えるなら、MPAS のスタブ（`CS/Samples4SpRp/container/Stub/Samples4SpRp.stub.json`。雛形のクライアントは MPAS 側）と Keycloak（`CS/Samples4SpRp/container/KCK/realm/sprp-realm.json`）の登録も揃える |
| **同じポートを使う対象がある**（下の表の「同時に動かさない」） | 順に動かす。E2E のスクリプトも 1 つずつ動かす前提で書いてある |
| **IIS Express の HTTPS は、開発用の証明書が登録された 44300〜44399 で動かす** | net48 の Web を HTTPS で動かすポートは、この範囲に置く |
| **Windows の除外ポート範囲**（Hyper-V・WSL2 が予約する） | 当たると、待ち受けが 10013（アクセス許可が無い）で失敗する。`netsh interface ipv4 show excludedportrange protocol=tcp` で確かめる（範囲は機械と起動のたびに変わる） |
| **同じ機械で MultiPurposeAuthSite を動かす** | 44310（MPAS のスタブ）は向こうのものを借りている。MPAS 自身の E2E が使うポートは、MPAS の文書を見る。**IIS Express を名前だけで止めない**（#778） |
| **net48 の Web の `IISExpressSSLPort` が `IISUrl` と違うものがある** | CS の `MVC_Sample`（44306）・`WebForms_Sample`（44371）、VB の `MVC_Sample`（44366）・`WebForms_Sample`（44314）。**ほかのファイル（設定・E2E・戻り先の登録）は `IISUrl` のポートに合わせてある** |

### 13-2. Web アプリ・サービス

| ポート | 使うもの | 定義する場所 | 同時に動かさない | 詳しくは |
|---|---|---|---|---|
| 44333 | `WebForms_Sample`（CS・VB。net48。IIS Express） | `*.csproj` / `*.vbproj` の `IISUrl` | CS と VB | [`Samples4SpRp/README.md`](CS/Samples4SpRp/README.md) 2.1 節（外部ログインの E2E） |
| 44334 | `MVC_Sample`（CS・VB の net48 は IIS Express、net10.0 は Kestrel） | 同上、net10.0 は `Properties/launchSettings.json` | CS・VB・net10.0 | 同上 |
| 44335 | WebAPI のサンプル（net48：`Samples/WS_sample/ASPNETWebService`、net10.0：`Samples4NetCore/Backend/ASPNETWebService`。SPA のリソース サーバ） | net48 は `IISUrl`、net10.0 は起動する側（`Spa2E2E.ps1`・`JS/Samples/App_Blazor/StartUp.ps1` の `--urls`） | net48 と net10.0 | [`Samples4SpRp/README.md`](CS/Samples4SpRp/README.md) 2.8 節 |
| 44349 | 基盤の `ServiceInterface/ASPNETWebService`（CS・VB。IIS Express） | `IISUrl`。呼ぶ側は `TMProtocolDefinition2.xml` の `url_d` | CS と VB | — |
| 7777 | 基盤の `ServiceInterface/WCFService`（`net.tcp`） | `WCFService/App.config` の endpoint。呼ぶ側は `TMProtocolDefinition*.xml` の `url_c` | — | — |
| 42424 | **ASP.NET 状態サービス**（`aspnet_state`。net48 の Web のセッション） | 各 `Web.config` の `sessionState` の `stateConnectionString`（Windows の既定のポート） | — | [`root/Readme.ja.md`](../Readme.ja.md) |

### 13-3. 外部ログイン（SpRp）の IdP・アプリ・戻り先

| ポート | 使うもの | 定義する場所 | 同時に動かさない | 詳しくは |
|---|---|---|---|---|
| 44300 | MultiPurposeAuthSite の URL（`https://localhost:44300/MultiPurposeAuthSite/`。基盤の `ServiceInterface` の `SpRp_JwkSetUri` が指す。スタブ（44310）より前の値） | `ServiceInterface/*/app.config` | — | — |
| 44310 | **MPAS のスタブ**（コンテナ。issuer） | MPAS の `container/Stub`。こちらは `CS/Samples4SpRp/container/Stub/StubCompose.ps1`・各サンプルの `SpRp_Issuer` など | Keycloak（44320）と同時に起動しない（メモリ） | [`Samples4SpRp/README.md`](CS/Samples4SpRp/README.md) 2 節 |
| 44320 | **Keycloak**（コンテナ。中は 8443） | `CS/Samples4SpRp/container/KCK/docker-compose.yml`・`E2E/Idp.ps1` | MPAS のスタブと同時に起動しない | 同上 2.5 節 |
| 44336 | `SpRp_MVC`（Kestrel） | `SpRp_MVC/appsettings.json` の `Kestrel` | — | 同上 4.2 節 |
| 44337 | `SpRp_MVC2`（Kestrel） | `SpRp_MVC2/appsettings.json` の `Kestrel` | — | 同上 4.3 節 |
| 12345 | **CLI の戻り先**（ループバック。RFC 8252 §7.3）：`SpRp_CLI`・`SpRp_CLI2`・旧 `LIR_Login_CLI`、`WSClientWin_sample`・`WSClientWinCone_sample` のログイン | 各 `App.config` / `appsettings.json` の `SpRp_RedirectUri` | **すべて**（同じ戻り先で待ち受ける） | 同上 2.2 節・4 節 |
| 5173 | `SpRp_React`（Vite）・`SpRp_Blazor` | `vite.config.ts` / `Properties/launchSettings.json` | React と Blazor | [`JS/Samples4SpRp/README.md`](JS/Samples4SpRp/README.md) |
| 5177 | `SpRp_React2`（Vite） | `vite.config.ts` | — | 同上 |
| 5178 | `SpRp_Blazor2` | 起動する側（`Spa2E2E.ps1` など）と `Settings.cs` | — | 同上 |

### 13-4. JS のサンプル（DTO）

| ポート | 使うもの | 定義する場所 |
|---|---|---|
| 5174 | `JS/Samples/App_Blazor` | `StartUp.ps1` / `StartUp.bat`・`Constants.cs` |
| 5175 | `JS/Samples/App_React`（Vite） | `vite.config.ts`・`StartUp.ps1` / `StartUp.bat` |
| 5176 | `JS/Samples/App_Flutter` | `StartUp.ps1` / `StartUp.bat` |

どれも、リソース サーバは 44335（13-2）。

### 13-5. 疎通テスト（`3_SmokeTest.ps1`）

**51081〜51093 を使う。** 定義する場所は `root/files/tools/PowerShell/SmokeTest/st_Targets.ps1`・`st_Utility.ps1` と、テストの EXE（`Tests/Else/TestTransmission`・`TestWebAPIClient`）。
**疎通のポートの一覧は、ここだけに置く**（[`15_SMOKETEST.md`](15_SMOKETEST.md) 4 節の前提はここを指す）。各対象の事情は同書の 3 節（対象）・10 節（VB 側）。

| ポート | 使うもの |
|---|---|
| 51081・51082 | Web アプリ（net48。IIS Express） |
| 51083 | Web アプリ（net10.0。Kestrel） |
| 51084 | `DeployZipPackWithHTTP` の配信（IIS Express） |
| 51085・51086 | VB 側の Web アプリ（`-Lang VB`） |
| 51087・51088 | `TestWebAPIClient` の相手（net48 / net10.0） |
| 51089 | `DeployZipPackWithHTTP` のプロキシ |
| 51090〜51092 | 通信制御のオリジン・プロキシ・オリジン（TLS）（`TestTransmission`） |
| 51093 | ResourceServer の OpenAPI（Kestrel）と、`TestTransmission` の WCF（`net.tcp`）。**順に動くので、ぶつからない** |

### 13-6. コンテナ（リポジトリ直下の `container/`）

| ポート | 使うもの | 定義する場所 |
|---|---|---|
| 8080・8081 | `container/MVC_Sample`（HTTP・HTTPS） | `docker-compose.yml` |
| 8090・8091 | `container/ASPNETWebService`（HTTP・HTTPS。中は 8080・8081） | `docker-compose.yml` |

### 13-7. DB（単体テスト・疎通）

| ポート | DBMS | 定義する場所 |
|---|---|---|
| 1433 | SQL Server（LocalServicesOnDocker） | 接続文字列（各 `App.config` / `appsettings.json` の `ConnectionString_SQL`） |
| 1521 | Oracle（クロス DB） | `2_RunAllTests.ps1` のクロス DB の表 |
| 3306 | MySQL（クロス DB） | 同上 |
| 5432 | PostgreSQL（クロス DB。net10.0 だけ） | 同上 |

DB のコンテナの起動と止め方は [`14_TESTING.md`](14_TESTING.md) の冒頭。
