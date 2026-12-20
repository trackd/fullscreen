using System.Globalization;
using System.Text.RegularExpressions;
using fullscreen.Charts;
using fullscreen.Hosting;
using XenoAtom.Ansi;
using XenoAtom.Terminal;
using XenoAtom.Terminal.Backends;

namespace fullscreen.Tests;

[TestClass]
[DoNotParallelize]
public sealed partial class TerminalProbeTests {
    /// <summary>A terminal that answers the startup query through XenoAtom's real input decoder.</summary>
    /// <remarks>Write {0} for the query's base image id, and {1} to {6} for its feature queries.</remarks>
    private sealed partial class Responder(string response) : StringWriter {
        private bool _answered;
        internal VirtualTerminalBackend? Backend { get; set; }
        internal int Queries { get; private set; }
        internal Action? OnQuery { get; set; }
        public override void Write(string? value) {
            base.Write(value);
            if (value?.Contains("\x1b[c", StringComparison.Ordinal) != true) { return; }
            Queries++;
            OnQuery?.Invoke();
            if (_answered || response.Length == 0) { return; }
            _answered = true;
            int id = ImageId().Match(value) is { Success: true } match ? Number(match) : 0;
            Backend!.FeedInput(Placeholder().Replace(response, found => (id + Number(found)).ToString(CultureInfo.InvariantCulture)));
        }
        [GeneratedRegex(@"_Gi=(\d+)")]
        private static partial Regex ImageId();
        [GeneratedRegex(@"\{(\d)\}")]
        private static partial Regex Placeholder();
    }

    private static (TerminalSession Session, Responder Output) Open(string response, TerminalGraphicsCapabilities? passive = null, int timeout = 1500, bool reset = true) {
        if (reset) TerminalFeatureProbe.Reset();
        var output = new Responder(response);
        var backend = new VirtualTerminalBackend(output, TextWriter.Null, new TerminalSize(80, 24), new TerminalCapabilities {
            AnsiEnabled = true, IsInputRedirected = false, IsOutputRedirected = false, ColorLevel = TerminalColorLevel.TrueColor,
            Graphics = passive ?? TerminalGraphicsCapabilities.None
        });
        output.Backend = backend;
        var options = new TerminalOptions();
        options.Graphics.ProbeTimeout = TimeSpan.FromMilliseconds(timeout);
        return (Terminal.Open(backend, options, force: true), output);
    }

    private static int Number(Match match) => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);

    internal static TerminalGraphicsProbeResult KittyAnswer(bool placeholders) =>
        new(true, false, false, new AnsiKittyGraphicsReply(1, null, "OK", "", null)) {
            KnownKittyFeatures = TerminalKittyGraphicsFeatures.UnicodePlaceholders,
            SupportedKittyFeatures = placeholders ? TerminalKittyGraphicsFeatures.UnicodePlaceholders : TerminalKittyGraphicsFeatures.None
        };

    /// <summary>Gives an existing test terminal a recorded answer.</summary>
    internal static TerminalGraphicsProbeResult Observe(TerminalInstance terminal, string response) {
        var backend = (InMemoryTerminalBackend)terminal.Backend;
        bool disabled = terminal.Options.Graphics.DisableProbing;
        terminal.Options.Graphics.DisableProbing = false;
        try {
            if (!terminal.IsInputRunning) { terminal.StartInput(new TerminalInputOptions { TreatControlCAsInput = true }); }
            int written = backend.GetOutText().Length;
            var query = terminal.Graphics.QuerySupportAsync().AsTask();
            string sent = "";
            Assert.IsTrue(SpinWait.SpinUntil(() => (sent = backend.GetOutText()[written..]).EndsWith("\x1b[c", StringComparison.Ordinal), 5000), "The probe was not sent.");
            int id = Number(SentImageId().Match(sent));
            backend.FeedInput(ReplyId().Replace(response, found => (id + Number(found)).ToString(CultureInfo.InvariantCulture)));
            return query.GetAwaiter().GetResult()!.Value;
        }
        finally {
            terminal.Options.Graphics.DisableProbing = disabled;
        }
    }
    [GeneratedRegex(@"_Gi=(\d+)")]
    private static partial Regex SentImageId();
    [GeneratedRegex(@"\{(\d)\}")]
    private static partial Regex ReplyId();

    [TestMethod]
    [DataRow("\x1b[?65;1;3;4;22c", true, true)]
    [DataRow("\x1b[?62;4c", true, false)]
    [DataRow("\x1b[?63;3c", false, true)]
    [DataRow("\x1b[?4c", false, false)]
    [DataRow("\x1b[?3c", false, false)]
    [DataRow("\x1b[4;4;800t\x1b[?62;1c", false, false)]
    public void Da1FlagsSelectOnlyAdvertisedProtocols(string response, bool sixel, bool regis) {
        var (session, output) = Open(response);
        using (session) {
            var answer = TerminalFeatureProbe.Get(session.Instance, TestContext.CancellationToken)!.Value;
            Assert.AreEqual(sixel, answer.SupportsSixel);
            Assert.AreEqual(regis, answer.SupportsRegis);
            Assert.AreEqual(sixel, answer.ToCapabilities().SupportedProtocols.Contains(TerminalGraphicsProtocol.Sixel));
            Assert.AreEqual(sixel || regis ? TerminalGraphicsSupportState.Confirmed : TerminalGraphicsSupportState.Unsupported, answer.ToCapabilities().SupportState);
            Assert.AreEqual(answer, TerminalFeatureProbe.Get(session.Instance, TestContext.CancellationToken));
            Assert.AreEqual(1, output.Queries, "One answer must serve every caller.");
        }
    }

    [TestMethod]
    [DataRow("\x1b[6;23;10t\x1b[8;24;80t\x1b[?65;4c", 10, 23)]
    [DataRow("\x1b[4;920;1300t\x1b[8;40;130t\x1b[?65;4c", 10, 23)]
    public void PixelReportsDetermineCellGeometry(string response, int width, int height) {
        var (session, _) = Open(response);
        using (session) {
            var metrics = TerminalFeatureProbe.Get(session.Instance, TestContext.CancellationToken)!.Value.PixelMetrics!.Value;
            Assert.AreEqual(width, metrics.CellPixelWidth);
            Assert.AreEqual(height, metrics.CellPixelHeight);
        }
    }

    [TestMethod]
    [DataRow("\x1b[6;0;10t\x1b[?65;4c")]
    [DataRow("\x1b[?65;4c")]
    public void MissingOrMalformedGeometryUsesTheFallbackCell(string response) {
        var (session, _) = Open(response);
        using (session) {
            using var presenter = Assert.IsInstanceOfType<SixelChartPresenter>(ChartPresenters.Create(session.Instance, cancellationToken: TestContext.CancellationToken));
            Assert.IsTrue(presenter.UsesFallbackMetrics);
            Assert.AreEqual(8, presenter.PixelMetrics.CellPixelWidth);
            Assert.IsFalse(session.Instance.TryReadEvent(out _), "Reply digits must not reach the application as keys.");
        }
    }

    [TestMethod]
    public void KeysTypedDuringTheQueryReachTheApplicationInOrder() {
        var (session, _) = Open("x\x1b[6;12;4t\x03\x1b[8;24;80t\x1b[?65;4c\x1b[1;3Dz");
        using (session) {
            Assert.IsTrue(TerminalFeatureProbe.Get(session.Instance, TestContext.CancellationToken)!.Value.SupportsSixel);
            var events = new List<string>();
            while (session.Instance.TryReadEvent(out var item)) {
                events.Add(item switch {
                    TerminalTextEvent text => text.Text,
                    TerminalKeyEvent key => $"{key.Modifiers}+{key.Key}+{(int?)key.Char}",
                    _ => item.GetType().Name
                });
            }
            Assert.AreEqual("None+Unknown+120 | x | Ctrl+Unknown+3 | Alt+Left+ | None+Unknown+122 | z", string.Join(" | ", events));
        }
    }

    [TestMethod]
    public void AnUnansweredQueryEnablesNothingAndIsNotRepeatedByLaterApps() {
        var (first, output) = Open("\x1b_Gi={0};OK\x1b\\\x1b[6;20;10t", timeout: 50);
        using (first) {
            Assert.IsNull(TerminalFeatureProbe.Get(first.Instance, TestContext.CancellationToken), "Replies without DA1 are incomplete evidence.");
            Assert.IsNull(ChartPresenters.Create(first.Instance, cancellationToken: TestContext.CancellationToken));
            Assert.AreEqual(1, output.Queries);
        }
        using var backend = new InMemoryTerminalBackend(new TerminalSize(80, 24), new TerminalCapabilities { AnsiEnabled = true, IsInputRedirected = false, IsOutputRedirected = false, ColorLevel = TerminalColorLevel.TrueColor });
        using var second = Terminal.Open(backend, new TerminalOptions(), force: true);
        try {
            Assert.IsNull(TerminalFeatureProbe.Get(second.Instance, TestContext.CancellationToken));
            Assert.IsFalse(second.Instance.IsInputRunning);
            Assert.DoesNotContain("\x1b[c", backend.GetOutText());
        }
        finally {
            TerminalFeatureProbe.Reset();
        }
    }

    [TestMethod]
    public void CancellationStopsTheWait() {
        using var stop = new CancellationTokenSource();
        var (session, output) = Open("", timeout: 30_000);
        output.OnQuery = stop.Cancel;
        try {
            using (session) {
                Assert.Throws<OperationCanceledException>(() => TerminalFeatureProbe.Get(session.Instance, stop.Token));
            }
            var (next, responder) = Open("\x1b[?65;4c", reset: false);
            using (next) {
                Assert.IsTrue(TerminalFeatureProbe.Get(next.Instance, TestContext.CancellationToken)!.Value.SupportsSixel);
                Assert.AreEqual(1, responder.Queries);
            }
        }
        finally {
            TerminalFeatureProbe.Reset();
        }
    }

    [TestMethod]
    public void RedirectedOrOptedOutTerminalsAreNotQueried() {
        foreach (bool redirected in new[] { true, false }) {
            TerminalFeatureProbe.Reset();
            using var backend = new InMemoryTerminalBackend(new TerminalSize(80, 24), new TerminalCapabilities { AnsiEnabled = true, IsInputRedirected = redirected, IsOutputRedirected = false, ColorLevel = TerminalColorLevel.TrueColor });
            using var session = Terminal.Open(backend, new TerminalOptions { Graphics = { DisableProbing = !redirected } }, force: true);
            Assert.IsNull(TerminalFeatureProbe.Get(session.Instance, TestContext.CancellationToken));
            Assert.IsFalse(session.Instance.IsInputRunning);
            Assert.DoesNotContain("\x1b[c", backend.GetOutText());
        }
    }

    [TestMethod]
    public void HostOptionsLeaveTheQueryEnabledWithTimeForSlowTerminals() {
        var options = FullscreenHost.CreateTerminalOptions();
        Assert.IsFalse(options.Graphics.DisableProbing);
        Assert.IsFalse(options.Graphics.DiscoverOnInputStart, "A second automatic query would compete with the startup query.");
        Assert.AreEqual(TerminalFeatureProbe.Timeout, options.Graphics.ProbeTimeout);
        Assert.AreEqual(TerminalWindowsVtInputDecoderMode.Enabled, options.WindowsVtInputDecoder);
    }

    [TestMethod]
    public void FactoryPrefersTheTerminalsAnswerAndFallsBackToXenoAtom() {
        using var backend = new InMemoryTerminalBackend(new TerminalSize(80, 24));
        var options = new TerminalOptions { ImplicitStartInput = true };
        options.Graphics.DisableProbing = true;
        options.Graphics.PreferredProtocol = TerminalGraphicsProtocol.Sixel;
        options.Graphics.ForcedPixelMetrics = new(800, 480, 10, 20, 80, 24);
        using var session = Terminal.Open(backend, options, force: true);
        using var fallback = Assert.IsInstanceOfType<SixelChartPresenter>(ChartPresenters.Create(session.Instance, cancellationToken: TestContext.CancellationToken));
        Assert.AreEqual(options.Graphics.ForcedPixelMetrics, fallback.Capabilities.PixelMetrics);
        Assert.IsTrue(fallback.CanPresent(TerminalGraphicsCapabilities.None));
        var positive = Observe(session.Instance, "\x1b[6;12;4t\x1b[8;24;80t\x1b[?65;3;4c");
        using var sixel = Assert.IsInstanceOfType<SixelChartPresenter>(ChartPresenters.Create(session.Instance, cancellationToken: TestContext.CancellationToken));
        Assert.IsNotNull(positive.PixelMetrics);
        Assert.AreEqual(positive.PixelMetrics, sixel.Capabilities.PixelMetrics);
        using var regis = Assert.IsInstanceOfType<RegisChartPresenterPrototype>(ChartPresenters.Create(session.Instance, ChartRenderer.Regis, cancellationToken: TestContext.CancellationToken));
        Assert.IsTrue(regis.CanPresent(TerminalGraphicsCapabilities.None));
        Observe(session.Instance, "\x1b[?65;4c");
        Assert.IsNull(ChartPresenters.Create(session.Instance, ChartRenderer.Regis, cancellationToken: TestContext.CancellationToken), "Sixel does not imply ReGIS.");
        Observe(session.Instance, "\x1b[?65;1c");
        Assert.IsNull(ChartPresenters.Create(session.Instance, cancellationToken: TestContext.CancellationToken), "A negative answer must override XenoAtom's guess.");
        Assert.IsNull(ChartPresenters.Create(session.Instance, ChartRenderer.Regis, cancellationToken: TestContext.CancellationToken));
    }

    public TestContext TestContext { get; set; }
}
