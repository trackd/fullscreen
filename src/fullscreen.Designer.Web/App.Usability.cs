using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

public partial class App {
    private sealed record DesignerProblem(string Message, string? ControlId = null, string? Property = null,
        int? Columns = null, int? Rows = null);
    private sealed record PracticeSession(TuiDocument Document, TuiNode Selection, LayoutSnapshot[] Undo, LayoutSnapshot[] Redo,
        int Columns, int Rows, int CellWidth, int CellHeight, bool Native, bool ShowJson, bool Interact, bool Guides,
        string Theme, string Search, string LayerSearch, string[] Collapsed);

    [Reactive] internal partial string layerSearch { get; set; }
    private readonly HashSet<string> collapsedLayers = new(StringComparer.OrdinalIgnoreCase);
    [Reactive] internal partial string? layerActionsId { get; set; }
    private bool revealLayer;
    private string? focusProperty;
    [Reactive] internal partial bool showProblems { get; set; }
    private bool checkProblems;
    [Reactive] private partial bool resultsCoverPresets { get; set; }
    private readonly List<DesignerProblem> problems = [];
    [Reactive] private partial PracticeSession? practice { get; set; }
    [Reactive] private partial int practiceStep { get; set; }
    [Reactive] private partial string handlerEvent { get; set; }

    private static readonly (string Name, int Columns, int Rows)[] TerminalSizes = [
        ("Compact", 60, 20), ("Standard", 80, 24), ("Wide", 120, 40)
    ];

    private bool InPractice => practice is not null;

    internal void Select(TuiNode node) {
        if (selected != node) {
            handlerEvent = "";
        }
        selected = node;
        if (!LayerTree.MatchesNode(node, layerSearch)) {
            layerSearch = "";
        }
        foreach (var ancestor in SelectionAncestors()) {
            collapsedLayers.Remove(ancestor.Id);
        }
        Touch(collapsedVersion);
        layerActionsId = null;
        revealLayer = true;
        checkProblems = showProblems;
    }

    internal void ToggleLayer(TuiNode node) {
        if (!collapsedLayers.Add(node.Id)) {
            collapsedLayers.Remove(node.Id);
        }
        Touch(collapsedVersion);
    }

    internal void OpenLayerActions(TuiNode node) {
        bool alreadyOpen = layerActionsId == node.Id;
        Select(node);
        layerActionsId = alreadyOpen ? null : node.Id;
    }

    internal void OnLayerKey(TuiNode node, DomEvent key) {
        if (key.Key == "ContextMenu" || (key.Shift && key.Key == "F10")) {
            OpenLayerActions(node);
        }
        else if (node != document.Root && key.Key == "Delete") {
            Select(node);
            Remove();
        }
        else if (node != document.Root && key.Shift && key.Key is ("ArrowUp" or "ArrowDown")) {
            Select(node);
            Move(key.Key == "ArrowUp" ? -1 : 1);
        }
    }

    private void ToggleProblems() {
        showProblems = !showProblems;
        checkProblems = showProblems;
        resultsCoverPresets = false;
        if (showProblems && valid && NativeOnly && showJson) {
            RefreshNativeSource();
        }
    }

    internal void PreviewLayoutChanged() => checkProblems = showProblems;

    private async Task AfterDesignerRender(bool firstRender) {
        if (firstRender) {
            Browser.StartWorkspace();
        }

        if (revealLayer) {
            revealLayer = false;
            await Browser.InvokeVoidAsync("fullscreenRevealLayer");
        }
        if (focusProperty is { } property) {
            focusProperty = null;
            await Browser.InvokeVoidAsync("fullscreenRevealProperty", property);
        }
        if (!showProblems || !checkProblems) {
            return;
        }
        checkProblems = false;
        resultsCoverPresets = false;
        CollectProblems();
    }

    private void CheckPresets() {
        Touch(problemsVersion);
        checkProblems = false;
        CollectProblems(includeClipping: false);
        resultsCoverPresets = true;
        if (valid && terminalPreview is { } preview) {
            try {
                foreach (var item in preview.CheckPresetClipping(document.Root, TerminalSizes)) {
                    problems.Add(new($"{item.Id} may be clipped at {item.Columns} × {item.Rows}.",
                        item.Id, item.Property, item.Columns, item.Rows));
                }
            }
            catch (Exception exception) when (exception is not OutOfMemoryException) {
                problems.Add(new($"Could not check the presets: {exception.InnerException?.Message ?? exception.Message}"));
            }
        }
    }

    private void CollectProblems(bool includeClipping = true) {
        problems.Clear();
        Touch(problemsVersion);
        if (!valid) {
            problems.Add(new(status, Nodes(document.Root).FirstOrDefault(node =>
                status.Contains($"'{node.Id}'", StringComparison.OrdinalIgnoreCase))?.Id));
        }
        else {
            if (NativeOnly && nativeExportError is { Length: > 0 } exportError) {
                problems.Add(new(exportError, Nodes(document.Root).FirstOrDefault(node =>
                    exportError.Contains($"'{node.Id}'", StringComparison.OrdinalIgnoreCase))?.Id));
            }
            if (terminalPreview is { } preview) {
                if (preview.PreviewError is { } previewError) {
                    problems.Add(new(previewError));
                }
                if (includeClipping) {
                    foreach (var item in preview.ClippedControls(document.Root)) {
                        problems.Add(new($"{item.Id} may be clipped at {columns} × {rows}.", item.Id, item.Property, columns, rows));
                    }
                }
            }
        }
    }

    private void SelectProblem(DesignerProblem problem) {
        if (Nodes(document.Root).FirstOrDefault(node => node.Id == problem.ControlId) is { } node) {
            interactWithPreview = false;
            if (problem.Columns is { } width && problem.Rows is { } height && (width != columns || height != rows)) {
                ResizePreview(width, height);
            }
            Select(node);
            terminalPreview?.RevealSelection(node);
            focusProperty = problem.Property;
        }
    }

    private void StartPractice() {
        if (InPractice || WorkspaceBlocked || workspaceConflict is not null) {
            return;
        }
        practice = new(document, selected, [.. undo], [.. redo], columns, rows, cellWidth, cellHeight, NativeOnly,
            showJson, interactWithPreview, showLayoutGuides, previewTheme, search, layerSearch, [.. collapsedLayers]);
        document = ReadTemplate(Templates[0]);
        document.Title = "Practice contact form";
        document.Root.Children.Add(new TuiNode { Id = "practiceActions", Type = "HStack" });
        selected = document.Root;
        NativeOnly = false;
        showJson = false;
        interactWithPreview = false;
        layerSearch = "";
        search = "";
        collapsedLayers.Clear();
        Touch(collapsedVersion);
        layerActionsId = null;
        handlerEvent = "";
        undo.Clear();
        redo.Clear();
        practiceStep = 0;
        ResizePreview(80, 24);
        Refresh();
    }

    private void ExitPractice() {
        if (practice is not { } saved) {
            return;
        }
        practice = null;
        document = saved.Document;
        selected = saved.Selection;
        NativeOnly = saved.Native;
        showJson = saved.ShowJson;
        showLayoutGuides = saved.Guides;
        interactWithPreview = saved.Interact;
        previewTheme = saved.Theme;
        search = saved.Search;
        cellWidth = saved.CellWidth;
        cellHeight = saved.CellHeight;
        layerSearch = saved.LayerSearch;
        collapsedLayers.Clear();
        Touch(collapsedVersion);
        collapsedLayers.UnionWith(saved.Collapsed);
        layerActionsId = null;
        handlerEvent = "";
        undo.Clear();
        undo.AddRange(saved.Undo);
        redo.Clear();
        redo.AddRange(saved.Redo);
        ResizePreview(saved.Columns, saved.Rows);
        Refresh();
        if (pendingPracticeDocument is { } changed) {
            pendingPracticeDocument = null;
            LoadWorkspaceDocument(changed);
        }
        if (pendingPracticeConflict is { } conflict) {
            pendingPracticeConflict = null;
            ShowWorkspaceConflict(conflict);
        }
    }

    private void AdvancePractice() {
        if (!InPractice) {
            return;
        }
        if (practiceStep == 0 && Nodes(document.Root).Count(node => node.Type == "Button") > 1) {
            practiceStep = 1;
        }
        if (practiceStep == 1 && document.Root.Children.FirstOrDefault(node => node.Id == "practiceActions")?
            .Children.Any(node => node.Type == "Button") == true) {
            practiceStep = 2;
        }
        if (practiceStep == 2 && columns <= 60) {
            practiceStep = 3;
        }
    }

    private string[] SelectedEvents => [.. TuiControlCatalog.Get(selected.Type).Events.Where(kind => kind != "Expand" || selected.Lazy)];

    private static string SizeRule(int? size, string alignment, string unit) =>
        size is { } cells ? $"{cells} {unit} fixed"
            : alignment.Equals("Stretch", StringComparison.OrdinalIgnoreCase) ? "stretches within the parent" : "sizes to content";

    private string? SelectedGridColumn() {
        var cell = selected.Type == "GridCell" ? selected : ParentOf(document.Root, selected);
        if (cell?.Type != "GridCell" || ParentOf(document.Root, cell) is not { Type: "Grid" } grid
            || !grid.Options.TryGetValue("Columns", out var tracks) || tracks.ValueKind != JsonValueKind.Array) {
            return null;
        }
        int column = cell.Options.TryGetValue("Column", out var index)
            && index.ValueKind == JsonValueKind.Number && index.TryGetInt32(out int parsed) ? parsed : 0;
        if (column < 0 || column >= tracks.GetArrayLength()) {
            return null;
        }
        string track = tracks[column].ToString();
        return track.EndsWith('*') ? $"Grid column {column + 1} shares remaining width ({track})."
            : track.Equals("Auto", StringComparison.OrdinalIgnoreCase) ? $"Grid column {column + 1} sizes to content."
            : $"Grid column {column + 1} is fixed at {track} cells.";
    }

    private string HandlerStub => TuiScriptExporter.ControlHandlerStub(selected, handlerEvent).TrimEnd();

    private async Task CopyHandler() {
        try {
            await CopyText(HandlerStub);
            status = "Handler stub copied.";
        }
        catch (JSException) {
            status = "Clipboard unavailable. Select and copy the handler stub.";
        }
    }

    private async Task OpenHandler() {
        string key = $"{selected.Id}:{handlerEvent}";
        EnsurePowerShellSource();
        previewOpened = true;
        previewSource = script;
        await Browser.InvokeVoidAsync("fullscreenEditor.openHandler", key, script);
    }
}
