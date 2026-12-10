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
// 画面の枠（左のメニューと、パスで選ぶ画面）（#573）。App_Blazor の Layout と同じ並び
// ---------------------------------------------------------------

import Products from "./pages/Products";
import ShipperEdit from "./pages/ShipperEdit";
import Shippers from "./pages/Shippers";
import Suppliers from "./pages/Suppliers";
import { onLinkClick, usePath } from "./router";

const MENU: [path: string, label: string][] = [
  ["/", "Home"],
  ["/suppliers", "Suppliers"],
  ["/shippers", "Shippers"],
  ["/products", "Products"],
];

function Home() {
  return (
    <>
      <h1>App_React</h1>
      <p>
        汎用 DTO（DTTables）を表にバインドする React のサンプル（#573）。
        リソース サーバ（CS/Samples4NetCore/Backend/ASPNETWebService）を起動してから使う（README.md）。
      </p>
      <ul>
        <li>
          <a href="/suppliers" onClick={onLinkClick}>Suppliers の表編集</a>
          ：一覧を DTTables で受け、行の追加・変更・削除をまとめて送り返す
        </li>
        <li>
          <a href="/shippers" onClick={onLinkClick}>Shippers の CRUD</a>
          ：1 件を DTTables（1 行の表）で受け、追加・更新・削除の状態を付けて送り返す
        </li>
        <li>
          <a href="/products" onClick={onLinkClick}>Products の表編集（選択肢付き）</a>
          ：SupplierID・CategoryID をドロップダウンで選ぶ。選択肢（Suppliers・Categories）は読むだけで、送り返さない
        </li>
      </ul>
    </>
  );
}

function NotFound() {
  return <p>ページがありません。</p>;
}

/** パスで画面を選ぶ */
function Page({ path }: { path: string }) {
  if (path === "/") return <Home />;
  if (path === "/suppliers") return <Suppliers />;
  if (path === "/shippers") return <Shippers />;
  if (path === "/products") return <Products />;
  if (path === "/shippers/new") return <ShipperEdit id={null} />;

  const m = /^\/shippers\/(\d+)$/.exec(path);
  if (m) return <ShipperEdit id={Number(m[1])} />;

  return <NotFound />;
}

export default function App() {
  const path = usePath();
  // 一覧の「Shippers」は、編集の画面（/shippers/...）でも選んだ状態にする
  const active = (menuPath: string) =>
    menuPath === "/" ? path === "/" : path === menuPath || path.startsWith(menuPath + "/");

  return (
    <div className="d-flex">
      <nav className="sidebar bg-dark p-2">
        <div className="text-white fs-5 px-2 mb-2">App_React</div>
        <ul className="nav nav-pills flex-column">
          {MENU.map(([p, label]) => (
            <li className="nav-item" key={p}>
              <a className={"nav-link text-white" + (active(p) ? " active" : "")} href={p} onClick={onLinkClick}>
                {label}
              </a>
            </li>
          ))}
        </ul>
      </nav>
      <main className="flex-grow-1 p-3" style={{ minWidth: 0 }}>
        {/* key で、パスが変わったら画面を作り直す（Shippers の別の行へ移ったときも） */}
        <Page key={path} path={path} />
      </main>
    </div>
  );
}
