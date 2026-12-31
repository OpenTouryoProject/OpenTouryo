# Wycheproof の JOSE のテスト ベクタ（写し）

`WycheproofJoseTests.cs`（同じフォルダの 1 つ上）が読む、[Project Wycheproof](https://github.com/C2SP/wycheproof) の JOSE のテスト ベクタの写しです（#880）。

| 項目 | 値 |
|---|---|
| 取った場所 | `C2SP/wycheproof` の `testvectors_v1/` |
| 版（コミット） | `cb2308fa39a7451e03405ef4796d62dc9924d82d`（2026-12-14。2026-12-31 に取った） |
| ファイル | `json_web_signature_test.json`・`json_web_encryption_test.json`・`json_web_key_test.json`・`json_web_crypto_test.json` |
| ライセンス | Apache License 2.0（[`LICENSE`](LICENSE) は向こうの写し。向こうに NOTICE は無い） |

- **ファイルは書き換えない**（向こうのものと同じバイト列にしておく。テストの根拠がずれないように）
- 暗号そのもののファイル（RSA・ECDSA・HMAC・AES-GCM など）は写していない（部品は暗号そのものを .NET に任せる。#880 で決めた）

## 取り直すとき

1. 新しい版のコミットを決め、4 つのファイルと `LICENSE` を、そのコミットの `testvectors_v1/` から取り直す
2. 上の表の版を書き換える
3. `WycheproofJoseTests` を回す。`Coverage` の件数と、`KnownDeviations`（ベクタと部品の振る舞いが違う件）を数え直す。
   新しく落ちた件が、断るべき入力を受けるものなら、**テストにも Issue にも書かず、まず人に報告する**（`AGENTS.md`「セキュリティの指摘は、公開される前に確認を取る」）
