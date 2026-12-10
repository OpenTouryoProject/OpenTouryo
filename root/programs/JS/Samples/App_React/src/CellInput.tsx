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
// セルの入力欄（#573）
//
// **打つたびではなく、欄を離れたとき（または Enter）に行へ入れる。**（Blazor の @bind と同じ）
//   打つたびに入れると、入れた値を揃えて見せ直すため、途中の入力が消える
//   （Double の「1.」は「1」に、Decimal の「10.50」は同じ値の「10.5」に戻り、続きを打てない）。
//   打っている間は、この部品の中に持つ。
// ---------------------------------------------------------------

import { useState, type InputHTMLAttributes } from "react";

interface CellInputProps extends Omit<InputHTMLAttributes<HTMLInputElement>, "value" | "onChange"> {
  /** 行の値（DTRowBinder.get） */
  value: string;
  /** 欄を離れたとき（または Enter）に、入力を渡す（DTRowBinder.set） */
  onCommit: (text: string) => void;
}

/** セルの入力欄 */
export default function CellInput({ value, onCommit, onBlur, onKeyDown, ...rest }: CellInputProps) {
  const [text, setText] = useState(value);
  const [shown, setShown] = useState(value);

  // 行の値が外から変わったら（取り消し・読み込み直しなど）、入力欄も合わせる
  if (value !== shown) {
    setShown(value);
    setText(value);
  }

  const commit = () => {
    if (text !== value) {
      onCommit(text);
    }
  };

  return (
    <input
      {...rest}
      value={text}
      onChange={(e) => setText(e.target.value)}
      onBlur={(e) => {
        commit();
        onBlur?.(e);
      }}
      onKeyDown={(e) => {
        if (e.key === "Enter") commit();
        onKeyDown?.(e);
      }}
    />
  );
}
