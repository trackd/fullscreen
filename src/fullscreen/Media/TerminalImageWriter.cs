using System.Globalization;

namespace fullscreen.Media;

// Encoded files go straight to the terminal. No codec or intermediate base64 string.
internal static class TerminalImageWriter {
    private const int ChunkBytes = 3072;
    internal enum Format { Unknown, Png, Jpeg, Gif }
    internal enum Sizing { Cells, Native, Width, Height }

    internal static Format Detect(ReadOnlySpan<byte> header) =>
        header.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]) ? Format.Png
        : header.StartsWith((ReadOnlySpan<byte>)[0xff, 0xd8, 0xff]) ? Format.Jpeg
        : header.StartsWith("GIF87a"u8) || header.StartsWith("GIF89a"u8) ? Format.Gif : Format.Unknown;

    internal static string Kitty(ReadOnlyMemory<byte> png, int columns, int rows, uint id, Sizing sizing = Sizing.Cells) {
        Validate(columns, rows);
        Span<char> header = stackalloc char[128];
        WriteKittyHeader(header, columns, rows, id, sizing, out int headerLength);
        int chunks = Math.Max(1, checked((png.Length + ChunkBytes - 1) / ChunkBytes));
        int length = checked((png.Length + 2) / 3 * 4 + headerLength + 6 + (chunks - 1) * 13);
        return string.Create(length, (png, columns, rows, id, sizing), static (destination, state) => {
            int position = 0;
            do {
                int count = Math.Min(ChunkBytes, state.png.Length - position);
                bool more = position + count < state.png.Length;
                if (position == 0) {
                    WriteKittyHeader(destination, state.columns, state.rows, state.id, state.sizing, out int written);
                    destination = destination[written..];
                }
                else {
                    "\x1b_Gq=2,".CopyTo(destination);
                    destination = destination[7..];
                }
                (more ? "m=1;" : "m=0;").CopyTo(destination);
                destination = destination[4..];
                Convert.TryToBase64Chars(state.png.Span.Slice(position, count), destination, out int encoded);
                destination = destination[encoded..];
                "\x1b\\".CopyTo(destination);
                destination = destination[2..];
                position += count;
            } while (position < state.png.Length);
        });
    }

    internal static string InlineImage(ReadOnlyMemory<byte> image, int columns, int rows, bool pixels = false) {
        Validate(columns, rows);
        Span<char> header = stackalloc char[160];
        WriteInlineHeader(header, image.Length, columns, rows, pixels, out int headerLength);
        return string.Create(checked(headerLength + (image.Length + 2) / 3 * 4 + 1), (image, columns, rows, pixels), static (destination, state) => {
            WriteInlineHeader(destination, state.image.Length, state.columns, state.rows, state.pixels, out int written);
            Convert.TryToBase64Chars(state.image.Span, destination[written..^1], out _);
            destination[^1] = '\a';
        });
    }

    private static void WriteKittyHeader(Span<char> destination, int columns, int rows, uint id, Sizing sizing, out int written) {
        destination.TryWrite(CultureInfo.InvariantCulture, $"\x1b_Ga=T,f=100,t=d,q=2,C=1,i={id},", out written);
        if (sizing is Sizing.Cells or Sizing.Width) {
            destination[written..].TryWrite(CultureInfo.InvariantCulture, $"c={columns},", out int count);
            written += count;
        }
        if (sizing is Sizing.Cells or Sizing.Height) {
            destination[written..].TryWrite(CultureInfo.InvariantCulture, $"r={rows},", out int count);
            written += count;
        }
    }

    private static void WriteInlineHeader(Span<char> destination, int size, int columns, int rows, bool pixels, out int written) =>
        destination.TryWrite(CultureInfo.InvariantCulture, $"\x1b]1337;File=inline=1;size={size};width={columns}{(pixels ? "px" : "")};height={rows}{(pixels ? "px" : "")};preserveAspectRatio=1:", out written);

    internal static (int Columns, int Rows) Fit(ImageDimensions image, int columns, int rows, int cellWidth, int cellHeight, bool allowUpscale = false) {
        var pixels = FitPixels(image, columns, rows, cellWidth, cellHeight, allowUpscale);
        return ((int)(((long)pixels.Width + cellWidth - 1) / cellWidth), (int)(((long)pixels.Height + cellHeight - 1) / cellHeight));
    }

    internal static (int Width, int Height) FitPixels(ImageDimensions image, int columns, int rows, int cellWidth, int cellHeight, bool allowUpscale = false) {
        Validate(columns, rows);
        ArgumentOutOfRangeException.ThrowIfLessThan(image.Width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(image.Height, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(cellWidth, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(cellHeight, 1);
        double scale = Math.Min((double)columns * cellWidth / image.Width, (double)rows * cellHeight / image.Height);
        if (!allowUpscale) {
            scale = Math.Min(1, scale);
        }
        // Reserve the last fractional pixel too, so aspect-preserving terminal
        // scaling cannot spill across a cell boundary outside the placement.
        return (Math.Max(1, (int)Math.Min(Math.Min(int.MaxValue, (long)columns * cellWidth), Math.Ceiling(image.Width * scale))),
            Math.Max(1, (int)Math.Min(Math.Min(int.MaxValue, (long)rows * cellHeight), Math.Ceiling(image.Height * scale))));
    }

    private static void Validate(int columns, int rows) {
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
    }
}
