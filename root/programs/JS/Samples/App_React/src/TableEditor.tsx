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
// 表編集（#573）。Suppliers・Products の画面が使う
//
// リソース サーバから汎用 DTO（DTTables）の JSON を受け、表にバインドして編集し、まとめて送り返す。
//   一覧 : POST 〈selectUrl〉 → { 〈property〉: "<DTTables の JSON>" }
//   更新 : POST 〈updateUrl〉 ← { 〈property〉: "<編集する表だけの DTTables の JSON>" }
//          → { "insertCount", "updateCount", "deleteCount" }
//
// **画面に出すのは削除されていない行だけ。** 削除した行と変更前の値は DTTable に持ち、送り返す
// （DTTableBinder。JS/Libraries/TS/README.md）。リソース サーバは行の状態で INSERT・UPDATE・DELETE を振り分ける。
// ---------------------------------------------------------------

import { useState, type ReactNode } from "react";
import {
  DTRowState,
  DTTableBinder,
  DTTables,
  DTType,
  type DTRowBinder,
} from "opentouryo-frontend-dto";
import CellInput from "./CellInput";
import { rowKey, useBinder } from "./binding";
import { post, postForTables } from "./dtoApi";

/** 選択肢（値・表示） */
export type Choice = [value: string, label: string];

interface TableEditorProps {
  /** 見出し */
  title: string;
  /** 見出しの下の説明 */
  description?: ReactNode;
  /** 一覧の URL */
  selectUrl: string;
  /** 一括更新の URL */
  updateUrl: string;
  /** 応答・要求の、表の JSON を持つプロパティ（camelCase） */
  property: string;
  /** 編集する表の名前 */
  tableName: string;
  /** 主キー（IDENTITY）の列。入力させず、追加した行は空のまま送る（DB が採番する） */
  keyColumn: string;
  /** 外部キーの列の選択肢を、受けた表の集まりから作る（列名 → 選択肢）。**選択肢の表は送り返さない** */
  makeChoices?: (dtts: DTTables) => Record<string, Choice[]>;
  /** 行を追加したときの初期値 */
  initRow?: (row: DTRowBinder) => void;
}

const CHANGED = DTRowState.Added | DTRowState.Modified | DTRowState.Deleted;

/** 表編集 */
export default function TableEditor(props: TableEditorProps) {
  const { title, description, selectUrl, updateUrl, property, tableName, keyColumn, makeChoices, initRow } = props;

  const [binder, setBinder] = useState<DTTableBinder | null>(null);
  const [choices, setChoices] = useState<Record<string, Choice[]>>({});
  const [message, setMessage] = useState<{ text: string; isError: boolean } | null>(null);
  const [busy, setBusy] = useState(false);

  // 値が変わったら描き直す
  useBinder(binder);

  const showInfo = (text: string) => setMessage({ text, isError: false });
  const showError = (text: string) => setMessage({ text, isError: true });

  /** 通信を伴う処理を、ボタンを止めて走らせる */
  const run = async (action: () => Promise<void>) => {
    setBusy(true);
    try {
      await action();
    } catch (e) {
      // 業務エラー（DtoApiError）のほか、リソース サーバが起動していない・証明書を信頼していないときも、
      // ここに来る（理由は DevTools の Console に出る）。
      showError(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };

  /** 一覧（と選択肢）を読み込む。読み込んだ行数を返す */
  const load = async (): Promise<number> => {
    const dtts = await postForTables(selectUrl, undefined, property);
    const b = new DTTableBinder(dtts.get(tableName));
    setBinder(b);
    setChoices(makeChoices ? makeChoices(dtts) : {});
    return b.rows.length;
  };

  const onLoad = () =>
    run(async () => {
      showInfo((await load()) + " 行を読み込みました。");
    });

  const onAddRow = () => {
    const row = binder!.addRow();
    initRow?.(row);
  };

  const onReject = () => {
    binder!.rejectChanges();
    showInfo("変更を取り消しました。");
  };

  const onUpdate = () => {
    const b = binder!;
    if (b.hasErrors) {
      showError("入力に誤りがあります（赤い枠の欄。マウスを当てると理由が出る）。");
      return;
    }
    if (b.countRows(CHANGED) === 0) {
      showInfo("変更がありません。");
      return;
    }

    return run(async () => {
      // 業務エラーは DtoApiError になり、run が出す。編集はそのまま残る（直して送り直せる）。
      // 送るのは編集する表だけ（選択肢の表は送らない）
      const root = await post(updateUrl, { [property]: DTTables.tableToJson(b.table) });
      const result =
        "追加 " + root.insertCount + " 行・変更 " + root.updateCount + " 行・削除 " + root.deleteCount + " 行を更新しました。";

      // **acceptChanges ではなく、読み込み直す。** 追加した行の主キーは DB が採番しており、手元には無い。
      await load();
      showInfo(result);
    });
  };

  return (
    <>
      <h1>{title}</h1>
      {description}

      <div className="mb-2 d-flex gap-1">
        <button type="button" className="btn btn-primary" onClick={onLoad} disabled={busy}>
          読み込む
        </button>
        <button type="button" className="btn btn-secondary" onClick={onAddRow} disabled={!binder || busy}>
          行を追加
        </button>
        <button type="button" className="btn btn-secondary" onClick={onReject} disabled={!binder || busy}>
          変更を取り消す
        </button>
        <button type="button" className="btn btn-success" onClick={onUpdate} disabled={!binder || busy}>
          更新する
        </button>
      </div>

      {binder && (
        <p className="small">
          追加 {binder.countRows(DTRowState.Added)} 行・変更 {binder.countRows(DTRowState.Modified)} 行・削除{" "}
          {binder.countRows(DTRowState.Deleted)} 行（削除した行は表に出さないが、更新で送る）
        </p>
      )}

      {message && (
        <div className={"alert " + (message.isError ? "alert-danger" : "alert-info")} style={{ whiteSpace: "pre-wrap" }}>
          {message.text}
        </div>
      )}

      {binder && (
        <div className="table-responsive">
          <table className="table table-sm table-bordered">
            <thead>
              <tr>
                <th></th>
                {binder.columns.map((col) => (
                  <th key={col.colName}>{col.colName}</th>
                ))}
              </tr>
            </thead>
            <tbody>
              {binder.rows.map((row) => (
                <tr key={rowKey(row)} className={row.rowState === DTRowState.Added ? "table-success" : ""}>
                  {/* 入力欄に幅を取られて、「削除」が 1 文字ずつ折り返さないように */}
                  <td className="text-nowrap">
                    <button
                      type="button"
                      className="btn btn-sm btn-outline-danger text-nowrap"
                      onClick={() => binder.deleteRow(row)}
                    >
                      削除
                    </button>
                  </td>
                  {binder.columns.map((col) => (
                    <Cell
                      key={col.colName}
                      row={row}
                      colName={col.colName}
                      colType={col.colType}
                      isKey={col.colName === keyColumn}
                      choices={choices[col.colName]}
                    />
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </>
  );
}

interface CellProps {
  row: DTRowBinder;
  colName: string;
  colType: DTType;
  isKey: boolean;
  choices?: Choice[];
}

/** セル（主キーは表示だけ、外部キーはドロップダウン、Boolean はチェックボックス、ほかは入力欄） */
function Cell({ row, colName, colType, isKey, choices }: CellProps) {
  const error = row.getError(colName);
  const cellClass = row.isModified(colName) ? "table-warning" : "";

  if (isKey) {
    // IDENTITY 列。追加した行は空のまま送り、DB が採番する
    return <td>{row.get(colName)}</td>;
  }

  if (choices) {
    // 外部キー：選択肢から選ぶ。値は ID（文字列）で行に入れる
    return (
      <td className={cellClass}>
        <select
          className="form-select form-select-sm"
          style={{ minWidth: "12em" }}
          value={row.get(colName)}
          onChange={(e) => row.set(colName, e.target.value)}
        >
          <option value="">（なし）</option>
          {choices.map(([value, label]) => (
            <option key={value} value={value}>
              {label}
            </option>
          ))}
        </select>
      </td>
    );
  }

  if (colType === DTType.Boolean) {
    return (
      <td className={cellClass + " text-center"}>
        <input
          type="checkbox"
          className="form-check-input"
          checked={row.get(colName).toLowerCase() === "true"}
          onChange={(e) => row.set(colName, e.target.checked ? "True" : "False")}
        />
      </td>
    );
  }

  return (
    <td className={cellClass}>
      <CellInput
        className={"form-control form-control-sm" + (error ? " is-invalid" : "")}
        value={row.get(colName)}
        onCommit={(text) => row.set(colName, text)}
        title={error ?? undefined}
      />
    </td>
  );
}

