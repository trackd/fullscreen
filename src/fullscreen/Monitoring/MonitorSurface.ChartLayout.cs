using fullscreen.Charts;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Geometry;

namespace fullscreen.Monitoring;

public sealed partial class MonitorSurface {
    internal static readonly GraphKind[] TimeGraphTypes = [
        GraphKind.Line,
        GraphKind.Area,
        GraphKind.Bars,
        GraphKind.Step,
        GraphKind.Scatter,
        GraphKind.Stem
    ];
    private GraphKind _graphType = GraphKind.Area;
    private (int Upper, int Storage, int Lower) DashboardHeights(int height) {
        int available = Math.Max(9, height - (Minimal ? 0 : 3));
        int storage = available >= 21 ? Math.Clamp(available / 5, 7, 8) : available / 3;
        int upper = (available - storage) / 2;
        return (upper, storage, available - upper - storage);
    }

    /// <summary>Gets or sets the graphics rendering mode reported by the host.</summary>
    public ChartRenderer Renderer { get; set; }
    internal string GraphLabel => App?.IsGraphicsPresentationEnabled == true ? $"{GraphType} · {(Renderer == ChartRenderer.Regis ? "ReGIS prototype" : "Sixel")}" : $"native line (requested: {GraphType})";

    /// <summary>Gets or sets the chart representation to display.</summary>
    public GraphKind GraphType {
        get => _graphType;
        set {
            if (!TimeGraphTypes.Contains(value)) {
                throw new ArgumentException("Monitor graphs must use a time-based graph type.", nameof(value));
            }

            if (_graphType == value) {
                return;
            }

            _graphType = value;
            Refresh();
        }
    }

    private void PrepareCharts(int width, int height) {
        _chartCount = 0;
        Array.Clear(_chartBounds);
        foreach (var chart in _plots) {
            chart.InspectionColumn = -1;
            chart.IsVisible = false;
        }

        if (ColumnsOpen || View is MonitorView.Services or MonitorView.Users || width < 35 || height < 12) {
            return;
        }
        if (View == MonitorView.Disks) {
            var layout = StorageGraphLayout(width, height);
            if (layout.Height > 0) {
                PanelChart(1, layout.Top, layout.Width, layout.Height, _storageRead, 0, Green, _storageWrite);
                PanelChart(layout.Width + 2, layout.Top, width - layout.Width - 3, layout.Height, _storageReads, 0, Green, _storageWrites);
            }
            var rows = VisibleDisks;
            int page = Math.Max(1, (height - layout.Top - layout.Height - 4) / 5);
            int selected = Math.Max(0, Array.FindIndex(rows, disk => disk.Id == _diskSelectedId));
            int offset = Math.Max(0, selected - page + 1);
            int top = layout.Top + layout.Height + 2;
            for (int index = offset; index < Math.Min(rows.Length, offset + page); index++) {
                if (_diskIops.TryGetValue(rows[index].Id, out var history)) {
                    AddChart(new(16, top + (index - offset) * 5 + 3, Math.Max(1, width / 2 - 21), 1), history, 0, Purple);
                }
            }
            return;
        }

        if (View == MonitorView.Dashboard) {
            int top = Minimal ? 0 : 2;
            int w = Math.Max(12, (width - 3) / 2), right = width - 3 - w;
            var (upper, storage, lower) = DashboardHeights(height);
            PanelChart(1, top, w, upper, _cpuHistory, 100, Accent);
            PanelChart(w + 2, top, right, upper, _memoryHistory, 100, Green);
            PanelChart(1, upper + top, w, storage, _storageRead, 0, Green, _storageWrite);
            PanelChart(w + 2, upper + top, right, storage, _storageReads, 0, Green, _storageWrites);
            PanelChart(1, upper + storage + top, w, lower, _receiveHistory, 0, Green, _sendHistory);
            PanelChart(w + 2, upper + storage + top, right, lower, _gpuHistory, 100, Purple);
        }
        else if (!Minimal && width >= 76 && height >= 20) {
            if (View is MonitorView.Network or MonitorView.Gpu) {
                int w = Math.Max(12, (width - 3) / 2), h = DetailChartHeight(height);
                if (View == MonitorView.Network) {
                    PanelChart(1, 2, width - 2, h, NetworkGraphReceive, 0, Green, NetworkGraphSend);
                    return;
                }
                PanelChart(
                    1,
                    2,
                    w,
                    h,
                    View == MonitorView.Network ? NetworkGraphReceive : _gpuHistory,
                    View == MonitorView.Network ? 0 : 100,
                    View == MonitorView.Network ? Green : Purple
                );
                PanelChart(
                    w + 2,
                    2,
                    w,
                    h,
                    View == MonitorView.Network ? NetworkGraphSend : _vramHistory,
                    0,
                    View == MonitorView.Network ? Purple : Green
                );
            }
            else {
                int w = (width - 5) / 4, h = SummaryHeight(height);
                AddChart(new(3, 5, w - 4, Math.Max(1, h - 4)), _cpuHistory, 100, Accent);
                AddChart(new(4 + w, 5, w - 4, Math.Max(1, h - 4)), _memoryHistory, 100, Green);
                AddChart(new(5 + 2 * w, 5, w - 4, Math.Max(1, h - 4)), _gpuHistory, 100, Purple);
                AddChart(new(6 + 3 * w, 6, w - 4, Math.Max(1, h - 5)), _receiveHistory, 0, Green, _sendHistory);
                if (ProcessTable) { AddChart(new(28, h + 3, Math.Max(1, width - 30), 2), _storageIops, 0, Accent); }
            }
        }
    }

    private void PanelChart(
        int x,
        int y,
        int width,
        int height,
        TimeSeries history,
        double maximum,
        Style style,
        TimeSeries? secondary = null
    ) {
        if (secondary is not null) {
            var combined = CombinedPlotLayout(width, height);
            if (combined.Height > 0) {
                AddChart(new(x + 2 + combined.Axis, y + 1 + combined.HeaderRows, width - 4 - combined.Axis, combined.Height),
                    history, maximum, style, secondary);
            }
            return;
        }
        if (height < 7) {
            if (height >= 5) {
                AddChart(new(x + 2, y + 2, width - 4, height - 3), history, maximum, style, secondary);
            }

            return;
        }

        int axis = width >= 36 ? 8 : 0;
        AddChart(
            new(x + 2 + axis, y + 2, width - 4 - axis, Math.Max(1, height - (View == MonitorView.Dashboard ? 4 : 5))),
            history,
            maximum,
            style,
            secondary
        );
    }

    private void AddChart(Rectangle rect, TimeSeries history, double maximum, Style ink, TimeSeries? secondary = null) {
        if (rect.Width <= 0 || rect.Height <= 0) {
            return;
        }

        DateTimeOffset end = secondary is not null && secondary.Latest > history.Latest ? secondary.Latest : history.Latest;
        void Lane(Rectangle bounds, TimeSeries source, Style style) {
            if (_chartCount >= _plots.Count) {
                var chart = new BuiltInTrend { Interactive = false };
                _plots.Add(chart);
                AttachChild(chart);
                if (_chartCount == _chartBounds.Length) { Array.Resize(ref _chartBounds, _chartBounds.Length * 2); }
            }

            _chartBounds[_chartCount] = bounds;
            _plots[_chartCount].IsVisible = true;
            _plots[_chartCount].GraphKind = GraphType;
            _plots[_chartCount].PixelInk = style == Green ? Palette.Success : style == Purple ? Palette.Purple : Palette.Accent;
            _plots[_chartCount].PixelBackground = Palette.Background;
            double sharedMaximum = maximum > 0 ? maximum : Math.Max(source.Scale, secondary?.Scale ?? 0);
            var plot = _plots[_chartCount++];
            if (secondary is null) { plot.Update(source, end, sharedMaximum); }
            else { plot.Update(source, secondary, end, sharedMaximum, Palette.Purple); }
            if (_inspectX >= bounds.X && _inspectX < bounds.X + bounds.Width && _inspectY >= bounds.Y
                && _inspectY < bounds.Y + bounds.Height) {
                _plots[_chartCount - 1].InspectionColumn = _inspectX - bounds.X;
            }
        }

        Lane(rect, history, ink);
    }
}
