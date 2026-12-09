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
// Shippers の 1 件の追加・更新・削除（#573）。App_Blazor の Pages/ShipperEdit.razor と同じ
//   リソース サーバ（ShippersController）から 1 行の表（DTTables）を受け、その行を入力欄にバインドし、
//   行の状態（Added・Modified・Deleted）を付けて送り返す。
//     取得 : POST api/shippers/Select ← { "shipperID": n }（新規は null＝行の無い表。列の定義だけ）
//     追加 : POST api/shippers/Insert ← { "shippers": "<Added の 1 行>" }
//     更新 : POST api/shippers/Update ← { "shippers": "<Modified の 1 行。変更前の値（ocels）付き>" }
//     削除 : POST api/shippers/Delete ← { "shippers": "<Deleted の 1 行>" }
//   **変更前の値は画面に出さないが、送り返して、リソース サーバの楽観排他（WHERE）に使う。**
// ---------------------------------------------------------------

import { useEffect, useState } from "react";
import { DTRowState, DTTableBinder, DTTables, type DTRowBinder } from "opentouryo-frontend-dto";
import CellInput from "../CellInput";
import { useBinder } from "../binding";
import { ShippersUrl } from "../constants";
import { post, postForTables } from "../dtoApi";
import { navigate, onLinkClick } from "../router";

/** 入力する列（ShipperID は IDENTITY なので入力しない） */
const EDIT_COLUMNS = ["CompanyName", "Phone"];

/** @param id ShipperID（新規なら null） */
export default function ShipperEdit({ id }: { id: number | null }) {
  const isNew = id === null;

  const [binder, setBinder] = useState<DTTableBinder | null>(null);
  const [row, setRow] = useState<DTRowBinder | null>(null);
  const [message, setMessage] = useState<{ text: string; isError: boolean } | null>(null);
  const [busy, setBusy] = useState(true); // 開いたらすぐ取得する

  useBinder(binder);

  const showInfo = (text: string) => setMessage({ text, isError: false });
  const showError = (text: string) => setMessage({ text, isError: true });

  /** 通信を伴う処理を、ボタンを止めて走らせる。成功したか返す */
  const run = async (action: () => Promise<void>): Promise<boolean> => {
    setBusy(true);
    try {
      await action();
      return true;
    } catch (e) {
      // 業務エラー（DtoApiError。他者が先に更新した・入力が足りないなど）のほか、
      // リソース サーバが動いていないときもここに来る
      showError(e instanceof Error ? e.message : String(e));
      return false;
    } finally {
      setBusy(false);
    }
  };

  // 開いたら取得する（App が key={path} で作り直すので、id ごとに 1 回）
  useEffect(() => {
    void (async () => {
      try {
        // 新規でも取得する：列の名前と型を、リソース サーバ（DB）から受けるため
        const dtts = await postForTables(ShippersUrl + "Select", { shipperID: id }, "shippers");
        const b = new DTTableBinder(dtts.get(0));
        setBinder(b);
        setRow(id === null ? b.addRow() : b.rows[0]);
      } catch (e) {
        showError(e instanceof Error ? e.message : String(e));
      } finally {
        setBusy(false);
      }
    })();
  }, [id]);

  /** 保存する（新規は追加、既存は更新） */
  const onSave = async () => {
    if (binder!.hasErrors) {
      showError("入力に誤りがあります。");
      return;
    }
    if (row!.rowState === DTRowState.Unchanged) {
      showInfo("変更がありません。");
      return;
    }

    const ok = await run(async () => {
      await post(ShippersUrl + (isNew ? "Insert" : "Update"), { shippers: DTTables.tableToJson(binder!.table) });
    });
    if (ok) navigate("/shippers");
  };

  /**
   * 削除する
   * **編集していても、取得時の値で削除する。**
   *   DTTableBinder.deleteRow は、変更を取り消してから Deleted にする（画面では、削除は変更を捨てる）。
   */
  const onDelete = async () => {
    const b = binder!;
    b.deleteRow(row!);

    const ok = await run(async () => {
      await post(ShippersUrl + "Delete", { shippers: DTTables.tableToJson(b.table) });
    });

    if (ok) {
      navigate("/shippers");
    } else {
      // 失敗したら、削除を取り消して画面に戻す（編集は、削除のときに取り消されている）
      b.rejectChanges();
      setRow(b.rows[0]);
    }
  };

  return (
    <>
      <h1>{isNew ? "Shipper の新規" : "Shipper の編集"}</h1>

      {message && (
        <div className={"alert " + (message.isError ? "alert-danger" : "alert-info")} style={{ whiteSpace: "pre-wrap" }}>
          {message.text}
        </div>
      )}

      {row && (
        <>
          <div className="mb-2" style={{ maxWidth: "32rem" }}>
            <label className="form-label">ShipperID</label>
            <input className="form-control" value={isNew ? "（DB が採番する）" : row.get("ShipperID")} readOnly />
          </div>

          {EDIT_COLUMNS.map((name) => {
            const error = row.getError(name);
            return (
              <div className="mb-2" style={{ maxWidth: "32rem" }} key={name}>
                <label className="form-label" htmlFor={"input-" + name}>
                  {name}
                </label>
                <CellInput
                  id={"input-" + name}
                  className={
                    "form-control" + (row.isModified(name) ? " border-warning" : "") + (error ? " is-invalid" : "")
                  }
                  value={row.get(name)}
                  onCommit={(text) => row.set(name, text)}
                  title={error ?? undefined}
                />
              </div>
            );
          })}

          <div className="mb-2 d-flex gap-1">
            {/* ボタンを押すと、クリックの前に入力欄の blur が起き、入力が行に入る（CellInput） */}
            <button type="button" className="btn btn-success" onClick={() => void onSave()} disabled={busy}>
              保存
            </button>
            {!isNew && (
              <button type="button" className="btn btn-danger" onClick={() => void onDelete()} disabled={busy}>
                削除
              </button>
            )}
            <a className="btn btn-secondary" href="/shippers" onClick={onLinkClick}>
              一覧へ戻る
            </a>
          </div>
        </>
      )}
    </>
  );
}
