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
    [DataRow(false)]
    [DataRow(true)]
    public async Task UnrelatedChartUpdatesPreservePlaceholderCellsWithoutRetransmission(bool allowUpscale) {
        string path = System.IO.Path.GetTempFileName();
        File.WriteAllBytes(path, MediaRenderingTests.Png);
        var oldCapabilities = ImagePreview.Capabilities;
        var metrics = new TerminalPixelMetrics(640, 384, 8, 16, 80, 24);
        var capabilities = new TerminalGraphicsCapabilities {
            SupportState = TerminalGraphicsSupportState.Confirmed,
            SupportedProtocols = [TerminalGraphicsProtocol.Sixel, TerminalGraphicsProtocol.Kitty],
            SupportsStaticImages = true, PixelMetrics = metrics
        };
        ImagePreview.Capabilities = capabilities;
        try {
            using var backend = new InMemoryTerminalBackend(new TerminalSize(80, 24), new TerminalCapabilities {
                AnsiEnabled = true, Graphics = capabilities, ColorLevel = TerminalColorLevel.TrueColor,
                IsInputRedirected = false, IsOutputRedirected = false
            });
            var options = new TerminalOptions { ImplicitStartInput = true };
            options.Graphics.DisableProbing = true;
            using var session = Terminal.Open(backend, options, force: true);
            using var image = new ImagePreview(path) { Protocol = fullscreen.Media.ImageProtocol.Kitty, MinWidth = 20, MaxWidth = 20, AllowUpscale = allowUpscale };
            var chart = new Chart([1, 4, 2]) { MinWidth = 40, MaxWidth = 40, MinHeight = 16, MaxHeight = 16 };
            using var presenter = new SixelChartPresenter(capabilities, metrics) {
                Kitty = new(true, KittyFeatures.UnicodePlaceholders, KittyFeatures.UnicodePlaceholders), OutputTerminal = session.Instance
            };
            ChartPresenters.Register(session.Instance, presenter);
            await using var app = new TerminalApp(new HStack(image, chart), session.Instance,
                new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen, GraphicsPresenter = presenter });
            long time = Stopwatch.GetTimestamp();
            void Tick() {
                time += Stopwatch.Frequency / 60;
                typeof(TerminalApp).GetMethod("Tick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(app, [time]);
            }
            typeof(TerminalApp).GetMethod("BeginRun", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(app, null);
            try {
                Tick();
                Tick();
                var screen = new KittyScreen(80, 24);
                screen.Read(backend.GetOutText());
                Assert.AreEqual(allowUpscale, screen.HasPlaceholders, "A 1x1 PNG must keep native sizing unless cell-grid upscaling is explicitly allowed.");
                int start = backend.GetOutText().Length;
                chart.GraphKind = GraphKind.Step;
                Tick();
                Tick();
                string changed = backend.GetOutText()[start..];
                Assert.Contains("\x1bP", changed, "The chart must actually update its Sixel raster.");
                Assert.DoesNotContain("\x1b_Ga=t", changed);
                screen.Read(changed);
                Assert.AreEqual(allowUpscale, screen.HasPlaceholders, "An unrelated chart update must preserve the selected image path.");
            }
            finally {
                typeof(TerminalApp).GetMethod("EndRun", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(app, null);
            }
        }
        finally {
            ImagePreview.Capabilities = oldCapabilities;
            File.Delete(path);
        }
    }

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
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public async Task CompleteKittyFramesStayFramedWhileDiagnosticsChanges(int support) {
        bool placeholders = support is 1 or 3;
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
                        new TuiNode { Id = "picture", Type = "Image", Path = path, Protocol = "Kitty", Width = placeholders ? 96 : 24, Height = placeholders ? 32 : 12 },
                        new TuiNode { Id = "filler", Type = "Text", Text = "Below image", Height = 80 }
                    ] }
                ] }
            });
            var chrome = new FullscreenChrome(application, fullscreen.Themes.ThemePalette.Default);
            using var presenter = new SixelChartPresenter(capabilities, new TerminalPixelMetrics(960, 640, 8, 16, 120, 40)) {
                ImagesOnly = true, OutputTerminal = session.Instance,
                Kitty = support == 0 ? default : new(true, placeholders ? KittyFeatures.UnicodePlaceholders : KittyFeatures.None, KittyFeatures.UnicodePlaceholders)
            };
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
                void Capture(string name) {
                    if (placeholders && Environment.GetEnvironmentVariable("FULLSCREEN_KITTY_CAPTURE_DIR") is { Length: > 0 } directory) {
                        Directory.CreateDirectory(directory);
                        File.WriteAllText(System.IO.Path.Combine(directory, name + ".ansi"), backend.GetOutText());
                    }
                }
                Capture("full");
                backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.F12 });
                Tick();
                Tick();
                Capture("overlay");
                if (placeholders) {
                    var screen = new KittyScreen(120, 40);
                    screen.Read(backend.GetOutText());
                    var overlay = chrome.DiagnosticsBounds;
                    Assert.IsGreaterThan(0, overlay.Width);
                    Assert.IsFalse(screen.ContainsPlaceholders(overlay.X, overlay.Y, overlay.Width, overlay.Height), "Placeholder text must not overwrite the inspector.");
                    Assert.IsTrue(screen.HasPlaceholders, "The visible image outside the overlay must remain.");
                }
                for (int i = 0; i < 20; i++) {
                    backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.F12, Modifiers = TerminalModifiers.Shift });
                    app.RequestFullRender();
                    int frameStart = backend.GetOutText().Length;
                    Tick();
                    string frame = backend.GetOutText()[frameStart..];
                    Assert.IsTrue(frame.Contains(placeholders ? char.ConvertFromUtf32(0x10eeee) : "\x1b_Ga=T", StringComparison.Ordinal),
                        "Every terminal clear must restore image presentation after the text renderer resets its diff state.");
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
                    int frameStart = backend.GetOutText().Length;
                    Tick();
                    Assert.AreEqual(5, scroll.VerticalOffset);
                    if (placeholders) {
                        Assert.Contains(char.ConvertFromUtf32(0x10eeee), backend.GetOutText()[frameStart..], "Top-clipped image rows must stay visible.");
                        if (i == 0) { Capture("clipped"); }
                    }
                    scroll.VerticalOffset = 0;
                    Tick();
                }
                if (placeholders) {
                    scroll.VerticalOffset = 60;
                    Tick();
                    Capture("offscreen");
                    var hidden = new KittyScreen(120, 40);
                    hidden.Read(backend.GetOutText());
                    Assert.IsFalse(hidden.HasPlaceholders, "Scrolling fully away must restore scene text cells without stale image markers.");
                    scroll.VerticalOffset = 0;
                    Tick();
                    backend.PushEvent(new TerminalKeyEvent { Key = TerminalKey.F12 });
                    Tick();
                    Tick();
                    Tick();
                    Capture("restored");
                    int idleStart = backend.GetOutText().Length;
                    for (int i = 0; i < 10; i++) { Tick(); }
                    Assert.AreEqual(idleStart, backend.GetOutText().Length, "Idle placeholder scenes must not emit repeated row output.");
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
                    if (header.Contains("a=T", StringComparison.Ordinal) || header.Contains("a=t", StringComparison.Ordinal)) {
                        Assert.AreEqual(0, encoded.Length, "A previous image upload was left incomplete.");
                    }
                    encoded.Append(body.AsSpan(separator + 1));
                    if (header.Contains("m=0", StringComparison.Ordinal)) {
                        CollectionAssert.AreEqual(source, Convert.FromBase64String(encoded.ToString()));
                        encoded.Clear();
                        transmissions++;
                    }
                }
                if (placeholders) {
                    Assert.AreEqual(1, transmissions, "Scrolling and terminal text clears must reuse the uploaded image.");
                    Assert.AreEqual(0, KittyCommands().Matches(wire).Count(command => command.Value.Contains("a=d", StringComparison.Ordinal)));
                    int cleanupStart = backend.GetOutText().Length;
                    if (support == 3) {
                        scroll.VerticalOffset = 60;
                        Tick();
                        ((VStack)application.Controls["stack"]).Children.Remove(picture);
                        Assert.IsNull(picture.App);
                        Tick();
                    }
                    presenter.Reset();
                    Assert.Contains($"a=d,d=I,i={picture.ImageId},", backend.GetOutText()[cleanupStart..]);
                    int afterCleanup = backend.GetOutText().Length;
                    presenter.Reset();
                    Assert.AreEqual(afterCleanup, backend.GetOutText().Length, "Owned cleanup must be idempotent.");
                }
                else {
                    Assert.IsGreaterThanOrEqualTo(71, transmissions, "Basic Kitty fallback restores the image after clipping.");
                    Assert.IsGreaterThanOrEqualTo(50, KittyCommands().Matches(wire).Count(command => command.Value.Contains("a=d", StringComparison.Ordinal)));
                }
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
