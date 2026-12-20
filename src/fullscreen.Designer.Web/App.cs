using System.Runtime.InteropServices.JavaScript;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

public partial class App {
    private static IReadOnlyList<TuiControlInfo> Controls => TuiControlCatalog.Sorted;
    private static string[] PreviewThemes { get; } = [.. fullscreen.Themes.ThemeCatalog.Names];
    private const int MaxPreviewDimension = 512;
    private const int MaxPreviewCells = 65_536;
    private const int DefaultCellWidth = 10;
    private const int DefaultCellHeight = 20;
    private const int MinCellWidth = 4;
    private const int MinCellHeight = 8;
    private const int MaxCellSize = 64;

    [Reactive] private partial string search { get; set; }
    [Reactive] internal partial int columns { get; set; }
    [Reactive] internal partial int rows { get; set; }
    [Reactive] internal partial int cellWidth { get; set; }
    [Reactive] internal partial int cellHeight { get; set; }
    [Reactive] internal partial string previewTheme { get; set; }
    [Reactive] private partial string? previewSizeError { get; set; }
    [Reactive] internal partial bool interactWithPreview { get; set; }
    [Reactive] internal partial bool showLayoutGuides { get; set; }
    [Reactive] private partial bool showJson { get; set; }
    [Reactive] internal partial bool valid { get; set; }
    [Reactive] internal partial string json { get; set; }
    [Reactive] internal partial string script { get; set; }
    [Reactive] private partial string status { get; set; }
    [Reactive] private partial bool showImport { get; set; }
    [Reactive] private partial string importText { get; set; }
    [Reactive] private partial string importError { get; set; }
    [Reactive] private partial string? workspaceConflict { get; set; }
    private bool WorkspaceBlocked => showTemplates || showImport || recoverableDraft is not null || waitingForWorkspace;
    [Reactive] private partial bool waitingForWorkspace { get; set; }
    [Reactive] private partial string? workspaceLoadError { get; set; }

    private static string ControlLabel(string type) => type switch {
        "VStack" => "Vertical stack",
        "HStack" => "Horizontal stack",
        "TextBox" => "Text input",
        "TextArea" => "Text area",
        "CheckBox" => "Checkbox",
        _ => type
    };

    private static string ControlIcon(string type) => type switch {
        "VStack" => "☷",
        "HStack" => "▥",
        "Text" => "Aa",
        "TextBox" or "TextArea" => "I",
        "Button" => "↵",
        "CheckBox" => "☑",
        _ => "▣"
    };

    private bool MatchesSearch(TuiControlInfo control) =>
        ControlLabel(control.Name).Contains(search, StringComparison.OrdinalIgnoreCase)
        || control.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
        || control.Category.Contains(search, StringComparison.OrdinalIgnoreCase);

    private TuiNode[] SelectionAncestors() {
        var ancestors = new Stack<TuiNode>();
        for (var node = ParentOf(document.Root, selected); node is not null; node = ParentOf(document.Root, node)) {
            ancestors.Push(node);
        }
        return [.. ancestors];
    }

    private void ResizePreview(int nextColumns, int nextRows) {
        if (nextColumns is < 1 or > MaxPreviewDimension || nextRows is < 1 or > MaxPreviewDimension
            || nextColumns * nextRows > MaxPreviewCells) {
            previewSizeError = "Use 1–512 columns and rows, up to 65,536 cells in total.";
            return;
        }

        columns = nextColumns;
        rows = nextRows;
        previewSizeError = null;
        checkProblems = showProblems;
        AdvancePractice();
    }

    private void ResetCellSize() {
        cellWidth = DefaultCellWidth;
        cellHeight = DefaultCellHeight;
    }

    internal void SelectPreviewControl(string id) {
        if (Nodes(document.Root).FirstOrDefault(node => node.Id == id) is { } node) {
            Select(node);
        }
    }

    private void NewLayout() => SetDocument(new TuiDocument {
        Title = "Untitled TUI",
        Root = new TuiNode { Id = "root", Type = "VStack", Spacing = 1 }
    });

    private void LoadContactForm() => UseTemplate(Templates[0]);

    private void SetDocument(TuiDocument layout) {
        if (document is not null) {
            Remember();
        }

        document = layout;
        selected = document.Root;
        Refresh();
    }

    private void Refresh() {
        Touch(layoutVersion);
        checkProblems = showProblems;
        AdvancePractice();
        try {
            json = document.ToJson();
            valid = true;
            RefreshOutput();
        }
        catch (ArgumentException error) {
            valid = false;
            status = error.Message;
        }
    }

    private void ShowFormat(bool layoutJson) {
        showJson = layoutJson;
        RefreshOutput();
    }

    private (int Version, string Theme)? powerShellSourceKey;

    private void EnsurePowerShellSource() {
        var key = (layoutVersion.Peek(), previewTheme);
        if (powerShellSourceKey == key) return;
        script = TuiScriptExporter.Generate(current, null, previewTheme);
        powerShellSourceKey = key;
    }

    private void RefreshOutput() {
        if (!valid) return;
        checkProblems = showProblems;
        try {
            if ((!showJson && !NativeOnly) || (InVsCode && previewOpened)) EnsurePowerShellSource();
            RefreshNativeSource();
            status = InPractice ? "Practice edits are temporary." : InVsCode ? "Use VS Code Save to write the layout."
                : showJson ? "Paste this JSON into the designer to reopen the layout."
                : NativeOnly ? "Copy into a .cs file and run it with .NET."
                : "Copy into a .ps1 file and run it with fullscreen installed.";
        }
        catch (ArgumentException error) {
            status = error.Message;
            valid = false;
        }
    }

    private async Task Copy() {
        try {
            await CopyText(showJson ? json : NativeOnly ? nativeSource ?? "" : script);
            status = showJson ? "Layout JSON copied." : NativeOnly ? "C# copied." : "PowerShell copied.";
        }
        catch (JSException) {
            status = "Clipboard unavailable. Select and copy the code from the pane.";
        }
    }

    private static Task CopyText(string text) =>
        Browser.InvokeVoidAsync(InVsCode ? "fullscreenEditor.copy" : "navigator.clipboard.writeText", text);

    private async Task CopyRecoveredLayout() {
        await Browser.InvokeVoidAsync("fullscreenEditor.copy", json);
        status = "Layout JSON copied.";
    }

    private async Task ReloadWorkspaceLayout() => await Browser.InvokeVoidAsync("fullscreenEditor.reload");

    private async Task ApplyRecoveredLayout() {
        if (!InPractice && valid && workspaceConflict is not null) {
            await Browser.InvokeVoidAsync("fullscreenEditor.retry", json);
        }
    }

    private async Task PreviewPowerShell() {
        EnsurePowerShellSource();
        previewOpened = true;
        previewSource = script;
        await Browser.InvokeVoidAsync("fullscreenEditor.powerShell", "previewPowerShell", script);
    }

    private async Task OpenCompanionScript() {
        string layoutName = await Browser.Get("fullscreenEditor.layoutName");
        string source = TuiScriptExporter.Generate(document, layoutName, previewTheme);
        await Browser.InvokeVoidAsync("fullscreenEditor.powerShell", "openCompanion", source);
    }

    private Dictionary<string, string>? importFiles;
    private string? importFileName;
    [Reactive] private partial bool readingImport { get; set; }
    private int importRevision;

    private void OpenImport(bool edit) {
        importRevision++;
        importFiles = null;
        importFileName = null;
        readingImport = false;
        editingJson = edit;
        importText = edit ? Snapshot().Json : "";
        importError = "";
        showImport = true;
    }

    private async Task ReadLayoutFiles() {
        var revision = ++importRevision;
        readingImport = true;
        importError = "";
        importFiles = null;
        importFileName = null;
        importText = "";
        string[] selection = Browser.FileNames();
        try {
            if (selection.Length is < 1 or > 2) {
                throw new ArgumentException("Select one layout, or a linked script and its layout.");
            }
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < selection.Length; index++) {
                string file = selection[index];
                if (Path.GetExtension(file).ToLowerInvariant() is not (".json" or ".psd1" or ".ps1")) {
                    throw new ArgumentException("Select a JSON, PSD1, or fullscreen-generated PS1 file.");
                }
                if (!files.TryAdd(file, await Browser.ReadFile(index, LayoutImport.MaximumFileSize))) {
                    throw new ArgumentException("Select files with distinct names.");
                }
            }
            if (revision == importRevision && showImport) {
                string? scriptFile = files.Keys.FirstOrDefault(name => name.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase));
                if (files.Count == 2 && (scriptFile is null || files.Keys.Count(name => name.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase)) != 1)) {
                    throw new ArgumentException("Select one script and its linked layout file.");
                }
                importFiles = files;
                importFileName = scriptFile ?? files.Keys.Single();
                importText = files[importFileName];
            }
        }
        catch (Exception error) when (error is ArgumentException or IOException or InvalidOperationException or JSException) {
            if (revision == importRevision && showImport) {
                importError = error.Message;
            }
        }
        finally {
            if (revision == importRevision) {
                readingImport = false;
            }
        }
    }

    private void HandleImportKey(DomEvent key) {
        if (key.Key == "Escape") {
            showImport = false;
        }
    }

    private void Import() {
        try {
            var layout = editingJson ? TuiDocument.FromJson(importText) : LayoutImport.Read(importText, importFiles, importFileName);
            SetDocument(layout);
            showImport = false;
        }
        catch (ArgumentException error) {
            importError = error.Message;
        }
    }

    private static IEnumerable<TuiNode> Nodes(TuiNode root) {
        yield return root;
        foreach (var child in root.Children) {
            foreach (var descendant in Nodes(child)) {
                yield return descendant;
            }
        }
    }

    private static TuiNode? ParentOf(TuiNode root, TuiNode node) =>
        Nodes(root).FirstOrDefault(candidate => candidate.Children.Contains(node));
}
