using XenoAtom.Terminal.UI;

namespace fullscreen.Charts;
/// <summary>Time-history adapter for the reusable numeric Chart control.</summary>
public sealed class BuiltInTrend : Chart {
    private readonly TimeSeriesChartAdapter _adapter = new();
    private readonly TimeSeriesChartAdapter _secondaryAdapter = new();
    private readonly ChartDataSeries[] _combined = new ChartDataSeries[2];
    private TimeSeries? _source;
    private TimeSeries? _secondarySource;
    private long _secondaryVersion = -1;
    private Color _secondaryColor;
    private long _version = -1, _revision;
    private DateTimeOffset _end;
    private double _maximum;
    internal override long DataVersion => _revision;
    internal override bool UsesWidthForData => _source is not null && GraphKind is GraphKind.Line or GraphKind.Area or GraphKind.Bars;

    internal override ChartDataSeries[] GetData(int width) {
        if (_source is null) { return base.GetData(width); }
        var primary = _adapter.Project(_source, _end, GraphKind, width);
        primary[0].Color = _secondarySource is null ? null : PixelInk;
        primary[0].MutedAreaFill = _secondarySource is not null;
        if (_secondarySource is null) { return primary; }
        var secondary = _secondaryAdapter.Project(_secondarySource, _end, GraphKind, width);
        secondary[0].Color = _secondaryColor;
        secondary[0].MutedAreaFill = true;
        _combined[0] = primary[0];
        _combined[1] = secondary[0];
        return _combined;
    }
    internal override ChartRange Range(ChartDataSeries[] data) =>
        new(0, GraphKind is GraphKind.Histogram or GraphKind.BoxPlot ? _maximum : 120, 0, _maximum);
    /// <summary>Refreshes the trend from timestamped history and updates its range.</summary>
    /// <param name="source">The timestamped history to resample.</param>
    /// <param name="end">The timestamp at the right edge of the history window.</param>
    /// <param name="maximum">The upper chart scale limit.</param>
    public void Update(TimeSeries source, DateTimeOffset end, double maximum) =>
        UpdateCore(source, null, end, maximum, default);

    /// <summary>Overlays two histories in distinct colors on the same time and value axes.</summary>
    /// <param name="source">The primary history, drawn using the trend color.</param>
    /// <param name="secondary">The secondary history.</param>
    /// <param name="end">The timestamp at the right edge of the history window.</param>
    /// <param name="maximum">The shared upper chart scale limit.</param>
    /// <param name="secondaryColor">The secondary series color.</param>
    public void Update(TimeSeries source, TimeSeries secondary, DateTimeOffset end, double maximum, Color secondaryColor) =>
        UpdateCore(source, secondary, end, maximum, secondaryColor);

    private void UpdateCore(TimeSeries source, TimeSeries? secondary, DateTimeOffset end, double maximum, Color secondaryColor) {
        SetColors(PixelInk, PixelBackground);
        if (_source == source && _version == source.Version && _end == end && _maximum == maximum
            && _secondarySource == secondary && _secondaryVersion == (secondary?.Version ?? -1) && _secondaryColor == secondaryColor) {
            return;
        }

        _source = source;
        _secondarySource = secondary;
        _secondaryVersion = secondary?.Version ?? -1;
        _secondaryColor = secondaryColor;
        InvalidateDerivedData();
        _version = source.Version;
        _end = end;
        _maximum = maximum;
        Minimum = 0;
        Maximum = maximum;
        _revision++;
    }

    /// <summary>Resamples timestamped history into a caller-provided numeric buffer.</summary>
    /// <param name="source">The timestamped history to resample.</param>
    /// <param name="end">The timestamp at the right edge of the history window.</param>
    /// <param name="target">The destination buffer; each element receives a resampled Y value.</param>
    public static void Sample(
        TimeSeries source,
        DateTimeOffset end,
        Span<double> target
    ) =>
        TimeSeriesChartAdapter.Sample(source, end, target);
}
