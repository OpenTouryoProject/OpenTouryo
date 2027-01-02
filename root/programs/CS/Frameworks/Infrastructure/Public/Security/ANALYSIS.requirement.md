# ANALYSIS.requirement.md — 仕様の要求の一覧と、受け持つテスト（Public.Security の JOSE）

対象: `Touryo.Infrastructure.Public.Security.Jwt`（`Public/Security/Jwt/`） / 最終更新: 2027-01-02（#756 で作成。JWS と JWA の署名の節・JWK と JWK Thumbprint の節・JWE と JWA の暗号の節。UTF-8 の行は脅威の一覧から直した。#826 で、本文・平文を任意のオクテット列として扱う行を足した。#873 で、JSON の文法の行を不適合にした。#890 で直して測るにした）

上位: [`Public/Security/ANALYSIS.md`](ANALYSIS.md) / 品質の羅針盤: [`QUALITY.md`](../../../../../../../QUALITY.md) 1 節（リスク「高」）
対になる一覧: [`Framework/Authentication/ANALYSIS.requirement.md`](../../Framework/Authentication/ANALYSIS.requirement.md)（JWT の検証・OAuth 2.0・OIDC・SAML 2.0） / 脅威の一覧: [`ANALYSIS.threat.md`](ANALYSIS.threat.md)

**仕様の MUST・MUST NOT・SHALL を 1 行 1 要求で抜き出し、部品のどのクラスとメソッドが受け持つか、どのテストで測るかを対応させる。**
書き方（ID・判定・テストの根拠）は、対になる一覧の「書き方」と同じである。ここでは、違うところだけを書く。

- **本書は公開ファイルである。** 未修正のセキュリティの弱点は書かない（[`AGENTS.md`](../../../../../../../AGENTS.md)「セキュリティの指摘は、公開される前に確認を取る」）
- **要求の文面は、原典の要旨を日本語で書く。** 正は原典である（各節の冒頭に版と URL）
- **テスト**の列のクラスは、`TestPublic/Security/Jwt/` の下（`JwsTypTests`・`FixedTimeComparerTests` は `TestPublic/Security/`）
- **JWT のクレームの検証**（`iss`・`aud`・`exp` など。RFC 7519 4.1・7.2）は、受け持つ部品が `Framework.Authentication` にあるので、対になる一覧の 2 節に書いた

---

## 1. JWS と JWA の署名

原典：IETF の RFC 7515（JSON Web Signature）<https://www.rfc-editor.org/rfc/rfc7515>・
RFC 7518（JSON Web Algorithms）の 3 節 <https://www.rfc-editor.org/rfc/rfc7518>。
別の実装の例は RFC 7520（JOSE Cookbook）の 4 節 <https://www.rfc-editor.org/rfc/rfc7520>（4.1〜4.4。6 の入れ子の中の JWS も）。
外部のテスト ベクタは Project Wycheproof の JOSE のもの（`WycheproofJoseTests`。#880。ベクタと振る舞いが違う件は、テストの `KnownDeviations` に理由の Issue と並べた）。
ID の `<仕様>` は `RFC7515`・`RFC7518`。

**部品が持つもの**：JWS の Compact Serialization の作成と検証（`JWS_HS*`・`JWS_RS*`・`JWS_PS*`・`JWS_ES*` の `Create`・`Verify`、`JWS.Verify(jwtString, typ)`。ペイロードをバイト列で渡す `Create(byte[])` と、検証してバイト列で返す `Verify(jwtString[, typ], out byte[])`：#826）、alg から検証器を作る口（`JwsFactory`）、JWK Set から kid で鍵を引く口（`JwkSet.GetJwkObject`）。
**部品が持たないもの**：JWS JSON Serialization（RFC 7515 7.2）、署名の無い JWS（alg が `none`）の作成と受け入れ、ヘッダの `jku`・`x5u`・`x5c`・`jwk` から鍵を取ること（鍵は呼び出し側が渡す。DPoP の証明のヘッダの `jwk` は、`Framework.Authentication` の `DPoPProof` が取り出す）、`cty` による入れ子の JWT。
**後の段**：JWK・JWK Thumbprint（2 節）、JWE（RFC 7516）・JWA の暗号（RFC 7518 4・5 節）。

### 1.1 検証する役（`Verify`、`JwsFactory.CreateFromJwk`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC7515-5.2-1 | Compact Serialization は、3 つの部分をちょうど 2 つの `.` で区切る | `Verify`（`JWS.IsCompactSerialization`） | `JwsCompactSerializationTests.Jws_Malformed_False`・`Jws_NullOrEmpty_False`・`Jws_EmptyPayload_True`（空の本文は受ける） | 測る（#814。区切りがちょうど 2 つでなければ、例外でなく `false`） |
| OTR-REQ-RFC7515-5.2-2 | ヘッダ・本文・署名の base64url は、改行・空白・ほかの文字を含まない（手順 2・6・7。RFC 7515 2 は末尾の `=` を除く） | `Verify`（`JWS.IsCompactSerialization`。`CustomEncode.FromBase64UrlString` は寛容なので、その前に確かめる） | `JwsCompactSerializationTests.Jws_Malformed_False`・`Jws_NonCanonicalBase64Url_False` | 測る（#814。`A-Z`・`a-z`・`0-9`・`-`・`_` 以外の文字（`=`・`+`・`/`・空白・改行）と、4 で割って 1 余る長さを、例外でなく `false`。最後の文字の使われないビットが 0 でない非正規な書き方も `false`：RFC 4648 3.5。#886） |
| OTR-REQ-RFC7515-5.2-3 | ヘッダは、UTF-8 の、完全に有効な JSON のオブジェクトである。JSON の後ろに余分な文字が続けば無効（RFC 7515 10.12 も同じ） | `Verify` | `JwsRequirementTests.HeaderNotJsonObject_Rejected`・`JoseThreatTests.Jws_NonUtf8Header_Rejected`・`Jws_InvalidUtf8Header_Rejected`（HS256・RS256）・`Jws_InvalidUtf8Header_Rejected_Es256`・`HeaderNotJsonGrammar_Rejected` | 測る（JSON の文法に合わない入力（一重引用符・引用符の無い名前・末尾のカンマ・コメント・BOM）は、Newtonsoft.Json が受けるので、渡す前に `StrictJson` で RFC 8259 の文法を確かめて断る（#890。#873 で不適合とした）。壊れた UTF-8 は、置き換え文字にせず `false` で断る（#820。`JWS.TryDecodeUtf8`。`Verify(jwt, typ)` も同じ）。UTF-16・UTF-32 も断る。JSON でないものは、今も例外で断る（断り方は仕様が決めない。テストは例外の型を見ない）） |
| OTR-REQ-RFC7515-4-1 | ヘッダの名前が重なれば、断るか、字句の上で最後の値を使う | `Verify`（Newtonsoft.Json） | `JwsRequirementTests.DuplicateHeader_DoesNotUseFirst` | 測る（前の値を使わないこと。断るか最後の値を使うかは、仕様がどちらも許すので確かめない） |
| OTR-REQ-RFC7515-4-2 | この仕様に無いヘッダは、`crit` に挙げていなければ、分からなくても無視する | `Verify` | `JwsRequirementTests.UnknownHeader_Ignored` | 測る |
| OTR-REQ-RFC7515-4.1.11-1 | `crit` は分かって処理しなければならず、挙げた拡張が分からなければ、JWS は無効（5.2 の手順 5） | `Verify`（`JWS.HasUnderstoodCritOrNone`） | `JoseCritTests.Jws_Crit_Rejected`・`JwtAssertionTests.Rsa_RejectsCrit` | 測る（#813。部品が理解する拡張は無いので、`crit` が在れば、値の形に関わらず `false`） |
| OTR-REQ-RFC7515-4.1.1-1 | `alg` は大文字小文字を区別する | `Verify` | `JoseCaseSensitiveTests.Jws_LowerCaseAlg_False`・`Jws_LowerCaseAlg_Es256_False` | 測る（#643） |
| OTR-REQ-RFC7515-5.2-8 | `alg` は在らなければならず、署名は `alg` が表す方式で検証する | `Verify` | `JwsRequirementTests.AlgNoneOrMissing_Rejected`・`JwsHmacTests.DifferentAlg_False`・`JwsEcdsaParamTests.DifferentAlg_False` | 測る（検証器は自分の alg だけを受ける） |
| OTR-REQ-RFC7515-5.2-10 | 署名が検証できなければ、JWS は無効 | `Verify` | `JwsRequirementTests.Rfc7520_Verify`・`JwsEcdsaParamTests.Es256_Param` ほか | 測る |
| OTR-REQ-RFC7515-10.6-1 | 署名の値に埋まったアルゴリズムの情報（RSASSA-PKCS1-v1_5 のハッシュ）が、`alg` と合うことを確かめる | `JWS_RS*` | `JwsRequirementTests.Rsa_HashInSignatureMustMatchAlg` | 測る |
| OTR-REQ-RFC7515-10.13-1 | ヘッダの名前と `alg` は、エスケープを解いた後、そのままの文字で比べる | `Verify` | `JwsRequirementTests.EscapedAlg_ComparedAfterUnescape` | 測る |
| OTR-REQ-RFC7515-4.1.4-1 | `kid` は大文字小文字を区別する（RFC 7517 4.5 も同じ） | `JwkSet.GetJwkObject` | `JwsRequirementTests.Kid_CaseSensitive` | 測る |
| OTR-REQ-RFC7515-4.1.9-1 | `typ` はメディア タイプとして比べる（大文字小文字を区別しない。`application/` が無ければ付けたものとする） | `JWS.Verify(jwtString, typ)` | `JwsTypTests.Verify_AtJwt_Match`・`Verify_TokenWithApplicationPrefix_Match` | 測る（`Verify(jwtString)` は `typ` を照合しない：remarks。#611） |
| OTR-REQ-RFC7515-4.1.2-1 | `jku` の JWK Set の取得は、TLS でサーバを確かめる（`x5u` も同じ：4.1.5。`x5c` は証明書の連なりを確かめる：4.1.6） | — | — | 測らない（部品はヘッダの `jku`・`x5u`・`x5c` から鍵を取らない） |
| OTR-REQ-RFC7515-4.1.10-1 | `cty` が `JWT` なら、本文は入れ子の JWT | — | — | 測らない（部品は入れ子の JWT を扱わない。使う側。作る側は `JWSHeader.cty` で設定できる（既定は出さない。#826）が、検証は `cty` を見ない：`JwsRequirementTests.Header_Cty`） |
| OTR-REQ-RFC7515-2-1 | 本文（JWS Payload）は任意のオクテット列である（2 の定義。UTF-8 の文字列に限らない） | `JWS.Verify(jwtString[, typ], out byte[])` | `JwsRequirementTests.Rfc7520_VerifyBytes`（RFC 7520 4.1 の本文のオクテット列）・`Bytes_RoundTrip`・`Bytes_Typ` | 測る（#826。検証が通ったときだけ、本文を base64url から戻して返し、UTF-8 として確かめない。2026-12-19 より前は、検証の口が本文を返さず、利用者が自分で戻していた） |
| OTR-REQ-RFC7518-3.2-1 | HS256・HS384・HS512 は、SHA-256・384・512 の HMAC | `JWS_HS*` | `JwsHmacTests.Rfc7515_A1`（RFC 7515 付録 A.1 の HS256）・`JwsRequirementTests.Rfc7520_4_4_HS256`（RFC 7520 4.4） | 一部（HS384・HS512 は、作った JWS を自分で検証するだけ：`JwsHmacTests.CreateAndVerify`） |
| OTR-REQ-RFC7518-3.2-2 | HMAC の鍵は、ハッシュの出力の大きさ以上でなければならない（HS256 なら 256 ビット） | `JWS_HS*`（`JwsFactory.GetMinHmacKeyBytes`） | `JoseKeyLengthTests.Hmac_ShortKey_Throws` | 測る（#816。短い鍵は、鍵から作る版・JWK から作る版とも、作るときに `ArgumentException`） |
| OTR-REQ-RFC7518-3.2-3 | HMAC の値と署名の値は、定数時間で比べる | `JWS_HMACSHA.Verify` | `FixedTimeComparerTests` | 一部（`FixedTimeComparer.AreEqual` で比べることは、コードを読んで確かめた。#735） |
| OTR-REQ-RFC7518-3.3-1 | RS256・RS384・RS512 は、SHA-256・384・512 の RSASSA-PKCS1-v1_5 | `JWS_RS*` | `JwsRequirementTests.Rfc7520_Verify`（RFC 7520 4.1 の RS256）・`JwsRsaTests.SignAndVerify` | 測る（RS384・RS512 は自分で作った JWS だけ） |
| OTR-REQ-RFC7518-3.3-2 | RSA の鍵は 2048 ビット以上でなければならない（RFC 7518 3.5 の PS* も同じ） | `JWS_RS*`・`JWS_PS*`、`JwsFactory.HasAcceptableKeyLength` | `JwsFactoryTests.HasAcceptableKeyLength`・`HasAcceptableKeyLength_RsaParameters`・`JoseKeyLengthTests.Rsa_Param_ShortKey_Throws`・`Rsa_Xml_ShortKey_Throws`・`Rsa_X509_ShortKey_Throws` | 測る（#816。署名器・検証器は、鍵（`RSAParameters`・XML・証明書）が 2048 ビットより短ければ、作るときに `ArgumentException`。相手が選ぶ JWK は `HasAcceptableKeyLength` で `false`：#749） |
| OTR-REQ-RFC7518-3.4-1 | ES256・ES384・ES512 は、P-256・P-384・P-521 と SHA-256・384・512 の ECDSA | `JWS_ES*` | `JwsRequirementTests.Rfc7520_Verify`（RFC 7520 4.3 の ES512）・`JwsEcdsaParamTests.Es256_Param` ほか | 測る |
| OTR-REQ-RFC7518-3.4-2 | ECDSA の署名の値は R と S を連ねた固定の長さ（ES256 なら 64 オクテット）。違えば検証は失敗する | `JWS_ES*` | `JwsRequirementTests.Es256_SignatureNot64Octets_Rejected` | 測る（長い・短い・DER の形を断る） |
| OTR-REQ-RFC7518-3.4-3 | 鍵の曲線が alg に合わなければ使わない（ES256 は P-256） | `JwsFactory.IsSameKeyType`・`CreateFromJwk` | `JwsFactoryTests.IsSameKeyType_RejectsAlgorithmConfusion` | 測る |
| OTR-REQ-RFC7518-3.5-1 | PS256・PS384・PS512 は、MGF1 に同じハッシュを使い、ソルトをハッシュの出力と同じ長さにした RSASSA-PSS | `JWS_PS*` | `JwsRequirementTests.Rfc7520_Verify`（RFC 7520 4.2 の PS384・6 の PS256） | 測る（PS512 は自分で作った JWS だけ） |
| OTR-REQ-RFC7518-3.6-1 | 既定で、署名の無い JWS（alg が `none`）を受けない | `Verify`・`JwsFactory` | `JwsRequirementTests.AlgNoneOrMissing_Rejected` | 測る（`none` を受ける検証器は無い） |
| OTR-REQ-RFC7515-7.2-1 | JWS JSON Serialization の `payload`・`signatures` などの決まり | — | — | 測らない（部品は Compact Serialization だけ） |

### 1.2 署名する役（`Create`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC7515-7.1-1 | Compact Serialization は、ヘッダ・本文・署名の base64url（末尾の `=` が無い）を `.` で連ねる | `Create` | `JwsRequirementTests.Create_CompactSerialization` | 測る |
| OTR-REQ-RFC7515-4.1.1-2 | ヘッダに `alg` を入れ、署名の方式を正しく表す | `Create` | `JwsEcdsaParamTests.Es256_Param` ほか（作った JWS の `alg`） | 測る |
| OTR-REQ-RFC7518-3.4-4 | ECDSA の R と S は、先頭の 0 のオクテットを省かない（固定の長さ） | `JWS_ES*` | `JwsRequirementTests.Es256_SignatureNot64Octets_Rejected`（作った署名が 64 オクテット） | 測る |
| OTR-REQ-RFC7515-4.1.11-2 | `crit` に、この仕様の名前・重なる名前・ヘッダに無い名前・空の配列を入れない | — | — | 測らない（部品は `crit` を作らない） |
| OTR-REQ-RFC7518-3.6-2 | 署名の無い JWS の署名の値は空 | — | — | 測らない（部品は `none` の JWS を作らない） |
| OTR-REQ-RFC7515-2-2 | 本文（JWS Payload）は任意のオクテット列である（2 の定義） | `JWS_HS*`・`JWS_RS*`・`JWS_PS*`・`JWS_ES*` の `Create(byte[])` | `JwsRequirementTests.Bytes_RoundTrip`（HS256・RS256・ES256）・`StringAndBytes_SameJws` | 測る（#826。2026-12-19 より前は `Create(string)` だけで、本文は文字列を UTF-8 にしたものに限られた。`Create(string)` は今も同じ JWS を作る） |

### 1.3 集計（2027-01-02）

| 節 | 要求 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| 検証する役 | 27 | 22 | 2 | 0 | 0 | 0 | 3 |
| 署名する役 | 6 | 4 | 0 | 0 | 0 | 0 | 2 |

- 不適合は無い（`OTR-REQ-RFC7515-5.2-3`：JSON の文法に合わない入力を受けていた。#873 で見つけ、#890 で直した。ヘッダは署名・認証タグで守られるので、弱点としては扱わなかった。ほかは #814・#813 で直した）
- 形の壊れた JWS（区切りの数・base64url の文字が違う）・UTF-8 として正しくないヘッダは、`false` で断る（#814・#820）。ヘッダが JSON のオブジェクトでない JWS は、今も例外で断る。仕様は断り方を決めていないので、不適合にはしない
- **次は JWK・JWK Thumbprint**（RFC 7517・RFC 7638。2 節）と **JWE**（RFC 7516・RFC 7518 4・5 節）

---

## 2. JWK と JWK Thumbprint

原典：IETF の RFC 7517（JSON Web Key）<https://www.rfc-editor.org/rfc/rfc7517>・
RFC 7518（JSON Web Algorithms）の 6 節 <https://www.rfc-editor.org/rfc/rfc7518>・
RFC 7638（JWK Thumbprint）<https://www.rfc-editor.org/rfc/rfc7638>。
別の実装の例は RFC 7520（JOSE Cookbook）の 3 節。
ID の `<仕様>` は `RFC7517`・`RFC7518`・`RFC7638`。

**部品が持つもの**：JWK と鍵のパラメタの変換（`RsaPublicKeyConverter`・`RsaPrivateKeyConverter`・`EccPublicKeyConverter`・`EccPrivateKeyConverter` の `ParamToJwk`・`JwkToParam`、`JWS_HS*` の `JWK`・`Init(jwkString)`）、JWK から検証器を作る口（`JwsFactory.CreateFromJwk`）、JWK Set のファイル（`JwkSet`）、JWK の指紋と公開鍵だけの JWK（`JwkOperator`）。
**部品が持たないもの**：`key_ops` を作ること（読むときは、在れば確かめる。#884）、JWK の `x5u`・`x5c`・`x5t`・`x5t#S256`（作らず、読まない）、JWK・JWK Set の暗号化（RFC 7517 7・8）。`kid` の比べ方は 1 節（`OTR-REQ-RFC7515-4.1.4-1`）に書いた。相手の `jwks_uri` から取る JWK Set（`RemoteJwkSetStore`）は、対になる一覧の 5 節に書いた。

### 2.1 鍵を読む役（`JwkToParam`・`JwsFactory.CreateFromJwk`・`JwkSet.LoadJwkSet`・`JWS_HS*` の `Init(jwkString)`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC7517-4-1 | JWK のメンバの名前が重なれば、断るか、字句の上で最後の値を使う | `EccPublicKeyConverter.JwkToParam(string)`（Newtonsoft.Json） | `JwkRequirementTests.DuplicateMember_DoesNotUseFirst` | 測る（文字列から読む口で、前の値を使わないこと。`JObject` を受ける口は、読むのが呼び出し側） |
| OTR-REQ-RFC7517-5-3 | JWK Set のメンバの名前が重なれば、断るか、字句の上で最後の値を使う | `JwkSet.LoadJwkSet`・`JwkSet.ParseJwkSet`（`JwkSetStore` も使う） | `JwkRequirementTests.JwkSet_DuplicateKeys_UsesLast` | 測る（最後の `keys` だけを使う。2026-12-16 より前は、両方の配列の JWK を連ねて読んでいた。#817） |
| OTR-REQ-RFC7517-4-2 | 分からないメンバは無視する（JWK Set も同じ：5） | 変換器・`JwsFactory.CreateFromJwk`・`JwkSet`・`JwkOperator.Thumbprint`・`JWS_HS*` の `Init(jwkString)` | `JwkRequirementTests.UnknownMember_Ignored`・`UnknownNonStringMember_Ignored_EcPrivate`・`UnknownNonStringMember_Ignored_EcCng`・`JwkOperatorTests.Thumbprint_Rfc7638Example`・`JwsHmacTests.Jwk_UseAndAlgOptional` | 測る（`JWS_HS*` の `Init(jwkString)`・`EccPrivateKeyConverter.JwkToParam(string)`・`EccPublicKeyConverter.JwkToCng(string)` は、2026-12-16 より前は、値が配列・オブジェクトのメンバ（`key_ops` など）で `JsonReaderException` だった。#817） |
| OTR-REQ-RFC7517-4.1-1 | `kty` は在らなければならず、大文字小文字を区別する。鍵の種類で、使うメンバが決まる | `JwsFactory.IsSameKeyType`・変換器の `JwkToParam` | `JoseCaseSensitiveTests.Jwk_Rsa_LowerCaseKty_Throws`・`JwsFactoryTests.IsSameKeyType_RejectsAlgorithmConfusion` | 一部（`JwsFactory.CreateFromJwk` は `kty`・`crv` を確かめる。`EccPublicKeyConverter.JwkToParam` は `kty` を見ない。`RsaPublicKeyConverter.JwkToParam` は、`kty` が無いと `NullReferenceException`） |
| OTR-REQ-RFC7517-4.2-1 | `use` の値（`sig`・`enc`）は大文字小文字を区別する | `JWS_HS*` の `Init(jwkString)` | `JoseCaseSensitiveTests.Jwk_Hmac_WrongCase_Throws` | 測る（`use` は任意で、無ければ受ける：`JwsHmacTests.Jwk_UseAndAlgOptional`。2026-12-16 より前は必須だった。#817。RSA・EC の読み手も、2026-12-31 から `use` を見る：`OTR-REQ-RFC7517-4.2-2`） |
| OTR-REQ-RFC7517-4.2-2 | `use` が在れば、その鍵の使い方である。署名の検証には `sig` の鍵だけを使う | `JWS_HS*` の `Init(jwkString)`・`JwsFactory.CreateFromJwk`（`IsUsableForVerify`） | `JwkRequirementTests.UseKeyOps_Accepted`・`UseKeyOps_Rejected`・`WycheproofJoseTests.Jws_Verify`（rejectWrongUse・rejectsWrongUse） | 測る（#884。`use` が `sig` でない JWK からは検証器を作らない。2026-12-31 までは、RSA・EC の JWK は `use` を見ず、暗号化用の鍵でも検証器を作っていた） |
| OTR-REQ-RFC7517-4.4-1 | JWK の `alg` は大文字小文字を区別する | `JWS_HS*` の `Init(jwkString)` | `JoseCaseSensitiveTests.Jwk_Hmac_WrongCase_Throws` | 測る（HS の JWK だけ。`alg` は任意で、無ければ受ける：`JwsHmacTests.Jwk_UseAndAlgOptional`。2026-12-16 より前は必須だった。#817。RSA・EC の読み手は、既定では JWK の `alg` と照合しない：`JwsFactory.MatchJwkAlg`（#819）） |
| OTR-REQ-RFC7517-4.3-1 | `key_ops` の値を重ねない。`use` と両方を使うなら、意味を合わせる | `JwsFactory.CreateFromJwk`（`IsUsableForVerify`） | `JwkRequirementTests.UseKeyOps_Accepted`・`UseKeyOps_Rejected`・`WycheproofJoseTests.Jws_Verify`（rejectWrongKeyOps） | 測る（#884。RSA・EC の JWK は、`key_ops` が在れば、文字列の配列で、重ならず、`verify` を含み、`use` と両方在れば暗号化の値を含まないときだけ、検証器を作る。部品は `key_ops` を作らない。秘密鍵から公開鍵を作る `JwkOperator.ToPublic` は、`key_ops` の秘密鍵の操作（`sign` など）を、対になる公開鍵の操作（`verify` など）に写す：`JwkOperatorTests.ToPublic_KeyOps`。HS の JWK の読み手は `key_ops` を見ない（署名にも検証にも使う鍵なので）。2026-12-31 までは、どの読み手も `key_ops` を見なかった） |
| OTR-REQ-RFC7517-4.5-1 | 鍵の組の中では、鍵ごとに違う `kid` を使うべき（kty の違う鍵が同じ `kid` を持つことはある）。`kid` は大文字小文字を区別する | `JwkSet.GetJwkObject(jwkSet, kid, alg)`・`SelectJwkForVerify`（Framework の `JwkSetStore`・`RemoteJwkSetStore.GetJwkAsync(jwkSetUrl, kid, alg, httpClient)` が使う） | `JwkRequirementTests.SelectJwkForVerify_ByAlg`・`SelectJwkForVerify_AmbiguousOrNotUsable`・`RemoteJwkSetStoreTests.GetJwkAsync_KidAndAlg` | 測る（#884。署名の検証の鍵は、`kid` と `alg` に合い、`use`・`key_ops` が検証を表し、秘密の値を持たない鍵が、ちょうど 1 本のときだけ選ぶ。2 本以上なら曖昧として選ばない。共通鍵（HS*）は選ばない。2026-12-31 までは、Framework の検証の口も、`kid` が最初に合った鍵を引いていた。`GetJwkObject(jwkSet, kid)` と、discovery・Issuer から引く `RemoteJwkSetStore` の口は、今も最初に合った鍵を返す） |
| OTR-REQ-RFC7517-4.6-1 | `x5u`・`x5c` の証明書の鍵は、JWK の鍵と合う。`x5u` は TLS で取る（4.7〜4.9 も同じ） | — | — | 測らない（部品は JWK の `x5*` を使わない） |
| OTR-REQ-RFC7517-5-1 | JWK Set は `keys` のメンバ（JWK の配列）を持つ | `JwkSet.LoadJwkSet` | `JwkSetTests.Save_And_Load` | 一部（`keys` の無い JWK Set は、空の JWK Set として読む） |
| OTR-REQ-RFC7518-6.2.1.1-1 | `crv` は `P-256`・`P-384`・`P-521` | `EccKeyConverter` | `EccKeyConverterTests.Public_RoundTrip` | 測る |
| OTR-REQ-RFC7518-6.2.1.2-1 | EC の `x`・`y` の長さは、曲線の座標の大きさそのもの（先頭の 0 を省かない。6.2.1.3 も同じ） | `EccPublicKeyConverter`・`JwsFactory.CreateFromJwk` | `JwkRequirementTests.Ec_CoordinatesFullLength`（RFC 7520 3.1 の P-521）・`EccKeyConverterTests.GetCrvStringFromXCoordinate` | 測る（作る JWK は省かない。先頭の 0 を省いた `x` からは検証器を作らない：`JwkRequirementTests.Ec_ShortCoordinate_NotAccepted`。受ける側の扱いは仕様が決めないので、観測） |

### 2.2 鍵を作る役（`ParamToJwk`・`JWS_HS*` の `JWK`・`JwkSet.SaveJwkSet`・`JwkOperator.ToPublic`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC7517-4-3 | JWK は JSON（RFC 7159）のオブジェクト | `JWS_HS*` の `JWK`・変換器の `ParamToJwk` | `RsaKeyConverterTests.JwkRoundTrip_AndVerify` ほか（変換器）・`JwkRequirementTests.HmacJwk_IsJsonObject` | 測る（`JWS_HS*` の `JWK` は、2026-12-16 より前は一重引用符で囲んだ文字列で、JSON でなかった。#817） |
| OTR-REQ-RFC7518-6.3.1-1 | RSA の `n`・`e` は Base64urlUInt（値を表す最小のオクテット：2） | `RsaPublicKeyConverter.ParamToJwk` | `JwkRequirementTests.PublicJwk_MinimalAndWithoutPrivate` | 一部（`RSAParameters` の値をそのまま出す。.NET が書き出す `Modulus`・`Exponent` は先頭に 0 を付けないので、最小になる。先頭に 0 の付いた値を渡せば、そのまま出す） |
| OTR-REQ-RFC7518-6.3.2-1 | RSA の秘密鍵は `d` を持ち、ほかの秘密の項目を 1 つでも入れるなら、`oth` を除くすべてを入れる | `RsaPrivateKeyConverter.ParamToJwk` | `JwkRequirementTests.PrivateJwk_Members` | 測る |
| OTR-REQ-RFC7518-6.2.2.1-1 | EC の `d` の長さは、曲線の位数の大きさそのもの | `EccPrivateKeyConverter.ParamToJwk` | `JwkRequirementTests.PrivateJwk_Members` | 測る（P-256。先頭が 0 の `d` も 32 オクテットのまま） |
| OTR-REQ-RFC7518-6.4.1-1 | 共通鍵（`oct`）は、鍵の値を `k` に base64url で入れる | `JWS_HS*` の `JWK` | `JwsHmacTests.Jwk_RoundTrip` | 測る（根拠の無いテストを読んで判定した） |
| OTR-REQ-RFC7517-9.2-1 | 秘密鍵・共通鍵は、意図しない相手に出さない | `RsaPublicKeyConverter`・`EccPublicKeyConverter` の `ParamToJwk`、`JwkOperator.ToPublic`・`IsPublicOnly` | `JwkRequirementTests.PublicJwk_MinimalAndWithoutPrivate`・`JwkOperatorTests.PublicOnly` | 測る（公開鍵の変換器は、秘密鍵のパラメタを渡されても、秘密の項目を出さない。どの JWK を出すかは使う側） |
| OTR-REQ-RFC7517-5-2 | 作る JWK Set は `keys` の配列を持つ | `JwkSet.SaveJwkSet` | `JwkSetTests.Save_And_Load` | 測る |
| OTR-REQ-RFC7517-7-1 | JWK を JWE で暗号化するなら、`cty` を `jwk+json` にする（JWK Set は `jwk-set+json`：8） | — | — | 測らない（部品は JWK を暗号化しない） |

### 2.3 JWK Thumbprint（`JwkOperator.Thumbprint`、変換器が作る `kid`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC7638-3-1 | 必須のメンバだけを、名前の辞書順に、空白も改行も入れずに並べた JSON の UTF-8 をハッシュする | `JwkOperator.Thumbprint`・`RsaPublicKeyConverter.ParamToJwk`（`kid`） | `JwkOperatorTests.Thumbprint_Rfc7638Example`（RFC 7638 3.1 の例）・`RsaKeyConverterTests.ParamToJwk_KidIsThumbprint` | 測る |
| OTR-REQ-RFC7638-3.2-1 | EC で使うメンバは `crv`・`kty`・`x`・`y` | `JwkOperator.Thumbprint`・`EccPublicKeyConverter`（`kid`） | `JwkOperatorTests.Thumbprint_EcFixedValue`・`EccKeyConverterTests.Kid_IsThumbprint` | 測る |
| OTR-REQ-RFC7638-3.2-2 | `oct` で使うメンバは `k`・`kty` | `JwkOperator.Thumbprint` | `JwkRequirementTests.Thumbprint_Oct` | 測る |
| OTR-REQ-RFC7638-3.2.1-1 | 秘密鍵の JWK の指紋は、公開鍵のメンバだけで計算する（公開鍵の指紋と同じ） | `JwkOperator.Thumbprint` | `JwkOperatorTests.Thumbprint_Ec`・`PublicOnly` | 測る（根拠の無いテストを読んで判定した） |
| OTR-REQ-RFC7638-3.3-1 | メンバの名前と値は、エスケープせずに表す（エスケープの要る値の指紋は、仕様が定めない） | `JwkOperator.Thumbprint` | — | 測らない（RSA・EC・`oct` のメンバの値は base64url で、エスケープの要る文字を含まない） |
| OTR-REQ-RFC7638-3.3-2 | 整数のメンバは、小数部・指数部の無い JSON の数で表す | — | — | 測らない（RSA・EC・`oct` の必須のメンバは文字列だけ） |

### 2.4 集計（2026-12-31）

| 節 | 要求 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| 鍵を読む役 | 13 | 10 | 2 | 0 | 0 | 0 | 1 |
| 鍵を作る役 | 8 | 6 | 1 | 0 | 0 | 0 | 1 |
| JWK Thumbprint | 6 | 4 | 0 | 0 | 0 | 0 | 2 |

- 不適合は無い（#817 で直した：`JWS_HS*` の `JWK` を JSON にし、`JwkSet` は重なる `keys` の最後だけを使う）
- JWE は 3 節

---

## 3. JWE と JWA の暗号

原典：IETF の RFC 7516（JSON Web Encryption）<https://www.rfc-editor.org/rfc/rfc7516>・
RFC 7518（JSON Web Algorithms）の 4 節（鍵の暗号化）・5 節（本文の暗号化） <https://www.rfc-editor.org/rfc/rfc7518>。
別の実装の例は RFC 7516 の付録 A.1（RSA-OAEP と A256GCM）・A.2（RSA1_5 と A128CBC-HS256）と、RFC 7520 の 5.1（RSA1_5 と A128CBC-HS256）・5.2（RSA-OAEP と A256GCM）。
RFC 7520 のほかの JWE の例（5.3〜5.13・6 の外側）は、部品が持たない方式・形なので確かめない。外部のテスト ベクタは Project Wycheproof の JOSE のもの（`WycheproofJoseTests`。#880。部品が持つ方式に当たる 4 件だけ）。
ID の `<仕様>` は `RFC7516`・`RFC7518`。

**部品が持つもの**：Compact Serialization の JWE を作る口と復号する口（`JWE.Create`・`JWE.Decrypt`。平文をバイト列で渡す `Create(byte[])` と、バイト列で返す `Decrypt(jwtString[, typ], out byte[])`：#826。ヘッダの `cty` は `JWEHeader.cty` で設定でき、既定は出さない）。方式は 2 つ（`JWE_RsaOaepAesGcm_Param`・`_X509`：`RSA-OAEP` と `A256GCM`、`JWE_Rsa15A128CbcHS256_Param`・`_X509`：`RSA1_5` と `A128CBC-HS256`）。本文の暗号は `Aead`（`AeadA256Gcm`・`AeadA128CbcHS256` など）。
**部品が持たないもの**：JSON Serialization（RFC 7516 7.2）と複数の受け手、鍵の暗号化のほかの方式（`dir`・`A*KW`・`ECDH-ES*`・`PBES2-*` など）、ヘッダの `jku`・`jwk`・`kid`・`x5u`・`x5c`・`x5t`・`x5t#S256`（作らず、読まない）。`typ` の照合は `JweTypTests` が受け持つ（RFC 7516 4.1.11。規則は 1 節の `typ` と同じ）。

### 3.1 復号する役（`JWE.Decrypt`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC7516-5.2-1 | Compact Serialization は、ちょうど 5 つの部分を `.` で連ねる。各部は、余分な文字の無い base64url（手順 1・2） | `JWE.Decrypt`（`JWS.IsCompactSerialization`） | `JweRequirementTests.Malformed_Rejected`・`NonCanonicalBase64Url_Rejected`・`NullOrEmpty_Rejected` | 測る（#818。使われないビットが 0 でない非正規な書き方も断る：#886。区切りがちょうど 4 つでない、部分に base64url でない文字（`=`・`+`・`/`・空白・改行）がある、4 で割って 1 余る長さ、ヘッダが空を、例外でなく `false`。JWS の #814 と同じ関数） |
| OTR-REQ-RFC7516-5.2-3 | ヘッダは、UTF-8 の、完全に有効な JSON のオブジェクトである | `JWE.Decrypt`（Newtonsoft.Json） | `JweRequirementTests.HeaderNotJsonObject_Rejected`・`InvalidUtf8Header_Rejected`（両方の方式）・`JweTypTests.Decrypt_BrokenHeader_ReturnsFalse`・`HeaderNotJsonGrammar_Rejected` | 測る（#820・#890。JSON の文法に合わない入力（一重引用符など。Newtonsoft.Json は受ける）は、`StrictJson` で確かめて `false` で断る（#873 では測るとしていたが、この穴があった）。壊れた UTF-8 は、置き換え文字にせず `false` で断る。復号した平文も、UTF-8 として正しくなければ `false`：`InvalidUtf8Plaintext_Rejected`（文字列で返す口だけ。バイト列で返す口は平文を確かめない：`OTR-REQ-RFC7516-1-1`）。JSON でないものも断る） |
| OTR-REQ-RFC7516-4-1 | ヘッダの名前が重なれば、断るか、字句の上で最後の値を使う | `JWE.Decrypt` | `JweRequirementTests.DuplicateHeader_DoesNotUseFirst` | 測る（前の値を使わないこと） |
| OTR-REQ-RFC7516-4-2 | 分からないヘッダのパラメタは無視する（`crit` に挙がったものを除く。RFC 7515 4 と同じ） | `JWE.Decrypt` | `JweRequirementTests.UnknownHeader_Ignored` | 測る |
| OTR-REQ-RFC7516-4.1.13-1 | `crit` に挙がった拡張を理解して処理できなければ、JWE を無効として断る | `JWE.Decrypt`（`JWS.HasUnderstoodCritOrNone`） | `JoseCritTests.Jwe_Crit_Rejected` | 測る（#813。`crit` が在れば、復号せずに `false`） |
| OTR-REQ-RFC7516-4.1.3-1 | `zip` は理解して処理する（`DEF` なら、復号の後に DEFLATE を戻す）。保護されたヘッダにだけ置く | `JWE.Decrypt`（`JWE.HasNoZip`） | `JweRequirementTests.Zip_Rejected`（両方の方式） | 測る（#818。部品は圧縮を戻さないので、`zip` が在れば、値に関わらず `false`（施主の判断）。Compact Serialization のヘッダはすべて保護されたヘッダなので、置き場所は確かめるまでもない。2026/12/15 までは、圧縮したままのバイト列を平文として返していた） |
| OTR-REQ-RFC7516-5.2-5 | 実装が分かる `alg`・`enc` であることを確かめる。鍵を 1 つの方式に限り、`alg` を替える攻撃を防ぐ（11.4） | `JWE.Decrypt`（`alg`・`enc` を、復号器の方式と序数で比べる。#643） | `JweRequirementTests.AlgOrEncSwapped_Rejected`・`JoseCaseSensitiveTests.Jwe_LowerCaseAlgOrEnc_False` | 測る |
| OTR-REQ-RFC7516-5.2-9 | 復号した CEK の長さは、`enc` が求める長さと等しい | `JWE.Decrypt`（`CekByteLength` と比べる） | `JweRequirementTests.CekLength_Rejected` | 測る（#818。RSA-OAEP・A256GCM と RSA1_5・A128CBC-HS256 で。長さが違えば、同じ長さの乱数の CEK に差し替えて進め、認証タグで `false`（11.5 の勧め。結果はほかの誤りと同じ。鍵の復号の誤りも同じく差し替える：#819）。`AeadAesGcm`・`AeadAesCbc` は、今も長い鍵の先頭を使う（直接使う利用者のため変えていない）） |
| OTR-REQ-RFC7516-11.5-1 | 暗号化した鍵の形式・詰め物・長さの誤りを、区別しない（誤りは 1 つの誤りとして返す：11.4） | `JWE.Decrypt`（鍵の復号の例外・長さの違いを、乱数の CEK に差し替えて認証タグで `false`） | `JweRequirementTests.EncryptedKeyErrors_SameResult`・`DecryptKeyError_ProceedsWithRandomCek` | 測る（どれも `false` と空の平文。#819 から、鍵の復号が例外を投げても本文の復号まで進む（11.5 の勧め）。2026/12/15 までは、その場で `false` にしていた。暗号の実装の中の時間の差は部品の外：`OTR-THR-CT-6`） |
| OTR-REQ-RFC7516-5.2-16 | AAD は受けたヘッダの base64url の ASCII で（手順 14・15）、認証タグが正しくなければ、復号の結果を出さずに断る | `JWE.Decrypt`・`AeadAesGcm.Decrypt`・`AeadAesCbc.Decrypt`（`FixedTimeComparer`。#735） | `JweRequirementTests.Tampered_Rejected`（ヘッダ・IV・タグ・短いタグ）・`JweTypTests.Decrypt_TypMatch_ButCiphertextTampered`（暗号文）・`AeadAesCbcTests.Decrypt_TagTampered_Null` | 測る |
| OTR-REQ-RFC7518-4.2-1 | `RSA1_5`・`RSA-OAEP` には 2048 ビット以上の鍵を使う（4.3 も同じ） | `JWE_Rsa15A128CbcHS256_*`・`JWE_RsaOaepAesGcm_*` | `JoseKeyLengthTests.Rsa_Param_ShortKey_Throws`・`Rsa_X509_ShortKey_Throws` | 測る（#816。鍵が 2048 ビットより短ければ、作るときに `ArgumentException`） |
| OTR-REQ-RFC7518-4.2-2 | `RSA1_5` は RSAES-PKCS1-v1_5 | `JWE_Rsa15A128CbcHS256.DecryptKey` | `JweRequirementTests.Rfc7516_Decrypt`（付録 A.2）・`WycheproofJoseTests.Rfc7520_Decrypt`（RFC 7520 5.1） | 測る |
| OTR-REQ-RFC7518-4.3-2 | `RSA-OAEP` は、SHA-1 と MGF1 の RSAES-OAEP | `JWE_RsaOaepAesGcm.DecryptKey` | `JweRequirementTests.Rfc7516_Decrypt`（付録 A.1）・`WycheproofJoseTests.Rfc7520_Decrypt`（RFC 7520 5.2） | 測る |
| OTR-REQ-RFC7518-5.2.2.2-1 | `A128CBC-HS256` の復号：MAC を確かめてから復号する。合わなければ断る | `AeadAesCbc.Decrypt` | `JweRequirementTests.Rfc7516_Decrypt`（付録 A.2）・`AeadAesCbcTests.Decrypt_TagTampered_Null` | 測る |
| OTR-REQ-RFC7516-1-1 | 平文は任意のオクテット列である（1 の導入・5.1 の手順 11。UTF-8 の文字列に限らない。2 は Plaintext を RFC 4949 に任せる） | `JWE.Decrypt(jwtString[, typ], out byte[])`（`DecryptCore`） | `JweRequirementTests.Rfc7516_DecryptBytes`（付録 A.1・A.2 の平文のオクテット列）・`Bytes_RoundTrip`（両方の方式）・`Bytes_RejectedLikeString`・`Bytes_Typ` | 測る（#826。文字列で返す口と同じ確かめの道を通り、平文を UTF-8 として確かめない。2026-12-19 より前は文字列で返す口だけで、UTF-8 でない平文は #820 から `false`、それより前は置き換え文字に化けた） |
| OTR-REQ-RFC7518-5.3-1 | `A256GCM` の IV は 96 ビット（REQUIRED） | `AeadAesGcm` | `JweRequirementTests.Gcm_NonStandardIvLength_Decrypts`（`[Observation]`） | 測らない（REQUIRED は作る側への要求と読んだ（#756 で施主が決めた。部品の XML コメントには書かれていない）。受ける側は IV の長さを確かめず、64 ビット・128 ビットの IV でも復号する（テストは、それを写す `[Observation]`）。作る側が 96 ビットで作ることは `OTR-REQ-RFC7518-5.3-2` で測る） |

### 3.2 暗号化する役（`JWE.Create`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC7516-7.1-1 | Compact Serialization は、5 つの部分を `.` で連ねた base64url（末尾の `=` が無い） | `JWE.Create` | `JweRequirementTests.Create_Shape`・`JweX509Tests.EncryptByCer_DecryptByPfx` | 測る |
| OTR-REQ-RFC7518-5.3-2 | `A256GCM` の CEK は 256 ビット、IV は 96 ビット、認証タグは 128 ビット | `JWE_RsaOaepAesGcm`・`AeadA256Gcm` | `JweRequirementTests.Create_Shape` | 測る |
| OTR-REQ-RFC7518-5.2.2.1-1 | `A128CBC-HS256` の CEK は 32 オクテット（MAC の鍵と暗号の鍵）、IV は 128 ビットの乱数、認証タグは 16 オクテット（5.2.3） | `JWE_Rsa15A128CbcHS256`・`AeadA128CbcHS256` | `JweRequirementTests.Create_Shape` | 測る |
| OTR-REQ-RFC7518-5.2.2.1-2 | 認証タグの計算に入れる AL は、AAD のビット数を表す 64 ビットの符号なしの整数（ビッグ エンディアン）の 8 オクテット（例は RFC 7516 付録 B.3） | `AeadAesCbc.ComputeAL`（暗号化と復号の両方が使う） | `AeadAesCbcTests.AL_Rfc7516AppendixB3`・`AL_LargeAad_64BitBigEndian`・`AL_OutOfRange_Throws` | 測る（#887。2026-12-31 までは `int` で計算し、AAD が 2^28 バイト（256 MiB）以上だとあふれた。256 MiB 未満の AAD では、値は変わらない） |
| OTR-REQ-RFC7516-11.1-1 | CEK と IV は乱数で作る（RFC 7515 10.1）。GCM の IV は、同じ鍵で重ねない（NIST SP 800-38D 8） | `JWE.Create`（`GetPassword.RandomByte`） | `JweRequirementTests.Create_FreshCekAndIv` | 測る（JWE を作るたびに、CEK と IV が変わること） |
| OTR-REQ-RFC7516-4.1.3-2 | `zip` は保護されたヘッダにだけ置く | — | — | 測らない（部品は圧縮しない） |
| OTR-REQ-RFC7516-1-2 | 平文は任意のオクテット列である（1 の導入・5.1 の手順 11） | `JWE.Create(byte[])` | `JweRequirementTests.Bytes_RoundTrip`・`StringAndBytes_SamePlaintext`・`Header_Cty` | 測る（#826。2026-12-19 より前は `Create(string)` だけで、平文は文字列を UTF-8 にしたものに限られた） |

### 3.3 集計（2027-01-01）

| 節 | 要求 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| 復号する役 | 16 | 15 | 0 | 0 | 0 | 0 | 1 |
| 暗号化する役 | 7 | 6 | 0 | 0 | 0 | 0 | 1 |

- 不適合は無い（#818 で直した：Compact Serialization の形・`zip`・CEK の長さ）
- 一部は無い（#820 で直した：壊れた UTF-8 のヘッダ・平文。1 節の `OTR-REQ-RFC7515-5.2-3` も同じ）

---

## 4. ANALYSIS.md の注意書きとの対応（#756）

[`ANALYSIS.md`](ANALYSIS.md) の 3・4・9 節の注意書きを、この一覧と[脅威の一覧](ANALYSIS.threat.md)の行に結び付けた。
**注意書きを書き足したら、ここに行を足す。** 結び付く行が無ければ、一覧に行を足すか、行にしない理由を書く。
クラスの構成・TFM・OS ごとの実装の振り分け（#729）・依存などの説明は、要求でも脅威でもないので載せない。
`OTR-REQ-RFC9449-…`・`OTR-REQ-RFC9068-…`・`OTR-REQ-SAML-…` の行は、[`Framework/Authentication/ANALYSIS.requirement.md`](../../Framework/Authentication/ANALYSIS.requirement.md) に在る。

| 注意書き（ANALYSIS.md の節） | Issue | 結び付く行 | 備考 |
|---|---|---|---|
| ES384・ES512 は、その alg のハッシュで確かめる（4.1） | #595 | `OTR-REQ-RFC7518-3.4-1` | |
| `Verify(jwt)` は `typ` を見ない。照合の規則（4.1・9 節の 2） | #611 | `OTR-REQ-RFC7515-4.1.9-1`・`OTR-THR-RFC8725-2.8-1` | |
| RFC 9068 の RS は `AT_JWT` で `typ` を照合する（4.1） | — | `OTR-REQ-RFC9068-4-1`・`OTR-THR-RFC8725-2.8-1` | 要求の一覧は Framework の側 |
| `alg`・`enc`・`kty`・`use` は大文字小文字を区別し、`typ` は区別しない（4.1） | #643 | `OTR-REQ-RFC7515-4.1.1-1`・`OTR-REQ-RFC7516-5.2-5`・`OTR-REQ-RFC7517-4.1-1`・`-4.2-1`・`-4.4-1`・`OTR-REQ-RFC7515-4.1.9-1` | JWE の `alg`・`enc` は 5.2-5（序数で比べる。`JoseCaseSensitiveTests.Jwe_LowerCaseAlgOrEnc_False`） |
| `Decrypt(jwt, out)` は `typ` を見ない（4.2） | — | `OTR-THR-RFC8725-2.8-1` | `JweTypTests` |
| JwkOperator：指紋・`IsPublicOnly`・`ToPublic`（4.3） | #634 | `OTR-REQ-RFC7638-3-1`・`OTR-REQ-RFC7517-9.2-1` | |
| 変換器の `kid` を、DPoP の `jkt` に流用しない（4.3） | — | `OTR-REQ-RFC9449-6.1-1` | `jkt` は SHA-256 の指紋。流用しないのは使う側の注意 |
| `IsSameKeyType` で、alg と鍵（`crv`）を照合する（4.4） | #634 | `OTR-REQ-RFC7518-3.4-3`・`OTR-REQ-RFC7518-3.6-1`・`OTR-THR-RFC8725-2.1-1` | |
| `MatchJwkAlg`（JWK の `alg` との照合。既定 `false`）（4.4） | #819 | `OTR-THR-RFC8725-2.1-3` | 既定を切るのは相互運用のため（1 本の RSA の鍵を RS256〜PS512 の署名に使い、JWK Set に RS256 で載せる発行者。汎用認証サイトもそう）。`JwsFactoryTests.HasMatchingJwkAlg`・`CreateFromJwk_MatchJwkAlg` |
| `HasAcceptableKeyLength`（RSA は 2048 ビット以上。ROCA の弱い鍵も断る）（4.4） | #749・#754・#885 | `OTR-REQ-RFC7518-3.3-2`・`OTR-THR-RFC8725-2.1-4` | |
| 鍵を渡さずに作る RSA の鍵は 2048 ビット（4.4） | #755 | `OTR-REQ-RFC7518-3.3-2`・`OTR-REQ-RFC7518-4.2-1` | 既定で作る鍵の長さは、`RsaFactory` の側（JOSE の一覧の外） |
| `JwtReader` で読んだ値を、検証の代わりにしない（4.4） | — | `OTR-THR-RFC8725-2.9-2` | 行にしない（使う側の注意。部品は、検証しない口を分け、読めなければ null を返す：`JwsFactoryTests.JwtReader_TryRead`） |
| `JWS_Header.jwk`（DPoP 用）（4.4） | — | `OTR-REQ-RFC9449-4.2-1` | |
| 鍵の導出を変えると、既存の暗号文が読めない（9 節の 4） | — | `OTR-THR-RND-8` | |
| MAC・署名・パスワードのハッシュは `FixedTimeComparer` で比べる（9 節の 9） | #735 | `OTR-REQ-RFC7518-3.2-3`・`OTR-THR-CT-1`・`CT-2`・`CT-3`・`CT-5` | |
| XML の要素は、名前空間と局所名で探す（9 節の 10） | #739 | — | 行にしない（相互運用。当たる MUST が無い。`SignedXml2Tests.PrefixedSignature_Keycloak_True`） |
| `SignedXml2.Create` は `SignedInfo` も Exclusive C14N にする（9 節の 11） | #763 | `OTR-REQ-SAML-CORE-5.4.2-3`（Framework の側） | 行にしない（SAML Core 5.4.3 は SHOULD。`SignedXml2Tests.Create_SignedInfoIsExclusiveC14N`） |
