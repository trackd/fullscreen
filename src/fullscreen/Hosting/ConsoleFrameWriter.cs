using System.Buffers;
using System.Text;

namespace fullscreen.Hosting;

// StreamWriter can split an APC packet across native writes. A concurrent Windows
// screen-buffer query can make ConPTY insert a CPR between those fragments.
// Keep complete Kitty packets in single raw writes, including native TextMate output.
internal sealed class ConsoleFrameWriter(Stream output) : TextWriter {
    private readonly Encoder _encoder = Encoding.UTF8.GetEncoder();
    public override Encoding Encoding => Encoding.UTF8;

    public override void Write(char value) => Write(new ReadOnlySpan<char>(in value));
    public override void Write(string? value) => Write(value.AsSpan());
    public override void Write(char[] buffer, int index, int count) => Write(buffer.AsSpan(index, count));
    public override void Write(ReadOnlySpan<char> buffer) {
        while (!buffer.IsEmpty) {
            int packet = buffer.IndexOf("\x1b_G");
            if (packet < 0) {
                WriteRaw(buffer);
                return;
            }
            WriteRaw(buffer[..packet]);
            buffer = buffer[packet..];
            int end = buffer.IndexOf("\x1b\\");
            if (end < 0) {
                // The buffered UI host supplies complete frames. Preserve other callers'
                // partial writes verbatim rather than inventing packet terminators.
                WriteRaw(buffer);
                return;
            }
            end += 2;
            WriteRaw(buffer[..end]);
            buffer = buffer[end..];
        }
    }

    private void WriteRaw(ReadOnlySpan<char> text) {
        if (text.IsEmpty) {
            return;
        }
        byte[] bytes = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetMaxByteCount(text.Length));
        try {
            int length = _encoder.GetBytes(text, bytes, flush: false);
            if (length != 0) {
                output.Write(bytes.AsSpan(0, length));
            }
        }
        finally {
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }

    public override void Flush() {
        Span<byte> remaining = stackalloc byte[8];
        int length = _encoder.GetBytes([], remaining, flush: true);
        if (length != 0) {
            output.Write(remaining[..length]);
        }
        output.Flush();
    }
}

// The backend captures Console.Out during initialization. Install before Terminal.Open
// and restore after the terminal session has emitted its final cleanup sequences.
internal sealed class ConsoleFrameOutput : IDisposable {
    private readonly TextWriter _previous;
    private readonly Encoding _previousEncoding;
    private readonly TextWriter _installed;
    private readonly Stream _stream;
    private bool _disposed;

    private ConsoleFrameOutput() {
        _previous = Console.Out;
        _previousEncoding = Console.OutputEncoding;
        try {
            Console.OutputEncoding = Encoding.UTF8;
            _stream = Console.OpenStandardOutput();
            Console.SetOut(new ConsoleFrameWriter(_stream));
            _installed = Console.Out; // Console.SetOut adds a synchronized wrapper.
        }
        catch {
            try {
                Console.OutputEncoding = _previousEncoding;
            }
            finally {
                Console.SetOut(_previous);
                _stream?.Dispose();
            }
            throw;
        }
    }

    internal static ConsoleFrameOutput? Install() =>
        OperatingSystem.IsWindows() && !Console.IsOutputRedirected ? new() : null;

    public void Dispose() {
        if (_disposed) {
            return;
        }
        _disposed = true;
        try {
            _installed.Flush();
        }
        finally {
            try {
                if (ReferenceEquals(Console.Out, _installed)) {
                    try {
                        Console.OutputEncoding = _previousEncoding;
                    }
                    finally {
                        Console.SetOut(_previous);
                    }
                }
            }
            finally {
                _stream.Dispose();
            }
        }
    }
}
