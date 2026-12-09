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
// 画面で共有する部品（#573）
// ---------------------------------------------------------------

import 'package:flutter/material.dart';
import 'package:opentouryo_frontend_dto/opentouryo_frontend_dto.dart';

/// DTTableBinder を、Flutter の Listenable にする（ListenableBuilder で描き直す）
///
/// DTTableBinder は Flutter に依存しないので、Listenable そのものではない（同じ形の addListener を持つ）。
class BinderNotifier extends ChangeNotifier {
  BinderNotifier(this.binder) {
    binder.addListener(notifyListeners);
  }

  final DTTableBinder binder;

  @override
  void dispose() {
    binder.removeListener(notifyListeners);
    super.dispose();
  }
}

/// セルの入力欄
///
/// **打つたびではなく、欄を離れたとき（または Enter）に行へ入れる。**（Blazor の @bind・App_React の CellInput と同じ）
///   打つたびに入れると、入れた値を揃えて見せ直すため、途中の入力が消える
///   （Decimal の「10.50」は同じ値の「10.5」に戻り、続きを打てない）。打っている間は、この部品の中に持つ。
///
/// [id] は Semantics の identifier（Web では HTML の属性になる。E2E が欄を探すのに使う）。
class CellField extends StatefulWidget {
  const CellField({
    super.key,
    required this.value,
    required this.onCommit,
    required this.id,
    this.error,
    this.modified = false,
    this.label,
  });

  /// 行の値（DTRowBinder.get）
  final String value;

  /// 欄を離れたとき（または Enter）に、入力を渡す（DTRowBinder.set）
  final ValueChanged<String> onCommit;

  /// Semantics の identifier
  final String id;

  /// 入力の誤り（赤い枠。理由はマウスを当てると出る）
  final String? error;

  /// 変更した欄か（黄色の背景）
  final bool modified;

  /// ラベル（1 件の画面）
  final String? label;

  @override
  State<CellField> createState() => _CellFieldState();
}

class _CellFieldState extends State<CellField> {
  late final TextEditingController _controller = TextEditingController(text: widget.value);
  late final FocusNode _focus = FocusNode()..addListener(_onFocusChange);

  @override
  void didUpdateWidget(CellField oldWidget) {
    super.didUpdateWidget(oldWidget);
    // 行の値が外から変わったら（取り消し・読み込み直しなど）、入力欄も合わせる
    if (widget.value != oldWidget.value && widget.value != _controller.text) {
      _controller.text = widget.value;
    }
  }

  void _onFocusChange() {
    if (!_focus.hasFocus) _commit();
  }

  void _commit() {
    if (_controller.text != widget.value) {
      widget.onCommit(_controller.text);
    }
  }

  @override
  void dispose() {
    _focus.dispose();
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final field = TextField(
      controller: _controller,
      focusNode: _focus,
      onSubmitted: (_) => _commit(),
      decoration: InputDecoration(
        isDense: true,
        labelText: widget.label,
        border: const OutlineInputBorder(),
        filled: widget.modified,
        fillColor: Colors.yellow.shade100,
        // 誤りは赤い枠にし、理由は Tooltip で出す（表の中に文言を出すと、行の高さが変わる）
        enabledBorder: widget.error != null
            ? const OutlineInputBorder(borderSide: BorderSide(color: Colors.red, width: 2))
            : null,
      ),
    );

    return Semantics(
      identifier: widget.id,
      child: widget.error != null ? Tooltip(message: widget.error!, child: field) : field,
    );
  }
}

/// 入力中の欄を離れさせ、入力を行に入れる（CellField）
///
/// ボタンを押しても、入力欄のフォーカスは外れないことがある。送る前に呼ぶ。
/// フォーカスの変更はマイクロタスクで反映されるので、それを待つ。
Future<void> commitEditing(BuildContext context) async {
  FocusScope.of(context).unfocus();
  await Future<void>.delayed(Duration.zero);
}

/// 案内・誤りの表示
class MessageBox extends StatelessWidget {
  const MessageBox({super.key, required this.text, required this.isError});

  final String text;
  final bool isError;

  @override
  Widget build(BuildContext context) {
    return Semantics(
      identifier: isError ? 'alert-danger' : 'alert-info',
      container: true,
      child: Container(
        width: double.infinity,
        margin: const EdgeInsets.symmetric(vertical: 8),
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(
          color: isError ? Colors.red.shade50 : Colors.blue.shade50,
          border: Border.all(color: isError ? Colors.red.shade200 : Colors.blue.shade200),
          borderRadius: BorderRadius.circular(4),
        ),
        child: Text(text),
      ),
    );
  }
}

/// 案内・誤りの中身
class Message {
  const Message(this.text, {this.isError = false});

  final String text;
  final bool isError;
}

/// ボタンを止めて、通信を伴う処理を走らせる画面の共通部分
///
/// 業務エラー（DtoApiException）のほか、リソース サーバが動いていない・証明書を信頼していない・CORS で止まったときも、
/// 誤りとして出す（理由はブラウザの DevTools の Console）。
mixin BusyState<T extends StatefulWidget> on State<T> {
  bool busy = false;
  Message? message;

  void showInfo(String text) => setState(() => message = Message(text));

  void showError(String text) => setState(() => message = Message(text, isError: true));

  /// 成功したかを返す
  Future<bool> run(Future<void> Function() action) async {
    setState(() => busy = true);
    try {
      await action();
      return true;
    } catch (e) {
      if (mounted) showError(e.toString());
      return false;
    } finally {
      if (mounted) setState(() => busy = false);
    }
  }
}
