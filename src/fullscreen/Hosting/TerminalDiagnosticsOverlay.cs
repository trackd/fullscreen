using System.Diagnostics;
using System.Globalization;
using System.Text;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Input;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Rendering;
using XenoAtom.Terminal.UI.Styling;

namespace fullscreen.Hosting;

/// <summary>Compact F12 inspector; section clicks preserve the application's input focus.</summary>
internal sealed partial class TerminalDiagnosticsOverlay : Visual {
    [Bindable]
    public partial string TerminalDetails { get; set; }
    [Bindable]
    public partial string GraphicsDetails { get; set; }
    [Bindable]
    public partial string GeometryDetails { get; set; }
    [Bindable]
    public partial string ImageDetails { get; set; }
    [Bindable]
    public partial Rectangle OverlayBounds { get; set; }
    [Bindable]
    private partial int Revision { get; set; }
    internal string[] Lines => [TerminalDetails, GraphicsDetails, ImageDetails, GeometryDetails];
    private bool _graphics = true, _timing, _layout;
    private int _graphicsRow, _timingRow, _layoutRow;
    private readonly List<(string Label, string Value, bool Heading)> _rows = [];
    private static double Milliseconds(long ticks) => ticks * 1000d / Stopwatch.Frequency;

    internal void Refresh() {
        _rows.Clear();
        if (!IsVisible || App is not { } app) {
            OverlayBounds = default;
            return;
        }
        var metrics = TerminalDiagnosticsMetrics.Read(app);
        _rows.Add(("Diagnostics", string.Create(CultureInfo.InvariantCulture, $"{metrics.Fps:0.0} FPS  ·  #{metrics.Frame}  ×"), true));
        _graphicsRow = _rows.Count;
        _rows.Add((_graphics ? "▾ Graphics" : "▸ Graphics", "", true));
        if (_graphics) {
            _rows.Add(("Terminal", TerminalDetails, false));
            _rows.Add(("Charts", GraphicsDetails, false));
            _rows.Add(("Images", ImageDetails, false));
            _rows.Add(("Pixels", GeometryDetails, false));
        }
        _timingRow = _rows.Count;
        _rows.Add((_timing ? "▾ Timing" : "▸ Timing", "", true));
        if (_timing) {
            _rows.Add(("Layout", string.Create(CultureInfo.InvariantCulture, $"measure {Milliseconds(metrics.Measure):0.00} ms   arrange {Milliseconds(metrics.Arrange):0.00} ms"), false));
            _rows.Add(("Paint", string.Create(CultureInfo.InvariantCulture, $"tree {Milliseconds(metrics.Render):0.00} ms   host {Milliseconds(metrics.Host):0.00} ms"), false));
        }
        _layoutRow = _rows.Count;
        _rows.Add((_layout ? "▾ Layout / output" : "▸ Layout / output", "", true));
        if (_layout) {
            _rows.Add(("Cache hits", $"measure {metrics.MeasureHits}   arrange {metrics.ArrangeHits}", false));
            _rows.Add(("Output", $"{metrics.Cells} cells   {metrics.Characters} chars   {metrics.ClipSkips} clip skips", false));
        }
        _rows.Add(("", "Click sections · Shift+F12 details · F12 closes", false));
        int width = Math.Min(78, Math.Max(0, app.Terminal.Size.Columns - 2));
        int height = Math.Min(_rows.Count + 2, Math.Max(0, app.Terminal.Size.Rows - 2));
        OverlayBounds = width >= 24 && height >= 3 ? new(app.Terminal.Size.Columns - width - 1, 1, width, height) : default;
        Revision++;
    }

    internal Rectangle PaintedBounds => IsVisible ? OverlayBounds : default;

    internal void ToggleDetails() {
        _timing = _layout = !(_timing && _layout);
        Refresh();
    }

    internal bool HandlePointer(PointerEventArgs e) {
        if (!IsVisible || !PaintedBounds.Contains(e.UiX, e.UiY)) {
            return false;
        }
        int row = e.UiY - PaintedBounds.Y - 1;
        if (row == 0 && e.UiX >= PaintedBounds.Right - 4) {
            IsVisible = false;
            if (App is { } app) {
                Charts.TerminalOverlayBounds.StopDebugMetrics(app);
            }
        }
        else if (row == _graphicsRow) {
            _graphics = !_graphics;
        }
        else if (row == _timingRow) {
            _timing = !_timing;
        }
        else if (row == _layoutRow) {
            _layout = !_layout;
        }
        Refresh();
        return true;
    }

    internal TerminalDiagnosticsOverlay() {
        TerminalDetails = GraphicsDetails = GeometryDetails = ImageDetails = "";
        IsVisible = false;
        IsHitTestVisible = false;
        HorizontalAlignment = Align.End;
        VerticalAlignment = Align.Start;
        Margin = new Thickness(1);
    }

    protected override SizeHints MeasureCore(in LayoutConstraints constraints) {
        var bounds = OverlayBounds;
        var size = new Size(bounds.Width, bounds.Height);
        return SizeHints.Flex(size, size, size, 0, 0, 0, 0);
    }

    protected override void RenderOverride(CellBuffer buffer) {
        _ = Revision;
        var bounds = PaintedBounds;
        if (bounds.Width < 3 || bounds.Height < 3) {
            return;
        }
        var theme = GetTheme();
        var normal = theme.ForegroundTextStyle();
        if ((theme.Surface ?? theme.Background) is { } color) {
            normal = normal.WithBackground(color);
        }
        var accent = normal | TextStyle.Bold;
        if (theme.Accent is { } foreground) {
            accent = accent.WithForeground(foreground);
        }
        for (int y = bounds.Y; y < bounds.Bottom; y++) {
            for (int x = bounds.X; x < bounds.Right; x++) {
                bool edgeX = x == bounds.X || x == bounds.Right - 1;
                bool edgeY = y == bounds.Y || y == bounds.Bottom - 1;
                char glyph = edgeX && edgeY ? '+' : edgeY ? '─' : edgeX ? '│' : ' ';
                buffer.SetCell(x, y, new Rune(glyph), edgeX || edgeY ? accent : normal);
            }
        }
        buffer.PushClip(new(bounds.X + 1, bounds.Y + 1, bounds.Width - 2, bounds.Height - 2));
        try {
            for (int row = 0; row < Math.Min(_rows.Count, bounds.Height - 2); row++) {
                var (label, value, heading) = _rows[row];
                int y = bounds.Y + row + 1;
                buffer.WriteText(bounds.X + 2, y, label, heading ? accent : normal | TextStyle.Dim);
                int valueX = heading && row == 0 ? bounds.Right - Math.Min(value.Length + 2, bounds.Width - 17) : bounds.X + 14;
                if (label.Length == 0) {
                    valueX = bounds.X + 2;
                }
                buffer.WriteText(valueX, y, value, normal);
            }
        }
        finally {
            buffer.PopClip();
        }
    }
}
