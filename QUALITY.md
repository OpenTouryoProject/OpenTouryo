# 品質の羅針盤（QUALITY.md）

**どこを・何で・どれだけ確かめるか**を、Open棟梁 について決めた文書。人が決め、エージェントが従う。

- **共通の決まりは [`QUALITY.common.md`](QUALITY.common.md)**（OpenTouryoCodingAgentAssets の配布物。ここでは直さない）。**節の番号は同じ**で、本書には各節の Open棟梁 の中身だけを書く
- **エージェントは、変更の前に本書と `QUALITY.common.md` を読む**（[`AGENTS.md`](AGENTS.md) から参照し、`CLAUDE.md` から読み込んでいる）
- 方針の経緯と、汎用認証サイトとの共通部分は Wiki の
  [品質の羅針盤（方針案）](https://github.com/NetDevInfraWGinOSSConsortium/NetDevInfraWiki/wiki/OTR_QualityCompass)。
  導入は [#640](https://github.com/OpenTouryoProject/OpenTouryo/issues/640)
  （汎用認証サイトは [MultiPurposeAuthSite#315](https://github.com/OpenTouryoProject/MultiPurposeAuthSite/issues/315)）。
  共通と固有に分けたのは OpenTouryoCodingAgentAssets#21

> **人は個々の変更を細かく見るより、羅針盤を決める役を担う。**
> エージェントは、作業がどの名前空間に当たるかを本書で引き、その重みで確かめ、報告する。

## このリポジトリの値

`QUALITY.common.md` の「このリポジトリの値」は、この表を指す。

| 項目 | 値 |
|---|---|
| 検出器の置き場所 | `root/programs`（`CheckExpectationChange.ps1`・`rules.common.psd1`・`rules.psd1`） |
| 判定の用例の置き場所 | `root/files/tools/ExpectationGuard.Tests`（製品のソースの隣を避けて、道具の置き場所に置く） |
| 入れ直しのコマンド | `<アセット>\install\install.ps1 -TargetRoot <このリポジトリ> -IncludeQualityGuard -QualityGuardPath root/programs -QualityGuardTestsPath root/files/tools/ExpectationGuard.Tests`（`-Product` は付けない。`AGENTS.md`・`CLAUDE.md` はこのリポジトリが持つ） |
| 宛先のブランチ（段 3 で検査する PR の宛先） | `develop`・`master`（[`expectation-change.yml`](.github/workflows/expectation-change.yml)） |
| 必須のチェック | `expectation-change`（`develop`・`master`。[`GitHubUsage.md`](GitHubUsage.md) 2 節） |
| 共有の作業ブランチ | `5th_agent` など（ほかの人・セッションも push する。メッセージを書き直さない） |
| 変更のレビュー役（4 節） | [`quality-reviewer`](.claude/agents/quality-reviewer.md)（`model: sonnet`。#680） |
| 回帰テストの名前 | テスト名・コメントに Issue の番号 |

### 一次情報

**本書には方針と表だけを置く。** 手順は各文書が一次情報である。

| 内容 | 一次情報 |
|---|---|
| 検証の手順・回す範囲 | [`10_CHEATSHEET.md`](root/programs/10_CHEATSHEET.md) 1 節、[`14_TESTING.md`](root/programs/14_TESTING.md) |
| コーディング規約 | [`11_CODING.md`](root/programs/11_CODING.md) |
| カバレッジの値 | [`Tests/COVERAGE.md`](root/programs/CS/Frameworks/Tests/COVERAGE.md) |
| セキュリティの指摘の扱い | [`AGENTS.md`](AGENTS.md)「セキュリティの指摘は、公開される前に確認を取る」、[`Security.ja.md`](Security.ja.md) |

---

## 1. 品質マップ

**単位**：名前空間。接頭辞 `Touryo.Infrastructure.` は省略する（フォルダは `root/programs/CS/Frameworks/Infrastructure/` の下）。

| 名前空間 | リスク | 正の根拠 | 検証の手段 | 人が必ず見る箇所 |
|---|---|---|---|---|
| `Public.Security`（`.Aead`・`.Jwt`・`.KeyExg`・`.Pwd`・`.Xml` を含む） | **高** | RFC（JWS・JWE・JWK）、XML 署名（W3C）、NIST の推奨。JOSE は[要求の一覧](root/programs/CS/Frameworks/Infrastructure/Public/Security/ANALYSIS.requirement.md)・[脅威の一覧](root/programs/CS/Frameworks/Infrastructure/Public/Security/ANALYSIS.threat.md)（#756） | NUnit（一覧の行を受け持つ単体テスト）、Golden（net48・net10.0・Linux）、CodeQL、.NET のアナライザのセキュリティの規則（#862） | 既定値（アルゴリズム・鍵長）の変更、暗号文の互換性、署名の検証の対象 |
| `Framework.Authentication` | **高** | OAuth2 / OIDC・SAML2 の仕様。[要求の一覧](root/programs/CS/Frameworks/Infrastructure/Framework/Authentication/ANALYSIS.requirement.md)・[脅威の一覧](root/programs/CS/Frameworks/Infrastructure/Framework/Authentication/ANALYSIS.threat.md)（#756） | NUnit（一覧の行を受け持つ単体テスト）、汎用認証サイトの E2E（相互運用。同じ部品を使うので、外部の基準としては弱い） | 検証を省く分岐、後方互換性（パラメタ・既定） |
| `Public.Db` | **中〜高** | 各 DBMS の文法（リテラル・エスケープ） | NUnit、クロス DB（Oracle・MySQL・PostgreSQL） | リテラル・識別子の組み立て（SQL インジェクション） |
| `Public.Str`（`CustomEncode`）・`Public.Util`（`RandomValueGenerator`） | **中〜高** | エンコードの仕様（HTML・URL・Base64）、乱数 | NUnit | エンコードする文字の範囲、乱数の生成元 |
| `Framework.Business`・`.Dao`・`.Presentation`・`.Transmission`・`.Exceptions`、`ServiceInterface` | 中 | 方式の設計書・各 `ANALYSIS.md` | 疎通（Golden のサンプル） | 方式の変更（例外・トランザクション・ログ） |
| `Business.*`（親クラス 2） | 中 | 方式の設計書 | 疎通 | 利用者がカスタマイズする箇所の互換性 |
| `Public.Log`・`.IO`・`.Str`・`.Dto`・`.Util`・`.Xml` ほか（上の行に挙げたクラスを除く） | 中〜低 | — | NUnit | 例外の型・既定値の変更（後方互換性） |
| `CustomControl`・`Framework.RichClient` など、UI 寄りの部品 | 低 | — | 疎通 | 原則として見ない |
| ツール・サンプル（`Frameworks/Tools`・`Samples`・`Samples4NetCore`） | 低 | — | 疎通 | 原則として見ない（使い捨てが効く） |

- 検証の手段の具体（どのスクリプトを、どの引数で回すか）は [`10_CHEATSHEET.md`](root/programs/10_CHEATSHEET.md) 1 節の対応表による

---

## 2. 正の定義

- **根拠**：仕様の節（RFC の節番号など）か、Issue の番号。リスクが「高」の名前空間（`Public.Security`・`Framework.Authentication`）から入れる。書き方は 7 節
- **観測の扱い：Open棟梁 の観測は落ちる**（汎用認証サイトの `TESTCASES.md` と同じく検証と観測を分けるが、扱いが違う）。
  汎用認証サイトの E2E は観測を判定しないが、Open棟梁 は部品のライブラリで、**振る舞いが変わること自体が利用者への影響**（後方互換性）になる。
  落ちたときの意味が違う（検証＝不具合、観測＝変わってよいかを判断する）。書き方は 7 節
- **外部の基準**：静的解析（CodeQL・.NET のアナライザのセキュリティの規則。供給網の慣行は OpenSSF Scorecard。[`GitHubUsage.md`](GitHubUsage.md) 1 節。#862）、相互運用（汎用認証サイトの E2E）

---

## 3. 期待値の変更と、その承認

### 期待値の変更に当たるもの

| 対象 | 期待値の変更に当たるもの |
|---|---|
| Golden（`root/programs/*/Frameworks/Tests/Golden/**/Result*.txt`） | **正規化しても差分が残る変更**（正規化は `CompareResult.ps1`。`2_RunAllTests.ps1` が判定に使うものと同じ） |
| NUnit（`root/programs/*/Frameworks/Tests/NUnit/**/*.cs`） | テストの削除（`[Test]`・`[TestCase]`・`[TestCaseSource]` の行の削除）、`[Ignore]`・`[Explicit]`・`Assert.Ignore` の追加、**`[Basis]` の削除**（検証から観測への格下げ。7 節）、**検証の削除**（`Assert.` の行の削除。`Assert.Ignore` を除く。#671） |

- **Golden は、実行のたびに書き換わる。** 日時・スレッド ID・署名値などの揺れは、期待値の変更に数えない（`QUALITY.common.md` 3 節）。揺れの戻し方は [`10_CHEATSHEET.md`](root/programs/10_CHEATSHEET.md)
- `Assert.Ignore` の正当な使い方：管理者権限が無い、DB に接続できない
- **行の数のファイルごとの差し引き**（`QUALITY.common.md` 3 節）は、#671 で、導入の後の 97 コミットに当てて過検出が 0 件であることを確かめた
- **仕組みのファイル**には、共通のものに加えて `CompareResult.ps1`・`CompareGolden.ps1` が当たる（`rules.psd1` が足した）

### このリポジトリの規則（#657）

| ファイル（`root/programs/`） | 持ち主 | 中身 |
|---|---|---|
| `rules.psd1` | このリポジトリ | OpenTouryo の規則（Golden・NUnit のテストの属性・無効化・`[Basis]` の削除・`TrailerRequirements`） |
| `CompareGolden.ps1` | このリポジトリ | Golden の比べ方（`CompareResult.ps1` で正規化して比べる。`rules.psd1` から差し込む） |

- 写し（本体・共通の規則・判定の用例・フック・突き合わせ役）は `QUALITY.common.md` 3 節の表のとおり。汎用認証サイトも同じ本体を写して使う
- **要確認**の範囲（`rules.psd1` の `ReviewScope`）は書かない＝リポジトリ全体（`DiffScope` はテストの範囲で、要確認には使わない）
- 段 2 の有効化・PR の前の確かめ・CI で止まったときは `QUALITY.common.md` 3 節。手元のコマンドの一覧は [`10_CHEATSHEET.md`](root/programs/10_CHEATSHEET.md)

---

## 4. レビューの観点

**名前空間に応じて、次を確かめる。** どの名前空間でも見る観点は `QUALITY.common.md` 4 節にある。

### 署名・暗号（`Public.Security`）

- [ ] 既定値（アルゴリズム・鍵長・モード）を変えていないか。変えるなら後方互換性と、利用者への影響
- [ ] ECB を使っていないか。IV・ノンスを使い回していないか
- [ ] 乱数は暗号論的な生成元か
- [ ] **パスワードから鍵と IV を導出する部品（`SymmetricCryptography`）を、既定の（固定の）ソルト・少ない反復で使っていないか**（同じパスワードでは鍵と IV が毎回同じ。暗号化のたびに乱数のソルトと十分な反復を渡し、ソルトを暗号文と一緒に保存する。NIST SP 800-132 5.1・5.2。#821）
- [ ] MAC・署名の値・パスワードのハッシュを、定数時間で比べているか（`FixedTimeComparer`。`==`・`SequenceEqual` は比べる時間から値の手がかりが漏れる。#735）
- [ ] 鍵の導出（反復回数・ソルト）が弱くなっていないか
- [ ] 署名の検証が、**署名の対象と、実際に使う要素の一致**まで見ているか（XML 署名の付け替え）
- [ ] XML の要素（`Signature` など）を、**名前空間と局所名で探しているか**（名前だけでは、接頭辞の付いた `<dsig:Signature>` を見つけられない。#739）
- [ ] **相手が選んだ鍵**（DPoP の証明のヘッダの `jwk` など）で検証するとき、**RSA の鍵の長さ（2048 ビット以上）を確かめているか**（`JwsFactory.HasAcceptableKeyLength`。RFC 7518 3.3・3.5。#749）
- [ ] **署名器・検証器・JWE を、鍵を受け取って作る口を足したなら、その口でも鍵の長さを確かめているか**（`JwsFactory.RequireAcceptableKeyLength`。HMAC はハッシュの出力以上、RSA は 2048 ビット以上。RFC 7518 3.2・3.3・3.5・4.2・4.3。#816。ROCA（CVE-2017-15361）の弱い RSA 鍵も、長さが足りても断る。`JwsFactory.IsRocaVulnerable`。#885）。
      **XML 署名・HTTP-Redirect の署名（`SignedXml2`・`SAML2Bindings`）も同じ**（作る口は例外、検証する口は false。NIST SP 800-131A Rev. 2 3 節 Table 2。#828）
- [ ] **JWS・JWE の検証・復号の口を足したなら、ヘッダの `crit` と、Compact Serialization の形を確かめているか**（`JWS.HasUnderstoodCritOrNone`・`JWS.IsCompactSerialization`。理解できない拡張を挙げたもの・区切りの数や base64url の文字が違うもの・最後の文字の使われないビットが 0 でないもの（RFC 4648 3.5。#886）は無効。RFC 7515 4.1.11・5.2・RFC 7516 4.1.13・5.2。#813・#814・#818）。
      JWE は、**戻さない `zip` を断り（`JWE.HasNoZip`。RFC 7516 4.1.3）、復号した CEK の長さを `enc` と比べているか**（違えば乱数の CEK に差し替えて認証タグで失敗させる。その場で断ると長さの誤りを区別できる。RFC 7516 5.2 の手順 9、11.5 節。#818）。
      **鍵の復号が例外を投げたとき（RSA1_5 の詰め物の誤りなど）も、同じく乱数の CEK で進めているか**（RFC 7516 11.5。#819）
- [ ] **JWK・鍵の組から署名の検証器を作る口を足したなら、`use`・`key_ops` が検証を表す鍵だけを使い（`JwsFactory.IsUsableForVerify`。RFC 7517 4.2・4.3）、鍵の組からは `kid` と `alg` で 1 本に選んでいるか**（`JwkSet.SelectJwkForVerify`。同じ `kid` の鍵が 2 本以上なら曖昧として使わない・秘密の値を持つ鍵を信じない。RFC 7517 4.5。`kid` が最初に合った鍵を使うと、暗号化用の鍵・公開された秘密鍵でも検証する。Wycheproof のベクタで見つかった。#884）
- [ ] **1 つの鍵を、1 つの alg でだけ使っているか**（同じ秘密鍵で RSA-OAEP と RSA1_5 の両方を受けない。`CmnJwtToken.DecryptionAlg`。JWK の `alg` と照合するなら `JwsFactory.MatchJwkAlg`（既定 `false`。相互運用のため）。RFC 8725 3.1・3.2。#819）
- [ ] **JWK・JWK Set を作る・読む口を足したなら、JSON として作り（文字列の連結で組み立てない）、重なる名前で前の値を使っていないか**（`JWS_HS*` の `JWK` は一重引用符で JSON でなく、`JwkSet` は重なる `keys` を連ねていた。Newtonsoft.Json の読み手が寛容なので、部品どうしでは気付けない。RFC 7517 4・5。#817）
- [ ] **JOSE のヘッダ・JWK・JWK Set・JWT のクレームを読む口を足したなら、Newtonsoft.Json に渡す前に、JSON の文法（RFC 8259）で確かめているか**（`StrictJson.IsValid`・`ThrowIfInvalid`。
      Newtonsoft.Json は、一重引用符・引用符の無い名前・末尾のカンマ・コメントを受け、断る設定を持たない。RFC 7515 10.12・RFC 7519 7.2 の手順 10。#890。#873 で、JOSE の Security Considerations を当てて見つかった）
- [ ] **JOSE のヘッダ・JWT のクレーム・JWE の平文を、UTF-8 として正しいときだけ読んでいるか**（`JWS.TryDecodeUtf8`・`CmnJwtToken.TryReadPayloadString`。
      `CustomEncode.ByteToString`・`Encoding.UTF8` は、正しくないバイト列を置き換え文字（U+FFFD）にして読み、断らない。RFC 7515 5.2 の手順 3・RFC 8725 3.7。#820）
- [ ] **仕様が 64 ビットと定める長さ・ビット数（AES-CBC-HMAC の AL など）を、`int` で計算していないか**（AAD が 2^28 バイト以上で `int` の 8 倍があふれる。RFC 7518 5.2.2.1。`AeadAesCbc.ComputeAL`。#887。#878 で、nimbus-jose-jwt・go-jose の advisory を当てて見つかった）
- [ ] 既存の暗号文・署名を、変更後も読めるか（互換性）

### SAML2・OAuth2 / OIDC のクライアント（`Framework.Authentication`）

- [ ] SAML2：署名の対象と消費する要素の一致、`InResponseTo`・リプレイ、`Audience`、`NotBefore` / `NotOnOrAfter`、アルゴリズム
- [ ] SAML2：**照合する `SubjectConfirmation` が bearer か**（holder-of-key の確認を、bearer として照合しない。SAML Profiles 4.1.4.2・4.1.4.3）、
      **`Conditions` に評価できない条件（`saml:Condition`・ほかの名前空間の要素）が在れば断るか**（SAML Core 2.5.1.1）。
      Open棟梁 の IdP の部品は bearer だけ・知らない条件を入れないので、部品どうし・MPAS の E2E では気付けない（#798）
- [ ] SAML2：**Assertion だけを署名した応答（Response を署名しない。SAML 2.0 Profiles 4.1.4.5 が求める形）を受けるか**。
      受けるなら、**照合に使う値（`Issuer`・`InResponseTo` など）を、署名していない Response の側から採っていないか**。
      Response に署名が在るのに検証に失敗したとき、Assertion の署名に逃げていないか（#769）
- [ ] SAML2：**署名したメッセージ（応答・要求）の `Destination` を、受けた場所の URL と照合しているか。無い `Destination` を通していないか**（SAML Bindings 3.5.5.2・3.4.5.2）。
      `Recipient`・`Audience` を照合していても、`Destination` は別の項目である（#792。汎用認証サイトの E2E で見つかった）
- [ ] SAML2：**外から受けた XML（応答・要求・メタデータ）を、DTD を処理せずに読んでいるか**（`XmlLib.LoadXmlWithoutDtd`、`DtdProcessing.Prohibit`）。
      `XmlDocument.LoadXml` は DTD を処理し、署名を確かめる前に、実体を .NET の上限まで展開する（XML 爆弾。CWE-776）。
      **検証の部品（`SignedXml2.Verify` など）が、読めない XML で例外を投げていないか**（#770）
- [ ] SAML2：**縮めたメッセージ（HTTP-Redirect Binding の DEFLATE）を、展開した後の大きさに上限を持って展開しているか**（`SAML2Bindings.DecodeRedirect`・`DeflateCompression.Decompress(byte[], long)`。既定 256 KB）。
      署名を確かめる前に展開するので、上限が無いと、小さなクエリから大きな XML を作らせられる（展開の爆弾。CWE-409。#863。Keycloak・ruby-saml に同じ型の advisory がある）。
      **相手から来た圧縮データを、上限なしの `Decompress(byte[])` で展開する口を足していないか**
- [ ] SAML2：**仕様で任意の要素を必須にしていないか**（AuthnRequest の `NameIDPolicy` など）、**作る署名の正規化が Exclusive C14N か**（SAML 2.0 Core 5.4.3）。
      **Open棟梁 の部品どうし（MPAS と Open棟梁 の SP）では気付けない。** 別の実装（`Samples4SpRp/DotNet/MVC2` の ITfoxtec）を相手に確かめる（#763）
- [ ] SAML2：**受ける署名の方式を、Binding によらず同じ許可リストで限っているか**（HTTP-Redirect の `SigAlg` と HTTP-POST の XML 署名の `SignatureMethod`・`DigestMethod`。既定は SHA-256・384・512）。
      POST の XML 署名は、.NET の `SignedXml.CheckSignature` に任せると方式を限らず、`rsa-sha1` も受ける（#822）
- [ ] SAML2：**メタデータの署名を確かめる口で、信頼の根拠（署名者の鍵）をメタデータの外から受けているか**（メタデータの中の鍵で確かめても、鍵ごと差し替えれば通る）。
      **鍵を受けたら署名を必須にし、署名の対象が根の要素であること、変換が enveloped・Exclusive C14N だけであることを確かめているか**（SAML Metadata 2.0 3.1.2・3.1.4・4.3.3.2。`SAML2Metadata.ParseSigned`。#801）
- [ ] SAML2：**読んだメタデータを、`validUntil`・`cacheDuration` を超えて使っていないか**（取り直しに失敗したときの、前のものの使い回しを含む。`validUntil` の過ぎたものを読まない。SAML Metadata 2.0 4.3.1。#802）。
      Open棟梁 の IdP の部品と SP の部品は、既定の長さ（1 時間）が同じなので、部品どうしでは気付けない
- [ ] SAML2：**作るメッセージ（要求・応答・Assertion）の ID を、暗号論的な乱数の 160 ビット以上で作っているか**（SAML Core 2.0 §1.3.4：偶然一致する確率は 2^-128 以下、2^-160 以下が SHOULD。`Guid` の乱数は 122 ビットで届かない。#799）
- [ ] SAML2：**作る Assertion の時刻の組（`NotBefore` が `NotOnOrAfter` より前）を、引数の値（0・負・端数の秒数）で崩していないか**（SAML Core 2.0 §2.5.1.2。時刻を秒で切り捨てて書くと、1 秒未満は同じ時刻になる。#800）
- [ ] SAML2：**作るメタデータの根の `EntityDescriptor` に、`validUntil` か `cacheDuration` があるか**（SAML Metadata 2.0 2.3.2 の MUST。読む側が寛容だと気付けない。#793）
- [ ] SAML2：**応答の最上位の `StatusCode` に、`Success`・`Requester`・`Responder`・`VersionMismatch` 以外の値を書いていないか**（SAML Core 2.0 §3.2.2.2 の MUST）。
      `AuthnFailed`・`NoPassive`・`UnknownPrincipal` などは 2 段目の値で、最上位の中に入れ子で書く（#794。汎用認証サイトの `IsPassive` の対応で見つかった）
- [ ] OIDC / OAuth2：`state`・`nonce`、`redirect_uri` の完全一致、PKCE、トークンの紐付け（mTLS・DPoP）、`alg` の固定（`none` を受けない）
- [ ] **受けたチャレンジ（`WWW-Authenticate`）を、認証パラメタとして読んでいるか**（方式と `error` の値で判断する。文字を探すと、`error_description`・知らないパラメタの値や、ほかの方式のチャレンジを取り違える。RFC 9449 7.1・RFC 9110 11.2。#808）
- [ ] **証明・アサーションを作る口**（`DPoPProof.Create` など）が、渡された署名器の `alg` と鍵を確かめているか（DPoP は非対称の署名だけ。ヘッダに入れる公開鍵が、署名器の鍵と組であること。RFC 9449 4.2。#807）。受ける側が断るので、部品どうしの E2E では気付けない
- [ ] **ID トークンの `aud` の値が、すべて自分の `client_id` か**（含むだけでなく、信頼しない相手が並べば断る。OpenID Connect Core 1.0 3.1.3.7 の 3。アクセス トークン・JARM は含めばよい。`CmnJwtToken.AllAudsTrusted`・`ContainsAud` を取り違えない。#804）
- [ ] **アクセス トークンを受ける口で、ID トークンなど別の種類の JWT を取り違えて受けないか**（RFC 9068 4 は `typ` が `at+jwt` であることを MUST とする。RFC 8725 2.8・3.11）。
      `AccessToken.Verify` は、後方互換のため既定では `typ` を見ない。確かめるのは `requireAtJwt`・設定 `OAuth2AndOidcRequireAtJwt` を `true` にしたときだけ（`JWS.HasTyp`）。**JWE なら、外側のヘッダではなく、復号して署名を確かめた中の JWS の `typ` を見ているか**（外側のヘッダは署名で守られていない。#825）。
      新しい口に、既定で見ない形を広げていないか（#805）
- [ ] **複数の認可サーバのアクセス トークンを受ける口で、`aud`・鍵・`typ` を、トークンの `iss` で選んだ組の値だけで確かめているか**（組の `aud` を合わせた中から探すと、認可サーバ A のクライアントの値を B のトークンが名乗れる。RFC 7519 4.1.3。組を選ぶ `iss` は署名の前の値なので、署名の後にもう一度照合する。一覧に無い `iss` で鍵を取りに行かない。`AccessToken.Verify` の組の一覧の版・設定 `OAuth2AndOidcTrustedIssuers`。#855）
- [ ] **受けるすべての JWT（ID トークン・アクセス トークン・JARM の応答・要求オブジェクト・クライアントの assertion）で、`exp` と、在れば `nbf` を確かめているか**（RFC 7519 4.1.4・4.1.5）。
      一部の口だけが確かめ、ほかの口が抜けていた（#803。#756 の要求の一覧で見つかった。`iss`・`aud` を受けない `[Obsolete]` の版は、`aud` と同じく対象外）
- [ ] **資格情報・トークンを送る口を足したなら、送信の共通の場所（`SendCoreAsync`）を通し、送り先の URL が `https`（かループバックの `http`）かを確かめているか**（RFC 6749 10.3・10.4・10.8、RFC 6750 5.3、RFC 7009 2。`HttpClient` で直に送ると確かめを迂回する。汎用の `SendAsync` は確かめない口である。判定は `UriOperator.IsHttpsOrLoopback` で揃え、口ごとに別の判定を作らない。鍵・メタデータを取る口を足すなら、取得の共通の場所（`GetStringAsync`）を通す（https でなければ取りに行かずに空を返す。#811。`HttpClient` がリダイレクトを辿った応答・2xx でない応答も空にする。送る前の URL を確かめても、辿った先の鍵を使えば確かめを迂回する。#888）。#806）
- [ ] **`HttpClient` を作るサンプル・文書の例・基盤のサービスを足したなら、`HttpClientHandler` の `AllowAutoRedirect` を `false` にしているか**（既定の `true` では、307・308 の転送で、要求の本文の `client_secret`・認可コードなどを転送先へ送り直す。部品は、辿った応答を送る口では例外に・取得では空にするが、送られた本文は取り戻せない。#889）
- [ ] トークン要求などで、**受けた資格情報（`client_secret` など）を黙って捨てていないか**。秘密を持つクライアントは、PKCE を併用しても認証する（RFC 6749 3.2.1）。
      MPAS は PKCE だけの引き換えを許すことがあるので、MPAS 同士の E2E では気付けない。単体テストで本文・ヘッダを確かめる（#758）
      **秘密を持つクライアントが認証して送る口が、すべてのグラントの要求に在るか**（デバイス グラントの認可要求・Token 要求にも RFC 6749 3.2.1 の認証が掛かる。RFC 8628 3.1・3.4。#810）
- [ ] **作る JWT（JARM の応答・CIBA の署名した認証要求など）に、数値のパラメタ（`expires_in`・`exp`・`iat`・`nbf`）を JSON の文字列で入れていないか**（JARM 2.1・RFC 7519 4.1.4〜4.1.6。`ResponseObject.Create` は `expires_in` を数値にし、ほかの数値は値の型を持つ版で入れる。`RequestObject.CreateCiba` は時刻を数値にする。受ける側が寛容なので、部品どうしでは気付けない。#797・#809）
- [ ] **discovery（メタデータ）を読む口を足したなら、取得の URL を期待する Issuer から作っているか**（URL と Issuer を別々に受けると、別のホストが期待する Issuer を名乗れる。
      作る形は OIDC Discovery 4.1・RFC 8414 3.1。返った `issuer` が、その Issuer と同じでなければ使わない。OIDC Discovery 4.3・RFC 8414 3.3。`RemoteJwkSetStore.DiscoveryUrlOfIssuer`・`IsDiscoveryUrlOf`。#812）
- [ ] 署名付きの応答（JARM など）で、**エラーの応答だけ検証を省いていないか**。エラーの応答も `iss`・`aud`・`exp` を確かめる（#644）
- [ ] 外部ログイン（サンプル・利用者のアプリ）で、**途中の状態（`state`・`nonce`・RelayState・要求の ID）をセッションに置いていないか**。
      IdP が別のサイトにあると、戻り（認可応答の GET・HTTP-POST Binding の POST）でセッションの Cookie が送られない。
      **戻りの口が、画面の基底クラスのセッション タイムアウトの検出を通っていないか**（セッションの Cookie だけが届かないと、タイムアウトと誤って判定される）（#738。MultiPurposeAuthSite#449 と同じ形）
- [ ] 外部ログインの戻りの口・Cookie（セッション・認証・セッション タイムアウトの検出用・途中の状態）を変えたなら、**`SameSite` の組み合わせを、IdP が別のサイトにある形で確かめたか**。
      **`localhost` どうしは同じサイト**（`SameSite` の「サイト」はポートを含まない）で、HttpClient の E2E は `SameSite` を見ない。
      既定値は場所ごとにばらばらである（net48：`HttpCookie` は指定なし・セッションと Forms 認証は `Lax`。net10.0 のサンプル：Cookie ポリシーで `Strict`）。
      サンプルなら `Samples4SpRp/E2E/BrowserLoginE2E.ps1`（アプリを `127.0.0.1`、IdP（MPAS のスタブか Keycloak）を `localhost` で開く）を回す（#743・#745。#741 は手元のブラウザでしか見つからなかった。
      CI は、`linux-stub`・`linux-kck` が net10.0 を、`win-kck`・`win-stub` が net48 を chromium で回す（#764・#870）。firefox は CI で回さないので、戻りの口・Cookie を変えたなら手元で firefox も回す）
- [ ] 公開 API のパラメタ・既定値を変えていないか

### Web のセキュリティ（`Framework.Presentation`・`Business.Presentation`）

画面の基底クラス（`BaseController`・`MyBaseController`）と、MVC のフィルタ（`MyMVCCoreFilterAttribute`）など、
**利用者の画面すべてに効く部品**を変えるときに見る（#671。汎用認証サイトの `Controllers` の観点を、Open棟梁 の部品に合わせた）。

- [ ] 画面遷移の確かめ（`SCDefinition`・`directLink`）、セッションの確かめを、設定やパラメタで飛ばせる経路が増えていないか
- [ ] リダイレクトの行き先（`FxRedirect`・エラー画面への遷移）に、利用者の入力が素通しで入らないか（オープン リダイレクト）
- [ ] 状態を変える要求で、CSRF の対策（MVC の `ValidateAntiForgeryToken` など）を外していないか。既定のフィルタの順序・既定値を変えていないか
- [ ] 例外の画面・ログに、利用者に見せてはいけない内容（スタック トレース・接続文字列）を出していないか
- [ ] **ログの行（`ACCESS` ログなど、値を `,` で区切って連ねる行）に、外から来うる値（利用者の名前・送信元・ロール・画面やアクションの名前・例外のメッセージ）を足すなら、`LogSanitizer.EncodeField` で包んでいるか**。
      行の後ろに複数行で続ける値（スタック トレース・`Exception.ToString()`）は `LogSanitizer.IndentContinuation` で包む（区切り・改行を含む値で、列がずれ、偽の行を差し込める。CWE-117。#856。
      `LogIF` は包まないので、部品どうしでは気付けない。汎用認証サイトの MultiPurposeAuthSite#613 のレビューで見つかった）。
      行の最後の列に書く、`,` と `%` を含みうる 1 行の値（`SQLTRACE` ログの SQL の情報。パラメタの値を含む）は `LogSanitizer.EncodeTrailingField` で包み、1 件を 1 行に保つ（#860。#856 の横展開）
- [ ] **読めない入力で 500 にしないか**（汎用認証サイトの #331：NUL 文字を含むフォームは、net10.0 だけが例外で断る）。net48 と net10.0 で振る舞いが分かれないか

### DB（`Public.Db`）

- [ ] リテラル・識別子を文字列で組み立てていないか。組み立てるなら、DBMS ごとのエスケープ
- [ ] パラメタ化できる値を、パラメタにしているか
- [ ] SQL Server 以外（Oracle・MySQL・PostgreSQL）でも同じ意味になるか

### 全般（Open棟梁 の補足）

- [ ] テストが変更した分岐を通っているかは、[`COVERAGE.md`](root/programs/CS/Frameworks/Tests/COVERAGE.md) の HTML で行を見る
- [ ] **公開の口にオーバーロードを足すなら、既存の版と同じ引数の数で、呼び出し側が参照していないかもしれないアセンブリの型（`Framework` の口に `Public.Security` の `JWS` など）を使っていないか**（C# は引数の数の合う候補の型をすべて解決するので、既存の版を呼ぶだけで CS0012 になり、利用者のビルドが落ちる。単体テストは両方を参照するので気付けない。基盤の通しのビルド（`WCFService`）で見つかった。#825）。**`out` の型だけが違う版（`Decrypt(string, out string)` に `Decrypt(string, out byte[])`）・`null` を受けうる型だけが違う版（`Create(string)` に `Create(byte[])`）を足すなら、既存の `out var`・`out _`・`null` の呼び出しが CS0121 になることを、remarks・`ANALYSIS.md`・完了コメントに書いたか**（足すかは施主が決める。#826）
- [ ] **鍵のオブジェクトを使い回す部品（`JWS`・`JWE`）を、要求の間で共有して並行に使う形を、サンプル・文書で勧めていないか**（インスタンスはスレッドセーフでない。並行して使うなら、スレッドごと（要求ごと）に作る。
      `DPoPProof.Create` のように、受け取った部品の状態を呼び出しの間だけ書き換えて戻す形は、部品を並行して使わない前提でだけ成り立つ。
      サンプルの `SpRp_MVC` が DPoP の署名器を静的な 1 つにして共有していた。#837・#839・#840）
- [ ] 外から受ける値に当てる正規表現に、**照合の分け方が入力長の数だけある形**が無いか（同じ文字に当たる量指定の並び `\d+\.?\d*`、先頭で固定しない `0+$` など。読めない値を断るまでに入力長の 2 乗の時間がかかる。ReDoS。JavaScript・Dart・.NET の正規表現はどれも当たる。#766）
- レビュー役を回すのは、[`AGENTS.md`](AGENTS.md)「Issue に対応する流れ」の段 3（`fixed` の前）。回し方は `QUALITY.common.md` 4 節「サブエージェントで回す」
- LLM とは別系統の検査（CodeQL・.NET のアナライザ・Scorecard）は [`GitHubUsage.md`](GitHubUsage.md) 1 節
- [ ] **.NET のアナライザの警告（CA2100・CA53xx など）を、理由を書かずに抑えていないか**。抑えるなら、`SuppressMessage` の `Justification` に、設計どおりである理由（列挙型で利用者が選べる方式・remarks の約束・Issue の番号）を書く。公開 API の振る舞いを変えて消すなら、別の Issue にする（後方互換性。#862）
- 見つけた問題がセキュリティの弱点なら、[`AGENTS.md`](AGENTS.md)「セキュリティの指摘は、公開される前に確認を取る」による

---

## 5. フィードバックの輪

- `QUALITY.common.md` 5 節のとおり。回帰テストの名前は「このリポジトリの値」
- `Found-By:` を導入の前のコミットへ遡って数えるなら、Wiki の集計で行う（コミットは書き換えない）

---

## 6. 計測

リリースごとに見る（Wiki の「開発基盤の KPI と KGI」の「AI 駆動開発の品質の指標」）。指標は `QUALITY.common.md` 6 節。

- リスクが「高」の名前空間で、根拠付きのテストの割合は [`CountBasis.ps1`](root/files/tools/PowerShell/Verify/CountBasis.ps1) で数える（フォルダごとに、検証・観測・未分類と根拠の種類。#671）

---

## 7. 期待値の根拠の書き方

**NUnit は属性で書く。Golden は観測とする。**

### NUnit：`[Basis]`（検証）と `[Observation]`（観測）

属性は [`Tests/NUnit/Common/QualityAttributes.cs`](root/programs/CS/Frameworks/Tests/NUnit/Common/QualityAttributes.cs)
（`TestPublic`・`TestFramework` がリンクで共有する。名前空間は `TestCommon`）。
NUnit のプロパティ（`Basis`・`Observation`）になる。**trx には出ない**ので、6 節の計測はソースの属性を数える
（属性で書くので、`[Basis(` を数えれば拾える）。

```csharp
[Test]
[Basis("RFC 7638 3.1（JWK Thumbprint の計算の例）")]
public void Thumbprint_Rfc7638Example() { ... }

[Test]
[Observation("Default が HMACSHA1 になることは、EnumKeyedHashAlgorithm に約束が書かれていない（今の振る舞いを写した）")]
public void GetKeyedHashBytes_Default() { ... }
```

- 根拠の種類と書き方の例は `QUALITY.common.md` 7 節。仕様は `RFC 4231 4.3（Test Case 2）`、`RFC 9449 7.1（…）` のように、**何の例・どの規定かを括弧で**書く。設計は Open棟梁 自身の文書に書いた約束
- **1 つのテストに複数の `[Basis]` を書いてよい**（RFC が複数にまたがるテスト ベクタなど）。クラスに付ければ全テストに掛かる
- **`[TestCase]` の一部だけ根拠が違う**ときは、XML コメントの `<remarks>` に書く。分けられるならメソッドを分ける
  （例：既定値（`Default`）が何になるかを、テスト ベクタのメソッドから分けて `[Observation]` にした）
- **`[Basis]` を消すのは期待値の変更**（3 節）。`[Observation]` を足すだけなら当たらない。`[Observation]` を `[Basis]` に替えるのは、人が根拠を確かめてから

### Golden：観測とする

Golden（`Result*.txt`）は、コンソール EXE の出力を丸ごと写したもので、**全体が観測**である。

- 行ごとの根拠は書かない。**仕様に照らせる値（テスト ベクタなど）は、NUnit に `[Basis]` 付きで書く**
- Golden の役割は、net48・net10.0・Linux の**出力が変わらないこと**の確認（後方互換性）である

---

## 8. エージェント向けチェックリスト

共通の項目は `QUALITY.common.md` 8 節。Open棟梁 では、次も確かめる。

- [ ] 期待値の変更に、Golden の正規化しても残る差分が入っていないか（揺れは戻す。3 節）
- [ ] テストを足したなら、`[Basis]`（根拠を原典で確かめて）か `[Observation]`（理由を書いて）を付けたか（7 節）
- [ ] リスクが「高」の名前空間を `fixed` で変えたなら、`quality-reviewer` を回し、`Reviewed-with: quality-reviewer (<モデル ID>)` を書いたか（4 節）
