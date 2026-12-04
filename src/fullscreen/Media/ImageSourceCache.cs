using System.Net.Http;
using System.Runtime.CompilerServices;
using XenoAtom.Terminal.UI;

namespace fullscreen.Media;

internal sealed record ImageSource(byte[] Bytes, ImageDimensions Dimensions) {
    internal static ImageSource ReadLocal(string path) {
        using var stream = File.OpenRead(path);
        if (stream.Length is <= 0 or > 16 * 1024 * 1024) {
            throw new InvalidDataException("Image files must be between 1 byte and 16 MiB.");
        }
        byte[] bytes = GC.AllocateUninitializedArray<byte>(checked((int)stream.Length));
        stream.ReadExactly(bytes);
        return Validate(bytes);
    }
    internal static ImageSource Validate(byte[] bytes) {
        using var stream = new MemoryStream(bytes, writable: false);
        if (!ImageHeader.TryRead(stream, out var dimensions) || (long)dimensions.Width * dimensions.Height > 67_108_864) {
            throw new InvalidDataException("The image header is invalid or exceeds 64 megapixels.");
        }
        return new(bytes, dimensions);
    }
}

// App-owned source data, never protocol payloads or placement IDs. Active controls
// keep their own references when an entry is evicted from this bounded cache.
internal sealed class ImageSourceCache(int maximumEntries = 16, int maximumBytes = 32 * 1024 * 1024) : IDisposable {
    private static readonly ConditionalWeakTable<TerminalApp, ImageSourceCache> Caches = new();
    internal static ImageSourceCache For(TerminalApp app) => Caches.GetValue(app, static _ => new());
    internal static void Release(TerminalApp app) {
        if (Caches.TryGetValue(app, out var cache)) {
            Caches.Remove(app);
            cache.Dispose();
        }
    }

    internal readonly record struct Key(HttpClient? Client, string Path);
    private sealed class Retained(ImageSource source, long used) {
        internal readonly ImageSource Source = source;
        internal long Used = used;
        internal Lease? CompletedLease;
    }
    internal sealed class Pending(Key key) : IDisposable {
        internal readonly Key Key = key;
        internal readonly CancellationTokenSource Cancellation = new();
        internal Task<ImageSource> Task = null!;
        internal int Users = 1;
        public void Dispose() => Cancellation.Dispose();
    }
    internal sealed class Lease(Task<ImageSource> task, ImageSourceCache? owner = null, Pending? pending = null) : IDisposable {
        internal Task<ImageSource> Task => task;
        private Pending? _pending = pending;
        public void Dispose() {
            if (Interlocked.Exchange(ref _pending, null) is { } entry) {
                owner!.Release(entry);
            }
        }
    }

    private readonly object _gate = new();
    private readonly Dictionary<Key, Retained> _sources = [];
    private readonly Dictionary<Key, Pending> _pending = [];
    private int _bytes;
    private long _used;
    internal int Count {
        get {
            lock (_gate) {
                return _sources.Count;
            }
        }
    }
    internal int ByteCount {
        get {
            lock (_gate) {
                return _bytes;
            }
        }
    }

    internal ImageSource ReadLocal(string path) {
        var key = new Key(null, path);
        lock (_gate) {
            if (TryGet(key, out var retained)) {
                return retained!;
            }
        }
        key = new Key(null, System.IO.Path.GetFullPath(path));
        lock (_gate) {
            if (TryGet(key, out var retained)) {
                return retained!;
            }
        }
        var source = ImageSource.ReadLocal(key.Path);
        lock (_gate) {
            Store(key, source);
        }
        return source;
    }

    internal Lease Acquire(HttpClient client, string path) {
        var key = new Key(client, path);
        lock (_gate) {
            if (_sources.TryGetValue(key, out var retained)) {
                retained.Used = ++_used;
                // Completed leases have no subscription state, so they can be shared.
                return retained.CompletedLease ??= new(Task.FromResult(retained.Source));
            }
            if (_pending.TryGetValue(key, out var pending)) {
                pending.Users++;
            }
            else {
                pending = new Pending(key);
                // Saturated caches still allow a control to load, without retaining
                // unbounded in-flight entries or sharing across different clients.
                if (_pending.Count < maximumEntries) {
                    _pending.Add(key, pending);
                }
                pending.Task = Load(pending);
            }
            return new(pending.Task, this, pending);
        }
    }

    private async Task<ImageSource> Load(Pending pending) {
        try {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(pending.Cancellation.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            var source = ImageSource.Validate(await Files.ImagePreview.DownloadImage(pending.Key.Client!, pending.Key.Path, timeout.Token).ConfigureAwait(false));
            lock (_gate) {
                if (_pending.TryGetValue(pending.Key, out var current) && ReferenceEquals(current, pending)) {
                    _pending.Remove(pending.Key);
                    Store(pending.Key, source);
                }
            }
            return source;
        }
        finally {
            lock (_gate) {
                if (_pending.TryGetValue(pending.Key, out var current) && ReferenceEquals(current, pending)) {
                    _pending.Remove(pending.Key);
                }
            }
            pending.Dispose();
        }
    }

    private void Release(Pending pending) {
        bool cancel;
        lock (_gate) {
            cancel = --pending.Users == 0 && !pending.Task.IsCompleted;
            if (cancel && _pending.TryGetValue(pending.Key, out var current) && ReferenceEquals(current, pending)) {
                _pending.Remove(pending.Key);
            }
        }
        if (cancel) {
            Cancel(pending);
        }
    }

    private static void Cancel(Pending pending) {
        try {
            pending.Cancellation.Cancel();
        }
        catch (ObjectDisposedException) {
            // Completion can dispose the CTS between the locked check and cancellation.
        }
    }

    private bool TryGet(Key key, out ImageSource? source) {
        if (_sources.TryGetValue(key, out var retained)) {
            retained.Used = ++_used;
            source = retained.Source;
            return true;
        }
        source = null;
        return false;
    }

    private void Store(Key key, ImageSource source) {
        if (maximumEntries <= 0 || source.Bytes.Length > maximumBytes) {
            return;
        }
        Remove(key);
        while (_sources.Count >= maximumEntries || _bytes > maximumBytes - source.Bytes.Length) {
            Key oldest = default;
            long used = long.MaxValue;
            foreach (var pair in _sources) {
                if (pair.Value.Used < used) {
                    oldest = pair.Key;
                    used = pair.Value.Used;
                }
            }
            Remove(oldest);
        }
        _sources.Add(key, new(source, ++_used));
        _bytes += source.Bytes.Length;
    }

    private void Remove(Key key) {
        if (_sources.Remove(key, out var entry)) {
            _bytes -= entry.Source.Bytes.Length;
        }
    }

    internal void Invalidate(HttpClient client, string path) {
        bool remote = Files.ImagePreview.IsRemote(path);
        if (!remote) {
            try {
                path = System.IO.Path.GetFullPath(path);
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException) {
                return; // Invalid paths cannot have entered the source cache.
            }
        }
        var key = new Key(remote ? client : null, path);
        lock (_gate) {
            Remove(key);
            _pending.Remove(key);
        }
    }

    public void Dispose() {
        Pending[] pending;
        lock (_gate) {
            pending = [.. _pending.Values];
            _pending.Clear();
            _sources.Clear();
            _bytes = 0;
        }
        foreach (var entry in pending) {
            Cancel(entry);
        }
    }
}
