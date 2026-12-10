# 汎用 DTO の Dart 版（Flutter 向け。opentouryo_frontend_dto）

**リソース サーバが返す汎用 DTO（`DTTables`）の JSON を、Flutter（Web など）の画面で受け、表で編集して送り返すためのライブラリ**（#573）。
**リソース サーバ側とフロントエンド側の使い方の全体は [`JS/README.md`](../../README.md)**（汎用 DTO の受け渡し）。
TypeScript 版（[`JS/Libraries/TS`](../TS/README.md)）と同じ振る舞いにしてある（C# 版 [`JS/Libraries/CS`](../CS/README.md) とも同じ）。

| フォルダ | 中身 |
|---|---|
| `lib` | ライブラリ。DTO の本体（`DTTables`・`DTTable`・`DTRow`・`DTColumn`）と、表へのバインドの補助（`DTTableBinder`・`DTRowBinder`） |
| `test` | `package:test` のテスト。JSON の見本は TypeScript 版の `tests/fixtures` を読む |

## 1. 作り

TypeScript 版の README の 1 節と同じ。Dart 版で違うのは次だけ。

- **Flutter に依存しない**（純粋な Dart のパッケージ）。変わったことを知らせる口は `addListener`・`removeListener`・`version`
  （Flutter の `Listenable` と同じ形。Flutter では `ChangeNotifier` で包む。`App_Flutter` の `BinderNotifier`）
- 列の型・行の状態は `enum`（`DTType.int32`・`DTRowState.modified` など）。JSON の上の値は `wire`・`value`（C# と同じ）
- 行の状態ごとの行数は `countRows({DTRowState.added, DTRowState.modified})` のように、集合で渡す
- **セルは JSON の形（文字列）のまま持つ。** Flutter Web では `int` が JavaScript の数になり、2^53 を超える値を丸める

## 2. テスト

**`1_BuildAll.ps1`・`2_RunAllTests.ps1` の対象外である**（`JS` フォルダはスクリプトの外）。Dart の SDK（Flutter に含まれる。3.11 で確かめた）が要る。

```powershell
cd root\programs\JS\Libraries\Dart
dart pub get
dart analyze
dart test
```

- **JSON の見本（`JS/Libraries/TS/tests/fixtures`）を、C# 版・TypeScript 版のテストと共有する**（`test/interop_test.dart`）。
  見本の作り方と、形を変えたときの手順は TypeScript 版の README の 3 節

## 3. 使い方（Flutter）

`pubspec.yaml` に、パスで足す。

```yaml
dependencies:
  opentouryo_frontend_dto:
    path: ../../Libraries/Dart
```

```dart
import 'package:opentouryo_frontend_dto/opentouryo_frontend_dto.dart';

// 受ける：リソース サーバの JSON（DTTables.DTTablesToJson の結果）
final binder = DTTableBinder(DTTables.fromJson(json).get('Products'));

// 読む・書く（セルは文字列。読めない入力は行に入れず、getError で返す）
binder.rows[0].get('UnitPrice');
binder.rows[0].set('UnitPrice', '18.5');

// 送り返す：誤りが無いことを確かめてから
//   if (binder.hasErrors) { ... }
//   final body = DTTables.tableToJson(binder.table);
//   更新が済んだら binder.acceptChanges()（採番された値が要るなら、読み込み直す）
```

- **入力は、打つたびではなく、欄を離れたとき（または Enter）に `set` する**（理由は TypeScript 版の README の 4 節）
- **リソース サーバは `DTTable.FromDataTable(dt, keepOriginal: true)` で作ること。** 偽だと変更前の値を持たず、楽観排他が組めない（#567）
