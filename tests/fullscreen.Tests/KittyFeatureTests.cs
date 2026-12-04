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
        TerminalFeatureProbe.Record(session.Instance, new(true, true, false, false, metrics) {
            Kitty = new(true, KittyFeatures.UnicodePlaceholders, KittyFeatures.UnicodePlaceholders)
        });
        using var presenter = Assert.IsInstanceOfType<SixelChartPresenter>(ChartPresenters.Create(session.Instance, ChartRenderer.Native));
        Assert.IsTrue(presenter.ImagesOnly);
        Assert.AreEqual(CapabilitySupport.Supported, presenter.Kitty.GetSupport(KittyFeatures.UnicodePlaceholders));
        TerminalFeatureProbe.Record(session.Instance, new(true, true, false, false, metrics) { Kitty = new(false, KittyFeatures.None, KittyFeatures.None) });
        Assert.IsNull(ChartPresenters.Create(session.Instance), "An explicit negative query must override passive Kitty detection.");
    }

    [TestMethod]
    public void BasicTransmissionDoesNotImplyExtensionsAndRepliesAreMatchedStrictly() {
        KittyCapabilities state = default;
        Assert.IsTrue(KittyFeatureProbe.TryRead("\x1b_Gi=31;OK\x1b\\", ref state));
        Assert.IsTrue(state.Transmission);
        Assert.AreEqual(CapabilitySupport.Unknown, state.GetSupport(KittyFeatures.UnicodePlaceholders));
        foreach (string reply in new[] {
            "\x1b_Gi=932,e=p,U=1;OK\x1b\\", "\x1b_Gi=32,e=T,U=1;OK\x1b\\",
            "\x1b_Gi=32,i=32,e=p,U=1;OK\x1b\\", "\x1b_Gi=32,e=p,U=1;NO\x1b\\",
            "\x1b_Gi=32,e=p,U=1;OK-extra\x1b\\", "\x1b_Gi=bad,e=p,U=1;OK\x1b\\"
        }) {
            KittyFeatureProbe.TryRead(reply, ref state);
            Assert.AreEqual(CapabilitySupport.Unknown, state.GetSupport(KittyFeatures.UnicodePlaceholders));
        }
        KittyFeatureProbe.TryRead("\x1b_Gi=32,e=p,U=1,C=1,x=1,y=1,w=1,h=1;OK\x1b\\", ref state);
        Assert.AreEqual(CapabilitySupport.Supported, state.GetSupport(KittyFeatures.UnicodePlaceholders | KittyFeatures.CursorMovementPolicy | KittyFeatures.SourceRectangle));
        Assert.AreEqual(CapabilitySupport.Unknown, state.GetSupport(KittyFeatures.RelativePlacements));
        KittyFeatureProbe.TryRead("\x1b_Gi=33,e=p,P=0,Q=1,H=1,V=1;OK\x1b\\", ref state);
        Assert.AreEqual(CapabilitySupport.Unsupported, state.GetSupport(KittyFeatures.RelativePlacements));
    }

    [TestMethod]
    public void AnimationNeedsBothActionsAndPositivePlaceholderEvidenceSurvivesReplyOrder() {
        KittyCapabilities state = default;
        KittyFeatureProbe.TryRead("\x1b_Gi=35,e=a;OK\x1b\\", ref state);
        Assert.AreEqual(CapabilitySupport.Unknown, state.GetSupport(KittyFeatures.Animation));
        KittyFeatureProbe.TryRead("\x1b_Gi=36,e=f;OK\x1b\\", ref state);
        Assert.AreEqual(CapabilitySupport.Supported, state.GetSupport(KittyFeatures.Animation));
        KittyFeatureProbe.TryRead("\x1b_Gi=34,e=T,U=1,f=100,o=z;OK\x1b\\", ref state);
        KittyFeatureProbe.TryRead("\x1b_Gi=32,e=p,U=0;OK\x1b\\", ref state);
        Assert.AreEqual(CapabilitySupport.Supported, state.GetSupport(KittyFeatures.UnicodePlaceholders | KittyFeatures.Png | KittyFeatures.Deflate));
        KittyFeatureProbe.TryRead("\x1b_Gi=31;ENOTSUP\x1b\\", ref state);
        Assert.IsFalse(state.Transmission);
    }

    [TestMethod]
    [DataRow("kitty(0.27.9)", 2)]
    [DataRow("kitty(0.28.0)", 1)]
    [DataRow("kitty 0.31.0", 1)]
    [DataRow("contour(9.99.0)", 0)]
    [DataRow("ghostty 9.99.0", 0)]
    [DataRow("kitty(bad)", 0)]
    public void OnlyKittysOwnVersionsSupplyExtensionFallbacks(string identity, int expected) {
        var state = default(KittyCapabilities).WithVersion(identity);
        Assert.AreEqual((CapabilitySupport)expected, state.GetSupport(KittyFeatures.UnicodePlaceholders));
        Assert.IsNull(state.Transmission, "Identity alone is not transmission evidence.");
        if (expected != 0) {
            var negative = new KittyCapabilities(true, KittyFeatures.None, KittyFeatures.UnicodePlaceholders).WithVersion(identity);
            Assert.AreEqual(CapabilitySupport.Unsupported, negative.GetSupport(KittyFeatures.UnicodePlaceholders));
        }
    }

    [TestMethod]
    public void FencedProbeRecognizesKittyWithoutSixelAndTimeoutDiscardsPartialEvidence() {
        const string replies = "\x1b_Gi=31;OK\x1b\\\x1b_Gi=32,e=p,U=1;OK\x1b\\\x1b[?65;1c";
        var transport = new TerminalProbeTests.Transport(replies);
        var result = TerminalFeatureProbe.Read(transport, new(80, 24));
        Assert.IsTrue(result.Completed);
        Assert.IsTrue(result.Kitty.Transmission);
        Assert.AreEqual(CapabilitySupport.Supported, result.Kitty.GetSupport(KittyFeatures.UnicodePlaceholders));
        Assert.IsFalse(result.Sixel);
        CollectionAssert.AreEqual(new[] { TerminalFeatureProbe.DeviceQuery, TerminalFeatureProbe.KittyQuery }, transport.Queries);
        var timeout = TerminalFeatureProbe.Read(new TerminalProbeTests.Transport("\x1b_Gi=31;OK\x1b\\"), new(80, 24));
        Assert.IsFalse(timeout.Completed);
        Assert.IsNull(timeout.Kitty.Transmission);
    }

    [TestMethod]
    [DataRow("kitty(0.19.9)", (int)(KittyFeatures.None))]
    [DataRow("kitty(0.20.0)", (int)(KittyFeatures.CursorMovementPolicy | KittyFeatures.Animation))]
    [DataRow("kitty(0.21.9)", (int)(KittyFeatures.CursorMovementPolicy | KittyFeatures.Animation))]
    [DataRow("kitty(0.22.0)", (int)(KittyFeatures.CursorMovementPolicy | KittyFeatures.Animation | KittyFeatures.FrameComposition))]
    [DataRow("kitty(0.27.9)", (int)(KittyFeatures.CursorMovementPolicy | KittyFeatures.Animation | KittyFeatures.FrameComposition))]
    [DataRow("kitty(0.28.0)", (int)(KittyFeatures.CursorMovementPolicy | KittyFeatures.Animation | KittyFeatures.FrameComposition | KittyFeatures.UnicodePlaceholders))]
    [DataRow("kitty(0.30.9)", (int)(KittyFeatures.CursorMovementPolicy | KittyFeatures.Animation | KittyFeatures.FrameComposition | KittyFeatures.UnicodePlaceholders))]
    [DataRow("kitty(0.31.0)", (int)(KittyFeatures.CursorMovementPolicy | KittyFeatures.Animation | KittyFeatures.FrameComposition | KittyFeatures.UnicodePlaceholders | KittyFeatures.RelativePlacements))]
    [DataRow("kitty(1.0.0)", (int)(KittyFeatures.CursorMovementPolicy | KittyFeatures.Animation | KittyFeatures.FrameComposition | KittyFeatures.UnicodePlaceholders | KittyFeatures.RelativePlacements))]
    public void VersionFallbackPreservesEveryFeatureBoundary(string identity, int extensions) {
        var state = default(KittyCapabilities).WithVersion(identity);
        Assert.AreEqual((KittyFeatures)extensions | KittyFeatures.SourceRectangle | KittyFeatures.Png | KittyFeatures.Deflate, state.Supported);
        Assert.AreEqual(KittyFeatures.All, state.Known);
    }

    [TestMethod]
    public void WarmIdentityRepliesAllocateOnlyTheParsedVersion() {
        const string response = "\x1bP>|kitty(0.31.0)\x1b\\";
        KittyCapabilities state = default;
        for (int i = 0; i < 100; i++) {
            KittyFeatureProbe.TryRead(response, ref state);
        }
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) {
            KittyFeatureProbe.TryRead(response, ref state);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsLessThanOrEqualTo(3200L, allocated);
        Assert.AreEqual(KittyFeatures.All, state.Supported);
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
