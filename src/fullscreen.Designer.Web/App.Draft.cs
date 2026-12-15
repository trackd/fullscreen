using fullscreen.Custom;
using Microsoft.JSInterop;

namespace fullscreen.Designer.Web;

public partial class App {
    private const string DraftKey = "fullscreen-designer.layout-draft.v1";
    private TuiDocument? recoverableDraft;
    private string? draftNotice;
#if !FULLSCREEN_VSCODE_DESIGNER
    private string? lastStoredLayout;
    private bool draftStorageUnavailable;

    protected override async Task OnAfterRenderAsync(bool firstRender) {
        await AfterDesignerRender(firstRender);
        if (draftStorageUnavailable || InPractice) {
            return;
        }

        try {
            if (firstRender) {
                lastStoredLayout = json;
                string? draft = await Browser.InvokeAsync<string?>("localStorage.getItem", DraftKey);
                if (!string.IsNullOrEmpty(draft) && draft != lastStoredLayout) {
                    recoverableDraft = TuiDocument.FromJson(draft);
                    StateHasChanged();
                }
            }
            else if (recoverableDraft is null && valid && lastStoredLayout != json) {
                string layout = json;
                await Browser.InvokeVoidAsync("localStorage.setItem", DraftKey, layout);
                lastStoredLayout = layout;
            }
        }
        catch (ArgumentException) {
            await DiscardDraft();
            draftNotice = "The saved draft could not be opened.";
            StateHasChanged();
        }
        catch (JSException) {
            ReportUnavailableDraftStorage();
            StateHasChanged();
        }
    }
#endif

    private void RestoreDraft() {
        if (recoverableDraft is { } layout) {
            recoverableDraft = null;
            SetDocument(layout);
        }
    }

    private async Task DiscardDraft() {
        recoverableDraft = null;
        try {
            await Browser.InvokeVoidAsync("localStorage.removeItem", DraftKey);
        }
        catch (JSException) {
            ReportUnavailableDraftStorage();
        }
    }

    private void ReportUnavailableDraftStorage() {
#if !FULLSCREEN_VSCODE_DESIGNER
        draftStorageUnavailable = true;
#endif
        draftNotice = "Browser draft recovery is unavailable. Copy the layout JSON to keep your work.";
    }
}
