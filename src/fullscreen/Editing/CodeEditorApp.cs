using System.Collections.Concurrent;
using System.Management.Automation;
using System.Management.Automation.Language;
using fullscreen.Files;
using fullscreen.Custom;
using fullscreen.Hosting;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Commands;
using XenoAtom.Terminal.UI.Input;
using XenoAtom.Terminal.UI.Layout;

namespace fullscreen.Editing;

/// <summary>UI-owned buffers with one cancellable I/O operation; opening and saving never execute code.</summary>
public sealed partial class CodeEditorApp : IFullscreenApp {
    public sealed class Buffer(EditorDocument document, CodeEditor editor, string? language) {
        public EditorDocument Document { get; internal set; } = document;
        public CodeEditor Editor { get; } = editor;
        internal string? Language { get; set; } = language;
        internal string? EffectiveLanguage { get; private set; } = CodeEditorFactory.ResolveLanguage(document.Path, language);
        internal bool IsMarkdown => EffectiveLanguage?.TrimStart('.').ToLowerInvariant() is "md" or "markdown";
        internal bool PreviewEnabled { get; set; }
        internal VimEditorBindings? Vim { get; set; }
        private bool _usesTextMate = CodeEditorHighlighting.UsesTextMate(CodeEditorFactory.ResolveLanguage(document.Path, language));
        private long _pendingVersion = -1;
        private long _highlightedVersion = -1;
        private long _changedAt;
        private const int TextMateIdleMilliseconds = 300;

        internal void RefreshHighlighting() {
            var language = CodeEditorFactory.ResolveLanguage(Document.Path, Language);
            if (string.Equals(language, EffectiveLanguage, StringComparison.OrdinalIgnoreCase)) {
                return;
            }

            EffectiveLanguage = language;
            _usesTextMate = CodeEditorHighlighting.UsesTextMate(EffectiveLanguage);
            _pendingVersion = _highlightedVersion = -1;
            CodeEditorHighlighting.Apply(Editor, EffectiveLanguage, allowTextMate: false);
        }

        internal void UpdateHighlighting(long now) {
            if (!_usesTextMate) {
                return;
            }

            var snapshot = Editor.TextDocument.CurrentSnapshot;
            if (snapshot.Version != _pendingVersion) {
                _pendingVersion = snapshot.Version;
                _changedAt = now;
            }
            else if (_highlightedVersion != _pendingVersion && now - _changedAt >= TextMateIdleMilliseconds) {
                _highlightedVersion = _pendingVersion;
                CodeEditorHighlighting.ApplyTextMateSnapshot(Editor, snapshot, EffectiveLanguage!);
            }
        }

        public string Baseline { get; internal set; } = editor.Text ?? "";
        public bool WasSaved { get; internal set; }
        internal string EncodingName { get; set; } = document.EncodingName;
        internal string LineEndingName { get; set; } = document.LineEndingName;
        public bool Modified => (Editor.Text ?? "") != Baseline || EncodingName != Document.EncodingName || LineEndingName != Document.LineEndingName;
    }
    private readonly List<Buffer> _buffers = [];
    public IReadOnlyList<Buffer> Buffers => _buffers;
    public int ActiveIndex { get; private set; }
    public Buffer Active => _buffers[ActiveIndex];
    private readonly GridCell _host = new() { Row = 1, Column = 0, HorizontalAlignment = Align.Stretch, VerticalAlignment = Align.Stretch };
    private readonly Grid _editorLayout = new() { HorizontalAlignment = Align.Stretch, VerticalAlignment = Align.Stretch };
    private readonly Border _previewPane;
    private (Buffer? Buffer, long Version, string? Path) _previewKey;
    private MenuItem _previewMenu = null!;
    private readonly TextBlock _status = new("");
    private readonly TextBlock _title = new("");
    private readonly MenuBar _menuBar;
    private readonly Grid _top;
    private readonly Grid _layout;
    private readonly string? _language;
    private readonly int _indentationSize;
    private readonly bool _useTab, _noLineNumber, _passThru, _vim;
    private readonly CancellationTokenSource _stop = new();
    private readonly ConcurrentQueue<Action> _completed = new();
    private Task _worker = Task.CompletedTask;
    private bool _exit, _disposed, _busy, _hasFocused;
    private string? _message;
    public bool Accepted { get; private set; }
    public bool Busy => _busy;
    public Visual Root { get; }
    public CodeEditorApp(IEnumerable<EditorDocument> documents, string directory, string? language = null, int indentationSize = 4, bool useTab = false, bool noLineNumber = false, bool passThru = false, int line = 1, int column = 1)
        : this(documents, language, indentationSize, useTab, noLineNumber, passThru, line, column, directory) { }

    internal CodeEditorApp(IEnumerable<EditorDocument> documents, string? language, int indentationSize, bool useTab, bool noLineNumber, bool passThru, int line, int column, string workspace, bool vim = false) {
        _vim = vim;
        _language = language; _indentationSize = indentationSize; _useTab = useTab; _noLineNumber = noLineNumber; _passThru = passThru;
        var menu = _menuBar = CreateMenus();
        _top = new Grid { ColumnGap = 2, HorizontalAlignment = Align.Stretch };
        _top.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        _top.ColumnDefinitions.Add(new() { Width = GridLength.Star(1) });
        _top.ColumnDefinitions.Add(new() { Width = GridLength.Fixed(3) });
        _top.RowDefinitions.Add(new() { Height = GridLength.Fixed(1) });
        _top.Cells.Add(new(menu) { Row = 0, Column = 0 });
        _top.Cells.Add(new(_title) { Row = 0, Column = 1 });
        _previewPane = new Border {
            IsVisible = false,
            HorizontalAlignment = Align.Stretch,
            VerticalAlignment = Align.Stretch
        };
        _editorLayout.ColumnDefinitions.Add(new() { Width = GridLength.Star(1) });
        _editorLayout.ColumnDefinitions.Add(new() { Width = GridLength.Fixed(0) });
        _editorLayout.RowDefinitions.Add(new() { Height = GridLength.Fixed(1) });
        _editorLayout.RowDefinitions.Add(new() { Height = GridLength.Star(1) });
        _editorLayout.Cells.Add(new(_tabs) { Row = 0, Column = 0, ColumnSpan = 2 });
        _editorLayout.Cells.Add(_host);
        _editorLayout.Cells.Add(new(_previewPane) { Row = 1, Column = 1 });
        _layout = new Grid { HorizontalAlignment = Align.Stretch, VerticalAlignment = Align.Stretch };
        _layout.ColumnDefinitions.Add(new() { Width = GridLength.Star(1) });
        _layout.RowDefinitions.Add(new() { Height = GridLength.Fixed(1) });
        _layout.RowDefinitions.Add(new() { Height = GridLength.Star(1) });
        _layout.RowDefinitions.Add(new() { Height = GridLength.Fixed(1) });
        _layout.Cells.Add(new(_top) { Row = 0, Column = 0 });
        _workspaceHost.Content = CreateWorkspace(workspace);
        _layout.Cells.Add(_workspaceHost);
        _layout.Cells.Add(new(CreateStatusBar()) { Row = 2, Column = 0 });
        Root = _layout;
        foreach (var document in documents) Add(document);
        if (_buffers.Count == 0) Add(new(""));
        Activate(0);
        var snapshot = Active.Editor.TextDocument.CurrentSnapshot;
        var initialLine = snapshot.GetLine(Math.Clamp(line - 1, 0, snapshot.LineCount - 1));
        Active.Editor.CaretIndex = initialLine.Start + Math.Clamp(column - 1, 0, initialLine.Length);
        UpdateStatus();
        RefreshStatusActions();
        Root.KeyDown((_, e) => {
            if (e.Handled) return;
            if (!e.Handled && (e.Modifiers & TerminalModifiers.Ctrl) != 0 && e.Char is 'p' or 'P' or '\u0010') {
                if ((e.Modifiers & TerminalModifiers.Shift) != 0) CommandPalette();
                else QuickOpen();
                e.Handled = true;
                return;
            }
            if (!e.Handled && e.Key == TerminalKey.F9) {
                ToggleWorkspace();
                e.Handled = true;
                return;
            }
            if (!e.Handled && (_workspaceTree.HasFocusWithin || _tabs.HasFocusWithin)) {
                if ((e.Modifiers & TerminalModifiers.Ctrl) != 0 && e.Key is TerminalKey.PageUp or TerminalKey.PageDown) {
                    Switch(e.Key == TerminalKey.PageUp ? -1 : 1);
                    e.Handled = true;
                    return;
                }
                if (e.Key == TerminalKey.F10 && (e.Modifiers & TerminalModifiers.Shift) == 0 && _top.IsVisible) {
                    menu.OpenMenu();
                    e.Handled = true;
                    return;
                }
            }
            if (e.Key == TerminalKey.F6 && !e.Handled && ReferenceEquals(Root.App?.FocusedElement, Active.Editor)) {
                SelectLanguage();
                e.Handled = true;
                return;
            }
            if (!ReferenceEquals(Root.App?.FocusedElement, Active.Editor)) return;
            if (!e.Handled && (e.Modifiers & TerminalModifiers.Alt) != 0 && e.Char is 'z' or 'Z') {
                ToggleWrap();
                e.Handled = true;
                return;
            }
            if (e.Key == TerminalKey.F7 && !e.Handled) {
                FormatPowerShell();
                e.Handled = true;
                return;
            }
            if (!e.Handled && e.Key == TerminalKey.F10 && (e.Modifiers & TerminalModifiers.Shift) != 0) {
                var editor = Active.Editor;
                if (!editor.TryGetCursorCell(out int x, out int y)) {
                    x = editor.Bounds.X;
                    y = editor.Bounds.Y;
                }
                ShowEditorMenu(x, y);
                e.Handled = true;
                return;
            }
            if (!e.Handled && e.Key == TerminalKey.F10 && _top.IsVisible) {
                menu.OpenMenu();
                e.Handled = true;
                return;
            }
            if (e.Key == TerminalKey.F8 && !e.Handled) {
                TogglePreview();
                e.Handled = true;
                return;
            }
            if ((e.Modifiers & TerminalModifiers.Ctrl) == 0) return;
            if (e.Char is 's' or 'S' or TerminalChar.CtrlS) { Save((e.Modifiers & TerminalModifiers.Shift) != 0); e.Handled = true; }
            else if (e.Char is 'q' or 'Q' or TerminalChar.CtrlQ) { RequestClose(); e.Handled = true; }
            else if (e.Char is 'w' or 'W' or TerminalChar.CtrlW) { CloseBuffer(); e.Handled = true; }
            else if (e.Key == TerminalKey.PageUp) { Switch(-1); e.Handled = true; }
            else if (e.Key == TerminalKey.PageDown) { Switch(1); e.Handled = true; }
            else if (e.Key == TerminalKey.Enter && _passThru) { Accept(); e.Handled = true; }
        });
    }

    internal void OnEditorTextInput(TextInputEventArgs e) {
        if (ReferenceEquals(Root.App?.FocusedElement, Active.Editor)) Active.Vim?.OnTextInput(e);
    }

    internal void OnEditorKeyDown(KeyEventArgs e) {
        if (ReferenceEquals(Root.App?.FocusedElement, Active.Editor)) Active.Vim?.OnKeyDown(e);
    }
    private MenuBar CreateMenus() {
        var file = Menu("File",
            new("New                  Ctrl+N", NewBuffer),
            new("Open…                Ctrl+O", Open),
            new("Save                 Ctrl+S", () => Save()),
            new("Save as…       Ctrl+Shift+S", () => Save(true)),
            new("Close buffer         Ctrl+W", CloseBuffer));
        if (_passThru) {
            file.Items.Add(new MenuItem("Return buffers   Ctrl+Enter", Accept));
        }
        file.Items.Add(MenuItem.Separator());
        file.Items.Add(new MenuItem("Quit                 Ctrl+Q", RequestClose));

        var bar = new MenuBar { MinHeight = 1, MaxHeight = 1 };
        bar.Items.Add(file);
        bar.Items.Add(Menu("Edit",
            new("PowerShell completion   Ctrl+Space", () => _completed.Enqueue(() => {
                Root.App?.Focus(Active.Editor);
                RequestCompletion(true);
            })),
            new("Undo                 Ctrl+Z", () => Active.Vim?.Undo()),
            new("Redo                 Ctrl+Y", () => Active.Vim?.Redo()),
            new("Find                 Ctrl+F", () => Active.Editor.OpenFind()),
            new("Replace              Ctrl+H", () => Active.Editor.OpenReplace()),
            new("Format PowerShell        F7", FormatPowerShell)));
        _previewMenu = new MenuItem("Markdown preview         F8", TogglePreview) { IsEnabled = false };
        bar.Items.Add(Menu("View",
            new("Quick Open              Ctrl+P", QuickOpen),
            new("Command Palette    Ctrl+Shift+P", CommandPalette),
            new("Language…                F6", SelectLanguage),
            new("Toggle word wrap      Alt+Z", ToggleWrap),
            _previewMenu,
            new("Toggle workspace         F9", ToggleWorkspace),
            new("Change workspace…", ChangeWorkspace),
            new("Refresh workspace", RefreshWorkspace)));
        bar.Items.Add(Menu("Buffers",
            new("Previous          Ctrl+PgUp", () => Switch(-1)),
            new("Next              Ctrl+PgDn", () => Switch(1))));
        return bar;
    }

    private static MenuItem Menu(string label, params MenuItem[] entries) {
        var menu = new MenuItem(label);
        foreach (var item in entries) {
            menu.Items.Add(item);
        }
        return menu;
    }

    private void ShowEditorMenu(int x, int y) {
        var editor = Active.Editor;
        ContextMenuService.Show(editor, [
            new MenuItem("Undo", () => Active.Vim?.Undo()) { IsEnabled = Active.Vim?.CanUndo == true },
            new MenuItem("Redo", () => Active.Vim?.Redo()) { IsEnabled = Active.Vim?.CanRedo == true },
            MenuItem.Separator(),
            new MenuItem("Find", () => editor.OpenFind()),
            new MenuItem("Replace", () => editor.OpenReplace()),
            new MenuItem("Format PowerShell", FormatPowerShell),
            MenuItem.Separator(),
            new MenuItem("Language…", SelectLanguage),
            new MenuItem(editor.WordWrap ? "Turn word wrap off" : "Turn word wrap on", ToggleWrap),
            new MenuItem(_previewPane.IsVisible ? "Hide Markdown preview" : "Show Markdown preview", TogglePreview) { IsEnabled = Active.IsMarkdown }
        ], x, y);
    }

    private void Add(EditorDocument document) {
        if (_buffers.Count >= 16) throw new InvalidOperationException("Open at most 16 editor buffers.");
        var editor = CodeEditorFactory.Create(document.Text, document.Path, _language, _indentationSize, _useTab, _noLineNumber);
        if (_passThru) editor.AddCommand(new Command { Id = "fullscreen.editor.return", LabelMarkup = "Done / return", Gesture = new KeyGesture(TerminalKey.Enter, TerminalModifiers.Ctrl), Execute = _ => Accept() });
        editor.AddCommand(new Command { Id = "fullscreen.editor.save", LabelMarkup = "Save", Gesture = new KeyGesture(TerminalChar.CtrlS, TerminalModifiers.Ctrl), Execute = _ => Save() });
        editor.AddCommand(new Command { Id = "fullscreen.editor.close-buffer", LabelMarkup = "Close buffer", Gesture = new KeyGesture(TerminalChar.CtrlW, TerminalModifiers.Ctrl), Execute = _ => CloseBuffer() });
        editor.AddCommand(new Command { Id = "fullscreen.editor.previous", LabelMarkup = "Previous buffer", Gesture = new KeyGesture(TerminalKey.PageUp, TerminalModifiers.Ctrl), Execute = _ => Switch(-1) });
        editor.AddCommand(new Command { Id = "fullscreen.editor.next", LabelMarkup = "Next buffer", Gesture = new KeyGesture(TerminalKey.PageDown, TerminalModifiers.Ctrl), Execute = _ => Switch(1) });
        editor.AddCommand(new Command { Id = "fullscreen.editor.quit", LabelMarkup = "Quit editor", Gesture = new KeyGesture(TerminalChar.CtrlQ, TerminalModifiers.Ctrl), Execute = _ => RequestClose() });
        editor.AddCommand(new Command { Id = "fullscreen.editor.new", LabelMarkup = "New buffer", Gesture = new KeyGesture(TerminalChar.CtrlN, TerminalModifiers.Ctrl), Execute = _ => NewBuffer() });
        editor.AddCommand(new Command { Id = "fullscreen.editor.open", LabelMarkup = "Open file", Gesture = new KeyGesture(TerminalChar.CtrlO, TerminalModifiers.Ctrl), Execute = _ => Open() });
        editor.AddCommand(new Command { Id = "fullscreen.editor.quick-open", LabelMarkup = "Quick Open", Gesture = new KeyGesture('\u0010', TerminalModifiers.Ctrl), Execute = _ => QuickOpen() });
        editor.AddCommand(new Command { Id = "fullscreen.editor.command-palette", LabelMarkup = "Command Palette", Gesture = new KeyGesture('P', TerminalModifiers.Ctrl | TerminalModifiers.Shift), Execute = _ => CommandPalette() });
        editor.PointerPressed((_, e) => {
            if (!e.Handled && e.RoutingPhase == RoutingPhase.Preview && e.RawEvent?.Button == TerminalMouseButton.Right) {
                ShowEditorMenu(e.UiX, e.UiY);
                e.Handled = true;
            }
        });
        var buffer = new Buffer(document, editor, _language);
        buffer.Vim = new VimEditorBindings(editor, _vim);
        AddCompletionCommands(buffer);
        Command[] nativeUndoCommands = [.. editor.Commands.Where(command => command.Id is "TextEditor.Undo" or "TextEditor.Redo")];
        foreach (var native in nativeUndoCommands) {
            editor.Commands.Remove(native);
        }
        foreach (var (id, character, execute) in new (string, char, Action)[] {
            ("undo", '\u001a', buffer.Vim.Undo), ("redo", '\u0019', buffer.Vim.Redo), ("vim-redo", '\u0012', buffer.Vim.Redo)
        }) {
            editor.AddCommand(new Command {
                Id = "fullscreen.editor." + id, LabelMarkup = id, Gesture = new KeyGesture(character, TerminalModifiers.Ctrl),
                CanExecute = _ => id == "undo" ? buffer.Vim.CanUndo : buffer.Vim.CanRedo,
                Execute = _ => { execute(); _completionObserved = (buffer, editor.TextDocument.CurrentSnapshot.Version, editor.CaretIndex); CancelCompletion(); }
            });
        }
        _buffers.Add(buffer);
        AddTab(buffer);
    }
    private void Activate(int index) { ActiveIndex = index; SelectTab(index); _message = null; _host.Content = Active.Editor; _revealActiveFile = true; Root.App?.Focus(Active.Editor); UpdatePreview(); UpdateStatus(); }
    public void Switch(int delta) { if (_buffers.Count > 1) Activate((ActiveIndex + delta % _buffers.Count + _buffers.Count) % _buffers.Count); }
    public void NewBuffer() { if (Busy) return; if (_buffers.Count >= 16) { _status.Text = "At most 16 buffers can be open."; return; } Add(new("")); Activate(_buffers.Count - 1); }
    private void RunIo(Func<Task<Action>> work) {
        if (Busy) return;
        _busy = true; _message = null; _status.Text = "Working…";
        _worker = Task.Run(async () => {
            try { var apply = await work().ConfigureAwait(false); _completed.Enqueue(() => { _busy = false; _status.Text = ""; apply(); }); }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
            catch (Exception error) { _completed.Enqueue(() => { _busy = false; _message = "ERROR · " + FileReader.Sanitize(error.Message); _status.Text = _message; }); }
        });
    }
    private void Open() {
        if (Busy) return;
        PromptPath("Open file (missing files start a new buffer)", _workspaceDirectory + Path.DirectorySeparatorChar, OpenFile);
    }
    internal void OpenFile(string path) {
        if (Busy) return;
        path = Path.GetFullPath(path);
        int existing = _buffers.FindIndex(buffer => FileManagerModel.PathComparer.Equals(buffer.Document.Path, path));
        if (existing >= 0) { Activate(existing); return; }
        if (_buffers.Count >= 16) { SetMessage("At most 16 buffers can be open."); return; }
        RunIo(async () => {
            var document = await EditorDocument.OpenAsync(path, _stop.Token).ConfigureAwait(false);
            return () => {
                Add(document);
                Activate(_buffers.Count - 1);
            };
        });
    }
    public void Save(bool saveAs = false) {
        if (Busy) return;
        var buffer = Active;
        if (saveAs || buffer.Document.Path is null) { PromptPath("Save as · existing destinations are not overwritten", buffer.Document.Path ?? Path.Combine(_workspaceDirectory, "untitled.txt"), path => SaveTo(buffer, path)); return; }
        SaveTo(buffer, buffer.Document.Path);
    }
    private void SaveTo(Buffer buffer, string path) {
        string text = buffer.Editor.Text ?? "";
        string encoding = buffer.EncodingName;
        string? ending = buffer.LineEndingName == buffer.Document.LineEndingName ? null : buffer.LineEndingName == "LF" ? "\n" : "\r\n";
        RunIo(async () => {
            var saved = await buffer.Document.SaveAsync(text, path, encoding, ending, _stop.Token).ConfigureAwait(false);
            return () => {
                bool changedPath = !FileManagerModel.PathComparer.Equals(buffer.Document.Path, saved.Path);
                buffer.Document = saved; buffer.Baseline = text; buffer.WasSaved = true;
                buffer.EncodingName = saved.EncodingName; buffer.LineEndingName = saved.LineEndingName;
                if (changedPath) { buffer.RefreshHighlighting(); RefreshWorkspace(); }
                _message = "Saved · " + FileReader.Sanitize(path); UpdateStatus(); _status.Text = _message;
            };
        });
    }
    private void FormatPowerShell() {
        var buffer = Active;
        if (buffer.EffectiveLanguage?.ToLowerInvariant() is not ("powershell" or "ps1" or ".ps1" or "pwsh")) {
            SetMessage("Format is available for PowerShell buffers.");
            return;
        }

        string source = buffer.Editor.Text ?? "";
        if (string.IsNullOrWhiteSpace(source)) {
            return;
        }

        try {
            Parser.ParseInput(source, out _, out var errors);
            if (errors.Length != 0) {
                SetMessage($"Fix the syntax error before formatting: {FileReader.Sanitize(errors[0].Message)}");
                return;
            }

            using var pipeline = OptionalModule.Open("PSScriptAnalyzer");
            if (pipeline is null) {
                SetMessage("Install PSScriptAnalyzer to format PowerShell.");
                return;
            }

            var output = pipeline.AddCommand("PSScriptAnalyzer\\Invoke-Formatter")
                .AddParameter("ScriptDefinition", source)
                .AddParameter("ErrorAction", ActionPreference.Stop)
                .Invoke();
            if (output is not [{ BaseObject: string formatted }]) {
                SetMessage("The formatter did not return a PowerShell script.");
                return;
            }

            if (formatted == source) {
                SetMessage("PowerShell formatting is already up to date.");
                return;
            }

            int caret = buffer.Editor.CaretIndex;
            buffer.Editor.TextDocument.Replace(0, buffer.Editor.TextDocument.CurrentSnapshot.Length, formatted);
            buffer.Editor.CaretIndex = Math.Min(caret, buffer.Editor.TextDocument.CurrentSnapshot.Length);
            Root.App?.Focus(buffer.Editor);
            SetMessage("Formatted PowerShell. Save to write the changes.");
        }
        catch (Exception error) when (error is RuntimeException or InvalidOperationException) {
            SetMessage($"Format failed: {FileReader.Sanitize(error.Message)}");
        }
    }

    internal void TogglePreview() {
        if (!Active.IsMarkdown) {
            SetMessage("Preview is available for Markdown buffers.");
            return;
        }
        Active.PreviewEnabled = !Active.PreviewEnabled;
        UpdatePreview();
        Root.App?.Focus(Active.Editor);
    }

    private void UpdatePreview() {
        var buffer = Active;
        _previewMenu.IsEnabled = buffer.IsMarkdown;
        bool visible = buffer.IsMarkdown && buffer.PreviewEnabled;
        if (_previewPane.IsVisible != visible) {
            _previewPane.IsVisible = visible;
            _editorLayout.ColumnGap = visible ? 1 : 0;
            _editorLayout.ColumnDefinitions[1].Width = visible ? GridLength.Star(1) : GridLength.Fixed(0);
        }
        if (!visible) return;
        var key = (buffer, buffer.Editor.TextDocument.CurrentSnapshot.Version, buffer.Document.Path);
        if (key == _previewKey) {
            return;
        }

        _previewKey = key;
        string baseDirectory = buffer.Document.Path is { } path ? Path.GetDirectoryName(Path.GetFullPath(path, _workspaceDirectory)) ?? _workspaceDirectory : _workspaceDirectory;
        var visual = new fullscreen.Media.MarkdownView(buffer.Editor.Text ?? "", baseDirectory: baseDirectory);
        _previewPane.Content = new VStack(
            new TextBlock("Markdown preview"),
            new ScrollViewer(visual) { HorizontalScrollEnabled = false, VerticalAlignment = Align.Stretch }
        );
    }

    private void ToggleWrap() {
        var editor = Active.Editor;
        editor.WordWrap = !editor.WordWrap;
        Root.App?.Focus(editor);
        SetMessage(editor.WordWrap ? "Word wrap on" : "Word wrap off");
    }

    private void SetMessage(string message) {
        _message = message;
        _status.Text = message;
    }

    private void SelectLanguage() {
        var buffer = Active;
        var input = new TextBox(buffer.Language ?? "");
        Dialog? dialog = null;

        void Close() {
            dialog!.Close();
            Root.App?.Focus(buffer.Editor);
        }

        void Apply(string? language) {
            buffer.Language = string.IsNullOrWhiteSpace(language) ? null : language.Trim();
            buffer.RefreshHighlighting();
            _message = null;
            Close();
            UpdatePreview();
            UpdateStatus();
        }

        dialog = new Dialog {
            Title = new TextBlock("Editor language"),
            IsModal = true,
            Content = new VStack(
                new TextBlock("Enter a language id or file extension. Blank uses the filename."),
                input,
                new HStack(
                    new Button("Apply").Click(() => Apply(input.Text)),
                    new Button("Automatic").Click(() => Apply(null)),
                    new Button("Plain text").Click(() => Apply("plaintext")),
                    new Button("Cancel").Click(Close)
                ) { Spacing = 1 }
            )
        };
        dialog.KeyDown((_, e) => {
            if (e.Key == TerminalKey.Enter && ReferenceEquals(Root.App?.FocusedElement, input)) {
                Apply(input.Text);
                e.Handled = true;
            }
            else if (e.Key == TerminalKey.Escape) {
                Close();
                e.Handled = true;
            }
        });
        dialog.Show();
        Root.App?.Focus(input);
    }

    private void PromptPath(string title, string initial, Action<string> accepted) {
        Dialog? dialog = null; var input = new TextBox(initial); var error = new TextBlock("");
        void Apply() {
            try { string path = Path.GetFullPath(input.Text ?? "", _workspaceDirectory); accepted(path); dialog!.Close(); Root.App?.Focus(Active.Editor); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { error.Text = ex.Message; }
        }
        dialog = new Dialog { Title = new TextBlock(title), IsModal = true, Width = Math.Max(24, Math.Min(90, Root.Bounds.Width - 4)),
            Content = new VStack(input, error, new HStack(new Button("Continue").Click(Apply), new Button("Cancel").Click(() => { dialog!.Close(); Root.App?.Focus(Active.Editor); }))) };
        dialog.KeyDown((_, e) => { if (e.Key == TerminalKey.Enter) { Apply(); e.Handled = true; } else if (e.Key == TerminalKey.Escape) { dialog.Close(); Root.App?.Focus(Active.Editor); e.Handled = true; } });
        dialog.Show(); Root.App?.Focus(input);
    }
    private void ConfirmClose(Action close) {
        Dialog? dialog = null;
        dialog = new Dialog { Title = new TextBlock("Unsaved changes"), IsModal = true, Content = new VStack(new TextBlock("Close without saving? Use Save or Done / return to keep your edits."),
            new HStack(new Button("Keep editing").Click(() => { dialog!.Close(); Root.App?.Focus(Active.Editor); }), new Button("Close without saving").Click(() => { dialog!.Close(); close(); }))) };
        dialog.KeyDown((_, e) => { if (e.Key == TerminalKey.Escape) { dialog.Close(); Root.App?.Focus(Active.Editor); e.Handled = true; } }); dialog.Show();
    }
    private void CloseBuffer() => CloseBuffer(Active);
    private void CloseBuffer(Buffer buffer) {
        if (Busy || !_buffers.Contains(buffer)) return;
        void Close() {
            if (_buffers.Count == 1) {
                Add(new(""));
            }
            CloseTab(buffer);
        }
        if (buffer.Modified) ConfirmClose(Close); else Close();
    }
    public void RequestClose() { if (Busy) { _status.Text = "Wait for the file operation to finish."; return; } if (_buffers.Any(buffer => buffer.Modified)) ConfirmClose(() => _exit = true); else _exit = true; }
    public void Accept() { if (!_passThru || Busy) return; Accepted = true; _exit = true; }
    private (int Index, string Text, string? Path, int Line, int Column, bool Busy, bool Modified, int Count, string? Language) _last;
    private void UpdateStatus() {
        var editor = Active.Editor;
        var state = (ActiveIndex, editor.Text ?? "", Active.Document.Path, editor.Line, editor.Column, Busy, Active.Modified, _buffers.Count, Active.EffectiveLanguage);
        if (_last == state) return; _last = state;
        string title = Active.Document.Path is { } path ? Path.GetRelativePath(_workspaceDirectory, Path.GetFullPath(path, _workspaceDirectory)) : "Untitled";
        string breadcrumb = FileReader.Sanitize(title).Replace(Path.DirectorySeparatorChar.ToString(), " › ", StringComparison.Ordinal);
        _title.Text = $"{breadcrumb} · {ActiveIndex + 1}/{_buffers.Count}{(Active.Modified ? " ●" : "")}";
        if (!Busy) _status.Text = _message ?? "";
    }
    public bool Tick() {
        if (!_hasFocused && Root.App is { } app) {
            app.Focus(Active.Editor);
            _hasFocused = true;
        }

        while (_completed.TryDequeue(out var action)) {
            action();
        }

        UpdateWorkspace();
        RefreshTabLabels();
        Active.UpdateHighlighting(Environment.TickCount64);
        UpdatePreview();
        UpdateStatus();
        RefreshStatusActions();
        UpdateCompletion();
        return !_exit;
    }
    public void SetMinimal(bool minimal) {
        _minimal = minimal;
        _top.IsVisible = _statusBar.IsVisible = !minimal;
        _layout.RowDefinitions[0].Height = GridLength.Fixed(minimal ? 0 : 1);
        _layout.RowDefinitions[2].Height = GridLength.Fixed(minimal ? 0 : 1);
        _tabs.IsVisible = !minimal;
        _editorLayout.RowDefinitions[0].Height = GridLength.Fixed(minimal ? 0 : 1);
        UpdateWorkspaceLayout();
    }
    public void Dispose() { if (_disposed) return; _disposed = true; _stop.Cancel(); try { _worker.GetAwaiter().GetResult(); DisposeCompletion(); } finally { _stop.Dispose(); } }
}
