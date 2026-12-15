using XenoAtom.Terminal.UI.Rendering;
using fullscreen.Editing;

namespace fullscreen.Tests;

[TestClass]
public sealed class CodeEditorTests {
    [TestMethod]
    public void EditorPreviewFallsBackToSourceWithoutTextMateAndLeavesTheEditorIntact() {
        using var app = new CodeEditorApp([new("fallback text", "example.txt")], Environment.CurrentDirectory, column: 3);
        app.TogglePreview();
        var visible = string.Join('\n', VisualSnapshotRenderer.Render(app.Root, 90, 25).ToMarkupLines());
        Assert.Contains("Read-only preview", visible);
        Assert.AreEqual(2, visible.Split("fallback text").Length - 1);
        app.TogglePreview();
        var hidden = string.Join('\n', VisualSnapshotRenderer.Render(app.Root, 90, 25).ToMarkupLines());
        Assert.DoesNotContain("Read-only preview", hidden);
        Assert.AreEqual(3, app.Active.Editor.Column);
        Assert.IsFalse(app.Active.Modified);
    }

    [TestMethod]
    [DataRow("profile.ps1", null, "powershell")]
    [DataRow("module.psm1", null, "powershell")]
    [DataRow("manifest.psd1", null, "powershell")]
    [DataRow("Main.CS", null, "csharp")]
    [DataRow("example.rs", null, ".rs")]
    [DataRow("settings.json", null, ".json")]
    [DataRow("Main.cs", "powershell", "powershell")]
    [DataRow("Main.cs", "plaintext", "plaintext")]
    [DataRow("README", null, null)]
    public void ResolvesFileLanguageAndExplicitOverrides(string path, string? language, string? expected) {
        Assert.AreEqual(expected, CodeEditorFactory.ResolveLanguage(path, language));
    }

    [TestMethod]
    public void SwitchingBufferLanguagePreservesTextAndCaret() {
        using var app = new CodeEditorApp([new("first\nsecond", "script.ps1")], Environment.CurrentDirectory, line: 2, column: 3);
        var buffer = app.Active;
        VisualSnapshotRenderer.Render(app.Root, 100, 25);
        Assert.AreEqual(2, buffer.Editor.Line);
        Assert.AreEqual(3, buffer.Editor.Column);

        buffer.Language = "csharp";
        buffer.RefreshHighlighting();
        Assert.AreEqual("csharp", buffer.EffectiveLanguage);

        buffer.Language = "plaintext";
        buffer.RefreshHighlighting();
        Assert.AreEqual("plaintext", buffer.EffectiveLanguage);

        buffer.Language = null;
        buffer.RefreshHighlighting();
        Assert.AreEqual("powershell", buffer.EffectiveLanguage);
        Assert.AreEqual("first\nsecond", buffer.Editor.Text);
        Assert.AreEqual(2, buffer.Editor.Line);
        Assert.AreEqual(3, buffer.Editor.Column);
        Assert.IsFalse(buffer.Modified);
    }
}
