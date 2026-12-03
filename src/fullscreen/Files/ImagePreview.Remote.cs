using System.Net.Http;
using fullscreen.Media;
using XenoAtom.Terminal.UI;

namespace fullscreen.Files;

public sealed partial class ImagePreview : IDisposable {
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    internal HttpClient RemoteClient { get; init; } = Http;
    private CancellationTokenSource? _download;
    private string? _remotePath;
    private string? _remoteError;

    internal static bool IsRemote(string path) => Uri.TryCreate(path, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https";

    private void PrepareRemote() {
        if (_remotePath == Path) {
            return;
        }
        _download?.Cancel();
        _download?.Dispose();
        _download = null;
        _remoteError = null;
        _remotePath = Path;
        if (_bytes is not null && _loaded == Path) {
            return;
        }
        if (IsRemote(Path) && App is { } app) {
            _download = new CancellationTokenSource();
            _ = Download(Path, app, _download.Token);
        }
    }

    private async Task Download(string path, TerminalApp app, CancellationToken token) {
        byte[]? bytes = null;
        ImageDimensions dimensions = default;
        string? error = null;
        try {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            bytes = await DownloadImage(RemoteClient, path, timeout.Token).ConfigureAwait(false);
            using var image = new MemoryStream(bytes, writable: false);
            if (!ImageHeader.TryRead(image, out dimensions) || (long)dimensions.Width * dimensions.Height > 67_108_864) {
                throw new InvalidDataException("The image header is invalid or exceeds 64 megapixels.");
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) {
            return;
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or InvalidDataException or OperationCanceledException) {
            error = exception.Message;
        }
        if (token.IsCancellationRequested) {
            return;
        }
        app.Post(() => {
            if (token.IsCancellationRequested || App != app || Path != path) {
                return;
            }
            _bytes = error is null ? bytes : null;
            _dimensions = dimensions;
            _measuredPath = path;
            _loaded = path;
            _size = (-1, -1);
            _remoteError = error;
            Revision++;
            app.RequestFullRender();
        });
    }

    internal static async Task<byte[]> DownloadImage(HttpClient client, string path, CancellationToken token) {
        const int maximum = 16 * 1024 * 1024;
        using var response = await client.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is > maximum or 0) {
            throw new InvalidDataException("Images must be between 1 byte and 16 MiB.");
        }
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var output = new MemoryStream(response.Content.Headers.ContentLength is { } length ? checked((int)length) : 4096);
        byte[] buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(8192);
        try {
            int count;
            while ((count = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), token).ConfigureAwait(false)) > 0) {
                if (output.Length + count > maximum) {
                    throw new InvalidDataException("Images must not exceed 16 MiB.");
                }
                output.Write(buffer, 0, count);
            }
            return output.Length > 0 ? output.Length == output.Capacity ? output.GetBuffer() : output.ToArray()
                : throw new InvalidDataException("The image is empty.");
        }
        finally {
            System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <inheritdoc/>
    protected override void OnAttachedToApp(TerminalApp app) {
        base.OnAttachedToApp(app);
        _remotePath = null;
        PrepareRemote();
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromApp(TerminalApp app) {
        Dispose();
        base.OnDetachedFromApp(app);
    }

    /// <summary>Cancels a pending image download.</summary>
    public void Dispose() {
        _download?.Cancel();
        _download?.Dispose();
        _download = null;
        _remotePath = null;
    }
}
