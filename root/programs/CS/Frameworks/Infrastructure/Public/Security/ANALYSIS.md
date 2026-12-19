# ANALYSIS.md — 暗号・署名・JWT（Infrastructure/Public/Security）

対象: `root/programs/CS/Frameworks/Infrastructure/Public/Security` / 最終更新: 2026-12-19

上位: [`Public/ANALYSIS.md`](../ANALYSIS.md) / [`Infrastructure/ANALYSIS.md`](../../ANALYSIS.md) / 全体: [`Frameworks/ANALYSIS.md`](../../../ANALYSIS.md)

JOSE（JWS・JWE・JWK・JWA）の**要求の一覧**（仕様の MUST と、受け持つテスト）は [`ANALYSIS.requirement.md`](ANALYSIS.requirement.md)、**脅威の一覧**（RFC 8725 と、定数時間の比べ方・乱数）は [`ANALYSIS.threat.md`](ANALYSIS.threat.md)（#756）。

---

## 1. これは何か

`OpenTouryo.Public.Security`（名前空間 `Touryo.Infrastructure.Public.Security`）。
**.NET の暗号 API を、アルゴリズムを列挙型で選べる形に包んだもの**と、その上の JWT（JWS / JWE / JWK）である。
`Framework` の認証（OAuth2 / OIDC / SAML2。[`Framework/ANALYSIS.md`](../../Framework/ANALYSIS.md)）はこれに乗っている。

フォルダは `Public/` の下だが、**別のアセンブリ**である（`Public_netcore100.csproj` は `Security/**` を外している）。

---

## 2. 構成

| フォルダ・ファイル | 主なクラス | 一言で |
|---|---|---|
| 直下（ハッシュ） | `GetHash` `GetKeyedHash` `MsgAuthCode` `HashAlgorithmCmnFunc` | ハッシュ・HMAC。`EnumHashAlgorithm` / `EnumKeyedHashAlgorithm` で選ぶ |
| 直下（暗号） | `SymmetricCryptography` `ASymmetricCryptography` `AsymmetricAlgorithmCmnFunc` | 共通鍵（パスワードから鍵を導出）・公開鍵の暗号化 |
| 直下（署名） | `DigitalSign`（抽象）→ `DigitalSignParam` / `DigitalSignX509` / `DigitalSignXML` / `DigitalSignECDsaCng` / `DigitalSignECDsaX509` / `DigitalSignECDsaOpenSsl` | 鍵の持ち方（パラメタ・証明書・XML 形式の鍵・CNG）ごとの実装 |
| 直下（その他） | `PrivacyEnhancedMail` `IdentityImpersonation` `MyDebug` | PEM の読み書き、なりすまし（net48 のみ）、`Diagnostics.MyDebug` の派生 |
| 直下（比較） | `FixedTimeComparer` | **MAC・署名の値・パスワードのハッシュを、定数時間で比べる**（#735。9 節の 9） |
| `Aead/` | `AuthEncrypt` → `AeadAesCbc` / `AeadAesGcm` → `AeadA128CbcHS256` … `AeadA256Gcm` | 認証付き暗号（JWE の内容暗号化に使う） |
| `Jwt/` | `JWS` / `JWE` / `JwkSet`、鍵コンバータ（`RsaPublicKeyConverter` など）、`JwtConst` | 4 節 |
| `KeyExg/` | `BaseKeyExchange` → `RsaKeyExchange`（`RsaOaep*` / `RsaPkcs1*`）/ `EcdhKeyExchange`（`EcdhCng*`） | 鍵交換（Alice / Bob の対） |
| `Pwd/` | `GetPassword` `GetPasswordHashV1` `GetPasswordHashV2` `GetPasswordHashV3` | パスワードの生成と、ソルト付きハッシュ（5 節） |
| `Xml/` | `SignedXml2` | XML 署名（SAML2 が使う） |

---

## 3. TFM 差

| | net48 | net10.0 |
|---|---|---|
| 条件コンパイル | `NET48` | **`NETSTD` を明示的に定義**（`#if NETSTD` が約 80 箇所） |
| 外しているもの | `DigitalSignECDsaOpenSsl.cs`（列挙に無い） | `IdentityImpersonation.cs` / `KeyExg/EcdhCngAlice.cs` / `EcdhCngBob.cs` / `EcdhKeyExchange.cs`（`Compile Remove`） |
| XML 署名 | BCL の `System.Security.dll` | `System.Security.Cryptography.Xml`（パッケージ） |
| 依存 | `BouncyCastle.NetCore` / `Newtonsoft.Json` | 同左 ＋ `System.Security.Cryptography.Xml` |

**このプロジェクトでは `#if NETSTD` が正しく効く**（明示的に定義しているため）。
既存のコードは `#if NETSTD` で書かれているので、**周りに合わせてよい**。新しく書くなら `#if NETCOREAPP` でも同じ意味になる
（[`Frameworks/ANALYSIS.md`](../../../ANALYSIS.md) 6.2 節）。

### 3.1 ECDSA は OS で実装が分かれる

`DigitalSignECDsaCng` は **Windows の CNG**（`ECDsaCng`）で、Windows 以外では `NotImplementedException` を投げる。
net10.0 の `JWS_ES*_Param` は、**Windows なら CNG、Linux なら `DigitalSignECDsaOpenSsl`、それ以外は `NotImplementedException`** である
（振り分けは internal の `Jwt/EcdsaParamSigner` の 1 か所。#729）。

```
JWS_ES256_Param・ES384_Param・ES512_Param（構築子・署名・検証・鍵の取り出しのすべて）
  Windows        → DigitalSignECDsaCng
  Linux          → DigitalSignECDsaOpenSsl（net10.0 のみ。net48 では NotImplementedException）
  それ以外       → NotImplementedException（macOS など）
```

- **`ECDsaOpenSsl` は、.NET 10 から macOS では使えない**（Microsoft の「Cross-platform cryptography」の ECDSA の節）。そのため macOS は「それ以外」に入る
- `AsymmetricAlgorithmCmnFunc.CreateDigitalSignSP` も、`ECDsaOpenSsl_*` を Linux 以外で渡すと `NotImplementedException`（2026/12/02 まで、鍵を作らずに null を返していた。#729）
- 2026/12/02 まで、alg と口ごとに扱いが違った（ES384・ES512 の署名・検証だけが「Linux だけ」など。macOS では、引数なしの構築子が `NullReferenceException` で、どの alg も作れなかった）

**同じテストの期待値が、Windows と Linux で違っていたことがある**（`ES384` / `ES512` の `Verify`。#595）。
`DigitalSignECDsaCng` がハッシュを受け取らず SHA-256 に固定されていたためで、修正済み。
**`Verify` の期待値が `False` なら、仕様か不具合かを確かめること。**

---

## 4. JWT

### 4.1 JWS（署名）

```
JWS（抽象。JWSHeader / Create / Create(byte[]) / Create(payload, typ, cty[, jwk]) / Verify / Verify(jwt, typ) / Verify(jwt[, typ], out byte[])）
  ├ JWS_HMACSHA → JWS_HS256 / HS384 / HS512
  ├ JWS_RSA     → JWS_RS256 / RS384 / RS512 / PS256 / PS384 / PS512
  │                 └ それぞれ _Param（RSAParameters） / _X509（証明書）、RS は _XML も
  └ JWS_ECDSA   → JWS_ES256 / ES384 / ES512
                    └ それぞれ _Param（ECParameters） / _X509
```

- **`JWS`・`JWE` のインスタンスはスレッドセーフでない**（#839）。派生は、作るときに作った鍵のオブジェクト（.NET の RSA・ECDsa。JWE は `ASymmetricCryptography` の RSA）を
  呼び出しの間で使い回し、.NET はそのインスタンスのメンバーをスレッドセーフと約束していない。`JWSHeader`・`JWEHeader` も、書き換えられる共有の状態である。
  **並行して使うなら、スレッドごと（呼び出しごと）にインスタンスを作る**（鍵は JWK・`RSAParameters` などで持つ）。`JWS_HS*` は、呼び出しごとに `HMAC` を作る
- **ヘッダ（`JWSHeader`）は基底の `JWS` が持つ**（#615）。`alg` は方式で決まるので、派生の `Init` で作る
- **`Verify(jwt)` は `typ` を照合しない。** 照合するなら `Verify(jwt, typ)`（#611）。
  照合は RFC 7515 4.1.9 の規則（大文字小文字を区別しない、`/` が無ければ `application/` を補う）。
  **ヘッダに `typ` が無ければ不一致**
- RFC 9068 の access_token を検証するリソース サーバは `JwtConst.AT_JWT` で照合する
- **署名を見ずに `typ` だけを照合するなら `JWS.HasTyp(jwt, typ)`**（静的。規則は `Verify(jwt, typ)` と同じ。#805）。
  鍵を設定から選ぶ検証（Framework の `AccessToken.Verify` の `requireAtJwt`）と組み合わせるために足した。
  読めない・`typ` の無いものは `false`。JWE（5 つの区切り）なら外側のヘッダを見る
- **`alg`（JWS・JWE）・`enc`・`kty`・`use` は、大文字小文字を区別して比べる**（RFC 7515 4.1.1・RFC 7516 4.1.1・4.1.2・RFC 7517 4.1・4.2・4.4。#643）。
  2026/10/30 までは、`ToUpper` / `ToLower` で揃えてから比べていた（`rs256`・`"kty":"rsa"` を受けていた）。
  **`typ` だけは区別しない**（メディア タイプなので。上の `Verify(jwt, typ)`）
- **ペイロードは、バイト列のままでも扱える**（RFC 7515 2：任意のオクテット列。#826）。`Create(byte[])` で署名し、`Verify(jwt[, typ], out byte[])` で、
  検証が通ったときだけペイロードを base64url から戻して返す（UTF-8 として確かめない）。`Create(string)` は、文字列を UTF-8 にして `Create(byte[])` を呼ぶ（作る JWS は以前と同じ）。
  `Create(byte[])` は `JWS_RSA`・`JWS_ECDSA`・`JWS_HMACSHA` が実装する。基底は抽象にせず `NotSupportedException`（利用者が `JWS` を直に派生したクラスをビルドできるように）
- **ヘッダの `cty`（RFC 7515 4.1.10）は `JWSHeader.cty` で設定できる**（#826）。既定は null で出さない。JWT でないペイロードなら、`typ` を null か用途の値にし、要るなら `cty` を入れる。
  型は `jwk` と同じく `JToken`（検証でヘッダを読み込むとき、文字列でない `cty` でも例外にしない）。検証は `cty` を見ない
- **`typ`・`cty` を、その呼び出しの引数で渡せる**（`Create(payloadJson, typ, cty)`・`Create(payload, typ, cty)`。string 版と byte[] 版。#836）。
  **インスタンスの `JWSHeader` は書き換えず**、その浅い複製（internal の `JWS_Header.ShallowCopy`）の `typ`・`cty` を引数の値にして作る。
  値は後の呼び出しに残らない（インスタンスのヘッダを書き換えない。インスタンスはスレッドセーフでないことは変わらない：上の項。#839）。
  引数が null ならそのヘッダを出さない（インスタンスの `typ`・`cty` は使わない）。ほかのヘッダ（`alg`・`kid` など）はインスタンスの値。
  署名の本体は、派生（`JWS_RSA`・`JWS_ECDSA`・`JWS_HMACSHA`）の protected の `CreateWithHeaderJson` 1 つで、既存の `Create(byte[])` もそこを通る（作る JWS は以前と同じ）。
  基底の `CreateWithHeaderJson` は抽象にせず `NotSupportedException`、`JWSHeader` が null なら `InvalidOperationException`（利用者が `JWS` を直に派生したクラス）。
  **利用者の派生が `Create(byte[])` を上書きしていても、この版はそれを通らない**（remarks）
- **`jwk` も、その呼び出しの引数で渡せる**（`Create(payloadJson, typ, cty, jwk)`・`Create(payload, typ, cty, jwk)`。#837）。形は上の版と同じで、`jwk` も写しに入れる
  （null なら出さない。インスタンスの `jwk` は使わない）。**`jwk` に秘密鍵の項目（`JwkOperator.IsPublicOnly`）が在れば `ArgumentException`**（RFC 7515 4.1.3 の `jwk` は公開鍵）。
  `JWSHeader.jwk` に設定する従来の形は確かめない。`jwk` が署名の鍵と組かは確かめない。
  `Framework.Authentication` の `DPoPProof.Create` は、この版で `typ`（`dpop+jwt`）と `jwk` を入れる（`ShallowCopy` は internal で、別のアセンブリから使えないため public にした）

### 4.2 JWE（暗号化）

```
JWE（抽象。JWEHeader / Create / Create(byte[]) / Create(payload, typ, cty) / Decrypt / Decrypt(jwt, typ, out payload)。payload は string か byte[]）
  ├ JWE_Rsa15A128CbcHS256 → _Param / _X509    （RSA1_5 + A128CBC-HS256）
  └ JWE_RsaOaepAesGcm     → _Param / _X509    （RSA-OAEP + AES-GCM）
```

- `JWEHeader` は `public get / protected set`。`typ` は設定できる（#615）
- **`Decrypt(jwt, out payload)` は `typ` を照合しない。** 照合するなら `typ` を受ける版。規則は JWS と同じ（`JWS.GetHeaderTyp` / `NormalizeTyp` を共有している）
- **平文は、バイト列のままでも扱える**（RFC 7516 1・5.1 の手順 11：任意のオクテット列。#826）。`Create(byte[])` で暗号化し、`Decrypt(jwt[, typ], out byte[])` で戻す。
  確かめと復号の本体は、バイト列を返す private の `DecryptCore` 1 つで、**文字列で返す口は、その結果を UTF-8 として確かめて返すだけ**（#820 の振る舞いを保つ）。
  形・`crit`・`zip`・`alg` と `enc`・CEK の長さ・鍵の復号の誤り・認証タグの確かめは、どちらの口も同じ道を通る。ヘッダの `cty`（RFC 7516 4.1.12）は `JWEHeader.cty`（JWS と同じ）
- **`typ`・`cty` を、その呼び出しの引数で渡せる**（`Create(payloadJson, typ, cty)`・`Create(payload, typ, cty)`。#836）。形は JWS と同じで、
  `JWEHeader` の浅い複製（`JWE_Header.ShallowCopy`）を使い、インスタンスのヘッダは書き換えない。暗号化の本体は private の `CreateCore` 1 つで、既存の `Create(byte[])` もそこを通る

### 4.3 JWK

- `JwkSet` … JWK Set（`keys` の配列）の読み書き。**読むのは `ParseJwkSet`（`LoadJwkSet`・`JwkSetStore` も通す）で、`keys` が重なれば最後の `keys` だけを使う**（RFC 7517 5。2026-12-16 より前は連ねて読んでいた。#817）
- `JWS_HS*` の `JWK` … 鍵から作ると JSON の JWK（`kty`・`use`・`alg`・`k`。`kid` は付けない）。**JWK から作るとき、`kty`（`oct`）と `k` は必須、`use`・`alg` は任意**（在れば `sig`・その方式と一致すること。RFC 7517 4.2・4.4）。
  2026-12-16 より前は、鍵から作る JWK が一重引用符で JSON でなく、JWK から作るときは `use`・`alg` も必須だった（#817）
- `RsaPublicKeyConverter` / `RsaPrivateKeyConverter` / `EccPublicKeyConverter` / `EccPrivateKeyConverter` …
  JWK と `RSAParameters` / `ECParameters` / 証明書の相互変換
- `JwkOperator`（#634）… **任意の JWK の RFC 7638 の指紋**（`Thumbprint`。既定は SHA-256）、公開鍵だけか（`IsPublicOnly`）、秘密鍵の項目を落とす（`ToPublic`）。
  **変換器が作る `kid` はハッシュが変換器に連動する**（`RS384` なら SHA-384）ので、DPoP の `jkt`（常に SHA-256）に `kid` を流用しないこと

### 4.4 alg から作る・検証せずに読む（#634）

- `JwsFactory` … **alg の文字列から JWS を作る**（JWK・パラメタ・証明書・秘密鍵の JWK）。扱うのは `RS*` / `PS*` / `ES*` の 9 つで、`HS*` と `none` は扱わない。
  **`IsSameKeyType` で alg と鍵の種類（EC は `crv` まで）を照合してから作る**（アルゴリズムの取り違えの防止）。読めない JWK は `null`
- `JwsFactory.MatchJwkAlg`（既定 `false`）… **`true` なら、`CreateFromJwk` は、JWK の `alg` が渡された alg と違うとき `null`**（`HasMatchingJwkAlg`。RFC 8725 3.1。#819）。
  `alg` の無い JWK は通す（RFC 7517 4.4 の `alg` は任意）。**既定を `false` にしたのは相互運用のため**：1 本の RSA の鍵を RS256〜PS512 で使い、
  JWK Set に 1 つの alg（RS256）で載せる発行者がいる（汎用認証サイトも、1 本の RSA の鍵を RS256〜PS512 の署名に使い、JWK Set には RS256 で載せている）。`true` にするとプロセス全体に効く
- `JwsFactory.HasAcceptableKeyLength` … **RSA の鍵の法（`n`。`RSAParameters` なら `Modulus`）が `MinRsaKeyBits`（2048）ビット以上か**（RFC 7518 3.3・3.5。#749・#754）。EC の鍵は見ない（`true`）。
  Framework の検証の口（`DPoPProof.Verify`・`CmnJwtToken` の kid で引く鍵・`JwtAssertion.VerifyByRsa`・`RequestObject.Verify`）が、検証の前に呼ぶ（#754）。
  相手が選んだ鍵を、例外ではなく `false`（検証の失敗）で断るための口である
- **JWS・JWE は、仕様より短い鍵を、作るときに `ArgumentException` で断る**（#816。`JwsFactory.RequireAcceptableKeyLength`）。

  | 種類 | 求める長さ | 当たるクラス |
  |---|---|---|
  | HMAC（RFC 7518 3.2） | ハッシュの出力以上（HS256 は 32・HS384 は 48・HS512 は 64 バイト。`JwsFactory.GetMinHmacKeyBytes`） | `JWS_HS*`（鍵から作る版・JWK から作る版） |
  | RSA（3.3・3.5・4.2・4.3） | 2048 ビット以上（`MinRsaKeyBits`） | `JWS_RS*_Param`・`_X509`・`_XML`、`JWS_PS*_Param`・`_X509`、`JWE_Rsa15A128CbcHS256_*`・`JWE_RsaOaepAesGcm_*`（鍵を受け取る版。引数の無い版は 2048 ビットで作る） |

  `JwsFactory` の `CreateFromRsaParameters`・`CreateFromCertificate`・`CreateFromPrivateJwk`・`CreateFromPfx` も例外になる。**`CreateFromJwk` は `null`**（外から来る値なので、例外にしない）。
  EC は見ない（曲線が長さを決め、`IsSameKeyType` が alg と `crv` の対応を見る）。
  **2026/12/15 までは、短い鍵でも作り、署名・検証・暗号化・復号ができた。** 鍵は利用者のアプリが持つもの（設定の共通鍵・自分の鍵の組）なので、誤った設定に、作った時点で気付けるようにした。
  **短い鍵を使っている利用者は、版を上げると例外になる**（施主の判断。仕様の MUST に合わせた）
- **JWS の検証（`JWS_RSA`・`JWS_ECDSA`・`JWS_HMACSHA` の `Verify`、`Verify(jwt, typ)`）は、Compact Serialization の形でなければ、例外でなく `false`**（RFC 7515 5.2 の手順 1・2・6・7。#814）。
  区切りがちょうど 2 つでない、部分に base64url でない文字（末尾の `=`・`+`・`/`・空白・改行）がある、などを `JWS.IsCompactSerialization` で断る。
  `CustomEncode.FromBase64UrlString` は寛容に読む（変えていない。JWK の読みなどでも使う）ので、その前に確かめる。**2026/12/15 までは、4 つ目から後の部分や `=` の付いた署名を受け、形によっては例外を投げていた**
- **JWE の復号（`JWE.Decrypt`、`Decrypt(jwt, typ, …)`）は、Compact Serialization の形でない・ヘッダに `zip` が在れば `false`。CEK の長さが違えば、乱数の CEK に差し替えて認証タグで `false`**（RFC 7516 5.2 の手順 1・2・9、4.1.3、11.5。#818）。
  形は JWS と同じ `JWS.IsCompactSerialization`（部分は 5 つ）で確かめる。部品は圧縮を戻さない（`JWE.Create` も圧縮しない）。
  CEK の長さ・鍵の復号の誤り（RSA1_5 の詰め物の誤りなど。#819）はその場で断らず、乱数の CEK で進めて、ほかの誤りと同じく認証タグで失敗させる（RFC 7516 11.5 の勧め）。
  暗号の実装（.NET・OS）の中の時間の差は、部品では消せない。`AeadAesGcm`・`AeadAesCbc` は変えていない（長い鍵の先頭を使う）。
  **2026/12/15 までは、6 つ目から後の部分や `=` の付いた部分を受け、`zip` を見ずに圧縮したままのバイト列を返し、長い CEK の先頭で復号していた**
- **JOSE のヘッダ・JWT のクレーム・JWE の平文は、UTF-8 として正しくなければ断る**（置き換え文字（U+FFFD）にして読まない。RFC 7515 5.2 の手順 3・RFC 7516 5.2 の手順 3・RFC 8725 3.7。#820）。
  JWS の `Verify`・`Verify(jwt, typ)` と `JWE.Decrypt` は `false`、`JwtReader` は `null`（`JWS.TryDecodeUtf8`）。Framework の `CmnJwtToken.Verify`・`JwtAssertion` も `false`（`CmnJwtToken.TryReadPayloadString`）。
  `CustomEncode.ByteToString` は変えていない（パスワードのハッシュなど、ほかの用途にも使う）。**2026/12/15 までは、正しくないバイト列を置き換え文字にして読み、通していた**。正しい実装の JWS・JWE・JWT は変わらない
- **JWS の検証（`JWS_RSA`・`JWS_ECDSA`・`JWS_HMACSHA` の `Verify`）と JWE の復号（`JWE.Decrypt`）は、ヘッダに `crit` が在れば `false`**（RFC 7515 4.1.11・RFC 7516 4.1.13。#813）。
  部品が理解する拡張は無い（`JWS.HasUnderstoodCritOrNone` の一覧は空）。`b64`（RFC 7797）などを実装するなら、処理と一緒に一覧へ足す。
  **2026/12/15 までは、`crit` を見ずに通していた**。`crit` の無い JWS・JWE は変わらない
- **鍵を渡さずに作る RSA の鍵は 2048 ビット**（`AsymmetricAlgorithmCmnFunc.DefaultRsaKeySize`。RFC 7518 3.3・4.2・4.3。#755）。
  引数の無い `JWS_RS*_Param()`・`DigitalSignParam(Rsa_*)`（`CreateDigitalSignSP`）、`ASymmetricCryptography` の `RsaCsp`（`CreateCryptographySP`）、`RsaFactory()` が当たる。
  **2026/12/07 までは、署名の 3 つが 1024 ビット（`RSACryptoServiceProvider` の既定）、暗号化と `RsaFactory()` は net48 だけ 1024 ビット（net48 の `RSA.Create()` の既定）だった**。
  1024 ビットの鍵の署名は、Framework の検証の口（#754）が断る。
  **net48 の `RSA.Create(int)` は `RSACng` を返す**（引数の無い `RSA.Create()` は `RSACryptoServiceProvider`）ので、net48 は `new RSACryptoServiceProvider(2048)` で型を保つ（#628 の約束）。
  **.NET は `RSA.Create()` のまま**（既定が 2048 ビットで、鍵を使うまで作らない。`RsaFactory()` は作った直後に鍵を差し替える使い方が多いので、長さを付けた版で鍵を先に作らせない）。
  `JWS_PS*_Param()` は、もとから 2048 ビット（`DigitalSignParam.CreateRsaForPadding`。net48 は `RSACng`、.NET は `RSA.Create()`）。
  `CreateSameKeySizeSP` は対象外（直後に `ImportParameters` で鍵を差し替える入れ物を作るだけで、鍵として使わない）
- `JwtReader` … **検証の前に**ヘッダ・ペイロード・`alg` / `kid` / `typ` を読む。読めなければ `null`（例外にしない）。読んだ値を検証の代わりにしない
- `JWS_Header.jwk`（`JToken`）… DPoP の証明がヘッダに公開鍵を持つため。既定の `null` ではヘッダに出ない（既存の JWS は変わらない）
- `JwsFactory.CreateFromPfx` の鍵の格納先は `JWS_*_X509` の既定（`MachineKeySet` を含む）。管理者でない環境の試験では、フラグを渡して直に作る

---

## 5. パスワード

| クラス | 形式 | 備考 |
|---|---|---|
| `GetPasswordHashV1` | 固定のソルト（`Salt` プロパティ）とストレッチ回数を**静的に**持つ | 旧形式 |
| `GetPasswordHashV2` | ソルトとストレッチ回数を**結果の文字列に含める**（`.` 区切り）。`EnumHashAlgorithm` / `EnumKeyedHashAlgorithm` を選べる | 秘密そのものに KDF をかけない |
| `GetPasswordHashV3` | **秘密そのものに PBKDF2**（HMAC-SHA256・384・512）をかける。PHC string format（`$pbkdf2-sha512$i=210000$<ソルト>$<ハッシュ>`） | 推奨（#830） |

**V1 と V2 は、同じ入力でも結果が違う。これは仕様である。**
V2 はハッシュの生成を一般化したもので、**V1 で作ったハッシュを V2 で照合すると `False` になる**
（`EncAndDecUtilCUI` の `GetPasswordHashV2.EqualSaltedPassword (old) > False` は期待どおり）。

**パスワード・2FA の回復コードのような、エントロピーの低い秘密を保管するなら、V3 を使う**（#830）。
V2 の鍵無し版は、ソルトと秘密を連ねたものにハッシュを自前でくり返しかけるだけで、鍵付き版は秘密に HMAC を 1 回かけるだけである
（ストレッチは HMAC の鍵にだけかかる）。どちらも OWASP ASVS 5.0.0 11.4.2 の「承認された、計算量の大きい KDF」に当たらない。

- **既定は PBKDF2-HMAC-SHA512・210,000 回・ソルト 16 バイト**（OWASP Password Storage Cheat Sheet）。1 回の導出に 0.5 秒ほどかかる
- **作る口は、回数 1,000 未満・ソルト 16 バイト未満を `ArgumentOutOfRangeException`**（NIST SP 800-132 5.1・5.2）。方式は SHA-256・384・512 だけ
- **照らす口は、読めない保管値で例外を投げず `false`（`IndexOfSaltedPassword` は -1）。** 回数の下限は見ない（前の設定で作った値も照らせる）。ソルトは 8 バイト以上（net48 の `Rfc2898DeriveBytes` の下限に揃えた）
- **1 つの秘密を複数の保管値と照らす**（回復コードを、保管した最大 10 件と照らす）なら、利用者ごとに 1 つのソルトを作り、ソルトを渡す版で作る。
  `IndexOfSaltedPassword` は、方式・回数・ソルトの組ごとに 1 回だけ導出するので、件数によらず 1 回の導出で済む
- V2 の文字列は「`$`」で始まらないので、V3 と見分けられる（V3 の照合は `false`）。V2 で保管した値は、ログインに成功したときに V3 で作り直して置き換える
- passlib の `pbkdf2_sha*` とは、回数の書き方と Base64 の字が違い、同じ形ではない

---

## 6. 共通鍵暗号の鍵の導出（`SymmetricCryptography`）

**パスワードから共有キーと初期化ベクタを導出する方式を変えると、既存の暗号文を復号できなくなる。**

- 方式は **PBKDF2-HMAC-SHA1**（`Rfc2898DeriveBytes` の従来の既定）。**共有キー → 初期化ベクタの順に、同じ導出から続けて取り出す**
- 2025/08/01 にハッシュを受ける版を足した際、7 引数版が自分自身を呼ぶ形になり、
  `EncryptString` / `DecryptString` が **`StackOverflowException` でプロセスごと落ちていた**（`catch` できない。#608 で修正）
- 同じとき net10.0 側は 2 回に分けて導出しており、**初期化ベクタが共有キーの先頭と同じ**になっていた（net48 とも暗号文が食い違う）。#608 で従来の方式に戻した

**オーバーロードへ委譲するときに引数を落とすと、自分自身を呼んでもコンパイルが通る**（警告も出ない）。

**鍵と IV を、どちらもパスワードとソルトから導出するので、同じパスワード・同じソルトなら毎回同じになる**（同じ平文は同じ暗号文。#821）。
方式と既定値（固定のソルト・反復 1 回）は、既存の暗号文のために変えない。代わりに、

- 既定のソルト・反復を使うコンストラクタ（引数なし・`algorithm` だけ・`algorithm` と `salt`）は **`[Obsolete]`**（警告。2026/12/17。#821）。
  基盤のテスト・ツール・Golden は、`DefaultSalt`・`DefaultStretching` を 3 引数で渡す（暗号文は同じ）
- **安全な使い方**（クラスの remarks）：暗号化のたびに乱数のソルト（16 バイト以上。`GetPassword.RandomByte`）と十分な反復（1,000 以上で、できるだけ大きく）を 3 引数で渡し、
  **ソルトと反復を暗号文と一緒に保存して、復号に同じ値を渡す**（NIST SP 800-132 5.1・5.2）。改ざんの検知が要る・新しく作るなら `Aead/` の認証付き暗号

---

## 7. 依存パッケージ

| パッケージ | 使っている所 |
|---|---|
| `BouncyCastle.NetCore` | `Aead/`（AES-GCM / AES-CBC）、ハッシュの一部（`GetHash` / `GetKeyedHash` / `HashAlgorithmCmnFunc`）、`GetPasswordHashV1` |
| `Newtonsoft.Json` | JWT のヘッダ・ペイロード、JWK |
| `System.Security.Cryptography.Xml`（net10.0 のみ） | `SignedXml2`（XML 署名。`Framework` の `SAML2Bindings` が使う） |

**`System.Security.Cryptography.Xml` は、参照している 4 箇所を同じ版で揃える**
（`Public.Security_netcore100.csproj` / `Business_netcore100.csproj` / `EncAndDecUtilCUICore.csproj` / `NuGet/Symbol_Public.Security.nuspec`）。
Dependabot は 1 プロジェクトずつしか上げないので、取り込んだら他も揃える（経緯は [`Frameworks/ANALYSIS.md`](../../../ANALYSIS.md) 12 節）。
net48 はこのパッケージを参照しない（BCL を使う）。

`jose-jwt` は**このアセンブリの依存ではない**。`Tests/Golden/EncAndDecUtilCUI` が、
相互運用の確認相手として参照している。

---

## 8. テスト

| 置き場 | 確かめること |
|---|---|
| `Tests/Golden/EncAndDecUtilCUI` | ほぼ全部の API を net48 / net10.0（Windows・Linux）で回し、結果ファイルと比べる。`jose-jwt` との相互運用も見る |
| `Tests/NUnit/TestPublic/Security/` | 単体テスト（カバレッジを意識）。ハッシュ・HMAC（RFC のテスト ベクタ）、共通鍵暗号（鍵の導出を .NET の API で組み立てて一致を見る）、パスワード、署名（パラメタ・XML・証明書・CNG）、公開鍵暗号、JWK（RFC 7638 の Thumbprint）、JWS、PEM、鍵交換、XML 署名。`JwsTypTests` / `JweTypTests` は `typ` の照合（#611）。**CNG を使うものは Windows だけで回す**（`[Platform("Win")]`） |
| `Tests/Else/EncAndDecUtil` | GUI での確認 |

**結果ファイルは 3 つある**（`Result48.txt` / `ResultCore100.txt` / `ResultCore100OnLinux.txt`）。
**OS で期待値が違うなら、それ自体を疑う**（3.1 節）。

---

## 9. 落とし穴

1. **ECDSA の CNG は Windows だけ**（3.1 節）。Linux では `_Param` の OpenSSL 版に分かれる。net48 には OpenSSL 版が無い。
2. **`Verify(jwt)` / `Decrypt(jwt, out ...)` は `typ` を見ない**（4 節）。見る版を使い分ける。
   **`Decrypt(jwt, out var p)`・`Decrypt(jwt, typ, out var p)`・`out _`・`Create(null)` はコンパイル エラー（CS0121）になる**（#826 で、`out string` と `out byte[]`、`Create(string)` と `Create(byte[])` の版が並んだため。
   施主の判断でオーバーロードにした）。`out string p` のように型を書く。2026-12-19 より前の版では `out var` で呼べた。JWS の `Verify(jwt, out byte[])` は新しく足した名前の並びなので、既存の呼び出しには当たらない。
   **`Create(null, typ, cty)`・`Create(null, typ, cty, jwk)` も CS0121 になる**（#836・#837 の、JWS・JWE の `Create(string, typ, cty)` と `Create(byte[], typ, cty)`。新しい版なので既存の呼び出しには当たらない。既存の `Create` は 1 引数で、引数の数が違う）
3. **V1 と V2 のパスワード ハッシュは互換でない。仕様**（5 節）。
4. **鍵の導出を変えると既存の暗号文が読めない**（6 節）。
5. **委譲で引数を落としても、自分自身を呼んでコンパイルが通る**（6 節）。呼ばれないコードは結果ファイルにも現れない。
6. **`System.Security.Cryptography.Xml` は 4 箇所を揃える**（7 節）。
7. **net10.0（Windows）の `X509Certificate2.GetDSAPublicKey()` は、2048 ビットの DSA 証明書を読めない**（「プロバイダーの公開キーは無効です」）。
   `X509Certificate2.PublicKey.GetDSAPublicKey()` なら読めるので、`AsymmetricAlgorithmCmnFunc.GetPublicKey` はこちらを使う。
   net48 の DSACng の秘密鍵は平文でエクスポートできないので、`DigitalSignX509` は写し直せなければそのまま使う（#626）。
8. **`RSACng.Create()` / `RSACryptoServiceProvider.Create()` は親の `RSA.Create()` で、派生クラスの名前で呼んでも既定の実装を返す。**
   `EnumASymmetricAlgorithm.RsaCng` は `new RSACng()` で作る（Windows のみ。Windows 以外は既定の実装）。
   **`RsaCsp` は `RSA.Create()` のまま**：net48 では RSACryptoServiceProvider になり、.NET ではその環境の既定の実装（Windows は CNG、Linux は OpenSSL）に読み替える。
   .NET の `RSACryptoServiceProvider` は OAEP-SHA256 などを持たないので、寄せると動いている呼び出しが例外になる（#628）。
9. **MAC・署名の値・パスワードのハッシュは、`FixedTimeComparer.AreEqual` で比べる**（#735）。`==`・`SequenceEqual` は一致しない位置で打ち切るので、
   比べる時間から正しい値を 1 バイトずつ当てる手がかりになりうる。`JWS_HMACSHA.Verify`・`MsgAuthCode.VerifyMAC`・`AeadAesCbc` の認証タグ・
   `GetPasswordHashV1` / `V2` の `EqualSaltedPassword` は、#735 からこれを使う。**null は false**（以前の `VerifyMAC`（バイト配列の版）・`AeadAesCbc` は、null の MAC・タグで例外だった）。
   net10.0 は `CryptographicOperations.FixedTimeEquals`、net48 は同じことをする自前の実装（net48 に `FixedTimeEquals` は無い）
10. **XML の要素は、名前空間と局所名で探す**（`XmlNode` の `["Signature"]` のように名前だけで探すと、接頭辞の付いた要素が見つからない）。
    `SignedXml2.Verify` は、Keycloak の `<dsig:Signature>` を見つけられず、正しい署名でも false だった。#739 から `["Signature", SignedXml.XmlDsigNamespaceUrl]` で探す。
    SAML2 の HTTP-POST Binding の検証（`SAML2Bindings.VerifyPost`）はすべてこれを通る（Redirect Binding はクエリの署名なので通らない）
11. **`SignedXml2.Create` の正規化は、`SignedInfo` も Exclusive C14N にする**（SAML 2.0 Core 5.4.3。#763）。`SignedXml` の既定は Inclusive C14N で、
    以前は参照の変換だけが Exclusive だった。**Exclusive C14N しか受けない SAML の SP（`ITfoxtec.Identity.Saml2`）が、MPAS の応答を検証できなかった**
    （Open棟梁 の部品どうしでは気付けない。#762 で別の実装を相手にして見つけた）。検証は署名に書かれた方式に従うので、以前の署名も検証できる
12. **`SignedXml2` は、RSA の鍵が 2048 ビットより短ければ、`Create` を `ArgumentException`、`Verify` を `false` にする**
    （NIST SP 800-131A Rev. 2 3 節 Table 2。#828）。判定は JWS・JWE と同じ `JwsFactory.HasAcceptableKeyLength`（#816）。
    検証は Legacy use（保存した署名を確かめるとき）なら許されるが、SAML のメッセージはその場で作られたものなので断る。
    **net48 の `RSA.Create()`・`new RSACryptoServiceProvider()` は 1024 ビット**なので、大きさを指定せずに作った鍵では署名できない
13. **`SignedXml2.Verify` は、受ける署名の方式（`SignatureMethod`）の一覧を渡す版で、方式を限れる**（#822）。
    `Reference` の `DigestMethod` も、一覧の方式のハッシュ（`rsa-sha256` なら `sha256`）だけを受ける。**一覧を渡さない版は、従来どおり限らない**（`rsa-sha1` も受ける）。
    SAML の口（`SAML2Bindings.VerifyPost`）は、既定で `rsa-sha256`・`384`・`512` を渡す
14. **`JWS`・`JWE` のインスタンスを、要求の間で共有して並行に使わない**（4 節。#839）。鍵のオブジェクトを使い回すので、.NET が保証しない使い方になる
    （`JWS_HS*` は呼び出しごとに `HMAC` を作るが、`JWSHeader` は書き換えられる共有の状態なので、同じく共有しない）。
    `typ` などを引数で渡す版（#836・#837）は、ヘッダの値が後の呼び出しに残らないようにするもので、スレッドセーフにするものではない

---

## 10. 作業チェックリスト

- [ ] net10.0 は `NETSTD` が定義されている。既存の書き方（`#if NETSTD`）に合わせてよい
- [ ] 鍵の導出・ハッシュの既定・出力の形式を変えない（既存のデータが読めなくなる）。変えるなら新しいオーバーロードか新しいクラスにする
- [ ] Windows と Linux で振る舞いが分かれる箇所（CNG / OpenSSL）を両方考える
- [ ] `EncAndDecUtilCUI` の結果ファイル 3 つの差分を見る。`False` の期待値は仕様か確かめる
- [ ] パッケージの版を変えたら 4 箇所（7 節）と nuspec を揃える
- [ ] 秘密に由来する値（MAC・署名の値・ハッシュ）を `==`・`SequenceEqual` で比べていないか（`FixedTimeComparer`。9 節の 9）
- [ ] 未修正の弱点を見つけたら、**文書に書かず先に報告する**（`AGENTS.md`「セキュリティの指摘」）
