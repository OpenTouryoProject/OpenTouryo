# ANALYSIS.requirement.md — 仕様の要求の一覧と、受け持つテスト（Framework.Authentication）

対象: `Touryo.Infrastructure.Framework.Authentication`（`Framework/Authentication/`） / 最終更新: 2027-01-02（#756 で作成。#825 で RFC 9068 の結果を返す `VerifyForResource`（#851 で `Verify` に戻した）。SAML 2.0 の節・JWT の検証の節・OAuth 2.0 のクライアントの節・DPoP・CIBA・デバイス グラントの節・動的登録・メタデータと鍵の取得の節。#888・#889 で、HttpClient が辿ったリダイレクトの行を足した。#872 で、節の無かった仕様の節（7 節 RFC 8705・8 節 FAPI 2.0 Security Profile・9 節 OAuth 2.1・10 節 SAML の適合の要件）を足した）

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

**理由つきの版（`VerifyResponseWithReason`）を主に測る。** bool 版の `VerifyResponse`（`[Obsolete]`）は、署名・時刻などを確かめるが、**`Issuer`・`Audience`・`Recipient`・`InResponseTo` を照合しない**（`[Obsolete]` の文言のとおり。#756 で直した）。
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
| OTR-REQ-SAML-CORE-2.5.1.1-2 | 条件を評価できない（Indeterminate）Assertion は拒否する（読めない時刻・知らない条件） | `VerifyResponseWithReason` | `SAML2ClientTests.NotBefore_Unreadable`・`NotBefore_SubjectConfirmationDataUnreadable`・`NotOnOrAfter_Unreadable`・`UnknownCondition_Rejected`・`UnknownConditionsAttributeOrTypedCondition_Rejected`・`KnownCondition_Valid`・`NotBearerAndUnknownCondition_RedirectAndAssertionOnly_Rejected` | 測る（#798。§2.5.1 に無い条件・型を替えた条件・`NotBefore`・`NotOnOrAfter` のほかの属性は `ConditionIndeterminate`。`OneTimeUse`・`ProxyRestriction` は受ける） |
| OTR-REQ-SAML-CORE-2.5.1.4-1 | `AudienceRestriction` が複数なら、それぞれを独立に評価する | `VerifyByXPath`（Audience がちょうど 1 つ） | `IdPSideTests.Response_MultipleAudiences`（`[Observation]`） | 一部（Audience を 1 つだけ受け、複数の Audience・複数の `AudienceRestriction` は断る。仕様より厳しい。#693。`[Basis]` に替える候補ではない（仕様からは決まらない）） |
| OTR-REQ-SAML-PROF-4.1.4.2-1 | 応答の `Issuer` は（在れば）、各 Assertion の `Issuer` は、応答した IdP の識別子。すべての Assertion は同じ発行者 | `VerifyResponseWithReason`（`IssuerMismatch`・`Conflicted`） | `SAML2ClientTests.Issuer_Conflicted`・`SAML2AttackTests.ResponseIssuerOmitted_Accepted`・`ResponseIssuerOmitted_OtherIssuer_IssuerMismatch` | 測る（#777） |
| OTR-REQ-SAML-PROF-4.1.4.3-1 | bearer の `SubjectConfirmationData` の `Recipient` が、応答を受けた ACS の URL と一致する | `VerifyResponseWithReason`（`RecipientMismatch`） | `SAML2ClientTests.RecipientMismatch` | 測る |
| OTR-REQ-SAML-PROF-4.1.4.3-2 | bearer の `SubjectConfirmationData` の `NotOnOrAfter` が過ぎていない（時計のずれは許してよい） | `VerifyResponseWithReason`（`Expired`） | `SAML2ClientTests.NotOnOrAfter_Expired`・`NotOnOrAfter_PicksShorter` | 測る（`Conditions` の `NotOnOrAfter` と早い方で比べる。ずれは許さない（厳しい側）） |
| OTR-REQ-SAML-PROF-4.1.4.3-3 | bearer の `SubjectConfirmationData` の `InResponseTo` が、送った要求の ID と一致する。求めていない応答なら、在ってはならない | `VerifyResponseWithReason`（`InResponseToMismatch`） | `SAML2ClientTests.InResponseTo_Conflicted` | 一部（送った要求の ID を渡せば照らす。**求めていない応答（§4.1.5）を受けるかは使う側**が決め、そのときの「在ってはならない」は部品では照らさない。MPAS は求めていない応答を受けない：REQ-SAML-PROF-4.1.4.3-4） |
| OTR-REQ-SAML-PROF-4.1.4.3-4 | 頼る Assertion が、ほかの点でも妥当であることを確かめる。Assertion が複数なら、それぞれを独立に評価する | `VerifyByXPath`（Assertion がちょうど 1 つ）・`VerifyResponseWithReason` | `SAML2AttackTests.Wrapping_EvilAssertionInResponse_Rejected`（2 つ目の Assertion を足した応答を断る） | 測る（**Assertion を 1 つだけ受ける**。複数は断る（仕様より厳しい）） |
| OTR-REQ-SAML-PROF-4.1.4.3-5 | 確かめるのは、bearer（`Method` が `urn:oasis:names:tc:SAML:2.0:cm:bearer`）の `SubjectConfirmation`。この profile で使う Assertion は、bearer の確認を持つ（§4.1.4.2） | `VerifyResponseWithReason` | `SAML2ClientTests.NotBearer_Rejected`・`Bearer_WithOtherConfirmationWithoutData_Valid`・`NotBearerAndUnknownCondition_RedirectAndAssertionOnly_Rejected` | 測る（#798。照合する `SubjectConfirmationData` の親が bearer でなければ `NotBearer`。**仕様より厳しい**：`SubjectConfirmationData` を持つ確認は 1 つに限るので、bearer と、`SubjectConfirmationData` を持つ holder-of-key が並ぶ Assertion も断る（`SignatureInvalid`）） |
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
| OTR-REQ-SAML-CORE-2.5.1.2-1 | `Conditions` の `NotBefore` と `NotOnOrAfter` が両方在れば、`NotBefore` は `NotOnOrAfter` より前 | `SAML2Bindings.CreateAssertion`（`expiresFromSecond` が 1 秒未満なら `ArgumentOutOfRangeException`。時刻は秒で切り捨てて書くので、1 秒以上なら必ず前になる） | `SAML2RequirementTests.IdP_ResponseShape`（正の期限）・`SAML2BindingsTests.CreateAssertion_ExpiresLessThanOneSecond_Throws`・`CreateAssertion_ExpiresOneSecond_NotBeforeIsEarlier` | 測る（#800。2026/12/16 までは、1 秒未満なら同じ時刻、負なら逆の Assertion を作っていた） |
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
| OTR-REQ-SAML-META-4.3.1-1 | SP（読む） | メタデータを保持する期間は、`validUntil`・`cacheDuration` を越えない。期限が来たら取り直す | `SAML2Metadata.GetAsync`・`Parse`（`ValidUntil`・`CacheDuration`・`CacheLifetime`） | `SAML2MetadataTests.Parse_ReadsCachePolicy`・`Parse_ExpiredOrInvalidPolicy_Null`・`GetAsync_RespectsCacheDuration`・`GetAsync_RespectsValidUntil_AndKeepsWithoutPolicy`・`GetAsync_FailedRefetch` | 測る（#802。`CacheLifetime`・`cacheDuration`・`validUntil` の最も早いもので取り直し、取り直しに失敗したら、メタデータ自身の期限までは前のものを使う。`validUntil` の過ぎたものは読まない。**どちらの属性も無いメタデータ（2.3.2 に合わない）は、従来どおり期限なく使い続ける**） |
| OTR-REQ-SAML-META-4-1 | SP（読む） | ネットワークで取るなら、サーバ認証と完全性を守る仕組み（HTTP なら TLS）で守る（SHOULD。4.3.3.3 は TLS の URL を STRONGLY RECOMMENDED） | `SAML2Metadata.GetAsync`（`OAuth2AndOIDCClient.GetStringAsync`） | `OAuth2AndOIDCClientHttpClientTests.FetchRequiresHttps`・`FetchRequiresHttps_ReturnsEmpty` | 測る（#811。`https` でなければ取りに行かない。ループバックの `http` は取る。設定 `OAuth2AndOidcRequireHttps` を `false` にすると確かめない。2026/12/17 までは `http` からも取っていた） |
| OTR-REQ-SAML-META-4.3.3.2-1 | SP（読む） | メタデータに署名が在れば、確かめる | `SAML2Metadata.ParseSigned`・`GetSignedAsync` | `SAML2MetadataTests.ParseSigned_Valid`・`ParseSigned_TamperedAfterSigning`・`ParseSigned_Rejects`・`ParseSigned_MethodsKeyLengthAndTransforms`・`GetSignedAsync_VerifiesAndSeparatesCache` | 一部（#801。署名者の鍵を受ける版は、署名を確かめる（鍵を渡したら署名は必須）。**鍵を受けない `Parse`・`GetAsync` は、従来どおり確かめない**（信頼の根拠が無いと確かめようが無い。根拠は TLS と entityID の照合）。rsa-sha1 は受けない（3.1.1 の SHOULD と違う。#822 の方針）） |

- **§4（よく知られた場所・DNS による公開と解決）を、`SAML2Metadata.GetAsync`（設定した URL から取る）に当てた**。設定した URL は §4.1 のよく知られた場所に当たると読んだ（推測。§4 は、そう取る実装に当たる）
- メタデータの `entityID` を、期待する値と照らす（`SAML2MetadataTests.GetAsync_ChecksEntityId`。部品の設計で、MUST ではない）。DTD を処理しない（`SAML2XmlParsingTests.Xxe_Metadata_Null`・`Bomb_Metadata_Null`。#770）

### 1.6 共通（作るメッセージの ID）

| ID | 役 | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|---|
| OTR-REQ-SAML-CORE-1.3.4-2 | SP・IdP（作る） | 乱数で ID を作るなら、偶然一致する確率は 2^-128 以下（2^-160 以下が SHOULD） | `SAML2Bindings.CreateRequest`・`CreateResponse`・`CreateAssertion`（`SAML2Bindings.NewId`：暗号論的な乱数 160 ビット。SHOULD まで満たす） | `SAML2BindingsTests.CreateMessages_Id_Random160Bits` | 測る（#799。2026/12/16 までは `Guid.NewGuid` で、乱数は 122 ビットだった） |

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

### 1.8 集計（2026-12-17）

| 役 | 要求 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| SP（応答を受ける） | 26 | 23 | 2 | 0 | 0 | 0 | 1 |
| SP（要求を送る） | 5 | 4 | 0 | 0 | 0 | 0 | 1 |
| IdP（要求を受ける） | 6 | 4 | 0 | 0 | 0 | 0 | 2 |
| IdP（応答を作る） | 15 | 12 | 0 | 0 | 0 | 0 | 3 |
| メタデータ | 7 | 6 | 1 | 0 | 0 | 0 | 0 |
| 共通（ID） | 1 | 1 | 0 | 0 | 0 | 0 | 0 |

- 不適合は無い。#799（ID の乱数）・#800（`NotBefore` と `NotOnOrAfter`）は 2026/12/16 に、#801（メタデータの署名。鍵を受ける版を足したので「一部」）・#802（メタデータの保持の期間）は 2026/12/17 に直した

---

## 2. JWT の検証

原典：IETF の RFC 7519（JWT）<https://www.rfc-editor.org/rfc/rfc7519>・
RFC 7523（JWT のクライアント認証と認可グラント）<https://www.rfc-editor.org/rfc/rfc7523>・
**RFC 10070**（2026-11。RFC 7523 3 の 3 を置き換えた）<https://www.rfc-editor.org/rfc/rfc10070>・
RFC 9101（JAR）<https://www.rfc-editor.org/rfc/rfc9101>・
RFC 9068（JWT のアクセス トークン）<https://www.rfc-editor.org/rfc/rfc9068>、
OpenID Connect Core 1.0（errata set 2）<https://openid.net/specs/openid-connect-core-1_0.html>・
JARM（2022-11-09）<https://openid.net/specs/oauth-v2-jarm-final.html>。
ID の `<仕様>` は `RFC7519`・`RFC7523`・`RFC10070`・`RFC9101`・`RFC9068`・`OIDC-CORE`・`JARM`。

**部品が持つもの**：受けた JWT の検証（`IdToken`・`AccessToken`・`ResponseObject`・`JwtAssertion`・`RequestObject`、共通は `CmnJwtToken`）と、送る JWT の作成（`JwtAssertion.Create*`・`RequestObject.Create`）。
**JOSE の層**（JWS・JWE・JWK・JWA。RFC 7515〜7518・RFC 7638。RFC 7519 7.2 の 1〜5 の手順）は `Public/Security/ANALYSIS.requirement.md` に書く（#756 の後の段）。
**CIBA の要求オブジェクト**（`RequestObject.VerifyCiba`。CIBA Core 7.1.1）と DPoP の証明（`DPoPProof`。RFC 9449）は、4 節に書く。

**下の「測る」は、期待値（`jws`・`iss`・`aud`・`auds`・`clientId`）を受ける版の振る舞いである。** 期待値を受けない古い版の多くは `[Obsolete]`（警告）で、`aud` などを照合しない（`Framework/ANALYSIS.md` 8.2 節）。

### 2.1 受けた JWT に共通（RFC 7519。`IdToken`・`AccessToken`・`ResponseObject`・`JwtAssertion`・`RequestObject` の `Verify`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC7519-2-1 | `exp`・`nbf`・`iat`（NumericDate）は JSON の数値（整数でない値も表せる） | `CmnJwtToken.TryReadNumericDate` | `JwtTokenTests.CmnJwtToken_NumericDate`・`Verify_ExpAsNumericDate`・`CmnJwtToken_TryReadNumericDate`・`JwtAssertionTests.Rsa_ExpAsNumericDate` | 測る（#647。数値の文字列も、互換のために読む：`CmnJwtToken_TryReadNumericDate_String`（`[Observation]`）） |
| OTR-REQ-RFC7519-4-1 | クレームの名前が重なる JWT は、断るか、字面で最後の値を返す JSON の構文解析を使う | 各 `Verify`（Newtonsoft.Json の既定の読み方） | `JwtRequirementTests.DuplicateClaim_LastBadRejected`・`DuplicateClaim_LastWins`（`[Observation]`） | 測る（後ろの値が偽なら断る（どちらの読み方でも同じ）。今は後ろの値で読む） |
| OTR-REQ-RFC7519-4-2 | 理解できないクレームは無視する | 各 `Verify` | `JwtRequirementTests.UnknownClaims_Ignored` | 測る |
| OTR-REQ-RFC7519-4.1.3-1 | `aud` が在って、自分を示す値が無ければ、断る | 各 `Verify`（`CmnJwtToken.ContainsAud`・`VerifyAudByClientIDs`） | `JwtTokenTests.IdToken_Verify`・`AccessToken_Verify`・`ResponseObject_Verify`・`Verify_AudNotString`・`RequestObjectTests.Oidc_Aud`・`JwtAssertionTests.Rsa_ExpectedIssAud` | 一部（期待値を受ける版は断る。**`AccessToken.Verify` の設定を読む版は、`client_id` の設定が無ければ `aud` を見ない**（#655。4.0 で断る既定に変える予定。設定 `OAuth2AndOidcTrustedIssuers` が在れば、組の `audiences` で必ず見る：`AccessTokenTrustedIssuersTests`。#855）。`aud` を受けない古い `RequestObject.Verify`・`JwtAssertion.Verify` は `[Obsolete]`） |
| OTR-REQ-RFC7519-4.1.4-1 | `exp` 以後の JWT は受けない | `CmnJwtToken.VerifyExpClaim` | `JwtTokenTests.CmnJwtToken_VerifyExpNbfClaim`・`IdToken_Verify`・`AccessToken_Verify`・`JwtAssertionTests.Rsa_Param`・`RequestObjectTests.Oidc_Claims` | 測る（`exp` と同じ秒は通す：`CmnJwtToken_VerifyExpNbfClaim_Compat`（`[Observation]`）。4.1.4 が許す小さな余裕（MAY）の 1 秒に当たる） |
| OTR-REQ-RFC7519-4.1.5-1 | `nbf` より前の JWT は受けない | `CmnJwtToken.VerifyNbfClaimWithClockSkew` | `JwtAssertionTests.Rsa_ExpectedIssAud`・`Rsa_ClockSkew`・`RequestObjectTests.Oidc_Claims`・`ClockSkew`・`JwtRequirementTests.Nbf_Verified`・`Nbf_JarmError_Rejected`・`CmnClientParamsTests.SettingsVerify_FutureNbf_Rejects` | 一部（#803。`IdToken`・`AccessToken`・`ResponseObject`・`JwtAssertion`・`RequestObject` の `Verify` は、在れば許容幅（`ClockSkewSeconds`）を見て確かめる。読めない値は断る。**`iss`・`aud` を受けない古い `JwtAssertion.Verify`（`[Obsolete]`）は `exp` だけを見る**） |
| OTR-REQ-RFC7519-7.2-1 | 検証の手順のどれかに失敗した JWT は断る（6：JWS か JWE かを見分ける、7：JWS・JWE の検証、8：Nested JWT（`cty` が JWT なら 1 に戻る）、10：UTF-8 の JSON として読む） | `CmnJwtToken.Verify` | `JwtTokenTests.CmnJwtToken_Verify_Malformed`・`CmnJwtToken_Verify_NestedJwt`・`CmnJwtToken_Verify_Utf8Payload`・`JwtThreatTests.CmnJwtToken_Verify_InvalidUtf8Payload_Rejected`・`CmnJwtToken_Verify_ClaimsNotJsonGrammar_Rejected` | 測る（#683・#732・#820・#890。1〜5（JOSE のヘッダ）は JOSE の一覧。JWE の `cty` は見ない（remarks）。UTF-8 として正しくないペイロードは、置き換え文字にせず `false`。JSON の文法に合わないペイロード（一重引用符・引用符の無い名前・末尾のカンマ・コメント・BOM。Newtonsoft.Json は受ける）も `false`（`StrictJson`。#890。`JwtAssertion`・`DPoPProof` も同じ：`JwtAssertionTests.Rsa_NotJsonGrammar_Rejected`・`DPoPProofTests.Verify_ClaimsNotJsonGrammar_Rejected`）） |
| OTR-REQ-RFC7519-7.3-1 | 文字列は、正規化せず符号位置で比べる | 各 `Verify`（`iss`・`aud` の `==`） | `JwtRequirementTests.IssAud_CaseSensitive` | 測る |

### 2.2 RP の役：ID トークン（OpenID Connect Core 1.0。`IdToken.Verify`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-OIDC-CORE-3.1.3.7-1 | ID トークンが暗号化されていれば、登録の鍵と alg で復号する（3.1.3.7 の 1） | `CmnJwtToken.Verify`（`jwe` を受ける版） | `JwtTokenTests.CmnJwtToken_Verify_NestedJwt`・`CmnJwtToken_Verify_PlainJwsWithJwe` | 測る（#683。暗号化を取り決めたのに素の JWS なら断る（SHOULD）） |
| OTR-REQ-OIDC-CORE-3.1.3.7-2 | `iss` は、OP の Issuer Identifier と完全に一致する | `IdToken.Verify` | `JwtTokenTests.IdToken_Verify`・`JwtRequirementTests.IssAud_CaseSensitive` | 測る（期待する `iss` が空なら断る。#779） |
| OTR-REQ-OIDC-CORE-3.1.3.7-3 | `aud` は自分の `client_id` を含む。含まない、または**信頼しない相手が並んでいれば、断る** | `IdToken.Verify`（`aud` の値は、すべて渡した `aud`・設定の `client_id` でなければ断る。`CmnJwtToken.AllAudsTrusted`） | `JwtTokenTests.IdToken_UntrustedAudInArray_Rejects`・`IdToken_Verify`・`Verify_AudNotString`・`CmnClientParamsTests.IdTokenAndResponseObject_VerifyAudByClientIDs` | 測る（#804。2026/12/17 までは、含めば、ほかの値が並んでいても通していた） |
| OTR-REQ-OIDC-CORE-3.1.3.7-4 | `azp` が在ることになる拡張（この仕様の範囲の外）を使うなら、その拡張の定めで `azp` を確かめる（SHOULD） | — | — | 測らない（**部品は `azp` を使う拡張を持たない**。2 節は、そうした拡張を使わない実装に、`azp` を使わず、在っても無視することを勧める。`IdToken.Verify` は `azp` を読まない） |
| OTR-REQ-OIDC-CORE-3.1.3.7-5 | 4 の確かめは、`azp` が在れば、それが自分の `client_id` であることを含めてよい（MAY。その中で SHOULD） | — | — | 測らない（4 と同じ。拡張を使う利用者が、`IdToken.Verify` の `out` の `jobj` から `azp` を読んで確かめる） |
| OTR-REQ-OIDC-CORE-3.1.3.7-6 | 署名を、ヘッダの `alg` で、OP の鍵で確かめる | `IdToken.Verify`・`CmnJwtToken.Verify` | `JwtTokenTests.IdToken_Verify`・`IdToken_Verify_PlainAsymmetricAlgs`・`CmnJwtToken_Verify_AlgMismatch`・`JwtRequirementTests.AlgNone_Rejected` | 測る（#683。**どの鍵が OP の鍵かは、使う側**が `jws` か設定で決める） |
| OTR-REQ-OIDC-CORE-3.1.3.7-8 | `alg` が HS256・HS384・HS512 なら、`client_secret` の UTF-8 のバイト列を鍵にする | — | `JwtTokenTests.CmnJwtToken_Verify_UnexpectedAlg`（HS256 を断る） | 測らない（**部品は MAC の ID トークンを受けない**。`CmnJwtToken.Verify` の remarks。条件つきの要求で、受けないことは仕様に反しない） |
| OTR-REQ-OIDC-CORE-3.1.3.7-9 | いまの時刻は、`exp` より前 | `IdToken.Verify`（`CmnJwtToken.VerifyExpClaim`） | `JwtTokenTests.IdToken_Verify` | 測る（OTR-REQ-RFC7519-4.1.4-1 と同じ 1 秒の余裕） |
| OTR-REQ-OIDC-CORE-3.1.3.7-11 | 認証要求で `nonce` を送ったなら、`nonce` が在り、送った値と同じ | — | — | 測らない（**使う側**。部品は `nonce` を `out` で返すだけで、照合しない） |
| OTR-REQ-OIDC-CORE-3.2.2.9-1 | `at_hash`・`c_hash`（3.3.2.10）は、ID トークンの `alg` に対応するハッシュの左半分で照合する | `IdToken.Verify`（`VerifyHash(input, hash, alg)`） | `JwtTokenTests.IdToken_Verify_HashByAlg`・`IdToken_Hash_Alg` | 測る（#730） |
| OTR-REQ-OIDC-CORE-3.2.2.10-1 | Implicit で `access_token` も返すなら、ID トークンは `at_hash` を持つ。`nonce` は必須 | `IdToken.Verify`（`HashClaimType requiredHashes`） | `JwtTokenTests.IdToken_Verify_RequiredHashes` | 一部（#734。`at_hash` を必須にできる。`nonce` が在るかは**使う側**（OTR-REQ-OIDC-CORE-3.1.3.7-11）） |
| OTR-REQ-OIDC-CORE-3.3.2.11-1 | Hybrid の `code id_token`・`code id_token token` なら、ID トークンは `c_hash` を持つ | `IdToken.Verify`（`requiredHashes`） | `JwtTokenTests.IdToken_Verify_RequiredHashes` | 測る（#734） |
| OTR-REQ-OIDC-CORE-2-1 | ID トークンは `iss`・`sub`・`aud`・`exp`・`iat` を持つ | — | — | 測らない（**発行する OP の要求**。部品は ID トークンを発行しない。受ける側は、`sub`・`iat` の無い ID トークンも通す（#756 の作業で動かして確かめた。テストには入れていない）） |

### 2.3 クライアントの役：JARM の応答（`ResponseObject.Verify`。作る側の `ResponseObject.Create` の 1 行を含む）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-JARM-2.4-2 | `iss` が、期待する認可サーバ | `ResponseObject.Verify` | `JwtTokenTests.ResponseObject_Verify`・`JwtRequirementTests.IssAud_CaseSensitive` | 測る（#644。`error` の応答も確かめる） |
| OTR-REQ-JARM-2.4-3 | `aud` が、認可要求で使った `client_id` と一致する | `ResponseObject.Verify` | `JwtTokenTests.ResponseObject_Verify`・`IdPSideTests.ResponseObject_Boundaries` | 測る（配列なら含むこと） |
| OTR-REQ-JARM-2.4-4 | `exp` を確かめる | `ResponseObject.Verify` | `JwtTokenTests.ResponseObject_Verify` | 測る |
| OTR-REQ-JARM-2.4-5 | 署名を確かめ、`alg` が `none` の応答を受けない | `ResponseObject.Verify` | `JwtTokenTests.ResponseObject_Verify`・`JwtRequirementTests.AlgNone_Rejected` | 測る |
| OTR-REQ-JARM-2.4-6 | すべての確かめが通るまで、応答のパラメタを使わない（2.4 の番号付きの項目の後の文） | — | — | 測らない（**使う側**。`false` でも、署名が正しければ `jobj` を返す（検証されていない値。`Framework/ANALYSIS.md` 8.2 節）） |
| OTR-REQ-JARM-2.1-1 | （**作る側**：認可サーバの役を助ける `ResponseObject.Create`）JWT に、応答の種類が定める認可応答のパラメタを入れる（エラーの応答でも） | `ResponseObject.Create` | `IdPSideTests.ResponseObject_RoundTrip`・`ResponseObject_ExpiresInIsJsonNumber`・`ResponseObject_TypedParams` | 測る（`expires_in` は JSON の数値で入れる。ほかの数値の拡張のパラメタは、値の型を持つ版（`Dictionary<string, object>`）で入れる。#797。汎用認証サイトの `REQ-JARM-2.1-3` から足した） |

### 2.4 認可サーバの役：JWT のクライアント認証・認可グラント（RFC 7523・RFC 10070。`JwtAssertion.Verify`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC7523-3-1 | `iss` を持ち、期待する値と一致する | `JwtAssertion.Verify`（`iss`・`auds` を受ける版） | `JwtAssertionTests.Rsa_ExpectedIssAud`・`Ecdsa_ExpectedIssAud` | 測る（#654） |
| OTR-REQ-RFC7523-3-2 | `sub` を持つ。クライアント認証なら `client_id` | `JwtAssertion.Verify` | `JwtAssertionTests.Rsa_ExpectedIssAud`・`Rsa_SubDiffersFromIss`（`[Observation]`） | 一部（在ることは確かめる。**`client_id` との照合は使う側**（用途を知らない。remarks）） |
| OTR-REQ-RFC10070-4-1 | クライアント認証の JWT は、`aud` が認可サーバの issuer だけでなければ断る（RFC 7523 3 の 3 を置き換えた。PAR も同じ：RFC 10070 5） | `JwtAssertion.Verify` | `JwtAssertionTests.Rsa_ExpectedIssAud` | 測る（#654・#697。**`aud` は唯一の値に限る**（認可グラントも）。`auds` に issuer だけを渡すのは使う側） |
| OTR-REQ-RFC7523-3-4 | `exp` を持ち、過ぎた JWT を断る | `JwtAssertion.Verify` | `JwtAssertionTests.Rsa_Param`・`Rsa_ExpAsNumericDate` | 測る |
| OTR-REQ-RFC7523-3-5 | `nbf` が在れば、それより前の JWT を断る | `JwtAssertion.Verify` | `JwtAssertionTests.Rsa_ExpectedIssAud`・`Rsa_ClockSkew` | 測る（#689。許容幅は `CmnJwtToken.ClockSkewSeconds`） |
| OTR-REQ-RFC7523-3-9 | 署名（MAC）が正しくない JWT を断る | `JwtAssertion.Verify` | `JwtAssertionTests.Rsa_Param`・`Ecdsa`・`Jws_ExpectedIssAud`・`Rsa_RejectsShortKey` | 測る（#754。`alg` は渡した鍵の `alg` に限る：#664） |
| OTR-REQ-RFC7523-2.1-1 | `assertion`（`client_assertion`）の値は、JWT を 1 つだけ持つ | — | — | 測らない（**使う側**がパラメタを読む） |
| OTR-REQ-RFC7523-3.1-1 | 失敗の応答は `invalid_grant`（認可グラント）・`invalid_client`（クライアント認証）。要求に別の資格情報が在れば、それも確かめる | — | — | 測らない（**使う側**。部品は `bool` を返す。MPAS の行） |
| OTR-REQ-RFC10070-4-2 | クライアント認証の JWT を作るなら、`aud` は認可サーバの issuer だけ（トークン エンドポイントの URL を使わない） | `JwtAssertion.Create*` | — | 測らない（**使う側**が `aud` を渡す） |

### 2.5 要求オブジェクト（RFC 9101。認可サーバの役 `RequestObject.Verify`、クライアントの役 `RequestObject.Create`）

| ID | 役 | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|---|
| OTR-REQ-RFC9101-6.2-1 | 認可サーバ | 署名を、クライアントの鍵とヘッダの `alg` で確かめる | `RequestObject.Verify` | `RequestObjectTests.Oidc_Rsa`・`Oidc_Jws`・`Verify_RejectsShortRsaKey` | 測る（#754。**どの鍵がクライアントの鍵かは使う側**） |
| OTR-REQ-RFC9101-6.2-2 | 認可サーバ | `alg` の確かめ（RFC 8725 3.1・3.2）をする | `RequestObject.Verify`（`jws` を受ける版） | `RequestObjectTests.Jws_HeaderAlgMustMatch` | 測る（#664） |
| OTR-REQ-RFC9101-6.2-3 | 認可サーバ | `kid` が在れば、その鍵を使い、それはクライアントの鍵 | — | — | 測らない（**使う側**が鍵を選ぶ） |
| OTR-REQ-RFC9101-6.3-1 | 認可サーバ | 認可要求の `client_id` と、要求オブジェクトの `client_id` が同じ | `RequestObject.Verify`（`clientId` を受ける版） | `RequestObjectTests.Oidc_ClientId` | 測る（#780） |
| OTR-REQ-RFC9101-6.3-2 | 認可サーバ | 要求オブジェクトの中のパラメタだけを使う | — | — | 測らない（**使う側**） |
| OTR-REQ-RFC9101-6.1-1 | 認可サーバ | 暗号化した要求オブジェクトは復号する。失敗なら `invalid_request_object` | — | — | 測らない（部品は暗号化した要求オブジェクトを扱わない） |
| OTR-REQ-RFC9101-10.5-1 | 認可サーバ | `alg` が `none` の要求オブジェクトを断る（`require_signed_request_object` が true のとき） | `RequestObject.Verify` | `JwtRequirementTests.AlgNone_Rejected` | 測る（設定によらず断る） |
| OTR-REQ-RFC9101-4-1 | クライアント | パラメタの名前と文字列は JSON の文字列、数値は JSON の数値で入れる | `RequestObject.Create` | `RequestObjectTests.Oidc_Claims`・`Oidc_Lifetime` | 測る（#660。`exp`・`nbf`・`iat` は数値） |
| OTR-REQ-RFC9101-4-2 | クライアント | 署名と暗号化の両方をするなら、署名してから暗号化する | — | — | 測らない（部品は暗号化しない） |
| OTR-REQ-RFC9101-4-3 | クライアント | 要求オブジェクトに `request`・`request_uri` を入れない | `RequestObject.Create` | — | 測らない（`Create` は決まったパラメタだけを入れ、`request`・`request_uri` を入れる口が無い） |

### 2.6 リソース サーバの役：JWT のアクセス トークン（RFC 9068。`AccessToken.Verify`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC9068-4-1 | ヘッダの `typ` が `at+jwt`・`application/at+jwt` でなければ断る | `AccessToken.Verify`（`bool` を返す版（Obsolete）・結果を返す版）・`JWS.HasTyp` | `JwtTokenTests.AccessToken_Verify_RequireAtJwt`・`CmnClientParamsTests.AccessToken_VerifyAtJwtBySettings`・`AccessTokenVerifyResultTests.Reason_InvalidTyp`・`NestedJwe_TypOfInnerJws` | 一部（`bool` を返す版は、`requireAtJwt`・設定 `OAuth2AndOidcRequireAtJwt` を true にしたときだけ確かめる。既定は見ない（`at+jwt` を付けない認可サーバのトークンを受けている利用者のため。#805）。結果を返す版（#825・#851）は、引数で受ける版は `requireAtJwt` で必ず指定し、設定を読む版は同じ設定に従う。JWE なら、どちらも、署名を確かめた中の JWS の `typ` を見る（#825）） |
| OTR-REQ-RFC9068-4-2 | `iss` が、認可サーバの issuer と完全に一致する | `AccessToken.Verify` | `JwtTokenTests.AccessToken_Verify`・`JwtRequirementTests.IssAud_CaseSensitive`・`AccessTokenVerifyResultTests.Reason_InvalidIssuer` | 測る（期待する `iss` が空なら断る。#779。結果を返す、引数で受ける版は `ArgumentNullException`） |
| OTR-REQ-RFC9068-4-3 | `aud` が、リソース サーバ自身の識別子を含まなければ断る | `AccessToken.Verify`（`auds` を受ける版・設定を読む版） | `JwtTokenTests.AccessToken_Verify`・`AccessTokenVerifyResultTests.Reason_InvalidAudience` | 一部（OTR-REQ-RFC7519-4.1.3-1 と同じ。設定を読む版は、`client_id` の設定が無ければ見ない。#655。組の一覧を受ける版・設定 `OAuth2AndOidcTrustedIssuers` は、`iss` で選んだ組の `audiences` だけで見る（#855）。結果を返す、引数で受ける版は、`auds` が空なら `ArgumentNullException`） |
| OTR-REQ-RFC9068-4-4 | 署名を、ヘッダの `alg` で確かめる。`alg` が `none` なら断る | `AccessToken.Verify`・`CmnJwtToken.Verify` | `JwtTokenTests.AccessToken_Verify`・`AccessToken_Verify_PlainAsymmetricAlgs`・`JwtRequirementTests.AlgNone_Rejected`・`AccessTokenVerifyResultTests.Reason_InvalidSignature` | 測る |
| OTR-REQ-RFC9068-4-5 | 認可サーバが示した鍵を使う | — | — | 測らない（**使う側**が `jws` か設定で決める） |
| OTR-REQ-RFC9068-4-6 | いまの時刻は、`exp` より前 | `AccessToken.Verify` | `JwtTokenTests.AccessToken_Verify`・`AccessTokenVerifyResultTests.Reason_Expired_NotYetValid` | 測る（OTR-REQ-RFC7519-4.1.4-1 と同じ 1 秒の余裕） |
| OTR-REQ-RFC9068-4-7 | 失敗なら、RFC 6750 3.1 の `invalid_token` で返す | `AccessToken.Verify`（結果を返す版の `Reason`） | `AccessTokenVerifyResultTests` の `Reason_*` | 測らない（**使う側**が応答を返す。部品は、結果を返す `Verify` で、落ちた理由（`Reason`）を返す。#825） |

### 2.7 集計（2026-12-17。2026-12-31 に、ID トークンの行の数を直した（#852））

| 節 | 要求 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| 共通（RFC 7519） | 8 | 6 | 2 | 0 | 0 | 0 | 0 |
| ID トークン（OIDC Core） | 13 | 7 | 1 | 0 | 0 | 0 | 5 |
| JARM | 6 | 5 | 0 | 0 | 0 | 0 | 1 |
| クライアント認証・認可グラント（RFC 7523・RFC 10070） | 9 | 5 | 1 | 0 | 0 | 0 | 3 |
| 要求オブジェクト（RFC 9101） | 10 | 5 | 0 | 0 | 0 | 0 | 5 |
| アクセス トークン（RFC 9068） | 7 | 3 | 2 | 0 | 0 | 0 | 2 |

- 不適合は無い。#804（ID トークンの `aud` の余分な値）・#805（アクセス トークンの `typ`。既定は見ないので「一部」）・#797（JARM の応答の数値のパラメタ）は 2026/12/17 に直した
- **次は OAuth 2.0・OIDC のクライアント**（3 節。CIBA の要求オブジェクト・DPoP の証明は、その後の段）。JOSE は `Public/Security/ANALYSIS.requirement.md` に書く

---

## 3. OAuth 2.0 のクライアント（中心の仕様）

原典：IETF の RFC 6749（OAuth 2.0）<https://www.rfc-editor.org/rfc/rfc6749>・
RFC 6750（Bearer トークン）<https://www.rfc-editor.org/rfc/rfc6750>・
RFC 7617（Basic 認証）<https://www.rfc-editor.org/rfc/rfc7617>・
RFC 7636（PKCE）<https://www.rfc-editor.org/rfc/rfc7636>・
RFC 7009（取り消し）<https://www.rfc-editor.org/rfc/rfc7009>・
RFC 7662（イントロスペクション）<https://www.rfc-editor.org/rfc/rfc7662>・
RFC 9126（PAR）<https://www.rfc-editor.org/rfc/rfc9126>・
RFC 9207（認可応答の `iss`）<https://www.rfc-editor.org/rfc/rfc9207>。
ID の `<仕様>` は `RFC6749`・`RFC6750`・`RFC7617`・`RFC7636`・`RFC7009`・`RFC7662`・`RFC9126`・`RFC9207`。

**部品が持つもの**：クライアントが送る要求（`OAuth2AndOIDCClient` のトークン要求・取り消し・イントロスペクション・PAR・UserInfo）と、Authorization ヘッダの組み立て・読み取り（`AuthenticationHeader`）。認可サーバ・リソース サーバの役を助ける関数（`OAuth2AndOIDCSpec`。汎用認証サイトが使う）も、この節に書く。
**部品が持たないもの**：認可要求の URL の組み立てと、認可応答（`code`・`state`・`iss`）の受け取りは、**使う側**（画面）が受け持つ。部品は応答の JSON を文字列のまま返すので、応答の中身（`token_type`・知らない値の無視・リフレッシュ トークンの差し替え）も使う側である。TLS のサーバ証明書の確かめは `HttpClient`（.NET）が受け持つ。
**後の段**：DPoP（RFC 9449）・CIBA・デバイス グラント（RFC 8628）・動的登録（RFC 7591・RFC 7592）・メタデータ（RFC 8414・OIDC Discovery）と、`RemoteJwkSetStore`。

### 3.1 クライアントの役：送る要求（`OAuth2AndOIDCClient`・`AuthenticationHeader.Create*`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC6749-2.3-1 | 1 つの要求で、2 つ以上のクライアント認証の方式を使わない | `OAuth2AndOIDCClient.SetClientAuthentication` | `OAuth2AndOIDCClientTests.AnyAuth_PrivateKeyJwt`・`AnyAuth_TlsClientAuth`・`AnyAuth_ClientSecret` | 測る（秘密とアサーションの両方を渡しても、方式の 1 つだけを載せる） |
| OTR-REQ-RFC6749-2.3.1-1 | Basic では、`client_id`・`client_secret` を application/x-www-form-urlencoded で符号化してから連結する | `AuthenticationHeader.CreateBasicAuthenticationHeaderValue` | `AuthenticationHeaderTests.Basic_UrlEncoded` | 測る（#592） |
| OTR-REQ-RFC7617-2-1 | user-id と password は制御文字を含まない。user-id は `:` を含まない（送る側） | `AuthenticationHeader.CreateBasicAuthenticationHeaderValue` | `OAuth2RequirementTests.Basic_ControlCharsAndColonEncoded` | 測る（RFC 6749 2.3.1 の URL エンコードで、送る値は `%01`・`%3A` になる。受ける側が復号すれば元の値に戻る） |
| OTR-REQ-RFC6749-3.2-1 | アクセス トークンの要求は POST で送る（取り消し・イントロスペクション・PAR も POST：RFC 7009 2・RFC 7662 2.1・RFC 9126 2.1） | 各要求 | `OAuth2RequirementTests.Requests_UsePost` | 測る |
| OTR-REQ-RFC6749-3.2.1-1 | 秘密を持つクライアントは、トークン エンドポイントで認証する（PKCE を併用しても） | 各トークン要求 | `OAuth2AndOIDCClientRequestsTests.Code_Pkce`・`Code_Pkce_ClientSecretBasic`・`ConfidentialClient_RefreshAndRevoke_Authenticated` | 測る（#758） |
| OTR-REQ-RFC6749-3.2.1-2 | 認証しないクライアントは、認可コードの引き換えで `client_id` を送る | `GetAccessTokenByCodeAsync`（`code_verifier` を受ける版） | `OAuth2AndOIDCClientRequestsTests.Code_Pkce_PublicClient`・`PublicClient_RefreshAndRevoke_ClientIdOnly`・`PublicClient_EmptyClientId_NotSent` | 測る（#768・#784。`client_id` が空なら送らずに例外） |
| OTR-REQ-RFC6749-4.1.3-1 | トークン要求の `redirect_uri` は、認可要求の値と同じ | `GetAccessTokenByCodeAsync` | `OAuth2AndOIDCClientRequestsTests.Code_RedirectUriAsIs` | 測る（#677。受けた値をそのまま送る。認可要求と同じ値を渡すのは使う側） |
| OTR-REQ-RFC6749-4.1.2-1 | 認可応答の `state` を確かめ、知らない応答パラメタを無視し、認可コードを 2 度使わない | — | — | 測らない（**使う側**。部品は認可応答を受けない） |
| OTR-REQ-RFC6749-10.12-1 | リダイレクト URI に CSRF の対策をする（推測できない値を、利用者のエージェントの状態に結び付ける） | — | — | 測らない（**使う側**。`state` を作るのは画面。`QUALITY.md` 4 節の外部ログインの観点） |
| OTR-REQ-RFC6749-5.1-1 | 応答の知らない値は無視する。分からない種類のアクセス トークンは使わない（7.1） | — | — | 測らない（**使う側**。部品は応答の JSON を文字列で返す） |
| OTR-REQ-RFC6749-6-1 | 新しいリフレッシュ トークンが返れば、古いものを捨てて差し替える | — | — | 測らない（**使う側**） |
| OTR-REQ-RFC6749-10.9-1 | 認可サーバの TLS のサーバ証明書を確かめる（RFC 6750 5.3・RFC 7662 4 も同じ） | `HttpClient`（.NET） | — | 測らない（.NET の既定が確かめる。確かめない `HttpClient` を渡すのは使う側） |
| OTR-REQ-RFC7009-2-1 | 取り消しのエンドポイントの URL が HTTPS であることを、クライアントが確かめる | `RevokeTokenAsync` | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback`・`CmnClientParamsTests.OAuth2AndOIDCClient_RequireHttpsBySettings` | 測る（#806。`https` でなければ送らずに `ArgumentException`。ループバックの `http` は通す。設定 `OAuth2AndOidcRequireHttps` を `false` にすると確かめない） |
| OTR-REQ-RFC6750-5.3-1 | Bearer トークンを送る要求は、常に TLS（https）を使う（RFC 6749 10.3・10.8 も同じ） | 各要求 | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback`・`RequiresHttps_RelativeUri` | 測る（#806。各口で、`https` でなければ送らない。ループバックの `http` は通す。汎用の `SendAsync` は確かめない） |
| OTR-REQ-RFC6750-5.3-2 | TLS で確かめた送り先（URL のホスト）を、辿った先で崩さない：HttpClient がリダイレクトを辿った応答を、送り先の応答（トークンの応答など）として使わない（5.3・RFC 6749 10.3・10.4 は資格情報・トークンを TLS で送り先へ送ることを求め、転送は直接定めない。RFC 9110 15.4.8・15.4.9 は、307・308 で要求の本文を送り直すことを許す） | 各要求（`SendCoreAsync`） | `OAuth2AndOIDCClientHttpClientTests.RejectsRedirected`・`SendRedirectTests.Followed_Throws`・`NoAutoRedirect_NotFollowed`・`NotRedirected_Body` | 一部（#889。辿った応答は `InvalidOperationException`。**辿った時点で本文は送られている**ので、送る前に防ぐのは `HttpClient` を `AllowAutoRedirect = false` で作る使う側（`HttpClient` プロパティの remarks。サンプルはこの形にした）） |
| OTR-REQ-RFC6750-2-1 | 1 つの要求で、トークンを 2 つ以上の方法で送らない | `GetUserInfoAsync` | `OAuth2AndOIDCClientRequestsTests.GetUserInfo` | 測る（Authorization ヘッダだけ。GET で本文が無い） |
| OTR-REQ-RFC7636-4.2-1 | S256 を使えるクライアントは、S256 を使う | `OAuth2AndOIDCClient.PKCE_S256_CodeChallengeMethod` | `IdPSideTests.VerifyPkce`（RFC 7636 付録 B の値） | 測る（部品は S256 だけを作る） |
| OTR-REQ-RFC7636-4.5-1 | トークン要求に `code_verifier` を入れる | `OAuth2AndOIDCClient.GetAccessTokenByCodeWithPkceAsync`（秘密の版と `client_assertion` の版） | `OAuth2AndOIDCClientRequestsTests.Code_Pkce`・`Code_Pkce_PublicClient`・`Code_PrivateKeyJwtWithPkce` | 測る（#670。ANALYSIS.md の注意書きから足した） |
| OTR-REQ-RFC7636-7.2-1 | S256 を試した後で、plain に落とさない | — | — | 測らない（部品は plain の `code_challenge` を作らない。どちらを送るかは使う側） |
| OTR-REQ-RFC7636-4.1-1 | `code_verifier` は、暗号論的な乱数で作った 43〜128 文字 | — | — | 測らない（**使う側**が作る。部品は受けた値を変換するだけ） |
| OTR-REQ-RFC7009-2.1-1 | 取り消し・イントロスペクションの要求は `token` を持つ（RFC 7662 2.1 も同じ） | `RevokeTokenAsync`・`IntrospectTokenAsync` | `OAuth2AndOIDCClientRequestsTests.RevokeAndIntrospect_ClientSecretBasic`・`RevokeAndIntrospect_ClientSecretPost`・`OAuth2AndOIDCClientTests.AnyAuth_Body` | 測る |
| OTR-REQ-RFC9126-2.1-1 | PAR の要求は `client_id` を持ち、クライアント認証はトークン エンドポイントと同じ | `PushAuthorizationRequestAsync` | `OAuth2AndOIDCClientRequestsTests.PushAuthorizationRequest`・`OAuth2AndOIDCClientTests.ExistingAuth_ParRequiresClientId` | 測る |
| OTR-REQ-RFC9126-2.1-2 | PAR の要求に `request_uri` を入れない | — | — | 測らない（**使う側**。パラメタの `Dictionary` はそのまま送る） |
| OTR-REQ-RFC9126-4-1 | 受けた `request_uri` は 1 度だけ使う | — | — | 測らない（**使う側**） |
| OTR-REQ-RFC9207-2.4-1 | 認可応答に `iss` が在れば、要求を送った認可サーバの issuer と単純な文字列比較で照合し、違えば断る | — | — | 測らない（**使う側**。部品は認可応答を受けない。JARM の応答の `iss` は `ResponseObject.Verify` が確かめる：OTR-REQ-JARM-2.4-2） |

### 3.2 認可サーバ・リソース サーバの役を助ける関数（`OAuth2AndOIDCSpec`・`AuthenticationHeader.GetCredentials`・`CreateChallengeParameter`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC7636-4.6-1 | `code_verifier` を `code_challenge_method` で変換し、`code_challenge` と比べる。違えば断る | `OAuth2AndOIDCSpec.VerifyPkce` | `IdPSideTests.VerifyPkce` | 測る（#643。方式の名前は大文字小文字を区別する。plain は `allowPlain` のときだけ） |
| OTR-REQ-RFC7636-4.4.1-1 | 対応しない変換方式なら、`invalid_request` で返す | `OAuth2AndOIDCSpec.VerifyPkce` | `IdPSideTests.VerifyPkce` | 測らない（**使う側**。部品は `false` を返し、エラー コードは決めない） |
| OTR-REQ-RFC6749-2.3.1-2 | Basic の `client_id`・`client_secret` は、復号してから照合する | `AuthenticationHeader.GetCredentials`（復号する版・`verifier` を受ける版） | `AuthenticationHeaderTests.Basic_WithVerifier`・`Basic_WithVerifier_UsedRawValue` | 測る（符号化しないクライアントのために、復号前の値とも照合する。4.0 で既定をやめる予定：#643） |
| OTR-REQ-RFC7617-2-2 | user-id は最初の `:` まで。password は `:` を含みうる | `AuthenticationHeader.GetCredentials` | `AuthenticationHeaderTests.Basic_ColonInSecret` | 測る（#643） |
| OTR-REQ-RFC7617-2.1-1 | 受ける側は、user-id は UsernameCasePreserved、password は OpaqueString のプロファイル（RFC 7613）のすべての文字に対応する（`charset` に許される値は UTF-8 だけ） | `AuthenticationHeader.GetCredentials` | `AuthenticationHeaderTests.Basic_Utf8Credentials`・`Basic_InvalidUtf8_NoCredentials` | 測る（#732。UTF-8 で読むので、プロファイルの文字はどれも読める。正しくない UTF-8 は資格情報が無いものとする） |
| OTR-REQ-RFC6749-5.2-1 | クライアント認証の失敗（`invalid_client`）は 401（Authorization ヘッダで認証を試みたなら MUST）。ほかのエラーは 400 | `OAuth2AndOIDCSpec.GetErrorStatusCode` | `OAuth2AndOIDCSpecTests.ErrorStatusCode` | 測る（`WWW-Authenticate` を付けるのは使う側） |
| OTR-REQ-RFC6750-3-1 | チャレンジのスキームは `Bearer`。トークンの無い要求には、エラーの情報を付けない（SHOULD NOT） | `AuthenticationHeader.CreateChallengeParameter`・`GetChallengeScheme` | `AuthenticationHeaderTests.CreateChallengeParameter`・`DPoP_HeaderAndChallengeScheme` | 測る |
| OTR-REQ-RFC6749-3.1.2-1 | リダイレクト URI のクエリは、パラメタを足すときに残す | `OAuth2AndOIDCSpec.BuildRedirectUrl` | `OAuth2AndOIDCSpecTests.BuildRedirectUrl` | 測る（値は URL エンコードする） |
| OTR-REQ-RFC9207-2-1 | 認可応答（エラーの応答も）に `iss` を入れる | `OAuth2AndOIDCSpec.BuildRedirectUrl` | `OAuth2AndOIDCSpecTests.BuildRedirectUrl` | 測る（JARM の `response` のときは入れない。JWT の中に在る） |

### 3.3 集計（2026-12-17。2027-01-01 に、#889 の行を足した）

| 節 | 要求 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| クライアントの役 | 25 | 14 | 1 | 0 | 0 | 0 | 10 |
| 認可サーバ・リソース サーバの役を助ける関数 | 9 | 8 | 0 | 0 | 0 | 0 | 1 |

- 不適合は無い（#806（送り先の URL が `https` かを確かめない）は 2026/12/17 に直した）
- 一部は OTR-REQ-RFC6750-5.3-2（#889。転送の後の応答は使わないが、本文が送られるのを防ぐのは `HttpClient` を作る使う側）
- **次は DPoP・CIBA・デバイス グラント**（4 節）。動的登録・メタデータと `RemoteJwkSetStore` は、その後の段

---

## 4. DPoP・CIBA・デバイス グラント

原典：IETF の RFC 9449（DPoP）<https://www.rfc-editor.org/rfc/rfc9449>・
OpenID の CIBA Core 1.0 <https://openid.net/specs/openid-client-initiated-backchannel-authentication-core-1_0.html>・
IETF の RFC 8628（デバイス グラント）<https://www.rfc-editor.org/rfc/rfc8628>。
ID の `<仕様>` は `RFC9449`・`CIBA`・`RFC8628`。

**部品が持つもの**：DPoP の証明の作成と検証（`DPoPProof`）と、証明を付けて送る要求（`OAuth2AndOIDCClient` の DPoP の版）。CIBA の認証要求・トークン要求（`OAuth2AndOIDCClient`）と、署名した認証要求の作成・検証（`RequestObject.CreateCiba`・`VerifyCiba`）。デバイスの認可要求・トークン要求（`OAuth2AndOIDCClient`）。
**部品が持たないもの**：jti の使い回しを拒む台帳、nonce の作り方と照合、`dpop_jkt` の照合（`DPoPProof` の remarks のとおり、配備の決めとして**使う側**が持つ）。CIBA の通知の口（Ping・Push）と、ポーリングの間隔。デバイス グラントのポーリングと、利用者への表示。認可サーバの役の応答（`token_type`・`auth_req_id`・`device_code` などを作ること）は**使う側**（汎用認証サイト）である。
**後の段**：動的登録（RFC 7591・RFC 7592）・メタデータ（RFC 8414・OIDC Discovery）と、`RemoteJwkSetStore`。

### 4.1 DPoP：クライアントの役（`DPoPProof.Create`、`OAuth2AndOIDCClient.SendWithDPoPAsync`・`TokenRequestWithDPoPAsync`・`GetUserInfoAsync`（DPoP の版））

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC9449-2-1 | DPoP は安全な転送の代わりではない。常に HTTPS と一緒に使う | 各 DPoP の版 | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback` | 測る（#806。`https` でなければ送らない。ループバックの `http` は通す） |
| OTR-REQ-RFC9449-4.2-1 | 証明のヘッダは、`typ`（`dpop+jwt`）・`alg`・`jwk`（秘密鍵を含めない）を持つ | `DPoPProof.Create` | `DPoPProofTests.CreateAndVerify`・`Create_RejectsBadArguments`・`Create_RestoresSignerHeader` | 測る（秘密鍵の `jwk` は `ArgumentException`。署名器のヘッダの `typ`・`jwk` は作る間だけ書き換えて戻すので、署名器を並行して使わない：#839・#840） |
| OTR-REQ-RFC9449-4.2-2 | `alg` は非対称の署名のアルゴリズムで、`none`・MAC ではない | `DPoPProof.Create` | `DPoPProofTests.Create_RejectsMacSigner`・`Create_RejectsMismatchedPublicJwk` | 測る（#807。署名器の `alg` が非対称の署名でなければ、`ArgumentException`。`jwk` の種類が `alg` と合わない・署名器の鍵と組でないものも断る） |
| OTR-REQ-RFC9449-4.2-3 | `jti` は、同じ文脈のほかの証明と同じ値になる確率が無視できる値（96 ビット以上の擬似乱数か UUID v4） | `DPoPProof.Create`（`CmnJwtToken.CreateJtiClaim`） | `DPoPAndGrantsRequirementTests.DPoP_JtiIsUnique` | 測る（UUID v4。122 ビットの乱数） |
| OTR-REQ-RFC9449-4.2-4 | ペイロードは `jti`・`htm`・`htu`（クエリと素片を除く）・`iat` を持つ | `DPoPProof.Create` | `DPoPProofTests.CreateAndVerify`・`Htu_UnencodedCharacters` | 測る |
| OTR-REQ-RFC9449-4.2-5 | リソースへの要求の証明は `ath`（アクセス トークンの ASCII の SHA-256 を base64url にした値）を持つ（7 も同じ） | `DPoPProof.Create`・`CreateAth`、`SendWithDPoPAsync` | `DPoPProofTests.VerifyForResource`（RFC 9449 7.1 の例の値）・`SendWithDPoP_NonceRetry` | 測る |
| OTR-REQ-RFC9449-4.2-6 | サーバが `DPoP-Nonce` を渡したら、証明に `nonce` を入れる | `SendWithDPoPAsync` | `DPoPProofTests.SendWithDPoP_NonceRetry`・`TokenRequestWithDPoP_RemembersNonce` | 測る（nonce はオリジンごとに覚える） |
| OTR-REQ-RFC9449-5-1 | トークン要求（グラントの種類を問わない）に、`DPoP` ヘッダで証明を付ける | `TokenRequestWithDPoPAsync` | `DPoPProofTests.TokenRequestWithDPoP_ClientAuthentication`・`TokenRequestWithDPoP_RemembersNonce` | 測る（本文はそのまま送る） |
| OTR-REQ-RFC9449-5-2 | 応答の `token_type` が `DPoP` でなければ、保護が要るアプリは応答を捨てる | — | — | 測らない（**使う側**。部品は応答の JSON を文字列で返す） |
| OTR-REQ-RFC9449-5-3 | パブリック クライアントは、リフレッシュ トークンを使うたびに、それを得たときと同じ鍵の証明を出す | `TokenRequestWithDPoPAsync` | — | 測らない（**使う側**が同じ鍵を渡す） |
| OTR-REQ-RFC9449-7-1 | DPoP で守られたリソースへの要求は、証明とアクセス トークン（`Authorization: DPoP`）の両方を送る | `SendWithDPoPAsync`・`GetUserInfoAsync`（DPoP の版） | `DPoPProofTests.SendWithDPoP_NonceRetry` | 測る |
| OTR-REQ-RFC9449-7.1-1 | チャレンジ（`WWW-Authenticate`）の知らない認証パラメタは無視する | `SendWithDPoPAsync` | `DPoPAndGrantsRequirementTests.DPoP_Challenge_WithOtherParameters`・`DPoP_Challenge_AuthParams` | 測る（#808。チャレンジを認証パラメタとして読み、`DPoP` の方式の `error` だけを見る。2026/12/17 までは、`use_dpop_nonce` の文字を探していた） |
| OTR-REQ-RFC9449-7.1-2 | DPoP の方式は、`Proxy-Authenticate`・`Proxy-Authorization` で使わない | — | — | 測らない（部品は `Proxy-*` のヘッダを作らない・読まない） |
| OTR-REQ-RFC9449-8.2-1 | 200 の応答の `DPoP-Nonce` で新しい nonce を渡されたら、次のトークン要求から、その値を使う | `SendWithDPoPAsync` | `DPoPAndGrantsRequirementTests.DPoP_NonceFromSuccessResponse` | 測る（送り直さずに覚える） |
| OTR-REQ-RFC9449-10.1-1 | PAR で `dpop_jkt` を使うなら、PAR の本文に入れる | `PushAuthorizationRequestAsync` | — | 測らない（**使う側**。PAR のパラメタは、受けた `Dictionary` をそのまま送る） |

### 4.2 DPoP：認可サーバ・リソース サーバの役（`DPoPProof.Verify`・`VerifyForResource`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC9449-4.3-1 | `DPoP` ヘッダが 2 つ以上無い | — | — | 測らない（**使う側**。`Verify` はヘッダの値を 1 つ受ける） |
| OTR-REQ-RFC9449-4.3-2 | ヘッダの値は、1 つの整った JWT | `DPoPProof.Verify` | `DPoPProofTests.Verify_Rejects` | 測る（空・JWS でない値は `false`） |
| OTR-REQ-RFC9449-4.3-3 | 4.2 の必須のクレームが在る | `DPoPProof.Verify` | `DPoPProofTests.Verify_Rejects` | 測る（`jti` が無い・`iat` が文字列なら `false`。`htm`・`htu` は照合で断る） |
| OTR-REQ-RFC9449-4.3-4 | `typ` は `dpop+jwt`（11.5 も同じ） | `DPoPProof.Verify` | `DPoPProofTests.Verify_Rejects` | 測る |
| OTR-REQ-RFC9449-4.3-5 | `alg` は登録された非対称の署名のアルゴリズムで、`none` でなく、受けると決めたもの（11.6 も同じ） | `DPoPProof.Verify`（`JwsFactory.IsSupported`・`algs`） | `DPoPAndGrantsRequirementTests.DPoP_Verify_RejectsNoneAndMac`・`DPoPProofTests.Verify_Rejects` | 測る（`none`・`HS256` を断る。`algs` で絞れる） |
| OTR-REQ-RFC9449-4.3-6 | 署名を、`jwk` の公開鍵で確かめる | `DPoPProof.Verify` | `DPoPProofTests.Verify_Rejects`・`Verify_RejectsShortRsaKey` | 測る（`alg` と鍵の種類の一致、RSA は 2048 ビット以上も見る：#749） |
| OTR-REQ-RFC9449-4.3-7 | `jwk` に秘密鍵が無い | `DPoPProof.Verify` | `DPoPProofTests.Verify_Rejects` | 測る |
| OTR-REQ-RFC9449-4.3-8 | `htm` が要求の HTTP メソッドと同じ | `DPoPProof.Verify` | `DPoPProofTests.Verify_Rejects` | 測る |
| OTR-REQ-RFC9449-4.3-9 | `htu` が要求の URI と同じ（クエリと素片を除く） | `DPoPProof.Verify` | `DPoPProofTests.Verify_Htu_Same`・`Verify_Htu_Different` | 測る（#642。RFC 3986 の正規化の後に比べる） |
| OTR-REQ-RFC9449-4.3-10 | nonce を渡したなら、`nonce` がその値と同じ（8 の「違えば断る」、11.3 の「`nonce` の無い証明を受けない」も同じ） | — | — | 測らない（**使う側**。`Verify` はペイロードを返す） |
| OTR-REQ-RFC9449-4.3-11 | 作成の時刻が、受けると決めた窓の中（11.1 の「作成から限られた時間だけ受ける」も同じ） | `DPoPProof.Verify` | `DPoPProofTests.Verify_Rejects`・`Verify_FractionalIat` | 測る（既定は 5 分前から 1 分先まで） |
| OTR-REQ-RFC9449-4.3-12 | リソースでは、`ath` が提示されたアクセス トークンの指紋と同じで、トークンに縛った鍵が証明の鍵と同じ（6・7.1 も同じ） | `DPoPProof.VerifyForResource` | `DPoPProofTests.VerifyForResource` | 測る |
| OTR-REQ-RFC9449-5-4 | 正しくない証明には、`invalid_dpop_proof` の誤りを返す | — | — | 測らない（**使う側**。部品は断る理由の英文を返し、`error` の値は決めない） |
| OTR-REQ-RFC9449-5-5 | 鍵に縛ったトークンの応答には、`token_type` に `DPoP` を入れる（6.2 のイントロスペクションの応答も同じ） | — | — | 測らない（**使う側**） |
| OTR-REQ-RFC9449-5-6 | パブリック クライアントに出すリフレッシュ トークンを証明の鍵に縛り、使われたときに確かめる | — | — | 測らない（**使う側**） |
| OTR-REQ-RFC9449-5.2-1 | `dpop_bound_access_tokens` が true のクライアントの、`DPoP` ヘッダの無いトークン要求を断る | — | — | 測らない（**使う側**） |
| OTR-REQ-RFC9449-6.1-1 | `cnf.jkt` は、証明の公開鍵の RFC 7638 の SHA-256 の指紋を base64url にした値 | `DPoPProof.Verify`（返す `jkt`。`JwkOperator.Thumbprint`） | `DPoPAndGrantsRequirementTests.DPoP_Jkt_Rfc9449Example`・`DPoPProofTests.CreateAndVerify` | 測る（RFC 9449 の例の値） |
| OTR-REQ-RFC9449-7.1-3 | リソースは、すべての確かめに通るまで、アクセスを許さない | `DPoPProof.VerifyForResource` | `DPoPProofTests.VerifyForResource` | 測る（証明が無い・`ath` が無い・別の鍵・別のトークンは `false`） |
| OTR-REQ-RFC9449-7.2-1 | Bearer と DPoP の両方を受けるリソースは、DPoP で縛ったトークンを Bearer で受けたら断る | `AuthenticationHeader.GetAccessToken`（スキームを返す） | — | 測らない（**使う側**が断る。部品はスキームを返す：`AuthenticationHeaderTests.GetAccessToken`） |
| OTR-REQ-RFC9449-8-1 | nonce は予測できない値。`DPoP-Nonce` のヘッダは 1 つだけ | — | — | 測らない（**使う側**） |
| OTR-REQ-RFC9449-10-1 | 認可要求の `dpop_jkt` と、トークン要求の証明の鍵の指紋が違えば断る（10.1 の PAR の `DPoP` ヘッダも同じ） | — | — | 測らない（**使う側**。`Verify` が `jkt` を返す） |

### 4.3 CIBA：クライアントの役（`OAuth2AndOIDCClient.CibaAuthZRequestAsync`・`GetAccessTokenByCibaAsync`、`RequestObject.CreateCiba`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-CIBA-7-1 | バックチャネル認証エンドポイントとの通信は TLS を使う | `CibaAuthZRequestAsync` | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback` | 測る（#806。`https` でなければ送らない。ループバックの `http` は通す） |
| OTR-REQ-CIBA-7.1-1 | 認証要求は HTTP POST で送る | `CibaAuthZRequestAsync` | `DPoPAndGrantsRequirementTests.Grants_UsePost` | 測る |
| OTR-REQ-CIBA-7.1-2 | バックチャネル認証エンドポイントで、登録した方式でクライアント認証する | `CibaAuthZRequestAsync`（`SetClientAuthentication`） | `OAuth2AndOIDCClientRequestsTests.CibaAuthZRequest_RequestObject` | 測る（どの方式で登録したかは使う側が渡す） |
| OTR-REQ-CIBA-7.1-3 | `scope` に `openid` を入れる | `RequestObject.CreateCiba`（`scopes` を受ける） | — | 測らない（**使う側**が `scopes` に入れる） |
| OTR-REQ-CIBA-7.1-4 | `client_notification_token` は 1024 文字以下で、RFC 6750 2.1 の形 | — | — | 測らない（**使う側**が作る） |
| OTR-REQ-CIBA-7.1-5 | ヒント（`login_hint_token`・`id_token_hint`・`login_hint`）をちょうど 1 つ入れる | `RequestObject.CreateCiba` | — | 測らない（**使う側**。`CreateCiba` は `login_hint` を受け、ほかのヒントは `requestContextAndIntent` で足す） |
| OTR-REQ-CIBA-7.1.1-1 | 署名した認証要求の JWT に、認証要求のパラメタをすべて入れ、非対称の署名をする | `RequestObject.CreateCiba` | `RequestObjectTests.Ciba` | 測る（ES256。証明書の鍵で署名する） |
| OTR-REQ-CIBA-7.1.1-2 | JWT は、RFC 7519 の登録クレームとして `aud`・`iss`・`exp`・`iat`・`nbf`・`jti` を持つ | `RequestObject.CreateCiba` | `RequestObjectTests.Ciba`・`Ciba_NumericDates` | 測る（`exp`・`iat`・`nbf` は JSON の数値。2026/12/17 までは文字列だった。#809） |
| OTR-REQ-CIBA-7.1.1-3 | 認証要求のパラメタを JWT の外に置かない。クライアント認証の方式が求めるパラメタは本文に置く | `CibaAuthZRequestAsync` | `OAuth2AndOIDCClientRequestsTests.CibaAuthZRequest_RequestObject` | 測る（本文は `request` と認証のパラメタだけ） |
| OTR-REQ-CIBA-7.1.2-1 | user code を保存しない | — | — | 測らない（**使う側**） |
| OTR-REQ-CIBA-7.4-1 | 200 の応答で、必須のパラメタを確かめ、知らないパラメタを無視し（7.3）、`auth_req_id` を保つ | — | — | 測らない（**使う側**。部品は応答の JSON を文字列で返す） |
| OTR-REQ-CIBA-10.1-1 | トークン要求は、`grant_type`（`urn:openid:params:grant-type:ciba`）と `auth_req_id` を持ち、クライアント認証をする | `GetAccessTokenByCibaAsync` | `OAuth2AndOIDCClientRequestsTests.CibaToken_ClientSecretPost`・`OAuth2AndOIDCClientTests.Ciba_PrivateKeyJwt`・`Ciba_TlsClientAuth`・`Ciba_ClientSecretBasic` | 測る |
| OTR-REQ-CIBA-10.1-2 | `interval` より頻繁にポーリングせず、同じ `auth_req_id` の要求を重ねない。`slow_down` なら間隔を 5 秒以上延ばす（11） | — | — | 測らない（**使う側**。部品は 1 回送る） |
| OTR-REQ-CIBA-10.2-1 | 通知（Ping・Push）の `client_notification_token` を確かめ、3xx を返さない。Push では ID トークンと、`auth_req_id`・`at_hash`・`rt_hash` を確かめる（10.3.1） | — | — | 測らない（**使う側**。部品は通知の口を持たない） |

### 4.4 CIBA：OP の役（`RequestObject.VerifyCiba`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-CIBA-7.1.1-4 | `aud` は OP の Issuer Identifier | `RequestObject.VerifyCiba`（`aud` を受ける版） | `RequestObjectTests.Ciba_Aud` | 測る（#653） |
| OTR-REQ-CIBA-7.1.1-5 | `iss` はクライアントの `client_id` | `RequestObject.VerifyCiba`（`clientId` を受ける版） | `RequestObjectTests.Ciba_ClientId` | 測る（#780） |
| OTR-REQ-CIBA-7.2-1 | 必須のパラメタが在り、使い方が仕様どおりか確かめる。ヒントが 2 つ以上なら断る | `RequestObject.VerifyCiba` | `RequestObjectTests.Ciba_Claims` | 測る（#653。`scope`・ヒントはちょうど 1 つ・登録クレーム。`invalid_request` を返すのは使う側） |
| OTR-REQ-CIBA-7.2-2 | 知らないパラメタは無視する | `RequestObject.VerifyCiba` | `RequestObjectTests.Ciba` | 測る（知らないクレーム（`intent`）が在っても通る） |
| OTR-REQ-CIBA-7.3-1 | `auth_req_id` は 128 ビット以上の推測できない値 | — | — | 測らない（**使う側**が作る） |
| OTR-REQ-CIBA-10.1-3 | `auth_req_id` が、このクライアントに出したものか確かめる。違えば `invalid_grant`（11） | — | — | 測らない（**使う側**） |
| OTR-REQ-CIBA-10-1 | 登録した方式だけで結果を届ける。通知エンドポイントは HTTPS（9） | — | — | 測らない（**使う側**） |

### 4.5 デバイス グラント：クライアントの役（`OAuth2AndOIDCClient.DeviceAuthZRequestAsync`・`GetAccessTokenByDeviceAuthZAsync`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC8628-3.1-1 | デバイスの認可要求は POST で送る（トークン要求は RFC 6749 3.2） | 両方 | `DPoPAndGrantsRequirementTests.Grants_UsePost` | 測る |
| OTR-REQ-RFC8628-3.1-2 | デバイスからの要求は、すべて TLS を使う | 両方 | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback` | 測る（#806。`https` でなければ送らない。ループバックの `http` は通す） |
| OTR-REQ-RFC8628-3.1-3 | 認証しないクライアントは、認可要求で `client_id` を送る | `DeviceAuthZRequestAsync` | `OAuth2AndOIDCClientRequestsTests.DeviceAuthZ`・`OldOverloads_EmptyClientId_NotSent` | 測る（#784。空なら送らずに例外） |
| OTR-REQ-RFC8628-3.1-4 | 認可要求にも、RFC 6749 3.2.1 のクライアント認証の要求が掛かる（秘密を持つクライアントは認証する） | `DeviceAuthZRequestAsync`（`authMethod` を受ける版） | `OAuth2AndOIDCClientRequestsTests.DeviceAuthZ_ClientAuthentication`・`DeviceAuthZ_ClientAuthentication_Invalid` | 測る（#810。2026/12/17 までは、クライアント認証の情報を受ける版が無かった） |
| OTR-REQ-RFC8628-3.4-1 | トークン要求は、`grant_type`（`urn:ietf:params:oauth:grant-type:device_code`）・`device_code` と、認証しないなら `client_id` を持つ | `GetAccessTokenByDeviceAuthZAsync` | `OAuth2AndOIDCClientRequestsTests.DeviceAuthZ` | 測る |
| OTR-REQ-RFC8628-3.4-2 | 資格情報を持つクライアントは、トークン要求で認証する | `GetAccessTokenByDeviceAuthZAsync`（`authMethod` を受ける版） | `OAuth2AndOIDCClientRequestsTests.DeviceAuthZ_ClientAuthentication`・`DeviceAuthZ_ClientAuthentication_Invalid` | 測る（#810。2026/12/17 までは、クライアント認証の情報を受ける版が無かった） |
| OTR-REQ-RFC8628-3.3-1 | `user_code` を利用者に表示する | — | — | 測らない（**使う側**） |
| OTR-REQ-RFC8628-3.5-1 | `interval`（無ければ 5 秒）だけ待ってポーリングし、`slow_down` なら 5 秒延ばし、ほかの誤りなら止め、接続のタイムアウトでは頻度を下げる（3.2 も同じ） | — | — | 測らない（**使う側**。部品は 1 回送る） |
| OTR-REQ-RFC8628-3.1-5 | 値の無いパラメタは無いものとし、知らないパラメタは無視する。認可サーバは、`verification_uri` から始まる利用者とのやり取りを持つ（3.3） | — | — | 測らない（部品は認可サーバの役を持たない。**使う側**） |

### 4.6 集計（2026-12-17）

| 節 | 要求 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| DPoP：クライアントの役 | 15 | 11 | 0 | 0 | 0 | 0 | 4 |
| DPoP：認可サーバ・リソース サーバの役 | 21 | 12 | 0 | 0 | 0 | 0 | 9 |
| CIBA：クライアントの役 | 14 | 7 | 0 | 0 | 0 | 0 | 7 |
| CIBA：OP の役 | 7 | 4 | 0 | 0 | 0 | 0 | 3 |
| デバイス グラント：クライアントの役 | 9 | 6 | 0 | 0 | 0 | 0 | 3 |

- 不適合は無い（#806（送り先の URL が `https` かを確かめない）・#808（DPoP のチャレンジのパラメタを読まない）・#809（CIBA の署名した認証要求の時刻が文字列）・#810（デバイス グラントでクライアント認証できない）は 2026/12/17 に直した）
- **次は動的登録・メタデータと `RemoteJwkSetStore`**（5 節）。JOSE は `Public/Security/ANALYSIS.requirement.md` に書く

---

## 5. 動的登録・メタデータと、鍵の取得

原典：IETF の RFC 7591（動的登録）<https://www.rfc-editor.org/rfc/rfc7591>・
RFC 7592（登録の管理）<https://www.rfc-editor.org/rfc/rfc7592>・
RFC 8414（認可サーバのメタデータ）<https://www.rfc-editor.org/rfc/rfc8414>・
OpenID の OpenID Connect Discovery 1.0 <https://openid.net/specs/openid-connect-discovery-1_0.html>。
ID の `<仕様>` は `RFC7591`・`RFC7592`・`RFC8414`・`OIDCDISC`。

**部品が持つもの**：登録の要求（`OAuth2AndOIDCClient.RegisterClientAsync`・`ReadClientRegistrationAsync`・`UpdateClientRegistrationAsync`・`DeleteClientRegistrationAsync`）、メタデータと JWK Set の取得（`OAuth2AndOIDCClient.GetDiscoveryDocumentAsync`・`GetRegistrationEndpointAsync`・`GetJwkSetAsync`）、相手の鍵の取得とキャッシュ（`RemoteJwkSetStore`）。
**部品が持たないもの**：登録するメタデータの中身（部品は受けた JSON をそのまま送り、応答を文字列で返す）。登録の口とメタデータを公開する認可サーバの役は**使う側**（汎用認証サイト）である。署名したメタデータ（RFC 8414 2.1・RFC 7591 2.3 のソフトウェア ステートメントの検証）は扱わない。JWK・JWK Set の中身（RFC 7517）は、JOSE として `Public/Security/ANALYSIS.requirement.md` に書く。

### 5.1 動的登録：クライアントの役（`OAuth2AndOIDCClient` の登録の版）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC7591-3-1 | 登録の要求は、`application/json` の本文の POST で送る | `RegisterClientAsync` | `RemoteJwkSetStoreTests.DynamicClientRegistration` | 測る |
| OTR-REQ-RFC7591-3-2 | 登録の口（RFC 7592 2 の設定の口も）は、TLS で守る | 登録の版 | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback` | 測る（#806。`https` でなければ送らない。ループバックの `http` は通す） |
| OTR-REQ-RFC7591-5-1 | TLS では、クライアントがサーバの証明書を確かめる（RFC 7592 5・RFC 8414 6.1・OIDC Discovery 7.1 も同じ） | `HttpClient`（.NET） | — | 測らない（.NET の既定が確かめる。確かめない `HttpClient` を渡すのは使う側） |
| OTR-REQ-RFC7591-2-1 | リダイレクトを使うクライアントは `redirect_uris` を登録する。`jwks_uri` と `jwks` を両方入れない。`grant_types` と `response_types` を合わせる（2.1） | `RegisterClientAsync` | — | 測らない（**使う側**。部品は受けた JSON をそのまま送る） |
| OTR-REQ-RFC7591-2.3-1 | ソフトウェア ステートメントは JWS で署名し、`iss` を持つ | — | — | 測らない（**使う側**。受けた文字列を、メタデータに入れて送るだけ） |
| OTR-REQ-RFC7592-2-1 | 設定の口へのすべての呼び出しで、registration access token を Bearer で使う | `ReadClientRegistrationAsync`・`UpdateClientRegistrationAsync`・`DeleteClientRegistrationAsync` | `MetadataAndRegistrationRequirementTests.Registration_BearerOnEveryCall`・`RemoteJwkSetStoreTests.DynamicClientRegistration` | 測る（読む GET・直す PUT・消す DELETE：2.1〜2.3） |
| OTR-REQ-RFC7592-B-1 | 設定の口の URL（`registration_client_uri`）は、サーバが与えたものをそのまま使い、組み立てない | 設定の口の版 | `MetadataAndRegistrationRequirementTests.Registration_ClientUriUsedAsGiven` | 測る（部品は URL を組み立てず、受けた `Uri` をクエリも含めてそのまま送る。テストは、作り直したら落ちる回帰である。応答から URL を取り出すのは使う側） |
| OTR-REQ-RFC7592-2.2-1 | 直す要求は、前に返ったメタデータをすべて含み、`registration_access_token`・`registration_client_uri`・`client_secret_expires_at`・`client_id_issued_at` を含めず、`client_id` を含む | `UpdateClientRegistrationAsync` | — | 測らない（**使う側**。部品は受けた JSON をそのまま PUT する） |
| OTR-REQ-RFC7592-A.1-1 | 新しい client secret・registration access token が返ったら、古いものを捨てる。`client_id` は変わらない（2.2） | — | — | 測らない（**使う側**。部品は応答を文字列で返す） |
| OTR-REQ-RFC7591-3-3 | 登録の口は、知らないメタデータを無視し、自己申告として扱い、要求の全体を見て判断する（認可サーバの役。RFC 7592 の設定の口の応答の決まりも同じ） | — | — | 測らない（部品は認可サーバの役を持たない。**使う側**） |

### 5.2 メタデータと鍵の取得：クライアントの役（`OAuth2AndOIDCClient.GetDiscoveryDocumentAsync`・`GetRegistrationEndpointAsync`・`GetJwkSetAsync`、`RemoteJwkSetStore`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-OIDCDISC-4.1-1 | メタデータは HTTP の GET で取る（RFC 8414 3.1 も同じ） | `GetDiscoveryDocumentAsync`・`GetRegistrationEndpointAsync`・`RemoteJwkSetStore` | `MetadataAndRegistrationRequirementTests.Metadata_FetchedWithGet` | 測る |
| OTR-REQ-OIDCDISC-4-1 | メタデータの URL は、Issuer の後ろに `/.well-known/openid-configuration` を付けて作る（パスを持つ Issuer は、末尾の `/` を除いてから付ける：4.1。RFC 8414 3.1 は、ホストとパスの間に `/.well-known/oauth-authorization-server` を入れる） | `RemoteJwkSetStore.DiscoveryUrlOf` | `RemoteJwkSetStoreTests.Urls`・`DiscoveryUrlOf_NotHttpAbsolute` | 一部（パスを持たない Issuer だけ。`DiscoveryUrlOf` は口の URL のホストから作るので、パスを持つ Issuer には使えない：remarks。RFC 8414 の形は作らない） |
| OTR-REQ-OIDCDISC-4.3-1 | 返った `issuer` は、取得の URL の元にした Issuer と同じ。違えば、メタデータを使わない（RFC 8414 3.3・6.2 も同じ） | `RemoteJwkSetStore.GetJwkByDiscoveryAsync`・`ResolveJwksUriAsync` | `RemoteJwkSetStoreTests.GetJwkByDiscoveryAsync_ChecksIssuer`・`GetJwkByDiscoveryAsync_CachedKey_ChecksIssuer`・`ResolveJwksUriAsync_EmptyExpectedIssuer`、`MetadataAndRegistrationRequirementTests.Discovery_UrlNotFormedFromIssuer_NotUsed`・`Discovery_UrlFormedFromIssuer_Used`・`Discovery_UrlNotFormedFromIssuer_Rejected`・`ByIssuer_FetchesDiscoveryFormedFromIssuer` | 測る（#812。discovery の URL が期待する Issuer から作った形（OIDC Discovery 4.1、RFC 8414 3.1・5）でなければ、取りに行かない。Issuer だけを受ける `GetJwkByIssuerAsync`・`ResolveJwksUriByIssuerAsync` も足した） |
| OTR-REQ-OIDCDISC-4.3-2 | `registration_endpoint` を使う前に、同じ照合をする | `GetRegistrationEndpointByIssuerAsync` | `MetadataAndRegistrationRequirementTests.RegistrationEndpointByIssuer_ChecksIssuer` | 測る（#812。Issuer から discovery の URL を作り、返った `issuer` が違えば空文字。照合しない `GetRegistrationEndpointAsync` は `[Obsolete]`） |
| OTR-REQ-OIDCDISC-4.3-3 | `GetDiscoveryDocumentAsync` で取ったメタデータも、使う前に同じ照合をする | `GetDiscoveryDocumentAsync` | — | 測らない（**使う側**。部品は本文を返し、照合は呼び出し側がすると remarks に書いてある） |
| OTR-REQ-OIDCDISC-5-1 | `issuer` などの文字列の比較は、Unicode の正規化をせず、符号位置ごとの一致で行う（RFC 8414 4 も同じ） | `RemoteJwkSetStore`（`issuer` の照合） | `MetadataAndRegistrationRequirementTests.Issuer_ComparedCodePointByCodePoint` | 測る（大文字小文字・NFC と NFD・末尾の `/` の違いは別の値） |
| OTR-REQ-OIDCDISC-7.1-1 | メタデータと JWK Set は、TLS で取る（`jwks_uri` は https：3。RFC 8414 2・6.1 も同じ） | `GetDiscoveryDocumentAsync`・`GetRegistrationEndpointAsync`・`GetJwkSetAsync`・`RemoteJwkSetStore` | `RemoteJwkSetStoreTests.GetJwk_RequiresHttps`・`Urls`、`OAuth2AndOIDCClientHttpClientTests.FetchRequiresHttps`・`FetchRequiresHttps_ReturnsEmpty`、`CmnClientParamsTests.OAuth2AndOIDCClient_RequireHttpsBySettings` | 測る（#811。取得の口は、`https` でなければ取りに行かずに空・`null` を返す（例外にしない）。ループバックの `http` は取る。設定 `OAuth2AndOidcRequireHttps`（#806 と共有）を `false` にすると確かめない。2026/12/17 までは `http` からも取っていた） |
| OTR-REQ-OIDCDISC-7.1-2 | TLS で確かめた取得の相手（URL のホスト）を、辿った先で崩さない：HttpClient がリダイレクトを辿った応答の本文を、メタデータ・JWK Set として使わない（7.1 は TLS のサーバ証明書で相手を確かめることを求め、転送は直接定めない。同じ型の advisory：PyJWT の GHSA-9v7f-9g4p-ffgj） | `GetStringAsync`（`GetJwkSetAsync`・`GetDiscoveryDocumentAsync`・`RemoteJwkSetStore`・`SAML2Metadata.GetAsync`） | `FetchRedirectTests.Redirected_Empty`・`Loopback_Redirected_Empty`・`NonSuccess_Empty`・`RemoteJwkSetStore_Redirected_Null`・`SAML2Metadata_Redirected_Null` | 測る（#888。辿った応答と 2xx でない応答は、本文を読まずに空・`null`。同じホストの中の転送も断る。利用者の HttpClient の `AllowAutoRedirect` は変えない。2026/12/31 までは、辿った先の本文を使っていた） |
| OTR-REQ-OIDCDISC-3-1 | JWK Set は、秘密鍵・共通鍵の値を含まない | — | — | 測らない（公開する OP の役。読む側の扱いは JOSE の節に書く） |
| OTR-REQ-RFC8414-2.1-1 | 署名したメタデータは JWS で署名し `iss` を持ち、その値を優先する | — | — | 測らない（部品は署名したメタデータを扱わない） |

### 5.3 集計（2027-01-01）

| 節 | 要求 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| 動的登録：クライアントの役 | 10 | 4 | 0 | 0 | 0 | 0 | 6 |
| メタデータと鍵の取得：クライアントの役 | 10 | 6 | 1 | 0 | 0 | 0 | 3 |

- 不適合は無い。#806（送り先の URL が `https` かを確かめない）・#811（鍵・メタデータを `http` からも取る）・#812（メタデータの `issuer` の照合が、取得の URL の元の Issuer に届かない）は 2026/12/17 に直した
- **OAuth 2.0・OIDC の部品の行は、ここまでで #756 の本文の表を一巡した。** 次は JOSE（`Public/Security/ANALYSIS.requirement.md`）

---

## 6. ANALYSIS.md の注意書きとの対応（#756）

[`Framework/ANALYSIS.md`](../ANALYSIS.md) の 8 節（認証）の注意書きを、この一覧と[脅威の一覧](ANALYSIS.threat.md)の行に結び付けた。
**注意書きを書き足したら、ここに行を足す。** 結び付く行が無ければ、一覧に行を足すか、行にしない理由を書く。
ファイルの分け方・設定のキー・オーバーロードの形・利用側の追随（列挙を足したなど）・経緯は、要求でも脅威でもないので載せない。

### 6.1 OAuth 2.0・OIDC・DPoP・CIBA（8.1 節）

| 注意書き | Issue | 結び付く行 | 備考 |
|---|---|---|---|
| 公開情報は GET で取る。失敗は空文字 | — | `OTR-REQ-OIDCDISC-4.1-1` | 空文字を返すのは設計 |
| `private_key_jwt` と PKCE を併せるなら、`client_assertion` を受ける版を使う | #670 | `OTR-REQ-RFC7636-4.5-1`・`OTR-THR-RFC9700-4.5-1` | 4.5-1 は、この注意書きから足した |
| 秘密で認証する PKCE の版は、秘密を送る | #758 | `OTR-REQ-RFC6749-3.2.1-1`・`-3.2.1-2` | |
| CIBA のトークン要求で JWT 系の認証を使うなら、`client_assertion` を受ける版 | — | `OTR-REQ-CIBA-10.1-1` | |
| `VerifyForResource` は `ath` と `cnf.jkt` を照合する | #634 | `OTR-REQ-RFC9449-4.3-12`・`OTR-THR-RFC9449-11.8-1` | |
| `DPoP-Nonce` を覚え、`use_dpop_nonce` なら 1 回だけ送り直す。オリジンごとに覚える | #634 | `OTR-REQ-RFC9449-4.2-6`・`-8.2-1`・`-7.1-1` | |
| `OAuth2AndOIDCSpec`（`error` から HTTP ステータス、認可応答の `iss`） | #634 | `OTR-REQ-RFC6749-5.2-1`・`OTR-REQ-RFC9207-2-1` | |
| `AuthenticationHeader`（DPoP のスキーム・`WWW-Authenticate`） | #634 | `OTR-REQ-RFC9449-7.2-1`・`OTR-REQ-RFC6750-3-1` | |
| `response_type`・`prompt`・PKCE のメソッド名は大文字小文字を区別する | #643 | `OTR-REQ-RFC7636-4.6-1` | `response_type`・`prompt` は行にしない（値の比べ方の約束で、当たる MUST が無い） |
| Basic の資格情報は、最初の `:` で分ける | #643 | `OTR-REQ-RFC7617-2-2` | |
| 復号前の値での照合（H-3）は 4.0 でやめる予定 | #643 | `OTR-REQ-RFC6749-2.3.1-2` | |
| `VerifyPkce` で `plain` を受けるかは呼び出し側が決める | — | `OTR-REQ-RFC7636-4.6-1`・`OTR-THR-RFC9700-4.8-1` | |
| 配備の決め（`jti` の台帳・nonce・`htu` の作り方・`dpop_jkt`）は持ち込まない | — | `OTR-THR-RFC9449-11.1-2`・`OTR-REQ-RFC9449-4.3-10`・`-10-1`・`OTR-THR-RFC9700-4.13-1` | |
| `htu` は RFC 3986 の正規化の後に完全一致で比べる | #642 | `OTR-REQ-RFC9449-4.3-9` | |
| DPoP の `jwk` の RSA の鍵が 2048 ビット未満なら断る | #749 | `OTR-REQ-RFC9449-4.3-6`・`OTR-THR-RFC9449-11.6-1` | |
| JWT の署名の検証も、2048 ビット未満の RSA の鍵を断る | #754 | `OTR-REQ-RFC7523-3-9`・`OTR-REQ-RFC9101-6.2-1`・`OTR-THR-RFC8725-2.1-4` | |
| DPoP の `iat` は数値。文字列は断り、小数は受ける | #647 | `OTR-REQ-RFC9449-4.3-3`・`-4.3-11`・`OTR-REQ-RFC7519-2-1` | |

### 6.2 トークンの検証（8.2 節）

| 注意書き | Issue | 結び付く行 | 備考 |
|---|---|---|---|
| 検証の鍵は `JwkSetFilePath` の有無で選ぶ | — | `OTR-REQ-OIDC-CORE-3.1.3.7-6`・`OTR-THR-RFC8725-2.7-1` | |
| `CmnJwtToken.Verify` は署名だけを確かめ、クレームは見ない | #786 | `OTR-REQ-RFC7519-7.2-1` | |
| `IdToken.Verify` の `iss`・`aud` の版。`aud` は文字列か文字列の配列だけ | #601・#786 | `OTR-REQ-OIDC-CORE-3.1.3.7-2`・`-3.1.3.7-3`・`-3.1.3.7-6`・`OTR-REQ-RFC7519-4.1.3-1` | |
| 設定の版も `aud` を確かめる | #603 | `OTR-REQ-OIDC-CORE-3.1.3.7-3`・`OTR-REQ-JARM-2.4-3` | |
| `at_hash`・`c_hash`・`s_hash` は在るときだけ照合し、`requiredHashes` で必須にできる | #734 | `OTR-REQ-OIDC-CORE-3.2.2.10-1`・`-3.3.2.11-1` | `s_hash` は FAPI（一覧の外） |
| ハッシュは `alg` に合わせて選ぶ | #730 | `OTR-REQ-OIDC-CORE-3.2.2.9-1` | |
| JARM の `error` の応答も `iss`・`aud`・`exp` を確かめる | #644 | `OTR-REQ-JARM-2.4-2`・`-2.4-3`・`-2.4-4`・`-2.4-6`・`-2.1-1` | 作る側の 2.1-1 は、汎用認証サイトとの突き合わせで足した |
| `AccessToken.Verify` の設定の版は、`client_id` が在れば `aud` を確かめる。空白だけの設定は無いのと同じ | #655 | `OTR-REQ-RFC7519-4.1.3-1`・`OTR-REQ-RFC9068-4-3` | |
| リソースごとの分離にはならない | — | `OTR-THR-RFC9700-4.10-2`・`OTR-THR-OIDC-16.8-1` | |
| `AccessToken` は、既定では `typ` を見ない（ID トークンも通る）。`requireAtJwt`・`OAuth2AndOidcRequireAtJwt` で確かめる | #805 | `OTR-REQ-RFC9068-4-1`・`OTR-THR-RFC8725-2.8-1` | 一部 |
| 結果（`AccessTokenVerifyResult`）を返す `AccessToken.Verify`（#825 の `VerifyForResource`）：`typ` を確かめるかを指定し、落ちた理由を返す。種類は呼び出し側の関数で見分け、`sub` から推測しない。失効は最後に確かめる | #825 | `OTR-REQ-RFC9068-4-1`〜`-4-4`・`-4-6`・`-4-7`・`OTR-THR-RFC9700-4.15-1`・`-4.10-2` | `scope`・`scopes`・`cnf` を返すことは行にしない（値を取り出すだけ：`AccessTokenVerifyResultTests.Valid_ReturnsVerifiedContents`） |
| 従来の `AccessToken.Verify` も、範囲を `scope`（空白区切り）と `scopes`（配列）の和で返す。`roles`・`scopes` は文字列の配列のときだけ読む（結果を返す `Verify` と同じ） | #838 | — | 行にしない（RFC 9068 2.2.3 の `scope` は、発行する側の SHOULD で、受ける側の要求ではない：`AccessTokenVerifyResultTests.LegacyVerify_ScopeAndScopes`・`LegacyVerify_NonArrayRolesAndScopes_NotThrow`） |
| `bool` を返す `AccessToken.Verify` を `[Obsolete]` にし、結果を返す `VerifyForResource` を `Verify` のオーバーロードに戻した。設定を読む版（2 引数）は、`bool` を返す設定の版と同じ設定で確かめる。種類を見分ける関数は、`KindByPresenceClaim`・`KindByRule`（設定 `OAuth2AndOidcTokenKindRule`）でも作れる | #851 | `OTR-THR-RFC9700-4.15-1`・`OTR-REQ-RFC9068-4-1`〜`-4-3` | `AccessTokenVerifyResultTests.SettingsVerify_SameAsLegacy`・`SettingsKindByRule`・`Kind_ByPresenceClaim`・`Kind_ByRule` |
| 確かめた結果から、`ClaimsPrincipal` に積むクレームの一覧を作る `AccessTokenVerifyResult.ToClaims()`（基盤の Web API の親クラスから取り出した）。`Kind` が `Client` なら `ClaimTypes.Name` を入れない。`IsValid` が `false` なら作らない | #854 | `OTR-THR-RFC9700-4.15-1` | `AccessTokenVerifyResultTests.ToClaims_User_AllClaimsInOrder`・`ToClaims_Client_NoName`・`ToClaims_Unknown_NameKept_NoClientId_AudArray`・`ToClaims_Invalid_Throws` |
| NumericDate は小数・指数表記も読む。`exp` と同じ秒は通す | #647・#661 | `OTR-REQ-RFC7519-2-1`・`-4.1.4-1` | |
| JWT のペイロードと Basic は UTF-8 で読む（正しくない UTF-8 は断る） | #732・#820 | `OTR-REQ-RFC7519-7.2-1`・`OTR-REQ-RFC7617-2.1-1` | |
| 外から来たクレームは `TryGetStringClaim` で取る | #662 | — | 行にしない（`invalid_request` を返すのは使う側（CIBA Core 13）。部品は値を取り出すだけ：`JwtTokenTests`） |
| RequestObject の必須のクレーム・ヒントは 1 つ・`aud` の照合・`nbf` の許容幅 | #653・#689 | `OTR-REQ-CIBA-7.2-1`・`-7.1.1-4`・`OTR-REQ-RFC7519-4.1.3-1`・`-4.1.4-1`・`-4.1.5-1` | |
| `IdToken`・`AccessToken`・`ResponseObject` の `Verify` は、在れば `nbf` を確かめる | #803 | `OTR-REQ-RFC7519-4.1.5-1` | |
| `clientId` を受ける版の照合 | #780 | `OTR-REQ-RFC9101-6.3-1`・`OTR-REQ-CIBA-7.1.1-5` | |
| `Create` に有効期間を渡すと、`exp`・`nbf` を数値で入れる | #660 | `OTR-REQ-RFC9101-4-1`・`OTR-REQ-CIBA-7.1.1-2` | FAPI の `exp`・`nbf` は一覧の外 |
| JwtAssertion：`iss`・`sub`・唯一の `aud`・`exp`・`nbf`。`sub` の照合は呼び出し側 | #654・#697 | `OTR-REQ-RFC7523-3-1`・`-3-2`・`-3-4`・`-3-5`・`OTR-REQ-RFC10070-4-1`・`-4-2`・`OTR-THR-RFC8725-2.7-2` | `Create` が `sub` を入れることは `JwtAssertionTests.Create_HasSub` |
| 検証の鍵（`JWS`）を受ける版は、ヘッダの `alg` が鍵の `alg` と違えば false | #664 | `OTR-REQ-RFC9101-6.2-2`・`OTR-REQ-RFC7523-3-9`・`OTR-THR-RFC8725-2.1-1`・`-2.1-2`・`-2.1-3` | |

### 6.3 SAML 2.0（8.3 節）

| 注意書き | Issue | 結び付く行 | 備考 |
|---|---|---|---|
| `SAML2Metadata` は `entityID` を必ず照合する | #634 | — | 行にしない（1.5 の箇条のとおり MUST ではない。`SAML2MetadataTests.GetAsync_ChecksEntityId`） |
| `VerifyRequest`：鍵が無い SP は通さない。ACS の照合は呼び出し側 | #634 | `OTR-REQ-SAML-CORE-3.2.1-1`・`OTR-REQ-SAML-PROF-4.1.4.1-3` | |
| エラーの応答は 2 段目の状態コードを入れ子で書く | #794 | `OTR-REQ-SAML-PROF-4.1.4.2-2`・`OTR-REQ-SAML-CORE-3.2.2.2-1` | |
| `CreateMetadata` は `cacheDuration` を入れる。`Parse` は読まない | #793 | `OTR-REQ-SAML-META-2.3.2-2`・`OTR-REQ-SAML-META-4.3.1-1` | |
| IdP の側の要求の検証は `NameIDPolicy` を任意とする | #763 | — | 行にしない（1.3 の箇条に在る） |
| 呼び出し側の値は、テンプレートで置き換えず、DOM の API で入れる | #700・#787 | `OTR-THR-XMLATK-6` | この注意書きから足した |
| `CreateMetadata` は `WantAuthnRequestsSigned` を `true` で固定する | — | — | 行にしない（1.5 の箇条で足りる） |
| 鍵を受ける版は、null を `ArgumentNullException` にする（無署名を出さない） | #600・#606 | `OTR-REQ-SAML-PROF-4.1.3.5-1` | |
| POST の要求は `CreatePostRequest2`。RelayState は別の項目で送る | #785 | `OTR-REQ-SAML-BIND-3.5.5.2-2`・`-3.4.3-1`・`-3.4.4.1-4`・`OTR-THR-SAMLSEC-6.4.6-1` | |
| Redirect の `SigAlg` は、署名に使ったアルゴリズムで書く。RSA-PSS・ECDSA は RFC 9231 の URI | #604・#643 | `OTR-REQ-SAML-BIND-3.4.4.1-4` | RFC 9231 の URI は行にしない（識別子の登録で、当たる MUST が無い。`SAML2BindingsTests.Redirect_SigAlgOfPss`・`Redirect_SigAlgOfEcdsa`） |
| 要求に `Destination` を入れる版 | #693 | `OTR-REQ-SAML-BIND-3.4.5.2-2`・`-3.5.5.2-2` | |
| SP は `Audience` を entityID と完全一致で比べ、ちょうど 1 つに限る。IdP は SP の entityID を入れる | #693 | `OTR-REQ-SAML-CORE-2.5.1.1-1`・`-2.5.1.4-1`・`OTR-REQ-SAML-PROF-4.1.4.2-6`・`OTR-THR-SAMLSEC-7.1.1.3-1` | |
| Web SSO の応答は HTTP-POST で返す | — | `OTR-REQ-SAML-PROF-4.1.2-1` | |
| IdP の側は要求の `Destination` を確かめない | — | `OTR-REQ-SAML-CORE-3.2.1-2` | |
| `NotBefore`・`NotOnOrAfter` の両端を確かめる。未来の側は 10 秒まで許す。読めなければ断る | #733・#689 | `OTR-REQ-SAML-CORE-2.5.1.1-1`・`-2.5.1.1-2`・`OTR-REQ-SAML-PROF-4.1.4.3-2`・`OTR-THR-SAMLSEC-6.4.1-2` | IdP が `NotBefore` に発行の時刻を入れること、bearer の `NotBefore` を使うことは行にしない（MUST でない） |
| bearer の確認と、評価できない条件の付いた Assertion を断る | #798 | `OTR-REQ-SAML-PROF-4.1.4.3-5`・`OTR-REQ-SAML-CORE-2.5.1.1-2`・`OTR-THR-SAMLSEC-6.4.1-2` | |
| 署名した応答の `Destination` を照合する。IdP の部品は必ず入れる | #792・#769 | `OTR-REQ-SAML-CORE-3.2.2-3`・`OTR-REQ-SAML-BIND-3.5.5.2-1`・`-3.5.5.2-3`・`-3.4.5.2-1`・`OTR-THR-SAMLSEC-6.4.2-1` | |
| `VerifyRedirect`：`SigAlg` が鍵と合わなければ失敗。既定の許可リストは SHA-1 を受けない。`VerifyPost`（POST の XML 署名）も同じ許可リストで限る | #604・#643・#822 | `OTR-THR-XMLATK-7` | この注意書きから足した |
| Redirect の署名の対象は 3 つのパラメタだけ。空の RelayState は除く | #649 | `OTR-REQ-SAML-BIND-3.4.4.1-2`・`-3.4.4.1-3`・`-3.4.4.1-4`・`-3.4.4.1-5` | |
| SAML の XML は UTF-8 で符号化・復号する | #736 | `OTR-REQ-SAML-BIND-3.4.4-1`・`-3.5.4-1` | |
| HTTP-Redirect のメッセージは、展開した後の大きさに上限（既定 256 KB）を持って展開し、超えたら読めないものとして断る | #863 | `OTR-THR-XMLATK-9` | 仕様の要求ではなく、部品の対策（Bindings 3.4.4 は DEFLATE の手順を定めるだけで、大きさを定めない） |

---

## 7. RFC 8705（mTLS のクライアント認証と、証明書に縛ったアクセス トークン）

原典：IETF の RFC 8705（OAuth 2.0 Mutual-TLS Client Authentication and Certificate-Bound Access Tokens。2020-02）<https://www.rfc-editor.org/rfc/rfc8705>。
ID の `<仕様>` は `RFC8705`。#872 で足した（元の行は `ANALYSIS.practice.md` の `PRC-SPEC-MUST-OTHER`）。

**部品が持つもの**：`tls_client_auth` のクライアント認証の送り方（`OAuth2AndOIDCClient.SetClientAuthentication`。本文に `client_id` だけを入れる）と、アクセス トークンの `cnf` の `x5t#S256` を読んで返すこと（`AccessToken.Verify` の結果の `AccessTokenVerifyResult.CnfX5tS256`）。
**部品が持たないもの**：
- **TLS の接続そのもの**：クライアント証明書は、使う側が `HttpClient`（証明書を載せた `HttpClientHandler`）に載せる（`SetClientAuthentication` の remarks）
- **資源サーバの照合**：TLS の層からクライアント証明書を取り、`CnfX5tS256` と比べ、合わなければ断るのは、資源サーバ（使う側）である。部品は、証明書の指紋を計算する関数を持たない
- **認可サーバの役**：証明書とクライアントの縛りの強制、`cnf` の書き込み、メタデータの公開（汎用認証サイト）
- **メタデータの読み取り**：`mtls_endpoint_aliases` と `tls_client_certificate_bound_access_tokens` を読まない（送り先の URL は呼び出し側が渡す。`GetDiscoveryDocumentAsync` はメタデータを文字列で返す）
- **`self_signed_tls_client_auth`**（2.2）：方式の列挙（`OAuth2AndOIDCEnum.AuthMethods`）に無い。本文に `client_id` を入れる送り方は `tls_client_auth` と同じで、違うのは認可サーバの照合だけである

汎用認証サイト（MPAS）の一覧に、RFC 8705 の節は無い。FAPI 2.0 の縛り方として、`REQ-FAPI2-SP-5.3.2.1-5`（縛り方は MTLS か DPoP）が持つ。

### 7.1 クライアントの役（`OAuth2AndOIDCClient` の `tls_client_auth` の版）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC8705-2-1 | トークンの口などへの要求の TLS の接続は、X.509 の証明書による相互 TLS の認証で張る（張り直す） | `HttpClient`（使う側） | — | 測らない（**使う側**。証明書を載せた `HttpClient` を、`HttpClient` プロパティか引数で渡す。`SetClientAuthentication` の remarks） |
| OTR-REQ-RFC8705-2-2 | 相互 TLS で認証する要求は、`client_id` を含む（RFC 6749 2.2） | `SetClientAuthentication` | `OAuth2AndOIDCClientRequestsTests.Code_Pkce_TlsClientAuth`・`Code_Pkce_MissingCredential`・`DPoPProofTests.TokenRequestWithDPoP_MissingCredential` | 測る（本文に `client_id` だけを入れ、`client_secret`・`Authorization` は送らない。空の `client_id` は、送る前に `ArgumentNullException`。#676・#758） |
| OTR-REQ-RFC8705-2.1.2-1 | `tls_client_auth` のクライアントは、登録のメタデータで、証明書の主体を表すパラメタ（`tls_client_auth_subject_dn`・`_san_dns`・`_san_uri`・`_san_ip`・`_san_email`）を、ちょうど 1 つ使う | `RegisterClientAsync` | — | 測らない（**使う側**。部品は受けたメタデータの JSON をそのまま送る。5.1 の `OTR-REQ-RFC7591-2-1` と同じ） |
| OTR-REQ-RFC8705-3-1 | 証明書に縛ったアクセス トークンで、保護された資源に送る要求は、トークンの口と同じ証明書の相互 TLS で送る | `HttpClient`（使う側） | — | 測らない（**使う側**。資源への要求（`GetUserInfoAsync` など）も、証明書を載せた `HttpClient` で送る） |
| OTR-REQ-RFC8705-5-1 | 相互 TLS のクライアントは、メタデータに `mtls_endpoint_aliases` があれば、その中の別名の URL を使う | — | — | 測らない（**使う側**。部品はメタデータから送り先を選ばず、呼び出し側が渡した URL に送る） |

### 7.2 資源サーバの役（`AccessToken.Verify`）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC8705-3-2 | 保護された資源は、相互 TLS に使ったクライアント証明書を、TLS の実装の層から得る | — | — | 測らない（**使う側**。ASP.NET Core の `HttpContext.Connection.ClientCertificate` など、配備の TLS の設定による） |
| OTR-REQ-RFC8705-3-3 | その証明書が、アクセス トークンに結び付いた証明書と合うかを確かめる | `AccessToken.Verify`（`CnfX5tS256` を返す） | `AccessTokenVerifyResultTests.Valid_ReturnsVerifiedContents`（RFC 8705 3.1 の例の値を返す）・`Valid_AudArray_AndMissingOptionalClaims`（`cnf` の無いトークンで null） | 一部（部品は `cnf` の `x5t#S256` を読んで返すまで。証明書の SHA-256 の指紋を計算して比べるのは**使う側**。`CnfX5tS256` の XML コメント。#825） |
| OTR-REQ-RFC8705-3-4 | 合わなければ、資源へのアクセスを断る（RFC 6750 の 401・`invalid_token`） | — | — | 測らない（**使う側**。3-3 の照合と同じく、資源サーバが断る。応答のヘッダは `AuthenticationHeader.CreateChallengeParameter` で作れる） |

### 7.3 認可サーバの役（部品は持たない）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-RFC8705-2-3 | 認可サーバは、クライアントと証明書の縛りを、2.1（PKI）か 2.2（自己署名）のとおりに強制する | — | — | 測らない（部品は認可サーバの役を持たない。MPAS の役） |
| OTR-REQ-RFC8705-3.1-1 | `cnf` の `x5t#S256` の値は、base64url で、末尾の `=` を除く | — | — | 測らない（部品は `cnf` を書かない。読む側の `AccessToken.Verify` は、文字列のまま返す） |
| OTR-REQ-RFC8705-3.1-2 | `x5t#S256` の値に、改行・空白ほかの文字を入れない | — | — | 測らない（3.1-1 と同じ） |

### 7.4 集計（2027-01-02）

| 節 | 要求 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| クライアントの役 | 5 | 1 | 0 | 0 | 0 | 0 | 4 |
| 資源サーバの役 | 3 | 0 | 1 | 0 | 0 | 0 | 2 |
| 認可サーバの役 | 3 | 0 | 0 | 0 | 0 | 0 | 3 |

- 不適合は無い。**部品が RFC 8705 で受け持つのは、本文の `client_id` と、`cnf` を読むことだけ**で、接続・照合・縛りの強制は使う側と認可サーバの役である
- `x5t#S256` を照合の前に計算する関数（証明書の DER の SHA-256 を base64url で）を部品に足すかは、この Issue では扱わない（足すなら、資源サーバの側の部品としてエンハンスにする）

---

## 8. FAPI 2.0 Security Profile（クライアント・資源サーバの役と、暗号と鍵）

原典：OpenID Foundation の FAPI 2.0 Security Profile（Final。2025-02-22）<https://openid.net/specs/fapi-security-profile-2_0-final.html>。
ID は汎用認証サイト（MPAS）の一覧と同じ形にし、`OTR-REQ-FAPI2-SP-<節>-<番号>`（番号は原典の番号付きの列挙の番号）とする。#872 で足した（元の行は `ANALYSIS.practice.md` の `PRC-SPEC-FAPI2`）。
FAPI の `shall` は MUST と同じに扱う。

**範囲**：5.2.1（すべての口）・5.3.3（クライアント）・5.3.4（資源サーバ）・5.4（暗号と鍵）。**認可サーバの要件（5.3.2）と 5.2.2・5.2.3 は、MPAS の一覧が持つ**（`REQ-FAPI2-SP-5.3.2.1-*`・`-5.3.2.2-*`・`-5.2.2-1`・`-5.2.3-*`）。
**部品の立ち位置**：FAPI 2.0 は、**どの方式を選ぶか**（認可コードと PAR と PKCE、縛り方、クライアント認証、alg）を決める profile である。部品は、選ぶための口（方式の版）と、その口の仕様の確かめを持つ。
**方式を選んで組むのは使う側**なので、選ぶ要件の行は「測らない（使う側）」にし、部品の口の行（3〜7 節）を括弧に書く。

### 8.1 すべての口（5.2.1。クライアント・資源サーバの役）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-FAPI2-SP-5.2.1-1 | TLS で守った口だけを出し、ほかのサーバへも TLS でつなぐ | 各要求・取得の口 | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback` | 一部（部品から送る・取る口は、`https` でなければ送らない（ループバックの `http` は通す。#806・#811）。出す口は**使う側**の配備） |
| OTR-REQ-FAPI2-SP-5.2.1-2 | TLS 1.2 以上でつなぐ | — | — | 測らない（配備と .NET の設定で決まる。MPAS の `REQ-FAPI2-SP-5.2.1-2` と同じ） |
| OTR-REQ-FAPI2-SP-5.2.1-3 | BCP 195 の TLS の勧めに従う | — | — | 測らない（5.2.1-2 と同じ） |
| OTR-REQ-FAPI2-SP-5.2.1-5 | TLS のサーバ証明書を、RFC 9525 のとおりに確かめる | `HttpClient`（.NET） | — | 測らない（.NET の既定が確かめる。確かめない `HttpClient` を渡すのは使う側。5.1 の `OTR-REQ-RFC7591-5-1` と同じ） |

### 8.2 クライアントの役：全般（5.3.3.1）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-FAPI2-SP-5.3.3.1-1 | 送信者に縛ったアクセス トークンを、MTLS（RFC 8705）か DPoP（RFC 9449）で扱える | `OAuth2AndOIDCClient` の DPoP の版、`tls_client_auth` の版 | `DPoPProofTests.SendWithDPoP_NonceRetry` | 一部（DPoP は測る：4.1 節の行。MTLS の縛ったトークンを送る接続は、使う側の `HttpClient`：`OTR-REQ-RFC8705-3-1`。資源サーバの側の `OTR-REQ-FAPI2-SP-5.3.4-5` と揃えた） |
| OTR-REQ-FAPI2-SP-5.3.3.1-2 | クライアント認証を、MTLS（RFC 8705 2）か `private_key_jwt` で行える | `SetClientAuthentication` | `OAuth2AndOIDCClientRequestsTests.Code_Pkce_TlsClientAuth`・`Code_PrivateKeyJwtWithPkce` | 測る（`OTR-REQ-RFC8705-2-2`。`private_key_jwt` は本文に `client_assertion_type` と `client_assertion`） |
| OTR-REQ-FAPI2-SP-5.3.3.1-3 | アクセス トークンを、HTTP のヘッダ（RFC 6750 2.1 か DPoP 7.1）で送る | `GetUserInfoAsync`・`SendWithDPoPAsync` | `OAuth2AndOIDCClientRequestsTests.GetUserInfo`・`DPoPProofTests.SendWithDPoP_NonceRetry` | 測る（`OTR-REQ-RFC6750-2-1`・`OTR-REQ-RFC9449-7-1`。部品はトークンを本文・クエリに入れない） |
| OTR-REQ-FAPI2-SP-5.3.3.1-4 | オープン リダイレクタを出さない | — | — | 測らない（**使う側**の画面。`QUALITY.md` 4 節の「Web のセキュリティ」の観点） |
| OTR-REQ-FAPI2-SP-5.3.3.1-5 | `private_key_jwt` なら、クライアントの assertion の `aud` に認可サーバの issuer を、配列でなく文字列で入れる | `JwtAssertion.Create*` | — | 一部（部品は `aud` を文字列で書く（配列にしない）。値に issuer を渡すのは**使う側**：`OTR-REQ-RFC10070-4-2`） |
| OTR-REQ-FAPI2-SP-5.3.3.1-6 | リフレッシュ トークンと、その回転（rotation）を扱える | `RefreshTokenAsync` | `OAuth2AndOIDCClientRequestsTests.RefreshToken` | 一部（部品は引き換えの要求を送り、応答を返す。返った新しいリフレッシュ トークンを保持して次に使うのは**使う側**） |
| OTR-REQ-FAPI2-SP-5.3.3.1-7 | MTLS を使うなら、メタデータの `mtls_endpoint_aliases` を扱える | — | — | 測らない（**使う側**。`OTR-REQ-RFC8705-5-1` と同じ） |
| OTR-REQ-FAPI2-SP-5.3.3.1-8 | DPoP を使うなら、サーバが与える nonce（RFC 9449 8）を扱える | `SendWithDPoPAsync`・`TokenRequestWithDPoPAsync` | `DPoPProofTests.SendWithDPoP_NonceRetry`・`DPoPAndGrantsRequirementTests.DPoP_NonceFromSuccessResponse` | 測る（`OTR-REQ-RFC9449-8.2-1`） |
| OTR-REQ-FAPI2-SP-5.3.3.1-9 | 認可サーバのメタデータは、メタデータの文書（OIDC Discovery・RFC 8414）から取ったものだけを使う | `RemoteJwkSetStore`（`jwks_uri`）・`GetRegistrationEndpointByIssuerAsync` | `RemoteJwkSetStoreTests.GetJwkByDiscoveryAsync_ChecksIssuer` | 一部（部品がメタデータから値を使うのは、`jwks_uri` と `registration_endpoint` だけ。ほかの口の URL は**使う側**が渡す） |
| OTR-REQ-FAPI2-SP-5.3.3.1-10 | メタデータを取る元の issuer の URL は、信頼できる出所から、安全な経路で得る | — | — | 測らない（**使う側**の設定。部品は渡された Issuer を使う） |
| OTR-REQ-FAPI2-SP-5.3.3.1-11 | その issuer の URL と、取ったメタデータの `issuer` が一致することを確かめる | `RemoteJwkSetStore`・`GetRegistrationEndpointByIssuerAsync` | `RemoteJwkSetStoreTests.GetJwkByDiscoveryAsync_ChecksIssuer`・`MetadataAndRegistrationRequirementTests.RegistrationEndpointByIssuer_ChecksIssuer` | 一部（`OTR-REQ-OIDCDISC-4.3-1`・`-4.3-2` は測る。`GetDiscoveryDocumentAsync` で取った本文の照合は**使う側**：`OTR-REQ-OIDCDISC-4.3-3`） |
| OTR-REQ-FAPI2-SP-5.3.3.1-12 | 認可の手続きは、利用者の同意があるときだけ始め、始める操作を CSRF から守る | — | — | 測らない（**使う側**の画面） |

### 8.3 クライアントの役：認可コード フロー（5.3.3.2）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-FAPI2-SP-5.3.3.2-1 | 認可コードのグラントを使う | — | — | 測らない（**使う側**がグラントを選ぶ。部品の認可コードの版は 3.1 節の行） |
| OTR-REQ-FAPI2-SP-5.3.3.2-2 | PAR（RFC 9126）を使う | — | — | 測らない（**使う側**が選ぶ。部品の PAR の版は `OTR-REQ-RFC9126-2.1-1`） |
| OTR-REQ-FAPI2-SP-5.3.3.2-3 | PKCE を、`S256` の方式で使う | `OAuth2AndOIDCClient.PKCE_S256_CodeChallengeMethod` | `IdPSideTests.VerifyPkce` | 測る（`OTR-REQ-RFC7636-4.2-1`。部品は `S256` だけを作る。PKCE を付けるかは使う側） |
| OTR-REQ-FAPI2-SP-5.3.3.2-4 | 認可要求ごとに PKCE のチャレンジを作り、クライアントとユーザ エージェントに結び付ける | — | — | 測らない（**使う側**が `code_verifier` を作って保持する：`OTR-REQ-RFC7636-4.1-1`） |
| OTR-REQ-FAPI2-SP-5.3.3.2-5 | mix-up を防ぐため、RFC 9207 の `iss` を確かめる | — | — | 測らない（**使う側**。部品は認可応答を受けない：`OTR-REQ-RFC9207-2.4-1`。JARM の応答の `iss` は `ResponseObject.Verify` が確かめる） |
| OTR-REQ-FAPI2-SP-5.3.3.2-6 | 認可の口には、要求のパラメタとして `client_id` と `request_uri` だけを送る | — | — | 測らない（**使う側**。部品は認可の口への URL を作らない） |

### 8.4 資源サーバの役（5.3.4）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-FAPI2-SP-5.3.4-1 | アクセス トークンを、HTTP のヘッダ（RFC 6750 2.1 か DPoP 7.1）で受ける | `AuthenticationHeader.GetAccessToken` | `AuthenticationHeaderTests.GetAccessToken`・`GetAccessToken_False` | 測る（`Authorization` の値からスキーム（`Bearer`・`DPoP`）とトークンを読む） |
| OTR-REQ-FAPI2-SP-5.3.4-2 | クエリのパラメタ（RFC 6750 2.3）のアクセス トークンを受けない | — | — | 測らない（部品はクエリからトークンを読む口を持たない。受けるかは**使う側**の口） |
| OTR-REQ-FAPI2-SP-5.3.4-3 | アクセス トークンの有効性・完全性・期限・失効を確かめる | `AccessToken.Verify` | `AccessTokenVerifyResultTests.Valid_ReturnsVerifiedContents`・`Reason_Revoked` | 測る（署名・`exp` は 2.6 節の行。失効は `isRevoked` を渡したときに問う。失効の台帳は使う側） |
| OTR-REQ-FAPI2-SP-5.3.4-4 | 要求されたアクセスに権限が足りるかを確かめ、足りなければ RFC 6750 3.1 のエラーを返す | `AccessToken.Verify`（`Scopes` を返す）・`AuthenticationHeader.CreateChallengeParameter` | — | 測らない（**使う側**。権限の判断は資源サーバ。部品は `Scopes` を返し、チャレンジを作れる：`OTR-REQ-RFC6750-3-1`） |
| OTR-REQ-FAPI2-SP-5.3.4-5 | 送信者に縛ったトークンを、MTLS か DPoP で扱い、確かめる | `DPoPProof.VerifyForResource`・`AccessTokenVerifyResult.CnfX5tS256` | `DPoPProofTests.VerifyForResource` | 一部（DPoP は測る：`OTR-REQ-RFC9449-7.1-3`。MTLS は `cnf` を返すまでで、証明書との照合は使う側：`OTR-REQ-RFC8705-3-3`） |

### 8.5 暗号と鍵（5.4）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-FAPI2-SP-5.4.1-1.1 | JWT を作る・受けるときに、RFC 8725 に従う | JOSE の部品 | — | 測らない（包括の要求。個々は JOSE の脅威の一覧（`Public/Security/ANALYSIS.threat.md`）の 1 節・4 節の行） |
| OTR-REQ-FAPI2-SP-5.4.1-1.2 | 署名の alg は PS256・ES256・EdDSA（Ed25519）を使う | `JWS_PS256*`・`JWS_ES256*` | `JwtTokenTests.CmnJwtToken_Verify_AlgMismatch` | 一部（部品は PS256・ES256 を持ち（EdDSA は持たない）、受ける alg を呼ぶ側が決められる：`OTR-THR-RFC8725-2.1-2`。RS256 などを使わないように組むのは**使う側**。鍵を渡さない `CmnJwtToken.Verify` は RS256・ES256 だけ） |
| OTR-REQ-FAPI2-SP-5.4.1-1.3 | `none` の alg を使わず、受けない | 各 `JWS_*` の `Verify`・`CmnJwtToken.Verify` | `JwsRequirementTests.AlgNoneOrMissing_Rejected`・`JwtBcpBisTests.AlgNoneCaseVariants_Rejected` | 測る（`OTR-THR-RFC7518-8.5-1`・`OTR-THR-RFC8725BIS-2.11-1`。部品は `none` の署名器を持たない） |
| OTR-REQ-FAPI2-SP-5.4.1-2 | RSA の鍵は 2048 ビット以上 | `JwsFactory.HasAcceptableKeyLength`・`RequireAcceptableKeyLength` | `JwtAssertionTests.Rsa_RejectsShortKey` | 測る（#749・#816。作る口は例外、相手の鍵で確かめる口は false） |
| OTR-REQ-FAPI2-SP-5.4.1-3 | 楕円曲線の鍵は 224 ビット以上 | `EccKeyConverter`・`JwsFactory.IsSameKeyType` | `JwsFactoryTests.IsSameKeyType_RejectsAlgorithmConfusion` | 測る（部品が扱う曲線は P-256・P-384・P-521 だけで、alg と `crv` の対応も確かめる） |
| OTR-REQ-FAPI2-SP-5.4.1-4 | 利用者が扱わない資格情報（トークン・認可コードなど）は、128 ビット以上のエントロピーで作る | — | — | 測らない（作るのは認可サーバの役。MPAS の `REQ-FAPI2-SP-5.4.1-4`。部品が作る ID（SAML のメッセージ）は 160 ビット：`OTR-REQ-SAML-CORE-1.3.4-1`） |
| OTR-REQ-FAPI2-SP-5.4.2-1 | `jwks_uri` は TLS だけで配る | — | — | 測らない（配る側は認可サーバ・クライアントの配備。取る側は `https` だけ：`OTR-REQ-OIDCDISC-7.1-1`） |
| OTR-REQ-FAPI2-SP-5.4.3-1 | 同じ `kid` の鍵があるとき、検証の鍵は `kty`・`use`・`alg` なども見て選ぶ | `JwkSet.SelectJwkForVerify`・`JwsFactory.IsUsableForVerify` | `JwkRequirementTests.SelectJwkForVerify_ByAlg`・`SelectJwkForVerify_AmbiguousOrNotUsable` | 測る（#884。`use`・`key_ops`・`alg` で絞り、残りが 2 本以上なら曖昧として使わない。原典の 3 の SHOULD（順に試す）はしない） |

### 8.6 集計（2027-01-02）

| 節 | 要求 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| すべての口 | 4 | 0 | 1 | 0 | 0 | 0 | 3 |
| クライアントの役：全般 | 12 | 3 | 5 | 0 | 0 | 0 | 4 |
| クライアントの役：認可コード フロー | 6 | 1 | 0 | 0 | 0 | 0 | 5 |
| 資源サーバの役 | 5 | 2 | 1 | 0 | 0 | 0 | 2 |
| 暗号と鍵 | 8 | 4 | 1 | 0 | 0 | 0 | 3 |

- 不適合は無い。FAPI 2.0 の個々の仕組み（DPoP・PAR・PKCE・`iss`・鍵の長さ・鍵の選び方）は、3〜7 節と JOSE の一覧の行が測っている
- **FAPI 2.0 に合わせて組むのは使う側**である（グラント・PAR・縛り方・alg の選び方）。部品に「FAPI の profile」を持たせて、選ぶ要件を部品で強制するかは、この Issue では扱わない

---

## 9. OAuth 2.1（草案）で MUST に変わったものと、廃止したもの

原典：IETF の draft-ietf-oauth-v2-1-18（The OAuth 2.1 Authorization Framework。2026-12-11。Internet-Draft）<https://www.ietf.org/archive/id/draft-ietf-oauth-v2-1-18.txt>。
ID の `<仕様>` は `OAUTH21`。#872 で足した（元の行は `ANALYSIS.practice.md` の `PRC-OAUTH21`）。
**草案なので、RFC として出たら版を確かめて行を直す**（節の番号が変わりうる）。

**範囲**：10 節（Differences from OAuth 2.0）の項目と、その項目から出る、クライアント・資源サーバの役の MUST。
RFC 6749・RFC 6750・RFC 7636・RFC 9207 から変わらない MUST は、3 節の行が持つ（ここには括弧で書く）。認可サーバの役の MUST は、MPAS の一覧が持つ。
**部品の立ち位置**：部品は RFC 6749 の口を持ち続けている（OAuth 2.1 で外されたグラントを含む）。どのグラントを使うかを選ぶのは使う側なので、廃止したものの行は「測らない（使う側）」にし、部品の口を括弧に書く。

### 9.1 廃止したもの（10 節・9 節）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-OAUTH21-9-1 | Implicit のグラント（`response_type=token`）を使わない（1.8・9・10.1。RFC 9700 2.1.2 も同じ） | — | — | 測らない（部品は認可要求の URL を作らないので、Implicit の要求を作らない。`OAuth2AndOIDCConst.ImplicitResponseType` などの定数はメタデータの値として残る） |
| OTR-REQ-OAUTH21-9-2 | パスワードのグラント（ROPC）を使わない（1.8・9。RFC 9700 2.4 の MUST NOT も同じ） | `OAuth2AndOIDCClient.ResourceOwnerPasswordCredentialsGrantAsync` | — | 測らない（**使う側**が選ぶ。部品は RFC 6749 4.3 の口を持つ。4.0 で外す：#892） |
| OTR-REQ-OAUTH21-4.1.1-1 | PKCE の `plain` を使わない。`code_verifier` を認可要求で見せない方式を使う | `OAuth2AndOIDCClient.PKCE_S256_CodeChallengeMethod` | `IdPSideTests.VerifyPkce` | 測る（部品が作るのは `S256` の `code_challenge` だけで、`plain` を作る口を持たない：`OTR-REQ-RFC7636-4.2-1`。テストは、`PKCE_S256_CodeChallengeMethod` の値を RFC 7636 付録 B の例と比べる） |
| OTR-REQ-OAUTH21-5.1-1 | アクセス トークンを URI のクエリで送らない。1 つの要求で、2 つ以上の方法で送らない | `GetUserInfoAsync`・`SendWithDPoPAsync` | `OAuth2AndOIDCClientRequestsTests.GetUserInfo` | 測る（`OTR-REQ-RFC6750-2-1`・`OTR-THR-RFC9700-4.3-1`。部品はトークンを `Authorization` ヘッダにだけ載せる） |
| OTR-REQ-OAUTH21-5.1-2 | 資源サーバは、URI のクエリのアクセス トークンを無視する | — | — | 測らない（部品はクエリからトークンを読む口を持たない。`OTR-REQ-FAPI2-SP-5.3.4-2` と同じ） |

### 9.2 MUST に変わったもの（10 節）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-OAUTH21-4.1.1-2 | 認可コードのグラントでは、クライアントは `code_challenge` と `code_verifier` を使う（PKCE の必須化。7.5.1.1 も同じ） | `GetAccessTokenByCodeWithPkceAsync` ほか（`code_verifier` を受ける版） | `OAuth2AndOIDCClientRequestsTests.Code_Pkce`・`Code_Pkce_PublicClient` | 測らない（**使う側**が PKCE の版を選ぶ。部品は `code_verifier` を受けない版も、RFC 6749 のとおり残す。PKCE の版の送り方は `OTR-REQ-RFC7636-4.5-1` が測る） |
| OTR-REQ-OAUTH21-7.5.1.1-1 | `code_challenge`（か OIDC の `nonce`）は取引ごとの値で、クライアントに結び付ける。エラーになったら作り直す | — | — | 測らない（**使う側**が `code_verifier` を作る：`OTR-REQ-RFC7636-4.1-1`） |
| OTR-REQ-OAUTH21-7.10-1 | クライアントは、使う `code_challenge_method` を認可サーバが扱えることを確かめる | — | — | 測らない（**使う側**。メタデータの `code_challenge_methods_supported` を読むのは呼び出し側） |
| OTR-REQ-OAUTH21-2.3-1 | リダイレクト URI は、絶対 URI で、フラグメントを含まず、クエリに認可応答のパラメタを含まない（登録と完全な文字列の一致で比べる：10 節） | `GetAccessTokenByCodeAsync`（受けた値をそのまま送る） | — | 測らない（**使う側**が登録して渡す。照合は認可サーバ：`OTR-THR-RFC9700-4.1-1`） |
| OTR-REQ-OAUTH21-4.1.3-1 | 認可コードのトークン要求から `redirect_uri` を外した（10 節）。認可サーバは、送られた `redirect_uri` を受けなければならない（10.2） | `GetAccessTokenByCodeAsync` | `OAuth2AndOIDCClientRequestsTests.Code_RedirectUriAsIs` | 測らない（部品は RFC 6749 4.1.3 のとおり送る：`OTR-REQ-RFC6749-4.1.3-1`。OAuth 2.1 の認可サーバは受けるので、送っても相互運用は崩れない） |
| OTR-REQ-OAUTH21-4.3.2-1 | 新しいリフレッシュ トークンが返れば、古いものを捨てて差し替える | — | — | 測らない（**使う側**：`OTR-REQ-RFC6749-6-1`・`OTR-REQ-FAPI2-SP-5.3.3.1-6`） |
| OTR-REQ-OAUTH21-2.4-1 | 1 つの要求で、2 つ以上のクライアント認証の方式を使わない | `SetClientAuthentication` | `OAuth2AndOIDCClientTests.AnyAuth_PrivateKeyJwt`・`AnyAuth_TlsClientAuth`・`AnyAuth_ClientSecret` | 測る（`OTR-REQ-RFC6749-2.3-1`） |
| OTR-REQ-OAUTH21-2.4-2 | クライアントの assertion の `aud` は、RFC 10070 のとおりにする | `JwtAssertion.Create*` | — | 測らない（**使う側**が `aud` を渡す：`OTR-REQ-RFC10070-4-2`） |
| OTR-REQ-OAUTH21-2.3.4-1 | mix-up を防ぐ。要求ごとに送った issuer を覚え、認可応答がその issuer から来たかを確かめ（RFC 9207）、違えば止める。トークン要求も同じ issuer に送る（7.15） | — | — | 測らない（**使う側**。部品は認可応答を受けない：`OTR-REQ-RFC9207-2.4-1`・`OTR-REQ-FAPI2-SP-5.3.3.2-5`） |
| OTR-REQ-OAUTH21-2.3.3-1 | CSRF を防ぐ。PKCE を使えない認可サーバなら、利用者のエージェントに結び付けた 1 回限りの `state` を使う | — | — | 測らない（**使う側**：`OTR-REQ-RFC6749-10.12-1`） |
| OTR-REQ-OAUTH21-1.5-1 | OAuth の URL に `http` を使わない。`https` では、TLS の証明書を確かめる | 各要求・取得の口 | `OAuth2AndOIDCClientHttpClientTests.RequiresHttps`・`AllowsHttpsAndLoopback` | 一部（部品から送る・取る口は `https` だけ（ループバックの `http` は通す。#806・#811）。証明書の確かめは .NET の既定：`OTR-REQ-FAPI2-SP-5.2.1-5`） |
| OTR-REQ-OAUTH21-1.4-1 | アクセス トークンの値は、token68 の文法（HTTP 11.2）に従う（10 節。Bearer と DPoP で使えるように） | `AuthenticationHeader.GetAccessToken` | `AuthenticationHeaderTests.GetAccessToken_False` | 一部（値を作るのは認可サーバ。受ける部品は、空白を含む値・空の値を断るが、token68 の文字の範囲までは確かめない） |
| OTR-REQ-OAUTH21-4.3-1 | 公開クライアントのリフレッシュ トークンは、送信者に縛るか、1 回限りにする（10 節・4.3） | `TokenRequestWithDPoPAsync`（`grant_type` を問わない） | — | 測らない（認可サーバの MUST。クライアントは、DPoP で縛るなら DPoP の版で更新を送れる。1 回限りなら、返った新しい値に差し替える：`OTR-REQ-OAUTH21-4.3.2-1`） |
| OTR-REQ-OAUTH21-2.4.1-1 | 認可サーバは、要求の本文のクライアントの資格情報（`client_id`・`client_secret`）を受ける（10 節） | `SetClientAuthentication`（`client_secret_post`） | — | 測らない（認可サーバの MUST。部品のクライアントは、`client_secret_post` で本文に入れて送れる） |
| OTR-REQ-OAUTH21-5.1.1-1 | 資源サーバは、`Authorization` ヘッダの Bearer を扱う | `AuthenticationHeader.GetAccessToken` | `AuthenticationHeaderTests.GetAccessToken` | 測る（`OTR-REQ-FAPI2-SP-5.3.4-1`） |

### 9.3 認可サーバを助ける関数（参考）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-OAUTH21-4.1.1-3 | 認可サーバは PKCE を強制し、`plain` を受けない | `OAuth2AndOIDCSpec.VerifyPkce` | `IdPSideTests.VerifyPkce` | 一部（`allowPlain` を受ける版は、`false` で `plain` を断る。**設定を読む版は、`RequirePkceS256` が無ければ `plain` も受ける**（RFC 7636 の既定に合わせた 3.x の振る舞い）。OAuth 2.1・FAPI に合わせるには `RequirePkceS256` を `true` にする。PKCE の強制は使う側） |

### 9.4 集計（2027-01-02）

| 節 | 要求 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| 廃止したもの | 5 | 2 | 0 | 0 | 0 | 0 | 3 |
| MUST に変わったもの | 15 | 2 | 2 | 0 | 0 | 0 | 11 |
| 認可サーバを助ける関数 | 1 | 0 | 1 | 0 | 0 | 0 | 0 |

- 不適合は無い。**OAuth 2.1 は、RFC 6749 の口を絞る改訂**で、部品は RFC 6749 の口（PKCE を使わない認可コード・ROPC）を残している。どれを使うかは使う側が選ぶ
- ROPC の口は、RFC 9700 2.4 でも使わないとされているので、4.0 で外す（#892）。PKCE を使わない認可コードの版と、`RequirePkceS256` の既定は、OAuth 2.1 が RFC になってから扱いを決める

---

## 10. SAML 2.0 の適合の要件（Conformance Requirements）

原典：OASIS の Conformance Requirements for the OASIS Security Assertion Markup Language (SAML) V2.0（saml-conformance-2.0-os。2005-03-15）<https://docs.oasis-open.org/security/saml/v2.0/saml-conformance-2.0-os.pdf>。
ID の `<仕様>` は `SAML-CONF`。#872 で足した（元の行は `ANALYSIS.practice.md` の `PRC-SAML-CONF`）。

**部品の立ち位置**：適合の要件は、**実装の型（operational mode。IdP・IdP Lite・SP・SP Lite・ECP など）ごとに、持つべき機能の組**を決める（3 節の表）。
部品は、Web Browser SSO の HTTP-Redirect と HTTP-POST の Binding だけを持つ（1 節の「部品が持つもの」）。**SP Lite・IdP Lite でも求められる Artifact・SOAP・ECP・Single Logout を持たないので、部品はどの型にも当たらない。**
型として適合させるのは、部品を使って IdP・SP を組む側（汎用認証サイト・利用者のアプリ）である。そのため、部品が持たない機能の行は「測らない（部品が持たない機能）」にする。
**範囲の外**：3.2 の Table 3（IdP・SP を広げた型：Identity Provider proxy・Name identifier mapping）と Table 4（SAML の機関と要求者：属性・認可の照会、SOAP・URI の Binding）は、行にしない。部品は proxy・照会・SOAP を持たない（1 節の「持たないもの」）。
**4 節（署名と暗号の alg）は、2005 年の版で SHA-1 を必須にしている。** 部品の既定は SHA-256 以上（#822）で、違いと理由を行に書く。

### 10.1 機能の表（3.2 の Table 2。IdP・SP の列）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-SAML-CONF-3.2-1 | Web SSO の `<AuthnRequest>` を HTTP-Redirect で扱う（IdP・IdP Lite・SP・SP Lite の MUST） | `SAML2Client.CreateRedirectRequest`・`SAML2Bindings.VerifyRedirect` | 1.2・1.3 節の行のテスト | 測る（1.2・1.3 節の行が測る。POST の要求（`CreatePostRequest2`）も持つ） |
| OTR-REQ-SAML-CONF-3.2-2 | Web SSO の `<Response>` を HTTP-POST で扱う（同上） | `SAML2Client.VerifyResponseWithReason`・`CreatePostResponse` | 1.1・1.4 節の行のテスト | 測る（1.1・1.4 節の行が測る） |
| OTR-REQ-SAML-CONF-3.2-3 | Web SSO の `<Response>` を HTTP-Artifact で扱い、Artifact Resolution を SOAP で扱う（同上） | — | — | 測らない（部品が持たない機能。1 節の「持たないもの」） |
| OTR-REQ-SAML-CONF-3.2-4 | Enhanced Client/Proxy SSO（PAOS）を扱う（同上と ECP の MUST） | — | — | 測らない（部品が持たない機能） |
| OTR-REQ-SAML-CONF-3.2-5 | Name Identifier の管理を、HTTP-Redirect と SOAP で扱う（IdP・SP の MUST。SP の SOAP は OPTIONAL。Lite は MUST NOT） | — | — | 測らない（部品が持たない機能） |
| OTR-REQ-SAML-CONF-3.2-6 | Single Logout を、IdP 発・SP 発とも HTTP-Redirect で扱う（IdP・IdP Lite・SP・SP Lite の MUST。SOAP は IdP・SP の MUST） | — | — | 測らない（部品が持たない機能。MPAS の移行の範囲で保留している） |
| OTR-REQ-SAML-CONF-3.2-7 | Identity Provider Discovery（Cookie）を扱う（IdP・IdP Lite の MUST。SP は OPTIONAL） | — | — | 測らない（部品が持たない機能） |

### 10.2 識別子・暗号化した要素・SOAP の守り方（3.3〜3.5）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-SAML-CONF-3.3-1 | Core 8.2 の属性の名前の形式と、8.3 の Name ID の形式の定数を、すべて作れる・読める | `SAML2Bindings.CreateAssertion`（`SAML2Enum.NameIDFormat`）・`SAML2Attributes`・応答の検証 | — | 一部（**作る側の Name ID は、列挙の 4 つ（`unspecified`・`emailAddress`・`persistent`・`transient`）だけ**で、`X509SubjectName`・`WindowsDomainQualifiedName`・`kerberos`・`entity` は作れない。属性の `NameFormat` は呼び出し側が文字列で渡す。読む側は形式を問わずに値を返す） |
| OTR-REQ-SAML-CONF-3.3-2 | `persistent`（Core 8.3.7）と `transient`（8.3.8）の、作る側の処理の規則を満たす | — | — | 測らない（**使う側**。値を作るのは呼び出し側（IdP）で、部品は受けた値を書く） |
| OTR-REQ-SAML-CONF-3.4-1 | `EncryptedID`・`EncryptedAssertion`・`EncryptedAttribute` を、暗号化しない要素と同じ場面で扱える | — | — | 測らない（部品が持たない機能。1 節の「持たないもの」） |
| OTR-REQ-SAML-CONF-3.5-1 | SOAP・URI の Binding で、認証の型（認証なし・Basic・TLS のサーバ認証・相互認証）を持つ | — | — | 測らない（部品は SOAP・URI の Binding を持たない） |

### 10.3 署名と暗号の alg（4 節・5 節）

| ID | 要求 | 部品 | テスト | 判定 |
|---|---|---|---|---|
| OTR-REQ-SAML-CONF-4.1-1 | ダイジェストの SHA-1 と、署名の RSAwithSHA1（`rsa-sha1`）を実装する | `SAML2Bindings.VerifyRedirect`・`VerifyPost`・`SAML2Client` の検証（`sigAlgs`） | `SAML2BindingsTests.Post_Sha1Signature_DefaultRejected`・`Redirect_SigAlgByHash`・`SAML2ClientTests.VerifyResponse_Post_Sha1Signature` | 一部（**実装はあるが、既定では受けない**。`sigAlgs` に `SAML2Const.RSAwithSHA1` を渡したときだけ受ける（ダイジェストも同じ方式のハッシュだけ）。作る側は SHA-256 以上を既定にする。SHA-1 は衝突が実証され、NIST SP 800-131A Rev. 2 は署名の生成に使わないとする。#822・#604・#643） |
| OTR-REQ-SAML-CONF-4.1-2 | MAC の HMAC-SHA1 を実装する | — | — | 測らない（部品は MAC の XML 署名を作らない・受けない。SAML の署名の鍵は公開鍵で、相手と秘密を共有しない） |
| OTR-REQ-SAML-CONF-4.1-3 | 正規化の Canonical XML（コメントを除く。包含的な C14N）を実装する | `SignedXml2`（.NET の `SignedXml`） | — | 一部（**作る署名は Exclusive C14N**（SAML Core 5.4.3 の勧め。#763）。受ける署名の正規化は .NET の `SignedXml` が読む。部品のテストは Exclusive C14N の署名だけ。メタデータの署名（`SAML2Metadata.ParseSigned`）は Exclusive C14N だけを受ける：#801） |
| OTR-REQ-SAML-CONF-4.1-4 | 変換の Enveloped Signature を実装する | `SignedXml2.Create` | `SignedXml2Tests.CreateAndVerify` | 測る（作る署名の参照の変換は、enveloped と Exclusive C14N。受ける側の変換は .NET の `SignedXml` が限る：`OTR-REQ-SAML-CORE-5.4.4-1`） |
| OTR-REQ-SAML-CONF-4.2-1 | 暗号化の TRIPLE DES・AES-128・AES-256 と、鍵の運びの RSA-v1.5・RSA-OAEP を実装する | — | — | 測らない（部品は XML の暗号化を持たない。3.4-1 と同じ） |
| OTR-REQ-SAML-CONF-5-1 | SSL 3.0・TLS 1.0 では、サーバは X.509 v3 の証明書で認証し、クライアントは証明書で相手を確かめる。`TLS_RSA_WITH_3DES_EDE_CBC_SHA` を実装する | — | — | 測らない（配備と .NET の TLS による。SSL 3.0・TLS 1.0 と 3DES は、今は使わないとされている：RFC 8996・RFC 7568・BCP 195） |

### 10.4 集計（2027-01-02）

| 節 | 要求 | 測る | 一部 | 要確認 | 無い | 不適合 | 測らない |
|---|---:|---:|---:|---:|---:|---:|---:|
| 機能の表 | 7 | 2 | 0 | 0 | 0 | 0 | 5 |
| 識別子・暗号化した要素・SOAP | 4 | 0 | 1 | 0 | 0 | 0 | 3 |
| 署名と暗号の alg | 6 | 1 | 2 | 0 | 0 | 0 | 3 |

- 不適合は無い。**部品は適合の要件のどの型にも当たらない**（Web SSO の HTTP-Redirect・HTTP-POST だけを持つ）。型として適合させるのは、部品を使って IdP・SP を組む側である
- **SHA-1 を既定で受けないのは、2005 年の適合の要件と違う**。実装はあり、相手が SHA-1 しか使えないときは `sigAlgs` で受けられる。既定を戻すことはしない（#822）
- Name ID の形式の列挙に 4 つを足すか（`X509SubjectName` など）は、この Issue では扱わない（足すなら、IdP の側の部品のエンハンスにする）
