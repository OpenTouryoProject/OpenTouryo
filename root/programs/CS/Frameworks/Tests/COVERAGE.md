# COVERAGE.md — NUnit のカバレッジ

対象: `root/programs/CS/Frameworks/Tests/NUnit`（C# 側の NUnit テスト）

本書の表は、**`2_RunAllTests.ps1 -Coverage` が書く**（[`CoverageReport.ps1`](../../../../files/tools/PowerShell/Verify/CoverageReport.ps1)）。
**`COVERAGE:BEGIN` から `COVERAGE:END` の間は手で直さない。** 次の `-Coverage` で上書きされる。

> **カバレッジは判定に使わない。** どこを書き足すかを選ぶための指針である（[`README.md`](README.md)「カバレッジを見て対象を選ぶ」）。
> **Golden のテストが通している行は数えていない。** 低い数字は「NUnit で確かめていない」という意味である。

## 更新のしかた

```powershell
cd root\programs
.\2_RunAllTests.ps1 -Coverage -LocalServicesDir <LocalServicesOnDocker のフォルダ>
```

1. NUnit の 4 プロジェクト（`TestPublic`・`TestPublicNLog`・`TestPublicDb`・`TestFramework`）を 1 回のバッチで回して判定する
2. `-Linux` と同じく、`TestPublic` を Linux のコンテナで回す（**docker が要る**）
3. `-CrossDb` と同じく、Oracle → MySQL → PostgreSQL を **1 つずつ**「起動 → `TestPublicDb` → 停止」する
4. **全部 OK なら**、この実行で作られた net10.0 のカバレッジを合算して、表を丸ごと置き換える

- **普通の実行（`-Coverage` なし）は、本書を書き換えない。** カバレッジは画面に表示するだけ
- **1 つでも NG があれば書かない**（前の値のまま）。`-Only` / `-SkipBuild` / `-Linux` / `-CrossDb` とは同時に指定できない
- DB のコンテナは LocalServicesOnDocker の CHEATSHEET に従って扱われる（[`14_TESTING.md`](../../../14_TESTING.md) の冒頭）
- 本書が書き換わるのは `Result*.txt` と同じ副作用である。**コミットするかは人が決める**

## 読み方

- **合算**：アセンブリごとに、**どれかの計測で 1 回でも通った行**を数える（行の和集合）。
  たとえば `OpenTouryo.Public` には、`TestPublic` で通った行に加えて、
  `TestPublicNLog`（NLog の経路）と `TestPublicDb`（`BaseDam`・`DamSqlSvr` など、各 DBMS の回を含む）で通った行も入る。
  Dam（`DamManagedOdp` / `DamMySQL` / `DamPstGrS`）には、その DBMS を起動した回で通った行が入る。
  **Linux の回の行も入る**（`DigitalSignECDsaOpenSsl` など、OpenSSL を使う Linux 専用のコード）
- **`OpenTouryo.Framework` は、アセンブリ全体ではなく、`TestFramework` の対象モジュールごとの行と、その計の行で出す。**
  対象は単体で使える部品（`Authentication`・`Exceptions`）だけで、親クラス（`Business`・`Dao`・`Presentation`・`Transmission`）は
  組み合わせて使うもので、NUnit では通さない（疎通でカバレッジを取る案は別件）。全体の割合を出しても低く出るだけで、指針にならない。
  対象モジュールの一覧は `2_RunAllTests.ps1` の TestFramework の定義（`CoverageModules`）が持つ。
  **`CmnJwtToken` は、`jws`・`jwe` を渡さずに設定の鍵を使う経路のうち、JWE の復号（`CmnClientParams.RsaPfxFilePath`）・`kid` から JWK Set を引く検証（`OAuth2AndOIDCParams.JwkSetFilePath`・`JwkSetStore`）・ES256 の証明書（`EcdsaCerFilePath`）を通していない**ので、その分だけ低く出る（RS256 の証明書（`RsaCerFilePath`）の経路は通している）。
  partial に分けたクラス（`SAML2Bindings`・`SAML2Client`・`OAuth2AndOIDCClient`）は、ファイルごとの行で出す（#634）。
  `SAML2Bindings.cs` の書きかけの XSD による検証（`VerifyByXsd`。通していなかった）は、#787 で消した（それより前に測った値は、その行を含む）
- **行**：通った行 / 全体の行。行は (ファイル, 行番号) で重複を除いて数える
- **分岐（下限）**：分岐のある行ごとに、**最も多くの分岐を通した計測**の数を採る。
  どの分岐を通ったかまではカバレッジのファイルに無いため、計測をまたいだ和集合は取れない。
  **実際の値はこれ以上**である
- **net10.0 だけ**を数える（net48 の回はカバレッジを取らない）。Linux の回も net10.0 である
- **コミット**：計測したときの HEAD。ワーキング ツリーに未コミットの変更があれば `+` が付く
  （テストの副産物の `Result*.txt` と、本書の変更は数えない）

クラス・行の単位の詳細は、HTML の [`CoverageHtml/index.html`](./CoverageHtml/index.html) で見る。

- `-Coverage` の回に、表と同じカバレッジ ファイルから ReportGenerator が作る（[`.config/dotnet-tools.json`](../../../.config/dotnet-tools.json) のローカル ツールを `dotnet tool restore` で用意する。用意できなければ作らない）
- **Git 管理外**（`.gitignore`）なので、リンクは手元で `-Coverage` を回した後にだけ開ける
- 合算は ReportGenerator が行うため、**割合は上の表と一致しないことがある**（Framework を対象モジュールに絞らない、分岐の数え方が違う）

元のデータは、各計測の `coverage.cobertura.xml`（`NUnit\TestResults` の下。`2_RunAllTests.ps1` が場所を表示する）である。

<!-- COVERAGE:BEGIN -->

- 計測した日時 : 2026/12/04 13:12
- コミット : 602a4424
- 合算した計測（8 件） : NUnit TestPublic (net10.0) / NUnit TestPublicNLog (net10.0) / NUnit TestPublicDb (net10.0) / NUnit TestFramework (net10.0) / NUnit TestPublic (Linux) / TestPublicDb (net10.0) [oracle] / TestPublicDb (net10.0) [mysql] / TestPublicDb (net10.0) [postgres]

| アセンブリ（: モジュール） | 行 | 行数（通過／全体） | 分岐（下限） | 分岐数（通過／全体） |
|---|---:|---:|---:|---:|
| OpenTouryo.DamManagedOdp | 89.1% | 261 / 293 | 83.3% | 55 / 66 |
| OpenTouryo.DamMySQL | 89.1% | 261 / 293 | 83.3% | 55 / 66 |
| OpenTouryo.DamPstGrS | 89.0% | 259 / 291 | 83.3% | 55 / 66 |
| OpenTouryo.Framework : Authentication/AuthenticationHeader.cs | 98.8% | 165 / 167 | 93.8% | 60 / 64 |
| OpenTouryo.Framework : Authentication/SAML2Enum.cs | 100.0% | 142 / 142 | 100.0% | 56 / 56 |
| OpenTouryo.Framework : Authentication/SAML2Bindings.cs | 88.6% | 101 / 114 | 57.8% | 37 / 64 |
| OpenTouryo.Framework : Authentication/SAML2Bindings.Encoding.cs | 98.7% | 224 / 227 | 96.8% | 120 / 124 |
| OpenTouryo.Framework : Authentication/SAML2Bindings.SP.cs | 98.7% | 156 / 158 | 78.1% | 25 / 32 |
| OpenTouryo.Framework : Authentication/SAML2Bindings.IdP.cs | 100.0% | 194 / 194 | 95.2% | 40 / 42 |
| OpenTouryo.Framework : Authentication/SAML2Client.cs | 100.0% | 72 / 72 | 87.5% | 14 / 16 |
| OpenTouryo.Framework : Authentication/SAML2Client.VerifyResponse.cs | 100.0% | 128 / 128 | 93.8% | 30 / 32 |
| OpenTouryo.Framework : Authentication/SAML2Client.VerifyResponseWithReason.cs | 97.6% | 241 / 247 | 86.9% | 106 / 122 |
| OpenTouryo.Framework : Authentication/SAML2Client.VerifyRequest.cs | 95.2% | 59 / 62 | 90.9% | 20 / 22 |
| OpenTouryo.Framework : Authentication/SAML2Client.CreateResponse.cs | 100.0% | 63 / 63 | 92.9% | 13 / 14 |
| OpenTouryo.Framework : Authentication/SAML2VerifyResult.cs | 100.0% | 41 / 41 | - | 0 / 0 |
| OpenTouryo.Framework : Authentication/SAML2Metadata.cs | 94.7% | 144 / 152 | 92.3% | 48 / 52 |
| OpenTouryo.Framework : Authentication/SAML2Attributes.cs | 97.1% | 132 / 136 | 92.9% | 52 / 56 |
| OpenTouryo.Framework : Authentication/OAuth2AndOIDCClient.cs | 93.3% | 84 / 90 | 97.2% | 35 / 36 |
| OpenTouryo.Framework : Authentication/OAuth2AndOIDCClient.Grants.cs | 100.0% | 177 / 177 | 100.0% | 24 / 24 |
| OpenTouryo.Framework : Authentication/OAuth2AndOIDCClient.TokenManagement.cs | 100.0% | 158 / 158 | 100.0% | 10 / 10 |
| OpenTouryo.Framework : Authentication/OAuth2AndOIDCClient.ExtensionGrants.cs | 100.0% | 174 / 174 | 100.0% | 6 / 6 |
| OpenTouryo.Framework : Authentication/OAuth2AndOIDCClient.AuthZRequest.cs | 92.5% | 62 / 67 | - | 0 / 0 |
| OpenTouryo.Framework : Authentication/OAuth2AndOIDCClient.OpenIDConnect.cs | 100.0% | 40 / 40 | 100.0% | 6 / 6 |
| OpenTouryo.Framework : Authentication/OAuth2AndOIDCClient.ClientRegistration.cs | 100.0% | 46 / 46 | 100.0% | 4 / 4 |
| OpenTouryo.Framework : Authentication/OAuth2AndOIDCClient.DPoP.cs | 99.2% | 119 / 120 | 90.0% | 27 / 30 |
| OpenTouryo.Framework : Authentication/OAuth2AndOIDCSpec.cs | 100.0% | 136 / 136 | 98.6% | 73 / 74 |
| OpenTouryo.Framework : Authentication/DPoPProof.cs | 94.2% | 195 / 207 | 89.6% | 95 / 106 |
| OpenTouryo.Framework : Authentication/RemoteJwkSetStore.cs | 97.4% | 296 / 304 | 92.6% | 87 / 94 |
| OpenTouryo.Framework : Authentication/JwkSetDocument.cs | 93.9% | 46 / 49 | 85.7% | 12 / 14 |
| OpenTouryo.Framework : Authentication/CmnClientParams.cs | 100.0% | 98 / 98 | 100.0% | 18 / 18 |
| OpenTouryo.Framework : Authentication/CmnServerParams.cs | 100.0% | 44 / 44 | 100.0% | 12 / 12 |
| OpenTouryo.Framework : Authentication/CmnJwtToken.cs | 84.0% | 268 / 319 | 88.4% | 122 / 138 |
| OpenTouryo.Framework : Authentication/AccessToken.cs | 100.0% | 78 / 78 | 90.0% | 27 / 30 |
| OpenTouryo.Framework : Authentication/IdToken.cs | 100.0% | 143 / 143 | 99.2% | 119 / 120 |
| OpenTouryo.Framework : Authentication/ResponseObject.cs | 100.0% | 87 / 87 | 96.2% | 25 / 26 |
| OpenTouryo.Framework : Authentication/JwtAssertion.cs | 97.8% | 225 / 230 | 94.3% | 66 / 70 |
| OpenTouryo.Framework : Authentication/RequestObject.cs | 97.5% | 270 / 277 | 92.7% | 102 / 110 |
| OpenTouryo.Framework : Authentication/ClaimsInRO.cs | 100.0% | 34 / 34 | 85.7% | 12 / 14 |
| OpenTouryo.Framework : Exceptions/BusinessApplicationException.cs | 100.0% | 16 / 16 | - | 0 / 0 |
| OpenTouryo.Framework : Exceptions/BusinessSystemException.cs | 100.0% | 11 / 11 | - | 0 / 0 |
| OpenTouryo.Framework : Exceptions/FrameworkException.cs | 100.0% | 11 / 11 | - | 0 / 0 |
| **OpenTouryo.Framework（対象モジュールの計）** | 97.1% | 4,680 / 4,819 | 91.8% | 1,503 / 1,638 |
| OpenTouryo.Public | 81.3% | 6,291 / 7,735 | 70.1% | 1,502 / 2,144 |
| OpenTouryo.Public.Security | 94.2% | 3,286 / 3,487 | 87.7% | 600 / 684 |

<!-- COVERAGE:END -->
