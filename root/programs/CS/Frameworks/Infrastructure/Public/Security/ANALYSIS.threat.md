# ANALYSIS.threat.md — 脅威の一覧と、測るテスト（Public.Security の JOSE と、JWT を確かめる部品）

対象: `Touryo.Infrastructure.Public.Security.Jwt`（`Public/Security/Jwt/`）と、JWT を確かめる `Touryo.Infrastructure.Framework.Authentication` の部品（`CmnJwtToken` など） / 最終更新: 2026-12-19（#756 で作成。#825 で JWE の中の `typ`。#826 でバイト列の口。RFC 8725 と、定数時間の比べ方と乱数の節）

上位: [`Public/Security/ANALYSIS.md`](ANALYSIS.md) / 品質の羅針盤: [`QUALITY.md`](../../../../../../../QUALITY.md) 1 節（リスク「高」）
要求の一覧: [`ANALYSIS.requirement.md`](ANALYSIS.requirement.md)（JOSE）・[`Framework/Authentication/ANALYSIS.requirement.md`](../../Framework/Authentication/ANALYSIS.requirement.md)（JWT の検証・OAuth 2.0・OIDC・SAML 2.0）

**原典が挙げる攻撃（脅威）を 1 行 1 脅威で抜き出し、それぞれに期待する対策と、部品のどこが受け持つか、どのテストで測るかを対応させる。**
要求の一覧は仕様の MUST の側から書くので、MUST でない対策（SHOULD・MAY）と、攻撃の手口の側から見た漏れは見えない。本書は、攻撃の側から漏れを探す。
書き方は、汎用認証サイト（MultiPurposeAuthSite）の脅威の一覧（`ANALYSIS-IdP.threat.md`。MultiPurposeAuthSite#486）に揃える。

- **本書は公開ファイルである。** 未修正のセキュリティの弱点は書かない（[`AGENTS.md`](../../../../../../../AGENTS.md)「セキュリティの指摘は、公開される前に確認を取る」）
- **脅威と対策の文面は、原典の要旨を日本語で書く。** 正は原典である（各節の冒頭に版と URL）
- **抜き出す役とレビューする役は、別のモデルにする**

## 書き方

- **ID**：`OTR-THR-<出典>-<節>-<番号>`。番号は節の中の順番。**ID は変えない**（テストの根拠から引くため）。汎用認証サイトの `THR-…` と見分けるため、`OTR-` を付ける
- **対象**：部品が守る側に立つ脅威。部品は、汎用認証サイト（OP・IdP の側）と、`Samples4SpRp`・利用者のアプリ（RP・SP の側）の両方で使われる。**使う側でなければ守れない脅威**は、判定を「測らない（使う側）」にして、理由を書く
- **期待する対策**：原典が挙げる対策のうち、部品が取るもの。MUST・SHOULD・MAY の別を括弧に書く（RFC 2119 の大文字の語だけ）
- **部品**：受け持つクラスとメソッド
- **テスト**：部品の単体テスト。**この一覧のために足したテスト**は、`[Basis]` に行の ID を書く（既存のテストは、行から指すだけにする）。クラスは `TestPublic/Security/Jwt/` か `TestFramework/Authentication/` の下。汎用認証サイトの E2E・適合性テストは書かない（判定の基準を外に置くため。#756）
- **判定**：要求の一覧と同じ（測る・一部・要確認・無い・不適合・測らない）。**SHOULD の対策を取らず、取らない理由（設計）も無ければ、起票して「不適合」とする。** 設計として取らない SHOULD は「測らない」とし、理由と、取るなら要るものを括弧に書く（MultiPurposeAuthSite#486 と同じ）
- **関連**：同じ要求を書いた要求の一覧の行（`OTR-REQ-…`）と、汎用認証サイトの脅威の一覧の行（`THR-…`）

---

## 1. RFC 8725（JSON Web Token Best Current Practices）

原典：RFC 8725 JSON Web Token Best Current Practices（BCP 225。2020-02）<https://www.rfc-editor.org/rfc/rfc8725>。
**§2 の脅威ごとに、§3 の対策を、部品の役に当てて行を書く。** §3.1・§3.2 の一部は、ライブラリ（部品）に向けた対策である。§3.2 のアルゴリズムごとの勧めは §2 に脅威の節が無いので、`3.2` の ID にした。

| ID | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|
| OTR-THR-RFC8725-2.1-1 | ヘッダの `alg` を `none` にして署名を確かめさせない。RS256 を HS256 に替え、RSA の公開鍵を HMAC の秘密に使わせる（§2.1） | 受ける alg を受け手が決め、ほかの alg で確かめない（§3.1 の MUST）。`none` を受けない（§3.2 の SHOULD NOT） | 各 `JWS_*` の `Verify`（ヘッダの `alg` を自分の alg と比べる）・`JwsFactory.IsSameKeyType`・`CmnJwtToken.Verify`（`none`・HS* を受けない） | `JwsRequirementTests.AlgNoneOrMissing_Rejected`・`JwsFactoryTests.IsSameKeyType_RejectsAlgorithmConfusion`・`JwtTokenTests.CmnJwtToken_Verify_UnexpectedAlg` | 測る | `OTR-REQ-RFC7515-5.2-8`・`OTR-REQ-RFC7518-3.6-1`・`THR-RFC8725-2.1-1` |
| OTR-THR-RFC8725-2.1-2 | 同上を、受ける alg の一覧を呼ぶ側が決められないライブラリで受ける（§2.1） | 受ける alg の組を呼ぶ側が決められる。ヘッダの `alg`・`enc` が、実際に使う方式と同じであることを確かめる（§3.1 の MUST） | alg ごとの検証器（`JWS_RS256` など）・`CmnJwtToken.Verify`（`jws` を渡せば、その alg だけを受ける）・`JWE.Decrypt`（`alg`・`enc` を自分の方式と比べる） | `JwtTokenTests.CmnJwtToken_Verify_AlgMismatch`・`JweRequirementTests.AlgOrEncSwapped_Rejected` | 測る | `OTR-REQ-RFC7516-5.2-5` |
| OTR-THR-RFC8725-2.1-3 | 1 つの鍵を複数の alg で受け、alg の取り違えを許す（§2.1） | 1 つの鍵は、ちょうど 1 つの alg で使い、暗号の処理のときにそれを確かめる（§3.1 の MUST） | `JwsFactory.CreateFromJwk`（`MatchJwkAlg`・`HasMatchingJwkAlg`）・`CmnJwtToken.Verify`（`jwe` を渡さない版の JWE の復号。`DecryptionAlg`） | `JwsFactoryTests.HasMatchingJwkAlg`・`CreateFromJwk_MatchJwkAlg`・`JwtTokenTests.CmnJwtToken_Verify_DecryptionAlg_OnlyOne`（Framework） | 一部（#819。`CmnJwtToken.Verify` は、`jwe` を渡さなければ、設定の秘密鍵を `DecryptionAlg`（既定 RSA-OAEP）の 1 つの alg でだけ使う。`JwsFactory.CreateFromJwk` は、`MatchJwkAlg` を `true` にしたときだけ JWK の `alg` と照合する（既定は `false`：1 本の RSA の鍵を RS*・PS* で使い、JWK Set に 1 つの alg で載せる発行者との相互運用のため。施主の判断）。2026/12/15 までは、JWE を、ヘッダの `alg` で RSA-OAEP・RSA1_5 のどちらも受けていた） | `THR-RFC8725-2.1-2`（MultiPurposeAuthSite#552） |
| OTR-THR-RFC8725-2.1-4 | 弱い alg・短い鍵の署名を受ける（§3.2。鍵の長さは RFC 7518 3.2・3.3・4.2・4.3） | 暗号として今も使える alg だけを使う（§3.2 の MUST） | alg は RS・PS・ES・HS だけ。鍵の長さは `JwsFactory.HasAcceptableKeyLength`（相手が選んだ鍵の RSA。#749）と、署名器・検証器・JWE のコンストラクタ（自分の鍵。#816） | `JoseKeyLengthTests`（`Roca_WycheproofKey_Rejected` を含む） | 測る（#816。短い HMAC の鍵・2048 ビットより短い RSA の鍵は、作るときに `ArgumentException`。ROCA（CVE-2017-15361）の弱い RSA 鍵も、同じ場所で断る：`JwsFactory.IsRocaVulnerable`。#885） | `OTR-REQ-RFC7518-3.2-2`・`OTR-REQ-RFC7518-3.3-2`・`OTR-REQ-RFC7518-4.2-1` |
| OTR-THR-RFC8725-2.1-5 | ライブラリが、頼まれずに `none` の JWT を作る・受ける（§3.2） | 呼ぶ側が明に求めなければ、`none` の JWT を作らない・受けない（§3.2 の SHOULD NOT） | — | — | 測らない（対応しない機能。部品は `none` の署名器・検証器を持たない。受けないことは OTR-THR-RFC8725-2.1-1） | `OTR-REQ-RFC7518-3.6-2` |
| OTR-THR-RFC8725-2.2-1 | 人の覚えられるパスワードなど、弱い秘密を HMAC の鍵に使い、総当たりで破られる（§2.2） | RFC 7515 10.1・RFC 7518 8.8 に従う（§3.5 の MUST）。人の覚えられるパスワードを HMAC の鍵に直に使わない（§3.5 の MUST NOT） | `JWS_HS*` | `JoseKeyLengthTests.Hmac_ShortKey_Throws` | 測る（#816。ハッシュの出力より短い鍵は、作るときに `ArgumentException`。パスワードかどうかは部品に見分けられないので、長さの確かめが部品の取れる対策） | `OTR-REQ-RFC7518-3.2-2` |
| OTR-THR-RFC8725-2.3-1 | JWE を復号した後、中の JWS の署名を確かめない（§2.3） | Nested JWT は、外と中の両方の暗号の処理を確かめ、どれかが通らなければ JWT 全体を断る（§3.3 の MUST） | `CmnJwtToken.Verify`（`JWE.Decrypt` は中を確かめない。中の JWS を確かめるのは `CmnJwtToken.Verify` か使う側） | `JwtThreatTests.NestedJwt_InnerSignatureTampered_Rejected`・`JwtTokenTests.CmnJwtToken_Verify_NestedJwt` | 測る | `OTR-REQ-RFC7519-7.2-1`・`THR-RFC8725-2.3-1` |
| OTR-THR-RFC8725-2.4-1 | 圧縮してから暗号化した JWE の長さから、平文が漏れる（§2.4） | 暗号化の前に圧縮しない（§3.6 の SHOULD NOT） | `JWE.Create` | `JoseThreatTests.Jwe_Create_NoCompression` | 測る（作る JWE は圧縮しない。受けた JWE に `zip` が在れば、復号せずに `false`：#818） | `OTR-REQ-RFC7516-4.1.3-1`・`OTR-REQ-RFC7516-4.1.3-2`・`THR-RFC8725-2.4-1` |
| OTR-THR-RFC8725-2.5-1 | ECDH-ES で、曲線の上に無い点の公開鍵を送り、復号の結果から受け手の秘密鍵を割り出す（§2.5） | 鍵の合意の入力（`epk`）を確かめる（§3.4 の MUST） | — | — | 測らない（対応しない機能。JWE の鍵の暗号化は RSA-OAEP・RSA1_5 だけ） | `THR-RFC8725-2.5-1` |
| OTR-THR-RFC8725-2.6-1 | UTF-8 でない符号化の JSON で、受け手の確かめをすり抜ける（§2.6） | ヘッダと JWT のクレームは UTF-8 で読み、ほかの Unicode の符号化を認めない（§3.7 の MUST） | `JWS` の `Verify`・`JWE.Decrypt`・`CmnJwtToken.Verify`（クレーム）・`JwtReader` | `JoseThreatTests.Jws_NonUtf8Header_Rejected`・`Jws_InvalidUtf8Header_Rejected`・`JwtReader_InvalidUtf8_Null`・`JweRequirementTests.InvalidUtf8Header_Rejected`・`InvalidUtf8Plaintext_Rejected`・`JwtThreatTests.CmnJwtToken_Verify_InvalidUtf8Payload_Rejected`・`JwtAssertion_InvalidUtf8Payload_Rejected`・`JwtAssertion_Es256_InvalidUtf8Payload_Rejected`（Framework） | 測る（#820。UTF-16・UTF-32 のヘッダは断る。壊れた UTF-8 のヘッダ・クレーム・JWE の平文は、置き換え文字にせず断る（JWS・JWE・`CmnJwtToken.Verify`・`JwtAssertion` は `false`、`JwtReader` は `null`）。平文・ペイロードをバイト列で返す口（`JWE.Decrypt(…, out byte[])`・`JWS.Verify(…, out byte[])`。#826）は、中身を JSON として読まないので UTF-8 として確かめない（任意のオクテット列。RFC 7516 1・5.1・RFC 7515 2）。ヘッダは同じく確かめる） | `OTR-REQ-RFC7515-5.2-3`・`OTR-REQ-RFC7516-5.2-3`・`THR-RFC8725-2.6-1` |
| OTR-THR-RFC8725-2.7-1 | 別の発行者の鍵で署名した JWT を、`iss` を名乗って受けさせる（§2.7） | JWT の鍵が `iss` の発行者のものであることを確かめ、違えば断る（§3.8 の MUST） | `CmnJwtToken.Verify`（渡した鍵で確かめる）・`RemoteJwkSetStore`（発行者の Discovery から鍵を取る） | — | 一部（#811・#812。どの鍵が発行者のものかは、使う側が鍵を渡して決める：`OTR-REQ-OIDC-CORE-3.1.3.7-6`。Discovery から鍵を取る口は、`issuer` の照合が取得の URL に届かず、http からも取る） | `OTR-REQ-OIDC-CORE-3.1.3.7-2`・`OTR-REQ-RFC7523-3-1`・`THR-RFC8725-2.7-1` |
| OTR-THR-RFC8725-2.7-2 | 正しくない主体（`sub`）の JWT を受ける（§2.7） | `sub` が、アプリにとって正しい主体（と発行者の組）であることを確かめ、違えば断る（§3.8 の MUST） | — | — | 測らない（使う側。正しい主体かは使う側の登録で決まる。部品は `sub` が在ることまで：`OTR-REQ-RFC7523-3-2`） | `OTR-REQ-RFC7523-3-2`・`THR-RFC8725-2.7-2` |
| OTR-THR-RFC8725-2.7-3 | ほかの受け手に宛てた JWT を、別の受け手で使う（§2.7） | 同じ発行者が複数の受け手へ出すなら、`aud` を確かめ、無いか自分を示さなければ断る（§3.9 の MUST） | 各 `Verify`（`CmnJwtToken.ContainsAud` など） | — | 一部（#804。`OTR-REQ-RFC7519-4.1.3-1` の「一部」と同じ） | `OTR-REQ-RFC7519-4.1.3-1`・`OTR-REQ-OIDC-CORE-3.1.3.7-3`・`THR-RFC8725-2.7-3` |
| OTR-THR-RFC8725-2.8-1 | ある用途に出した JWT を、別の用途の JWT として受けさせる（§2.8） | 取り違えうるなら対策を取る（§2.8 の MUST）。種類ごとに、互いに排他な確かめの規則にする（§3.12 の MUST）。`typ` で種類を示し、確かめる（§3.11 の RECOMMENDED） | `JWS.Verify(jwtString, typ)`・`JWE.Decrypt(jwtString, typ, …)`・`DPoPProof.Verify`（`dpop+jwt`）・`AccessToken.Verify`（`bool` を返す版（Obsolete）・結果を返す版） | `JwsTypTests`・`JweTypTests`・`DPoPProofTests.Verify_Rejects`・`AccessTokenVerifyResultTests.Reason_InvalidTyp`・`NestedJwe_TypOfInnerJws` | 一部（`AccessToken.Verify` は、`requireAtJwt`・設定 `OAuth2AndOidcRequireAtJwt` を true にしたときだけ `at+jwt` を確かめる。既定は見ない（後方互換。#805）。結果を返す版は、引数で受ける版は `requireAtJwt` で必ず指定し、設定を読む版は同じ設定に従う（#851）。JWE なら、署名を確かめた中の JWS の `typ` を見る（#825）） | `OTR-REQ-RFC7515-4.1.9-1`・`OTR-REQ-RFC9068-4-1`・`OTR-REQ-RFC9449-4.3-4`・`THR-RFC8725-2.8-2` |
| OTR-THR-RFC8725-2.9-1 | ヘッダの `jku`・`x5u` を辿らせて、サーバに任意の URL を取らせる（SSRF）。`kid` で鍵を引く処理に挿し込む（§2.9） | `jku`・`x5u` を許した場所だけに限る（§3.10 の SHOULD）。`kid` を確かめるか無害にする（§3.10。原典は小文字の should） | `JwkSet`（`kid` は JWK Set の中を文字列で比べるだけ） | — | 測らない（対応しない機能。部品はヘッダの `jku`・`x5u` を辿らない：`OTR-REQ-RFC7515-4.1.2-1`。`kid` を DB などの検索に使うのは使う側） | `OTR-REQ-RFC7515-4.1.2-1`・`THR-RFC8725-2.9-1` |
| OTR-THR-RFC8725-2.9-2 | 受けたクレームを、確かめずに検索・URL の取得に使わせる（§2.9） | 受けた値を確かめるか無害にする（§3.10。原典は小文字の should） | — | — | 測らない（使う側。部品はクレームを検索や URL の取得に使わない） | `THR-RFC8725-2.9-2` |
| OTR-THR-RFC8725-3.2-1 | RSA-PKCS1 v1.5 の暗号化で、復号の成否から平文を割り出す（§3.2。§2 に脅威の節は無い） | RSA-PKCS1 v1.5 の暗号化を避け、RSAES-OAEP を使う（§3.2 の SHOULD。アプリへの勧め） | `JWE_Rsa15A128CbcHS256_*`・`JWE_RsaOaepAesGcm_*`・`JWE.Decrypt`・`CmnJwtToken.Verify`（`DecryptionAlg`） | `JweRequirementTests.EncryptedKeyErrors_SameResult`・`DecryptKeyError_ProceedsWithRandomCek`・`JwtTokenTests.CmnJwtToken_Verify_DecryptionAlg_OnlyOne`（Framework） | 測る（#819。`CmnJwtToken.Verify` は、`jwe` を渡さなければ、既定で RSA-OAEP だけを受け、RSA1_5 は `DecryptionAlg` で選んだときだけ（そのときは RSA-OAEP を受けない）。RSA1_5 の方式は、使う側が選べるよう残す。詰め物の誤りは、乱数の CEK に差し替えて認証タグで断る（RFC 7516 11.5 の勧め）。誤りを区別しないこと（11.5 の MUST）は `OTR-REQ-RFC7516-11.5-1`。2026/12/15 までは、ヘッダの `alg` で RSA1_5 も受け、詰め物の誤りはその場で `false` だった） | `OTR-REQ-RFC7516-11.5-1`・`THR-RFC8725-3.2-1` |
| OTR-THR-RFC8725-3.2-2 | ECDSA の署名の乱数が予測できると、秘密鍵が割り出される（§3.2。§2 に脅威の節は無い） | 決定的な ECDSA（RFC 6979）で署名する（§3.2 の SHOULD。ライブラリへの勧め） | `JWS_ES*`（.NET の `ECDsa` で署名する） | — | 測らない（設計として取らない。署名は OS の暗号の実装（.NET の `ECDsa`。CNG・OpenSSL）に任せ、乱数は署名のたびに暗号論的な乱数で作る。RFC 6979 は .NET の `ECDsa` に無い。取るなら、署名を BouncyCastle の `HMacDsaKCalculator` で作り直すことが要る） | `THR-RFC8725-3.2-2` |

### 1.1 集計（2026-12-15）

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| RFC 8725 | 18 | 8 | 4 | 0 | 0 | 0 | 6 |

- 一部の Issue は、#819（JWK の `alg` の照合は設定で、既定は切る。MultiPurposeAuthSite#552）・#804（`aud`）・#805（`at+jwt`。既定は見ない）・#811・#812（Discovery からの鍵）
- RFC 9700・OIDC Core §16・RFC 9449 §11・SAML 2.0 は、[`Framework/Authentication/ANALYSIS.threat.md`](../../Framework/Authentication/ANALYSIS.threat.md) の 1〜4 節

---

## 2. 定数時間の比べ方と乱数

原典：RFC 7515 10.1（Key Entropy and Random Values）・10.9（Timing Attacks）、RFC 7518 3.2（HMAC の値は定数時間で比べる）、
品質の羅針盤の観点（[`QUALITY.md`](../../../../../../../QUALITY.md) 4 節の「署名・暗号」：定数時間で比べる（#735）・乱数は暗号論的な生成元か・IV とノンスを使い回さない）。
**どの仕様にも、秘密の値を比べる箇所と、乱数で作る値が散らばっている。** ここでは、部品の中の該当箇所を 1 行ずつ挙げる。
Framework.Authentication の箇所（PKCE・`jti`・SAML の ID など）は、[`Framework/Authentication/ANALYSIS.threat.md`](../../Framework/Authentication/ANALYSIS.threat.md) の 5 節。

### 2.1 定数時間の比べ方

| ID | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|
| OTR-THR-CT-1 | HMAC の JWS の署名の比べにかかる時間の差から、正しい署名を 1 バイトずつ当てる（RFC 7515 10.9） | 計算した HMAC と署名の値を、定数時間で比べる（RFC 7518 3.2 の MUST） | `JWS_HMACSHA.Verify`（`FixedTimeComparer.AreEqual`） | `FixedTimeComparerTests.AreEqual_Bytes_SameAsSequenceEqual`・`AreEqual_DifferentLength_False`・`JwsHmacTests.Rfc7515_A1` | 一部（`OTR-REQ-RFC7518-3.2-3` と同じ。時間はテストで測れないので、`FixedTimeComparer` で比べることはコードを読んで確かめた。#735） | `OTR-REQ-RFC7518-3.2-3`・`OTR-THR-OIDC-16.12-1` |
| OTR-THR-CT-2 | 同上を、メッセージ認証コード（`MsgAuthCode`）で行う | 同上 | `MsgAuthCode.VerifyMAC`（`FixedTimeComparer.AreEqual`） | `MsgAuthCodeTests.VerifyMAC`・`VerifyMAC_TamperedOrNullMac_False` | 一部（同上。#735） | `OTR-THR-CT-1` |
| OTR-THR-CT-3 | 同上を、JWE の `A*CBC-HS*` の認証タグで行う | 定数時間で比べる（QUALITY.md 4 節。#735。RFC 7518 5.2.2.2 は、合わなければ失敗とする手順だけを書き、比べ方は定めない） | `AeadAesCbc.Decrypt`（`FixedTimeComparer.AreEqual`） | `AeadAesCbcTests.Decrypt_TagTampered_Null`・`Decrypt_NullTag_Null` | 一部（同上。#735） | `OTR-REQ-RFC7518-5.2.2.2-1`・RFC 7516 11.5（5.2.2.2 が、タイミング攻撃への対処として参照する） |
| OTR-THR-CT-4 | 同上を、JWE の `A*GCM` の認証タグで行う | 同上 | `AeadAesGcm.Decrypt`（BouncyCastle の `GcmBlockCipher` がタグを確かめる） | `JweRequirementTests.Tampered_Rejected` | 測らない（部品の外。タグを比べるのは暗号のライブラリ） | `OTR-THR-CT-3` |
| OTR-THR-CT-5 | パスワードのハッシュの比べにかかる時間の差から、ハッシュの値を当てる | 定数時間で比べる（QUALITY.md 4 節） | `GetPasswordHashV1.EqualSaltedPassword`・`GetPasswordHashV2.EqualSaltedPassword`・`GetPasswordHashV3.EqualSaltedPassword`・`IndexOfSaltedPassword`（`FixedTimeComparer.AreEqual`。V3 は #830） | `FixedTimeComparerTests.AreEqual_String_SameAsOrdinalEquals` | 一部（同上。#735） | — |
| OTR-THR-CT-6 | RSA・ECDSA の署名の検証、RSA の復号にかかる時間の差から、鍵の手がかりを得る（RFC 7515 10.9・RFC 7516 11.5） | 時間の差を作らない | `JWS_RS*`・`JWS_ES*`・`JWE_*`（.NET の `RSA`・`ECDsa`） | — | 測らない（部品の外。.NET の暗号の実装。RSA1_5 の鍵の誤りの区別は、1 節の `OTR-THR-RFC8725-3.2-1`） | `OTR-THR-RFC8725-3.2-1` |

### 2.2 乱数

| ID | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|
| OTR-THR-RND-1 | 鍵・CEK・IV・ソルトを、予測できる擬似乱数で作り、再現される（RFC 7515 10.1） | 暗号論的な乱数の生成元を使う（must） | `GetPassword.RandomByte`（net10.0 は `RandomNumberGenerator.Fill`、net48 は `RNGCryptoServiceProvider`）・`GetPassword.Generate`・`RandomValueGenerator` | `GetPasswordTests.RandomByte`・`Base64Secrets`・`RandomValueGeneratorTests.GenerateRandomUint_Varies` | 一部（生成元が暗号論的であることは、コードを読んで確かめた（`Public/` に `System.Random` は無い）。テストは長さと、続けて作った値が違うことまで） | — |
| OTR-THR-RND-2 | JWE の CEK・IV を使い回し、GCM の鍵ストリームが重なる（NIST SP 800-38D 8） | 暗号化のたびに、CEK と IV を乱数で作る | `JWE.Create`（`GetPassword.RandomByte`） | `JweRequirementTests.Create_FreshCekAndIv` | 測る | `OTR-REQ-RFC7516-11.1-1` |
| OTR-THR-RND-3 | `Aead*` を直に使う側が、同じ鍵で IV を使い回す | 同じ鍵で IV を重ねない（NIST SP 800-38D 8） | `AeadA*Gcm`・`AeadA*CbcHS*`（CEK と IV を受ける） | — | 測らない（使う側。CEK と IV は呼ぶ側が渡す。JWE の中では `OTR-THR-RND-2`） | `OTR-THR-RND-2` |
| OTR-THR-RND-4 | GCM の IV の長さが 96 ビットでなく、IV を重ねる確率の見積もりが崩れる | `A*GCM` の IV は 96 ビット（RFC 7518 5.3 の REQUIRED） | `JWE.Create`（96 ビットで作る）・`AeadAesGcm`（受ける） | `JweRequirementTests.Create_Shape`・`Gcm_NonStandardIvLength_Decrypts`（`[Observation]`） | 測らない（作る側への要求と読んだ（#756 で施主が決めた）。`OTR-REQ-RFC7518-5.3-1` と同じ。作る側は 96 ビットで作る。受ける側は、ほかの長さでも復号する。IV を重ねる確率は、作る側が決める） | `OTR-REQ-RFC7518-5.3-1` |
| OTR-THR-RND-8 | パスワードから鍵を導出する共通鍵暗号で、IV を使い回す・鍵の導出の反復が少ない | 暗号化のたびに予測できない IV を使う（NIST SP 800-38A 付録 C）。鍵の導出は、乱数のソルトと十分な反復で行う（NIST SP 800-132） | `SymmetricCryptography`（IV をパスワードとソルトから鍵と一緒に導出する。既定のソルト（固定）・反復（1 回）を使うコンストラクタは `[Obsolete]`。安全な使い方（暗号化のたびに乱数のソルト・十分な反復を 3 引数で渡し、ソルトを暗号文と一緒に保存する）をクラスの remarks に書いた） | `SymmetricCryptographyTests.RandomSaltPerEncryption_DifferentCipher`・`Default_SameAsPbkdf2Sha1`（`[Obsolete]` の版も従来の暗号文） | 一部（#821。方式と既定値は既存の暗号文のために変えられない：`ANALYSIS.md` 6 節。安全な使い方は利用者が選ぶ） | `OTR-THR-RND-1` |

### 2.3 集計（2026-12-17）

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| 定数時間の比べ方（2.1） | 6 | 0 | 4 | 0 | 0 | 0 | 2 |
| 乱数（2.2） | 5 | 1 | 2 | 0 | 0 | 0 | 2 |

- **定数時間の「一部」は、時間をテストで測れないため**である（`FixedTimeComparer` の値の結果は `FixedTimeComparerTests` で測り、各箇所がそれで比べることはコードを読んで確かめた。#735）
- 不適合は無い（#821（`SymmetricCryptography` の IV と鍵の導出）は、2026/12/17 に `[Obsolete]` と使い方の文書で「一部」にした）
- 鍵の長さ（RFC 7515 10.1 の「128 ビット以上のエントロピー」）は、乱数の生成元とは別の脅威として、1 節の `OTR-THR-RFC8725-2.2-1`（HMAC・RSA の鍵の長さ。#816 で測るようにした）で受ける
