using System.Xml.Linq;
using fullscreen.Charts;
using fullscreen.Custom;
using fullscreen.Files;
using fullscreen.Hosting;
using fullscreen.Media;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Rendering;

namespace fullscreen.Tests;

[TestClass]
[DoNotParallelize]
public sealed class MediaLayoutRegressionTests {
    [TestMethod]
    [DataRow(ChartRenderer.Sixel)]
    [DataRow(ChartRenderer.Regis)]
    public void UnsupportedChartRendererRetainsDetectedKittyImages(ChartRenderer renderer) {
        var capabilities = new TerminalGraphicsCapabilities {
            SupportedProtocols = [TerminalGraphicsProtocol.Kitty], PreferredProtocol = TerminalGraphicsProtocol.Kitty,
            SupportState = TerminalGraphicsSupportState.Confirmed, SupportsStaticImages = true
        };
        using var backend = new XenoAtom.Terminal.Backends.InMemoryTerminalBackend(new TerminalSize(80, 24), new TerminalCapabilities {
            Graphics = capabilities, AnsiEnabled = true, ColorLevel = TerminalColorLevel.TrueColor,
            IsInputRedirected = false, IsOutputRedirected = false
        });
        var options = new TerminalOptions { ImplicitStartInput = true };
        options.Graphics.DisableProbing = true;
        options.Graphics.PreferredProtocol = TerminalGraphicsProtocol.Kitty;
        using var session = Terminal.Open(backend, options, force: true);
        TerminalFeatureProbe.Record(session.Instance, new(true, true, false, false, null));
        using var presenter = Assert.IsInstanceOfType<SixelChartPresenter>(ChartPresenters.Create(session.Instance, renderer));
        Assert.IsTrue(presenter.ImagesOnly);
        Assert.IsTrue(presenter.Capabilities.SupportedProtocols.Contains(TerminalGraphicsProtocol.Kitty));
        Assert.IsTrue(presenter.CanPresent(capabilities));
    }
    [TestMethod]
    public async Task MarkdownProtocolChangesReuseTheDocumentAndReencodeAtTheSameSize() {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
        var capabilities = ImagePreview.Capabilities;
        try {
            File.WriteAllBytes(path, MediaRenderingTests.Png);
            ImagePreview.Capabilities = TerminalGraphicsCapabilities.None;
            var view = new MarkdownView("![fixture](" + new Uri(path).AbsoluteUri + ")") { Protocol = ImageProtocol.Kitty };
            await using var ui = new DesignerUxTests.UiSession(view, () => { });
            var image = Assert.ContainsSingle(view.EnumerateVisualsDepthFirst().OfType<ImagePreview>());
            Assert.AreEqual(TerminalGraphicsProtocol.Kitty, image.ActualProtocol);
            var bounds = image.Bounds;
            view.Protocol = ImageProtocol.Inline;
            ui.Tick();
            Assert.AreSame(image, Assert.ContainsSingle(view.EnumerateVisualsDepthFirst().OfType<ImagePreview>()));
            Assert.AreEqual(bounds, image.Bounds);
            Assert.AreEqual(TerminalGraphicsProtocol.ITerm2, image.ActualProtocol);
            Assert.StartsWith("\x1b]1337;", image.Payload!);
        }
        finally {
            ImagePreview.Capabilities = capabilities;
            File.Delete(path);
        }
    }

    [TestMethod]
    public void ForcedKittyRejectsOtherEncodedFormatsInsteadOfSwitchingTransport() {
        string path = System.IO.Path.GetTempFileName();
        var capabilities = ImagePreview.Capabilities;
        try {
            byte[] gif = new byte[32];
            "GIF89a"u8.CopyTo(gif);
            gif[6] = gif[8] = 1;
            File.WriteAllBytes(path, gif);
            ImagePreview.Capabilities = new TerminalGraphicsCapabilities {
                SupportState = TerminalGraphicsSupportState.Confirmed,
                SupportedProtocols = [TerminalGraphicsProtocol.ITerm2, TerminalGraphicsProtocol.Sixel]
            };
            using var image = new ImagePreview(path) { Protocol = ImageProtocol.Kitty };
            image.Measure(new LayoutConstraints(0, 40, 0, 12));
            image.Arrange(new Rectangle(0, 0, 40, 12));
            Assert.IsNull(image.Payload);
            Assert.AreEqual(TerminalGraphicsProtocol.None, image.ActualProtocol);
            Assert.Contains("Kitty transport requires a PNG", string.Join('\n', image.EnumerateVisualsDepthFirst().OfType<TextBlock>().Select(line => line.Text)));
        }
        finally {
            ImagePreview.Capabilities = capabilities;
            File.Delete(path);
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("powershell")]
    public void CodePanelsPreserveHardBreaksIndentationAndEmptyLines(string language) {
        var view = new MarkdownView($"```{language}\nGet-Process |\n    Sort-Object CPU\n\n    Select-Object -First 5\n```");
        var lines = VisualSnapshotRenderer.Render(view, 100, 20).ToMarkupLines().ToArray();
        int first = Array.FindIndex(lines, line => line.Contains("Get-Process", StringComparison.Ordinal));
        int second = Array.FindIndex(lines, line => line.Contains("Sort-Object", StringComparison.Ordinal));
        int third = Array.FindIndex(lines, line => line.Contains("Select-Object", StringComparison.Ordinal));
        Assert.IsGreaterThanOrEqualTo(0, first);
        Assert.AreEqual(first + 1, second);
        Assert.AreEqual(second + 2, third, "The empty source line must occupy a real row.");
        var codeLines = view.EnumerateVisualsDepthFirst().OfType<TextBlock>().Select(line => line.Text).ToArray();
        Assert.Contains("    Sort-Object CPU", codeLines);
        Assert.Contains("    Select-Object -First 5", codeLines);
    }

    [TestMethod]
    [DataRow(50)]
    [DataRow(80)]
    [DataRow(130)]
    public async Task ChecklistRemainsVisibleAtTheBottomAcrossRepeatedScrolling(int width) {
        string intro = string.Join("\n\n", Enumerable.Range(0, 8).Select(i => $"Paragraph {i}. " + new string('w', 110)));
        var view = new MarkdownView(intro + "\n\n```\nGet-Process |\n    Sort-Object CPU\n    Select-Object -First 5\n```\n\n- [x] First checklist item\n- [x] Second checklist item\n- [x] Final checklist item");
        var scroll = new ScrollViewer(view) { HorizontalScrollEnabled = false };
        await using var ui = new DesignerUxTests.UiSession(scroll, () => { }, width, 20);
        for (int i = 0; i < 3; i++) {
            scroll.VerticalOffset = int.MaxValue;
            ui.Tick();
            ui.Tick();
            string svg = ui.App.CaptureSvg();
            string painted = string.Join('\n', XDocument.Parse(svg).Descendants().Where(element => element.Name.LocalName == "text").Select(element => element.Value));
            Assert.Contains("Final checklist item", painted, $"Bottom item disappeared on scroll pass {i}; offset={scroll.VerticalOffset}.");
            scroll.VerticalOffset = 0;
            ui.Tick();
        }
    }

    [TestMethod]
    [DataRow(50)]
    [DataRow(130)]
    public async Task ChecklistIsVisibleOnTheFirstBottomFrameAfterAnImageFinishesLoading(int width) {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
        var capabilities = ImagePreview.Capabilities;
        try {
            ImagePreview.Capabilities = TerminalGraphicsCapabilities.None;
            string source = "# Gallery\n\n![fixture](" + new Uri(path).AbsoluteUri + ")\n\n"
                + string.Join("\n\n", Enumerable.Repeat("Image sizing preserves the aspect ratio and fits the available document width. ", 6))
                + "\n\n```\nGet-Process |\n    Sort-Object CPU\n    Select-Object -First 5\n```\n\n- [x] First checklist item\n- [x] Final checklist item";
            var view = new MarkdownView(source) { Protocol = ImageProtocol.Kitty };
            var scroll = new ScrollViewer(view) { HorizontalScrollEnabled = false };
            await using var ui = new DesignerUxTests.UiSession(scroll, () => { }, width, 20);
            var image = Assert.ContainsSingle(view.EnumerateVisualsDepthFirst().OfType<ImagePreview>());
            scroll.VerticalOffset = int.MaxValue;
            ui.Tick();
            File.WriteAllBytes(path, MediaRenderingTests.Png);
            image.Reload();
            ui.Tick();
            scroll.VerticalOffset = int.MaxValue;
            ui.Tick();
            string painted = string.Concat(XDocument.Parse(ui.App.CaptureSvg()).Descendants()
                .Where(element => element.Name.LocalName == "text").Select(element => element.Value));
            Assert.Contains("Final checklist item", painted);
            Assert.IsNotNull(image.Payload);
        }
        finally {
            ImagePreview.Capabilities = capabilities;
            File.Delete(path);
        }
    }

    [TestMethod]
    [DataRow(ImageProtocol.Kitty, TerminalGraphicsProtocol.Kitty, "\x1b_G")]
    [DataRow(ImageProtocol.Inline, TerminalGraphicsProtocol.ITerm2, "\x1b]1337;")]
    public void ExplicitImageProtocolOverridesMissingDetection(ImageProtocol requested, TerminalGraphicsProtocol expectedProtocol, string prefix) {
        var previous = ImagePreview.Capabilities;
        string path = System.IO.Path.GetTempFileName();
        try {
            File.WriteAllBytes(path, MediaRenderingTests.Png);
            ImagePreview.Capabilities = TerminalGraphicsCapabilities.None;
            using var preview = new ImagePreview(path) { Protocol = requested };
            preview.Measure(new LayoutConstraints(0, 40, 0, 12));
            preview.Arrange(new Rectangle(0, 0, 40, 12));
            Assert.StartsWith(prefix, preview.Payload!);
            Assert.AreEqual(expectedProtocol, preview.ActualProtocol);
            var definition = TuiDocument.FromJson(new TuiDocument {
                Root = new TuiNode { Id = "image", Type = "Image", Path = "fixture.png", Protocol = requested.ToString() }
            }.ToJson());
            using var app = new CustomTuiApp(definition);
            Assert.AreEqual(requested, ((ImagePreview)app.Controls["image"]).Protocol);
        }
        finally {
            ImagePreview.Capabilities = previous;
            File.Delete(path);
        }
    }

    [TestMethod]
    public void ForcedImagePresenterWorksWithoutChangingNativeChartSelection() {
        using var backend = new XenoAtom.Terminal.Backends.InMemoryTerminalBackend(new TerminalSize(80, 24));
        var options = new TerminalOptions { ImplicitStartInput = true };
        options.Graphics.DisableProbing = true;
        options.Graphics.AllowHeuristicEnablement = false;
        using var session = Terminal.Open(backend, options, force: true);
        TerminalFeatureProbe.Record(session.Instance, new(true, true, false, false, null));
        using var presenter = Assert.IsInstanceOfType<SixelChartPresenter>(ChartPresenters.Create(session.Instance, ChartRenderer.Native, null, true));
        Assert.IsTrue(presenter.ImagesOnly);
        Assert.IsTrue(presenter.CanPresent(TerminalGraphicsCapabilities.None));
    }
}
