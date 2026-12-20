using NetWasm.UI;
using NetWasm.UI.Reactive;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

public partial class App {
    [Reactive] internal partial bool NativeOnly { get; set; }
    [Reactive] private partial string? nativeSource { get; set; }
    [Reactive] private partial string? nativeExportError { get; set; }

    private bool ShowNativeCode => NativeOnly && !showJson;
    private (int Version, string Theme)? nativeSourceKey;

    private void RefreshNativeSource() {
        if (ShowNativeCode || (NativeOnly && showProblems)) {
            var key = (layoutVersion.Peek(), previewTheme);
            if (nativeSourceKey == key) return;
            nativeSource = null;
            nativeExportError = null;
            try {
                nativeSource = XenoAtomSource.Generate(current, fullscreen.Themes.ThemeCatalog.Load(previewTheme));
            }
            catch (ArgumentException error) {
                nativeExportError = error.Message;
            }
            nativeSourceKey = key;
        }
    }

    private async Task OpenNativeSource() {
        if (nativeSource is not null) {
            await Browser.InvokeVoidAsync("fullscreenEditor.openCSharp", nativeSource);
        }
    }
}
