using NetWasm.UI.Reactive;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

// What only the VS Code extension uses. editor.js runs before the Designer there, and not on the website.
public partial class App {
    private static readonly bool InVsCode = Browser.InVsCode();
    private string? synchronizedJson;
    private bool workspaceReady;
    private bool previewOpened;
    private string? previewSource;
    private string? pendingPracticeDocument;
    private string? pendingPracticeConflict;

    private async Task Attach() {
        string text = await Browser.AttachEditor();
        Scheduler.Batch(() => LoadWorkspaceDocument(text));
    }

    private void LoadWorkspaceDocument(string text) {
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
    }

    private void ShowWorkspaceConflict(string message) {
        if (InPractice) {
            pendingPracticeConflict = message;
            return;
        }
        workspaceConflict = $"{message} Your designer layout is still available.";
    }

    private void ClearWorkspaceConflict() {
        pendingPracticeConflict = null;
        workspaceConflict = null;
    }

    private void ClosePowerShellPreview() {
        previewOpened = false;
        previewSource = null;
    }

    private async Task UpdateEditor() {
        if (workspaceReady && valid && synchronizedJson != json) {
            synchronizedJson = json;
            await Browser.InvokeVoidAsync("fullscreenEditor.update", json);
        }
        if (previewOpened && valid && previewSource != script) {
            previewSource = script;
            await Browser.InvokeVoidAsync("fullscreenEditor.powerShell", "updatePowerShell", script);
        }
    }
}
