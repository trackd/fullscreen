using fullscreen.Custom;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace fullscreen.Designer.Web;

public partial class App {
    private static IReadOnlyList<TuiControlInfo> Controls => TuiControlCatalog.Sorted;
    private const int MaxPreviewDimension = 512;
    private const int MaxPreviewCells = 65_536;
    private const int DefaultCellWidth = 10;
    private const int DefaultCellHeight = 20;
    private const int MinCellWidth = 4;
    private const int MinCellHeight = 8;
    private const int MaxCellSize = 64;

    private TuiDocument document = null!;
    private TuiNode selected = null!;
    private string search = "";
    private int columns = 60;
    private int rows = 24;
    private int cellWidth = DefaultCellWidth;
    private int cellHeight = DefaultCellHeight;
    private string previewTheme = "Default";
    private string? previewSizeError;
    private bool interactWithPreview;
    private bool showLayoutGuides;
    private bool showJson;
    private bool valid;
    private string json = "";
    private string script = "";
    private string status = "";
    private bool showImport;
    private string importText = "";
    private string importError = "";
    private string? workspaceConflict { get; set; }
    private bool WorkspaceBlocked => showTemplates || showImport || recoverableDraft is not null || waitingForWorkspace;
    private bool waitingForWorkspace { get; set; }
    private string? workspaceLoadError { get; set; }
#if FULLSCREEN_VSCODE_DESIGNER
    private static bool HasWorkspacePowerShell => true;
#else
    private static bool HasWorkspacePowerShell => false;
#endif

    protected override void OnInitialized() => LoadContactForm();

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

    private Stack<TuiNode> SelectionAncestors() {
        var ancestors = new Stack<TuiNode>();
        for (var node = ParentOf(document.Root, selected); node is not null; node = ParentOf(document.Root, node)) {
            ancestors.Push(node);
        }
        return ancestors;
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

    private void SelectPreviewControl(string id) {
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
        checkProblems = showProblems;
        AdvancePractice();
        try {
            json = document.ToJson();
            script = TuiScriptExporter.Generate(document, null, previewTheme);
            RefreshNativeSource();
            valid = true;
#if FULLSCREEN_VSCODE_DESIGNER
            status = "Use VS Code Save to write the layout.";
#else
            status = showJson ? "Paste this JSON into the designer to reopen the layout." :
                "Copy into a .ps1 file and run it with fullscreen installed.";
#endif
            if (InPractice) {
                status = "Practice edits are temporary.";
            }
        }
        catch (ArgumentException error) {
            valid = false;
            status = error.Message;
        }
    }

    private void ShowFormat(bool layoutJson) {
        showJson = layoutJson;
        Refresh();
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

    private async Task CopyText(string text) {
#if FULLSCREEN_VSCODE_DESIGNER
        await Browser.InvokeVoidAsync("fullscreenEditor.copy", text);
#else
        await Browser.InvokeVoidAsync("navigator.clipboard.writeText", text);
#endif
    }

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
#if FULLSCREEN_VSCODE_DESIGNER
        previewOpened = true;
        previewSource = script;
#endif
        await Browser.InvokeVoidAsync("fullscreenEditor.powerShell", "previewPowerShell", script);
    }

    private async Task OpenCompanionScript() {
        string layoutName = await Browser.InvokeAsync<string>("fullscreenEditor.layoutName");
        string source = TuiScriptExporter.Generate(document, layoutName, previewTheme);
        await Browser.InvokeVoidAsync("fullscreenEditor.powerShell", "openCompanion", source);
    }

    private Dictionary<string, string>? importFiles;
    private string? importFileName;
    private bool readingImport;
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

    private async Task ReadLayoutFiles(InputFileChangeEventArgs selection) {
        var revision = ++importRevision;
        readingImport = true;
        importError = "";
        importFiles = null;
        importFileName = null;
        importText = "";
        try {
            if (selection.FileCount is < 1 or > 2) {
                throw new ArgumentException("Select one layout, or a linked script and its layout.");
            }
            var files = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in selection.GetMultipleFiles(2)) {
                if (Path.GetExtension(file.Name).ToLowerInvariant() is not (".json" or ".psd1" or ".ps1")) {
                    throw new ArgumentException("Select a JSON, PSD1, or fullscreen-generated PS1 file.");
                }
                await using var stream = file.OpenReadStream(LayoutImport.MaximumFileSize);
                using var reader = new StreamReader(stream);
                if (!files.TryAdd(file.Name, await reader.ReadToEndAsync())) {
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

    private void HandleImportKey(KeyboardEventArgs key) {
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
