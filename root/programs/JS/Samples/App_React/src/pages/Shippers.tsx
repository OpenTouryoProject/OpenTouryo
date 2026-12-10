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
// Shippers の一覧（#573）。App_Blazor の Pages/Shippers.razor と同じ
//   リソース サーバ（ASPNETWebService の ShippersController）から汎用 DTO（DTTables）の JSON を受け、一覧に出す。
//   行を選ぶと編集の画面（ShipperEdit）へ移る。
//     一覧 : POST api/shippers/SelectAll → { "shippers": "<DTTables の JSON>" }
// ---------------------------------------------------------------

import { useEffect, useState } from "react";
import { DTTableBinder } from "opentouryo-frontend-dto";
import { rowKey } from "../binding";
import { ShippersUrl } from "../constants";
import { postForTables } from "../dtoApi";
import { onLinkClick } from "../router";

/** 一覧を取得する */
async function fetchShippers(): Promise<DTTableBinder> {
  const dtts = await postForTables(ShippersUrl + "SelectAll", undefined, "shippers");
  return new DTTableBinder(dtts.get(0));
}

export default function Shippers() {
  const [binder, setBinder] = useState<DTTableBinder | null>(null);
  const [message, setMessage] = useState("");
  const [busy, setBusy] = useState(true); // 開いたらすぐ読み込む

  /** 一覧を読み込む（呼ぶ前に busy にしておく） */
  const fetchList = async () => {
    try {
      setBinder(await fetchShippers());
      setMessage("");
    } catch (e) {
      // 業務エラー（DtoApiError）のほか、リソース サーバが動いていないときもここに来る
      setMessage(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };

  // 開いたら読み込む
  useEffect(() => {
    let alive = true;
    fetchShippers()
      .then((b) => alive && setBinder(b))
      .catch((e: unknown) => alive && setMessage(e instanceof Error ? e.message : String(e)))
      .finally(() => alive && setBusy(false));
    return () => {
      alive = false;
    };
  }, []);

  const onReload = () => {
    setBusy(true);
    void fetchList();
  };

  return (
    <>
      <h1>Shippers の一覧</h1>

      <div className="mb-2 d-flex gap-1">
        <button type="button" className="btn btn-primary" onClick={onReload} disabled={busy}>
          読み込み直す
        </button>
        <a className="btn btn-secondary" href="/shippers/new" onClick={onLinkClick}>
          新規
        </a>
      </div>

      {message && (
        <div className="alert alert-danger" style={{ whiteSpace: "pre-wrap" }}>
          {message}
        </div>
      )}

      {binder && (
        <table className="table table-sm table-bordered">
          <thead>
            <tr>
              {binder.columns.map((col) => (
                <th key={col.colName}>{col.colName}</th>
              ))}
            </tr>
          </thead>
          <tbody>
            {binder.rows.map((row) => (
              <tr key={rowKey(row)}>
                {binder.columns.map((col) => (
                  <td key={col.colName}>
                    {col.colName === "ShipperID" ? (
                      <a href={"/shippers/" + row.get(col.colName)} onClick={onLinkClick}>
                        {row.get(col.colName)}
                      </a>
                    ) : (
                      row.get(col.colName)
                    )}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </>
  );
}
