using System.Reflection;
using fullscreen.Charts;
using fullscreen.Files;
using fullscreen.Media;
using XenoAtom.Ansi;
using XenoAtom.Terminal;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Hosting;
using XenoAtom.Terminal.UI.Layout;

namespace fullscreen.Tests;

[TestClass]
[DoNotParallelize]
public sealed class GraphicsAllocationTests {
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task OversizedChartRasterDoesNotRequestFramesThePresenterWillDiscard() {
        using var backend = new InMemoryTerminalBackend(new TerminalSize(80, 24));
        using var session = Terminal.Open(backend, new TerminalOptions { ImplicitStartInput = true }, force: true);
        await using var app = new TerminalApp(new TextBlock(""), session.Instance);
        var context = (TerminalGraphicsPresentContext)Activator.CreateInstance(typeof(TerminalGraphicsPresentContext), BindingFlags.Instance | BindingFlags.NonPublic,
            null, [app, session.Instance, TerminalHostKind.Fullscreen, new Rectangle(0, 0, 80, 24), 0, default(Rectangle), TerminalGraphicsTextFrameKind.None], null)!;
        using var presenter = new SixelChartPresenter(new TerminalGraphicsCapabilities {
            SupportState = TerminalGraphicsSupportState.Confirmed, SupportedProtocols = [TerminalGraphicsProtocol.Sixel]
        }, new TerminalPixelMetrics(640, 384, 8, 16, 80, 24));
        GraphicsCommandBuffer commands = [];
        commands.Add(new GraphicsCommand(1, new Rectangle(0, 0, 500, 500), new Rectangle(0, 0, 80, 24),
            TerminalGraphicContent.FromObject(new Chart([1, 4, 2])), ImageScaleMode.Stretch, false, 0, true, null));
        Assert.IsFalse(presenter.HasPendingOutput(commands, context), "The managed 16-megapixel guard must also apply when deciding whether output is pending.");
        using var output = new StringWriter();
        await presenter.PresentAsync(commands, context, new AnsiWriter(output), CancellationToken.None);
        Assert.DoesNotContain("\x1bP", output.ToString());
        Assert.IsFalse(presenter.HasPendingOutput(commands, context));
    }

    [TestMethod]
    public async Task CachedImagePresentationReusesPayloadsWithBoundedAllocations() {
        string path = System.IO.Path.GetTempFileName();
        File.WriteAllBytes(path, MediaRenderingTests.Png);
        var images = new List<ImagePreview>();
        try {
            var capabilities = new TerminalGraphicsCapabilities {
                SupportState = TerminalGraphicsSupportState.Confirmed,
                SupportedProtocols = [TerminalGraphicsProtocol.Kitty], SupportsStaticImages = true
            };
            using var backend = new InMemoryTerminalBackend(new TerminalSize(80, 24));
            using var session = Terminal.Open(backend, new TerminalOptions { ImplicitStartInput = true }, force: true);
            await using var app = new TerminalApp(new TextBlock(""), session.Instance);
            var context = (TerminalGraphicsPresentContext)Activator.CreateInstance(typeof(TerminalGraphicsPresentContext), BindingFlags.Instance | BindingFlags.NonPublic,
                null, [app, session.Instance, TerminalHostKind.Fullscreen, new Rectangle(0, 0, 80, 24), 0, default(Rectangle), TerminalGraphicsTextFrameKind.None], null)!;
            using var presenter = new SixelChartPresenter(capabilities, new TerminalPixelMetrics(640, 384, 8, 16, 80, 24));
            GraphicsCommandBuffer commands = [];
            for (int i = 0; i < 100; i++) {
                var image = new ImagePreview(path) { Protocol = ImageProtocol.Kitty };
                images.Add(image);
                image.Measure(new LayoutConstraints(0, 20, 0, 10));
                image.Arrange(new Rectangle(0, 0, 20, 10));
                Assert.IsNotNull(image.Payload);
                var bounds = new Rectangle(i % 80, 2 + i / 80, 1, 1);
                commands.Add(new GraphicsCommand((ulong)i + 1, bounds, bounds, TerminalGraphicContent.FromObject(image), ImageScaleMode.Stretch, false, 0, true, null));
            }
            using var output = new StringWriter();
            var writer = new AnsiWriter(output);
            for (int i = 0; i < 10; i++) {
                await presenter.PresentAsync(commands, context, writer, CancellationToken.None);
                output.GetStringBuilder().Clear();
            }
            var prior = presenter.GetDiagnosticsSnapshot();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10; i++) {
                await presenter.PresentAsync(commands, context, writer, CancellationToken.None);
                output.GetStringBuilder().Clear();
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            var after = presenter.GetDiagnosticsSnapshot();
            TestContext.WriteLine($"10 cached frames with 100 images: {allocated} bytes");
            Assert.AreEqual(prior.PresentationCount + 10, after.PresentationCount);
            Assert.AreEqual(prior.CacheHitCount + 1000, after.CacheHitCount);
            Assert.AreEqual(100, after.LastCacheHitCount);
            Assert.AreEqual(0, after.LastEncodedFrameCount);
            Assert.IsLessThanOrEqualTo(4096L, allocated);
        }
        finally {
            foreach (var image in images) {
                image.Dispose();
            }
            File.Delete(path);
        }
    }
}
