using System.Net;
using fullscreen.Files;
using fullscreen.Hosting;
using fullscreen.Media;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;

namespace fullscreen.Tests;

[TestClass]
[DoNotParallelize]
public sealed class MediaCacheTests {
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void SanitizingSafeTextDoesNotCopyAndStillReplacesUnsafeControls() {
        string safe = new string('x', 100);
        Assert.AreSame(safe, FileReader.Sanitize(safe));
        Assert.AreEqual("a�b�c", FileReader.Sanitize("a\x1b" + "b\x85" + "c"));
        Assert.AreEqual("a\n\t�", FileReader.Sanitize("a\n\t\x1b", preserveLines: true));
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) {
            FileReader.Sanitize(safe);
        }
        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    public async Task LocalControlReloadInvalidatesSharedSourceWithoutChangingOtherPlacements() {
        string path = System.IO.Path.GetTempFileName();
        File.WriteAllBytes(path, MediaRenderingTests.Png);
        try {
            using var first = new ImagePreview(path) { Protocol = ImageProtocol.Kitty, MinHeight = 8, MaxHeight = 8 };
            var root = new VStack(first);
            await using var ui = new DesignerUxTests.UiSession(root, () => { });
            string original = first.Payload!;
            Assert.IsNotNull(original);
            File.Delete(path);
            using var second = new ImagePreview(path) { Protocol = ImageProtocol.Kitty, MinHeight = 8, MaxHeight = 8 };
            root.Children.Add(second);
            ui.Tick();
            Assert.IsNotNull(second.Payload, "Another control must reuse the retained source even after the file disappears.");
            string secondPayload = second.Payload!;
            first.Reload();
            ui.Tick();
            Assert.IsNull(first.Payload, "Explicit reload must invalidate the shared source and attempt a fresh read.");
            byte[] updated = [.. MediaRenderingTests.Png, 1];
            File.WriteAllBytes(path, updated);
            first.Reload();
            ui.Tick();
            Assert.IsNotNull(first.Payload);
            Assert.AreNotEqual(original, first.Payload);
            Assert.AreSame(secondPayload, second.Payload);
        }
        finally {
            File.Delete(path);
        }
    }

    private sealed class ControlledHandler : HttpMessageHandler {
        internal readonly TaskCompletionSource Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Requests;
        internal int Cancellations;
        internal byte[] Bytes = MediaRenderingTests.Png;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            Interlocked.Increment(ref Requests);
            try {
                await Ready.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) {
                Interlocked.Increment(ref Cancellations);
                throw;
            }
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Bytes) };
        }
    }

    private sealed class QueuedHandler : HttpMessageHandler {
        internal readonly TaskCompletionSource<byte[]> First = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource<byte[]> Second = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _requests;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            var ready = Interlocked.Increment(ref _requests) == 1 ? First : Second;
            byte[] bytes = await ready.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        }
    }

    [TestMethod]
    public async Task ReloadCannotPublishAnOlderInFlightSourceIntoTheCache() {
        using var handler = new QueuedHandler();
        using var client = new HttpClient(handler);
        using var cache = new ImageSourceCache();
        const string path = "https://example.test/a.png";
        using var older = cache.Acquire(client, path);
        cache.Invalidate(client, path);
        using var newer = cache.Acquire(client, path);
        Assert.AreNotSame(older.Task, newer.Task);
        handler.Second.SetResult([.. MediaRenderingTests.Png, 1]);
        var fresh = await newer.Task;
        handler.First.SetResult(MediaRenderingTests.Png);
        var stale = await older.Task;
        using var retained = cache.Acquire(client, path);
        Assert.AreSame(fresh.Bytes, (await retained.Task).Bytes);
        Assert.AreNotSame(stale.Bytes, fresh.Bytes);
    }

    [TestMethod]
    public async Task SharedDownloadSurvivesOneSubscriberLeavingAndCancelsWhenTheLastLeaves() {
        using var cache = new ImageSourceCache();
        using var handler = new ControlledHandler();
        using var client = new HttpClient(handler);
        var first = cache.Acquire(client, "https://example.test/a.png");
        var second = cache.Acquire(client, "https://example.test/a.png");
        Assert.AreSame(first.Task, second.Task);
        Assert.AreEqual(1, handler.Requests);
        first.Dispose();
        Assert.AreEqual(0, handler.Cancellations);
        second.Dispose();
        await Assert.ThrowsAsync<OperationCanceledException>(async () => await second.Task);
        Assert.AreEqual(1, handler.Cancellations);
        using var retry = cache.Acquire(client, "https://example.test/a.png");
        handler.Ready.SetResult();
        var source = await retry.Task;
        Assert.AreEqual(2, handler.Requests);
        using var retained = cache.Acquire(client, "https://example.test/a.png");
        Assert.AreSame(source.Bytes, (await retained.Task).Bytes);
        Assert.AreEqual(2, handler.Requests);
        using var differentClient = new HttpClient(new ControlledHandler());
        using var separate = cache.Acquire(differentClient, "https://example.test/a.png");
        Assert.AreNotSame(retained.Task, separate.Task);
    }

    [TestMethod]
    public async Task ControlsShareRemoteBytesButKeepIndependentPlacementIdsAndAppOwnership() {
        using var handler = new ControlledHandler();
        using var client = new HttpClient(handler);
        using var first = new ImagePreview("https://example.test/a.png") { RemoteClient = client, Protocol = ImageProtocol.Kitty, MinHeight = 8, MaxHeight = 8 };
        using var second = new ImagePreview("https://example.test/a.png") { RemoteClient = client, Protocol = ImageProtocol.Kitty, MinHeight = 8, MaxHeight = 8 };
        var root = new VStack(first, second);
        await using (var ui = new DesignerUxTests.UiSession(root, () => { })) {
            Assert.AreEqual(1, handler.Requests);
            first.Path = "https://example.test/b.png";
            ui.Tick();
            Assert.AreEqual(2, handler.Requests);
            Assert.AreEqual(0, handler.Cancellations);
            handler.Ready.SetResult();
            Assert.IsTrue(SpinWait.SpinUntil(() => {
                ui.Tick();
                return first.Payload is not null && second.Payload is not null;
            }, 3000));
            Assert.AreNotEqual(first.ImageId, second.ImageId);
            Assert.Contains($"i={first.ImageId},", first.Payload!);
            Assert.Contains($"i={second.ImageId},", second.Payload!);
            using var third = new ImagePreview(second.Path) { RemoteClient = client, Protocol = ImageProtocol.Kitty, MinHeight = 8, MaxHeight = 8 };
            root.Children.Add(third);
            ui.Tick();
            ui.Tick();
            Assert.IsNotNull(third.Payload);
            Assert.AreEqual(2, handler.Requests);
            var cache = ImageSourceCache.For(ui.App);
            Assert.AreEqual(2, cache.Count);
            FullscreenHost.ReleaseImages(root);
            Assert.AreEqual(0, cache.Count);
        }
        using var next = new ImagePreview(second.Path) { RemoteClient = client, Protocol = ImageProtocol.Kitty };
        await using var otherApp = new DesignerUxTests.UiSession(next, () => { });
        Assert.AreEqual(3, handler.Requests);
    }

    [TestMethod]
    public void LocalSourcesRespectLruByteLimitsAndExplicitInvalidationWithoutAllocatingOnHits() {
        string directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try {
            string[] paths = Enumerable.Range(0, 3).Select(i => System.IO.Path.Combine(directory, i + ".png")).ToArray();
            foreach (string path in paths) {
                File.WriteAllBytes(path, MediaRenderingTests.Png);
            }
            int length = MediaRenderingTests.Png.Length;
            using var cache = new ImageSourceCache(2, length * 2);
            var first = cache.ReadLocal(paths[0]);
            cache.ReadLocal(paths[1]);
            Assert.AreSame(first.Bytes, cache.ReadLocal(paths[0]).Bytes);
            cache.ReadLocal(paths[2]);
            Assert.AreEqual(2, cache.Count);
            Assert.AreEqual(length * 2, cache.ByteCount);
            File.Delete(paths[1]);
            Assert.ThrowsExactly<FileNotFoundException>(() => cache.ReadLocal(paths[1]));
            for (int i = 0; i < 100; i++) {
                cache.ReadLocal(paths[0]);
            }
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) {
                cache.ReadLocal(paths[0]);
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            TestContext.WriteLine($"100 warm source lookups: {allocated} bytes");
            Assert.AreEqual(0L, allocated);
            using var client = new HttpClient();
            cache.Invalidate(client, paths[0]);
            Assert.AreNotSame(first.Bytes, cache.ReadLocal(paths[0]).Bytes);
            using var small = new ImageSourceCache(16, length - 1);
            small.ReadLocal(paths[0]);
            Assert.AreEqual(0, small.Count);
            Assert.AreEqual(0, small.ByteCount);
        }
        finally {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public async Task FailedSourcesAreNotCachedAndReloadFetchesFreshBytes() {
        using var handler = new ControlledHandler { Bytes = "invalid"u8.ToArray() };
        handler.Ready.SetResult();
        using var client = new HttpClient(handler);
        using var cache = new ImageSourceCache();
        using (var broken = cache.Acquire(client, "https://example.test/a.png")) {
            await Assert.ThrowsExactlyAsync<InvalidDataException>(async () => await broken.Task);
        }
        handler.Bytes = MediaRenderingTests.Png;
        using var good = cache.Acquire(client, "https://example.test/a.png");
        await good.Task;
        Assert.AreEqual(2, handler.Requests);
        cache.Invalidate(client, "https://example.test/a.png");
        using var fresh = cache.Acquire(client, "https://example.test/a.png");
        await fresh.Task;
        Assert.AreEqual(3, handler.Requests);
    }

    [TestMethod]
    public async Task CompletedRemoteSourceLookupsReuseTheirLeaseWithoutAllocating() {
        using var handler = new ControlledHandler();
        handler.Ready.SetResult();
        using var client = new HttpClient(handler);
        using var cache = new ImageSourceCache();
        using var initial = cache.Acquire(client, "https://example.test/a.png");
        var source = await initial.Task;
        using var completed = cache.Acquire(client, "https://example.test/a.png");
        Assert.AreSame(source.Bytes, (await completed.Task).Bytes);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) {
            using var retained = cache.Acquire(client, "https://example.test/a.png");
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.AreEqual(0L, allocated);
        Assert.AreEqual(1, handler.Requests);
        TestContext.WriteLine($"100 completed remote source lookups: {allocated} bytes");
    }

    [TestMethod]
    [DataRow(ImageProtocol.Kitty)]
    [DataRow(ImageProtocol.Inline)]
    public void NativeSizeImageReusesItsPayloadAcrossWiderControlSizes(ImageProtocol protocol) {
        string path = System.IO.Path.GetTempFileName();
        string source = System.IO.Path.GetFullPath("../../../../../docs/images/controls.png", AppContext.BaseDirectory);
        File.Copy(source, path, overwrite: true);
        try {
            using var image = new ImagePreview(path) { Protocol = protocol };
            image.Measure(new LayoutConstraints(0, 200, 0, 100));
            image.Arrange(new Rectangle(0, 0, 200, 100));
            string payload = image.Payload!;
            Assert.IsNotNull(payload);
            image.Measure(new LayoutConstraints(0, 180, 0, 100));
            image.Arrange(new Rectangle(0, 0, 180, 100));
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++) {
                int width = i % 2 == 0 ? 200 : 180;
                image.Measure(new LayoutConstraints(0, width, 0, 100));
                image.Arrange(new Rectangle(0, 0, width, 100));
            }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            TestContext.WriteLine($"100 native-size {protocol} image reflows: {allocated} bytes");
            Assert.IsLessThanOrEqualTo(4096L, allocated);
            Assert.AreSame(payload, image.Payload);
            Assert.AreEqual(180, image.Bounds.Width);
            image.Reload();
            image.Measure(new LayoutConstraints(0, 170, 0, 100));
            image.Arrange(new Rectangle(0, 0, 170, 100));
            Assert.AreNotSame(payload, image.Payload);
        }
        finally {
            File.Delete(path);
        }
    }

    [TestMethod]
    [DataRow("| A | B |\n|---|---|\n| one | two |", 2, DisplayName = "Markdown table with trailing pipe")]
    [DataRow("| A | B | |\n|---|---|---|\n| one | two | |", 3, DisplayName = "Markdown table with real empty column")]
    [DataRow("| A | B |\n|---|---|\n| one |\n| two | three | extra |", 2, DisplayName = "Markdown table with uneven rows")]
    public void MarkdownTablesUseHeaderColumnsAndPreserveRealEmptyCells(string markdown, int columns) {
        var view = new MarkdownView(markdown);
        view.Measure(new LayoutConstraints(0, 80, 0, 40));
        var table = Assert.ContainsSingle(view.EnumerateVisualsDepthFirst().OfType<Table>());
        Assert.AreEqual(columns, table.HeaderCells.Count);
        foreach (var row in table.RowCells) {
            Assert.AreEqual(columns, row.Count);
        }
    }

    [TestMethod]
    public void WarmMarkdownLayoutKeepsCodePanelsAndHasBoundedAllocations() {
        var view = new MarkdownView("# Header\n\nText **bold** and [a link](https://example.test).\n\n```\nfirst\n  second\n```\n\n- [x] Done\n\n| A | B |\n|---|---|\n| 1 | 2 |\n");
        void Layout(int width) {
            view.Measure(new LayoutConstraints(0, width, 0, 100));
            view.Arrange(new Rectangle(0, 0, width, 100));
        }
        for (int i = 0; i < 100; i++) {
            Layout(i % 2 == 0 ? 80 : 60);
        }
        var panel = Assert.ContainsSingle(view.EnumerateVisualsDepthFirst().OfType<MarkdownCodeBlock>());
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++) {
            Layout(i % 2 == 0 ? 80 : 60);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        TestContext.WriteLine($"100 warm Markdown reflows: {allocated} bytes");
        Assert.IsLessThanOrEqualTo(65536L, allocated);
        Assert.AreSame(panel, Assert.ContainsSingle(view.EnumerateVisualsDepthFirst().OfType<MarkdownCodeBlock>()));
    }
}
