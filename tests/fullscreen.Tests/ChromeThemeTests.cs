using System.Collections;
using fullscreen.Hosting;
using fullscreen.Themes;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;

namespace fullscreen.Tests;

[TestClass]
[DoNotParallelize]
public sealed class ChromeThemeTests {
    private sealed class EmptyApp : IFullscreenApp {
        public Visual Root { get; } = new TextBlock("content");
        public bool Tick() => true;
        public void Dispose() { }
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
