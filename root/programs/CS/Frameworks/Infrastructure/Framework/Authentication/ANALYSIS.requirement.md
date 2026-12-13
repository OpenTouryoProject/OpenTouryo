# ANALYSIS.requirement.md — 仕様の要求の一覧と、受け持つテスト（Framework.Authentication）

対象: `Touryo.Infrastructure.Framework.Authentication`（`Framework/Authentication/`） / 最終更新: 2026-12-14（#756 で作成。SAML 2.0 の節）

上位: [`Framework/ANALYSIS.md`](../ANALYSIS.md)（8 節 認証） / 品質の羅針盤: [`QUALITY.md`](../../../../../../../QUALITY.md) 1 節（リスク「高」）

**仕様の MUST・MUST NOT・SHALL を 1 行 1 要求で抜き出し、部品のどのクラスとメソッドが受け持つか、どのテストで測るかを対応させる。**
`Framework/ANALYSIS.md` の 8 節は、**部品の作り（どう振る舞うか）**の側から書くので、ズレていないと思っている所の漏れは見えない。本書は、仕様の文面の側から漏れを探す。

- **判定の基準を、使う側の外に置く**（#756）。部品は、汎用認証サイト（MPAS。OP・IdP の側）と `Samples4SpRp`（RP・SP の側）の両方で使われている。
  使う側の E2E で確かめると、**同じ部品どうしで、仕様の読み違いを共有しうる**。部品の行は、仕様の文面に照らして、**部品の単体テスト**で判定する（MPAS の E2E は、関連として書くだけ）
- **本書は公開ファイルである。** 未修正のセキュリティの弱点は書かない（[`AGENTS.md`](../../../../../../../AGENTS.md)「セキュリティの指摘は、公開される前に確認を取る」）
- **要求の文面は、原典の要旨を日本語で書く。** 正は原典である（各節の冒頭に版と URL）
- **抜き出す役とレビューする役は、別のモデルにする**（#756。MultiPurposeAuthSite#469 と同じ）
- MPAS の一覧（MultiPurposeAuthSite の `root/programs/ANALYSIS-IdP/ANALYSIS-IdP.requirement.md`。ID は `REQ-…`）で「部品」と書いた行は、本書の行（`OTR-REQ-…`）を指す

## 書き方

- **ID**：`OTR-REQ-<仕様>-<節>-<番号>`。番号は、節の中の順番（例 `OTR-REQ-SAML-PROF-4.1.4.3-2`）。**MPAS の `REQ-…` と見分けるため、`OTR-` を付ける**。
  **ID は変えない**（テストの根拠から引くため）。要求を足すときは、節の中で次の番号を使う
- **役**：部品が受け持つ役。SAML 2.0 は SP（応答を受ける・要求を送る）と IdP（要求を受ける・応答を作る・メタデータを作る）。同じ部品が両方の役で使われるため、役で分ける
- **部品**：受け持つクラスとメソッド
- **テスト**：受け持つ単体テスト（`クラス名.メソッド名`。`TestFramework/Authentication/` の下。`SignedXml2Tests` は `TestPublic/Security/Xml/`）。
  **`[Basis]` の節が行の節と同じなら「測る」**。`[Observation]` のテストが当たるなら「一部」とし、`[Basis]` に替える候補にする（替えるのは人が根拠を確かめてから。`QUALITY.md` 7 節）。
  **根拠の無い（未分類の）テストが当たる行は、テストの入力と期待値を読んで判定した**（`Wrapping_*`・`VerifyResponse_Post`・`CreateResponse_RoundTrip` など）。行の節を `[Basis]` に足す候補である
- **判定**

  | 判定 | 意味 |
  |---|---|
  | 測る | 部品の単体テストが、要求に照らして確かめている |
  | 一部 | 要求の一部だけを確かめている。残りを括弧に書く |
  | 無い | 測るテストが無い（#756 の作業で 0 件にする。テストを足すか、起票するか、測らない理由を書く） |
  | 要確認 | テストの範囲が、要求に届いているかを確かめていない |
  | 不適合 | 仕様と違う振る舞いを確かめた。起票した Issue を書く |
  | 測らない | 理由を書く（使う側が決める・部品が持たない機能・配備で決まる）。使う側が受け持つなら、MPAS の行を書く |

- **テストの根拠（`[Basis]`）に、行の ID を書いてよい**（仕様の節の書き方と並べる。`SAML2RequirementTests` が書いている）
- **SHOULD・MAY は書かない**（測る対象ではない）。ただし、部品の振る舞いを説明するのに要るものは、行の括弧に書く

---

## 1. SAML 2.0

原典：OASIS の SAML 2.0（2005-03-15）の
Core <https://docs.oasis-open.org/security/saml/v2.0/saml-core-2.0-os.pdf>・
Bindings <https://docs.oasis-open.org/security/saml/v2.0/saml-bindings-2.0-os.pdf>・
Profiles <https://docs.oasis-open.org/security/saml/v2.0/saml-profiles-2.0-os.pdf>・
Metadata <https://docs.oasis-open.org/security/saml/v2.0/saml-metadata-2.0-os.pdf>。
**Errata 05**（2012-05-01）<https://docs.oasis-open.org/security/saml/v2.0/errata05/os/saml-v2.0-errata05-os.pdf> で直った文面で読む
（Profiles §4.1.4.2・§4.1.4.3・§4.1.4.5 は E26 の「New」の文面）。
ID の `<仕様>` は `SAML-CORE`・`SAML-BIND`・`SAML-PROF`・`SAML-META`。

**部品が持つもの**：Web Browser SSO の profile（Profiles §4.1）の、HTTP-Redirect と HTTP-POST の Binding。
**持たないもの**（行を作らない）：Artifact・SOAP の Binding、Single Logout、Name Identifier の管理、属性の照会、暗号化（`EncryptedID`・`EncryptedAssertion`）、proxy（`ProxyCount`・`IDPList`）。

**XML への攻撃**（署名の付け替え・XXE・XML 爆弾・コメントの挿入）は、MUST の一覧からは出ない。部品のテストは
`SAML2AttackTests`（署名の付け替え。#753・#769）・`SAML2XmlParsingTests`（XXE・XML 爆弾・コメント。#770）・`SignedXml2Tests` にある。
本書では、署名の付け替えに当たる MUST（Core §5.4.2）の行から指す。

### 1.1 SP の役：応答を受ける（`SAML2Client.VerifyResponseWithReason`）

**理由つきの版（`VerifyResponseWithReason`）を主に測る。** bool 版の `VerifyResponse`（`[Obsolete]`）は、同じ照合を持つ（`SAML2ClientTests` が両方を回す）。
**期待値（相手の Issuer・SP の entityID・ACS の URL・送った要求の ID・`RelayState`）を渡すのは使う側**で、渡さない（空）と照らさない（引数の XML コメント）。
下の「測る」は、照合の行なら、期待値を渡したときの振る舞いである（署名の行のテストは、照合に掛からないよう、ACS の URL・要求の ID を渡さない）。

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-SAML-CORE-1.3.1-1 | 文字列の値は、完全な二進の比較で比べる（大文字・小文字を区別しない比較に頼らない） | `VerifyResponseWithReason`（Issuer・Audience・Recipient・Destination・InResponseTo の照合） | `SAML2RequirementTests.Sp_Issuer_ExactMatch` | 測る（Issuer で測る。ほかの値も同じ `==` の比較） |
| OTR-REQ-SAML-CORE-1.3.4-1 | ID を名乗る要素は、ちょうど 1 つ | `SignedXml2.Verify`（署名の対象の ID の要素が 1 つ） | `SAML2AttackTests.DuplicateId_OtherNamespace_Rejected`・`AssertionOnlySigned_DuplicateAssertionId_Rejected`・`SignedXml2Tests.SignatureWrapping_DuplicateId_False` | 測る |
| OTR-REQ-SAML-CORE-3.2.2-1 | 応答の署名が在れば確かめ、正しくなければ中身に頼らない | `VerifyResponseWithReason`（`SignatureInvalid`） | `SAML2ClientTests.VerifyResponse_Rejected`・`SAML2AttackTests.Legitimate_ResponseSigned_Accepted`・`BothSigned_BrokenResponseSignature_Rejected`・`SAML2XmlParsingTests.BrokenSignatureValue_Rejected` | 測る（Response に署名が在れば、Assertion の署名に逃げない。#769） |
| OTR-REQ-SAML-CORE-2.3.3-1 | Assertion の署名が在れば確かめ、正しくなければ中身に頼らない | `VerifyResponseWithReason`（Assertion だけを署名した応答） | `SAML2AttackTests.AssertionOnlySigned_Legitimate_Accepted`・`AssertionOnlySigned_EditUnsignedResponse_Rejected`・`AssertionOnlySigned_EmptyResponseSignature_Rejected` | 測る（#769） |
| OTR-REQ-SAML-CORE-5.4.2-1 | 署名は、署名する要素の根の ID への、同じ文書の参照を 1 つだけ持つ（付け替えた署名を受けない） | `SignedXml2.Verify`・`VerifyResponseWithReason` | `SAML2AttackTests.Wrapping_*`（4 つ）・`SignedXml2Tests.SignatureWrapping_WrongReference_False` | 測る（#753） |
| OTR-REQ-SAML-CORE-5.4.4-1 | 署名の対象から、メッセージの中身を外していないことを確かめる | `SignedXml2.Verify`（.NET の `SignedXml` は、既定で安全な変換だけを受ける） | `SAML2RequirementTests.Sp_SignatureWithExcludingTransform_Rejected` | 測る（XPath の変換で NameID を外した署名を、書き換えの有無によらず断る（net48・net10.0 で確かめた）。**部品は Reference の Transform を確かめず、断るのは .NET の `SignedXml.CheckSignature`**（既定で、受ける変換を限っている）。部品の約束ではないので、.NET の変更で変わりうる） |
| OTR-REQ-SAML-CORE-3.2.2-2 | 応答の `InResponseTo` は、要求の ID と一致する | `VerifyResponseWithReason`（`InResponseToMismatch`） | `SAML2ClientTests.InResponseTo_Conflicted`・`SAML2MetadataTests.VerifyResponseWithReason_Valid`・`VerifyResponseWithReason_Reasons` | 測る |
| OTR-REQ-SAML-CORE-3.2.2-3 | 応答に `Destination` が在れば、受けた場所と照らし、違えば捨てる | `VerifyResponseWithReason`（`DestinationMismatch`） | `SAML2AttackTests.Destination_OtherSp_ResponseSigned_Rejected`・`Destination_Matches_Accepted`・`SAML2ClientTests.Redirect_Destination` | 測る（#792。Assertion だけを署名した応答では、`Destination` は署名の外なので照らさない：`Destination_AssertionOnlySigned_NotMatched`） |
| OTR-REQ-SAML-BIND-3.5.5.2-1 | 署名したメッセージ（HTTP-POST）は `Destination` を持ち、受け手は受けた場所と一致することを確かめる | `VerifyResponseWithReason` | `SAML2AttackTests.Destination_AbsentOrEmpty_ResponseSigned_Rejected`・`Destination_OtherSp_ResponseSigned_Rejected` | 測る（#792。無い・空も断る） |
| OTR-REQ-SAML-BIND-3.4.5.2-1 | 署名したメッセージ（HTTP-Redirect）は `Destination` を持ち、受け手は受けた場所と一致することを確かめる | `VerifyResponseWithReason` | `SAML2ClientTests.Redirect_Destination` | 測る（#792） |
| OTR-REQ-SAML-CORE-2.5.1.1-1 | 条件（`Conditions`）で Invalid になった Assertion は拒否する（`NotBefore`・`NotOnOrAfter` の外、`AudienceRestriction` に SP の識別子が無い） | `VerifyResponseWithReason`（`NotYetValid`・`Expired`・`AudienceMismatch`） | `SAML2ClientTests.NotBefore_Future_Rejected`・`NotOnOrAfter_Expired`・`IdPSideTests.Response_AudienceIsSpEntityId` | 測る（#733） |
| OTR-REQ-SAML-CORE-2.5.1.1-2 | 条件を評価できない（Indeterminate）Assertion は拒否する（読めない時刻・知らない条件） | `VerifyResponseWithReason` | `SAML2ClientTests.NotBefore_Unreadable`・`NotBefore_SubjectConfirmationDataUnreadable`・`NotOnOrAfter_Unreadable` | **不適合（#798）**（読めない時刻は断る。**§2.5.1 に無い条件（`<saml:Condition xsi:type>` など）は、見ずに通す**） |
| OTR-REQ-SAML-CORE-2.5.1.4-1 | `AudienceRestriction` が複数なら、それぞれを独立に評価する | `VerifyByXPath`（Audience がちょうど 1 つ） | `IdPSideTests.Response_MultipleAudiences`（`[Observation]`） | 一部（Audience を 1 つだけ受け、複数の Audience・複数の `AudienceRestriction` は断る。仕様より厳しい。#693。`[Basis]` に替える候補ではない（仕様からは決まらない）） |
| OTR-REQ-SAML-PROF-4.1.4.2-1 | 応答の `Issuer` は（在れば）、各 Assertion の `Issuer` は、応答した IdP の識別子。すべての Assertion は同じ発行者 | `VerifyResponseWithReason`（`IssuerMismatch`・`Conflicted`） | `SAML2ClientTests.Issuer_Conflicted`・`SAML2AttackTests.ResponseIssuerOmitted_Accepted`・`ResponseIssuerOmitted_OtherIssuer_IssuerMismatch` | 測る（#777） |
| OTR-REQ-SAML-PROF-4.1.4.3-1 | bearer の `SubjectConfirmationData` の `Recipient` が、応答を受けた ACS の URL と一致する | `VerifyResponseWithReason`（`RecipientMismatch`） | `SAML2ClientTests.RecipientMismatch` | 測る |
| OTR-REQ-SAML-PROF-4.1.4.3-2 | bearer の `SubjectConfirmationData` の `NotOnOrAfter` が過ぎていない（時計のずれは許してよい） | `VerifyResponseWithReason`（`Expired`） | `SAML2ClientTests.NotOnOrAfter_Expired`・`NotOnOrAfter_PicksShorter` | 測る（`Conditions` の `NotOnOrAfter` と早い方で比べる。ずれは許さない（厳しい側）） |
| OTR-REQ-SAML-PROF-4.1.4.3-3 | bearer の `SubjectConfirmationData` の `InResponseTo` が、送った要求の ID と一致する。求めていない応答なら、在ってはならない | `VerifyResponseWithReason`（`InResponseToMismatch`） | `SAML2ClientTests.InResponseTo_Conflicted` | 一部（送った要求の ID を渡せば照らす。**求めていない応答（§4.1.5）を受けるかは使う側**が決め、そのときの「在ってはならない」は部品では照らさない。MPAS は求めていない応答を受けない：REQ-SAML-PROF-4.1.4.3-4） |
| OTR-REQ-SAML-PROF-4.1.4.3-4 | 頼る Assertion が、ほかの点でも妥当であることを確かめる。Assertion が複数なら、それぞれを独立に評価する | `VerifyByXPath`（Assertion がちょうど 1 つ）・`VerifyResponseWithReason` | `SAML2AttackTests.Wrapping_EvilAssertionInResponse_Rejected`（2 つ目の Assertion を足した応答を断る） | 測る（**Assertion を 1 つだけ受ける**。複数は断る（仕様より厳しい）） |
| OTR-REQ-SAML-PROF-4.1.4.3-5 | 確かめるのは、bearer（`Method` が `urn:oasis:names:tc:SAML:2.0:cm:bearer`）の `SubjectConfirmation`。この profile で使う Assertion は、bearer の確認を持つ（§4.1.4.2） | `VerifyResponseWithReason` | — | **不適合（#798）**（`Method` を見ない） |
| OTR-REQ-SAML-PROF-4.1.4.5-1 | HTTP-POST で受けた応答の各 Assertion は、署名で守られている（Assertion か Response の署名） | `VerifyResponseWithReason` | `SAML2AttackTests.ResponseSigned_StripSignature_Rejected`・`AssertionOnlySigned_Legitimate_Accepted` | 測る（#769） |
| OTR-REQ-SAML-PROF-4.1.4.5-2 | bearer の Assertion の送り直しを防ぐ（使った ID を控える） | — | — | 測らない（**使う側**。部品は状態を持たない。MPAS は REQ-SAML-PROF-4.1.4.5-2） |
| OTR-REQ-SAML-BIND-3.4.4.1-1 | HTTP-Redirect の署名には、`SigAlg` を付ける | `VerifyResponseWithReason`（`NoSigAlg`） | `SAML2ClientTests.Redirect_NoSigAlg` | 測る |
| OTR-REQ-SAML-BIND-3.4.4.1-2 | HTTP-Redirect の署名は、受けたままの URL 符号化の値で、決まった順（`SAMLResponse`・`RelayState`・`SigAlg`）に並べて確かめる | `SAML2Bindings.VerifyRedirect`・`TryReadRedirectParameters` | `SAML2BindingsTests.Redirect_SignedPartOnly`・`Redirect_VerifyAndDecodeReadTheSameValue`・`Redirect_EmptyRelayStateIsNotSigned` | 測る（#649。空の `RelayState=` を含めて署名する相手は、互換のために受ける：`Redirect_EmptyRelayStateSignedByPeer`（`[Observation]`）） |
| OTR-REQ-SAML-BIND-3.4.4.1-3 | HTTP-Redirect の署名を確かめる（`Signature` が無い・壊れた署名を通さない） | `VerifyResponseWithReason`（`SignatureInvalid`） | `SAML2RequirementTests.Sp_RedirectResponse_MissingOrBrokenSignature_Rejected` | 測る（無い・空・壊れている） |
| OTR-REQ-SAML-BIND-3.4.4-1 | HTTP-Redirect の DEFLATE の符号化を扱う | `SAML2Bindings.DecodeRedirect` | `SAML2BindingsTests.Redirect_EncodeAndDecode`・`Redirect_EncodeAndDecode_NonAscii` | 測る |
| OTR-REQ-SAML-BIND-3.5.4-1 | HTTP-POST の値は、Base64 で符号化した XML | `SAML2Bindings.DecodePost` | `SAML2BindingsTests.Post_SignAndVerify`・`Post_SignAndVerify_NonAscii` | 測る |

- **Assertion を 1 つだけ受ける**（`VerifyByXPath`）。複数の Assertion を返す IdP の応答は断る。仕様は複数を許すので、利用者の IdP がそう返すなら、受けられない（今のところ報告は無い）
- **`Address`・`SessionNotOnOrAfter` は読まない**（§4.1.4.3 では MAY・SHOULD）

### 1.2 SP の役：要求を送る（`SAML2Client.CreateRedirectRequest`・`CreatePostRequest2`、`SAML2Bindings.CreateRequest`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-SAML-PROF-4.1.4.1-1 | 送る `AuthnRequest` は `Issuer` を持ち、SP の識別子を入れる。`Format` は省くか `entity` | `SAML2Bindings.CreateRequest` | `SAML2RequirementTests.Request_Issuer`・`SAML2BindingsTests.CreateRequest_IssuerIsEscaped` | 測る（`Format` は付けない） |
| OTR-REQ-SAML-BIND-3.4.5.2-2 | 署名して送る要求（HTTP-Redirect）の `Destination` に、送り先の URL を入れる | `SAML2Client.CreateRedirectRequest`（`destination` を受ける版） | `IdPSideTests.CreateRequest_Destination`・`SAML2ClientTests.ConfigOverloads_Destination` | 測る（#693。`destination` を受けない版は `[Obsolete]`） |
| OTR-REQ-SAML-BIND-3.5.5.2-2 | 署名して送る要求（HTTP-POST）の `Destination` に、送り先の URL を入れる | `SAML2Client.CreatePostRequest2` | `IdPSideTests.CreateRequest_Destination`・`CreatePostRequest2_DestinationAndVerify`・`SAML2ClientTests.ConfigOverloads_CreatePostRequest2` | 測る（#693・#785） |
| OTR-REQ-SAML-BIND-3.4.4.1-4 | HTTP-Redirect の署名は、`SAMLRequest`・`RelayState`・`SigAlg` をこの順につないだものに掛け、`SigAlg` と `Signature`（Base64）を付ける。空の `RelayState` は署名の対象に含めない | `SAML2Bindings.EncodeAndSignRedirect` | `SAML2BindingsTests.Redirect_SignAndVerify`・`Redirect_Request_SignedPartOnly`・`Redirect_EmptyRelayStateIsNotSigned`・`Redirect_SigAlgByHash` | 測る（#649） |
| OTR-REQ-SAML-BIND-3.4.3-1 | 送る `RelayState` は 80 バイト以下 | — | — | 測らない（**使う側**が渡す値。部品は長さを確かめない） |

### 1.3 IdP の役：要求を受ける（`SAML2Client.VerifyRequest`、`SAML2Bindings.VerifyRedirect`・`VerifyPost`）

**部品が確かめるのは、署名と XML の構造まで**（`VerifyRequest` の remarks）。ACS の URL・Binding・`Destination` の照合と、署名の無い要求を受けるか（`WantAuthnRequestsSigned`）は、使う側が決める。

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-SAML-CORE-3.2.1-1 | 要求の署名が在れば確かめ、正しくなければ中身に頼らない | `VerifyRequest` | `IdPSideTests.VerifyRequest_RoundTrip`・`VerifyRequest_Rejected`・`SAML2RequirementTests.IdP_RedirectRequest_MissingOrBrokenSignature_False`・`IdP_PostRequest_MissingOrBrokenSignature_False` | 測る（**署名が無ければ、検証の結果が成功にならない**。断るかは使う側） |
| OTR-REQ-SAML-CORE-5.4.2-2 | 要求の署名は、根の ID への同じ文書の参照を 1 つだけ持つ（付け替えた署名を受けない） | `VerifyRequest`・`SignedXml2.Verify` | `SAML2RequirementTests.IdP_PostRequest_SignatureWrapping_False` | 測る（署名した要求を偽の根の `Extensions` に包む。偽の根の ID が別でも同じでも断る） |
| OTR-REQ-SAML-BIND-3.4.4.1-5 | HTTP-Redirect の要求の署名を、受けたままの値で確かめる（`Signature` が無い・壊れた署名を通さない） | `VerifyRequest`・`SAML2Bindings.VerifyRedirect` | `SAML2BindingsTests.Redirect_Request_SignedPartOnly`・`SAML2RequirementTests.IdP_RedirectRequest_MissingOrBrokenSignature_False` | 測る（#649） |
| OTR-REQ-SAML-PROF-4.1.4.1-2 | 要求の `Issuer` は在る | `VerifyByXPath`（要求の Issuer がちょうど 1 つ） | `SAML2RequirementTests.Request_Issuer` | 測る（`Format` の値は確かめない。登録を引くのは使う側） |
| OTR-REQ-SAML-CORE-3.2.1-2 | 要求に `Destination` が在れば、受けた場所と照らし、違えば捨てる | — | — | 測らない（**使う側**。部品は照らさない。MPAS は REQ-SAML-CORE-3.2.1-1） |
| OTR-REQ-SAML-PROF-4.1.4.1-3 | 要求の `AssertionConsumerServiceURL` が、応答を送る SP のものであることを確かめる | — | — | 測らない（**使う側**。`VerifyRequest` の remarks。MPAS は REQ-SAML-PROF-4.1.4.1-3） |

- **DTD を含む要求は、読めないものとして false**（`IdPSideTests.VerifyRequest_Doctype_Rejected`。#770）
- **要求の `NameIDPolicy` は任意**（`IdPSideTests.VerifyRequest_NameIDPolicyIsOptional`。Core §3.4.1。#763）

### 1.4 IdP の役：応答を作る（`SAML2Bindings.CreateResponse`・`CreateAssertion`、`SAML2Client.CreatePostResponse`・`CreateRedirectResponse`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-SAML-PROF-4.1.4.2-2 | エラーを返すなら、Assertion を入れない | `SAML2Client.CreatePostResponse` ほか | `IdPSideTests.CreateResponse_ErrorAndArguments` | 測る |
| OTR-REQ-SAML-PROF-4.1.4.2-3 | 応答と各 Assertion の `Issuer` は IdP の識別子で、`Format` は省くか `entity` | `SAML2Bindings.CreateResponse`・`CreateAssertion` | `SAML2RequirementTests.IdP_ResponseShape` | 測る（`Format` は付けない） |
| OTR-REQ-SAML-PROF-4.1.4.2-4 | Assertion は bearer の `SubjectConfirmation` を持ち、その `SubjectConfirmationData` は `Recipient`（ACS の URL）と `NotOnOrAfter` を持ち、`NotBefore` を持たない。要求への応答なら、`InResponseTo` は要求の ID | `SAML2Bindings.CreateAssertion` | `SAML2RequirementTests.IdP_ResponseShape` | 測る |
| OTR-REQ-SAML-PROF-4.1.4.2-5 | bearer の Assertion の組は、`AuthnStatement` を 1 つ以上持つ | `SAML2Bindings.CreateAssertion` | `SAML2RequirementTests.IdP_ResponseShape` | 測る |
| OTR-REQ-SAML-PROF-4.1.4.2-6 | bearer の Assertion は、SP の識別子を `Audience` に持つ `AudienceRestriction` を持つ | `SAML2Bindings.CreateAssertion`（`audience` を受ける版） | `IdPSideTests.Response_AudienceIsSpEntityId`・`Response_SingleAudienceRestriction` | 測る（#693。`audience` を渡さない版は ACS の URL を入れる：`Response_LegacyAudience`） |
| OTR-REQ-SAML-PROF-4.1.4.2-7 | Single Logout を持つなら、`AuthnStatement` に `SessionIndex` を入れる | — | — | 測らない（部品は Single Logout を持たない） |
| OTR-REQ-SAML-CORE-3.2.2-4 | 応答の `InResponseTo` は、要求の ID と一致する。要求の ID が決まらないなら、入れない | `SAML2Bindings.CreateResponse` | `IdPSideTests.Response_EmptyInResponseToOmitted`・`CreateResponse_RoundTrip` | 測る（#700） |
| OTR-REQ-SAML-CORE-3.2.2.2-1 | 最上位の `StatusCode` は、`Success`・`Requester`・`Responder`・`VersionMismatch` のどれか | `SAML2Bindings.CreateResponse` | `IdPSideTests.CreateResponse_SecondLevelStatusCode`・`SecondLevelStatusCode_Uris` | 測る（#794。`AuthnFailed`・`UnknownPrincipal` を最上位に渡す古い版は `[Obsolete]`） |
| OTR-REQ-SAML-CORE-1.3.3-1 | 時刻は UTC で書き、時差を書かない | `SAML2Bindings.CreateResponse`・`CreateAssertion`（`FormatConverter.ToW3cTimestamp`） | `SAML2RequirementTests.IdP_ResponseShape` | 測る |
| OTR-REQ-SAML-CORE-2.5.1.2-1 | `Conditions` の `NotBefore` と `NotOnOrAfter` が両方在れば、`NotBefore` は `NotOnOrAfter` より前 | `SAML2Bindings.CreateAssertion`（`expiresFromSecond`） | `SAML2RequirementTests.IdP_ResponseShape`（正の期限） | **不適合（#800）**（`expiresFromSecond` が 1 秒未満なら同じ時刻、負なら逆になる。引数を確かめていない） |
| OTR-REQ-SAML-PROF-4.1.3.5-1 | HTTP-POST で返す応答は署名する | `SAML2Client.CreatePostResponse`（鍵を受ける版は null を受けない） | `IdPSideTests.CreateResponse_RoundTrip`・`ConfigOverloads_UseServerConfig` | 測る（Errata 05 の E26 の §4.1.4.5：Response か各 Assertion の署名） |
| OTR-REQ-SAML-CORE-5.4.2-3 | 作る署名は enveloped で、根の ID への同じ文書の参照を 1 つだけ持つ（§5.4.1・§5.4.2） | `SAML2Bindings.EncodeAndSignPost`・`SignedXml2.Create` | `SAML2RequirementTests.IdP_SignatureShape`・`SignedXml2Tests.Create_SignedInfoIsExclusiveC14N` | 測る |
| OTR-REQ-SAML-BIND-3.5.5.2-3 | 署名して HTTP-POST で返す応答の `Destination` に、送り先（ACS）の URL を入れる | `SAML2Bindings.CreateResponse` | `SAML2AttackTests.Destination_Matches_Accepted`・`IdPSideTests.CreateResponse_RoundTrip` | 測る |
| OTR-REQ-SAML-PROF-4.1.2-1 | `<Response>` を HTTP-Redirect で返さない | — | — | 測らない（**使う側**。部品は `CreateRedirectResponse` を持つが、Web Browser SSO で使うかは使う側が決める。MPAS は REQ-SAML-PROF-4.1.2-1） |
| OTR-REQ-SAML-BIND-3.4.3-2 | 要求に `RelayState` が付いていれば、応答に同じ値を付けて返す | — | — | 測らない（**使う側**が渡す値） |

### 1.5 メタデータ（`SAML2Bindings.CreateMetadata`・`SAML2Metadata`）

| ID | 役 | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|---|
| OTR-REQ-SAML-META-2.3.2-1 | IdP（作る） | `EntityDescriptor` は `entityID` を持つ | `SAML2Bindings.CreateMetadata` | `SAML2RequirementTests.IdP_MetadataShape` | 測る |
| OTR-REQ-SAML-META-2.3.2-2 | IdP（作る） | 根の要素は、`validUntil` か `cacheDuration` を持つ | `SAML2Bindings.CreateMetadata` | `SAML2BindingsTests.CreateMetadata_CacheDuration` | 測る（#793） |
| OTR-REQ-SAML-META-2.4.1-1 | IdP（作る） | `protocolSupportEnumeration` は、SAML 2.0 の protocol の名前空間を含む | `SAML2Bindings.CreateMetadata` | `SAML2RequirementTests.IdP_MetadataShape` | 測る |
| OTR-REQ-SAML-META-2.4.3-1 | IdP（作る） | `IDPSSODescriptor` は `SingleSignOnService` を 1 つ以上持ち、その `ResponseLocation` は省く | `SAML2Bindings.CreateMetadata` | `SAML2RequirementTests.IdP_MetadataShape` | 測る |
| OTR-REQ-SAML-META-4.3.1-1 | SP（読む） | メタデータを保持する期間は、`validUntil`・`cacheDuration` を越えない。期限が来たら取り直す | `SAML2Metadata.GetAsync`（`CacheLifetime`） | `SAML2MetadataTests.GetAsync_FailedRefetch` | **不適合（#802）**（`validUntil`・`cacheDuration` を読まず、`CacheLifetime`（既定 1 時間）で保持する。取り直しに失敗したら、前のものを使い続ける。どちらも remarks に書いてある） |
| OTR-REQ-SAML-META-4.3.3.2-1 | SP（読む） | メタデータに署名が在れば、確かめる | `SAML2Metadata` | — | **不適合（#801）**（署名を確かめない。信頼の根拠は TLS と entityID の照合だけ（remarks）） |

- **§4（よく知られた場所・DNS による公開と解決）を、`SAML2Metadata.GetAsync`（設定した URL から取る）に当てた**。設定した URL は §4.1 のよく知られた場所に当たると読んだ（推測。§4 は、そう取る実装に当たる）
- メタデータの `entityID` を、期待する値と照らす（`SAML2MetadataTests.GetAsync_ChecksEntityId`。部品の設計で、MUST ではない）。DTD を処理しない（`SAML2XmlParsingTests.Xxe_Metadata_Null`・`Bomb_Metadata_Null`。#770）

### 1.6 共通（作るメッセージの ID）

| ID | 役 | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|---|
| OTR-REQ-SAML-CORE-1.3.4-2 | SP・IdP（作る） | 乱数で ID を作るなら、偶然一致する確率は 2^-128 以下（2^-160 以下が SHOULD） | `SAML2Bindings.CreateRequest`・`CreateResponse`・`CreateAssertion`（`Guid.NewGuid`） | — | **不適合（#799）**（乱数は 122 ビット） |

### 1.7 署名の組（役 × 要求・応答 × Binding × 署名）

**署名の確かめを、組ごとに漏れなく数えるための表**（#756 のコメント）。行は上の各節にあり、ここでは組からテストを引く。
**署名が無い要求・応答を断るか（`WantAuthnRequestsSigned` など）は使う側が決める**ので、部品の組は「署名が無ければ、検証の結果が成功にならない」までを測る。

| 役 | 受けるもの | Binding | 正しい | 無い | 壊れている | 付け替え・外す |
|---|---|---|---|---|---|---|
| SP | 応答 | POST | `SAML2ClientTests.VerifyResponse_Post` | `SAML2AttackTests.ResponseSigned_StripSignature_Rejected` | `SAML2AttackTests.BothSigned_BrokenResponseSignature_Rejected`・`SAML2XmlParsingTests.BrokenSignatureValue_Rejected` | `SAML2AttackTests.Wrapping_*`・`SAML2RequirementTests.Sp_SignatureWithExcludingTransform_Rejected` |
| SP | 応答（Assertion だけを署名） | POST | `SAML2AttackTests.AssertionOnlySigned_Legitimate_Accepted` | `SAML2AttackTests.AssertionOnlySigned_EmptyResponseSignature_Rejected` | `SAML2AttackTests.AssertionOnlySigned_EditUnsignedResponse_Rejected` | `SAML2AttackTests.AssertionOnlySigned_EvilAssertionInExtensions_SignedValues`・`AssertionOnlySigned_DuplicateAssertionId_Rejected` |
| SP | 応答 | Redirect | `SAML2ClientTests.VerifyResponse_Redirect` | `SAML2RequirementTests.Sp_RedirectResponse_MissingOrBrokenSignature_Rejected`（`Signature`）・`SAML2ClientTests.Redirect_NoSigAlg`（`SigAlg`） | `SAML2RequirementTests.Sp_RedirectResponse_MissingOrBrokenSignature_Rejected` | `SAML2BindingsTests.Redirect_SignedPartOnly`・`Redirect_SigAlgMismatch` |
| IdP | 要求 | Redirect | `IdPSideTests.VerifyRequest_RoundTrip`・`SAML2RequirementTests.IdP_RedirectRequest_MissingOrBrokenSignature_False` | `SAML2RequirementTests.IdP_RedirectRequest_MissingOrBrokenSignature_False` | `SAML2RequirementTests.IdP_RedirectRequest_MissingOrBrokenSignature_False` | `SAML2BindingsTests.Redirect_Request_SignedPartOnly` |
| IdP | 要求 | POST | `IdPSideTests.VerifyRequest_RoundTrip`・`CreatePostRequest2_DestinationAndVerify` | `SAML2RequirementTests.IdP_PostRequest_MissingOrBrokenSignature_False` | `SAML2RequirementTests.IdP_PostRequest_MissingOrBrokenSignature_False`・`IdPSideTests.VerifyRequest_Rejected`（別の鍵） | `SAML2RequirementTests.IdP_PostRequest_SignatureWrapping_False` |

**作る側**（署名した要求・応答を作る）：`SAML2ClientTests.CreateRedirectRequest_Signed`・`CreatePostRequest_Signed`・`KeyOverloads_RejectNull`・`SAML2RequirementTests.IdP_SignatureShape`。

### 1.8 集計（2026-12-14）

| 役 | 要求 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| SP（応答を受ける） | 26 | 21 | 2 | 0 | 0 | 2 | 1 |
| SP（要求を送る） | 5 | 4 | 0 | 0 | 0 | 0 | 1 |
| IdP（要求を受ける） | 6 | 4 | 0 | 0 | 0 | 0 | 2 |
| IdP（応答を作る） | 15 | 11 | 0 | 0 | 0 | 1 | 3 |
| メタデータ | 6 | 4 | 0 | 0 | 0 | 2 | 0 |
| 共通（ID） | 1 | 0 | 0 | 0 | 0 | 1 | 0 |

- 不適合は、#798（bearer の確認・知らない条件）・#799（ID の乱数）・#800（`NotBefore` と `NotOnOrAfter`）・#801（メタデータの署名）・#802（メタデータの保持の期間）
- **次は JWT の検証**（RFC 7519・RFC 7523・RFC 9101・RFC 9068、OIDC Core の ID トークン）、**OAuth 2.0・OIDC のクライアント**（#756 の本文の表）。JOSE（RFC 7515〜7518・RFC 7638）は `Public/Security/ANALYSIS.requirement.md` に書く（#756 の後の段で作る）
