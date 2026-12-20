using XenoAtom.Terminal.UI;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Styling;

namespace fullscreen.Editing;

public sealed partial class CodeEditorApp {
    private readonly Grid _statusBar = new() { HorizontalAlignment = Align.Stretch, ColumnGap = 1 };
    private readonly HStack _statusActions = new() { Spacing = 1, HorizontalAlignment = Align.End };
    private readonly TextBlock _statusBackground = new("") { HorizontalAlignment = Align.Stretch, VerticalAlignment = Align.Stretch, IsSelectable = false };
    private readonly List<Button> _statusButtons = [];
    private Button _modeButton = null!;
    private TooltipHost _wrapAction = null!;
    private readonly TextBlock _position = new("");
    private readonly TextBlock _vimMode = new("");
    private readonly TextBlock _indentation = new("");
    private readonly TextBlock _encoding = new("");
    private readonly TextBlock _lineEnding = new("");
    private readonly TextBlock _statusLanguage = new("");
    private readonly TextBlock _wrap = new("");

    private void StyleEditorHeader(fullscreen.Themes.ThemePalette theme) {
        _menuBar.SetStyle(MenuBarStyle.Default with {
            Padding = new(1, 0, 0, 0), ItemPadding = new(1, 0, 1, 0), ItemSpacing = 1,
            BarStyle = theme.Body, ItemStyle = theme.Body, ItemHoverStyle = theme.Selected,
            ItemSelectedStyle = theme.Selected, ItemOpenStyle = theme.Selected
        });
        _title.SetStyle(new TextBlockStyle { Foreground = theme.Muted.TryGetForeground(out var muted) ? muted : theme.Foreground });
        _paletteButton.SetStyle(ButtonStyle.Default with {
            ShowBorder = false, Padding = new(0), Normal = theme.Body, Hovered = theme.Selected,
            Focused = theme.Selected | TextStyle.Underline, Pressed = theme.Hot
        });
    }

    private void StyleStatusBar(fullscreen.Themes.ThemePalette theme) {
        var background = Color.Mix(theme.Background, theme.Accent, 0.16f);
        Color muted = theme.Muted.TryGetForeground(out var value) ? value : theme.Foreground;
        var normal = theme.Body.WithForeground(Color.Mix(muted, theme.Foreground, 0.4f)).WithBackground(background);
        _statusBackground.SetStyle(new TextBlockStyle { Background = background, FillBackground = true });
        _status.SetStyle(new TextBlockStyle { Foreground = theme.Foreground, Background = background, FillBackground = true });
        foreach (var button in _statusButtons) {
            button.SetStyle(ButtonStyle.Default with {
                ShowBorder = false, Padding = new(0), Normal = normal, Hovered = theme.Selected,
                Focused = theme.Selected | TextStyle.Underline, Pressed = theme.Hot
            });
        }
        _modeButton.SetStyle(ButtonStyle.Default with {
            ShowBorder = false, Padding = new(1, 0, 1, 0), Normal = theme.Body.WithForeground(Color.Mix(theme.Accent, theme.Foreground, 0.25f)).WithBackground(background) | TextStyle.Bold,
            Hovered = theme.Selected, Focused = theme.Selected | TextStyle.Underline, Pressed = theme.Hot
        });
    }

    private Grid CreateStatusBar() {
        _modeButton = new Button(_vimMode).Click(() => { Active.Vim?.Toggle(); Root.App?.Focus(Active.Editor); });
        _modeButton.SetStyle(ButtonStyle.Default with { ShowBorder = false, Padding = new(1, 0, 1, 0) });
        var mode = new TooltipHost(_modeButton) { TooltipContent = new TextBlock("Toggle Vim bindings"), MaxHeight = 1 };
        foreach (var (label, action, tooltip) in new (TextBlock, Action, string)[] {
            (_position, () => Active.Editor.OpenGoToLine(), ShortcutLabel("Go to line", "GoToLine")),
            (_indentation, SelectIndentation, "Change indentation"),
            (_encoding, SelectEncoding, "Save with encoding"),
            (_lineEnding, SelectLineEnding, "Change line endings"),
            (_statusLanguage, SelectLanguage, ShortcutLabel("Select language", "Language")),
            (_wrap, ToggleWrap, ShortcutLabel("Toggle word wrap", "WordWrap"))
        }) {
            var button = new Button(label).Click(action);
            button.SetStyle(ButtonStyle.Default with { ShowBorder = false, Padding = new(0) });
            _statusButtons.Add(button);
            var host = new TooltipHost(button) { TooltipContent = new TextBlock(tooltip), MaxHeight = 1 };
            _statusActions.Children.Add(host);
            if (ReferenceEquals(label, _wrap)) _wrapAction = host;
        }
        _statusBar.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        _statusBar.ColumnDefinitions.Add(new() { Width = GridLength.Star(1) });
        _statusBar.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        _statusBar.RowDefinitions.Add(new() { Height = GridLength.Fixed(1) });
        _statusBar.Cells.Add(new(_statusBackground) { Row = 0, Column = 0, ColumnSpan = 3 });
        _statusBar.Cells.Add(new(mode) { Row = 0, Column = 0 });
        _statusBar.Cells.Add(new(_status) { Row = 0, Column = 1 });
        _statusBar.Cells.Add(new(_statusActions) { Row = 0, Column = 2 });
        return _statusBar;
    }

    private (Buffer? Buffer, string Mode, int Line, int Column, CodeEditorIndentationStyle Style, int Indentation, string Encoding, string LineEnding, string? Language, bool Wrap, int Width) _observedStatus;
    private void RefreshStatusActions() {
        var buffer = Active;
        var editor = buffer.Editor;
        string mode = buffer.Vim?.Mode ?? "Text";
        var state = (buffer, mode, editor.Line, editor.Column, editor.IndentationStyle, editor.IndentationSize, buffer.EncodingName, buffer.LineEndingName, buffer.EffectiveLanguage, editor.WordWrap, Root.Bounds.Width);
        if (_observedStatus == state) return;
        _observedStatus = state;
        _vimMode.Text = mode == "Text" ? "Vim off" : mode;
        _position.Text = $"Ln {editor.Line}, Col {editor.Column}";
        _indentation.Text = $"{(editor.IndentationStyle == CodeEditorIndentationStyle.Tabs ? "Tabs" : "Spaces")}: {editor.IndentationSize}";
        _encoding.Text = buffer.EncodingName;
        _lineEnding.Text = buffer.LineEndingName;
        string? language = buffer.EffectiveLanguage?.TrimStart('.');
        _statusLanguage.Text = language?.ToLowerInvariant() switch {
            "powershell" or "pwsh" or "ps1" or "psm1" or "psd1" => "PowerShell",
            "markdown" or "md" => "Markdown",
            "json" => "JSON",
            "csharp" or "cs" => "C#",
            null or "plaintext" => "Plain text",
            _ => language
        };
        _wrap.Text = editor.WordWrap ? "Wrap" : "No wrap";
        int width = Root.Bounds.Width;
        _statusActions.Spacing = width >= 100 ? 2 : 1;
        _wrapAction.IsVisible = width == 0 || width >= 65;
    }

    private void SelectIndentation() {
        var editor = Active.Editor;
        Choose("Indentation", Enumerable.Range(1, 16).SelectMany(size => new[] { $"Spaces: {size}", $"Tabs: {size}" }), choice => {
            editor.IndentationStyle = choice.StartsWith("Tabs", StringComparison.Ordinal) ? CodeEditorIndentationStyle.Tabs : CodeEditorIndentationStyle.Spaces;
            editor.IndentationSize = int.Parse(choice.Split(':')[1], System.Globalization.CultureInfo.InvariantCulture);
        });
    }

    private void SelectEncoding() => Choose("Save with encoding", EditorDocument.EncodingNames, choice => Active.EncodingName = choice);

    private void SelectLineEnding() => Choose("Line endings", ["LF", "CRLF"], ChangeLineEnding);

    internal void ChangeLineEnding(string choice) {
        var buffer = Active;
        string previous = buffer.LineEndingName;
        string text = (buffer.Editor.Text ?? "").ReplaceLineEndings(choice == "LF" ? "\n" : "\r\n");
        buffer.Vim!.ApplyLineEndingEdit(text, previous == choice ? null : undo => buffer.LineEndingName = undo ? previous : choice);
        buffer.LineEndingName = choice;
    }
}
