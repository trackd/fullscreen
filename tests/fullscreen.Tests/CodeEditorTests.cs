using XenoAtom.Terminal.UI.Rendering;
using fullscreen.Editing;

namespace fullscreen.Tests;

[TestClass]
public sealed class CodeEditorTests {
    [TestMethod]
    [DataRow(80, 24)]
    [DataRow(120, 40)]
    public void EditorUsesAllRowsBetweenTheMenuAndStatusBar(int columns, int rows) {
        using var app = new CodeEditorApp([new("first line", "script.ps1")], Environment.CurrentDirectory);
        var chrome = new fullscreen.Hosting.FullscreenChrome(app, fullscreen.Themes.ThemePalette.Default);
        string rendered = string.Join('\n', VisualSnapshotRenderer.Render(chrome, columns, rows).ToMarkupLines());
        Assert.AreEqual(0, app.Active.Editor.Bounds.X, $"normal bounds {app.Active.Editor.Bounds}");
        Assert.AreEqual(1, app.Active.Editor.Bounds.Y);
        Assert.AreEqual(columns, app.Active.Editor.Bounds.Width);
        Assert.AreEqual(rows - 2, app.Active.Editor.Bounds.Height);
        Assert.DoesNotContain("Read-only preview", rendered);

        app.TogglePreview();
        rendered = string.Join('\n', VisualSnapshotRenderer.Render(chrome, columns, rows).ToMarkupLines());
        Assert.AreEqual(1, app.Active.Editor.Bounds.Y);
        Assert.AreEqual(rows - 2, app.Active.Editor.Bounds.Height);
        Assert.IsLessThan(columns, app.Active.Editor.Bounds.Width);
        Assert.Contains("Read-only preview", rendered);

        using var minimal = new CodeEditorApp([new("first line", "script.ps1")], Environment.CurrentDirectory);
        minimal.SetMinimal(true);
        var minimalChrome = new fullscreen.Hosting.FullscreenChrome(minimal, fullscreen.Themes.ThemePalette.Default);
        VisualSnapshotRenderer.Render(minimalChrome, columns, rows);
        Assert.AreEqual(0, minimal.Active.Editor.Bounds.Y);
        Assert.AreEqual(rows, minimal.Active.Editor.Bounds.Height);
    }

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
