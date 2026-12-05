using fullscreen.Charts;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Rendering;

namespace fullscreen.Tests;

[TestClass]
public sealed class CombinedTrendTests {
    [TestMethod]
    public void OverlayKeepsMutedAreaFillsAndBrightOutlinesForBothSeries() {
        var first = new TimeSeries();
        var second = new TimeSeries();
        var time = DateTimeOffset.UnixEpoch;
        first.Add(80, time);
        first.Add(80, time.AddSeconds(120));
        second.Add(30, time);
        second.Add(30, time.AddSeconds(120));
        var green = Color.Rgb(112, 225, 176);
        var purple = Color.Rgb(188, 161, 249);
        var background = Color.Rgb(13, 20, 32);
        var chart = new BuiltInTrend { GraphKind = GraphKind.Area, PixelInk = green, PixelBackground = background };
        chart.Update(first, second, time.AddSeconds(120), 100, purple);
        var plot = new SixelPlot();
        chart.DrawPixels(plot, 120, 60);
        var colors = plot.Pixels.ToArray().Select(index => plot.Palette[index]).Distinct().ToArray();
        CollectionAssert.Contains(colors, Color.Mix(background, green, .24f));
        CollectionAssert.Contains(colors, Color.Mix(background, purple, .24f));
        CollectionAssert.Contains(colors, green);
        CollectionAssert.Contains(colors, purple);
    }

    [TestMethod]
    public void OverlayPreservesSeriesColorsValuesAndIndependentGaps() {
        var first = new TimeSeries();
        var second = new TimeSeries();
        var end = DateTimeOffset.UnixEpoch.AddSeconds(120);
        first.Add(80, end.AddSeconds(-120));
        first.Add(null, end.AddSeconds(-60));
        first.Add(40, end);
        second.Add(10, end.AddSeconds(-120));
        second.Add(20, end.AddSeconds(-60));
        second.Add(30, end);
        var chart = new BuiltInTrend { PixelInk = Color.Rgb(112, 225, 176), GraphKind = GraphKind.Area };
        var purple = Color.Rgb(188, 161, 249);
        chart.Update(first, second, end, 100, purple);
        var data = chart.GetData(121);
        Assert.HasCount(2, data);
        Assert.AreEqual(chart.PixelInk, data[0].Color);
        Assert.AreEqual(purple, data[1].Color);
        Assert.IsNull(data[0].Points[60].Y);
        Assert.AreEqual(20d, data[1].Points[60].Y);
        Assert.AreEqual(40d, data[0].Points[120].Y);
        Assert.AreEqual(30d, data[1].Points[120].Y);
        Assert.AreEqual(100d, chart.Range(data).MaxY);
    }

    [TestMethod]
    public void SecondaryCorrectionsInvalidateTheChartAndSingleHistoryClearsTheOverlay() {
        var first = new TimeSeries();
        var second = new TimeSeries();
        var time = DateTimeOffset.UnixEpoch;
        first.Add(80, time);
        second.Add(20, time);
        var chart = new BuiltInTrend();
        chart.Update(first, second, time, 100, Color.Rgb(188, 161, 249));
        long version = chart.DataVersion;
        second.Add(35, time);
        chart.Update(first, second, time, 100, Color.Rgb(188, 161, 249));
        Assert.IsGreaterThan(version, chart.DataVersion);
        Assert.AreEqual(35d, chart.GetData(1)[1].Points[0].Y);
        chart.Update(first, time, 100);
        Assert.HasCount(1, chart.GetData(1));
        Assert.AreEqual(80d, chart.GetData(1)[0].Points[0].Y);
    }
}
