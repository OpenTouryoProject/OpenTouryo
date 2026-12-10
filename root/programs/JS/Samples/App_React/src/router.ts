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
// 画面の切り替え（#573）
//   ルータのライブラリは使わない（画面が 5 つだけのサンプルで、依存を増やさない）。
//   URL のパスで画面を選び、リンクは history.pushState で移る（Vite の開発サーバは、どのパスにも index.html を返す）。
// ---------------------------------------------------------------

import { useSyncExternalStore, type MouseEvent } from "react";

const listeners = new Set<() => void>();

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  window.addEventListener("popstate", listener);
  return () => {
    listeners.delete(listener);
    window.removeEventListener("popstate", listener);
  };
}

/** 今のパス（変わったら描き直す） */
export function usePath(): string {
  return useSyncExternalStore(subscribe, () => window.location.pathname);
}

/** 画面を移る */
export function navigate(path: string): void {
  window.history.pushState(null, "", path);
  for (const listener of [...listeners]) listener();
}

/** <a> の onClick に付けて、ページを読み込み直さずに移る */
export function onLinkClick(e: MouseEvent<HTMLAnchorElement>): void {
  if (e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey) {
    return; // 新しいタブなどは、ブラウザに任せる（2 つのタブで楽観排他を確かめるとき）
  }
  e.preventDefault();
  navigate(e.currentTarget.getAttribute("href")!);
}
