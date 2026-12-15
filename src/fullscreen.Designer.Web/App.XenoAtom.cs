using fullscreen.Custom;
using Microsoft.JSInterop;

namespace fullscreen.Designer.Web;

public partial class App {
    private bool NativeOnly { get; set; }
    private string? nativeSource;
    private string? nativeExportError;

    private bool ShowNativeCode => NativeOnly && !showJson;

    private void RefreshNativeSource() {
        nativeSource = null;
        nativeExportError = null;
#if FULLSCREEN_VSCODE_DESIGNER
        if (ShowNativeCode || (NativeOnly && showProblems)) {
            try {
                nativeSource = XenoAtomSource.Generate(document, fullscreen.Themes.ThemeCatalog.Load(previewTheme));
            }
            catch (ArgumentException error) {
                nativeExportError = error.Message;
            }
        }
#endif
    }

    private async Task OpenNativeSource() {
        if (nativeSource is not null) {
            await Browser.InvokeVoidAsync("fullscreenEditor.openCSharp", nativeSource);
        }
    }
}
