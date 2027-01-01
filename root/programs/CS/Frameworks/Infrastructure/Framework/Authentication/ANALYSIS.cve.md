# ANALYSIS.cve.md — 似た製品の過去の脆弱性を、認証の部品の同じ口に当てた結果

対象: 認証の部品。`Touryo.Infrastructure.Public.Security` の JOSE（`Public/Security/Jwt/`）・XML 署名（`Public/Security/Xml/`）と、`Touryo.Infrastructure.Framework.Authentication`（`Framework/Authentication/`。JWT の検証・OAuth 2.0・OIDC・SAML2） / 最終更新: 2027-01-01（#878 で作成。2.1 節の JWS・JWT の検証の型と、2.2 節の JWE の型を当てた。#887 で、2.2 節の当たる 2 件（CBC-HMAC の AL のあふれ）を、#888 で、2.3 節の当たる 1 件（鍵の取得がリダイレクトを辿る）を直した。#879 で、4 節の SAML の実装の型と、5 節の .NET の XML 署名の型を当てた）

上位: [`ANALYSIS.practice.md`](ANALYSIS.practice.md)（`PRC-CVE-JOSE`・`PRC-CVE-DOTNET`・`PRC-CVE-SAML`・`PRC-CVE-XMLDSIG` の行の当て方は、本書を指す） / 品質の羅針盤: [`QUALITY.md`](../../../../../../../QUALITY.md) 1 節（リスク「高」）
要求の一覧: [`ANALYSIS.requirement.md`](ANALYSIS.requirement.md)・[`Public/Security/ANALYSIS.requirement.md`](../../Public/Security/ANALYSIS.requirement.md) /
脅威の一覧: [`ANALYSIS.threat.md`](ANALYSIS.threat.md)・[`Public/Security/ANALYSIS.threat.md`](../../Public/Security/ANALYSIS.threat.md)

**ほかの実装で実際に起きた弱点（GitHub Advisory Database の advisory）を、1 行 1 advisory で、部品の同じ口・同じ判定に当てた結果を書く**（水平展開。#878）。
形は、汎用認証サイト（MultiPurposeAuthSite）の `root/programs/ANALYSIS-IdP/ANALYSIS-IdP.cve.md`（MultiPurposeAuthSite#597）に揃える。

- **本書は公開ファイルである。** 未修正のセキュリティの弱点は書かない（[`AGENTS.md`](../../../../../../../AGENTS.md)「セキュリティの指摘は、公開される前に確認を取る」）。当てて当たる型が見つかったら、行を書く前に人に報告する
- **advisory の要旨は、advisory の文面を日本語で短くしたもの。** 正は advisory である（GHSA の ID から <https://github.com/advisories> で引ける）

## 書き方

- **1 行 1 advisory。** 同じ型の advisory も、行を分ける（advisory の ID から引けるように）
- **型**：advisory の弱点を、製品に依らない形で書く
- **部品の同じ口と判定**：部品に、同じ口・同じ判定が在るか。在るなら、どこが守るか（`Public.Security` の JOSE・`Framework.Authentication`・.NET）
- **判定**

  | 判定 | 意味 |
  |---|---|
  | 当たらない | 部品に同じ口・同じ仕組みが無い（理由を書く） |
  | 守る（測る） | 同じ口が在り、守っていて、テストが測る |
  | 守る（測らない） | 同じ口が在り、守っているが、テストが測らない（理由を書く） |
  | 当たる | 同じ弱点が在る。直す Issue を書く |
  | 当たる（受け入れた） | 同じ性質が在るが、人が方針として受け入れた（理由と、決めた Issue を書く） |

- **テスト**：NUnit のテスト（`クラス.メソッド`）。（#878）は #878 で足した
- **要求・脅威**：当たるものは、直す Issue の番号を書く。ほかは、要求の一覧（`OTR-REQ-…`）・脅威の一覧（`OTR-THR-…`）の行。advisory の型が、既にある行に当たるなら、その行を書く

## 1. 調べ方

- **検索**：GitHub の REST API（`/advisories?ecosystem=<エコシステム>&affects=<パッケージ>`）で、パッケージごとに引き、取り下げた advisory を除き、GHSA の ID で重ねを除いた。検索は 2027-01-01
- **当て方**：advisory の文面から型を決め、部品のコード（`Public/Security/Jwt/`・`Framework/Authentication/`）を読んで、同じ口・同じ判定が在るかを決めた
- **測るテストが無い型は、テストを足した**（汎用認証サイトの #597 と同じ）

**検索したパッケージ**（95 件。重ねを除いた後）：
npm の `jose` 3 件・`jsonwebtoken` 4 件・`node-jose` 3 件、PyPI の `pyjwt` 24 件・`python-jose` 4 件・`authlib` 21 件・`jwcrypto` 5 件、
Maven の `com.nimbusds:nimbus-jose-jwt` 6 件・`org.bitbucket.b_c:jose4j` 4 件、
Go の `github.com/golang-jwt/jwt`（v4・v5 を含む）4 件・`github.com/dgrijalva/jwt-go` 1 件・`github.com/square/go-jose`・`gopkg.in/square/go-jose.v2` 4 件・`github.com/go-jose/go-jose`（v3・v4。重ねを除いて）7 件、
RubyGems の `jwt` 1 件・`json-jwt` 3 件、Composer の `firebase/php-jwt` 3 件、
NuGet の `System.IdentityModel.Tokens.Jwt`・`Microsoft.IdentityModel.JsonWebTokens`（同じ 1 件）・`Microsoft.AspNetCore.Authentication.JwtBearer` 1 件。
#878 の本文の時点（2026-12-31。85 件と 2 件）から、pyjwt・authlib の advisory が増えた。

| 節 | 型 | 状態 |
|---|---|---|
| 2.1 | JWS・JWT の検証（alg の取り違え・`none`・空の鍵と短い鍵・`crit`・ヘッダの `jwk`・クレームの照合・書き方） | 当てた（43 件） |
| 2.2 | JWE（`zip`・PBES2・RSA1_5・CBC-HMAC・GCM のタグ・ECDH-ES） | 当てた（24 件。当たる 2 件は #887 で直した） |
| 2.3 | 読み込みの DoS・鍵の取得・OAuth の型 | 当てた（26 件。当たる 1 件は #888 で直した、受け入れた 3 件） |
| 3 | .NET の JWT・OIDC の部品 | 当てた（2 件） |
| 4.1 | SAML の実装：署名の検証（付け替え・複数の Assertion・根・参照・解析器の差・正規化・`KeyInfo`・HMAC・`DigestValue` のコメント・XPath の挿し込み・変換の数） | 当てた（32 件。#879） |
| 4.2 | SAML の実装：そのほかの型（送り直し・`SubjectConfirmation`・`Issuer`・時刻・XXE・展開の爆弾・Binding・暗号化した要素・属性の値・ログアウト） | 当てた（17 件。受け入れた 1 件。#879） |
| 5 | .NET の XML 署名（`System.Security.Cryptography.Xml`） | 当てた（15 件。#879） |

## 2. JOSE・JWT の実装

**部品の口**：JWS の検証器（`JWS_RS*`・`JWS_PS*`・`JWS_ES*`・`JWS_HS*` の `Verify`）と、検証器を作る口（`JwsFactory`・`JwkSet`）、
それを使う Framework の検証の口（`CmnJwtToken.Verify`・`IdToken`・`AccessToken`・`ResponseObject`・`RequestObject`・`JwtAssertion`・`DPoPProof`）。
**検証器は alg ごとに型が分かれ、ヘッダの `alg` が自分の alg と同じときだけ確かめる。** `JwsFactory` は非対称の alg（RS*・PS*・ES*）の検証器だけを作り、HS*・`none` を扱わない。
Framework の検証の口は、非対称の alg（`JwsFactory.IsSupported`）だけを受ける（`CmnJwtToken.Verify` の remarks）。
**JWS JSON Serialization・OKP（EdDSA）は扱わない**（Compact Serialization だけ。`JWS.IsCompactSerialization`）。

### 2.1 JWS・JWT の検証

| advisory | 製品 | 深刻度 | 型 | 部品の同じ口と判定 | 判定 | テスト | 要求・脅威 |
|---|---|---|---|---|---|---|---|
| GHSA-8xf4-w7qw-pjjw | `firebase/php-jwt` | critical | 型の違う鍵を並べた鍵の組から `kid` で鍵を引き、ヘッダの `alg` で使う（RSA の公開鍵を HMAC の鍵にする） | 鍵の組からは `kid` と `alg` で、`alg` の `kty`（EC は `crv` も）の鍵だけを選ぶ（`JwkSet.SelectJwkForVerify`。#884）。共通鍵は選ばない | 守る（測る） | `JwkRequirementTests.SelectJwkForVerify_ByAlg`・`CmnClientParamsTests.CmnJwtToken_SelectsJwkByKidAndAlg` | `OTR-REQ-RFC7517-4.5-1`・`OTR-THR-RFC8725-2.1-1`・`OTR-THR-RFC8725-2.1-3` |
| GHSA-h533-5v22-8vcp | `firebase/php-jwt` | critical | `alg` が `none` の JWT を、署名を確かめずに受ける | `none` の検証器は無い。検証器はヘッダの `alg` が自分の alg と同じときだけ確かめ、Framework は非対称の alg だけを受ける | 守る（測る） | `JwsRequirementTests.AlgNoneOrMissing_Rejected`・`JwtTokenTests.CmnJwtToken_Verify_UnexpectedAlg` | `OTR-REQ-RFC7518-3.6-1`・`OTR-THR-RFC8725-2.1-1` |
| GHSA-2x45-7fc3-mxwq | `firebase/php-jwt` | low | 署名の鍵の長さを確かめず、短い鍵を受ける（v7.0.0 で、HMAC・RSA の鍵の最小の長さを確かめるようにした。CVE-2025-45769） | HMAC の鍵はハッシュの出力より短ければ、RSA の鍵は 2048 ビットより短ければ、検証器・署名器を作るときに断る（`JwsFactory.RequireAcceptableKeyLength`・`HasAcceptableKeyLength`。#749・#816） | 守る（測る） | `JoseKeyLengthTests.Hmac_ShortKey_Throws`・`Rsa_Param_ShortKey_Throws` | `OTR-REQ-RFC7518-3.2-2`・`OTR-REQ-RFC7518-3.3-2`・`OTR-THR-RFC8725-2.1-4` |
| GHSA-w73w-5m7g-f7qc | `github.com/dgrijalva/jwt-go` | high | 空の配列の `aud` を、型の判定に失敗して空文字として扱う（`aud` を確かめない受け手で通る） | `aud` の照合（`CmnJwtToken.ContainsAud`・`AllAudsTrusted`）は、空の配列・空文字・文字列でない要素を断る | 守る（測る） | `JwtRequirementTests.IssAud_PartialMatch_Rejected`（#878）・`JwtTokenTests.Verify_AudNotString` | `OTR-REQ-RFC7519-4.1.3-1`・`OTR-THR-RFC8725-2.7-3` |
| GHSA-29wx-vh33-7x7r | `github.com/golang-jwt/jwt` | low | 期限切れで署名も正しくない JWT で、期限切れの誤りだけを見て、署名の誤りを見落とす（誤りの返し方の文書が分かりにくい） | 検証の口は真偽値を返し、署名が合わなければクレームを読まずに断る。理由を返す `AccessToken.Verify` も、署名（`InvalidSignature`）を期限（`Expired`）より先に確かめる（`AccessToken` の remarks の表） | 守る（測る） | `AccessTokenVerifyResultTests.Reason_InvalidSignatureBeforeExpired`（#878） | — |
| GHSA-f6vf-pq8c-69m4 | `com.nimbusds:nimbus-jose-jwt` | critical | 読めない JWT で、予期しない例外を投げる（落ちる・確かめをすり抜ける） | Framework の検証の口は、形の壊れた入力を例外にせず断る（`CmnJwtToken.TryVerifySignature`）。JOSE の検証器は形を先に確かめる（`JWS.IsCompactSerialization`。#814）。ヘッダが JSON でないなどの例外は remarks に書いてあり、例外で通ることは無い | 守る（測る） | `JwtTokenTests.CmnJwtToken_Verify_Malformed`・`JwsCompactSerializationTests.Jws_Malformed_False` | `OTR-REQ-RFC7515-5.2-2` |
| GHSA-pfv2-37f7-9m6w | `com.nimbusds:nimbus-jose-jwt` | high | EC の公開鍵の点が曲線の上にあるかを確かめない（無効な曲線の攻撃） | JOSE の部品の EC は ECDSA の署名と検証だけで、ECDH-ES を扱わない。無効な曲線の攻撃で鍵が漏れるのは、秘密鍵で計算した結果を相手に返す ECDH で、署名の検証は秘密の値を使わない | 当たらない | — | `OTR-THR-RFC8725-2.5-1` |
| GHSA-c7hr-j4mj-j2w6 | `jsonwebtoken` | critical | 相手が選んだ `alg` で検証する（alg の確かめが弱い） | 検証器は alg ごとの型で、ヘッダの `alg` が自分の alg と違えば断る。Framework は、検証器の alg とヘッダの `alg` が同じことも確かめる（`TryVerifySignature`。#664） | 守る（測る） | `JwsHmacTests.DifferentAlg_False`・`JwsEcdsaParamTests.DifferentAlg_False`・`JwtTokenTests.CmnJwtToken_Verify_UnexpectedAlg` | `OTR-REQ-RFC7515-5.2-8`・`OTR-THR-RFC8725-2.1-1`・`OTR-THR-RFC8725-2.1-2` |
| GHSA-hjrf-2m68-5959 | `jsonwebtoken` | medium | 鍵を引く関数の作り次第で、非対称の公開鍵を HS256 で使う | 鍵を引く口（`JwkSet.SelectJwkForVerify`・`CmnJwtToken.SelectVerificationKey`）は、`alg` の `kty` の非対称の鍵だけを返し、検証器も `alg` から作る（`JwsFactory.CreateFromJwk`）。HS* の検証器を作らない | 守る（測る） | `JwsFactoryTests.IsSameKeyType_RejectsAlgorithmConfusion`・`JwtTokenTests.CmnJwtToken_Verify_UnexpectedAlg` | `OTR-THR-RFC8725-2.1-1` |
| GHSA-qwph-4952-7xr6 | `jsonwebtoken` | medium | `alg` を指定せず、偽の値の鍵を渡すと、`none` で検証する | `none` の検証器は無い。Framework は、鍵を選べなければ断る | 守る（測る） | `JwsRequirementTests.AlgNoneOrMissing_Rejected`・`AccessTokenVerifyResultTests`（`alg` が `none`） | `OTR-THR-RFC8725-2.1-1`・`OTR-THR-RFC8725-2.1-5` |
| GHSA-8cf7-32gw-wr33 | `jsonwebtoken` | high | 鍵の型を `alg` に限らない（DSA の鍵で RS256・曲線の違う EC の鍵で ES256 など） | 検証器は鍵の型ごと（RSA・ECDsa）。JWK から作るときは `kty` と、EC なら `crv` を `alg` と照合する（`JwsFactory.IsSameKeyType`） | 守る（測る） | `JwsFactoryTests.IsSameKeyType_RejectsAlgorithmConfusion` | `OTR-THR-RFC8725-2.1-3` |
| GHSA-jfxm-w8g2-4rcv | `node-jose` | high | ヘッダの `jwk` の公開鍵を信頼して検証する（相手の鍵で署名を作り直せる） | Framework の検証の口（`CmnJwtToken`・`IdToken`・`AccessToken`・`ResponseObject`・`RequestObject`・`JwtAssertion`）は、ヘッダの `jwk` を見ない（鍵は呼ぶ側が渡すか、設定の JWK Set から `kid` と `alg` で引く）。ヘッダの `jwk` で確かめるのは DPoP の証明だけで、RFC 9449 4.3 がそう定め、鍵はアクセス トークンの `cnf.jkt` と結び付けて確かめる | 守る（測る） | `CmnClientParamsTests.CmnJwtToken_IgnoresHeaderJwk`（#878） | — |
| GHSA-5357-c2jx-v7qh | `authlib` | high | `alg` を指定しないと、非対称の公開鍵で HMAC の検証を許す | 検証器は alg ごとの型で、Framework は HS* を受けない。HS* の検証器は、呼ぶ側が鍵（バイト列・`oct` の JWK）を渡して作り、ヘッダの `alg` で型が替わらない | 守る（測る） | `JwtTokenTests.CmnJwtToken_Verify_UnexpectedAlg`・`JoseKeyLengthTests.Hmac_EmptyKeyOrPublicKeyJwk_Throws`（#878） | `OTR-THR-RFC8725-2.1-1` |
| GHSA-9ggr-2464-2j32 | `authlib` | high | ヘッダの `crit` に、理解できない拡張を挙げた JWS を受ける | `crit` に挙がった拡張を処理できなければ断る（`JWS.HasUnderstoodCritOrNone`。#813） | 守る（測る） | `JoseCritTests.Jws_Crit_Rejected`・`JwtAssertionTests.Rsa_RejectsCrit` | `OTR-REQ-RFC7515-4.1.11-1` |
| GHSA-7wc2-qxgw-g8gg | `authlib` | high | `alg` が `none` で署名が空の JWT を受ける | `GHSA-h533-5v22-8vcp` と同じ | 守る（測る） | `JwsRequirementTests.AlgNoneOrMissing_Rejected` | `OTR-REQ-RFC7518-3.6-1`・`OTR-THR-RFC8725-2.1-1` |
| GHSA-m344-f55w-2m6j | `authlib` | high | ID トークンの `at_hash`・`c_hash` の確かめが、知らない `alg` で通る（fail-open） | `IdToken.Verify` は、署名を確かめた `alg`（扱う非対称の alg だけ）でハッシュを選ぶ。選べない alg は例外で、通さない。在る `at_hash`・`c_hash`・`s_hash` が合わなければ断り、`requiredHashes` で在ることも求められる | 守る（測る） | `JwtTokenTests.IdToken_Verify_RequiredHashes` | `OTR-REQ-OIDC-CORE-3.3.2.11-1` |
| GHSA-wvwj-cvrp-7pv5 | `authlib` | critical | 鍵を渡さないと、ヘッダの `jwk` の鍵で検証する | `GHSA-jfxm-w8g2-4rcv` と同じ。鍵を渡さない `CmnJwtToken.Verify` は、設定の JWK Set か証明書の鍵を使う | 守る（測る） | `CmnClientParamsTests.CmnJwtToken_IgnoresHeaderJwk`（#878） | — |
| GHSA-8m4g-j4wp-wgcg | `authlib` | high | 空の HMAC 鍵を受け、誰でも同じ署名を作れる | `JWS_HS*`（鍵から作る版・JWK から作る版）は、ハッシュの出力より短い鍵を、作るときに断る（`JwsFactory.RequireAcceptableKeyLength`。#816）。空の鍵・`k` が空の JWK も断る | 守る（測る） | `JoseKeyLengthTests.Hmac_EmptyKeyOrPublicKeyJwk_Throws`（#878）・`Hmac_ShortKey_Throws` | `OTR-REQ-RFC7518-3.2-2`・`OTR-THR-RFC8725-2.1-4` |
| GHSA-c5mf-xmp2-59rc | `authlib` | medium | ID トークンの `nonce_supported` クレームで、`nonce` の照合を止める | `IdToken.Verify` は、トークンのクレームで確かめを止めない（`nonce` は取り出して呼ぶ側が照合する。`nonce_supported` を読む箇所は無い） | 当たらない | — | — |
| GHSA-fch4-3c6x-j4gc | `authlib` | medium | JWT による認可のグラント（RFC 7523）で、アサーションの `aud` が在ることだけを見て、自分に宛てたものかを確かめない | `JwtAssertion.Verify`（期待する `iss`・`aud` を受ける版。#654）は `aud` を照合し、期待する `aud` が空なら `ArgumentException`。照合しない古い版は `[Obsolete]`（警告） | 守る（測る） | `JwtAssertionTests.Rsa_ExpectedIssAud`・`Ecdsa_ExpectedIssAud` | `OTR-REQ-RFC7523-3-1`・`OTR-THR-RFC8725-2.7-3` |
| GHSA-7vr2-2fgp-9w7p | `authlib` | high | 公開鍵の PEM の先頭に 1 バイト足すと、公開鍵を HMAC の鍵にする守り（文字列の前方一致）をすり抜ける | 部品は、鍵の文字列の形で HMAC と非対称を見分けない。どの検証器にするかは呼ぶ側が型で決め、ヘッダの `alg` で替わらない。Framework は HS* を受けない | 守る（測る） | `JwtTokenTests.CmnJwtToken_Verify_UnexpectedAlg`・`JoseKeyLengthTests.Hmac_EmptyKeyOrPublicKeyJwk_Throws`（#878） | `OTR-THR-RFC8725-2.1-1` |
| GHSA-6v38-4h7w-rj9h | `authlib` | critical | JWS JSON Serialization で、`signatures` が空の配列なら、署名を確かめずに通す | JSON Serialization を扱わない（Compact Serialization だけ） | 当たらない | — | — |
| GHSA-gwp4-mcv4-w95j | `jwcrypto` | medium | 署名した JWS の代わりに、検証の公開鍵で暗号化した JWE を受ける（型の自動判定） | `CmnJwtToken.Verify` は、JWE なら、復号した中が JWS で、その署名を確かめたときだけ受ける（Nested JWT）。暗号化だけの JWE は受けない。`jwe` を渡した口は、素の JWS も受けない | 守る（測る） | `JwtTokenTests.CmnJwtToken_Verify_NestedJwt`・`CmnJwtToken_Verify_Malformed` | `OTR-REQ-RFC7519-7.2-1`・`OTR-THR-RFC8725-2.3-1` |
| GHSA-r9jw-mwhq-wp62 | `pyjwt` | high | 公開鍵を HMAC の鍵にする守りが、PKCS#1 の PEM を見落とす | `GHSA-7vr2-2fgp-9w7p` と同じ（鍵の文字列の形で見分けない） | 守る（測る） | `JwtTokenTests.CmnJwtToken_Verify_UnexpectedAlg` | `OTR-THR-RFC8725-2.1-1` |
| GHSA-ffqj-6fqr-9h24 | `pyjwt` | high | 同上を、守りの一覧に無い形の公開鍵で | 同上 | 守る（測る） | `JwtTokenTests.CmnJwtToken_Verify_UnexpectedAlg` | `OTR-THR-RFC8725-2.1-1` |
| GHSA-75c5-xw7c-p5pm | `pyjwt` | low | `iss` を部分の文字列で照合する（`"acb"` を `"_abc_"` に通す） | `iss`・`aud` は、大文字・小文字を区別する完全一致で照合する（`StringComparison.Ordinal`） | 守る（測る） | `JwtRequirementTests.IssAud_PartialMatch_Rejected`（#878）・`IssAud_CaseSensitive` | `OTR-REQ-OIDC-CORE-3.1.3.7-2`・`OTR-THR-RFC8725-2.7-1` |
| GHSA-752w-5fwx-jx9f | `pyjwt` | high | ヘッダの `crit` に、理解できない拡張を挙げた JWS を受ける | `GHSA-9ggr-2464-2j32` と同じ | 守る（測る） | `JoseCritTests.Jws_Crit_Rejected` | `OTR-REQ-RFC7515-4.1.11-1` |
| GHSA-xgmm-8j9v-c9wx | `pyjwt` | high | 対称と非対称の alg を両方許す設定で、公開鍵の JWK を HMAC の鍵にする | HMAC の検証器を JWK から作る版は、`kty` が `oct` の JWK だけを受ける（RSA・EC の JWK は `ArgumentException`）。Framework は HS* を受けない | 守る（測る） | `JoseKeyLengthTests.Hmac_EmptyKeyOrPublicKeyJwk_Throws`（#878） | `OTR-THR-RFC8725-2.1-1` |
| GHSA-jq35-7prp-9v3f | `pyjwt` | medium | 受ける alg の一覧はヘッダの `alg` で照合し、署名は JWK に結び付いた別の alg で確かめる（一覧をすり抜ける） | 検証器は、自分の alg とヘッダの `alg` が同じときだけ確かめる。JWK から検証器を作るときは、ヘッダの `alg` で作る（`kty`・`crv` が合わなければ作らない） | 守る（測る） | `JwsHmacTests.DifferentAlg_False`・`JwsEcdsaParamTests.DifferentAlg_False`・`JwsFactoryTests.IsSameKeyType_RejectsAlgorithmConfusion` | `OTR-REQ-RFC7515-5.2-8` |
| GHSA-9j54-fg26-wv3r | `pyjwt` | high | `k` が空の `oct` の JWK を、空の鍵の確かめを通さずに受ける | `GHSA-8m4g-j4wp-wgcg` と同じ（JWK から作る版も、`k` が空なら断る） | 守る（測る） | `JoseKeyLengthTests.Hmac_EmptyKeyOrPublicKeyJwk_Throws`（#878） | `OTR-REQ-RFC7518-3.2-2` |
| GHSA-hxm8-2xgr-2p9m | `pyjwt` | medium | 署名の部分に base64url でない文字を足しても受ける（同じ署名に別の書き方ができ、トークンの文字列で無効にした JWT を通す） | Compact Serialization の形を確かめ、base64url でない文字・使われないビットが 0 でない書き方を断る（`JWS.IsCompactSerialization`。#814・#886） | 守る（測る） | `JwsCompactSerializationTests.Jws_Malformed_False`・`Jws_NonCanonicalBase64Url_False` | `OTR-REQ-RFC7515-5.2-2` |
| GHSA-ffc3-869f-jxw9 | `pyjwt` | critical | 公開鍵を HMAC の鍵にする守りが、空白・改行を変えた PEM を見落とす | `GHSA-7vr2-2fgp-9w7p` と同じ | 守る（測る） | `JwtTokenTests.CmnJwtToken_Verify_UnexpectedAlg` | `OTR-THR-RFC8725-2.1-1` |
| GHSA-w2cx-738m-mc7w | `pyjwt` | high | JWK Set などの入れ物に入れた公開鍵の JWK を、HMAC の鍵にする | HMAC の検証器を JWK から作る版は、`kty` が `oct` の JWK だけを受ける（JWK Set も `ArgumentException`） | 守る（測る） | `JoseKeyLengthTests.Hmac_EmptyKeyOrPublicKeyJwk_Throws`（#878） | `OTR-THR-RFC8725-2.1-1` |
| GHSA-r6x4-923q-g947 | `pyjwt` | high | 公開鍵の JWK を HMAC の鍵にするのを断る確かめが、前に BOM の付いた JWK を見逃す（`GHSA-xgmm-8j9v-c9wx` の直し漏れ） | 鍵の形を中身から見分けない（HMAC の検証器を JWK から作る版は、JSON として読み、`kty` が `oct` の JWK だけを受ける）。BOM の付いた JWK は JSON として読めず、例外になる。Framework は HS* を受けない | 守る（測る） | `JoseKeyLengthTests.Hmac_EmptyKeyOrPublicKeyJwk_Throws`（#878） | `OTR-THR-RFC8725-2.1-1` |
| GHSA-p4g4-x82p-q773 | `pyjwt` | high | DER の公開鍵を HMAC の鍵にする（文字の目印で見分ける守りをすり抜ける） | `GHSA-7vr2-2fgp-9w7p` と同じ | 守る（測る） | `JwtTokenTests.CmnJwtToken_Verify_UnexpectedAlg` | `OTR-THR-RFC8725-2.1-1` |
| GHSA-gvp8-978c-rx2q | `pyjwt` | medium | 呼ぶ側の確かめ方の設定（辞書）を書き換え、使い回すと、後の呼び出しでクレームの確かめが外れる | 検証の口は、確かめ方を呼び出しごとの引数で受け、渡された値を書き換えない。全体の設定（`CmnJwtToken.ClockSkewSeconds`・`JwsFactory.MatchJwkAlg` など）を、検証の途中で書き換えない | 当たらない | — | — |
| GHSA-x33g-cr3x-6449 | `pyjwt` | medium | OKP の秘密の JWK の `x` と `d` が合わなくても受ける（公開鍵と秘密鍵の取り違え） | OKP（EdDSA）を扱わない | 当たらない | — | — |
| GHSA-pxh4-856f-4h89 | `pyjwt` | high | `k` が空の `oct` の JWK（鍵の組から引いたもの）で HMAC を検証する | `GHSA-9j54-fg26-wv3r` と同じ。鍵の組から共通鍵は選ばない（`JwkSet.SelectJwkForVerify`） | 守る（測る） | `JoseKeyLengthTests.Hmac_EmptyKeyOrPublicKeyJwk_Throws`（#878）・`JwkRequirementTests.SelectJwkForVerify_AmbiguousOrNotUsable` | `OTR-REQ-RFC7518-3.2-2`・`OTR-REQ-RFC7517-4.5-1` |
| GHSA-w799-prg3-cx77 | `python-jose` | critical | HMAC の署名を定数時間で比べない | HMAC の署名は定数時間で比べる（`FixedTimeComparer.AreEqual`。#735） | 守る（測らない） | 比べる時間はテストで測れない（`FixedTimeComparer` で比べることは、コードを読んで確かめた。`FixedTimeComparerTests` は値の比べを測る） | `OTR-REQ-RFC7518-3.2-3`・`OTR-THR-CT-1` |
| GHSA-6c5p-j8vq-pqhj | `python-jose` | critical | OpenSSH の ECDSA の公開鍵などを HMAC の鍵にする | `GHSA-7vr2-2fgp-9w7p` と同じ | 守る（測る） | `JwtTokenTests.CmnJwtToken_Verify_UnexpectedAlg` | `OTR-THR-RFC8725-2.1-1` |
| GHSA-3qf3-8w2g-rqmx | `python-jose` | critical | DER の公開鍵を HMAC の鍵にする（前の直しの漏れ） | `GHSA-7vr2-2fgp-9w7p` と同じ | 守る（測る） | `JwtTokenTests.CmnJwtToken_Verify_UnexpectedAlg` | `OTR-THR-RFC8725-2.1-1` |
| GHSA-c8v6-786g-vjx6 | `json-jwt` | medium | 署名と暗号化の取り違えで、JWE が署名の確かめをすり抜ける | `GHSA-gwp4-mcv4-w95j` と同じ | 守る（測る） | `JwtTokenTests.CmnJwtToken_Verify_NestedJwt` | `OTR-REQ-RFC7519-7.2-1`・`OTR-THR-RFC8725-2.3-1` |
| GHSA-c32j-vqhx-rx3x | `jwt`（RubyGems） | high | 空の HMAC 鍵で検証する（鍵を引く関数が空・`nil` を返したときも） | `GHSA-8m4g-j4wp-wgcg` と同じ。Framework は、鍵を選べなければ断る | 守る（測る） | `JoseKeyLengthTests.Hmac_EmptyKeyOrPublicKeyJwk_Throws`（#878） | `OTR-REQ-RFC7518-3.2-2`・`OTR-THR-RFC8725-2.1-4` |

**2.1 節の集計**：43 件。守る（測る） 37 件（うち、#878 でテストを足して測るようにしたもの 14 件）、守る（測らない） 1 件、当たらない 5 件、当たる 0 件。

### 2.2 JWE

**部品の口**：JWE の復号（`JWE.Decrypt`。型は `JWE_RsaOaepAesGcm*`（RSA-OAEP ＋ A256GCM）と `JWE_Rsa15A128CbcHS256*`（RSA1_5 ＋ A128CBC-HS256））と、それを使う `CmnJwtToken.Verify`。
**PBES2・鍵の包み（`*KW`）・ECDH-ES・`dir` は扱わない。** `zip` は戻さず、在れば断る（#818）。

| advisory | 製品 | 深刻度 | 型 | 部品の同じ口と判定 | 判定 | テスト | 要求・脅威 |
|---|---|---|---|---|---|---|---|
| GHSA-2c7c-3mj9-8fqh | `github.com/go-jose/go-jose` | medium | PBES2 の JWE で、`p2c`（反復の回数）をとても大きくして、復号に資源を使わせる | PBES2 を扱わない（JWE の型は RSA-OAEP ＋ A256GCM と RSA1_5 ＋ A128CBC-HS256 だけで、ヘッダの `alg`・`enc` が型と違えば断る） | 当たらない | — | — |
| GHSA-c5q2-7r4c-mv6g | `github.com/go-jose/go-jose` | medium | 圧縮した平文（`zip`）を、上限なしに展開する（展開の爆弾） | JWE は `zip` が在れば断り、展開しない（`JWE.HasNoZip`。#818） | 守る（測る） | `JweRequirementTests.Zip_Rejected` | `OTR-REQ-RFC7516-4.1.3-1` |
| GHSA-78h2-9frx-2jm8 | `github.com/go-jose/go-jose` | high | 鍵の包み（`*KW`）の JWE で、暗号化した鍵の部分が空だと、復号が落ちる | 鍵の包みを扱わない。RSA の鍵の復号は、暗号化した鍵の部分が空でも例外にせず、乱数の CEK で進めて認証タグで断る（#819） | 守る（測る） | `JweRequirementTests.EmptyEncryptedKey_Rejected`（#878） | `OTR-REQ-RFC7516-11.5-1` |
| GHSA-4w3g-jfj2-cw2q | `github.com/go-jose/go-jose` | medium | CBC-HMAC の復号で、引数の確かめが足りず、空のバッファを読もうとして落ちる | 形を先に確かめ（`JWE.Decrypt` の `JWS.IsCompactSerialization`）、復号の途中の例外は false にまとめる。IV・暗号文・認証タグが空でも、例外にせず断る | 守る（測る） | `JweRequirementTests.EmptyIvCiphertextOrTag_Rejected`（#878）・`Malformed_Rejected` | `OTR-REQ-RFC7516-5.2-1` |
| GHSA-86r9-39j9-99wp | `github.com/square/go-jose` | critical | ECDH-ES で、相手の公開鍵が受け手の曲線の上にあるかを確かめない（無効な曲線の攻撃で秘密鍵が漏れる） | ECDH-ES を扱わない | 当たらない | — | `OTR-THR-RFC8725-2.5-1` |
| GHSA-3fx4-7f69-5mmg | `github.com/square/go-jose` | high | 32 ビットの環境で、CBC-HMAC の長さの計算の整数があふれ、認証タグの確かめをすり抜ける | AES-CBC-HMAC の部品（`AeadAesCbc.ComputeAL`）は、AL（AAD のビット数）を 64 ビットの符号なしの整数で計算し、8 オクテットすべてをビッグ エンディアンで書く（RFC 7518 5.2.2.1）。ビット数が 64 ビットに収まらない長さ（2^61 バイト以上）は例外で断る。#887 で直した（2026-12-31 までは `int` で計算し、AAD が 2^28 バイト（256 MiB）以上だとあふれた。偽るには、AAD の長さが 2^29 バイトの倍数だけ違い、ずらした分を ASCII の AAD と選べない IV・暗号文に一致させる必要があり、現実には成り立たないと見て、弱点としては扱わなかった。施主の判断） | 守る（測る） | `AeadAesCbcTests.AL_Rfc7516AppendixB3`・`AL_LargeAad_64BitBigEndian`・`AL_OutOfRange_Throws` | `OTR-REQ-RFC7518-5.2.2.1-2`（#887） |
| GHSA-jfmq-4g4m-99rh | `com.nimbusds:nimbus-jose-jwt` | low | CBC-HMAC で、HMAC の誤りを見つけた後も処理を進め、詰め物の誤りが外から見える（詰め物の誤りで暗号文を解かれる） | 認証タグを定数時間で先に確かめ、合わなければ復号しない（`AeadAesCbc.Decrypt`。#735）。詰め物を崩した暗号文も、認証タグで断る | 守る（測らない） | 認証タグを先に確かめる順序は、テストで測れない（コードを読んで確かめた。結果が同じことは `JweRequirementTests.CbcHmac_PaddingBroken_Rejected`（#878）が測る） | `OTR-REQ-RFC7516-5.2-16`・`OTR-THR-CT-3` |
| GHSA-2qp9-wg27-9pcv | `com.nimbusds:nimbus-jose-jwt` | high | バイトからビットに直すときに、あふれを確かめず、AAD と暗号文の境目をずらして、同じ HMAC で別の平文を作る | AES-CBC-HMAC の部品（`AeadAesCbc.ComputeAL`）は、AL（AAD のビット数）を 64 ビットの符号なしの整数で計算し、8 オクテットすべてをビッグ エンディアンで書く（RFC 7518 5.2.2.1）。ビット数が 64 ビットに収まらない長さ（2^61 バイト以上）は例外で断る。#887 で直した（2026-12-31 までは `int` で計算し、AAD が 2^28 バイト（256 MiB）以上だとあふれた。偽るには、AAD の長さが 2^29 バイトの倍数だけ違い、ずらした分を ASCII の AAD と選べない IV・暗号文に一致させる必要があり、現実には成り立たないと見て、弱点としては扱わなかった。施主の判断） | 守る（測る） | `AeadAesCbcTests.AL_Rfc7516AppendixB3`・`AL_LargeAad_64BitBigEndian`・`AL_OutOfRange_Throws` | `OTR-REQ-RFC7518-5.2.2.1-2`（#887） |
| GHSA-jgvc-jfgh-rjvv | `org.bitbucket.b_c:jose4j` | medium | RSA1_5 の鍵の復号の誤りが外から見え、選んだ暗号文の攻撃で、同じ鍵の RSA1_5・RSA-OAEP の暗号文を解かれる | 鍵の復号の誤り（RSA1_5 の詰め物の誤りなど）は、その場で断らず、乱数の CEK で進めて認証タグで断る（RFC 7516 11.5。#819）。Framework は、設定の秘密鍵を 1 つの alg（`CmnJwtToken.DecryptionAlg`。既定 RSA-OAEP）でだけ使う（#819） | 守る（測る） | `JweRequirementTests.DecryptKeyError_ProceedsWithRandomCek`・`EncryptedKeyErrors_SameResult` | `OTR-REQ-RFC7516-11.5-1`・`OTR-THR-RFC8725-3.2-1`・`OTR-THR-RFC8725-2.1-3` |
| GHSA-7g24-qg88-p43q | `org.bitbucket.b_c:jose4j` | high | PBES2 の反復の回数（`p2c`）を、1000 以下の少ない値にできる | PBES2 を扱わない | 当たらない | — | — |
| GHSA-6qvw-249j-h44c | `org.bitbucket.b_c:jose4j` | medium | PBES2 の `p2c` を大きくして、復号に CPU を使わせる | PBES2 を扱わない | 当たらない | — | — |
| GHSA-3677-xxcr-wjqv | `org.bitbucket.b_c:jose4j` | high | 圧縮率のとても高い `zip` の JWE で、展開にメモリと時間を使わせる | JWE は `zip` が在れば断り、展開しない（`JWE.HasNoZip`。#818） | 守る（測る） | `JweRequirementTests.Zip_Rejected` | `OTR-REQ-RFC7516-4.1.3-1` |
| GHSA-58f5-hfqc-jgch | `jose`（npm） | medium | CBC-HMAC で、認証タグと復号の両方を行い、詰め物の誤りにかかる時間の差から暗号文を解かれる | 認証タグが合わなければ復号しないので、詰め物を確かめる時間の差は生まれない（`AeadAesCbc.Decrypt`）。認証タグは定数時間で比べる（#735） | 守る（測らない） | 時間はテストで測れない（タグが合わなければ復号しないことは、コードを読んで確かめた。結果が同じことは `JweRequirementTests.CbcHmac_PaddingBroken_Rejected`（#878）が測る） | `OTR-THR-CT-3` |
| GHSA-jv3g-j58f-9mq9 | `jose`（npm） | medium | PBES2 の `p2c` を大きくして、復号に資源を使わせる | PBES2 を扱わない | 当たらない | — | — |
| GHSA-hhhv-q57g-882q | `jose`（npm） | medium | 圧縮率のとても高い `zip` の JWE で、資源を使わせる（JWE の長さの上限では防げない） | JWE は `zip` が在れば断り、展開しない（`JWE.HasNoZip`。#818） | 守る（測る） | `JweRequirementTests.Zip_Rejected` | `OTR-REQ-RFC7516-4.1.3-1` |
| GHSA-rvj9-8cvx-3vq9 | `node-jose` | medium | ECDH-ES の無効な曲線の攻撃で、秘密鍵を割り出される | ECDH-ES を扱わない | 当たらない | — | `OTR-THR-RFC8725-2.5-1` |
| GHSA-g7f3-828f-7h7m | `authlib` | medium | `zip=DEF` の JWE を、上限なしに展開する | JWE は `zip` が在れば断り、展開しない（`JWE.HasNoZip`。#818） | 守る（測る） | `JweRequirementTests.Zip_Rejected` | `OTR-REQ-RFC7516-4.1.3-1` |
| GHSA-7432-952r-cw78 | `authlib` | high | RSA1_5 を既定で受け、下の暗号の部品が返す乱数を例外に変えて、詰め物の誤りを外に見せる（Bleichenbacher の攻撃） | .NET の RSA は詰め物の誤りで例外を投げるが、部品はその例外で断らず、乱数の CEK で進めて認証タグで断る（#819）。Framework は、設定の秘密鍵を既定では RSA-OAEP でだけ使う | 守る（測る） | `JweRequirementTests.DecryptKeyError_ProceedsWithRandomCek`・`EncryptedKeyErrors_SameResult` | `OTR-REQ-RFC7516-11.5-1`・`OTR-THR-RFC8725-3.2-1` |
| GHSA-wg33-x934-3ghh | `jwcrypto` | medium | RSA1_5 で、詰め物の誤りを乱数で隠さない（Million Message Attack） | `GHSA-7432-952r-cw78` と同じ（乱数の CEK で進める） | 守る（測る） | `JweRequirementTests.DecryptKeyError_ProceedsWithRandomCek` | `OTR-REQ-RFC7516-11.5-1`・`OTR-THR-RFC8725-3.2-1` |
| GHSA-cw2r-4p82-qv79 | `jwcrypto` | medium | PBES2 の `p2c` に上限が無く、復号に資源を使わせる | PBES2 を扱わない | 当たらない | — | — |
| GHSA-fjrm-76x2-c4q4 | `jwcrypto` | medium | `zip` の展開の大きさを抑えず、入力の大きさの上限だけでは防げない | JWE は `zip` が在れば断り、展開しない（`JWE.HasNoZip`。#818） | 守る（測る） | `JweRequirementTests.Zip_Rejected` | `OTR-REQ-RFC7516-4.1.3-1` |
| GHSA-cjwg-qfpm-7377 | `python-jose` | medium | 圧縮率のとても高い `zip` の JWE で、資源を使わせる（JWT の爆弾） | JWE は `zip` が在れば断り、展開しない（`JWE.HasNoZip`。#818） | 守る（測る） | `JweRequirementTests.Zip_Rejected` | `OTR-REQ-RFC7516-4.1.3-1` |
| GHSA-mj4x-wcxf-hm8x | `json-jwt` | medium | AES-GCM の JWE で、認証タグを正しく確かめず、タグを偽れる | GCM の認証タグは 128 ビットで確かめる（BouncyCastle の `GcmBlockCipher` に 128 ビットを渡す。`AeadAesGcm`）。タグを変えたもの・12 オクテットに切ったものも断る | 守る（測る） | `JweRequirementTests.Tampered_Rejected` | `OTR-REQ-RFC7516-5.2-16` |
| GHSA-cff7-6h4q-q5pj | `json-jwt` | high | JWE の文字列を分けるときに、部分の数を確かめない | 区切りがちょうど 4 つ（5 つの部分）でなければ断る（`JWS.IsCompactSerialization`。#818） | 守る（測る） | `JweRequirementTests.Malformed_Rejected` | `OTR-REQ-RFC7516-5.2-1` |

**2.2 節の集計**：24 件。守る（測る） 15 件（うち、#878 でテストを足して測るようにしたもの 3 件、#887 で直したもの 2 件）、守る（測らない） 2 件、当たらない 7 件、当たる 0 件。

### 2.3 読み込みの DoS・鍵の取得・OAuth の型

**部品の口**：トークンの形と JSON の読み込み（`JWS.IsCompactSerialization`・`JwtReader`・Newtonsoft.Json）、鍵の取得（`RemoteJwkSetStore`・`OAuth2AndOIDCClient.GetStringAsync`・`SAML2Metadata`）、URL の確かめ（`UriOperator.IsHttpsOrLoopback`）。
**部品は OAuth2 / OIDC のクライアント（RP）の口だけを持ち、認可サーバの口を持たない。** 認可サーバの型（`redirect_uri`・`request_uri`・scope・登録の管理）は当たらない。
**トークンの大きさに上限を持たない。** 入力の大きさに比例する資源は、要求の大きさの上限（Kestrel・IIS）が抑える（施主の判断。#878）。

| advisory | 製品 | 深刻度 | 型 | 部品の同じ口と判定 | 判定 | テスト | 要求・脅威 |
|---|---|---|---|---|---|---|---|
| GHSA-c6gw-w398-hv78 | `github.com/go-jose/go-jose` | medium | `.` をとても多く並べた文字列を、数を確かめる前に分けて、区切りの数に比例するメモリを使う | 部品も、区切りの数を数えずに `Split('.')` する（`JWS.IsCompactSerialization`・`CmnJwtToken.Verify` など）。使うメモリは入力の大きさに比例する（`.` を 100 万個並べた約 2 MB の文字列で、約 16 MB）。部品はトークンの大きさに上限を持たず、要求の大きさの上限（Kestrel・IIS。`Authorization` のヘッダは既定 32 KB）が抑える。入力に比例する以上には増えないので、直さない（施主の判断） | 当たる（受け入れた） | — | #878 |
| GHSA-mgcc-cww5-fp2q | `github.com/go-jose/go-jose` | high | JWK の RSA の鍵の値（法・素数）の大きさを確かめずに確かめの計算に渡し、CPU を使わせる | JWK の RSA の鍵は、法の長さが 2048 ビット以上か（#749）と ROCA（#885）を見て、.NET の RSA に読み込む。法が 16384 ビットより長い鍵は、.NET の RSA が読み込みで断り、検証器を作らない（null）。秘密鍵の素数を確かめる計算はしない | 守る（測る） | `JoseKeyLengthTests.Rsa_HugeModulusJwk_NotUsable`（#878） | `OTR-REQ-RFC7518-3.3-2` |
| GHSA-vvm8-gf78-28g4 | `github.com/go-jose/go-jose` | medium | 入れ子のとても深い JSON で、読み手の再帰が落ちる | JSON の読み手（Newtonsoft.Json 13.0.4）は、既定で深さ 64 を超えると例外を投げる（再帰で落ちない）。署名を確かめる前に読むヘッダは、その例外を false にまとめる | 守る（測る） | `JwtRequirementTests.DeeplyNestedJson_Rejected`（#878） | — |
| GHSA-mh63-6h87-95cp | `github.com/golang-jwt/jwt` | high | ヘッダを読むときに、`.` の数を確かめる前に分けて、大きなメモリを使う | `GHSA-c6gw-w398-hv78` と同じ（入力に比例するだけで、要求の大きさの上限が抑える。直さない（施主の判断）） | 当たる（受け入れた） | — | #878 |
| GHSA-gvpg-vgmx-xg6w | `com.nimbusds:nimbus-jose-jwt` | high | PBES2 の JWE の `p2c` をとても大きくして、復号に資源を使わせる | PBES2 を扱わない | 当たらない | — | — |
| GHSA-xwmg-2g98-w7v9 | `com.nimbusds:nimbus-jose-jwt` | medium | 入れ子のとても深い JSON で、読み手が落ちる | `GHSA-vvm8-gf78-28g4` と同じ（深さ 64 で読むのをやめる） | 守る（測る） | `JwtRequirementTests.DeeplyNestedJson_Rejected`（#878） | — |
| GHSA-5h4j-qrvg-9xhw | `node-jose` | high | 自前の楕円曲線の計算の誤りで、処理が止まらなくなる | 楕円曲線の計算は .NET（Windows の CNG・Linux の OpenSSL）に任せ、自前で計算しない | 当たらない | — | — |
| GHSA-pq5p-34cr-23v9 | `authlib` | high | 何百 MB のヘッダ・署名の部分を、断る前に base64url から戻して読む | 部品も、部分の大きさに上限を持たず、署名を確かめる前にヘッダを戻して読む。`GHSA-c6gw-w398-hv78` と同じく、入力に比例するだけで、要求の大きさの上限が抑える。直さない（施主の判断） | 当たる（受け入れた） | — | #878 |
| GHSA-fg6f-75jq-6523 | `authlib` | medium | キャッシュに置いた `state` を、始めた利用者のセッションに結び付けずに使い、ログインの CSRF でアカウントを乗っ取られる | 部品は `state` を保存しない（照合する値は、呼び出し側が渡す）。サンプルの置き場所は #738 で見た | 当たらない | — | — |
| GHSA-jj8c-mmj3-mmgv | `authlib` | medium | キャッシュを使うときの、`state` の CSRF（`GHSA-fg6f-75jq-6523` の別の口） | `GHSA-fg6f-75jq-6523` と同じ（部品は `state` を保存しない） | 当たらない | — | — |
| GHSA-r95x-qfjj-fjj2 | `authlib` | medium | OIDC の implicit・hybrid の認可サーバで、`redirect_uri` を確かめずにリダイレクトする | 部品は認可サーバの口を持たない（クライアントの口だけ） | 当たらない | — | — |
| GHSA-w8p2-r796-3vmq | `authlib` | medium | 認可サーバが、扱わない `response_type` のエラーを、確かめていない `redirect_uri` へ返す | 部品は認可サーバの口を持たない | 当たらない | — | — |
| GHSA-x4rv-c3wx-4cr8 | `authlib` | medium | 認可サーバが、JAR の `request_uri` を確かめずに取りに行く（SSRF） | 部品は認可サーバの口を持たず、`request_uri` を取りに行かない（PAR の応答の `request_uri` を受けて送るだけ） | 当たらない | — | — |
| GHSA-q686-2qmg-hqc7 | `authlib` | medium | 認可サーバの implicit で、許した scope でなく要求の scope を見て ID トークンを出す | 部品は認可サーバの口を持たない | 当たらない | — | — |
| GHSA-jj7h-c3hg-m23x | `authlib` | low | ループバックの http を許す確かめを、ユーザ情報（`http://localhost:80@evil.example/`）ですり抜ける | URL を `Uri` で読み、ホストがループバックのときだけ http を許す（`UriOperator.IsHttpsOrLoopback`。#806）。ユーザ情報にループバックの名前を書いても、ホストは `@` の後なので断る | 守る（測る） | `UriOperatorTests.IsHttpsOrLoopback_UserInfoIsNotHost`（#878） | — |
| GHSA-c73q-w75p-j82v | `authlib` | high | 動的なクライアント登録の管理（RFC 7592）の例で、登録のアクセス トークンをクライアントに結び付けない | 部品は登録の口（認可サーバ）を持たない（クライアントとして登録を要求するだけ） | 当たらない | — | — |
| GHSA-j857-7rvv-vj97 | `jwcrypto` | medium | 圧縮率のとても高い `zip` の JWE で、資源を使わせる（JWT の爆弾） | JWE は `zip` が在れば断り、展開しない（`JWE.HasNoZip`。#818） | 守る（測る） | `JweRequirementTests.Zip_Rejected` | `OTR-REQ-RFC7516-4.1.3-1` |
| GHSA-w7vc-732c-9m39 | `pyjwt` | medium | `b64=false` の切り離した JWS で、使わない部分の base64url を上限なしに戻す | `b64` を扱わない（`crit` に挙げれば、理解できない拡張として断る。`JWS.HasUnderstoodCritOrNone`。#813） | 当たらない | — | `OTR-REQ-RFC7515-4.1.11-1` |
| GHSA-993g-76c3-p5m4 | `pyjwt` | medium | JWK Set を取りに行く URL の scheme を限らず、`file://`・`ftp://`・`data:` から鍵を読ませる | https（かループバックの http）でなければ取りに行かない（`IsAllowedEndpoint`・`RemoteJwkSetStore.IsUsableKeySource`。#811） | 守る（測る） | `RemoteJwkSetStoreTests.GetJwk_RequiresHttps` | — |
| GHSA-fhv5-28vv-h8m8 | `pyjwt` | low | 攻撃者が選ぶ `kid` のたびに、JWK Set を取りに行く | 知らない `kid` での取り直しは、URL と HttpClient の組ごとに下限（`RemoteJwkSetStore.MinRefetchInterval`。既定 1 分）に 1 回まで。取得中の要求はまとめる（#718） | 守る（測る） | `RemoteJwkSetStoreTests.GetJwkAsync_CachesByUrl`・`GetJwkAsync_Concurrent_FetchesOnce` | — |
| GHSA-8wjv-2p76-3863 | `pyjwt` | medium | 入れ子のとても深いヘッダで、読み手の再帰が落ちる | `GHSA-vvm8-gf78-28g4` と同じ（深さ 64 で読むのをやめ、false にまとめる） | 守る（測る） | `JwtRequirementTests.DeeplyNestedJson_Rejected`（#878） | — |
| GHSA-9v7f-9g4p-ffgj | `pyjwt` | high | JWK Set を取りに行くとき、リダイレクトを辿る | 取得の共通の場所（`OAuth2AndOIDCClient.GetStringAsync`）は、HttpClient がリダイレクトを辿った応答（応答の `RequestMessage.RequestUri` が送った URL と違う）を、本文を読まずに空文字にする（jwks_uri・discovery・SAML2 のメタデータ。同じホストの中の転送も断る。2xx でない応答も空文字）。#888 で直した（2026-12-31 までは、送る前の URL だけを確かめ、辿った先を確かめなかった。施主の判断で、公開の Issue にして直した） | 守る（測る） | `FetchRedirectTests.Redirected_Empty`・`Loopback_Redirected_Empty`・`NonSuccess_Empty`・`RemoteJwkSetStore_Redirected_Null`・`SAML2Metadata_Redirected_Null` | `OTR-REQ-OIDCDISC-7.1-2`（#888） |
| GHSA-2gx3-rcp4-g85q | `pyjwt` | medium | 知らない `kid` での取り直しに、下限が無い（`GHSA-fhv5-28vv-h8m8` の直し漏れ） | `GHSA-fhv5-28vv-h8m8` と同じ（取り直しの下限。失敗した取得も下限に数える） | 守る（測る） | `RemoteJwkSetStoreTests.GetJwkAsync_CachesByUrl`・`GetJwkAsync_Concurrent_FailedFetchDoesNotStall` | — |
| GHSA-w6j9-cwv2-h6wq | `pyjwt` | medium | JWK Set の中の壊れた RSA の JWK 1 本で、鍵の組の全体を読めなくなる | 鍵の組は鍵ごとに扱う。オブジェクトでない要素は飛ばし、壊れた鍵からは検証器を作らない（null）。ほかの鍵は選べて使える | 守る（測る） | `JwkRequirementTests.SelectJwkForVerify_MalformedNeighbor`（#878）・`RemoteJwkSetStoreTests.PickJwksFromCache_MalformedJwkSet` | `OTR-REQ-RFC7517-4.5-1` |
| GHSA-42vr-xj54-vc7v | `pyjwt` | medium | 署名を確かめる前に読むペイロードの、入れ子のとても深い JSON で、読み手が落ちる | 署名を確かめる前にペイロードを読むのは、組の一覧で確かめる `AccessToken.Verify`（`iss` で組を選ぶ。#855）だけで、読めなければ組を選ばず `InvalidIssuer` にする（鍵も取りに行かない） | 守る（測る） | `AccessTokenTrustedIssuersTests.DeeplyNestedPayload_InvalidIssuer`（#878） | — |
| GHSA-jwrc-g2q2-pq5p | `pyjwt` | medium | PEM の形かを見る正規表現が、入力の長さの 2 乗の時間をかける（ReDoS） | JOSE の部品は、鍵の形を正規表現で見分けない（鍵の形は、呼ぶ口で決まる）。認証の部品の正規表現は、SAML2 のメタデータの `cacheDuration` を読むもの 1 つで、先頭で固定する（#766 の観点） | 当たらない | — | — |

**2.3 節の集計**：26 件。守る（測る） 12 件（うち、#878 でテストを足して測るようにしたもの 7 件、#888 で直したもの 1 件）、当たらない 11 件、当たる 0 件、当たる（受け入れた） 3 件。

## 3. .NET の JWT・OIDC の部品

**.NET の部品（`Microsoft.IdentityModel.*`・`Microsoft.AspNetCore.Authentication.JwtBearer`）の advisory を、Open棟梁 の部品の同じ口に当てる。**
Open棟梁 の JOSE・JWT の部品は、これらの部品を使わない（自前の実装）。依存パッケージとしての版は、`CheckVulnerability.ps1` が見る（#610）。

| advisory | 製品 | 深刻度 | 型 | 部品の同じ口と判定 | 判定 | テスト | 要求・脅威 |
|---|---|---|---|---|---|---|---|
| GHSA-q7cg-43mg-qp69 | `Microsoft.AspNetCore.Authentication.JwtBearer` | medium | 読めない JWT を、ログに書く（CVE-2021-34532） | 認証・JOSE の部品は、トークンをログ（`LogIF`）・例外のメッセージに書かない（コードを読んで確かめた。取得の失敗は `Debug.WriteLine` に例外だけを書く） | 守る（測らない） | ログに書かないことは、テストで測っていない | — |
| GHSA-59j7-ghrg-fj52 | `Microsoft.IdentityModel.JsonWebTokens`・`System.IdentityModel.Tokens.Jwt` | medium | 圧縮した JWE を上限なしに展開し、メモリを使わせる（CVE-2024-21319） | JWE は `zip` が在れば断り、展開しない（`JWE.HasNoZip`。#818） | 守る（測る） | `JweRequirementTests.Zip_Rejected` | `OTR-REQ-RFC7516-4.1.3-1` |

**3 節の集計**：2 件。守る（測る） 1 件、守る（測らない） 1 件。

## 4. SAML の実装

**検索したパッケージ**（49 件。重ねを除いた後。検索は 2027-01-01）：
NuGet の `Sustainsys.Saml2` 3 件・`Kentor.AuthServices`（`Sustainsys.Saml2` の前の名前）1 件（`Sustainsys.Saml2` と重なる）、RubyGems の `ruby-saml` 10 件、
Composer の `robrichards/xmlseclibs` 4 件・`onelogin/php-saml` 3 件、npm の `@node-saml/node-saml` 4 件・`passport-saml` 3 件・`samlify` 3 件・`xml-crypto` 4 件（系統の間で重なりがある）、
PyPI の `pysaml2` 7 件、Go の `github.com/russellhaering/goxmldsig` 6 件・`github.com/crewjam/saml` 4 件。`ITfoxtec.Identity.Saml2`（NuGet）・`python3-saml`（PyPI）は 0 件。
汎用認証サイトの `ANALYSIS-IdP.cve.md` の 2 節（MultiPurposeAuthSite#597）は、汎用認証サイトの口に当てたもので、本節は部品の口に独立に当てた（テストも部品の NUnit で測る）。

**部品の口**：SP の役の応答の検証（`SAML2Client.VerifyResponseWithReason`・`VerifyResponse`）、IdP の役の要求の検証（`SAML2Client.VerifyRequest`）、
その下の Binding の検証（`SAML2Bindings.VerifyPost`・`VerifyRedirect`・`DecodeRedirect`）と構造の確かめ（`SAML2Bindings.VerifyByXPath`）、メタデータ（`SAML2Metadata`）、XML 署名（`Public.Security` の `SignedXml2`）。
**XML は、.NET の `XmlDocument` だけで読む**（DTD を処理しない `XmlLib.LoadXmlWithoutDtd`。#770）。署名の検証（`SignedXml2.Verify`）と、値を読む文書は、同じ文字列を同じ読み方で読み、書き出し直さない。
**署名は .NET の `SignedXml` で確かめ、正規化も .NET が行う**（libxml2 を使わない）。鍵は呼び出し側が渡した RSA で、文書の中の鍵（`KeyInfo`）は使わない。
**暗号化した Assertion（`EncryptedAssertion`）・SAML のログアウト（Single Logout）・ECP・Artifact の Binding は、部品に無い**（コードを grep して確かめた）。

### 4.1 署名の検証の型

| advisory | 製品 | 深刻度 | 型 | 部品の同じ口と判定 | 判定 | テスト | 要求・脅威 |
|---|---|---|---|---|---|---|---|
| GHSA-m837-g268-mmv7 | `@node-saml/node-saml` | critical | 署名を確かめていない元の文書から Assertion を読む（署名を確かめた部分と、値を読む部分が分かれる） | 署名の対象は、ID が文書の中でただ 1 つの要素で、署名はその直下に在り、参照はその ID だけを指す（`SignedXml2.Verify`）。値は、署名を確かめた Response（無ければ Assertion）の決まった位置から読み、Assertion だけを署名した応答では、署名していない Response の値を照合に使わない（`SAML2Client.VerifyResponseWithReason`。#769） | 守る（測る） | `SAML2AttackTests.Wrapping_EvilAssertionInResponse_Rejected`・`AssertionOnlySigned_EditUnsignedResponse_Rejected` | `OTR-REQ-SAML-CORE-5.4.2-1`・`OTR-THR-XMLATK-1` |
| GHSA-4mxg-3p6v-xgq3 | `passport-saml` | critical | GHSA-m837-g268-mmv7 と同じ型（先の修正とは別の経路） | GHSA-m837-g268-mmv7 と同じ | 守る（測る） | GHSA-m837-g268-mmv7 と同じ | `OTR-REQ-SAML-CORE-5.4.2-1`・`OTR-THR-XMLATK-1` |
| GHSA-j2jp-wvqg-wc2g | `github.com/crewjam/saml` | critical | Assertion が複数ある応答で、署名を確かめたものと別の Assertion を使う | 構造の確かめ（`SAML2Bindings.VerifyByXPath`）が、Response の直下の Assertion をちょうど 1 つに限る。値はその位置から読む | 守る（測る） | `SAML2AttackTests.Wrapping_EvilAssertionInResponse_Rejected`・`AssertionOnlySigned_EvilAssertionInExtensions_SignedValues` | `OTR-THR-XMLATK-1` |
| GHSA-4hq8-gmxx-h6w9 | `github.com/crewjam/saml` | critical | Go の `encoding/xml` が、読んで書き出すと名前空間・指令の形を変える（往復で構造が変わり、署名した文書の一部を偽れる） | XML を書き出し直して読み直すことをしない。署名の検証と値の読み出しを、同じ .NET の `XmlDocument` の読み方で行う | 当たらない | — | — |
| GHSA-m9hp-7r99-94h5 | `github.com/russellhaering/goxmldsig`（dex） | critical | goxmldsig の署名の検証の越え方（GHSA-q547-gmf8-8jr7）と、`encoding/xml` の往復の不安定さ（GHSA-4hq8-gmxx-h6w9 と同じ） | 越え方の型は GHSA-q547-gmf8-8jr7 で当てる。往復の不安定さは GHSA-4hq8-gmxx-h6w9 と同じ（Go 固有） | 当たらない | — | — |
| GHSA-rrfw-hg9m-j47h | `github.com/crewjam/saml`（goxmldsig を使う） | critical | 依存の goxmldsig の署名の検証の越え方（GHSA-q547-gmf8-8jr7） | GHSA-q547-gmf8-8jr7 と同じ | 守る（測る） | GHSA-q547-gmf8-8jr7 と同じ | `OTR-THR-XMLATK-1` |
| GHSA-q547-gmf8-8jr7 | `github.com/russellhaering/goxmldsig` | medium | 作った XML で、署名の検証を越え、書き換えた文書を署名したものとして通す（型の詳細は advisory に無い） | 署名の検証の越え方の型（付け替え・同じ ID の要素・参照の取り違え・ほかの鍵）を、部品の口で測る | 守る（測る） | `SignedXml2Tests.SignatureWrapping_WrongReference_False`・`SignatureWrapping_DuplicateId_False`・`Tampered_OrOtherKey_False`、`SAML2AttackTests.Wrapping_*` | `OTR-REQ-SAML-CORE-5.4.2-1`・`OTR-THR-XMLATK-1` |
| GHSA-479m-364c-43vc | `github.com/russellhaering/goxmldsig` | high | SignedInfo の参照を回すループで、最後の参照を使う（同じ ID を指す参照が複数あると、確かめた参照と使う参照が分かれる） | 参照がちょうど 1 つの署名だけを受ける（`SignedXml2.Verify`。SAML Core 5.4.2） | 守る（測る） | `SignedXml2Tests.TwoReferences_False`（#879） | `OTR-REQ-SAML-CORE-5.4.2-1` |
| GHSA-5j8p-438x-rgg5 | `onelogin/php-saml` | critical | 依存の xmlseclibs の正規化（libxml2）の誤り（GHSA-c4cc-x928-vjw9）で、署名の付け替えができる | .NET の `SignedXml` で正規化し、libxml2 を使わない | 当たらない | — | — |
| GHSA-c4cc-x928-vjw9 | `robrichards/xmlseclibs` | medium | 正規化（libxml2）が、読めない入力で空の文字列を返し、空の文字列のダイジェストで署名が合う（一度作った署名を使い回せる） | GHSA-5j8p-438x-rgg5 と同じ。正規化の例外は、検証の失敗にする（`SignedXml2.Verify`） | 当たらない | — | — |
| GHSA-x4h9-gwv3-r4m4 | `ruby-saml` | critical | GHSA-c4cc-x928-vjw9 と同じ型（Nokogiri が使う libxml2） | GHSA-5j8p-438x-rgg5 と同じ | 当たらない | — | — |
| GHSA-g48f-pgwh-wwxx | `onelogin/php-saml` | medium | 署名の付け替え（XML Signature Wrapping） | GHSA-m837-g268-mmv7 と同じ | 守る（測る） | `SAML2AttackTests.Wrapping_*` | `OTR-REQ-SAML-CORE-5.4.2-1`・`OTR-THR-XMLATK-1` |
| GHSA-m974-647v-whv7 | `passport-saml` | high | 根の要素が 2 つある文字列で、署名を確かめる根と、値を読む根が分かれる | 根の要素が 2 つある文字列は、.NET の `XmlDocument` が整形式でないとして読まない（`SignedXml2.Verify` は false、`SAML2Client` は読めない応答） | 守る（測る） | `SignedXml2Tests.TwoRoots_False`（#879） | — |
| GHSA-5379-r78w-42h2 | `passport-saml` | medium | 署名した要素の参照に、上限なしに変換（Transform）を付けられる（変換の処理で資源を使わせる。DoS） | .NET の `SignedXml` は、参照の変換を実行する（ダイジェストを計算する）前に SignedInfo の署名を確かめる。変換を足すと SignedInfo が変わるので、鍵を持たない者の文書は、変換を実行する前に断られる（変換のオブジェクトを作るのは署名を確かめる前で、かかる時間は変換の数に比例する）。変換は .NET の既定の許可リストに限る（XSLT・XPath の変換は受けない） | 守る（測る） | `SignedXml2Tests.ManyTransforms_False`（#879。変換を 5,000 個足した参照。`[Observation]`） | `OTR-THR-XMLATK-2` |
| GHSA-924m-4pmx-c67h | `pysaml2` | critical | Python の最適化（`-O`）で `assert` の確かめが消え、どのパスワードも通る | Python 固有（.NET に当たる仕組みが無い。部品の確かめは `Debug.Assert` に頼らない） | 当たらない | — | — |
| GHSA-qf7v-8hj3-4xw7 | `pysaml2` | high | 署名が enveloped か（署名した要素の中に在るか）を確かめず、署名と署名した要素を別の場所に置ける | 署名は、署名の対象の直下の、XML 署名の名前空間の `Signature` 要素だけを見る。参照は対象の ID を指す（`SignedXml2.Verify`） | 守る（測る） | `SAML2AttackTests.Wrapping_MoveSignedAssertionToExtensions_Rejected`・`Wrapping_MoveSignedAssertionToSignatureObject_Rejected`、`SignedXml2Tests.SignatureWrapping_WrongReference_False` | `OTR-REQ-SAML-CORE-5.4.2-1`・`OTR-THR-XMLATK-1` |
| GHSA-5p3x-r448-pc62 | `pysaml2` | medium | 文書の中の鍵（`KeyInfo`）を、どれでも受けて署名を確かめる | 署名は、呼び出し側が渡した RSA の鍵で確かめ（`SignedXml.CheckSignature(AsymmetricAlgorithm)`）、`KeyInfo` は使わない | 守る（測る） | `SignedXml2Tests.KeyInfoOfAttacker_False`（#879） | — |
| GHSA-f4g9-h89h-jgv9 | `pysaml2` | medium | スキーマで確かめず、壊した要素の中の署名で検証が通る（最初に見つけた署名だけを確かめる） | 構造の確かめ（`SAML2Bindings.VerifyByXPath`）が要素の数と位置を確かめ、署名は署名の対象の直下のものだけを見る | 守る（測る） | `SAML2AttackTests.Wrapping_*`・`SAML2AttackTests.VerifyByXPath_ResponseIssuerCount` | `OTR-THR-XMLATK-1` |
| GHSA-2g98-f9jv-w8c5 | `robrichards/xmlseclibs` | high | 外から来た値を、確かめずに XPath の式に入れる（XPath の挿し込み） | SAML の部品の XPath は定数（`SAML2Const`）。署名の対象は、XPath でなく ID 属性の値を比べて探す（`XmlLib.GetElementsById`）。名前を XPath に使う口（`XmlLib.GetXmlNodeById`・`GetXmlNodeByName`）は、名前として妥当なときだけ使う（`XmlLib.IsSafeNodeName`） | 守る（測る） | `XmlLibTests.GetXmlNodeByName` | — |
| GHSA-r364-2pj4-pf7f | `ruby-saml` | critical | GHSA-2g98-f9jv-w8c5 と同じ型（XPath の挿し込み） | GHSA-2g98-f9jv-w8c5 と同じ | 守る（測る） | `XmlLibTests.GetXmlNodeByName` | — |
| GHSA-pqm6-cgwr-x6pf | `robrichards/xmlseclibs` | high | 署名の検証の誤り（型の詳細は advisory に無い） | GHSA-q547-gmf8-8jr7 と同じ | 守る（測る） | GHSA-q547-gmf8-8jr7 と同じ | `OTR-THR-XMLATK-1` |
| GHSA-4vc4-m8qh-g8jm | `ruby-saml` | critical | 2 つの XML の解析器（REXML・Nokogiri）が、DOCTYPE を違えて読む（解析器の差で、署名の付け替えができる） | XML は .NET の `XmlDocument` だけで読む。DTD を含む XML は、署名が正しくても断る（#770） | 当たらない | `SAML2XmlParsingTests.Doctype_SignedResponse_Rejected`（DTD を含む応答を断る） | `OTR-THR-XMLATK-3` |
| GHSA-754f-8gm6-c4r2 | `ruby-saml` | critical | 2 つの XML の解析器が、名前空間を違えて読む（解析器の差） | XML は .NET の `XmlDocument` だけで読む | 当たらない | — | — |
| GHSA-9v8j-x534-2fx3 | `ruby-saml` | critical | GHSA-754f-8gm6-c4r2 の修正の漏れ（解析器の差。名前空間） | GHSA-754f-8gm6-c4r2 と同じ | 当たらない | — | — |
| GHSA-jw9c-mfg7-9rx2 | `ruby-saml` | critical | XPath の選び方の誤りで、署名した要素の外の値（ダイジェストなど）を読む | 署名の要素は、署名の対象の直下から名前空間と局所名で取り（#739）、参照・ダイジェストは .NET の `SignedXml` がその署名の SignedInfo から読む。署名の要素の中（`Object`）に置いた偽の Assertion は、値として読まない | 守る（測る） | `SAML2AttackTests.Wrapping_EvilAssertionInSignatureObject_SignedValues`・`AssertionOnlySigned_EvilAssertionInSignatureObject_SignedValues`・`DuplicateAssertionId_InSignatureObject_SignedValues` | `OTR-THR-XMLATK-1` |
| GHSA-36p7-xjw8-h6f2 | `ruby-saml` | high | 1 つの署名が 2 つの要素を参照する（片方は暗号化した Assertion の中） | 参照がちょうど 1 つの署名だけを受ける。暗号化した Assertion は扱わない | 守る（測る） | `SignedXml2Tests.TwoReferences_False`（#879） | `OTR-REQ-SAML-CORE-5.4.2-1` |
| GHSA-x2fr-v8wf-8wwv | `ruby-saml` | high | DOM の辿り方と正規化の結果の使い方の誤りで、署名を保ったまま値を変える（CVE-2017-11428。値の途中のコメントで、読む値が切れる。CERT/CC VU#475445） | 値を、コメントで切れた一部ではなく、要素の文字の全体で読む（`SAML2Client.VerifyResponseWithReason`） | 守る（測る） | `SAML2XmlParsingTests.CommentInjection_ReadsWholeValue` | `OTR-THR-XMLATK-5` |
| GHSA-r683-v43c-6xqv | `samlify` | critical | 署名の付け替え（IdP が署名した文書を 1 つ持てば、どの利用者にもなれる） | GHSA-m837-g268-mmv7 と同じ | 守る（測る） | `SAML2AttackTests.Wrapping_*` | `OTR-REQ-SAML-CORE-5.4.2-1`・`OTR-THR-XMLATK-1` |
| GHSA-2xp3-57p7-qf4v | `xml-crypto` | critical | 署名した者を確かめず、`KeyInfo` の証明書で署名を確かめる（誰でも署名し直せる） | GHSA-5p3x-r448-pc62 と同じ | 守る（測る） | `SignedXml2Tests.KeyInfoOfAttacker_False`（#879） | — |
| GHSA-x3m8-899r-f7c3 | `xml-crypto` | critical | `DigestValue` の中のコメントで、ダイジェストを読み違える（コメントを除く正規化では SignedInfo が変わらない） | .NET の `SignedXml` は、`DigestValue` を、コメントを除く文字の全体で読み、計算したダイジェストと比べる | 守る（測る） | `SignedXml2Tests.DigestValueComment_False`・`DigestValueComment_Unmodified_True`（#879。対照は `[Observation]`） | — |
| GHSA-9p8x-f768-wp2g | `xml-crypto` | critical | SignedInfo に参照が複数あると、署名していない要素を署名したと取り違える | GHSA-479m-364c-43vc と同じ（.NET の `SignedXml` は 2 つの参照の署名を通すので、部品が断る） | 守る（測る） | `SignedXml2Tests.TwoReferences_False`（#879） | `OTR-REQ-SAML-CORE-5.4.2-1` |
| GHSA-c27r-x354-4m68 | `xml-crypto` | high | HMAC の署名を、RSA の公開鍵を秘密にして作り、検証を通す（鍵の取り違え） | 受ける署名の方式を、RSA（rsa-sha256・384・512）に限る（`SAML2Bindings.VerifyPost` の既定。#822）。方式を限らない `SignedXml2.Verify` も、RSA の鍵で HMAC を確かめない（.NET が例外を投げ、false にする） | 守る（測る） | `SignedXml2Tests.HmacWithPublicKey_False`（#879） | `OTR-THR-XMLATK-7` |

**4.1 節の集計**：32 件。守る（測る） 23 件（うち、#879 でテストを足して測るようにしたもの 9 件）、当たらない 9 件、当たる 0 件。

- **#879 で足したテスト**（`SignedXml2Tests`）：署名の中の鍵（`KeyInfo`）で確かめない、公開鍵を秘密にした HMAC の署名を受けない、`DigestValue` の中のコメントで読み違えない、参照が 2 つの署名を受けない、根が 2 つの文字列を読まない、変換を大量に足した参照をすぐに断る。
  `KeyInfo`・参照が 2 つのテストは、**.NET の `SignedXml` だけなら通してしまう**ことも対照として見る（断るのは部品）
- 当たらない 9 件は、解析器が 1 つ（.NET の `XmlDocument`）であること・libxml2 を使わないこと・Go と Python に固有のことによる
- ログアウトの要求の署名（GHSA-9wrw-p9rm-r782）・属性の値への挿し込み（GHSA-34r5-q4jw-r36m）は、4.2 節で当てた

### 4.2 そのほかの SAML の型

| advisory | 製品 | 深刻度 | 型 | 部品の同じ口と判定 | 判定 | テスト | 要求・脅威 |
|---|---|---|---|---|---|---|---|
| GHSA-vx8m-6fhw-pccw | `@node-saml/node-saml` | medium | POST の LogoutRequest の時刻（`NotOnOrAfter`）を今の時刻と比べず、期限の過ぎた要求を何度も受ける | SAML のログアウトの口が無い。応答の時刻（`NotBefore`・`NotOnOrAfter`）は確かめる（`SAML2Client.VerifyResponseWithReason`） | 当たらない | — | — |
| GHSA-5mqj-xc49-246p | `github.com/crewjam/saml` | high | 縮めたメッセージ（DEFLATE）を、上限なしに展開する（展開の爆弾。DoS） | HTTP-Redirect のメッセージは、展開した後の大きさに上限（既定 256 KB）を持って展開し、超えたら読めないものとして断る（`SAML2Bindings.DecodeRedirect`。#863） | 守る（測る） | `SAML2BindingsTests.Redirect_Decode_InflatedSizeLimit`・`SAML2ClientTests.Redirect_InflatedOverLimit_Unreadable` | `OTR-THR-XMLATK-9` |
| GHSA-92rq-c8cf-prrq | `ruby-saml` | high | 縮めた応答の大きさを、展開の前にだけ確かめる（展開の爆弾。DoS） | GHSA-5mqj-xc49-246p と同じ（上限は展開した後の大きさで見る） | 守る（測る） | GHSA-5mqj-xc49-246p と同じ | `OTR-THR-XMLATK-9` |
| GHSA-rrqh-93c8-j966 | `ruby-saml` | medium | 大きさの上限を確かめる前に、大きな応答を Base64 として確かめる（DoS） | POST の応答（`SAML2Bindings.DecodePost`）は、大きさを見ずに Base64 から戻して読む（部品に大きさの上限は無い）。使う時間とメモリは入力の大きさに比例するだけで、入力の大きさは要求の大きさの上限（net10.0 の Kestrel・`FormOptions`、net48 の `maxRequestLength`）が抑える。#878 の GHSA-c6gw-w398-hv78 などと同じ理由で、直さないことにした（人の判断。#879） | 当たる（受け入れた） | — | — |
| GHSA-267v-3v32-g6q5 | `github.com/crewjam/saml` | high | IdP が、SP のメタデータの ACS の `Location` を Binding に合う形か確かめずに、応答を送る HTML に書く（XSS） | 部品は、応答を送る HTML（POST の自動送信のフォーム）を作らず、SP のメタデータの ACS を読まない。IdP の役の ACS の URL は要求の値で、登録値との照合は呼び出し側（`SAML2Client.VerifyRequest` の remarks） | 当たらない | — | — |
| GHSA-prjq-f4q3-fvfr | `github.com/russellhaering/gosaml2` | high | 読めない Assertion で、nil の参照から落ちる（DoS） | 応答の検証は、読めない応答を例外にせず、理由（`Unreadable`）で返す（`SAML2Client.VerifyResponseWithReason` の remarks） | 守る（測る） | `SAML2ClientTests.NotOnOrAfter_Unreadable`・`InvalidUtf8_Unreadable`・`SAML2XmlParsingTests.BrokenSignatureValue_Rejected` | — |
| GHSA-mqqv-chpx-vq25 | `github.com/russellhaering/goxmldsig` | high | 壊れた XML 署名で、nil の参照から落ちる（DoS） | 署名の要素の中身が壊れている・解釈できないときも、`SignedXml2.Verify` は例外を投げずに false を返す | 守る（測る） | `SignedXml2Tests.BrokenSignatureElement_False`・`Malformed_False` | — |
| GHSA-fv2h-753j-9g39 | `Sustainsys.Saml2`・`Kentor.AuthServices` | high | IdP の `Issuer` を十分に確かめず、ある IdP の応答を別の IdP の応答として受ける（別の IdP の要求の状態を使わせる） | 応答と Assertion の `Issuer` を、呼び出し側が渡した IdP の Issuer と完全に一致で比べ、その IdP の鍵で署名を確かめる。`InResponseTo` は、呼び出し側が渡した、その IdP に送った要求の ID と比べる | 守る（測る） | `SAML2ClientTests.Issuer_Conflicted`・`InResponseTo_Conflicted`・`SAML2RequirementTests.Sp_Issuer_ExactMatch`・`SAML2AttackTests.ResponseIssuerOmitted_OtherIssuer_IssuerMismatch` | `OTR-REQ-SAML-CORE-1.3.1-1`・`OTR-REQ-SAML-CORE-3.2.2-2` |
| GHSA-9wrw-p9rm-r782 | `onelogin/php-saml` | low | LogoutRequest・LogoutResponse の署名の検証の誤り（`openssl_verify` の -1）を、成功とみなす | SAML のログアウトの口は無い。署名の検証は真偽値で返し、検証の中の誤り（例外・読めない署名）は、どの口も検証の失敗にする（`SignedXml2.Verify`・`SAML2Bindings.VerifyRedirect`） | 守る（測る） | `SignedXml2Tests.BrokenSignatureElement_False`・`SAML2RequirementTests.IdP_RedirectRequest_MissingOrBrokenSignature_False`・`Sp_RedirectResponse_MissingOrBrokenSignature_Rejected` | — |
| GHSA-m269-wj6g-c459 | `pysaml2` | critical | XML の外部実体（XXE） | DTD を処理せずに読み、外部の資源を取りに行かない（`XmlLib.LoadXmlWithoutDtd`。#770） | 守る（測る） | `SAML2XmlParsingTests.Xxe_Url_NotFetched`・`Xxe_LocalFile_NotRead`・`Xxe_Metadata_Null` | `OTR-THR-XMLATK-4` |
| GHSA-c2vx-49jm-h3f6 | `pysaml2` | high | XML の外部実体（XXE）で、手元のファイルを読ませる | GHSA-m269-wj6g-c459 と同じ | 守る（測る） | GHSA-m269-wj6g-c459 と同じ | `OTR-THR-XMLATK-4` |
| GHSA-cq94-qf6q-mf2h | `pysaml2` | medium | IdP が、暗号化の IV を使い回す | 暗号化した Assertion を作らない | 当たらない | — | — |
| GHSA-4v26-v6cg-g6f9 | `robrichards/xmlseclibs` | high | 暗号化した XML の要素（AES-GCM）の認証タグの長さを確かめない | 暗号化した XML の要素を受けない（JWE の AES-GCM は 2.2 節） | 当たらない | — | — |
| GHSA-8jjf-w7j6-323c | `samlify` | high | 署名の付け替え（署名を保ったまま、別の利用者名で使い回す） | 4.1 節の GHSA-m837-g268-mmv7 と同じ | 守る（測る） | `SAML2AttackTests.Wrapping_*` | `OTR-REQ-SAML-CORE-5.4.2-1`・`OTR-THR-XMLATK-1` |
| GHSA-34r5-q4jw-r36m | `samlify` | high | 雛形の置換で、属性の値（`AttributeValue`）の中に XML を挿し込み、IdP に署名させて属性を足す（権限の昇格） | 属性の値は、DOM の文字として入れる（`SAML2Attributes.AppendStatement`）。NameID などほかの値も DOM の API で入れる（#700・#787） | 守る（測る） | `SAML2MetadataTests.Attributes_XmlInjection_NotParsed`（#879）・`IdPSideTests.Response_ValuesEscaped` | `OTR-THR-XMLATK-6` |
| GHSA-g6j2-ch25-5mmv | `Sustainsys.Saml2` | high | 応答の送り直し（トークンの再生）を見分けない | 部品は状態を持たず、使った Assertion・要求の ID を控えない（使い切りにするのは呼び出し側。`InResponseTo` は、渡された要求の ID と比べる） | 当たらない | — | `OTR-REQ-SAML-PROF-4.1.4.5-2` |
| GHSA-9475-xg6m-j7pw | `Sustainsys.Saml2` | medium | `SubjectConfirmation` の `Method` を確かめず、bearer でない（holder-of-key などの）Assertion を bearer として受ける | 照合する `SubjectConfirmationData` の親が bearer でなければ断る（`NotBearer`。#798） | 守る（測る） | `SAML2ClientTests.NotBearer_Rejected`・`Bearer_WithOtherConfirmationWithoutData_Valid` | `OTR-REQ-SAML-PROF-4.1.4.3-5` |

**4.2 節の集計**：17 件。守る（測る） 11 件（うち、#879 でテストを足して測るようにしたもの 1 件）、当たらない 5 件、当たる 0 件、当たる（受け入れた） 1 件。

- **#879 で足したテスト**：`SAML2MetadataTests.Attributes_XmlInjection_NotParsed`（属性の値に `</saml:AttributeValue></saml:Attribute><saml:Attribute …>` を混ぜても、属性の数は変わらず、値の全体が 1 つの値として読み戻る）
- 受け入れた 1 件（GHSA-rrqh-93c8-j966）は、#878 の 2.3 節の 3 件と同じ性質（使う資源が入力の大きさに比例するだけ）
- **4 節（4.1・4.2）の集計**：49 件。守る（測る） 34 件、当たらない 14 件、当たる 0 件、当たる（受け入れた） 1 件

## 5. .NET の XML 署名（`System.Security.Cryptography.Xml`）

**検索したパッケージ**：NuGet の `System.Security.Cryptography.Xml` 15 件（検索は 2027-01-01）。
**部品の口**：`SignedXml2`（`Create`・`Verify`）が、.NET の `SignedXml` を使う。**XML の暗号化（`EncryptedXml`）と、`KeyInfo`（`KeyInfoX509Data` など）を、部品は直には使わない**（コードを grep して確かめた）。
ただし、**復号の変換（`http://www.w3.org/2002/07/decrypt#XML`）は、.NET の `SignedXml` の既定の変換の許可リストに在る**（2027-01-01 に、`SignedXml` の既定の一覧を読んで確かめた。ほかは正規化・enveloped・base64・licenseTransform で、XPath・XSLT は無い）。
署名の参照に復号の変換を書かれると、`SignedXml` の中で `EncryptedXml` が動く。**参照の変換を実行するのは、SignedInfo の署名を確かめた後**なので、動くのは、信頼する鍵で署名した文書だけである（.NET の `SignedXml.CheckSignature` の順による。変換の読み込みは署名の前）。
部品のテストは、この順を直には測らない（`SignedXml2Tests.ManyTransforms_False` は、変換を大量に足した文書がすぐに false になることを観測する。`EncryptedXml` が動かないことは測れない）。
**版**：net10.0 は NuGet の `System.Security.Cryptography.Xml` 9.0.21（`Public.Security_netcore100.csproj`・`Business_netcore100.csproj`）。net48 は .NET Framework の `System.Security.dll` で、部品は版を選べない（Windows Update が直す）。
依存の版は `CheckVulnerability.ps1` が見る（#610。CI の `build-and-test.yml` でも回す。#681）。2027-01-01 に回して、既知の脆弱性は 0 件だった。

| advisory | 製品 | 深刻度 | 型 | 部品の同じ口と判定 | 判定 | テスト | 要求・脅威 |
|---|---|---|---|---|---|---|---|
| GHSA-35hc-x2cw-2j4v | `System.Security.Cryptography.Xml` | high | XML の文書の処理の誤りで、DoS（CVE-2018-0765。型の詳細は advisory に無い。4.4.2 で直った） | `SignedXml2` が `SignedXml` を使う。net10.0 の版（9.0.21）は、直った版より新しい | 守る（測る） | `CheckVulnerability.ps1`（版） | — |
| GHSA-rr3c-f55v-qhv5 | `System.Security.Cryptography.Xml` | high | GHSA-35hc-x2cw-2j4v とは別の、XML の文書の処理の DoS（CVE-2018-0764。4.4.2 で直った） | GHSA-35hc-x2cw-2j4v と同じ | 守る（測る） | `CheckVulnerability.ps1`（版） | — |
| GHSA-w3x6-4m5h-cxqf | `System.Security.Cryptography.Xml` | high | `EncryptedXml` の、制御されない資源の消費（DoS。CVE-2026-26171） | 部品は `EncryptedXml` を直には使わない。復号の変換で `SignedXml` の中から動くのは、信頼する鍵で SignedInfo を確かめた後（本節の冒頭）。net10.0 の版（9.0.21）は、直った版 9.0.15 より新しい | 守る（測る） | `CheckVulnerability.ps1`（版） | — |
| GHSA-6588-8gv4-xfgh | `System.Security.Cryptography.Xml` | high | `EncryptedXml` のバッファのあふれ（DoS。CVE-2026-32203） | GHSA-w3x6-4m5h-cxqf と同じ | 守る（測る） | `CheckVulnerability.ps1`（版） | — |
| GHSA-37gx-xxp4-5rgx | `System.Security.Cryptography.Xml` | high | `EncryptedXml` の終わらないループ（DoS。CVE-2026-33116） | GHSA-w3x6-4m5h-cxqf と同じ | 守る（測る） | `CheckVulnerability.ps1`（版） | — |
| GHSA-cvvh-rhrc-wg4q | `System.Security.Cryptography.Xml` | high | XML の解析の中の、XML の暗号化の扱いで、資源を使い果たさせる（DoS。CVE-2026-47302） | GHSA-w3x6-4m5h-cxqf と同じ（直った版は 9.0.18） | 守る（測る） | `CheckVulnerability.ps1`（版） | — |
| GHSA-g8r8-53c2-pm3f | `System.Security.Cryptography.Xml` | high | `EncryptedXml` の保護を越えて、暗号化したデータを読む（CVE-2026-47304） | GHSA-cvvh-rhrc-wg4q と同じ | 守る（測る） | `CheckVulnerability.ps1`（版） | — |
| GHSA-8q5v-6pqq-x66h | `System.Security.Cryptography.Xml` | high | 作った暗号化した XML で、資源を使い果たさせる（`EncryptedXml`。DoS。CVE-2026-50525） | GHSA-cvvh-rhrc-wg4q と同じ | 守る（測る） | `CheckVulnerability.ps1`（版） | — |
| GHSA-mmjf-rqrv-855v | `System.Security.Cryptography.Xml` | high | 確かめの足りない暗号化した XML で、DoS（`EncryptedXml`。CVE-2026-50527） | GHSA-cvvh-rhrc-wg4q と同じ | 守る（測る） | `CheckVulnerability.ps1`（版） | — |
| GHSA-23rf-6693-g89p | `System.Security.Cryptography.Xml` | high | 作った暗号化した XML で、資源を使い果たさせる（`EncryptedXml`。DoS。CVE-2026-50648） | GHSA-cvvh-rhrc-wg4q と同じ | 守る（測る） | `CheckVulnerability.ps1`（版） | — |
| GHSA-vrv5-2jg9-4mmr | `System.Security.Cryptography.Xml` | high | `KeyInfoX509Data` が、証明書の代わりに、攻撃者が決めた連鎖の情報を含む形を受ける（証明書・トークンの偽造。CVE-2026-96222。8.0 の系列だけ） | `KeyInfo` を使わず、署名は呼び出し側が渡した RSA の鍵で確かめる（4.1 節の GHSA-5p3x-r448-pc62） | 当たらない | `SignedXml2Tests.KeyInfoOfAttacker_False`（#879） | — |
| GHSA-r955-8q5j-3h83 | `System.Security.Cryptography.Xml` | high | XML 署名の処理で、入れ子の深さ・操作の数・実体・暗号化したデータの候補・正規化の属性と名前空間の数に上限が無い（DoS。CVE-2026-96958。9.0.21 で直った） | `SignedXml2.Verify` が `SignedXml` を使う。net10.0 の版は、直った版の 9.0.21。DTD（実体）は、部品が `SignedXml` に渡す前に断る（#770） | 守る（測る） | `CheckVulnerability.ps1`（版）・`SignedXml2Tests.Doctype_SignedXml_False`・`Bomb_False` | `OTR-THR-XMLATK-3` |
| GHSA-c399-9853-6jmj | `System.Security.Cryptography.Xml` | high | GHSA-r955-8q5j-3h83 と同じ修正で直った、別の DoS（CVE-2026-96959） | GHSA-r955-8q5j-3h83 と同じ | 守る（測る） | GHSA-r955-8q5j-3h83 と同じ | `OTR-THR-XMLATK-3` |
| GHSA-7hqp-7c5m-4vq6 | `System.Security.Cryptography.Xml` | high | GHSA-r955-8q5j-3h83 と同じ修正で直った、別の DoS（CVE-2026-96960） | GHSA-r955-8q5j-3h83 と同じ | 守る（測る） | GHSA-r955-8q5j-3h83 と同じ | `OTR-THR-XMLATK-3` |
| GHSA-vh55-786g-wjwj | `System.Security.Cryptography.Xml` | medium | 情報の漏えい（CVE-2022-34716。型の詳細は advisory に無い。6.0.8 で直った） | `SignedXml2` が `SignedXml` を使う。net10.0 の版（9.0.21）は、直った版より新しい | 守る（測る） | `CheckVulnerability.ps1`（版） | — |

**5 節の集計**：15 件。守る（測る） 14 件（版。`CheckVulnerability.ps1` が測る。うち 8 件は `EncryptedXml` の型）、当たらない 1 件（`KeyInfo` を使わない）、当たる 0 件。

- **net48 の `System.Security.dll`（.NET Framework）は、部品の版では直せない。** advisory の多くは NuGet の版の範囲だけを挙げ、.NET Framework を挙げていない（GHSA-35hc-x2cw-2j4v・GHSA-rr3c-f55v-qhv5 は .NET Framework も挙げる。直すのは .NET Framework の更新）。部品が DTD を断ること（#770）・参照を 1 つに限ること・方式を限ること（#822）は、どちらの版でも同じ
- **`EncryptedXml` を使う口（暗号化した Assertion を受けるなど）を足すなら、本節の 8 件を当て直す**（今は、信頼する鍵で署名した文書の復号の変換からしか動かない）
