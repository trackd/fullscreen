using System.Buffers.Binary;
using System.Collections;
using System.Reflection;
using fullscreen.Charts;
using fullscreen.Custom;
using fullscreen.Files;
using fullscreen.Media;
using fullscreen.Hosting;
using XenoAtom.Terminal;
using XenoAtom.Ansi;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Hosting;
using XenoAtom.Terminal.UI.Rendering;

namespace fullscreen.Tests;

[TestClass]
[DoNotParallelize]
public sealed partial class MediaRenderingTests {
    [System.Text.RegularExpressions.GeneratedRegex(@"\x1b\[[0-9]+X")]
    private static partial System.Text.RegularExpressions.Regex CellEraseCommands();
    private static TerminalGraphicsCapabilities Capabilities(params TerminalGraphicsProtocol[] protocols) => new() {
        SupportState = TerminalGraphicsSupportState.Confirmed,
        PreferredProtocol = protocols[0],
        SupportedProtocols = protocols,
        SupportsStaticImages = true
    };

    // Real 1x1 PNG; metadata-only fixtures below exercise dimension handling separately.
    internal static byte[] Png => Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=");

    private static string Snapshot(Visual visual, int width = 60, int height = 30) =>
        string.Join('\n', VisualSnapshotRenderer.Render(visual, width, height).ToMarkupLines());

    private static void Arrange(ImagePreview preview, int width = 40, int height = 12) {
        preview.Measure(new LayoutConstraints(0, width, 0, height));
        preview.Arrange(new Rectangle(0, 0, width, height));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3072)]
    [DataRow(3073)]
    [DataRow(10000)]
    public void KittyChunksRoundTripBytesAndDeclareQuietInlinePlacement(int length) {
        byte[] source = new byte[length];
        new Random(42).NextBytes(source);
        string payload = TerminalImageWriter.Kitty(source, 20, 7, 123);
        string[] chunks = payload.Split("\x1b\\", StringSplitOptions.RemoveEmptyEntries);
        Assert.HasCount((length + 3071) / 3072, chunks);
        Assert.StartsWith("\x1b_Ga=T,f=100,t=d,q=2,C=1,i=123,c=20,r=7,", chunks[0]);
        var data = new System.Text.StringBuilder();
        for (int index = 0; index < chunks.Length; index++) {
            int separator = chunks[index].IndexOf(';');
            Assert.Contains(index + 1 < chunks.Length ? "m=1;" : "m=0;", chunks[index]);
            Assert.IsLessThanOrEqualTo(4096, chunks[index].Length - separator - 1);
            if (index > 0) {
                Assert.StartsWith("\x1b_Gq=2,", chunks[index]);
            }
            data.Append(chunks[index].AsSpan(separator + 1));
        }
        CollectionAssert.AreEqual(source, Convert.FromBase64String(data.ToString()));
    }

    [TestMethod]
    public void InlineImageRoundTripsBytesAndFitsNonSquareCells() {
        string payload = TerminalImageWriter.InlineImage(Png, 10, 5);
        Assert.StartsWith("\x1b]1337;File=inline=1;size=68;width=10;height=5;preserveAspectRatio=1:", payload);
        Assert.EndsWith("\a", payload);
        CollectionAssert.AreEqual(Png, Convert.FromBase64String(payload[(payload.IndexOf(':') + 1)..^1]));
        Assert.AreEqual((20, 5), TerminalImageWriter.Fit(new(400, 200), 20, 20, 10, 20));
        Assert.AreEqual((2, 8), TerminalImageWriter.Fit(new(100, 800), 20, 8, 10, 20));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TerminalImageWriter.Kitty(Png, 0, 1, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TerminalImageWriter.InlineImage(Png, 1, 0));
    }

    [TestMethod]
    public void ImageHeadersPreserveStreamPositionAndRejectTruncationOrInvalidDimensions() {
        using var stream = new MemoryStream(Png);
        Assert.IsTrue(ImageHeader.TryRead(stream, out var dimensions));
        Assert.AreEqual(new ImageDimensions(1, 1), dimensions);
        Assert.AreEqual(0L, stream.Position);
        using var truncated = new MemoryStream(Png[..12]);
        Assert.IsFalse(ImageHeader.TryRead(truncated, out _));
        Assert.AreEqual(0L, truncated.Position);
        byte[] invalid = Png;
        BinaryPrimitives.WriteInt32BigEndian(invalid.AsSpan(16), -1);
        using var negative = new MemoryStream(invalid);
        Assert.IsFalse(ImageHeader.TryRead(negative, out _));
        Assert.AreEqual(TerminalImageWriter.Format.Png, TerminalImageWriter.Detect(Png));
        Assert.AreEqual(TerminalImageWriter.Format.Jpeg, TerminalImageWriter.Detect([255, 216, 255]));
        Assert.AreEqual(TerminalImageWriter.Format.Gif, TerminalImageWriter.Detect("GIF89a"u8));
        Assert.AreEqual(TerminalImageWriter.Format.Unknown, TerminalImageWriter.Detect("not an image"u8));
    }

    [TestMethod]
    public void ImageFitShrinksProportionallyAndKeepsNativePixelsUnlessUpscalingIsRequested() {
        Assert.AreEqual((100, 50), TerminalImageWriter.FitPixels(new(100, 50), 40, 20, 8, 16));
        Assert.AreEqual((320, 160), TerminalImageWriter.FitPixels(new(100, 50), 40, 20, 8, 16, allowUpscale: true));
        Assert.AreEqual((160, 80), TerminalImageWriter.FitPixels(new(800, 400), 20, 20, 8, 16));
        Assert.AreEqual((40, 160), TerminalImageWriter.FitPixels(new(200, 800), 40, 10, 8, 16));
        Assert.AreEqual((1, 1), TerminalImageWriter.FitPixels(new(1, 1), 40, 20, 8, 16));
        Assert.AreEqual((1, 2), TerminalImageWriter.Fit(new(199, 400), 1, 10, 8, 16));
        Assert.AreEqual((192, 136), TerminalImageWriter.FitPixels(new(1300, 920), 24, 10, 8, 16),
            "Floating point rounding must not reserve an extra column outside the control.");
        string native = TerminalImageWriter.Kitty(Png, 1, 1, 1, TerminalImageWriter.Sizing.Native);
        Assert.DoesNotContain(",c=", native);
        Assert.DoesNotContain(",r=", native);
        string proportional = TerminalImageWriter.Kitty(Png, 20, 5, 1, TerminalImageWriter.Sizing.Width);
        Assert.Contains(",c=20,", proportional);
        Assert.DoesNotContain(",r=", proportional);
        Assert.Contains("width=1px;height=1px;", TerminalImageWriter.InlineImage(Png, 1, 1, pixels: true));
    }

    [TestMethod]
    public void ImageWithoutExplicitDimensionsRequestsItsNativeFootprintAndShrinksWithinConstraints() {
        string path = System.IO.Path.GetTempFileName();
        byte[] source = Png;
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(16), 160);
        BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(20), 160);
        File.WriteAllBytes(path, source);
        try {
            var preview = new ImagePreview(path);
            preview.Measure(new LayoutConstraints(0, 100, 0, 100));
            Assert.AreEqual(new Size(20, 12), preview.DesiredSize);
            preview.Measure(new LayoutConstraints(0, 8, 0, 100));
            Assert.AreEqual(new Size(8, 6), preview.DesiredSize);
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public void DirectImageWorksWithoutRunspaceAndCachesAcrossLayoutAndResize() {
        string path = System.IO.Path.GetTempFileName();
        File.WriteAllBytes(path, Png);
        ImagePreview.Capabilities = Capabilities(TerminalGraphicsProtocol.Kitty, TerminalGraphicsProtocol.ITerm2);
        try {
            var preview = new ImagePreview(path) { AllowUpscale = true };
            Arrange(preview);
            Assert.AreEqual(TerminalGraphicsProtocol.Kitty, preview.ActualProtocol);
            Assert.IsNotNull(preview.Payload);
            string original = preview.Payload;
            File.Delete(path);
            Arrange(preview);
            Assert.AreSame(original, preview.Payload);
            Arrange(preview, 20);
            Assert.IsNotNull(preview.Payload, "Resizing must reuse the encoded file bytes.");
            Assert.AreNotSame(original, preview.Payload);
            ImagePreview.Capabilities = Capabilities(TerminalGraphicsProtocol.ITerm2);
            Arrange(preview, 21);
            Assert.AreEqual(TerminalGraphicsProtocol.ITerm2, preview.ActualProtocol);
            Assert.StartsWith("\x1b]1337;", preview.Payload!);
            preview.Reload();
            Arrange(preview, 22);
            Assert.IsNull(preview.Payload, "Explicit reload must invalidate cached bytes.");
        }
        finally {
            ImagePreview.Capabilities = TerminalGraphicsCapabilities.None;
            File.Delete(path);
        }
    }

    [TestMethod]
    public void MarkdownRendersStructureEscapesMarkupAndReusesTreeAcrossWidths() {
        var view = new MarkdownView("""
            # Heading

            A **bold** and *italic* paragraph with `code`, ~~deleted~~ and [link](https://example.test).

            > Quoted text

            - [x] Done
            - [ ] Pending

            | Name | Value |
            | --- | --- |
            | Alpha | 42 |

            ---

            Literal [red]untrusted[/] and <br>after break.
            """);
        string output = Snapshot(view);
        Assert.Contains("Heading", output);
        Assert.Contains("bold", output);
        Assert.Contains("Quoted text", output);
        Assert.Contains("☑", output);
        Assert.Contains("☐", output);
        Assert.Contains("Alpha", output);
        Assert.Contains("42", output);
        Assert.Contains("https://example.test", output);
        Assert.IsTrue(view.EnumerateVisualsDepthFirst().Any(child => child is Table));
        Assert.IsTrue(view.EnumerateVisualsDepthFirst().Any(child => child is Rule));
        var tree = view.EnumerateVisualsDepthFirst().Skip(1).First();
        string narrow = Snapshot(view, 24, 50);
        Assert.Contains("Heading", narrow);
        Assert.AreSame(tree, view.EnumerateVisualsDepthFirst().Skip(1).First(), "Width changes must not parse or rebuild the document.");
        Assert.Contains("[[red]]untrusted[[/]]", output);
        view.Text = "# Replacement";
        Assert.Contains("Replacement", Snapshot(view));
        Assert.AreNotSame(tree, view.EnumerateVisualsDepthFirst().Skip(1).First());
    }

    [TestMethod]
    public void MarkdownResolvesLocalAndRemoteImagesWithExplicitBaseDirectory() {
        string directory = System.IO.Path.GetTempPath();
        var view = new MarkdownView("![local](picture.png) ![remote](https://example.test/a.png)", baseDirectory: directory);
        string output = Snapshot(view);
        var images = view.EnumerateVisualsDepthFirst().OfType<ImagePreview>().ToArray();
        Assert.HasCount(2, images);
        Assert.AreEqual(System.IO.Path.Combine(directory, "picture.png"), images[0].Path);
        Assert.AreEqual("https://example.test/a.png", images[1].Path);
        Assert.Contains("remote", output);
        Assert.Contains("local", output);
        view.Text = "\x1b]52;c;secret\a [red]literal[/]";
        Snapshot(view, 61);
        Assert.DoesNotContain("\x1b", string.Concat(view.EnumerateVisualsDepthFirst().OfType<Markup>().Select(markup => markup.Text)));
        Assert.IsEmpty(view.EnumerateVisualsDepthFirst().OfType<ImagePreview>());
    }

    [TestMethod]
    public async Task MarkdownControlCatalogAndBindingUpdateNativeDocument() {
        var document = TuiDocument.FromJson("""{"Title":"","Root":{"Id":"doc","Type":"Markdown","Bind":"source","BaseDirectory":"."}}""");
        using var app = new CustomTuiApp(document, new Hashtable { ["source"] = "# Initial" }, directory: System.IO.Path.GetTempPath());
        var view = Assert.IsInstanceOfType<MarkdownView>(app.Controls["doc"]);
        Assert.AreEqual("# Initial", view.Text);
        Assert.AreEqual("", view.Path);
        Assert.AreEqual(System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetTempPath()), System.IO.Path.TrimEndingDirectorySeparator(view.BaseDirectory));
        await using var ui = new DesignerUxTests.UiSession(app.Root, () => app.Tick(), 60, 20);
        Assert.Contains("Initial", ui.Output);
        app.State["source"] = "Updated **document**";
        ui.Tick();
        Assert.AreEqual("Updated **document**", view.Text);
        Assert.Contains("Updated", ui.Output);
        Assert.Contains("Path", TuiControlCatalog.Describe("Markdown").Properties);
        Assert.Contains("Markdig", TuiControlCatalog.Describe("Markdown").Description);
    }

    [TestMethod]
    [DataRow("```powershell\nGet-Process\n```", "Get-Process", "powershell")]
    [DataRow("```\nGet-Process\n```", "Get-Process", null)]
    [DataRow("    Get-Process", "Get-Process", null)]
    [DataRow("```markdown\n# Literal heading\n```", "# Literal heading", "markdown")]
    public void MarkdownCodeBlocksUsePaddedColoredPanelsWithoutOptionalModules(string source, string code, string? language) {
        var view = new MarkdownView(source);
        var theme = new XenoAtom.Terminal.UI.Styling.Theme {
            Foreground = Color.Rgb(220, 220, 220),
            Background = Color.Rgb(10, 10, 10),
            Accent = Color.Rgb(85, 204, 170),
            Surface = Color.Rgb(34, 51, 68)
        };
        string output = string.Join('\n', VisualSnapshotRenderer.Render(view, 60, 20, theme).ToMarkupLines());
        Assert.Contains("╭", output);
        Assert.Contains("╰", output);
        Assert.Contains(code, output);
        Assert.DoesNotContain("Install-Module", output);
        var panel = Assert.ContainsSingle(view.EnumerateVisualsDepthFirst().OfType<MarkdownCodeBlock>());
        var border = Assert.ContainsSingle(panel.EnumerateVisualsDepthFirst().OfType<Border>());
        Assert.AreEqual(new Thickness(1, 0, 1, 0), border.Padding);
        var style = System.Text.RegularExpressions.Regex.Match(output, @"\[(?<style>[^\]]+)\][^\[]*" + System.Text.RegularExpressions.Regex.Escape(code));
        Assert.IsTrue(style.Success, output);
        Assert.Contains("#55ccaa", style.Groups["style"].Value);
        Assert.Contains("#223344", style.Groups["style"].Value);
        if (language is not null) {
            Assert.Contains(language, output);
        }
    }

    [TestMethod]
    public async Task ImageReloadInvalidatesSameGeometryAndPathChangesReplaceCachedBytes() {
        string path = System.IO.Path.GetTempFileName();
        string second = System.IO.Path.GetTempFileName();
        File.WriteAllBytes(path, Png);
        byte[] replacement = Png;
        BinaryPrimitives.WriteInt32BigEndian(replacement.AsSpan(16), 2);
        File.WriteAllBytes(second, replacement);
        ImagePreview.Capabilities = Capabilities(TerminalGraphicsProtocol.Kitty);
        try {
            var preview = new ImagePreview(path);
            await using var ui = new DesignerUxTests.UiSession(preview, () => { }, 40, 12);
            string original = preview.Payload!;
            Assert.IsNotNull(original);
            File.WriteAllBytes(path, replacement);
            ui.Tick();
            Assert.AreSame(original, preview.Payload, "An unchanged path retains file bytes until Reload.");
            preview.Reload();
            ui.Tick();
            Assert.IsNotNull(preview.Payload);
            Assert.AreNotEqual(original, preview.Payload, "Reload must update at the same bounds.");
            File.WriteAllBytes(second, Png);
            preview.Path = second;
            ui.Tick();
            Assert.AreEqual(original, preview.Payload, "Changing Path must discard the previous image bytes.");
        }
        finally {
            ImagePreview.Capabilities = TerminalGraphicsCapabilities.None;
            File.Delete(path);
            File.Delete(second);
        }
    }

    [TestMethod]
    public void ImageEncodingAllocatesOnlyTheRetainedPayload() {
        byte[] source = new byte[10000];
        // Warm both static callbacks and base64 formatting before measuring allocations.
        for (int index = 0; index < 10; index++) {
            TerminalImageWriter.Kitty(source, 40, 20, 1);
            TerminalImageWriter.InlineImage(source, 40, 20);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        string kitty = TerminalImageWriter.Kitty(source, 40, 20, 1);
        long kittyBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        before = GC.GetAllocatedBytesForCurrentThread();
        string inline = TerminalImageWriter.InlineImage(source, 40, 20);
        long inlineBytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsLessThanOrEqualTo(kitty.Length * 2L + 64, kittyBytes);
        Assert.IsLessThanOrEqualTo(inline.Length * 2L + 64, inlineBytes);
        GC.KeepAlive(kitty);
        GC.KeepAlive(inline);
    }

    [TestMethod]
    public void FactoryPreservesDirectImageSupportAfterNegativeDa1AndKeepsExplicitMetrics() {
        using var backend = new InMemoryTerminalBackend(new TerminalSize(80, 24));
        var options = new TerminalOptions { ImplicitStartInput = true };
        options.Graphics.PreferredProtocol = TerminalGraphicsProtocol.Kitty;
        options.Graphics.DisableProbing = true;
        using var session = Terminal.Open(backend, options, force: true);
        TerminalFeatureProbe.Record(session.Instance, new(true, true, false, false, null));
        var metrics = new TerminalPixelMetrics(800, 480, 10, 20, 80, 24);
        using var presenter = Assert.IsInstanceOfType<SixelChartPresenter>(ChartPresenters.Create(session.Instance, metrics: metrics));
        Assert.IsTrue(presenter.ImagesOnly);
        Assert.AreEqual(metrics, presenter.PixelMetrics);
        Assert.Contains(TerminalGraphicsProtocol.Kitty, presenter.Capabilities.SupportedProtocols);
        Assert.IsTrue(presenter.CanPresent(presenter.Capabilities));
        using var native = Assert.IsInstanceOfType<SixelChartPresenter>(ChartPresenters.Create(session.Instance, ChartRenderer.Native));
        Assert.IsTrue(native.ImagesOnly, "Native charts must not disable independent image transports.");
    }

    [TestMethod]
    public async Task KittyPresenterRetainsUnchangedImagesDeletesMovedAndRemovedImagesAndHidesClippedImages() {
        string path = System.IO.Path.GetTempFileName();
        File.WriteAllBytes(path, Png);
        var capabilities = Capabilities(TerminalGraphicsProtocol.Kitty);
        ImagePreview.Capabilities = capabilities;
        try {
            var preview = new ImagePreview(path);
            Arrange(preview);
            using var backend = new InMemoryTerminalBackend(new TerminalSize(80, 24));
            using var session = Terminal.Open(backend, new TerminalOptions { ImplicitStartInput = true }, force: true);
            await using var app = new TerminalApp(new TextBlock(""), session.Instance);
            var context = (TerminalGraphicsPresentContext)Activator.CreateInstance(typeof(TerminalGraphicsPresentContext), BindingFlags.Instance | BindingFlags.NonPublic,
                null, [app, session.Instance, TerminalHostKind.Fullscreen, new Rectangle(0, 0, 80, 24), 0, default(Rectangle), TerminalGraphicsTextFrameKind.None], null)!;
            using var presenter = new SixelChartPresenter(capabilities, new TerminalPixelMetrics(640, 384, 8, 16, 80, 24));
            Assert.IsTrue(presenter.CanPresent(capabilities));
            using var output = new StringWriter();
            var writer = new AnsiWriter(output);
            GraphicsCommandBuffer Commands(Rectangle bounds, Rectangle clip) => [new GraphicsCommand(1, bounds, clip, TerminalGraphicContent.FromObject(preview), ImageScaleMode.Stretch, false, 0, true, null)];
            var bounds = new Rectangle(0, 2, 20, 10);
            var commands = Commands(bounds, bounds);
            Assert.IsTrue(presenter.HasPendingOutput(commands, context));
            await presenter.PresentAsync(commands, context, writer, CancellationToken.None);
            Assert.Contains(preview.Payload!, output.ToString());
            Assert.AreEqual(TerminalGraphicsProtocol.Kitty, presenter.GetDiagnosticsSnapshot().Protocol);
            Assert.AreEqual("Kitty images", presenter.GetDiagnosticsSnapshot().Name);
            Assert.IsFalse(presenter.HasPendingOutput(commands, context));
            var dirty = (TerminalGraphicsPresentContext)Activator.CreateInstance(typeof(TerminalGraphicsPresentContext), BindingFlags.Instance | BindingFlags.NonPublic,
                null, [app, session.Instance, TerminalHostKind.Fullscreen, new Rectangle(0, 0, 80, 24), 1, bounds, TerminalGraphicsTextFrameKind.Dirty], null)!;
            Assert.IsFalse(presenter.HasPendingOutput(commands, dirty), "Dirty text does not erase retained Kitty placements.");
            output.GetStringBuilder().Clear();
            await presenter.PresentAsync(commands, dirty, writer, CancellationToken.None);
            Assert.DoesNotContain("\x1b_G", output.ToString());
            var moved = new Rectangle(20, 2, 20, 10);
            await presenter.PresentAsync(Commands(moved, moved), context, writer, CancellationToken.None);
            string deletion = $"\x1b_Ga=d,d=I,i={preview.ImageId},q=2;\x1b\\";
            Assert.Contains(deletion, output.ToString());
            Assert.Contains(preview.Payload!, output.ToString());
            Assert.IsFalse(CellEraseCommands().IsMatch(output.ToString()),
                "Moving a Kitty image must not erase freshly repainted terminal text.");
            output.GetStringBuilder().Clear();
            var clipped = new Rectangle(20, 3, 20, 9);
            await presenter.PresentAsync(Commands(moved, clipped), context, writer, CancellationToken.None);
            Assert.Contains(deletion, output.ToString());
            Assert.DoesNotContain(preview.Payload!, output.ToString());
            Assert.IsFalse(CellEraseCommands().IsMatch(output.ToString()),
                "Clipping a Kitty image must only delete its image placement.");
            await presenter.PresentAsync(commands, context, writer, CancellationToken.None);
            output.GetStringBuilder().Clear();
            await presenter.PresentAsync([], context, writer, CancellationToken.None);
            Assert.Contains(deletion, output.ToString());
            Assert.DoesNotContain(preview.Payload!, output.ToString());
            Assert.IsFalse(CellEraseCommands().IsMatch(output.ToString()),
                "Removing a Kitty image must preserve text now occupying its previous cells.");
        }
        finally {
            ImagePreview.Capabilities = TerminalGraphicsCapabilities.None;
            File.Delete(path);
        }
    }
}
