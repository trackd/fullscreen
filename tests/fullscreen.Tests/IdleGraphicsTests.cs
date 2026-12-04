using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using fullscreen.Charts;
using fullscreen.Custom;
using fullscreen.Files;
using fullscreen.Hosting;
using XenoAtom.Terminal;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Hosting;
using XenoAtom.Terminal.UI.Controls;

namespace fullscreen.Tests;

[TestClass]
[DoNotParallelize]
public sealed partial class IdleGraphicsTests {
    [GeneratedRegex("\x1b_G(?<body>.*?)\x1b\\\\", RegexOptions.Singleline)]
    private static partial Regex KittyCommands();
    [GeneratedRegex("[A-Za-z0-9+/]{128,}={0,2}")]
    private static partial Regex LeakedBase64();

    [TestMethod]
    public async Task IdleCompactInspectorDoesNotForceEmptyGraphicsFrames() {
        using var application = new CustomTuiApp(new TuiDocument { Root = new TuiNode { Id = "text", Type = "Text", Text = "Static" } });
        var chrome = new FullscreenChrome(application, fullscreen.Themes.ThemePalette.Default);
        await using var ui = new DesignerUxTests.UiSession(chrome, () => chrome.UpdateDiagnostics(ChartRenderer.Native, null));
        ui.Key(TerminalKey.F12, () => TerminalOverlayBounds.DebugVisible(ui.App));
        ui.Tick();
        ui.Tick();
        Assert.IsFalse(TerminalOverlayBounds.NativeDebugVisible(ui.App));
        using var presenter = new SixelChartPresenter(TerminalGraphicsCapabilities.None, new TerminalPixelMetrics(960, 640, 8, 16, 120, 40));
        var context = (TerminalGraphicsPresentContext)Activator.CreateInstance(typeof(TerminalGraphicsPresentContext), BindingFlags.Instance | BindingFlags.NonPublic,
            null, [ui.App, ui.App.Terminal, TerminalHostKind.Fullscreen, new Rectangle(0, 0, 120, 40), 0, default(Rectangle), TerminalGraphicsTextFrameKind.None], null)!;
        Assert.IsFalse(presenter.HasPendingOutput([], context), "An open compact inspector must not force empty graphics writes on idle ticks.");
        GraphicsCommandBuffer empty = [];
        for (int i = 0; i < 10; i++) {
            presenter.HasPendingOutput(empty, context);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) {
            presenter.HasPendingOutput(empty, context);
        }
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before, "Empty graphics polling must not traverse the visual tree or allocate.");
    }

    [TestMethod]
    public async Task CompleteKittyFramesStayFramedWhileDiagnosticsChanges() {
        string path = System.IO.Path.GetFullPath("../../../../../docs/images/controls.png", AppContext.BaseDirectory);
        byte[] source = File.ReadAllBytes(path);
        var previousCapabilities = ImagePreview.Capabilities;
        var capabilities = new TerminalGraphicsCapabilities {
            PreferredProtocol = TerminalGraphicsProtocol.Kitty,
            SupportedProtocols = [TerminalGraphicsProtocol.Kitty],
            SupportState = TerminalGraphicsSupportState.Confirmed,
            SupportsStaticImages = true
        };
        ImagePreview.Capabilities = capabilities;
        try {
            using var backend = new InMemoryTerminalBackend(new TerminalSize(120, 40), new TerminalCapabilities {
                AnsiEnabled = true, Graphics = capabilities, ColorLevel = TerminalColorLevel.TrueColor,
                IsOutputRedirected = false, IsInputRedirected = false
            });
            var options = new TerminalOptions { ImplicitStartInput = true };
            options.Graphics.DisableProbing = true;
            options.Graphics.PreferredProtocol = TerminalGraphicsProtocol.Kitty;
            using var session = Terminal.Open(backend, options, force: true);
            using var application = new CustomTuiApp(new TuiDocument {
                Title = "", Root = new TuiNode { Id = "scroll", Type = "ScrollViewer", VerticalAlignment = "Stretch", Children = [
                    new TuiNode { Id = "stack", Type = "VStack", Children = [
                        new TuiNode { Id = "picture", Type = "Image", Path = path, Protocol = "Kitty", Width = 24, Height = 12 },
                        new TuiNode { Id = "filler", Type = "Text", Text = "Below image", Height = 80 }
                    ] }
                ] }
            });
            var chrome = new FullscreenChrome(application, fullscreen.Themes.ThemePalette.Default);
            using var presenter = new SixelChartPresenter(capabilities, new TerminalPixelMetrics(960, 640, 8, 16, 120, 40)) { ImagesOnly = true };
            await using var app = new TerminalApp(chrome, session.Instance, new TerminalAppOptions {
                HostKind = TerminalHostKind.Fullscreen, GraphicsPresenter = presenter, EnableMouse = true
            });
            var tick = typeof(TerminalApp).GetMethod("Tick", BindingFlags.Instance | BindingFlags.NonPublic)!;
            long time = Stopwatch.GetTimestamp();
            void Tick() {
                chrome.UpdateDiagnostics(ChartRenderer.Native, presenter);
                time += Stopwatch.Frequency / 60;
                tick.Invoke(app, [time]);
            }
            typeof(TerminalApp).GetMethod("BeginRun", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(app, null);
            try {
                Tick();
                Assert.IsGreaterThan(0, presenter.GetDiagnosticsSnapshot().LastCommandCount);
                backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.F12 });
                Tick();
                Tick();
                for (int i = 0; i < 20; i++) {
                    backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.F12, Modifiers = TerminalModifiers.Shift });
                    app.RequestFullRender();
                    int frameStart = backend.GetOutText().Length;
                    Tick();
                    Assert.IsTrue(backend.GetOutText()[frameStart..].Contains("\x1b_Ga=T", StringComparison.Ordinal),
                        "Every terminal clear must restore retained images after the text renderer resets its diff state.");
                }
                int before = backend.GetOutText().Length;
                for (int i = 0; i < 20; i++) {
                    backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.F12, Modifiers = TerminalModifiers.Shift });
                    Tick();
                }
                Assert.IsFalse(backend.GetOutText()[before..].Contains("\x1b_G", StringComparison.Ordinal), "Changing an unrelated inspector must not retransmit retained Kitty images.");
                var scroll = (ScrollViewer)application.Controls["scroll"];
                for (int i = 0; i < 50; i++) {
                    scroll.VerticalOffset = 5;
                    Tick();
                    Assert.AreEqual(5, scroll.VerticalOffset);
                    scroll.VerticalOffset = 0;
                    Tick();
                }
                string wire = backend.GetOutText();
                var picture = (ImagePreview)application.Controls["picture"];
                Assert.IsTrue(app.IsGraphicsPresentationEnabled);
                Assert.IsNotNull(picture.Payload, string.Join(" ", picture.EnumerateVisualsDepthFirst().OfType<XenoAtom.Terminal.UI.Controls.TextBlock>().Select(text => text.Text)));
                var encoded = new StringBuilder();
                int transmissions = 0;
                foreach (Match command in KittyCommands().Matches(wire)) {
                    string body = command.Groups["body"].Value;
                    int separator = body.IndexOf(';');
                    if (separator < 0) {
                        continue;
                    }
                    Assert.DoesNotContain("\x1b", body);
                    string header = body[..separator];
                    if (header.Contains("a=T", StringComparison.Ordinal)) {
                        Assert.AreEqual(0, encoded.Length, "A previous image upload was left incomplete.");
                    }
                    encoded.Append(body.AsSpan(separator + 1));
                    if (header.Contains("m=0", StringComparison.Ordinal)) {
                        CollectionAssert.AreEqual(source, Convert.FromBase64String(encoded.ToString()));
                        encoded.Clear();
                        transmissions++;
                    }
                }
                Assert.IsGreaterThanOrEqualTo(71, transmissions, "Each of the 20 clears and 50 returns from clipping must restore the image.");
                Assert.IsGreaterThanOrEqualTo(50, KittyCommands().Matches(wire).Count(command => command.Value.Contains("a=d", StringComparison.Ordinal)),
                    "Scrolling must exercise actual placement deletion, not just text repainting.");
                Assert.AreEqual(0, encoded.Length);
                Assert.IsFalse(LeakedBase64().IsMatch(KittyCommands().Replace(wire, "")), "Image data escaped outside its APC commands.");
            }
            finally {
                typeof(TerminalApp).GetMethod("EndRun", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(app, null);
            }
        }
        finally {
            ImagePreview.Capabilities = previousCapabilities;
        }
    }
}
