using System.Runtime.InteropServices.JavaScript;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

public partial class App {
    private const string DraftKey = "fullscreen-designer.layout-draft.v1";
    [Reactive] private partial TuiDocument? recoverableDraft { get; set; }
    [Reactive] private partial string? draftNotice { get; set; }
    private string? lastStoredLayout;
    private bool draftStorageUnavailable;

    private async Task StoreDraft(bool firstRender) {
        if (draftStorageUnavailable) {
            return;
        }

        try {
            if (firstRender) {
                lastStoredLayout = json;
                string? draft = await Browser.Get("localStorage.getItem", DraftKey);
                if (!string.IsNullOrEmpty(draft) && draft != lastStoredLayout) {
                    recoverableDraft = TuiDocument.FromJson(draft);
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
        }
        catch (JSException) {
            ReportUnavailableDraftStorage();
        }
    }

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
        draftStorageUnavailable = true;
        draftNotice = "Browser draft recovery is unavailable. Copy the layout JSON to keep your work.";
    }
}
