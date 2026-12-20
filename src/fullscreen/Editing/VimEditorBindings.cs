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
    private string? _beforeInput;
    private int _inputPosition;
    private bool _restoring;
    private readonly Stack<(string Text, int Caret)> _undo = new();
    private readonly Stack<(string Text, int Caret)> _redo = new();
    private readonly Stack<(string Before, int BeforeCaret, string After, int AfterCaret)> _completionUndo = new();
    private readonly Stack<(string Before, int BeforeCaret, string After, int AfterCaret)> _completionRedo = new();
    internal string Mode => !_enabled ? "Text" : _insert ? "INSERT" : "NORMAL";

    internal VimEditorBindings(CodeEditor editor, bool enabled) {
        _editor = editor;
        _enabled = enabled;
        _editor.EnableUndo = !enabled;
        var previous = editor.TextDocument.CurrentSnapshot;
        editor.TextDocument.Changed += (_, e) => {
            if (_enabled && !_insert && !_restoring) {
                _beforeInput = string.Create(previous.Length, previous, static (span, value) => value.CopyTo(0, span));
                _inputPosition = e.Position;
            }
            previous = editor.TextDocument.CurrentSnapshot;
        };
    }

    internal void OnTextInput(TextInputEventArgs e) {
        if (e.RoutingPhase != RoutingPhase.Bubble || !_enabled || _insert) return;
        e.Handled = true;
        if (_beforeInput is { } before) {
            _restoring = true;
            try { Replace(0, _editor.TextDocument.CurrentSnapshot.Length, before); Move(_inputPosition); }
            finally { _restoring = false; _beforeInput = null; }
        }
        HandleText(e.Text);
        _beforeInput = null;
    }

    internal void OnKeyDown(KeyEventArgs e) {
            if (e.RoutingPhase != RoutingPhase.Bubble || !_enabled) return;
            if (e.Key == TerminalKey.Escape) { if (_insert) ExitInsert(); _pending = '\0'; e.Handled = true; }
            else if (!_insert && (e.Modifiers & TerminalModifiers.Ctrl) != 0 && e.Char is 'r' or 'R' or '\u0012') { Replay(_redo, _undo); e.Handled = true; }
            else if (!_insert && e.Key is TerminalKey.Backspace or TerminalKey.Delete or TerminalKey.Enter or TerminalKey.Tab) {
                if (_beforeInput is { } before) { Replace(0, _editor.TextDocument.CurrentSnapshot.Length, before); Move(_inputPosition); }
                _beforeInput = null;
                e.Handled = true;
            }
            _beforeInput = null;
    }

    internal bool Enabled => _enabled;
    internal bool HasCompletionUndo => !_enabled && _completionUndo.TryPeek(out var edit) && edit.After == _editor.Text;
    internal bool HasCompletionRedo => !_enabled && _completionRedo.TryPeek(out var edit) && edit.Before == _editor.Text;
    internal bool CanUndo => _enabled ? _undo.Count > 0 : HasCompletionUndo || _editor.CanUndo;
    internal bool CanRedo => _enabled ? _redo.Count > 0 : HasCompletionRedo || _editor.CanRedo;
    internal void Undo() {
        if (_enabled) { Replay(_undo, _redo); _beforeInput = null; }
        else if (HasCompletionUndo && _completionUndo.TryPop(out var edit)) {
            Replace(0, _editor.TextDocument.CurrentSnapshot.Length, edit.Before); Move(edit.BeforeCaret); _completionRedo.Push(edit);
        }
        else _editor.Undo();
    }
    internal void Redo() {
        if (_enabled) { Replay(_redo, _undo); _beforeInput = null; }
        else if (HasCompletionRedo && _completionRedo.TryPop(out var edit)) {
            Replace(0, _editor.TextDocument.CurrentSnapshot.Length, edit.After); Move(edit.AfterCaret); _completionUndo.Push(edit);
        }
        else _editor.Redo();
    }

    internal void ApplyCompletionEdit(int position, int length, string replacement) {
        if (_enabled) { Replace(position, length, replacement); return; }
        string before = _editor.Text ?? "";
        int caret = _editor.CaretIndex;
        Replace(position, length, replacement);
        if (_completionUndo.Count >= 16) _completionUndo.Clear();
        _completionUndo.Push((before, caret, _editor.Text ?? "", _editor.CaretIndex));
        _completionRedo.Clear();
    }

    internal void Toggle() { _enabled = !_enabled; _editor.EnableUndo = !_enabled; _insert = false; _pending = '\0'; _undo.Clear(); _redo.Clear(); _completionUndo.Clear(); _completionRedo.Clear(); _beforeInput = null; }
    internal void HandleText(string input) {
        foreach (char key in input) {
            if (_insert) { Replace(_editor.CaretIndex, 0, key.ToString()); continue; }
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
                        Remember();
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
                    if (position < line.End) { Remember(); int end = Next(text, position); _register = text[position..end]; _linewise = false; Replace(position, end - position, ""); }
                    break;
                case 'p': case 'P':
                    if (_register.Length > 0) {
                        Remember();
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
                    Remember(); _insert = true;
                    int at = key == 'o' ? line.End : line.Start;
                    Replace(at, 0, text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n");
                    if (key == 'O') Move(at);
                    break;
            }
        }
    }

    private void EnterInsert(int position) { Remember(); Move(position); _insert = true; }
    private void ExitInsert() { _insert = false; var text = _editor.Text ?? ""; Move(Previous(text, _editor.CaretIndex)); }
    private void Move(int position) => _editor.GoToPosition(Math.Clamp(position, 0, _editor.TextDocument.CurrentSnapshot.Length));
    private void Replace(int position, int length, string text) { _editor.TextDocument.Replace(position, length, text); Move(position + text.Length); }
    private void Remember() {
        if (_undo.Count >= 32) _undo.Clear();
        _undo.Push((_editor.Text ?? "", _editor.CaretIndex)); _redo.Clear();
    }
    private void Replay(Stack<(string Text, int Caret)> source, Stack<(string Text, int Caret)> destination) {
        if (!source.TryPop(out var state)) return;
        destination.Push((_editor.Text ?? "", _editor.CaretIndex));
        Replace(0, _editor.TextDocument.CurrentSnapshot.Length, state.Text); Move(state.Caret);
    }
    private static int Next(string text, int position) => position >= text.Length ? text.Length : position + StringInfo.GetNextTextElementLength(text.AsSpan(position));
    private static int Previous(string text, int position) {
        if (position <= 0) return 0;
        int previous = position - 1;
        if (previous > 0 && char.IsLowSurrogate(text[previous]) && char.IsHighSurrogate(text[previous - 1])) previous--;
        return previous;
    }
}
