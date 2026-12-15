using fullscreen.Custom;
using Microsoft.JSInterop;

namespace fullscreen.Designer.Web;

public partial class App : IDisposable {
    private DotNetObjectReference<App>? editorReference;
    private string? synchronizedJson;
    private bool workspaceReady;
    private bool previewOpened;
    private string? previewSource;
    private string? pendingPracticeDocument;
    private string? pendingPracticeConflict;

    protected override async Task OnInitializedAsync() {
        waitingForWorkspace = true;
        editorReference = DotNetObjectReference.Create(this);
        LoadWorkspaceDocument(await Browser.InvokeAsync<string>("fullscreenEditor.attach", editorReference));
    }

    [JSInvokable]
    public void LoadWorkspaceDocument(string text) {
        if (InPractice) {
            pendingPracticeDocument = text;
            return;
        }
        workspaceConflict = null;
        workspaceLoadError = null;
        try {
            string selection = selected.Id;
            document = TuiDocument.FromJson(text);
            selected = Nodes(document.Root).FirstOrDefault(node => node.Id == selection) ?? document.Root;
            undo.Clear();
            redo.Clear();
            Refresh();
            synchronizedJson = json;
            workspaceReady = true;
            waitingForWorkspace = false;
        }
        catch (ArgumentException error) {
            workspaceReady = false;
            waitingForWorkspace = true;
            showTemplates = false;
            showImport = false;
            importRevision++;
            valid = false;
            workspaceLoadError = $"Fix the layout in VS Code's text editor. {error.Message}";
        }
        StateHasChanged();
    }

    [JSInvokable]
    public void ShowWorkspaceConflict(string message) {
        if (InPractice) {
            pendingPracticeConflict = message;
            return;
        }
        workspaceConflict = $"{message} Your designer layout is still available.";
        StateHasChanged();
    }

    [JSInvokable]
    public void ClearWorkspaceConflict() {
        pendingPracticeConflict = null;
        workspaceConflict = null;
        StateHasChanged();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender) {
        await AfterDesignerRender(firstRender);
        if (InPractice) {
            return;
        }
        if (workspaceReady && valid && synchronizedJson != json) {
            synchronizedJson = json;
            await Browser.InvokeVoidAsync("fullscreenEditor.update", json);
        }
        if (previewOpened && valid && previewSource != script) {
            previewSource = script;
            await Browser.InvokeVoidAsync("fullscreenEditor.powerShell", "updatePowerShell", script);
        }
    }

    public void Dispose() {
        editorReference?.Dispose();
        GC.SuppressFinalize(this);
    }
}
