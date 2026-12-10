// Apache License
//
// Licensed under the Apache License, Version 2.0 (the "License");
// you may not use this file except in compliance with the License.
// You may obtain a copy of the License at
//
// http://www.apache.org/licenses/LICENSE-2.0
//
// Unless required by applicable law or agreed to in writing, software
// distributed under the License is distributed on an "AS IS" BASIS,
// WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
// See the License for the specific language governing permissions and
// limitations under the License.

// ---------------------------------------------------------------
// App_Flutter（#573）。汎用 DTO（DTTables）を表にバインドする Flutter Web のサンプル。README.md
//
// 画面は App_Blazor・App_React と同じ。URL は #/products のように、# の後ろで画面を選ぶ（Flutter Web の既定）。
// ---------------------------------------------------------------

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/semantics.dart';

import 'dto_api.dart';
import 'pages.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();

  // **アクセシビリティの情報（Semantics）を、初めから出す。**
  //   Flutter Web は画面を canvas に描くので、そのままではボタンや入力欄が HTML に現れない。
  //   出しておくと、スクリーン リーダーで読め、E2E（Playwright）も部品を探せる（README.md 4 節）。
  if (kIsWeb) {
    SemanticsBinding.instance.ensureSemantics();
  }

  runApp(App(api: DtoApi()));
}

/// 左のメニュー（パス・表示）
const List<(String, String)> _menu = [
  ('/', 'Home'),
  ('/suppliers', 'Suppliers'),
  ('/shippers', 'Shippers'),
  ('/products', 'Products'),
];

/// アプリ
class App extends StatelessWidget {
  /// [api] リソース サーバの呼び出し（テストでは通信を差し替える）
  const App({super.key, required this.api, this.initialRoute = '/'});

  final DtoApi api;
  final String initialRoute;

  @override
  Widget build(BuildContext context) {
    return MaterialApp(
      title: 'App_Flutter',
      theme: ThemeData(colorSchemeSeed: Colors.indigo),
      initialRoute: initialRoute,
      onGenerateRoute: (settings) {
        final path = settings.name ?? '/';
        return PageRouteBuilder<void>(
          settings: settings,
          pageBuilder: (context, _, _) => _Shell(path: path, child: _page(path)),
        );
      },
    );
  }

  /// パスで画面を選ぶ
  Widget _page(String path) {
    switch (path) {
      case '/':
        return const HomePage();
      case '/suppliers':
        return SuppliersPage(api: api);
      case '/shippers':
        return ShippersPage(api: api);
      case '/products':
        return ProductsPage(api: api);
      case '/shippers/new':
        return ShipperEditPage(api: api, id: null);
    }
    final m = RegExp(r'^/shippers/(\d+)$').firstMatch(path);
    if (m != null) {
      return ShipperEditPage(api: api, id: int.parse(m.group(1)!));
    }
    return const Center(child: Text('ページがありません。'));
  }
}

/// 画面の枠（左のメニュー）
class _Shell extends StatelessWidget {
  const _Shell({required this.path, required this.child});

  final String path;
  final Widget child;

  @override
  Widget build(BuildContext context) {
    // 一覧の「Shippers」は、編集の画面（/shippers/...）でも選んだ状態にする
    final selected = _menu.indexWhere((m) => m.$1 == '/' ? path == '/' : path == m.$1 || path.startsWith('${m.$1}/'));

    return Scaffold(
      body: Row(children: [
        NavigationRail(
          extended: true,
          minExtendedWidth: 180,
          backgroundColor: Colors.indigo.shade900,
          leading: const Padding(
            padding: EdgeInsets.all(8),
            child: Text('App_Flutter', style: TextStyle(color: Colors.white, fontSize: 18)),
          ),
          selectedIndex: selected < 0 ? null : selected,
          unselectedLabelTextStyle: const TextStyle(color: Colors.white70),
          selectedLabelTextStyle: const TextStyle(color: Colors.white, fontWeight: FontWeight.bold),
          onDestinationSelected: (i) => Navigator.pushReplacementNamed(context, _menu[i].$1),
          destinations: [
            for (final m in _menu)
              NavigationRailDestination(icon: const SizedBox.shrink(), label: Text(m.$2)),
          ],
        ),
        Expanded(child: child),
      ]),
    );
  }
}
