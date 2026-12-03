using System.Net;
using fullscreen.Files;
using fullscreen.Hosting;
using fullscreen.Media;
using fullscreen.Monitoring;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI.Rendering;

namespace fullscreen.Tests;

[TestClass]
[DoNotParallelize]
public sealed class AllocationAndMediaSourceTests {
    public TestContext TestContext { get; set; } = null!;
    [TestMethod]
    [DataRow("invalid")]
    [DataRow("pixels")]
    [DataRow("bytes")]
    public async Task RemoteValidationFailuresShowNoticeAndRecoverOnPathChange(string failure) {
        using var handler = new ImageHandler();
        if (failure == "invalid") {
            handler.Bytes = "not an image"u8.ToArray();
        }
        else if (failure == "pixels") {
            handler.Bytes = (byte[])MediaRenderingTests.Png.Clone();
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(handler.Bytes.AsSpan(16), 10000);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(handler.Bytes.AsSpan(20), 10000);
        }
        else {
            handler.Length = 16 * 1024 * 1024 + 1;
        }
        using var client = new HttpClient(handler);
        using var preview = new ImagePreview("https://example.test/invalid.png") { RemoteClient = client, Protocol = ImageProtocol.Kitty };
        await using var ui = new DesignerUxTests.UiSession(preview, () => { });
        string Notice() => string.Join('\n', preview.EnumerateVisualsDepthFirst().OfType<XenoAtom.Terminal.UI.Controls.TextBlock>().Select(text => text.Text));
        string expected = failure == "bytes" ? "16 MiB" : "64 megapixels";
        Assert.IsTrue(SpinWait.SpinUntil(() => {
            ui.Tick();
            return Notice().Contains(expected, StringComparison.Ordinal);
        }, 2000), Notice());
        Assert.IsNull(preview.Payload);
        Assert.DoesNotContain("Loading image", Notice());
        handler.Bytes = MediaRenderingTests.Png;
        handler.Length = null;
        preview.Path = "https://example.test/valid.png";
        Assert.IsTrue(SpinWait.SpinUntil(() => {
            ui.Tick();
            return preview.Payload is not null;
        }, 2000));
    }
    [TestMethod]
    public async Task RemoteImageChangesAndHostShutdownCancelRequestsAndRetainCompletedPayloads() {
        var capabilities = ImagePreview.Capabilities;
        try {
            ImagePreview.Capabilities = new TerminalGraphicsCapabilities {
                SupportState = TerminalGraphicsSupportState.Confirmed,
                SupportedProtocols = [TerminalGraphicsProtocol.Kitty]
            };
            using var handler = new DelayedImageHandler();
            using var client = new HttpClient(handler);
            using var preview = new ImagePreview("https://example.test/slow") { RemoteClient = client };
            await using (var ui = new DesignerUxTests.UiSession(preview, () => { })) {
                Assert.AreEqual(1, handler.Requests);
                preview.Path = "https://example.test/fast.png";
                Assert.IsTrue(SpinWait.SpinUntil(() => {
                    ui.Tick();
                    return preview.Payload is not null;
                }, 3000));
                Assert.AreEqual(2, handler.Requests);
                Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref handler.Cancellations) == 1, 3000),
                    "Cancellation completion may run after the replacement request finishes.");
                string payload = preview.Payload!;
                for (int i = 0; i < 10; i++) {
                    ui.Tick();
                }
                Assert.AreSame(payload, preview.Payload);
                Assert.AreEqual(2, handler.Requests);
                preview.Path = "https://example.test/slow-again";
                ui.Tick();
                Assert.AreEqual(3, handler.Requests);
            }
            FullscreenHost.ReleaseImages(preview);
            Assert.IsTrue(SpinWait.SpinUntil(() => Volatile.Read(ref handler.Cancellations) == 2, 3000),
                "Host shutdown must cancel pending image requests even when the framework retains its root.");
        }
        finally {
            ImagePreview.Capabilities = capabilities;
        }
    }

    private sealed class DelayedImageHandler : HttpMessageHandler {
        internal int Requests;
        internal int Cancellations;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            Interlocked.Increment(ref Requests);
            if (request.RequestUri!.AbsolutePath.StartsWith("/slow", StringComparison.Ordinal)) {
                try {
                    await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) {
                    Interlocked.Increment(ref Cancellations);
                    throw;
                }
            }
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(MediaRenderingTests.Png) };
        }
    }

    [TestMethod]
    public void LinuxResourceBuffersHandleSparseCoresWhitespaceAndHotplugWithoutAliasingSnapshots() {
        string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try {
            string proc = System.IO.Path.Combine(directory, "proc"), sys = System.IO.Path.Combine(directory, "sys");
            Directory.CreateDirectory(proc);
            Directory.CreateDirectory(System.IO.Path.Combine(proc, "pressure"));
            File.WriteAllText(System.IO.Path.Combine(proc, "cpuinfo"), new string('#', 40000) + "\nmodel name\t: Fixture CPU\nprocessor \t: 7\ncpu MHz : 900.5\nprocessor: 12\ncpu MHz: 1234.5\n");
            File.WriteAllText(System.IO.Path.Combine(proc, "stat"), "cpu 0 0 0 0\ncpu7\t100  0 100 100 0 0 0 0 999\ncpu12 200 0 200 200\n");
            File.WriteAllText(System.IO.Path.Combine(proc, "loadavg"), "1.25\t2.5 3.75 1/100 42");
            File.WriteAllText(System.IO.Path.Combine(proc, "uptime"), "123.5 900");
            File.WriteAllText(System.IO.Path.Combine(proc, "meminfo"), "MemFree: 10 kB\nCached: 20 kB\n");
            File.WriteAllText(System.IO.Path.Combine(proc, "pressure/memory"), "some avg10=12.50 avg60=1\nfull avg10=2.0\n");
            foreach (int id in new[] { 7, 12 }) {
                string root = System.IO.Path.Combine(sys, "devices/system/cpu/cpu" + id);
                Directory.CreateDirectory(System.IO.Path.Combine(root, "topology"));
                File.WriteAllText(System.IO.Path.Combine(root, "topology/physical_package_id"), "0");
                File.WriteAllText(System.IO.Path.Combine(root, "topology/core_id"), "1");
                if (id == 7) {
                    Directory.CreateDirectory(System.IO.Path.Combine(root, "cpufreq"));
                    File.WriteAllText(System.IO.Path.Combine(root, "cpufreq/scaling_cur_freq"), "2400000\n");
                }
            }
            var frame = new CollectorFrame();
            using var sampler = new ResourceSampler(proc, sys);
            sampler.Linux(frame, true, true);
            var first = frame.CpuDetails!;
            Assert.AreEqual("Fixture CPU", first.Name);
            Assert.AreEqual(123.5, first.UptimeSeconds);
            Assert.AreEqual(2.5, first.Load5);
            Assert.AreEqual(1, first.PhysicalCores);
            Assert.AreEqual(12.5, frame.MemoryDetails!.PressureSome10);
            Assert.AreEqual(10UL * 1024, frame.MemoryDetails.Free);
            File.WriteAllText(System.IO.Path.Combine(proc, "stat"), "cpu7 120 0 120 140 10 0 0 10 99999\ncpu12 210 0 200 210\n");
            sampler.Linux(frame, true, true);
            Assert.AreEqual(50d, frame.CpuDetails!.Cores[0].Usage);
            Assert.AreEqual(2400d, frame.CpuDetails.Cores[0].Megahertz);
            Assert.AreEqual(1234.5d, frame.CpuDetails.Cores[1].Megahertz);
            Assert.IsNull(frame.CpuDetails.Cores[1].Wait);
            Assert.IsNull(first.Cores[0].Usage, "Later samples cannot mutate published CPU snapshots.");
            File.WriteAllText(System.IO.Path.Combine(proc, "stat"), "cpu7 120 0 120 140 10 0 0 10\n");
            sampler.Linux(frame, true, false);
            Assert.HasCount(1, frame.CpuDetails!.Cores);
            File.AppendAllText(System.IO.Path.Combine(proc, "stat"), "cpu12 210 0 200 210\n");
            sampler.Linux(frame, true, false);
            Assert.IsNull(frame.CpuDetails!.Cores[1].Usage);
        }
        finally {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public void ReusableEncoderPreservesWireBytesAndStandaloneResultsRemainOwned() {
        var frame = new CollectorFrame {
            MachineName = new string('界', 130),
            Platform = "Linux",
            ProcessCount = 1,
            Processes = [new(42, "process 🚀", 12, 4096, 3, UserName: "fixture")]
        };
        byte[] first = FrameCodec.Encode(frame);
        using var encoder = new FrameEncoder();
        CollectionAssert.AreEqual(first, Convert.FromBase64String(encoder.EncodeBase64(frame)));
        frame.MachineName = "small";
        frame.ProcessCount = 0;
        byte[] second = FrameCodec.Encode(frame);
        CollectionAssert.AreEqual(second, Convert.FromBase64String(encoder.EncodeBase64(frame)));
        var decoded = new CollectorFrame();
        FrameCodec.Decode(first, decoded);
        Assert.AreEqual(new string('界', 130), decoded.MachineName);
        Assert.AreEqual("process 🚀", decoded.Processes[0].Name);
        FrameCodec.Decode(second, decoded);
        Assert.AreEqual("small", decoded.MachineName);
        Assert.AreEqual(0, decoded.ProcessCount);
    }

    [TestMethod]
    public void CpuDeltaOwnsItsBaselineAndAllocatesOnlyResultRecords() {
        using var sampler = new ResourceSampler();
        ulong[] ticks = [100, 0, 100, 100, 0, 0, 0, 0];
        sampler.CpuDelta(1, ticks);
        ticks[0] += 10;
        ticks[3] += 10;
        Assert.AreEqual(50d, sampler.CpuDelta(1, ticks).Usage);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) {
            ticks[0]++;
            ticks[3]++;
            sampler.CpuDelta(1, ticks);
        }
        Assert.IsLessThanOrEqualTo(16000L, GC.GetAllocatedBytesForCurrentThread() - before,
            "Only the immutable CpuCore results should allocate; counter and delta arrays must be reused.");
    }

    [TestMethod]
    public void CollapsedUserProjectionDoesNotCopyProcessBuffersAndObservesInPlaceChanges() {
        var frame = new CollectorFrame {
            MachineName = "fixture",
            Platform = "Linux",
            ProcessCount = 1000,
            UserCount = 1,
            Users = [new("fixture", "tty1", "active", "", "")],
            Processes = new ProcessRow[1000]
        };
        for (int i = 0; i < frame.ProcessCount; i++) {
            frame.Processes[i] = new(i, "process-" + i, 1, 4096, 1, UserName: "fixture", Status: "running");
        }
        var view = new UserView();
        view.Update(frame);
        var previous = view.Rows;
        long before = GC.GetAllocatedBytesForCurrentThread();
        view.Update(frame);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        TestContext.WriteLine($"UserView.Update (1,000 processes, one collapsed user): {allocated:N0} bytes.");
        Assert.IsLessThan(32768L, allocated, "Collapsed accounts must not allocate a process-sized copy per update.");
        _ = FrameCodec.Encode(frame);
        before = GC.GetAllocatedBytesForCurrentThread();
        byte[] binary = FrameCodec.Encode(frame);
        long encodedAllocation = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsLessThan(binary.Length + 4096L, encodedAllocation);
        TestContext.WriteLine($"FrameCodec.Encode: {encodedAllocation:N0} bytes allocated, {binary.Length:N0} bytes retained.");
        using var encoder = new FrameEncoder();
        _ = encoder.EncodeBase64(frame);
        before = GC.GetAllocatedBytesForCurrentThread();
        string base64 = encoder.EncodeBase64(frame);
        long transportAllocation = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsLessThan(base64.Length * 2L + 128, transportAllocation);
        TestContext.WriteLine($"Reusable transport: {transportAllocation:N0} bytes allocated for a {base64.Length:N0}-character Base64 result.");
        frame.Processes[0] = frame.Processes[0] with { CpuPercent = 20 };
        view.Update(frame);
        Assert.AreEqual(1019d, view.Rows[0].CpuPercent);
        Assert.AreEqual(1000d, previous[0].CpuPercent, "Published rows remain independent snapshots.");
        frame.UserCount = 0;
        view.Update(frame);
        Assert.IsEmpty(view.Rows);
    }

    [TestMethod]
    public void MarkdownReadsRealFilesAndInlineTextNeverNeedsAFictitiousPath() {
        string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try {
            string path = System.IO.Path.Combine(directory, "guide.md");
            File.WriteAllText(path, "# From file\n\n![local](picture.png)");
            var file = new MarkdownView(path: path);
            string output = string.Join('\n', VisualSnapshotRenderer.Render(file, 60, 25).ToMarkupLines());
            Assert.Contains("From file", output);
            Assert.AreEqual(System.IO.Path.Combine(directory, "picture.png"), file.EnumerateVisualsDepthFirst().OfType<ImagePreview>().Single().Path);
            var inline = new MarkdownView("# Inline", baseDirectory: directory);
            Assert.Contains("Inline", string.Join('\n', VisualSnapshotRenderer.Render(inline, 60, 25).ToMarkupLines()));
            Assert.ThrowsExactly<ArgumentException>(() => VisualSnapshotRenderer.Render(new MarkdownView("inline", path), 60, 25));
        }
        finally {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public async Task RemoteImageTransportRejectsOversizeResponsesAndPreservesBytes() {
        using var handler = new ImageHandler();
        using var client = new HttpClient(handler);
        CollectionAssert.AreEqual(MediaRenderingTests.Png, await ImagePreview.DownloadImage(client, "https://example.test/image.png", CancellationToken.None));
        handler.Length = 16 * 1024 * 1024 + 1;
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => ImagePreview.DownloadImage(client, "https://example.test/large.png", CancellationToken.None));
        handler.Length = null;
        handler.Status = HttpStatusCode.NotFound;
        await Assert.ThrowsExactlyAsync<HttpRequestException>(() => ImagePreview.DownloadImage(client, "https://example.test/missing.png", CancellationToken.None));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => ImagePreview.DownloadImage(client, "https://example.test/cancel.png", cancelled.Token));
    }

    private sealed class ImageHandler : HttpMessageHandler {
        internal byte[] Bytes { get; set; } = MediaRenderingTests.Png;
        internal long? Length { get; set; }
        internal HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            cancellationToken.ThrowIfCancellationRequested();
            var content = new ByteArrayContent(Bytes);
            if (Length.HasValue) {
                content.Headers.ContentLength = Length;
            }
            return Task.FromResult(new HttpResponseMessage(Status) { Content = content });
        }
    }
}
