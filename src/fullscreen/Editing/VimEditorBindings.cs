using System.Globalization;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Input;

namespace fullscreen.Editing;

internal sealed class VimEditorBindings {
    private readonly CodeEditor _editor;
    private bool _enabled, _insert;
    private char _pending;
    private string _register = "";
    private bool _linewise;
    private readonly EditorUndoHistory _history;
    private readonly VimDocument _document;
    internal string Mode => !_enabled ? "Text" : _insert ? "INSERT" : "NORMAL";

    internal VimEditorBindings(CodeEditor editor, bool enabled) {
        _editor = editor;
        _enabled = enabled;
        _history = new EditorUndoHistory(editor);
        _document = new VimDocument(editor.TextDocument, () => _enabled && !_insert && ReferenceEquals(editor.App?.FocusedElement, editor));
        editor.TextDocument = _document;
    }

    internal void OnTextInput(TextInputEventArgs e) {
        if (e.RoutingPhase != RoutingPhase.Bubble) return;
        if (_enabled && !_insert) {
            RestoreBlockedCaret();
            e.Handled = true;
            HandleText(e.Text);
        }
        else _history.CompleteTyping();
    }

    internal void OnKeyDown(KeyEventArgs e) {
        if (e.RoutingPhase != RoutingPhase.Bubble) return;
        if (e.Char is not { } character || char.IsControl(character) || (e.Modifiers & (TerminalModifiers.Ctrl | TerminalModifiers.Alt)) != 0) _history.BreakTyping();
        if (!_enabled) return;
        if (!_insert) RestoreBlockedCaret();
        if (e.Key == TerminalKey.Escape) {
            if (_insert) ExitInsert();
            _pending = '\0';
            e.Handled = true;
        }
        else if (!_insert && e.Key is TerminalKey.Backspace or TerminalKey.Delete or TerminalKey.Enter or TerminalKey.Tab) e.Handled = true;
    }

    private void RestoreBlockedCaret() {
        if (_document.BlockedPosition is not { } position) return;
        _document.BlockedPosition = null;
        Move(position);
    }
    internal bool Enabled => _enabled;
    internal bool CanUndo => _history.CanUndo;
    internal bool CanRedo => _history.CanRedo;
    internal void Undo() {
        _history.Undo();
        if (_enabled && _insert) _history.BeginGroup();
    }
    internal void Redo() {
        _history.Redo();
        if (_enabled && _insert) _history.BeginGroup();
    }

    internal void ApplyCompletionEdit(int position, int length, string replacement) => Replace(position, length, replacement);

    internal void ApplyLineEndingEdit(string replacement, Action<bool>? restoreSetting) {
        bool resumeGroup = _history.InGroup;
        if (resumeGroup) _history.EndGroup();
        _history.BeginGroup();
        try {
            Replace(0, _editor.TextDocument.CurrentSnapshot.Length, replacement);
            if (restoreSetting is not null) _history.RecordSetting(restoreSetting);
        }
        finally {
            _history.EndGroup();
            if (resumeGroup) _history.BeginGroup();
        }
    }

    internal void Toggle() { _history.EndGroup(); _history.BreakTyping(); _enabled = !_enabled; _insert = false; _pending = '\0'; }
    internal void HandleText(string input) {
        for (int index = 0; index < input.Length; index++) {
            if (_insert) { Replace(_editor.CaretIndex, 0, input[index..]); break; }
            char key = input[index];
            var snapshot = _editor.TextDocument.CurrentSnapshot;
            int position = _editor.CaretIndex;
            var line = snapshot.GetLine(snapshot.GetLineIndexFromPosition(position));
            string text = _editor.Text ?? "";
            if (_pending != '\0') {
                char operation = _pending; _pending = '\0';
                if (operation == 'g' && key == 'g') Move(0);
                else if (operation is 'd' or 'y' && key == operation) {
                    int end = line.EndIncludingBreak;
                    _register = text[line.Start..end];
                    _linewise = true;
                    if (operation == 'd') {
                        int start = line.Start;
                        if (end == text.Length && line.Index > 0 && line.LineBreakLength == 0) start = snapshot.GetLine(line.Index - 1).End;
                        Replace(start, end - start, "");
                    }
                }
                continue;
            }
            switch (key) {
                case 'i': EnterInsert(position); break;
                case 'a': EnterInsert(Math.Min(line.End, Next(text, position))); break;
                case 'I': EnterInsert(line.Start); break;
                case 'A': EnterInsert(line.End); break;
                case 'h': Move(Math.Max(line.Start, Previous(text, position))); break;
                case 'l': Move(Math.Min(line.End, Next(text, position))); break;
                case 'j': case 'k':
                    int row = Math.Clamp(line.Index + (key == 'j' ? 1 : -1), 0, snapshot.LineCount - 1);
                    var target = snapshot.GetLine(row);
                    Move(target.Start + Math.Min(position - line.Start, target.Length)); break;
                case '0': Move(line.Start); break;
                case '$': Move(line.Length == 0 ? line.Start : Previous(text, line.End)); break;
                case 'G': Move(snapshot.GetLine(snapshot.LineCount - 1).Start); break;
                case 'w':
                    int next = position;
                    while (next < text.Length && !char.IsWhiteSpace(text[next])) next++;
                    while (next < text.Length && char.IsWhiteSpace(text[next])) next++;
                    Move(next); break;
                case 'b':
                    int previous = Math.Max(0, position - 1);
                    while (previous > 0 && char.IsWhiteSpace(text[previous])) previous--;
                    while (previous > 0 && !char.IsWhiteSpace(text[previous - 1])) previous--;
                    Move(previous); break;
                case 'g': case 'd': case 'y': _pending = key; break;
                case 'x':
                    if (position < line.End) { int end = Next(text, position); _register = text[position..end]; _linewise = false; Replace(position, end - position, ""); }
                    break;
                case 'p': case 'P':
                    if (_register.Length > 0) {
                        if (_linewise) {
                            string newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
                            string content = _register.TrimEnd('\r', '\n');
                            int start = key == 'P' ? line.Start : line.EndIncludingBreak;
                            string insertion = key == 'p' && line.LineBreakLength == 0 ? newline + content : content + newline;
                            Replace(start, 0, insertion);
                            Move(start + (key == 'p' && line.LineBreakLength == 0 ? newline.Length : 0));
                        }
                        else Replace(key == 'p' ? Math.Min(line.End, Next(text, position)) : position, 0, _register);
                    }
                    break;
                case 'u': Undo(); break;
                case '/': _editor.OpenFind(); break;
                case 'o': case 'O':
                    _history.BeginGroup(); _insert = true;
                    int at = key == 'o' ? line.End : line.Start;
                    Replace(at, 0, text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n");
                    if (key == 'O') Move(at);
                    break;
            }
        }
    }

    private void EnterInsert(int position) { _history.BeginGroup(); Move(position); _insert = true; }
    private void ExitInsert() {
        _insert = false;
        var snapshot = _editor.TextDocument.CurrentSnapshot;
        int position = _editor.CaretIndex;
        var line = snapshot.GetLine(snapshot.GetLineIndexFromPosition(position));
        Move(Math.Max(line.Start, Previous(_editor.Text ?? "", position)));
        _history.EndGroup();
    }
    private void Move(int position) => _editor.GoToPosition(Math.Clamp(position, 0, _editor.TextDocument.CurrentSnapshot.Length));
    private void Replace(int position, int length, string text) {
        bool ownGroup = !_history.InGroup;
        if (ownGroup) _history.BeginGroup();
        try { _document.Inner.Replace(position, length, text); Move(position + text.Length); }
        finally { if (ownGroup) _history.EndGroup(); }
    }
    private static int Next(string text, int position) => position >= text.Length ? text.Length : position + StringInfo.GetNextTextElementLength(text.AsSpan(position));
    private static int Previous(string text, int position) {
        if (position <= 0) return 0;
        int previous = position - 1;
        if (previous > 0 && char.IsLowSurrogate(text[previous]) && char.IsHighSurrogate(text[previous - 1])) previous--;
        return previous;
    }
}
