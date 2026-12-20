using fullscreen.Files;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Commands;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Input;

namespace fullscreen.Editing;

public sealed partial class CodeEditorApp {
    private void Choose(string title, IEnumerable<string> values, Action<string> accept, int preferredWidth = 40) {
        string[] choices = [.. values];
        var input = new TextBox("") { HorizontalAlignment = Align.Stretch };
        var list = new ListBox<string>(choices) { MinHeight = Math.Clamp(choices.Length, 1, preferredWidth > 40 ? 8 : 4), MaxHeight = 12, HorizontalAlignment = Align.Stretch };
        Dialog? dialog = null;
        void Close() { dialog!.Close(); Root.App?.Focus(Active.Editor); }
        void Apply() {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= list.Items.Count) return;
            string value = list.Items[list.SelectedIndex];
            Close();
            accept(value);
            RefreshStatusActions();
        }
        void Filter() {
            string query = input.Text ?? "";
            list.Items.Clear();
            foreach (string value in choices.Where(value => value.Contains(query, StringComparison.OrdinalIgnoreCase))) list.Items.Add(value);
            list.SelectedIndex = list.Items.Count > 0 ? 0 : -1;
        }
        input.TextInput((_, e) => { if (e.RoutingPhase != RoutingPhase.Preview) _completed.Enqueue(Filter); });
        input.KeyDown((_, e) => {
            if (e.RoutingPhase != RoutingPhase.Preview && e.Key is TerminalKey.Backspace or TerminalKey.Delete) _completed.Enqueue(Filter);
        });
        dialog = new Dialog {
            Title = new TextBlock(title), IsModal = true, Width = Math.Min(preferredWidth, Math.Max(12, Root.Bounds.Width - 4)),
            Content = new VStack(input, list, new HStack(new Button("Select").Click(Apply), new Button("Cancel").Click(Close)))
        };
        void Move(int direction) {
            if (list.Items.Count > 0) list.SelectedIndex = Math.Clamp(list.SelectedIndex + direction, 0, list.Items.Count - 1);
        }
        foreach (var target in new Visual[] { input, list }) {
            foreach (var (key, label, action) in new (TerminalKey, string, Action)[] {
                (TerminalKey.Enter, "Select", Apply), (TerminalKey.Escape, "Cancel", Close),
                (TerminalKey.Up, "Previous item", () => Move(-1)), (TerminalKey.Down, "Next item", () => Move(1))
            }) {
                target.AddCommand(new Command { Id = "fullscreen.editor.choose." + key, LabelMarkup = label, Gesture = new KeyGesture(key), Execute = _ => action() });
            }
        }
        dialog.Show(); Root.App?.Focus(input);
    }

    private void QuickOpen() {
        if (Busy) return;
        string root = _workspaceDirectory;
        RunIo(() => {
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System };
            var files = new List<string>();
            var pending = new Queue<string>();
            pending.Enqueue(root);
            options.RecurseSubdirectories = false;
            while (pending.TryDequeue(out string? directory) && files.Count < 10000) {
                _stop.Token.ThrowIfCancellationRequested();
                files.AddRange(Directory.EnumerateFiles(directory, "*", options).Take(10000 - files.Count).Select(path => Path.GetRelativePath(root, path)));
                foreach (string child in Directory.EnumerateDirectories(directory, "*", options)) {
                    if (Path.GetFileName(child) is not (".git" or ".local" or "node_modules" or "bin" or "obj")) pending.Enqueue(child);
                }
            }
            string[] sorted = [.. files.OrderBy(path => path.Count(character => character == Path.DirectorySeparatorChar))
                .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)];
            return Task.FromResult<Action>(() => Choose("Quick Open", sorted, path => OpenFile(Path.Combine(root, path)), preferredWidth: 72));
        });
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
