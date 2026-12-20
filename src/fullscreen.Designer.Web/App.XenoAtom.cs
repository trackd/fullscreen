using NetWasm.UI;
using NetWasm.UI.Reactive;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

public partial class App {
    [Reactive] internal partial bool NativeOnly { get; set; }
    [Reactive] private partial string? nativeSource { get; set; }
    [Reactive] private partial string? nativeExportError { get; set; }

    private bool ShowNativeCode => NativeOnly && !showJson;

    private void RefreshNativeSource() {
        nativeSource = null;
        nativeExportError = null;
        if (ShowNativeCode || (NativeOnly && showProblems)) {
            try {
                nativeSource = XenoAtomSource.Generate(document, fullscreen.Themes.ThemeCatalog.Load(previewTheme));
            }
            catch (ArgumentException error) {
                nativeExportError = error.Message;
            }
        }
    }

    private async Task OpenNativeSource() {
        if (nativeSource is not null) {
            await Browser.InvokeVoidAsync("fullscreenEditor.openCSharp", nativeSource);
        }
    }
}
