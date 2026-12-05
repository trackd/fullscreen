using fullscreen.Charts;
using fullscreen.Monitoring;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Rendering;

namespace fullscreen.Tests;

[TestClass]
public sealed partial class MonitorLayoutTests {
    [System.Text.RegularExpressions.GeneratedRegex(@"\[[^\]]*\]")]
    private static partial System.Text.RegularExpressions.Regex Markup();
    [TestMethod]
    public void DashboardShowsCurrentRatesAndReservesSpaceForGraphs() {
        var surface = new MonitorSurface { View = MonitorView.Dashboard, MinHeight = 44, MaxHeight = 44 };
        for (int index = 1; index <= 3; index++) {
            surface.SetFrame(new CollectorFrame {
                CapturedAt = DateTimeOffset.UnixEpoch.AddSeconds(index), CpuPercent = 40,
                CpuDetails = new("Fixture CPU", Enumerable.Range(0, 16).Select(core => new CpuCore(core, 40)).ToArray(), [new("Package", 65)], PhysicalCores: 8),
                TotalMemory = 32UL << 30, AvailableMemory = 16UL << 30,
                MemoryDetails = new(Free: 4UL << 30, Cached: 8UL << 30, SwapTotal: 8UL << 30, SwapUsed: 0, Committed: 20UL << 30, CommitLimit: 40UL << 30),
                Disks = [new("disk:0", "Fixture", "Device", ReadBytes: index * 10, WriteBytes: index)],
                ReceiveBytesPerSecond = index * 100, SendBytesPerSecond = index * 5
            });
        }
        string[] lines = VisualSnapshotRenderer.Render(surface, 130, 44).ToMarkupLines()
            .Select(line => Markup().Replace(line, "")).ToArray();
        Assert.IsTrue(lines.Any(line => line.Contains("8 cores / 16 threads", StringComparison.Ordinal) && line.Contains("65.0°C", StringComparison.Ordinal)));
        Assert.IsFalse(lines.Any(line => line.Contains("CPU 15", StringComparison.Ordinal)));
        Assert.IsFalse(lines.Any(line => line.Contains("peak", StringComparison.Ordinal) || line.Contains("avg", StringComparison.Ordinal)));
        Assert.IsFalse(lines.Any(line => line.Contains("Cache", StringComparison.Ordinal) || line.Contains("Commit", StringComparison.Ordinal)));
        Assert.IsTrue(lines.Any(line => line.Contains("READ 30.0 B/s", StringComparison.Ordinal) && line.Contains("WRITE 3.0 B/s", StringComparison.Ordinal)));
        Assert.IsTrue(lines.Any(line => line.Contains("↓ RX 300.0 B/s", StringComparison.Ordinal) && line.Contains("↑ TX 15.0 B/s", StringComparison.Ordinal)));
        var plots = surface.EnumerateVisualsDepthFirst().OfType<BuiltInTrend>().Where(plot => plot.IsVisible).ToArray();
        Assert.AreEqual(plots[0].Bounds.Height, plots[1].Bounds.Height);
        Assert.IsGreaterThanOrEqualTo(10, plots[0].Bounds.Height);
    }

    [TestMethod]
    [DataRow(MonitorView.Gpu)]
    [DataRow(MonitorView.Network)]
    public void DetailChartsUseSpareHeightWhileKeepingDeviceRowsVisible(MonitorView view) {
        var surface = new MonitorSurface { View = view, MinHeight = 44, MaxHeight = 44 };
        var frame = new CollectorFrame { CapturedAt = DateTimeOffset.UnixEpoch, GpuCount = 1, NetworkCount = 1, Gpus = new GpuRow[10] };
        for (int i = 0; i < 10; i++) {
            frame.Gpus[i] = new("fixture" + i, "test", 40, 1024, 2048, 55);
            frame.Networks[i] = new("id" + i, "fixture" + i, 1024, 512, 0, 0, 0, 1000000);
        }
        surface.SetFrame(frame);
        VisualSnapshotRenderer.Render(surface, 140, 44);
        var plots = surface.EnumerateVisualsDepthFirst().OfType<BuiltInTrend>().Where(plot => plot.Bounds.Width > 0).ToArray();
        Assert.HasCount(view == MonitorView.Network ? 1 : 2, plots);
        int sparseHeight = plots[0].Bounds.Height;
        Assert.IsGreaterThan(20, sparseHeight, "A one-row device table should leave most height available for the plots.");
        frame.GpuCount = frame.NetworkCount = 10;
        var crowded = new MonitorSurface { View = view, MinHeight = 44, MaxHeight = 44 };
        crowded.SetFrame(frame);
        string snapshot = string.Join('\n', VisualSnapshotRenderer.Render(crowded, 140, 44).ToMarkupLines());
        int crowdedHeight = crowded.EnumerateVisualsDepthFirst().OfType<BuiltInTrend>().First(plot => plot.Bounds.Width > 0).Bounds.Height;
        Assert.IsLessThan(sparseHeight, crowdedHeight, "More devices must reserve space for the table.");
        Assert.Contains("fixture9", snapshot, "Resizing graphs must leave all ten device rows visible.");
    }

    [TestMethod]
    [DataRow(40, false)]
    [DataRow(41, false)]
    [DataRow(40, true)]
    [DataRow(41, true)]
    [DataRow(100, false)]
    [DataRow(100, true)]
    public void DashboardUsesOddAndEvenHeightsWithoutAnUnusedBottomStrip(int height, bool minimal) {
        var surface = new MonitorSurface { View = MonitorView.Dashboard, Minimal = minimal, MinHeight = height, MaxHeight = height };
        surface.SetFrame(new CollectorFrame { CapturedAt = DateTimeOffset.UnixEpoch, CpuPercent = 50 });
        VisualSnapshotRenderer.Render(surface, 140, height);
        var plots = surface.EnumerateVisualsDepthFirst().OfType<BuiltInTrend>().Where(plot => plot.Bounds.Width > 0).ToArray();
        Assert.HasCount(6, plots);
        Assert.IsGreaterThan(plots[0].Bounds.Bottom, plots[2].Bounds.Top);
        Assert.IsGreaterThan(plots[2].Bounds.Bottom, plots[4].Bounds.Top);
        Assert.AreEqual(plots[2].Bounds.Top, plots[3].Bounds.Top);
        Assert.AreEqual(plots[2].Bounds.Bottom, plots[3].Bounds.Bottom);
        Assert.AreEqual(plots[0].Bounds.Width, plots[2].Bounds.Width);
        Assert.IsLessThanOrEqualTo(4, plots[2].Bounds.Height,
            "The full-width disk panel must stay a compact band as the dashboard grows.");
        var snapshot = string.Join('\n', VisualSnapshotRenderer.Render(surface, 140, height).ToMarkupLines());
        Assert.Contains("DISKS · throughput", snapshot);
        Assert.Contains("DISKS · IOPS", snapshot);
        Assert.AreEqual(height - (minimal ? 2 : 3), plots.Max(plot => plot.Bounds.Bottom));
    }

    [TestMethod]
    public void ProcessSummariesLeaveMoreSpaceForTheProcessRows() {
        var surface = new MonitorSurface { MinHeight = 44, MaxHeight = 44 };
        surface.Model.Sort = ProcessSort.Id;
        surface.Model.Ascending = true;
        surface.Model.Update(Enumerable.Range(0, 100).Select(i => new ProcessRow(i + 1, $"worker{i:D3}", i, 1024, 1)).ToArray());
        string snapshot = string.Join('\n', VisualSnapshotRenderer.Render(surface, 140, 44).ToMarkupLines());
        Assert.Contains("worker027", snapshot, "Compact summary cards should leave room for at least 28 process rows.");
    }
}
