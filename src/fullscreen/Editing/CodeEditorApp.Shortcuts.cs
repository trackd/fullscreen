using XenoAtom.Terminal;
using XenoAtom.Terminal.UI.Commands;
using XenoAtom.Terminal.UI.Input;

namespace fullscreen.Editing;

public sealed partial class CodeEditorApp {
    private string ShortcutLabel(string label, string action) => _keyBindings.Hint(action) is { Length: > 0 } hint
        ? $"{label}    {hint}" : label;

    private void RegisterEditorShortcuts() {
        var actions = new (string Name, Action Execute)[] {
            ("CommandPalette", CommandPalette), ("QuickOpen", QuickOpen), ("New", NewBuffer), ("Open", Open),
            ("Save", () => Save()), ("SaveAs", () => Save(true)), ("CloseBuffer", CloseBuffer), ("Quit", RequestClose),
            ("PreviousBuffer", () => Switch(-1)), ("NextBuffer", () => Switch(1)), ("Return", Accept),
            ("Find", () => Active.Editor.OpenFind()), ("Replace", () => Active.Editor.OpenReplace()),
            ("GoToLine", () => Active.Editor.OpenGoToLine()), ("Format", FormatPowerShell), ("Language", SelectLanguage),
            ("MarkdownPreview", TogglePreview), ("Workspace", ToggleWorkspace), ("WordWrap", ToggleWrap),
            ("Menu", () => { if (_top.IsVisible) _menuBar.OpenMenu(); }), ("ContextMenu", OpenEditorContextMenu),
            ("Minimal", () => SetMinimal(!_minimal))
        };
        foreach (var (name, execute) in actions) {
            if (name == "Return" && !_passThru) continue;
            int index = 0;
            foreach (var gesture in _keyBindings.Gestures(name)) {
                Root.AddCommand(new Command {
                    Id = $"fullscreen.editor.{name}.{index++}", LabelMarkup = name, Gesture = gesture,
                    Execute = _ => execute()
                });
            }
        }
        // TextEditorCore also handles these keys directly. Consume an unassigned
        // original shortcut before it reaches that fallback when search is rebound.
        foreach (char original in new[] { TerminalChar.CtrlF, TerminalChar.CtrlH }) {
            var gesture = new KeyGesture(original, TerminalModifiers.Ctrl);
            if (Root.Commands.Any(command => command.Gesture is { } assigned && assigned.Matches(gesture))) continue;
            Root.AddCommand(new Command {
                Id = "fullscreen.editor.unbound." + gesture, LabelMarkup = "", Gesture = gesture,
                Presentation = CommandPresentation.None, Execute = _ => { }
            });
        }
    }

    private void OpenEditorContextMenu() {
        var editor = Active.Editor;
        if (!editor.TryGetCursorCell(out int x, out int y)) {
            x = editor.Bounds.X;
            y = editor.Bounds.Y;
        }
        ShowEditorMenu(x, y);
    }
}
