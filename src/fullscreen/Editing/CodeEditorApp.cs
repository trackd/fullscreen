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
        internal bool IsMarkdown => LanguageIs("md") || LanguageIs("markdown");
        internal bool IsPowerShell => LanguageIs("powershell") || LanguageIs("ps1") || LanguageIs("psm1") || LanguageIs("psd1") || LanguageIs("pwsh");
        private bool LanguageIs(string name) => EffectiveLanguage.AsSpan().TrimStart('.').Equals(name, StringComparison.OrdinalIgnoreCase);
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

        private string _baseline = editor.Text ?? "";
        private int _comparedVersion = -1;
        private bool _textModified;
        public string Baseline {
            get => _baseline;
            internal set { _baseline = value; _comparedVersion = -1; }
        }
        public bool WasSaved { get; internal set; }
        internal string EncodingName { get; set; } = document.EncodingName;
        internal string LineEndingName { get; set; } = document.LineEndingName;
        public bool Modified {
            get {
                int version = Editor.TextDocument.Version;
                if (_comparedVersion != version) {
                    _textModified = (Editor.Text ?? "") != Baseline;
                    _comparedVersion = version;
                }
                return _textModified || EncodingName != Document.EncodingName || LineEndingName != Document.LineEndingName;
            }
        }
    }
    private readonly List<Buffer> _buffers = [];
    public IReadOnlyList<Buffer> Buffers => _buffers;
    public int ActiveIndex { get; private set; }
    public Buffer Active => _buffers[ActiveIndex];
    private readonly GridCell _host = new() { Row = 1, Column = 0, HorizontalAlignment = Align.Stretch, VerticalAlignment = Align.Stretch };
    private readonly Grid _editorLayout = new() { HorizontalAlignment = Align.Stretch, VerticalAlignment = Align.Stretch };
    private readonly Border _previewPane;
    private (Buffer? Buffer, long Version, string? Path, string Workspace) _previewKey;
    private (Buffer? Buffer, long Version, string? Path, string Workspace) _pendingPreview;
    private long _previewDue;
    private fullscreen.Media.MarkdownView? _markdownView;
    private ScrollViewer? _markdownScroll;
    internal const int PreviewIdleMilliseconds = 250;
    private MenuItem _previewMenu = null!;
    private readonly TextBlock _status = new("");
    private readonly TextBlock _title = new("");
    private readonly MenuBar _menuBar;
    private readonly EditorKeyBindings _keyBindings;
    private readonly RemoteEditorStore? _remoteStore;
    private readonly Button _paletteButton;
    public bool HandlesMinimalShortcut => true;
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

    internal CodeEditorApp(IEnumerable<EditorDocument> documents, string? language, int indentationSize, bool useTab, bool noLineNumber, bool passThru, int line, int column, string workspace, bool vim = false, EditorKeyBindings? keyBindings = null, RemoteEditorStore? remoteStore = null) {
        _remoteStore = remoteStore;
        _workspaceNodes = new(remoteStore?.PathComparer ?? FileManagerModel.PathComparer);
        _keyBindings = keyBindings ?? new();
        _vim = vim;
        _language = language; _indentationSize = indentationSize; _useTab = useTab; _noLineNumber = noLineNumber; _passThru = passThru;
        var menu = _menuBar = CreateMenus();
        _top = new Grid { ColumnGap = 2, HorizontalAlignment = Align.Stretch };
        _top.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        _top.ColumnDefinitions.Add(new() { Width = GridLength.Star(1) });
        _top.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        _top.ColumnDefinitions.Add(new() { Width = GridLength.Fixed(3) });
        _top.RowDefinitions.Add(new() { Height = GridLength.Fixed(1) });
        _top.Cells.Add(new(menu) { Row = 0, Column = 0 });
        _top.Cells.Add(new(_title) { Row = 0, Column = 1 });
        _paletteButton = new Button("Actions").Click(CommandPalette);
        _paletteButton.SetStyle(XenoAtom.Terminal.UI.Styling.ButtonStyle.Default with { ShowBorder = false, Padding = new(0) });
        _top.Cells.Add(new(_paletteButton) { Row = 0, Column = 2 });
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
        if (_buffers.Count == 0) Add(NewDocument());
        Activate(0);
        var snapshot = Active.Editor.TextDocument.CurrentSnapshot;
        var initialLine = snapshot.GetLine(Math.Clamp(line - 1, 0, snapshot.LineCount - 1));
        Active.Editor.CaretIndex = initialLine.Start + Math.Clamp(column - 1, 0, initialLine.Length);
        UpdateStatus();
        RefreshStatusActions();
        RegisterEditorShortcuts();
    }

    internal void OnEditorTextInput(TextInputEventArgs e) {
        if (ReferenceEquals(Root.App?.FocusedElement, Active.Editor)) Active.Vim?.OnTextInput(e);
    }

    internal void OnEditorKeyDown(KeyEventArgs e) {
        if (ReferenceEquals(Root.App?.FocusedElement, Active.Editor)) Active.Vim?.OnKeyDown(e);
    }
    private MenuBar CreateMenus() {
        var file = Menu("File",
            new(ShortcutLabel("New", "New"), NewBuffer),
            new(ShortcutLabel("Open…", "Open"), Open),
            new(ShortcutLabel("Save", "Save"), () => Save()),
            new(ShortcutLabel("Save as…", "SaveAs"), () => Save(true)),
            new(ShortcutLabel("Close buffer", "CloseBuffer"), CloseBuffer));
        if (_passThru) {
            file.Items.Add(new MenuItem(ShortcutLabel("Return buffers", "Return"), Accept));
        }
        file.Items.Add(MenuItem.Separator());
        file.Items.Add(new MenuItem(ShortcutLabel("Quit", "Quit"), RequestClose));

        var bar = new MenuBar { MinHeight = 1, MaxHeight = 1 };
        bar.Items.Add(file);
        bar.Items.Add(Menu("Edit",
            new(ShortcutLabel("PowerShell completion", "Completion"), () => _completed.Enqueue(() => {
                Root.App?.Focus(Active.Editor);
                RequestCompletion(true);
            })),
            new("Undo                 Ctrl+Z", () => Active.Vim?.Undo()),
            new("Redo                 Ctrl+Y", () => Active.Vim?.Redo()),
            new(ShortcutLabel("Find", "Find"), () => Active.Editor.OpenFind()),
            new(ShortcutLabel("Replace", "Replace"), () => Active.Editor.OpenReplace()),
            new(ShortcutLabel("Format PowerShell", "Format"), FormatPowerShell)));
        _previewMenu = new MenuItem(ShortcutLabel("Markdown preview", "MarkdownPreview"), TogglePreview) { IsEnabled = false };
        bar.Items.Add(Menu("View",
            new(ShortcutLabel("Quick Open", "QuickOpen"), QuickOpen),
            new(ShortcutLabel("Command Palette", "CommandPalette"), CommandPalette),
            new(ShortcutLabel("Language…", "Language"), SelectLanguage),
            new(ShortcutLabel("Toggle word wrap", "WordWrap"), ToggleWrap),
            _previewMenu,
            new(ShortcutLabel("Toggle workspace", "Workspace"), ToggleWorkspace),
            new(ShortcutLabel("Toggle minimal view", "Minimal"), () => SetMinimal(!_minimal)),
            new("Change workspace…", ChangeWorkspace),
            new("Refresh workspace", RefreshWorkspace)));
        bar.Items.Add(Menu("Buffers",
            new(ShortcutLabel("Previous", "PreviousBuffer"), () => Switch(-1)),
            new(ShortcutLabel("Next", "NextBuffer"), () => Switch(1))));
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
        Command[] nativeSearchCommands = [.. editor.Commands.Where(command => command.Id is "TextEditor.Find" or "TextEditor.Replace" or "TextEditor.GoToLine")];
        foreach (var command in nativeSearchCommands) {
            editor.Commands.Remove(command);
        }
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
            ("undo", '\u001a', buffer.Vim.Undo), ("redo", '\u0019', buffer.Vim.Redo), ("vim-redo", '\u0012', buffer.Vim.Redo),
            ("undo", 'Z', buffer.Vim.Undo), ("redo", 'Y', buffer.Vim.Redo), ("vim-redo", 'R', buffer.Vim.Redo)
        }) {
            editor.AddCommand(new Command {
                Id = "fullscreen.editor." + id + "." + (int)character, LabelMarkup = id, Gesture = new KeyGesture(character, TerminalModifiers.Ctrl),
                CanExecute = _ => id == "undo" ? buffer.Vim.CanUndo : buffer.Vim.CanRedo && (id != "vim-redo" || buffer.Vim.Enabled),
                Execute = _ => { execute(); _completionObserved = (buffer, editor.TextDocument.CurrentSnapshot.Version, editor.CaretIndex); CancelCompletion(); }
            });
        }
        _buffers.Add(buffer);
        AddTab(buffer);
    }
    private void Activate(int index) { ActiveIndex = index; SelectTab(index); _message = null; _host.Content = Active.Editor; _revealActiveFile = true; Root.App?.Focus(Active.Editor); UpdatePreview(); UpdateStatus(); }
    public void Switch(int delta) { if (_buffers.Count > 1) Activate((ActiveIndex + delta % _buffers.Count + _buffers.Count) % _buffers.Count); }
    private EditorDocument NewDocument() => _remoteStore is null ? new("") : EditorDocument.NewRemote(_remoteStore);
    public void NewBuffer() { if (Busy) return; if (_buffers.Count >= 16) { SetMessage("At most 16 buffers can be open."); return; } Add(NewDocument()); Activate(_buffers.Count - 1); }
    private void RunIo(Func<Task<Action>> work) {
        if (Busy) return;
        _busy = true; _message = null; SetStatus("Working…");
        _worker = Task.Run(async () => {
            try { var apply = await work().ConfigureAwait(false); _completed.Enqueue(() => { _busy = false; SetStatus(""); apply(); }); }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
            catch (Exception error) { _completed.Enqueue(() => { _busy = false; SetMessage("ERROR · " + FileReader.Sanitize(error.Message)); }); }
        });
    }
    private void Open() {
        if (Busy) return;
        PromptPath("Open file (missing files start a new buffer)", _workspaceDirectory + (_remoteStore?.Separator ?? Path.DirectorySeparatorChar), OpenFile);
    }
    internal void OpenFile(string path) {
        if (Busy) return;
        path = _remoteStore is null ? Path.GetFullPath(path) : _remoteStore.Combine(_workspaceDirectory, path);
        int existing = _buffers.FindIndex(buffer => (_remoteStore?.PathComparer ?? FileManagerModel.PathComparer).Equals(buffer.Document.Path, path));
        if (existing >= 0) { Activate(existing); return; }
        if (_buffers.Count >= 16) { SetMessage("At most 16 buffers can be open."); return; }
        RunIo(async () => {
            var document = _remoteStore is null
                ? await EditorDocument.OpenAsync(path, _stop.Token).ConfigureAwait(false)
                : await EditorDocument.OpenRemoteAsync(_remoteStore, path, _stop.Token).ConfigureAwait(false);
            return () => {
                int duplicate = _buffers.FindIndex(buffer => (_remoteStore?.PathComparer ?? FileManagerModel.PathComparer).Equals(buffer.Document.Path, document.Path));
                if (duplicate >= 0) { Activate(duplicate); return; }
                Add(document);
                Activate(_buffers.Count - 1);
            };
        });
    }
    public void Save(bool saveAs = false) {
        if (Busy) return;
        var buffer = Active;
        if (saveAs || buffer.Document.Path is null) { PromptPath("Save as · existing destinations are not overwritten", buffer.Document.Path ?? (_remoteStore?.Combine(_workspaceDirectory, "untitled.txt") ?? Path.Combine(_workspaceDirectory, "untitled.txt")), path => SaveTo(buffer, path)); return; }
        SaveTo(buffer, buffer.Document.Path);
    }
    private void SaveTo(Buffer buffer, string path) {
        string text = buffer.Editor.Text ?? "";
        string encoding = buffer.EncodingName;
        string? ending = buffer.LineEndingName == buffer.Document.LineEndingName ? null : buffer.LineEndingName == "LF" ? "\n" : "\r\n";
        RunIo(async () => {
            var saved = await buffer.Document.SaveAsync(text, path, encoding, ending, _stop.Token).ConfigureAwait(false);
            return () => {
                bool changedPath = !(_remoteStore?.PathComparer ?? FileManagerModel.PathComparer).Equals(buffer.Document.Path, saved.Path);
                buffer.Document = saved; buffer.Baseline = text; buffer.WasSaved = true;
                buffer.EncodingName = saved.EncodingName; buffer.LineEndingName = saved.LineEndingName;
                if (changedPath) { buffer.RefreshHighlighting(); RefreshWorkspace(); }
                SetMessage("Saved · " + FileReader.Sanitize(path)); UpdateStatus();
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
            buffer.Vim!.ApplyCompletionEdit(0, buffer.Editor.TextDocument.CurrentSnapshot.Length, formatted);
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
        bool visibilityChanged = _previewPane.IsVisible != visible;
        if (visibilityChanged) {
            _previewPane.IsVisible = visible;
            _editorLayout.ColumnGap = visible ? 1 : 0;
            _editorLayout.ColumnDefinitions[1].Width = visible ? GridLength.Star(1) : GridLength.Fixed(0);
        }
        if (!visible) return;
        var key = (buffer, buffer.Editor.TextDocument.CurrentSnapshot.Version, buffer.Document.Path, _workspaceDirectory);
        if (key == _previewKey) {
            return;
        }
        bool sameDocument = ReferenceEquals(buffer, _previewKey.Buffer) && buffer.Document.Path == _previewKey.Path && _workspaceDirectory == _previewKey.Workspace;
        if (sameDocument && !visibilityChanged) {
            if (key != _pendingPreview) {
                _pendingPreview = key;
                _previewDue = Environment.TickCount64 + PreviewIdleMilliseconds;
                return;
            }
            if (Environment.TickCount64 < _previewDue) return;
        }
        _previewKey = _pendingPreview = key;
        string baseDirectory = buffer.Document.Path is { } path ? _remoteStore?.Parent(path) ?? Path.GetDirectoryName(Path.GetFullPath(path, _workspaceDirectory)) ?? _workspaceDirectory : _workspaceDirectory;
        if (_markdownView is null) {
            _markdownView = new fullscreen.Media.MarkdownView(buffer.Editor.Text ?? "", baseDirectory: baseDirectory) { AllowLocalImages = _remoteStore is null };
            _markdownScroll = new ScrollViewer(_markdownView) { HorizontalScrollEnabled = false, VerticalAlignment = Align.Stretch };
            _previewPane.Content = new VStack(new TextBlock("Markdown preview"), _markdownScroll);
        }
        else {
            _markdownView.BaseDirectory = baseDirectory;
            _markdownView.Text = buffer.Editor.Text ?? "";
            if (!sameDocument) _markdownScroll!.VerticalOffset = 0;
        }
    }

    private void ToggleWrap() {
        var editor = Active.Editor;
        editor.WordWrap = !editor.WordWrap;
        Root.App?.Focus(editor);
        SetMessage(editor.WordWrap ? "Word wrap on" : "Word wrap off");
    }

    private void SetMessage(string message) {
        _message = message;
        SetStatus(message);
    }

    private (string Path, string Target)? _remoteLinkHint;
    internal void SetRemoteLinkHint(string path, string target) {
        _remoteLinkHint = (path, target);
        SetStatus("");
    }

    private void SetStatus(string message) {
        string? target = Active.Document.LinkTarget;
        if (_remoteLinkHint is { } hint && Active.Document.Path == hint.Path) {
            target = hint.Target;
        }
        if (target is null) {
            _status.Text = message;
            return;
        }
        string link = "Link → " + FileReader.Sanitize(target);
        _status.Text = message.Length == 0 ? link : link + " · " + message;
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
            try { string path = _remoteStore is null ? Path.GetFullPath(input.Text ?? "", _workspaceDirectory) : _remoteStore.Combine(_workspaceDirectory, input.Text ?? ""); accepted(path); dialog!.Close(); Root.App?.Focus(Active.Editor); }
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
                Add(NewDocument());
            }
            CloseTab(buffer);
        }
        if (buffer.Modified) ConfirmClose(Close); else Close();
    }
    public void RequestClose() { if (Busy) { SetStatus("Wait for the file operation to finish."); return; } if (_buffers.Any(buffer => buffer.Modified)) ConfirmClose(() => _exit = true); else _exit = true; }
    public void Accept() { if (!_passThru || Busy) return; Accepted = true; _exit = true; }
    private (int Index, string? Path, int Line, int Column, bool Busy, bool Modified, int Count, string? Language) _last;
    private void UpdateStatus() {
        var editor = Active.Editor;
        var state = (ActiveIndex, Active.Document.Path, editor.Line, editor.Column, Busy, Active.Modified, _buffers.Count, Active.EffectiveLanguage);
        if (_last == state) return; _last = state;
        string title = Active.Document.Path is { } path ? _remoteStore is null ? Path.GetRelativePath(_workspaceDirectory, Path.GetFullPath(path, _workspaceDirectory)) : _remoteStore.Relative(_workspaceDirectory, path) : "Untitled";
        string breadcrumb = FileReader.Sanitize(title).Replace((_remoteStore?.Separator ?? Path.DirectorySeparatorChar).ToString(), " › ", StringComparison.Ordinal);
        _title.Text = $"{breadcrumb} · {ActiveIndex + 1}/{_buffers.Count}{(Active.Modified ? " ●" : "")}";
        if (!Busy) SetStatus(_message ?? "");
    }
    public bool Tick() {
        if (!_hasFocused && Root.App is { } app) {
            // The global quit gesture runs before editor commands and bypasses the unsaved-changes dialog.
            app.RemoveGlobalCommand(TerminalApp.DefaultQuitCommandId);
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
