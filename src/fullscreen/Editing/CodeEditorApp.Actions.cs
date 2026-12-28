using fullscreen.Files;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Commands;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Input;
using XenoAtom.Terminal.UI.Layout;

namespace fullscreen.Editing;

public sealed partial class CodeEditorApp {
    private const int ChoiceVisibleRows = 12;
    private const int QuickOpenIndexLifetimeMilliseconds = 10_000;
    private (string Root, string[] Files, long Created)? _quickOpenIndex;

    private void Choose(string title, IEnumerable<string> values, Action<string> accept, int preferredWidth = 40) {
        var choices = new EditorChoiceList(values);
        var input = new TextBox("") { HorizontalAlignment = Align.Stretch };
        int pageSize = Math.Clamp(Root.Bounds.Height - 8, 3, ChoiceVisibleRows);
        var list = new ListBox<string>() { MinHeight = Math.Clamp(choices.Matches.Count, 1, pageSize), MaxHeight = pageSize, HorizontalAlignment = Align.Stretch };
        var scrollbar = new VScrollBar { IsTabStop = false, ViewportSize = pageSize, LargeChange = pageSize };
        int offset = 0;
        bool updatingPage = false;
        var results = new Grid { HorizontalAlignment = Align.Stretch };
        results.ColumnDefinitions.Add(new() { Width = GridLength.Star(1) });
        results.ColumnDefinitions.Add(new() { Width = GridLength.Fixed(1) });
        results.RowDefinitions.Add(new() { Height = GridLength.Auto });
        results.Cells.Add(new(list) { Row = 0, Column = 0 });
        results.Cells.Add(new(scrollbar) { Row = 0, Column = 1 });
        Dialog? dialog = null;
        void Close() { dialog!.Close(); Root.App?.Focus(Active.Editor); }
        void Apply() {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= list.Items.Count) return;
            string value = list.Items[list.SelectedIndex];
            Close();
            accept(value);
            RefreshStatusActions();
        }
        void ShowPage(int start, int selected) {
            updatingPage = true;
            try {
                offset = start;
                list.Items.Clear();
                for (int index = start; index < Math.Min(start + pageSize, choices.Matches.Count); index++) list.Items.Add(choices.Matches[index]);
                list.SelectedIndex = selected - start;
                scrollbar.Maximum = Math.Max(0, choices.Matches.Count - pageSize);
                scrollbar.IsVisible = scrollbar.Maximum > 0;
                results.ColumnDefinitions[1].Width = GridLength.Fixed(scrollbar.IsVisible ? 1 : 0);
                if (scrollbar.Value != start) scrollbar.Value = start;
            }
            finally { updatingPage = false; }
        }
        void SelectChoice(int index) {
            if (choices.Matches.Count == 0) return;
            index = Math.Clamp(index, 0, choices.Matches.Count - 1);
            int start = Math.Clamp(offset, Math.Max(0, index - pageSize + 1), index);
            if (start != offset) ShowPage(start, index);
            else list.SelectedIndex = index - offset;
        }
        void Filter() {
            if (dialog?.App is not null && choices.Filter(input.Text ?? "")) ShowPage(0, 0);
        }
        ShowPage(0, 0);
        scrollbar.ValueChangedRouted += (_, _) => { if (!updatingPage && scrollbar.Value != offset) ShowPage(scrollbar.Value, scrollbar.Value); };
        results.PointerWheel((_, e) => {
            if (e.RoutingPhase != RoutingPhase.Preview || e.WheelDelta == 0) return;
            SelectChoice(offset + list.SelectedIndex + (e.WheelDelta > 0 ? -3 : 3));
            e.Handled = true;
        });
        input.TextInput((_, e) => { if (e.RoutingPhase != RoutingPhase.Preview) _completed.Enqueue(Filter); });
        input.KeyDown((_, e) => {
            if (e.RoutingPhase != RoutingPhase.Preview && e.Key is TerminalKey.Backspace or TerminalKey.Delete) _completed.Enqueue(Filter);
        });
        dialog = new Dialog {
            Title = new TextBlock(title), IsModal = true, Width = Math.Min(preferredWidth, Math.Max(12, Root.Bounds.Width - 4)),
            Content = new VStack(input, results, new HStack(new Button("Select").Click(Apply), new Button("Cancel").Click(Close)))
        };
        void Move(int direction) {
            SelectChoice(offset + list.SelectedIndex + direction);
        }
        foreach (var target in new Visual[] { input, list }) {
            foreach (var (key, label, action) in new (TerminalKey, string, Action)[] {
                (TerminalKey.Enter, "Select", Apply), (TerminalKey.Escape, "Cancel", Close),
                (TerminalKey.Up, "Previous item", () => Move(-1)), (TerminalKey.Down, "Next item", () => Move(1)),
                (TerminalKey.PageUp, "Previous page", () => Move(-pageSize)), (TerminalKey.PageDown, "Next page", () => Move(pageSize))
            }) {
                target.AddCommand(new Command { Id = "fullscreen.editor.choose." + key, LabelMarkup = label, Gesture = new KeyGesture(key), Execute = _ => action() });
            }
        }
        dialog.Show(); Root.App?.Focus(input);
    }

    private void QuickOpen() {
        if (Busy) return;
        string root = _workspaceDirectory;
        // The index contains literal workspace paths, including directories named "~".
        void OpenIndexed(string path) => OpenFile(_remoteStore?.Combine(root, path, expandHome: false) ?? Path.Combine(root, path));
        if (_quickOpenIndex is { } cached && cached.Root == root && Environment.TickCount64 - cached.Created < QuickOpenIndexLifetimeMilliseconds) {
            Choose("Quick Open", cached.Files, OpenIndexed, preferredWidth: 72);
            return;
        }
        if (_remoteStore is not null) {
            RunIo(async () => {
                string[] files = await _remoteStore.QuickOpenAsync(root, _stop.Token).ConfigureAwait(false);
                string[] sorted = [.. files.OrderBy(path => path.Count(character => character == _remoteStore.Separator)).ThenBy(path => path, _remoteStore.PathComparer)];
                return () => {
                    _quickOpenIndex = (root, sorted, Environment.TickCount64);
                    Choose("Quick Open", sorted, OpenIndexed, preferredWidth: 72);
                };
            });
            return;
        }
        RunIo(() => {
            var files = FindWorkspaceFiles(root, _stop.Token);
            string[] sorted = [.. files.OrderBy(path => path.Count(character => character == Path.DirectorySeparatorChar))
                .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)];
            return Task.FromResult<Action>(() => {
                _quickOpenIndex = (root, sorted, Environment.TickCount64);
                Choose("Quick Open", sorted, OpenIndexed, preferredWidth: 72);
            });
        });
    }

    internal static string[] FindWorkspaceFiles(string root, CancellationToken token) {
        var options = new EnumerationOptions {
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System
        };
        var files = new List<string>();
        var pending = new Queue<string>();
        pending.Enqueue(root);
        while (pending.TryDequeue(out string? directory) && files.Count < 10000) {
            token.ThrowIfCancellationRequested();
            files.AddRange(Directory.EnumerateFiles(directory, "*", options).Take(10000 - files.Count)
                .Select(path => Path.GetRelativePath(root, path)));
            foreach (string child in Directory.EnumerateDirectories(directory, "*", options)) {
                if (Path.GetFileName(child) is not (".git" or ".local" or "node_modules" or "bin" or "obj")) {
                    pending.Enqueue(child);
                }
            }
        }
        return [.. files];
    }

    private void CommandPalette() {
        var commands = new Dictionary<string, Action> {
            ["File: New"] = NewBuffer, ["File: Open"] = Open, ["File: Quick Open"] = QuickOpen,
            ["File: Save"] = () => Save(), ["File: Save As"] = () => Save(true), ["File: Close Buffer"] = CloseBuffer,
            ["File: Quit"] = RequestClose,
            ["Editor: Go to Line"] = () => Active.Editor.OpenGoToLine(), ["Editor: Find"] = () => Active.Editor.OpenFind(),
            ["Editor: Replace"] = () => Active.Editor.OpenReplace(), ["Editor: PowerShell Completion"] = () => RequestCompletion(true),
            ["Editor: Undo"] = () => Active.Vim?.Undo(), ["Editor: Redo"] = () => Active.Vim?.Redo(),
            ["Editor: Format PowerShell"] = FormatPowerShell, ["Editor: Select Language"] = SelectLanguage,
            ["Editor: Indentation"] = SelectIndentation, ["Editor: Encoding"] = SelectEncoding,
            ["Editor: Line Endings"] = SelectLineEnding, ["Editor: Toggle Word Wrap"] = ToggleWrap,
            ["View: Toggle Workspace"] = ToggleWorkspace, ["View: Markdown Preview"] = TogglePreview,
            ["View: Toggle Minimal View"] = () => SetMinimal(!_minimal),
            ["Buffers: Previous"] = () => Switch(-1), ["Buffers: Next"] = () => Switch(1)
        };
        if (_passThru) commands.Add("File: Return Buffers", Accept);
        Choose("Command Palette", commands.Keys, command => commands[command](), preferredWidth: 72);
    }
}
