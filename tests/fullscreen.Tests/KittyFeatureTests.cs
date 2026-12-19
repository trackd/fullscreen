using fullscreen.Hosting;
using fullscreen.Media;
using XenoAtom.Ansi;
using fullscreen.Charts;
using XenoAtom.Terminal;
using XenoAtom.Terminal.Backends;

namespace fullscreen.Tests;

[TestClass]
[DoNotParallelize]
public sealed class KittyFeatureTests {
    [TestMethod]
    public void FactoryKeepsKittyFeaturesInNativeChartModeAndHonorsNegativeTransmissionEvidence() {
        var metrics = new TerminalPixelMetrics(640, 384, 8, 16, 80, 24);
        var passive = new TerminalGraphicsCapabilities {
            SupportState = TerminalGraphicsSupportState.Confirmed,
            SupportedProtocols = [TerminalGraphicsProtocol.Kitty], PreferredProtocol = TerminalGraphicsProtocol.Kitty,
            SupportsStaticImages = true, PixelMetrics = metrics
        };
        using var backend = new InMemoryTerminalBackend(new TerminalSize(80, 24), new TerminalCapabilities {
            AnsiEnabled = true, IsInputRedirected = false, IsOutputRedirected = false,
            Graphics = passive, ColorLevel = TerminalColorLevel.TrueColor
        });
        using var session = Terminal.Open(backend, new TerminalOptions { Graphics = { DisableProbing = true } }, force: true);
        TerminalProbeTests.Observe(session.Instance, "\x1b_Gi={0};OK\x1b\\\x1b_Gi={1},e=p,U=1;OK\x1b\\\x1b[?65;1c");
        using var presenter = Assert.IsInstanceOfType<SixelChartPresenter>(ChartPresenters.Create(session.Instance, ChartRenderer.Native));
        Assert.IsTrue(presenter.ImagesOnly);
        Assert.AreEqual(true, presenter.Probe!.Value.Supports(TerminalKittyGraphicsFeatures.UnicodePlaceholders));
        TerminalProbeTests.Observe(session.Instance, "\x1b_Gi={0};ENOTSUP\x1b\\\x1b[?65;1c");
        Assert.IsNull(ChartPresenters.Create(session.Instance), "An explicit negative query must override passive Kitty detection.");
    }

    [TestMethod]
    public void FeatureSupportDistinguishesConfirmedRejectedAndUnanswered() {
        using var backend = new InMemoryTerminalBackend(new TerminalSize(80, 24), new TerminalCapabilities { AnsiEnabled = true, IsInputRedirected = false, IsOutputRedirected = false, ColorLevel = TerminalColorLevel.TrueColor });
        using var session = Terminal.Open(backend, new TerminalOptions(), force: true);
        var basic = TerminalProbeTests.Observe(session.Instance, "\x1b_Gi={0};OK\x1b\\\x1b[?65;1c");
        Assert.IsTrue(basic.KittyTransfer());
        Assert.IsNull(basic.Supports(TerminalKittyGraphicsFeatures.UnicodePlaceholders), "Image transfer does not imply placeholders.");
        var features = TerminalProbeTests.Observe(session.Instance, "\x1b_Gi={0};OK\x1b\\\x1b_Gi={1},e=p,U=1,C=0,x=1,y=1,w=1,h=1;OK\x1b\\\x1b[?65;1c");
        Assert.IsTrue(features.Supports(TerminalKittyGraphicsFeatures.UnicodePlaceholders));
        Assert.IsFalse(features.Supports(TerminalKittyGraphicsFeatures.CursorMovementPolicy));
        Assert.IsNull(TerminalProbeTests.Observe(session.Instance, "\x1b[?65;1c").KittyTransfer());
    }

    [TestMethod]
    [DataRow("kitty(0.27.9)", false)]
    [DataRow("kitty(0.28.0)", true)]
    [DataRow("contour(9.99.0)", null)]
    public void OlderKittyVersionsStillSupplyPlaceholderSupport(string identity, bool? expected) {
        using var backend = new InMemoryTerminalBackend(new TerminalSize(80, 24), new TerminalCapabilities { AnsiEnabled = true, IsInputRedirected = false, IsOutputRedirected = false, ColorLevel = TerminalColorLevel.TrueColor });
        using var session = Terminal.Open(backend, new TerminalOptions(), force: true);
        var answer = TerminalProbeTests.Observe(session.Instance, "\x1b_Gi={0};OK\x1b\\\x1bP>|" + identity + "\x1b\\\x1b[?65;1c");
        Assert.AreEqual(expected, answer.Supports(TerminalKittyGraphicsFeatures.UnicodePlaceholders));
    }

    [TestMethod]
    public void PlaceholderCellsEncodeFullIdsAndOriginalCoordinatesWithoutPaletteConversion() {
        using var output = new StringWriter();
        var writer = new AnsiWriter(output);
        KittyPlaceholder.WriteRow(writer, 0x7f123456, 2, 3, 1);
        string row = output.ToString();
        Assert.Contains("\x1b[38;2;18;52;86;59m", row);
        Assert.Contains(char.ConvertFromUtf32(0x10eeee) + "\u030e\u0310", row);
        Assert.AreEqual(4, row.EnumerateRunes().Count(rune => rune.Value > 127));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => KittyPlaceholder.WriteRow(writer, 0, 0, 0, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => KittyPlaceholder.WriteRow(writer, 1, KittyPlaceholder.MaximumCells, 0, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => KittyPlaceholder.WriteRow(writer, 1, 0, KittyPlaceholder.MaximumCells, 1));
    }

    [TestMethod]
    public void WarmPlaceholderRowsDoNotAllocate() {
        var writer = new AnsiWriter(TextWriter.Null);
        for (int i = 0; i < 10; i++) { KittyPlaceholder.WriteRow(writer, 123, 10, 10, 20); }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) { KittyPlaceholder.WriteRow(writer, 123, 10, 10, 20); }
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
