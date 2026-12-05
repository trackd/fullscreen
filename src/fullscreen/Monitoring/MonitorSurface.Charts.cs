using System.Globalization;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Rendering;
using MetricHistory = fullscreen.Charts.TimeSeries;

namespace fullscreen.Monitoring;

public sealed partial class MonitorSurface {
    internal static readonly MonitorView[] NavigationViews = [
        MonitorView.Processes,
        MonitorView.Services,
        MonitorView.Network,
        MonitorView.Gpu,
        MonitorView.Disks,
        MonitorView.Users,
        MonitorView.Dashboard
    ];
    private readonly List<Charts.BuiltInTrend> _plots = [.. Enumerable.Range(0, 8).Select(_ => new Charts.BuiltInTrend { Interactive = false })];
    private XenoAtom.Terminal.UI.Geometry.Rectangle[] _chartBounds = new XenoAtom.Terminal.UI.Geometry.Rectangle[8];
    private int _chartCount;
    private readonly record struct PlotHit(
        int X,
        int Y,
        int Width,
        int Height,
        MetricHistory History,
        MetricHistory? Secondary,
        bool Rate,
        bool Bytes
    );
    private PlotHit[] _plotHits = new PlotHit[8];
    private int _plotHitCount;
    private int _inspectX = -1, _inspectY = -1;
    private static readonly TimeSpan PlotWindow = TimeSpan.FromSeconds(120);
    private void InspectPlot(
        CellBuffer buffer,
        int x,
        int y,
        int width,
        int height,
        MetricHistory history,
        Style style,
        MetricHistory? secondary = null,
        bool rate = false,
        bool bytes = false
    ) {
        if (width <= 0 || height <= 0) {
            return;
        }

        DateTimeOffset end = secondary is not null && secondary.Latest > history.Latest ? secondary.Latest : history.Latest;
        if (_plotHitCount == _plotHits.Length) { Array.Resize(ref _plotHits, _plotHits.Length * 2); }
        _plotHits[_plotHitCount++] = new(x, y, width, height, history, secondary, rate, bytes);

        if (_inspectX >= x && _inspectX < x + width && _inspectY >= y && _inspectY < y + height) {
            double seconds = PlotWindow.TotalSeconds * (1 - (double)(_inspectX - x) / Math.Max(1, width - 1));
            DateTimeOffset time = end.AddSeconds(-Math.Min(seconds, (end - DateTimeOffset.MinValue).TotalSeconds));
            var inspected = history;
            var inspectedStyle = style;
            int index = inspected.Nearest(time);
            if (index >= 0) {
                Span<char> label = stackalloc char[64];
                if (label.TryWrite(
                    CultureInfo.InvariantCulture,
                    $"{inspected.TimeAt(index).ToLocalTime():HH:mm:ss} · ",
                    out int length
                )) {
                    Write(buffer, x, y - 1, label[..length], Accent, width);
                }

                if (rate || bytes) {
                    Quantity(buffer, x + 11, y - 1, inspected.ValueAt(index), rate, inspectedStyle, secondary is null ? width - 11 : width / 2 - 11);
                }
                else {
                    Metric(buffer, x + 11, y - 1, inspected.ValueAt(index), inspectedStyle, secondary is null ? width - 11 : width / 2 - 11);
                }
                if (secondary is not null) {
                    int secondIndex = secondary.Nearest(time);
                    double? secondValue = secondIndex >= 0 ? secondary.ValueAt(secondIndex) : null;
                    Write(buffer, x + width / 2, y - 1, "/", Purple, 2);
                    if (rate || bytes) { Quantity(buffer, x + width / 2 + 2, y - 1, secondValue, rate, Purple, width / 2 - 2); }
                    else { Metric(buffer, x + width / 2 + 2, y - 1, secondValue, Purple, width / 2 - 2); }
                }
            }
        }
    }

    private readonly MetricHistory _receiveHistory = new(), _sendHistory = new(), _vramHistory = new();
    private int TabWidth => Bounds.Width >= 130 ? 14 : Bounds.Width >= 92 ? 12 : 6;

    private void RenderNavigation(CellBuffer buffer) {
        ReadOnlySpan<string> labels = TabWidth == 6 ? [
            "Pr",
            "Svc",
            "Net",
            "GPU",
            "Dsk",
            "Usr",
            "Da"
        ] : [
            "Processes",
            "Services",
            "Network",
            "GPU",
            "Disks",
            "Users",
            "Dashboard"
        ];
        Span<char> tabLabel = stackalloc char[24];
        for (int i = 0; i < NavigationViews.Length; i++) {
            int x = 1 + i * TabWidth;
            bool selected = View == NavigationViews[i];
            Fill(buffer, x, 0, TabWidth - 1, 1, selected ? Selected : Body);
            if (tabLabel.TryWrite(CultureInfo.InvariantCulture, $"{i + 1} {labels[i]}", out int n)) {
                Write(buffer, x, 0, tabLabel[..n], selected ? Selected : Muted, TabWidth - 1);
            }
        }

        int left = 1 + NavigationViews.Length * TabWidth, space = Bounds.Width - left - 4;
        if (space >= 18) {
            string machine = Frame.MachineName.Length > 0 ? Frame.MachineName : SourceLabel;
            Span<char> label = stackalloc char[256];
            string status = Paused ? "PAUSED" : SourceError is not null ? "STALE" : SnapshotAgeSeconds < 0 ? "WAIT" : "LIVE";
            bool written = space < 36 ? label.TryWrite(
                CultureInfo.InvariantCulture,
                $"{(IsRemote ? "R" : "L")} / {machine} · {status}",
                out int length
            ) : label.TryWrite(
                CultureInfo.InvariantCulture,
                $"FULLSCREEN {(IsRemote ? "remote" : "local")} / {machine} · {status}",
                out length
            );
            if (written) {
                Write(
                    buffer,
                    Math.Max(left, Bounds.Width - length - 4),
                    0,
                    label[..length],
                    Paused || SourceError is not null ? Hot : Accent,
                    space
                );
            }
        }
    }

    private void CpuTime(CellBuffer buffer, int x, int y, long ticks, Style style, int width) {
        var time = TimeSpan.FromTicks(Math.Max(0, ticks));
        Span<char> label = stackalloc char[40];
        if (label.TryWrite(
            CultureInfo.InvariantCulture,
            $"{(long)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}.{time.Milliseconds / 10:00}",
            out int length
        )) {
            Write(buffer, x, y, label[..length], style, width);
        }
    }

    private void RenderDashboard(CellBuffer buffer) {
        // CPU and memory above storage, with network and GPU below.
        int top = Minimal ? 0 : 2;
        Fill(buffer, 0, top, Bounds.Width, Bounds.Height - top, Body);
        int width = Math.Max(12, (Bounds.Width - 3) / 2), right = Bounds.Width - 3 - width;
        var (upper, storage, lower) = DashboardHeights(Bounds.Height);
        string cpuName = Frame.CpuDetails?.Name.Replace("(R)", "", StringComparison.Ordinal).Replace("(TM)", "", StringComparison.Ordinal).Replace(" CPU @", " @", StringComparison.Ordinal) ?? "0—100%";
        GraphPanel(buffer, 1, top, width, upper, "CPU · " + cpuName, _cpuHistory, 100, CpuPercent, Accent, false);
        GraphPanel(
            buffer,
            width + 2,
            top,
            right,
            upper,
            "MEMORY · physical RAM %",
            _memoryHistory,
            100,
            MemoryPercent,
            Green,
            false
        );
        RenderResourceSummary(buffer, width, top);
        var disk = StorageOverview(Frame.Disks);
        GraphPanel(buffer, 1, upper + top, width, storage, "DISKS · throughput", _storageRead,
            0, disk.Read, Green, true, secondary: _storageWrite, primaryLabel: "READ", secondaryLabel: "WRITE");
        GraphPanel(buffer, width + 2, upper + top, right, storage, "DISKS · IOPS", _storageReads,
            0, disk.Reads, Green, false, secondary: _storageWrites, scalar: true, primaryLabel: "READ", secondaryLabel: "WRITE");
        GraphPanel(
            buffer,
            1,
            upper + storage + top,
            width,
            lower,
            "NETWORK · ↓ receive / ↑ send",
            _receiveHistory,
            0,
            Frame.ReceiveBytesPerSecond,
            Green,
            true,
            secondary: _sendHistory
        );
        GraphPanel(
            buffer,
            width + 2,
            upper + storage + top,
            right,
            lower,
            "GPU · " + GpuDeviceName + " %",
            _gpuHistory,
            100,
            GpuPercent,
            Purple,
            false
        );
        if (Minimal) {
            return;
        }

        RenderCompactFooter(buffer);
    }

    private (int HeaderRows, int Axis, int Height) CombinedPlotLayout(int width, int height) {
        int headers = View == MonitorView.Dashboard || width >= 100 ? 1 : 2;
        return (headers, width >= 36 ? 8 : 0, Math.Max(0, height - headers - 3));
    }

    private void RenderCombinedPanel(CellBuffer buffer, int x, int y, int width, int height,
        MetricHistory history, MetricHistory secondary, double scale, double? current, Style style,
        bool rate, bool bytes, string primaryLabel, string secondaryLabel) {
        var layout = CombinedPlotLayout(width, height);
        string Value(double? value) => rate || bytes ? ResourceBytes(value) + (rate ? "/s" : "") : ResourceNumber(value);
        string Stats(string name, MetricHistory series, double? value) => View == MonitorView.Dashboard ? name + " " + Value(value) : name + " " + Value(value)
            + " · peak " + Value(series.HasValues ? series.Maximum : null)
            + " · avg " + Value(series.HasValues ? series.Average : null);
        int room = layout.HeaderRows == 1 ? width / 2 - 3 : width - 4;
        Write(buffer, x + 2, y + 1, Stats(primaryLabel, history, current), style, room);
        Write(buffer, layout.HeaderRows == 1 ? x + width / 2 : x + 2, y + layout.HeaderRows,
            Stats(secondaryLabel, secondary, secondary.Count > 0 ? secondary.ValueAt(secondary.Count - 1) : null), Purple, room);
        if (layout.Height <= 0) { return; }
        int plotX = x + 2 + layout.Axis, plotY = y + 1 + layout.HeaderRows;
        InspectPlot(buffer, plotX, plotY, width - 4 - layout.Axis, layout.Height, history, style, secondary, rate, bytes);
        if (layout.Axis > 0) {
            double maximum = scale > 0 ? scale : Math.Max(history.Scale, secondary.Scale);
            if (rate || bytes) { Quantity(buffer, x + 1, plotY, maximum, false, Muted, layout.Axis); }
            else { Number(buffer, x + 1, plotY, maximum, "F0", Muted); }
        }
        Write(buffer, plotX, y + height - 2, "−2m", Muted);
        Write(buffer, x + width - 6, y + height - 2, "now", Muted);
    }

    private void GraphPanel(
        CellBuffer buffer,
        int x,
        int y,
        int width,
        int height,
        string label,
        MetricHistory history,
        double scale,
        double? current,
        Style style,
        bool rate,
        bool bytes = false,
        MetricHistory? secondary = null,
        int footerRows = 0,
        bool scalar = false,
        string primaryLabel = "↓ RX",
        string secondaryLabel = "↑ TX"
    ) {
        Box(buffer, x, y, width, height, label, style);
        height -= footerRows;
        if (secondary is not null) {
            RenderCombinedPanel(buffer, x, y, width, height, history, secondary, scale, current, style, rate, bytes, primaryLabel, secondaryLabel);
            return;
        }
        if (rate || bytes) {
            Quantity(buffer, x + 2, y + 1, current, rate, style, width - 4);
        }
        else {
            Metric(buffer, x + 2, y + 1, current, style, 8);
            Write(buffer, x + 10, y + 1, scalar ? "IOPS" : "%", Muted);
        }

        if (height < 7) {
            if (height >= 5) {
                InspectPlot(buffer, x + 2, y + 2, width - 4, height - 3, history, style, secondary, rate, bytes);
            }

            return;
        }

        int axis = width >= 36 ? 8 : 0;
        int plotHeight = Math.Max(1, height - (View == MonitorView.Dashboard ? 4 : 5));
        InspectPlot(buffer, x + 2 + axis, y + 2, width - 4 - axis, plotHeight, history, style, secondary, rate, bytes);
        if (axis > 0) {
            double maximum = scale > 0 ? scale : Math.Max(history.Scale, secondary?.Scale ?? 0);
            if (rate || bytes) {
                Quantity(buffer, x + 1, y + 2, maximum, false, Muted, axis);
            }
            else {
                Number(buffer, x + 2, y + 2, maximum, "F0", Muted);
            }

            if (plotHeight >= 5 && !rate && !bytes) {
                Number(buffer, x + 2, y + 2 + plotHeight / 2, maximum / 2, "F0", Muted);
            }

            if (secondary is null) {
                Write(buffer, x + 2, y + 1 + plotHeight, "0", Muted, axis);
            }

            int timeRow = y + height - (View == MonitorView.Dashboard ? 2 : 3);
            Write(buffer, x + 2 + axis, timeRow, "−2m", Muted);
            Write(buffer, x + width - 6, timeRow, "now", Muted);
        }

        if (View == MonitorView.Dashboard) { return; }

        Write(buffer, x + 2, y + height - 2, "peak", Muted);
        double? peak = history.HasValues ? history.Maximum : null;
        double? average = history.HasValues ? history.Average : null;
        if (rate || bytes) {
            Quantity(buffer, x + 8, y + height - 2, peak, rate, style, width - 10);
        }
        else {
            Metric(buffer, x + 8, y + height - 2, peak, style, width - 10);
        }

        if (width >= 48) {
            Write(buffer, x + width / 2, y + height - 2, "avg", Muted);
            if (rate || bytes) {
                Quantity(buffer, x + width / 2 + 4, y + height - 2, average, rate, style, width / 2 - 6);
            }
            else {
                Metric(buffer, x + width / 2 + 4, y + height - 2, average, style, width / 2 - 6);
            }
        }
    }

    private void RenderDetailCharts(CellBuffer buffer) {
        int width = Math.Max(12, (Bounds.Width - 3) / 2);
        int height = DetailChartHeight(Bounds.Height);
        if (View == MonitorView.Network) {
            var network = GraphInterface;
            var history = network.HasValue && _interfaceHistory.TryGetValue(network.Value.Id, out var selected) ? selected : (_receiveHistory, _sendHistory);
            GraphPanel(buffer, 1, 2, Bounds.Width - 2, height,
                "NETWORK · " + (network?.Name ?? "all interfaces") + " · [ / ]", history.Item1, 0,
                network.HasValue ? network.Value.ReceiveBytesPerSecond : Frame.ReceiveBytesPerSecond,
                Green, true, secondary: history.Item2);
        }
        else {
            GraphPanel(buffer, 1, 2, width, height, "GPU · utilization %", _gpuHistory, 100, GpuPercent, Purple, false);
            double? used = null;
            foreach (ref readonly var gpu in Frame.Gpus.AsSpan(0, Frame.GpuCount)) {
                if (gpu.UsedMemory.HasValue) {
                    used = (used ?? 0) + gpu.UsedMemory.Value;
                }
            }

            GraphPanel(
                buffer,
                width + 2,
                2,
                width,
                height,
                "GPU memory · bytes in use",
                _vramHistory,
                0,
                used,
                Green,
                false,
                true
            );
        }
    }
}
