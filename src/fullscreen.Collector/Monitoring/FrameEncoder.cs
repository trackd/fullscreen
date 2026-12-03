using System.Text;

namespace fullscreen.Monitoring;

// Owned by one collector, just like its reusable frame. No shared scratch buffers or returned aliases.
internal sealed class FrameEncoder : IDisposable {
    private readonly MemoryStream _stream = new();
    private readonly BinaryWriter _writer;

    internal FrameEncoder() => _writer = new BinaryWriter(_stream, Encoding.UTF8, leaveOpen: true);

    internal string EncodeBase64(CollectorFrame frame) {
        _stream.Position = 0;
        _stream.SetLength(0);
        FrameCodec.WriteFrame(_writer, frame);
        _writer.Flush();
        return Convert.ToBase64String(_stream.GetBuffer(), 0, checked((int)_stream.Length));
    }

    public void Dispose() {
        _writer.Dispose();
        _stream.Dispose();
    }
}
