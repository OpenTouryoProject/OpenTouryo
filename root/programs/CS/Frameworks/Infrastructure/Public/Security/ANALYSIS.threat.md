# ANALYSIS.threat.md — 脅威の一覧と、測るテスト（Public.Security の JOSE と、JWT を確かめる部品）

対象: `Touryo.Infrastructure.Public.Security.Jwt`（`Public/Security/Jwt/`）と、JWT を確かめる `Touryo.Infrastructure.Framework.Authentication` の部品（`CmnJwtToken` など） / 最終更新: 2027-01-02（#756 で作成。#825 で JWE の中の `typ`。#826 でバイト列の口。RFC 8725 と、定数時間の比べ方と乱数の節。#873 で JOSE の各仕様の Security Considerations（3 節）と rfc8725bis（4 節）。#890 で、JSON の文法に合わない入力を断るようにし、不適合の行を測るにした）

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

---

## 3. JOSE の各仕様の Security Considerations（#873）

原典：RFC 7515（JWS）10 節・RFC 7516（JWE）11 節・RFC 7517（JWK）9 節・RFC 7518（JWA）8 節・RFC 7519（JWT）11 節 <https://www.rfc-editor.org/rfc/rfc7515>（ほかも同じ形の URL）。
**節ごとに 1 行を書き、1 節・2 節の行が受け持つものは、その行を関連に書いて、判定を揃える。** 大文字の MUST・SHOULD などは、RFC 7515 10.6・10.12・10.13、RFC 7516 11.5、RFC 7517 9.2、RFC 7518 8.4・8.7・8.8 にだけある（ほかは小文字で、規範ではない）。
ほかの節を指すだけの節（RFC 7515 10.4、RFC 7517 9.4、RFC 7518 8.9〜8.14）は行にせず、指す先の行で受け持つ（下の注）。

| ID | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|
| OTR-THR-RFC7515-10.1-1 | 鍵・乱数のエントロピーが足りず、総当たりで当てられる（RFC 7515 10.1。RFC 7516 11.1 も CEK・IV に同じ） | 128 ビット以上のエントロピーの鍵を、暗号論的な乱数で作る | `GetPassword.RandomByte`・`JWE.Create` | `OTR-THR-RND-1`・`OTR-THR-RFC8725-2.2-1` のテスト | 一部（`OTR-THR-RND-1` と同じ） | `OTR-THR-RND-1`・`OTR-THR-RFC8725-2.2-1` |
| OTR-THR-RFC7515-10.2-1 | 署名の秘密鍵・MAC の鍵が漏れ、なりすまし・改ざんされる（10.2。RFC 7516 11.2 は KEK・CEK） | 鍵を守る | — | — | 測らない（使う側。鍵の保管は使う側） | `OTR-THR-RFC7517-9.2-1` |
| OTR-THR-RFC7515-10.3-1 | 出所の分からない鍵で確かめ、署名者が誰か分からない（10.3） | 鍵の管理で、鍵の出所を確かめる | `RemoteJwkSetStore`（発行者の Discovery から鍵を取る。#811・#812） | `OTR-THR-RFC8725-2.7-1` のテスト | 一部（`OTR-THR-RFC8725-2.7-1` と同じ） | `OTR-THR-RFC8725-2.7-1`・`OTR-THR-RFC7517-9.1-1` |
| OTR-THR-RFC7515-10.5-1 | MAC の署名を、第三者への出所の証明に使う（10.5。RFC 7518 8.10 も同じ） | 署名と MAC の違いを踏まえて、方式を選ぶ | — | — | 測らない（使う側。HS* を選ぶかは使う側） | — |
| OTR-THR-RFC7515-10.6-1 | RSASSA-PKCS1-v1_5 の署名に埋まったハッシュの方式を信じ、弱いハッシュを強いものと偽らせる（10.6） | 署名に埋まった方式が `alg` と合うことを確かめる（MUST） | `JWS_RS*` | `JwsRequirementTests.Rsa_HashInSignatureMustMatchAlg` | 測る | `OTR-REQ-RFC7515-10.6-1` |
| OTR-THR-RFC7515-10.7-1 | 既存の署名を、別の方式のものとして使い回させる（方式の差し替え。10.7） | `alg` を保護するヘッダに入れ、受ける方式を確かめる | 各 `JWS_*` の `Verify`（ヘッダの `alg` を自分の alg と比べる） | `OTR-THR-RFC8725-2.1-1` のテスト | 測る（`OTR-THR-RFC8725-2.1-1` と同じ） | `OTR-THR-RFC8725-2.1-1` |
| OTR-THR-RFC7515-10.8-1 | 第三者が中身を選べる署名で、選んだ平文の攻撃をする（10.8） | 第三者が決められないエントロピーを中身に入れる | — | — | 測らない（使う側。署名する中身は使う側が作る） | — |
| OTR-THR-RFC7515-10.9-1 | 成功と失敗の時間の差から、鍵の手がかりを得る（10.9。RFC 7518 8.13 も同じ） | 時間の差を作らない | `JWS_HMACSHA.Verify`・`AeadAesCbc.Decrypt`（`FixedTimeComparer`） | `OTR-THR-CT-1` のテスト | 一部（`OTR-THR-CT-1` と同じ。RSA・ECDSA は部品の外：`OTR-THR-CT-6`） | `OTR-THR-CT-1`・`OTR-THR-CT-6` |
| OTR-THR-RFC7515-10.10-1 | 署名した中身を送り直す（10.10。原典は範囲の外とする） | 完全性で守った中身に一意の識別子を入れ、受け手が確かめる | — | — | 測らない（使う側。`jti` を覚えるのは使う側） | — |
| OTR-THR-RFC7515-10.11-1 | SHA-1 の証明書の指紋（`x5t`）の衝突で、別の証明書を選ばせる（10.11） | `x5t#S256` を使う | — | — | 測らない（当たらない。部品は `x5t` で証明書を選ばない。`AccessToken.Verify` の `cnf` は `x5t#S256` を読む） | — |
| OTR-THR-RFC7515-10.12-1 | 名前の重なるヘッダで、読み手ごとに違う値を使わせる（10.12） | 重なる名前を断るか、字句の上で最後の値だけを使う（MUST。10.12 が引く 4 節） | `JWS` の `Verify`・`JWE.Decrypt`（Newtonsoft.Json は最後の値を使う） | `JwsRequirementTests.DuplicateHeader_DoesNotUseFirst`・`JweRequirementTests.DuplicateHeader_DoesNotUseFirst` | 測る | `OTR-REQ-RFC7515-4-1`・`OTR-REQ-RFC7516-4-1` |
| OTR-THR-RFC7515-10.12-2 | JSON の文法に合わない入力（一重引用符・引用符の無い名前・末尾のカンマ・コメント）を、読み手ごとに違って読ませる（10.12） | RFC 7159 の JSON の文法に合わない入力は、丸ごと断る（MUST） | `JWS` の `Verify`・`JWE.Decrypt`・`JWS.HasTyp`・JWK と JWK Set の読み込み・`JwtReader`・`RemoteJwkSetStore` が取る JWK Set（Newtonsoft.Json に渡す前に `StrictJson` で確かめる） | `StrictJsonTests.IsValid_NotRfc8259Grammar_False`・`Jwk_Hmac_LenientRejected`・`Jwk_Rsa_LenientRejected`・`Jwk_Ec_LenientRejected`・`JwkSet_LenientRejected`・`HasTyp_LenientHeader_False`・`JwtReader_NotJsonGrammar_Null`・`JwsRequirementTests.HeaderNotJsonGrammar_Rejected`・`JweRequirementTests.HeaderNotJsonGrammar_Rejected`・`RemoteJwkSetStoreTests.WarmUpAsync_JwkSetNotJsonGrammar_NotUsed` | 測る（#890。Newtonsoft.Json は、どれも受け、断る設定を持たないので、元の文字列を RFC 8259 の文法で確かめる。#873 で不適合とした。ヘッダは署名・認証タグで守られるので、弱点としては扱わなかった。JWT のクレームも同じ：`OTR-REQ-RFC7519-7.2-1`） | `OTR-REQ-RFC7515-5.2-3`・`OTR-REQ-RFC7516-5.2-3`・`OTR-REQ-RFC7519-7.2-1` |
| OTR-THR-RFC7515-10.12-3 | 有効な JSON の後ろに余分な文字を続け、読み手ごとに違って読ませる（10.12） | 余分な文字が続く入力を無効とする（MUST） | `JWS` の `Verify` | `JwsRequirementTests.HeaderNotJsonObject_Rejected` | 測る | `OTR-REQ-RFC7515-5.2-3` |
| OTR-THR-RFC7515-10.13-1 | エスケープ・BMP の外の文字で、名前の比べ方を実装ごとに違わせる（10.13） | エスケープを解いた後、そのままの文字で比べる。BMP の外の文字を保って正しく比べる（SHOULD）か、断る（MUST） | `JWS` の `Verify`（.NET の文字列は UTF-16 で、BMP の外の文字を保つ。比べ方は序数） | `JwsRequirementTests.EscapedAlg_ComparedAfterUnescape` | 一部（エスケープは測る。BMP の外の文字を含む名前は測らない） | `OTR-REQ-RFC7515-10.13-1` |
| OTR-THR-RFC7516-11.1-1 | CEK・IV を使い回す・予測できる値で作る（RFC 7516 11.1） | 暗号化のたびに、乱数で作る | `JWE.Create` | `JweRequirementTests.Create_FreshCekAndIv` | 測る（`OTR-THR-RND-2` と同じ） | `OTR-THR-RND-2`・`OTR-REQ-RFC7516-11.1-1` |
| OTR-THR-RFC7516-11.3-1 | 強さの違う方式を組み合わせ、弱い方の強さに落とす（11.3。RFC 7518 8.11 も同じ） | 強さの揃った方式を組み合わせる | `JWE_RsaOaepAesGcm_*`・`JWE_Rsa15A128CbcHS256_*`（alg と enc の組は、クラスごとに決まっている） | — | 測らない（使う側。組を選ぶのは使う側。鍵の長さは `OTR-THR-RFC8725-2.1-4`） | `OTR-THR-RFC8725-2.1-4` |
| OTR-THR-RFC7516-11.4-1 | `alg` を RSA-OAEP から RSA1_5 に替え、受け手を復号のオラクルにする（11.4。RFC 7518 8.12 も同じ） | 形式の誤りを 1 つの誤りとして返す。1 つの鍵を 1 つの alg に限る | `JWE.Decrypt`・`CmnJwtToken.Verify`（`DecryptionAlg`） | `OTR-THR-RFC8725-3.2-1` のテスト | 測る（`OTR-THR-RFC8725-3.2-1` と同じ。1 つの alg に限るのは `OTR-THR-RFC8725-2.1-3` の「一部」） | `OTR-THR-RFC8725-3.2-1`・`OTR-THR-RFC8725-2.1-3` |
| OTR-THR-RFC7516-11.5-1 | 暗号化した鍵の形式・詰め物・長さの誤りを区別させ、時間・応答から平文を割り出す（11.5） | 誤りを区別しない（MUST NOT）。形式の誤りでは乱数の CEK に差し替える | `JWE.Decrypt` | `JweRequirementTests.EncryptedKeyErrors_SameResult`・`DecryptKeyError_ProceedsWithRandomCek`・`CekLength_Rejected` | 測る（#818・#819） | `OTR-REQ-RFC7516-11.5-1` |
| OTR-THR-RFC7517-9.1-1 | 署名されているだけで、出所の確かでない鍵のデータを信じる（RFC 7517 9.1） | 鍵に結び付いた属性（証明書・発行者）で信頼を決める | `RemoteJwkSetStore`・`JwkSet.SelectJwkForVerify`（秘密の値を持つ鍵を信じない。#884） | `JwkRequirementTests.SelectJwkForVerify_AmbiguousOrNotUsable` | 一部（`OTR-THR-RFC8725-2.7-1` と同じ） | `OTR-THR-RFC7515-10.3-1` |
| OTR-THR-RFC7517-9.2-1 | 秘密鍵・共通鍵を、意図しない相手に出す（9.2） | 秘密鍵・共通鍵を、意図しない相手に出さない（MUST） | `RsaPublicKeyConverter`・`EccPublicKeyConverter` の `ParamToJwk`・`JwkOperator.ToPublic`・`IsPublicOnly` | `JwkRequirementTests.PublicJwk_MinimalAndWithoutPrivate` | 測る | `OTR-REQ-RFC7517-9.2-1` |
| OTR-THR-RFC7517-9.3-1 | `e` を持たない RSA の秘密鍵の形で、ブラインディングができず、時間の攻撃を受ける（9.3。RFC 7518 8.14 も同じ） | `n`・`e`・`d` を持つ形を使う | `RsaPrivateKeyConverter`（.NET の `RSAParameters` で扱う） | — | 測らない（部品の外。ブラインディングは .NET の RSA の実装） | `OTR-THR-CT-6` |
| OTR-THR-RFC7518-8.1-1 | 方式が時とともに弱くなる（RFC 7518 8.1。RFC 7515 10.4 も同じ） | 方式を足し・替えられるように作る | alg ごとのクラス・`JwsFactory` | — | 測らない（使う側。どの方式を使うかは使う側が選ぶ。部品は alg ごとのクラスで足せる） | — |
| OTR-THR-RFC7518-8.2-1 | 1 つの鍵を、方式ごとの限度を超えて長く・多く使う（8.2） | 鍵の寿命を NIST SP 800-57 に従って決める | — | — | 測らない（使う側。鍵の更新は使う側） | — |
| OTR-THR-RFC7518-8.3-1 | RSA-PKCS1 v1.5 の既知の弱さ・小さな公開指数を使う（8.3） | RFC 3447 7.2 の制約に従い、小さな公開指数を使わない | `JWE_Rsa15A128CbcHS256_*`（RSA1_5 は使う側が選ぶ） | — | 測らない（使う側。RSA1_5 を選ぶのは使う側。受ける側の対策は `OTR-THR-RFC8725-3.2-1`） | `OTR-THR-RFC8725-3.2-1` |
| OTR-THR-RFC7518-8.4-1 | 同じ AES-GCM の鍵で IV を重ねる・2^32 回を超えて使う（8.4） | 同じ鍵で IV を重ねない（MUST NOT）。同じ鍵を 2^32 回を超えて使わない（MUST NOT） | `JWE.Create`（JWE ごとに CEK と IV を乱数で作るので、1 つの CEK は 1 回だけ使う） | `JweRequirementTests.Create_FreshCekAndIv` | 測る（`Aead*` を直に使う側は `OTR-THR-RND-3`） | `OTR-THR-RND-2`・`OTR-THR-RND-3` |
| OTR-THR-RFC7518-8.5-1 | `none` の JWS を受け、完全性の無い中身を信じる（8.5） | `none` を既定で受けない | 各 `JWS_*` の `Verify`・`CmnJwtToken.Verify` | `JwsRequirementTests.AlgNoneOrMissing_Rejected` | 測る（`OTR-THR-RFC8725-2.1-1` と同じ） | `OTR-THR-RFC8725-2.1-1` |
| OTR-THR-RFC7518-8.6-1 | 大きすぎる鍵を渡し、暗号の処理で資源を使わせる（8.6） | 受ける鍵の長さに上限を持つ | `JwsFactory`（上限は .NET の `RSA` の読み込み） | `JoseKeyLengthTests.Rsa_HugeModulusJwk_NotUsable` | 測る（観測。#878。上限は .NET が決める：Windows の CNG は法 16384 ビット・指数 64 ビットまでを取り込み、最も重い形でも検証は 18 ミリ秒だった（#873 で測った）） | — |
| OTR-THR-RFC7518-8.7-1 | JWK・JWK Set を暗号化するとき、KEK・CEK・IV をそろって使い回す（8.7） | 暗号化のたびに、少なくとも 1 つを新しくする（NOT RECOMMENDED の裏） | `JWE.Create`（CEK と IV を毎回、乱数で作る） | `JweRequirementTests.Create_FreshCekAndIv` | 測る | `OTR-THR-RND-2` |
| OTR-THR-RFC7518-8.8-1 | パスワードから導く鍵を、辞書で破る（8.8） | 十分な長さのパスワードと反復（RECOMMENDED） | — | — | 測らない（対応しない機能。部品は PBES2 を持たない） | — |
| OTR-THR-RFC7519-11.1-1 | 守られていないクレーム・文脈に結び付かないクレームで、信頼の判断をする（RFC 7519 11.1） | 署名・暗号化で守られ、発行者の鍵で確かめたクレームだけを使う | `CmnJwtToken.Verify`・`AccessToken.Verify`・`IdToken.Verify` | `OTR-THR-RFC8725-2.7-1` のテスト | 一部（`OTR-THR-RFC8725-2.7-1` と同じ） | `OTR-THR-RFC8725-2.7-1` |
| OTR-THR-RFC7519-11.2-1 | 暗号化してから署名し、署名を外されて署名者が分からなくなる（11.2） | 署名してから暗号化する | — | — | 測らない（使う側。作る順は使う側が決める。受けた入れ子の両方を確かめることは `OTR-THR-RFC8725-2.3-1`） | `OTR-THR-RFC8725-2.3-1` |

- 行にしない節：RFC 7515 10.4（RFC 7518 8.1 を指す）、RFC 7517 9.4（RFC 7515 10.1）、RFC 7518 8.9（10.1）・8.10（10.5）・8.11（RFC 7516 11.3）・8.12（11.4）・8.13（10.9・11.5）・8.14（RFC 7517 9.3）。RFC 7516 11.2 は RFC 7515 10.2 の行で受け持つ
- **`OTR-THR-RFC7515-10.12-2` は、#873 で不適合とし、#890 で直して測るにした**：RFC 7515 5.2 の手順 3 の要求の行（`OTR-REQ-RFC7515-5.2-3`）も同じ。JWE のヘッダ（`OTR-REQ-RFC7516-5.2-3`）は、#873 では測るとしていたが、同じ穴があった（#890 で直した）

### 3.1 集計（2027-01-02）

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| JOSE の Security Considerations | 31 | 13 | 6 | 0 | 0 | 0 | 12 |

---

## 4. JWT の BCP の改訂（draft-ietf-oauth-rfc8725bis）で足された節・変わった節（#873）

原典：draft-ietf-oauth-rfc8725bis-10 JSON Web Token Best Current Practices（2026-08-21。2027-02-22 まで有効な草案）<https://datatracker.ietf.org/doc/draft-ietf-oauth-rfc8725bis/>。
**RFC 8725 から足された脅威の節（§2.10〜§2.13）と、その対策の節（§3.13〜§3.15）、変わった対策の節（§3.1〜§3.3・§3.10〜§3.12。付録 A）を、1 節と同じ形で当てる。** 変わっていない節は 1 節の行が受け持つ。
**草案なので、RFC になったら、1 節をこの節と合わせて置き換える**（節の番号が変わりうる。ID は、この版の節の番号で付けた）。

| ID | 脅威 | 期待する対策 | 部品 | テスト | 判定 | 関連 |
|---|---|---|---|---|---|---|
| OTR-THR-RFC8725BIS-2.10-1 | PBES2 の反復回数（`p2c`）を大きくして、受け手に計算させる（§2.10） | 反復回数に上限を持ち、その 2 倍より大きい `p2c` を断る（§3.13 の RECOMMENDED） | — | — | 測らない（対応しない機能。部品は PBES2 を持たない） | `OTR-THR-RFC7518-8.8-1` |
| OTR-THR-RFC8725BIS-2.11-1 | `alg` を大文字小文字を区別せずに読み、`noNE` などで `none` の拒否リストをすり抜ける（§2.11） | `alg` などの重要なパラメタは、拒否リストでなく許可リストで確かめる（§3.1。原典は小文字の should） | 各 `JWS_*` の `Verify`（ヘッダの `alg` を、検証器の 1 つの alg と序数で比べる）・`JwsFactory.IsSupported`（扱う alg の一覧と序数で比べる） | `JwtBcpBisTests.AlgNoneCaseVariants_Rejected`・`JoseCaseSensitiveTests.Jws_LowerCaseAlg_False` | 測る（#643 から、大文字小文字を揃えずに比べる） | `OTR-THR-RFC8725-2.1-1` |
| OTR-THR-RFC8725BIS-2.12-1 | `zip` の JWE を展開させ、大きな平文で資源を使わせる（展開の爆弾。§2.12） | 展開した後の大きさに上限を持つ（§3.15 の RECOMMENDED） | `JWE.Decrypt`（`JWE.HasNoZip`。`zip` が在れば、復号も展開もせずに `false`） | `JweRequirementTests.Zip_Rejected` | 測る（#818。展開しないので、上限は要らない。SAML の DEFLATE の上限は `Framework/Authentication/ANALYSIS.threat.md`：#863） | `OTR-THR-RFC8725-2.4-1` |
| OTR-THR-RFC8725BIS-2.13-1 | JSON Serialization で署名を確かめ、クレームは区切りで分けて読む実装に、両方の形に読める入力を渡す（形の取り違え。§2.13） | 読むときに、JWT が正しい形であることを確かめる。ほかの文字、特に波括弧と引用符を含むものは JWT でなく、断る（§3.14 の MUST） | `JWS` の `Verify`（`JWS.IsCompactSerialization`）・`JWE.Decrypt`・`CmnJwtToken.Verify`・`DPoPProof.Verify`（署名を確かめた文字列から、クレームを読む） | `JwtBcpBisTests.FormatConfusion_Jws_Rejected`・`FormatConfusion_Jwe_Rejected`・`JwtThreatTests.CmnJwtToken_Verify_FormatConfusion_Rejected`・`DPoPProofTests.Verify_FormatConfusion_Rejected`（Framework）・`JwsCompactSerializationTests.Jws_Malformed_False`・`JweRequirementTests.Malformed_Rejected` | 測る（部品は JSON Serialization を受けない。`JwtReader` は形を確かめずに読むが、検証の前の判断（鍵を選ぶ）にだけ使う約束：`JwtReader` の remarks） | `OTR-REQ-RFC7515-5.2-1`・`OTR-REQ-RFC7515-5.2-2` |
| OTR-THR-RFC8725BIS-3.1-1 | 受ける alg の組を、呼ぶ側が決められない（§3.1。変わった節：MUST に揃えた） | 受ける alg の組を、呼ぶ側が明に決められる仕組みを持つ（§3.1 の MUST）。`alg`・`enc` が鍵と合うことを確かめる | alg ごとの検証器（`JWS_RS256` など）・`JwsFactory.CreateFromJwk(alg, jwk)`・`DPoPProof.Verify`（`algs`）・`CmnJwtToken.Verify` | `OTR-THR-RFC8725-2.1-2` のテスト | 測る（`OTR-THR-RFC8725-2.1-2` と同じ） | `OTR-THR-RFC8725-2.1-2` |
| OTR-THR-RFC8725BIS-3.1-2 | 1 つの鍵を複数の alg で受ける（§3.1。変わった節） | 1 つの鍵は、ちょうど 1 つの alg で使う（§3.1 の MUST） | `JwsFactory.CreateFromJwk`（`MatchJwkAlg`）・`CmnJwtToken.Verify`（`DecryptionAlg`） | `OTR-THR-RFC8725-2.1-3` のテスト | 一部（`OTR-THR-RFC8725-2.1-3` と同じ。#819） | `OTR-THR-RFC8725-2.1-3` |
| OTR-THR-RFC8725BIS-3.2-1 | ライブラリが、頼まれずに `none` の JWT を作る（§3.2。変わった節：MUST NOT にした） | 呼ぶ側が明に求めなければ、`none` の JWT を作らない（§3.2 の MUST NOT） | — | — | 測らない（対応しない機能。部品は `none` の署名器を持たない。受けないことは `OTR-THR-RFC8725BIS-2.11-1`） | `OTR-THR-RFC8725-2.1-5` |
| OTR-THR-RFC8725BIS-3.2-2 | 曲線を名前に含まない `EdDSA` の alg で、どの曲線で確かめるかを取り違える（§3.2。変わった節：`EdDSA` を非推奨にし、RFC 9864 の名前を勧める） | 完全に定まった alg の名前（`Ed25519` など）を使う | — | — | 測らない（対応しない機能。部品は EdDSA を持たない。RSA-PKCS1 v1.5 の非推奨は `OTR-THR-RFC8725-3.2-1`） | `OTR-THR-RFC8725-3.2-1` |
| OTR-THR-RFC8725BIS-3.3-1 | 復号できたことを、署名を確かめたことと取り違える。署名の無い JWT・JWS・JWE・Nested JWT を見分けずに受ける（§3.3。変わった節） | JWT の暗号の処理をすべて確かめ、どれかが通らなければ JWT 全体を断る（§3.3 の MUST）。受け手が、署名の無い JWT・JWS・JWE・Nested JWT を見分けられる（§3.3 の MUST） | `CmnJwtToken.Verify`（区切りの数で JWS と JWE を見分け、`jwe` を渡せば暗号化を求め、JWE の中は JWS だけを受ける。`none` を受けない） | `JwtTokenTests.CmnJwtToken_Verify_PlainJwsWithJwe`・`CmnJwtToken_Verify_Malformed`・`CmnJwtToken_Verify_NestedJwt`・`JwtThreatTests.NestedJwt_InnerSignatureTampered_Rejected`（Framework） | 測る（`JWE.Decrypt` は中を確かめない。中を確かめるのは `CmnJwtToken.Verify` か使う側：`OTR-THR-RFC8725-2.3-1`） | `OTR-THR-RFC8725-2.3-1` |
| OTR-THR-RFC8725BIS-3.10-1 | 攻撃者が選べる `kid`・`jku`・`x5u` で、サーバに任意の URL を取らせる（SSRF）。名前の解決で内部の宛先を選ばせる（§3.10。変わった節） | `jku`・`x5u` を許した場所だけに限り、名前の解決の結果を確かめる。`kid` を確かめるか無害にする | `JwkSet`（`kid` は JWK Set の中を文字列で比べるだけ）・`RemoteJwkSetStore`（鍵は、発行者の Discovery の `jwks_uri` を https で取る。#811・#812） | — | 測らない（対応しない機能。部品はヘッダの `jku`・`x5u` を辿らない。`OTR-THR-RFC8725-2.9-1` と同じ） | `OTR-THR-RFC8725-2.9-1` |
| OTR-THR-RFC8725BIS-3.11-1 | `typ` の `application/` の有無で、種類の確かめをすり抜ける（§3.11。変わった節） | メディア タイプの値で確かめる受け手は、`/` を含まない `typ` を、前に `application/` が在るものとして扱う（§3.11 の MUST） | `JWS.Verify(jwtString, typ)`・`JWS.HasTyp`・`JWE.Decrypt(jwtString, typ, …)`（`JWS.NormalizeTyp`） | `JwsTypTests.Verify_AtJwt_Match`・`JweTypTests.Decrypt_Match` | 測る | `OTR-THR-RFC8725-2.8-1` |
| OTR-THR-RFC8725BIS-3.11-2 | Nested JWT の外側の `typ` だけを見て、中の JWT の種類を確かめない（§3.11。変わった節） | 明の型の `typ` は、中の JWT に在る（§3.11 の MUST）。受け手は中の `typ` を確かめる | `AccessToken.Verify`（JWE なら、復号して署名を確かめた中の JWS の `typ` を見る。#825） | `AccessTokenVerifyResultTests.NestedJwe_TypOfInnerJws`（Framework） | 一部（`at+jwt` を確かめるのは、`requireAtJwt` を true にしたときだけ：`OTR-THR-RFC8725-2.8-1` と同じ） | `OTR-THR-RFC8725-2.8-1` |
| OTR-THR-RFC8725BIS-3.12-1 | ある種類の JWT を、別の種類の JWT として受けさせる（§3.12。変わった節：明の型の勧めを広げた） | 種類ごとに、互いに排他な確かめの規則にする（§3.12 の MUST） | `OTR-THR-RFC8725-2.8-1` の部品 | `OTR-THR-RFC8725-2.8-1` のテスト | 一部（`OTR-THR-RFC8725-2.8-1` と同じ。#805） | `OTR-THR-RFC8725-2.8-1` |

- 変わった節のうち、§3.6（圧縮）の文言の直しは、対策が同じなので 1 節の `OTR-THR-RFC8725-2.4-1` が受け持つ
- **不適合は無い。** 形の取り違え（§3.14 の MUST）は、区切りの数を変えずに波括弧・引用符で包んだ入力を、部品のテストで新たに測った（#873）

### 4.1 集計（2027-01-02）

| 節 | 脅威 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| rfc8725bis の足された節・変わった節 | 13 | 6 | 3 | 0 | 0 | 0 | 4 |
