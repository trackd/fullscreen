using System.Collections;
using fullscreen.Hosting;
using fullscreen.Themes;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal;

namespace fullscreen.Tests;

[TestClass]
[DoNotParallelize]
public sealed class ChromeThemeTests {
    private sealed class EmptyApp : IFullscreenApp {
        public Visual Root { get; } = new Button("content");
        public int CloseRequests;
        public void RequestClose() => CloseRequests++;
        public bool Tick() => true;
        public void Dispose() { }
    }

    [TestMethod]
    public async Task EscapeDismissesThePopupBeforeRequestingAppClose() {
        using var app = new EmptyApp();
        var chrome = new FullscreenChrome(app, ThemePalette.Default);
        await using var ui = new DesignerUxTests.UiSession(chrome, () => { }, 70, 20);
        ui.App.Focus(app.Root);
        var dialog = new Dialog { Title = new TextBlock("Details"), Content = new Button("Close") };
        dialog.Show();
        ui.Tick();
        ui.Key(TerminalKey.Escape, () => dialog.App is null);
        Assert.AreEqual(0, app.CloseRequests);
        ui.App.Focus(app.Root);
        ui.Key(TerminalKey.Escape, () => app.CloseRequests == 1);
        Assert.AreEqual(1, app.CloseRequests);
    }

    [TestMethod]
    public async Task ChromeFillsUnusedCanvasWithSelectedBackground() {
        using var app = new EmptyApp();
        var palette = ThemeCatalog.FromDictionary(new Hashtable {
            ["Background"] = "#123456",
            ["Foreground"] = "#ABCDEF"
        });
        var chrome = new FullscreenChrome(app, palette);
        await using var ui = new DesignerUxTests.UiSession(chrome, () => { }, 40, 10);
        Assert.AreEqual(palette.Background, ui.App.Root.GetTheme().Background);
        Assert.Contains("content", ui.Output);
    }
}
