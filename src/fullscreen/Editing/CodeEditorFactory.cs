using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using fullscreen.Custom;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI.Input;

namespace fullscreen.Editing;

public static class CodeEditorFactory {
    internal static string? ResolveLanguage(string? path, string? language) {
        if (!string.IsNullOrWhiteSpace(language)) {
            return language.Trim();
        }

        return Path.GetExtension(path)?.ToLowerInvariant() switch {
            ".ps1" or ".psm1" or ".psd1" => "powershell",
            ".cs" or ".csx" => "csharp",
            "" => null,
            var extension => extension
        };
    }

    public static CodeEditor Create(string text, string? path = null, string? language = null, int indentationSize = 4, bool useTab = false, bool noLineNumber = false) {
        var editor = new CodeEditor(text) {
            IndentationSize = indentationSize,
            IndentationStyle = useTab ? CodeEditorIndentationStyle.Tabs : CodeEditorIndentationStyle.Spaces,
            ShowLineNumbers = !noLineNumber,
            HorizontalAlignment = Align.Stretch,
            VerticalAlignment = Align.Stretch
        };
        CodeEditorHighlighting.Apply(editor, ResolveLanguage(path, language), allowTextMate: false);
        editor.PointerWheel((_, e) => {
            if (e.RoutingPhase == RoutingPhase.Preview || e.Handled || e.WheelDelta == 0) return;
            int delta = e.WheelDelta > 0 ? -3 : 3;
            if ((e.Modifiers & TerminalModifiers.Shift) != 0) editor.Scroll.ScrollBy(delta, 0);
            else editor.Scroll.ScrollBy(0, delta);
            e.Handled = true;
        });
        return editor;
    }
}
