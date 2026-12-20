using System.Runtime.CompilerServices;
using fullscreen.Hosting;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;

namespace fullscreen.Charts;
/// <summary>Creates chart graphics presenters for an existing XenoAtom terminal session.</summary>
public static class ChartPresenters {
    private static readonly ConditionalWeakTable<TerminalInstance, ITerminalGraphicsPresenter> Presenters = [];
    /// <summary>Asks the terminal which graphics it supports, with XenoAtom detection as a fallback.</summary>
    /// <remarks>Call before running the TUI. Starts terminal input if needed. A complete DA1 response takes precedence over XenoAtom detection.
    /// Pass the result to TerminalAppOptions.GraphicsPresenter and dispose it with the application.</remarks>
    /// <param name="terminal">The terminal instance receiving graphics output.</param>
    /// <param name="renderer">The chart rendering mode selected by the host. Defaults to ChartRenderer.Auto.</param>
    /// <param name="metrics">The terminal pixel and cell dimensions, or null to use detected metrics. Defaults to
    /// null.</param>
    /// <returns>The presenter, or null when terminal-cell rendering is used.</returns>
    /// <param name="cancellationToken">Cancels the startup query before the TUI begins processing input.</param>
    public static ITerminalGraphicsPresenter? Create(
        TerminalInstance terminal,
        ChartRenderer renderer = ChartRenderer.Auto,
        TerminalPixelMetrics? metrics = null,
        CancellationToken cancellationToken = default
    ) => Create(terminal, renderer, metrics, false, cancellationToken);

    internal static ITerminalGraphicsPresenter? Create(
        TerminalInstance terminal,
        ChartRenderer renderer,
        TerminalPixelMetrics? metrics,
        bool forceImages,
        CancellationToken cancellationToken = default
    ) {
        ArgumentNullException.ThrowIfNull(terminal);
        if (!Enum.IsDefined(renderer)) {
            throw new ArgumentOutOfRangeException(nameof(renderer));
        }
        cancellationToken.ThrowIfCancellationRequested();

        // Image transports are independent of the selected chart renderer.
        var evidence = TerminalFeatureProbe.Get(terminal, cancellationToken);
        // The backend keeps the passive result; terminal.Graphics also contains the probe's.
        var passive = terminal.Backend.Capabilities.Graphics;
        var capabilities = evidence?.ToCapabilities() ?? passive;
        // DA1 has no Kitty/iTerm2 bit. Preserve passive direct-image detection alongside DA1's Sixel result.
        if (Files.ImagePreview.SupportsDirect(passive) && capabilities.SupportState != TerminalGraphicsSupportState.Disabled) {
            capabilities = new TerminalGraphicsCapabilities {
                SupportState = passive.SupportState,
                SupportedProtocols = [.. capabilities.SupportedProtocols.Union(passive.SupportedProtocols.Where(protocol => protocol == TerminalGraphicsProtocol.ITerm2 || protocol == TerminalGraphicsProtocol.Kitty && evidence?.KittyTransfer() != false))],
                PreferredProtocol = passive.PreferredProtocol,
                IsMultiplexer = passive.IsMultiplexer,
                SupportsStaticImages = true,
                SupportsRealTimeUpdates = capabilities.SupportsRealTimeUpdates,
                PixelMetrics = capabilities.PixelMetrics ?? passive.PixelMetrics,
                DetectionSource = capabilities.DetectionSource + " + " + passive.DetectionSource,
                Diagnostics = capabilities.Diagnostics
            };
        }
        bool fallbackMetrics = (metrics ?? evidence?.PixelMetrics) is not { CellPixelWidth: > 0, CellPixelHeight: > 0 }
            && capabilities.PixelMetrics is not { CellPixelWidth: > 0, CellPixelHeight: > 0 };
        var imageMetricsCandidate = metrics ?? evidence?.PixelMetrics ?? capabilities.PixelMetrics;
        metrics = FullscreenHost.ResolveChartMetrics(
            capabilities,
            metrics ?? evidence?.PixelMetrics ?? passive.PixelMetrics,
            terminal.Size);
        if (metrics is null && (forceImages || Files.ImagePreview.SupportsDirect(capabilities))) {
            metrics = imageMetricsCandidate is { CellPixelWidth: > 0, CellPixelHeight: > 0 }
                ? imageMetricsCandidate
                : new TerminalPixelMetrics(terminal.Size.Columns * 8, terminal.Size.Rows * 16, 8, 16, terminal.Size.Columns, terminal.Size.Rows);
        }
        ITerminalGraphicsPresenter? presenter = renderer switch {
            ChartRenderer.Native when (forceImages || SixelChartPresenter.SupportsSixel(capabilities) || Files.ImagePreview.SupportsDirect(capabilities))
                && metrics is { } nativeImageMetrics => new SixelChartPresenter(capabilities, nativeImageMetrics) { ImagesOnly = true, AllowUndetectedImages = forceImages },
            ChartRenderer.Native => null,
            // ChartRenderer.Drcs => new DrcsChartPresenter(capabilities),
            // ChartRenderer.DrcsUniversal => new DrcsChartPresenter(capabilities, DrcsFontScope.Universal),
            ChartRenderer.Regis when evidence is { SupportsRegis: true } answer => new RegisChartPresenterPrototype(terminal, answer.ToCapabilities()),
            ChartRenderer.Auto or ChartRenderer.Sixel when SixelChartPresenter.SupportsSixel(capabilities)
                && metrics is { CellPixelWidth: > 0, CellPixelHeight: > 0 } value => new SixelChartPresenter(capabilities, value) { UsesFallbackMetrics = fallbackMetrics },
            _ when Files.ImagePreview.SupportsDirect(capabilities)
                && metrics is { CellPixelWidth: > 0, CellPixelHeight: > 0 } imageMetrics => new SixelChartPresenter(capabilities, imageMetrics) { ImagesOnly = true },
            _ when forceImages && metrics is { } forcedMetrics => new SixelChartPresenter(capabilities, forcedMetrics) { ImagesOnly = true, AllowUndetectedImages = true },
            _ => null
        };
        if (presenter is not null) {
            if (presenter is SixelChartPresenter images) {
                images.Probe = evidence;
                images.OutputTerminal = terminal;
            }
            Register(terminal, presenter);
        }
        else {
            Presenters.Remove(terminal);
        }

        return presenter;
    }

    internal static void Register(TerminalInstance terminal, ITerminalGraphicsPresenter presenter) {
        Presenters.Remove(terminal);
        Presenters.Add(terminal, presenter);
    }

    internal static bool Supports(
        TerminalApp? app,
        GraphKind kind
    ) =>
        app is { IsGraphicsPresentationEnabled: true }
        && Presenters.TryGetValue(app.Terminal, out var presenter)
        && (presenter is SixelChartPresenter { ImagesOnly: false } || presenter is DrcsChartPresenter && kind <= GraphKind.BoxPlot
        || presenter is RegisChartPresenterPrototype && RegisChartPresenterPrototype.Supports(kind));
}
