using System.Runtime.InteropServices.JavaScript;

namespace fullscreen.Designer.Web;

/// <summary>Everything that crosses between C# and designer.bridge.mjs.</summary>
internal static class Browser {
    [JSImport("invoke", "designer.bridge")] private static extern Task<string> Invoke(string identifier, int count, string first, string second);
    [JSImport("inVsCode", "designer.bridge")] internal static extern bool InVsCode();
    [JSImport("draw", "designer.bridge")] internal static extern void Draw(int columns, int rows, int cellWidth, int cellHeight, byte[] cells, string graphemes);
    [JSImport("focusPreview", "designer.bridge")] internal static extern void FocusPreview();
    [JSImport("startWorkspace", "designer.bridge")] internal static extern void StartWorkspace();
    [JSImport("attachEditor", "designer.bridge")] internal static extern Task<string> AttachEditor();
    [JSImport("scheduleDraft", "designer.bridge")] internal static extern void ScheduleDraft(string key, string layout);
    [JSImport("cancelDraft", "designer.bridge")] internal static extern void CancelDraft();
    [JSImport("fileNames", "designer.bridge")] private static extern string FileNameList();
    [JSImport("readFile", "designer.bridge")] private static extern Task<string> ReadSelectedFile(int index, int maximum);
    [JSImport("report", "designer.bridge")] internal static extern void Report(string error);

    // The terminal preview installs a context that nothing pumps here, so an await that captured it would never resume.
    internal static void ReleaseContext() => SynchronizationContext.SetSynchronizationContext(null);

    internal static Task InvokeVoidAsync(string identifier, params string[] arguments) => Get(identifier, arguments);
    internal static Task<string> Get(string identifier, params string[] arguments) =>
        Invoke(identifier, arguments.Length, arguments.Length > 0 ? arguments[0] : "", arguments.Length > 1 ? arguments[1] : "");
    internal static string[] FileNames() => FileNameList() is { Length: > 0 } names ? names.Split('\0') : [];
    internal static async Task<string> ReadFile(int index, long maximum) {
        string text = await ReadSelectedFile(index, (int)maximum);
        return text.StartsWith('=') ? text[1..] : throw new IOException(text);
    }
}

internal sealed record PreviewMouse(double OffsetX, double OffsetY, double DeltaY, int Button, int Buttons, bool CtrlKey, bool ShiftKey, bool AltKey, bool MetaKey);
internal sealed record PreviewKey(string Key, bool CtrlKey, bool ShiftKey, bool AltKey, bool MetaKey);
