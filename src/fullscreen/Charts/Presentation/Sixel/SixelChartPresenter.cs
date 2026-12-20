using System.Diagnostics;
using XenoAtom.Ansi;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using static fullscreen.Charts.ChartClipping;
using fullscreen.Hosting;
using fullscreen.Media;

namespace fullscreen.Charts;
/// <summary>Presents managed chart rasters within XenoAtom's synchronized frame writer.</summary>
internal sealed class SixelChartPresenter(
    TerminalGraphicsCapabilities capabilities,
    TerminalPixelMetrics metrics
) : IBufferedTerminalGraphicsPresenter, ITerminalGraphicsPresenterDiagnostics {
    private readonly long _started = Stopwatch.GetTimestamp();
    internal bool HasPresented => _diagnostics.PresentationCount > 0;
    internal bool ImagesOnly { get; init; }
    internal bool AllowUndetectedImages { get; init; }
    internal TerminalGraphicsProbeResult? Probe { get; set; }
    internal TerminalInstance? OutputTerminal { get; set; }
    internal TerminalPixelMetrics PixelMetrics => metrics;
    internal bool UsesFallbackMetrics { get; init; }
    private TerminalGraphicsPresenterDiagnostics _diagnostics = new() {
        Name = "Sixel charts",
        Protocol = TerminalGraphicsProtocol.Sixel
    };
    public TerminalGraphicsPresenterDiagnostics GetDiagnosticsSnapshot() {
        var protocol = TerminalGraphicsProtocol.None;
        bool mixed = false;
        bool charts = false;
        foreach (var placement in _previous.Values) {
            charts |= placement.ChartPayload is not null;
            var current = placement.ChartPayload is not null ? TerminalGraphicsProtocol.Sixel : placement.ImageProtocol;
            if (protocol != TerminalGraphicsProtocol.None && protocol != current) {
                mixed = true;
            }
            protocol = current;
        }
        return _diagnostics with {
            Protocol = mixed ? TerminalGraphicsProtocol.None : protocol,
            Name = charts ? "Sixel charts · " + string.Join(", ", _previous.Values.Where(placement => placement.ChartPayload is not null).Select(placement => placement.Key.Kind).Distinct())
                : mixed ? "Mixed image protocols" : protocol switch {
                    TerminalGraphicsProtocol.Kitty => "Kitty images",
                    TerminalGraphicsProtocol.ITerm2 => "Inline images (iTerm2)",
                    TerminalGraphicsProtocol.Sixel => "Sixel images",
                    _ => "Graphics (idle)"
                },
            AverageEncodeDuration = _diagnostics.EncodedFrameCount == 0 ? TimeSpan.Zero : TimeSpan.FromTicks(_diagnostics.TotalEncodeDuration.Ticks / _diagnostics.EncodedFrameCount),
            EffectiveFramesPerSecond = _diagnostics.EncodedFrameCount / Math.Max(Stopwatch.GetElapsedTime(_started).TotalSeconds, double.Epsilon)
        };
    }
    private sealed record Placement(
        Rectangle Bounds,
        Rectangle Clip,
        ChartPixelKey Key,
        int CellWidth,
        int CellHeight,
        string? ImagePayload,
        SixelPayload? ChartPayload,
        Rectangle[] Windows,
        Color? Background,
        Visual? Window,
        TerminalGraphicsProtocol ImageProtocol = TerminalGraphicsProtocol.None,
        uint ImageId = 0,
        bool Virtual = false,
        Files.ImagePreview? ImageSource = null
    ) {
        internal ReadOnlySpan<char> Payload => ChartPayload is { } chart ? chart.Span : ImagePayload.AsSpan();
    }
    private Dictionary<ulong, Placement> _previous = [], _next = [];
    private readonly SixelPlot _plot = new();
    private readonly SixelEncoder _encoder = new();
    private byte[] _cropped = [];
    private readonly List<Rectangle> _windows = [];
    private readonly List<(Visual? Owner, Rectangle Bounds)> _overlays = [];
    private bool _screenClearPending;
    private bool _debugVisible;
    private readonly Dictionary<uint, Upload> _uploads = [];
    private readonly List<uint> _staleUploads = [];
    private readonly HashSet<uint> _invalidatedImages = [];
    private readonly record struct Upload(Files.ImagePreview Owner, object Identity, int Columns, int Rows);
    public TerminalGraphicsCapabilities Capabilities => capabilities;

    public bool CanPresent(TerminalGraphicsCapabilities detected) =>
        (AllowUndetectedImages || SupportsSixel(capabilities) || Files.ImagePreview.SupportsDirect(capabilities)) && metrics.CellPixelWidth > 0 && metrics.CellPixelHeight > 0;
    internal static bool SupportsSixel(TerminalGraphicsCapabilities detected) =>
        detected.SupportState is not (TerminalGraphicsSupportState.Disabled or TerminalGraphicsSupportState.Unsupported)
        && !detected.IsMultiplexer
        && detected.SupportedProtocols.Contains(TerminalGraphicsProtocol.Sixel);
    private void RefreshWindows(TerminalGraphicsPresentContext context) {
        _overlays.Clear();
        var debug = TerminalOverlayBounds.Debug(context.App);
        if (debug.Width > 0 && debug.Height > 0) {
            _overlays.Add((null, debug));
        }

        foreach (var visual in context.App.Root.EnumerateVisualsDepthFirst()) {
            if (visual is Hosting.FullscreenChrome chrome) {
                _overlays.Add((null, chrome.CloseBounds));
                if (chrome.DiagnosticsBounds is { Width: > 0, Height: > 0 } diagnostics) {
                    _overlays.Add((null, diagnostics));
                }
            }

            if (visual is Chart chart && visual.IsVisible) {
                foreach (var bounds in chart.AnnotationBounds) {
                    _overlays.Add((null, bounds));
                }
            }

            if (visual is not Hosting.TerminalDiagnosticsOverlay && visual.IsVisible && visual.Parent is WindowLayer layer && !ReferenceEquals(visual, layer.Content)) {
                _overlays.Add((visual, TerminalOverlayBounds.Window(visual)));
            }
        }
        SelectWindows(null);
    }

    private Visual? SelectWindows(Visual? source) {
        _windows.Clear();
        int containingWindow = -1;
        for (int index = 0; index < _overlays.Count; index++) {
            var (owner, _) = _overlays[index];
            if (owner is not null) {
                for (var ancestor = source; ancestor is not null; ancestor = ancestor.Parent) {
                    if (ReferenceEquals(ancestor, owner)) {
                        containingWindow = index;
                        break;
                    }
                }
            }
        }
        for (int index = 0; index < _overlays.Count; index++) {
            var (owner, bounds) = _overlays[index];
            // Only windows above the source's containing window may cover it.
            if (owner is null || index > containingWindow) {
                _windows.Add(bounds);
            }
        }
        return containingWindow < 0 ? null : _overlays[containingWindow].Owner;
    }

    private bool Covered(Rectangle clip) {
        foreach (var window in _windows) {
            if (window.Intersects(clip)) {
                return true;
            }
        }

        return false;
    }

    private bool SameWindows(Placement placement) =>
        placement.Windows.AsSpan().SequenceEqual(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_windows));
    private bool UsePlaceholders(Files.ImagePreview? image, Rectangle bounds) =>
        image?.ActualProtocol == TerminalGraphicsProtocol.Kitty && image.SourceIdentity is not null
        && image.ImageId != 0 && !Capabilities.IsMultiplexer
        && Probe is { } probe && probe.KittyTransfer() != false
        && probe.Supports(TerminalKittyGraphicsFeatures.UnicodePlaceholders) == true
        && image.FitsPlaceholderGrid(bounds.Width, bounds.Height, metrics.CellPixelWidth, metrics.CellPixelHeight)
        && bounds.Width is > 0 && bounds.Height is > 0
        && bounds.Width <= KittyPlaceholder.MaximumCells && bounds.Height <= KittyPlaceholder.MaximumCells;

    private bool PendingOutput(TerminalGraphicsPresentContext context) {
        if (!_screenClearPending) {
            foreach (var placement in _previous.Values) {
                if (placement.Virtual && (placement.ImageSource is not { } image || context.App.IsDebugOverlayVisible
                    || context.TextFrameKind != TerminalGraphicsTextFrameKind.None && placement.Clip.Intersects(context.TextRepaintBounds)
                    || image.App != context.App || image.ImageBounds != placement.Bounds
                    || !ReferenceEquals(image.Payload, placement.ImagePayload))) {
                    context.TryInvalidateText(placement.Clip);
                    _invalidatedImages.Add(placement.ImageId);
                }
            }
        }
        return true;
    }
    public bool HasPendingOutput(GraphicsCommandBuffer current, TerminalGraphicsPresentContext context) {
        _invalidatedImages.Clear();
        // This runs before the text renderer. By PresentAsync its diff state has
        // already been reset, so retain the clear decision for the entire frame.
        _screenClearPending = context.TextFrameKind == TerminalGraphicsTextFrameKind.Full
            && (context.HostKind == XenoAtom.Terminal.UI.Hosting.TerminalHostKind.Inline || context.WillClearTextScreen);
        foreach (var upload in _uploads.Values) {
            if (Stale(upload, context.App)) { return PendingOutput(context); }
        }
        // XenoAtom reports the F12 rectangle once its frame is complete. Draw one more
        // frame when it opens, so an idle app masks graphics; unchanged payloads stay cached.
        bool debugVisible = context.App.IsDebugOverlayVisible;
        if (debugVisible && !_debugVisible) {
            context.App.RequestFullRender();
        }
        _debugVisible = debugVisible;
        if (debugVisible) {
            return PendingOutput(context);
        }
        if (current.Count == 0) {
            return _previous.Count != 0 && PendingOutput(context);
        }

        var pixelMetrics = metrics;
        RefreshWindows(context);
        int count = 0;
        foreach (var command in current) {
            var chart = ImagesOnly ? null : command.Content.Source as Chart;
            string? image = (command.Content.Source as Files.ImagePreview)?.Payload;
            if (chart is null && image is null) {
                continue;
            }
            var containingWindow = SelectWindows(command.Content.Source as Visual);
            bool placeholders = UsePlaceholders(command.Content.Source as Files.ImagePreview, command.CellBounds);

            var clip = Intersect(
                Intersect(command.CellBounds, command.ClipBounds),
                new(0, 0, context.ViewportBounds.Width, context.ViewportBounds.Height)
            );
            if (clip.Width <= 0 || clip.Height <= 0
                || chart is not null && (long)command.CellBounds.Width * pixelMetrics.CellPixelWidth * command.CellBounds.Height * pixelMetrics.CellPixelHeight > 16_777_216
                || image is not null && !placeholders && (clip != command.CellBounds || Covered(clip))) {
                continue;
            }

            count++;
            var key = chart?.PixelKey ?? default;
            if (!_previous.TryGetValue(command.VisualRenderId, out var previous)
                || previous.Bounds != command.CellBounds
                || previous.Clip != clip
                || previous.Key != key
                || previous.Virtual != placeholders
                || (image is null || placeholders) && !SameWindows(previous)
                || !ReferenceEquals(previous.Window, containingWindow)
                || image is not null && !ReferenceEquals(previous.ImagePayload, image)
                || previous.CellWidth != pixelMetrics.CellPixelWidth
                || previous.CellHeight != pixelMetrics.CellPixelHeight
                || NeedsRepaint(previous, context)) {
                return PendingOutput(context);
            }
        }

        return count != _previous.Count && PendingOutput(context);
    }

    public ValueTask PresentAsync(
        GraphicsCommandBuffer current,
        TerminalGraphicsPresentContext context,
        CancellationToken cancellationToken
    ) =>
        throw new NotSupportedException("Sixel charts require the buffered frame writer.");
    public ValueTask PresentAsync(
        GraphicsCommandBuffer current,
        TerminalGraphicsPresentContext context,
        AnsiWriter writer,
        CancellationToken cancellationToken
    ) {
        long started = Stopwatch.GetTimestamp();
        _diagnostics = _diagnostics with {
            PresentationCount = _diagnostics.PresentationCount + 1,
            LastCommandCount = current.Count,
            LastEncodedFrameCount = 0,
            LastEncodeDuration = TimeSpan.Zero,
            LastPayloadByteCount = 0,
            LastCacheHitCount = 0,
            LastCacheMissCount = 0,
            LastCacheStoreCount = 0
        };
        try {
            return PresentCore(current, context, writer, cancellationToken);
        }
        finally {
            _screenClearPending = false;
            _invalidatedImages.Clear();
            _diagnostics = _diagnostics with {
                LastPresentationDuration = Stopwatch.GetElapsedTime(started)
            };
        }
    }

    private ValueTask PresentCore(
        GraphicsCommandBuffer current,
        TerminalGraphicsPresentContext context,
        AnsiWriter writer,
        CancellationToken cancellationToken
    ) {
        var pixelMetrics = metrics;
        int cellWidth = pixelMetrics.CellPixelWidth, cellHeight = pixelMetrics.CellPixelHeight;
        if (cellWidth <= 0 || cellHeight <= 0) {
            return ValueTask.CompletedTask;
        }

        var next = _next;
        next.Clear();
        RefreshWindows(context);
        // Resolve the visible rectangle before rasterizing. Crop pixels afterward so
        // scrolling/clipping does not stretch the time axis into the clipped region.
        foreach (var command in current) {
            var chart = ImagesOnly ? null : command.Content.Source as Chart;
            // Encoded image payloads are retained at their fitted size; they cannot be cropped.
            string? image = (command.Content.Source as Files.ImagePreview)?.Payload;
            if (chart is null && image is null) {
                continue;
            }
            var containingWindow = SelectWindows(command.Content.Source as Visual);
            bool placeholders = UsePlaceholders(command.Content.Source as Files.ImagePreview, command.CellBounds);

            var key = chart?.PixelKey ?? default;
            var bounds = command.CellBounds;
            var clip = Intersect(
                Intersect(bounds, command.ClipBounds),
                new(0, 0, context.ViewportBounds.Width, context.ViewportBounds.Height)
            );
            // Finished image payloads cannot be masked; managed chart rasters can.
            if (image is not null && !placeholders && Covered(clip)) {
                continue;
            }

            if (clip.Width <= 0 || clip.Height <= 0
                || chart is not null && (long)bounds.Width * cellWidth * bounds.Height * cellHeight > 16_777_216
                || image is not null && !placeholders && clip != bounds) {
                continue;
            }

            SixelPayload? payload;
            if (_previous.TryGetValue(command.VisualRenderId, out var previous) && previous.Bounds == bounds
                && previous.Virtual == placeholders
                && previous.Clip == clip
                && previous.Key == key
                && (image is not null && !placeholders || SameWindows(previous))
                && ReferenceEquals(previous.Window, containingWindow)
                && (image is null || ReferenceEquals(previous.ImagePayload, image))
                && previous.CellWidth == cellWidth
                && previous.CellHeight == cellHeight) {
                _diagnostics = _diagnostics with {
                    CacheHitCount = _diagnostics.CacheHitCount + 1,
                    LastCacheHitCount = _diagnostics.LastCacheHitCount + 1
                };
                next[command.VisualRenderId] = previous;
                continue;
            }
            else {
                _diagnostics = _diagnostics with {
                    CacheMissCount = _diagnostics.CacheMissCount + 1,
                    LastCacheMissCount = _diagnostics.LastCacheMissCount + 1
                };
                if (image is not null) {
                    var source = (Files.ImagePreview)command.Content.Source!;
                    next[command.VisualRenderId] = new(bounds, clip, key, cellWidth, cellHeight, image, null,
                        placeholders ? [.. _windows] : [], source.GetTheme().BaseTextStyle().TryGetBackground(out var imageBackground) ? imageBackground : null,
                        containingWindow, source.ActualProtocol, source.ImageId, placeholders, source);
                    continue;
                }

                payload = previous?.ChartPayload ?? new SixelPayload();
                chart!.DrawPixels(_plot, checked(bounds.Width * cellWidth), checked(bounds.Height * cellHeight));
                int width = clip.Width * cellWidth, height = clip.Height * cellHeight;
                long encodeStarted = Stopwatch.GetTimestamp();
                if (clip == bounds && !Covered(clip)) {
                    _encoder.EncodePlot(_plot, payload);
                }
                else {
                    int size = checked(width * height);
                    if (_cropped.Length < size) {
                        _cropped = new byte[size];
                    }

                    for (int y = 0; y < height; y++) {
                        _plot.Pixels.Slice(
                            ((clip.Y - bounds.Y) * cellHeight + y) * _plot.Width + (clip.X - bounds.X) * cellWidth,
                            width
                        ).CopyTo(_cropped.AsSpan(y * width));
                    }

                    // Reserve native text/popup cells, rather than painting a text
                    // overlay. P2=1 preserves omitted pixels on supporting terminals.
                    foreach (var window in _windows) {
                        var covered = Intersect(clip, window);
                        if (covered.Width <= 0 || covered.Height <= 0) {
                            continue;
                        }

                        for (int y = (covered.Y - clip.Y) * cellHeight; y < (covered.Bottom - clip.Y) * cellHeight; y++) {
                            _cropped.AsSpan(y * width + (covered.X - clip.X) * cellWidth, covered.Width * cellWidth).Clear();
                        }
                    }

                    _encoder.EncodeFrame(_cropped.AsSpan(0, size), width, height, _plot.Palette, payload);
                }

                var elapsed = Stopwatch.GetElapsedTime(encodeStarted);
                // Sixel payloads contain only ASCII, so characters equal encoded bytes.
                _diagnostics = _diagnostics with {
                    EncodedFrameCount = _diagnostics.EncodedFrameCount + 1,
                    LastEncodedFrameCount = _diagnostics.LastEncodedFrameCount + 1,
                    TotalEncodeDuration = _diagnostics.TotalEncodeDuration + elapsed,
                    LastEncodeDuration = _diagnostics.LastEncodeDuration + elapsed,
                    PayloadByteCount = _diagnostics.PayloadByteCount + payload.Length,
                    LastPayloadByteCount = _diagnostics.LastPayloadByteCount + payload.Length,
                    CacheStoreCount = _diagnostics.CacheStoreCount + 1,
                    LastCacheStoreCount = _diagnostics.LastCacheStoreCount + 1
                };
            }

            next[command.VisualRenderId] = new(bounds, clip, key, cellWidth, cellHeight, null, payload, [.. _windows], key.Background, containingWindow);
        }

        writer.SaveCursor();
        try {
            ReleaseStaleUploads(writer, context.App);
            bool cleared = false;
            foreach (var (id, previous) in _previous) {
                if (next.TryGetValue(id, out var placement) && placement.Clip == previous.Clip) {
                    continue;
                }

                if (!previous.Virtual) { DeleteImage(writer, previous); }
                // Kitty deletes its retained image separately. Erasing cells here would wipe text
                // already repainted at the old location, for example a checklist scrolled into view.
                if (previous.ImageProtocol != TerminalGraphicsProtocol.Kitty) {
                    SetBackground(writer, previous.Background);
                    SelectWindows(previous.Window);
                    Erase(writer, previous.Clip, _windows, context.ViewportBounds);
                    cleared = true;
                }
            }

            foreach (var (id, placement) in next) {
                cancellationToken.ThrowIfCancellationRequested();
                bool changed = !_previous.TryGetValue(id, out var old) || old != placement;
                bool repainted = NeedsRepaint(placement, context);
                if (!changed && !repainted && !cleared) {
                    continue;
                }

                // Transparent Sixel is not a retained image replacement on every
                // terminal. Erase cells, rather than encoding background pixels.
                if (changed && old is not null && old.Clip == placement.Clip) {
                    if (!old.Virtual) { DeleteImage(writer, old); }
                    if (old.ImageProtocol != TerminalGraphicsProtocol.Kitty) {
                        SetBackground(writer, placement.Background);
                        SelectWindows(placement.Window);
                        Erase(writer, placement.Clip, _windows, context.ViewportBounds);
                    }
                }

                if (placement.Virtual) {
                    PresentPlaceholders(writer, placement, context);
                    continue;
                }
                if (_uploads.Remove(placement.ImageId)) { DeleteImage(writer, placement.ImageId); }
                writer.CursorPosition(
                    placement.Clip.Y + context.ViewportBounds.Y + 1,
                    placement.Clip.X + context.ViewportBounds.X + 1
                );
                writer.Write(placement.Payload);
            }

            (_previous, _next) = (_next, _previous);
            _next.Clear();
            if (cleared) {
                context.App.RequestFullRender();
            }
        }
        finally {
            writer.RestoreCursor();
        }

        return ValueTask.CompletedTask;
    }

    // Kitty retains placements independently of text cells. Only a full screen clear
    // invalidates them; dirty text and unrelated overlay geometry need no upload.
    private bool NeedsRepaint(Placement placement, TerminalGraphicsPresentContext context) =>
        placement.Virtual && _invalidatedImages.Contains(placement.ImageId)
        || context.TextFrameKind != TerminalGraphicsTextFrameKind.None
        && (placement.Virtual || placement.ImageProtocol != TerminalGraphicsProtocol.Kitty
            || context.TextFrameKind == TerminalGraphicsTextFrameKind.Full
            && _screenClearPending)
        && placement.Clip.Intersects(context.TextRepaintBounds);

    private static void SetBackground(AnsiWriter writer, Color? color) {
        if (color is { } value) {
            var rgb = value.ToRgb();
            Span<char> command = stackalloc char[48];
            if (!command.TryWrite($"\x1b[48;2;{rgb.R};{rgb.G};{rgb.B}m", out int written)) {
                throw new InvalidOperationException("Failed to format a chart background command.");
            }
            writer.Write(command[..written]);
        }
    }

    private static void DeleteImage(AnsiWriter writer, Placement placement) {
        if (placement.ImageProtocol == TerminalGraphicsProtocol.Kitty) {
            DeleteImage(writer, placement.ImageId);
        }
    }

    private static void DeleteImage(AnsiWriter writer, uint id) {
        Span<char> command = stackalloc char[64];
        command.TryWrite(System.Globalization.CultureInfo.InvariantCulture, $"\x1b_Ga=d,d=I,i={id},q=2;\x1b\\", out int written);
        writer.Write(command[..written]);
    }

    private static bool Stale(Upload upload, TerminalApp app) =>
        !ReferenceEquals(upload.Owner.App, app) || !ReferenceEquals(upload.Owner.SourceIdentity, upload.Identity)
        || upload.Owner.ActualProtocol != TerminalGraphicsProtocol.Kitty;

    private void ReleaseStaleUploads(AnsiWriter writer, TerminalApp app) {
        _staleUploads.Clear();
        foreach (var (id, upload) in _uploads) {
            if (Stale(upload, app)) {
                DeleteImage(writer, id);
                _staleUploads.Add(id);
            }
        }
        foreach (uint id in _staleUploads) { _uploads.Remove(id); }
    }

    private void PresentPlaceholders(AnsiWriter writer, Placement placement, TerminalGraphicsPresentContext context) {
        var image = placement.ImageSource!;
        var bounds = placement.Bounds;
        if (!_uploads.TryGetValue(placement.ImageId, out var upload)) {
            Span<char> header = stackalloc char[96];
            header.TryWrite(System.Globalization.CultureInfo.InvariantCulture, $"\x1b_Ga=t,f=100,t=d,q=2,i={placement.ImageId},", out int written);
            writer.Write(header[..written]);
            // Reuse the already encoded data and continuation packets, without copying
            // another Base64 payload or retaining size-specific terminal uploads.
            var payload = placement.ImagePayload!.AsSpan();
            writer.Write(payload[payload.IndexOf("m=")..]);
            upload = new(image, image.SourceIdentity!, 0, 0);
        }
        if (upload.Columns != bounds.Width || upload.Rows != bounds.Height) {
            Span<char> command = stackalloc char[112];
            command.TryWrite(System.Globalization.CultureInfo.InvariantCulture, $"\x1b_Ga=p,U=1,i={placement.ImageId},p=1,c={bounds.Width},r={bounds.Height},q=2;\x1b\\", out int written);
            writer.Write(command[..written]);
            upload = upload with { Columns = bounds.Width, Rows = bounds.Height };
        }
        _uploads[placement.ImageId] = upload;
        for (int y = placement.Clip.Y; y < placement.Clip.Bottom; y++) {
            int x = placement.Clip.X;
            while (x < placement.Clip.Right) {
                if (Contains(placement.Windows, x, y)) { x++; continue; }
                int start = x++;
                while (x < placement.Clip.Right && !Contains(placement.Windows, x, y)) { x++; }
                writer.CursorPosition(y + context.ViewportBounds.Y + 1, start + context.ViewportBounds.X + 1);
                KittyPlaceholder.WriteRow(writer, placement.ImageId, y - bounds.Y, start - bounds.X, x - start, placement.Background);
            }
        }
    }

    private static bool Contains(Rectangle[] windows, int x, int y) {
        foreach (var window in windows) {
            if (x >= window.X && x < window.Right && y >= window.Y && y < window.Bottom) { return true; }
        }
        return false;
    }

    public void Reset() {
        if (OutputTerminal is { } terminal && (_uploads.Count != 0 || _previous.Count != 0)) {
            terminal.WriteAtomic((AnsiWriter writer) => {
                foreach (uint id in _uploads.Keys) { DeleteImage(writer, id); }
                foreach (var placement in _previous.Values) {
                    if (!placement.Virtual) { DeleteImage(writer, placement); }
                }
            });
            terminal.Flush();
        }
        _uploads.Clear();
        _invalidatedImages.Clear();
        _screenClearPending = false;
        _previous.Clear();
        _next.Clear();
        _windows.Clear();
    }

    public void Dispose() =>
        Reset();
}
