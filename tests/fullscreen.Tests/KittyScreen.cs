using System.Globalization;
using System.Text;

namespace fullscreen.Tests;

// Small wire-level cell reader for the CUP/erase/text operations emitted by the
// pinned fullscreen renderer. Graphics packets and SGR do not occupy text cells.
internal sealed class KittyScreen(int width, int height) {
    private readonly int[] _cells = new int[width * height];
    private int _x, _y, _savedX, _savedY;
    internal bool HasPlaceholders => _cells.Contains(0x10eeee);
    internal bool ContainsPlaceholders(int x, int y, int columns, int rows) {
        for (int row = y; row < y + rows; row++) {
            for (int column = x; column < x + columns; column++) {
                if (_cells[row * width + column] == 0x10eeee) { return true; }
            }
        }
        return false;
    }
    internal void Read(string wire) {
        for (int i = 0; i < wire.Length;) {
            if (wire[i] == '\x1b') {
                if (++i >= wire.Length) { break; }
                char kind = wire[i++];
                if (kind is '_' or 'P' or ']') {
                    while (i < wire.Length && !(wire[i] == '\x1b' && i + 1 < wire.Length && wire[i + 1] == '\\') && wire[i] != '\a') { i++; }
                    i = Math.Min(wire.Length, i + (i < wire.Length && wire[i] == '\a' ? 1 : 2));
                    continue;
                }
                if (kind == '7') { (_savedX, _savedY) = (_x, _y); continue; }
                if (kind == '8') { (_x, _y) = (_savedX, _savedY); continue; }
                if (kind != '[') { continue; }
                int start = i;
                while (i < wire.Length && wire[i] is not (>= '@' and <= '~')) { i++; }
                if (i == wire.Length) { break; }
                var args = wire.AsSpan(start, i - start);
                char command = wire[i++];
                int separator = args.IndexOf(';');
                int first = int.TryParse(separator < 0 ? args : args[..separator], out int a) ? a : 0;
                int second = separator >= 0 && int.TryParse(args[(separator + 1)..], out int b) ? b : 0;
                switch (command) {
                    case 'H': case 'f': _y = Math.Clamp(first - 1, 0, height - 1); _x = Math.Clamp(second - 1, 0, width - 1); break;
                    case 'G': _x = Math.Clamp(first - 1, 0, width - 1); break;
                    case 'd': _y = Math.Clamp(first - 1, 0, height - 1); break;
                    case 'A': _y = Math.Max(0, _y - Math.Max(1, first)); break;
                    case 'B': _y = Math.Min(height - 1, _y + Math.Max(1, first)); break;
                    case 'C': _x = Math.Min(width - 1, _x + Math.Max(1, first)); break;
                    case 'D': _x = Math.Max(0, _x - Math.Max(1, first)); break;
                    case 'J':
                        if (first is 2 or 3) { Array.Clear(_cells); }
                        else if (first == 0) { _cells.AsSpan(_y * width + Math.Min(_x, width)).Clear(); }
                        break;
                    case 'K': _cells.AsSpan(_y * width + (first == 2 ? 0 : Math.Min(_x, width)), first == 2 ? width : width - Math.Min(_x, width)).Clear(); break;
                    case 'X': _cells.AsSpan(_y * width + Math.Min(_x, width), Math.Min(Math.Max(1, first), width - Math.Min(_x, width))).Clear(); break;
                    case 's': (_savedX, _savedY) = (_x, _y); break;
                    case 'u': (_x, _y) = (_savedX, _savedY); break;
                }
                continue;
            }
            var rune = Rune.GetRuneAt(wire, i);
            i += rune.Utf16SequenceLength;
            if (rune.Value == '\r') { _x = 0; continue; }
            if (rune.Value == '\n') { _y = Math.Min(height - 1, _y + 1); continue; }
            if (rune.Value < 32 || Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format) { continue; }
            if (_x >= width) { _x = 0; _y = Math.Min(height - 1, _y + 1); }
            _cells[_y * width + _x++] = rune.Value;
        }
    }
}
