using System.Buffers.Binary;
using System.Reflection;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Rendering;
using XenoAtom.Terminal.UI.Styling;

namespace fullscreen.Designer.Web;

internal sealed class TerminalCanvasFrame(Color foreground, Color background) {
    private const BindingFlags Internal = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int CellBytes = 16;
    private delegate ReadOnlySpan<T> ReadCells<T>(CellBuffer buffer);
    private static readonly ReadCells<int> ReadScalars =
        typeof(CellBuffer).GetProperty("UnsafeScalars", Internal)!.GetMethod!.CreateDelegate<ReadCells<int>>();
    private static readonly ReadCells<Style> ReadStyles =
        typeof(CellBuffer).GetProperty("UnsafeCells", Internal)!.GetMethod!.CreateDelegate<ReadCells<Style>>();
    private delegate bool ReadGrapheme(CellBuffer buffer, int token, out string text, out int width);
    private static readonly ReadGrapheme ReadTextElement =
        typeof(CellBuffer).GetMethod("TryGetTextElement", Internal)!.CreateDelegate<ReadGrapheme>();
    private delegate bool ReadContinuation(in Style style);
    private static readonly ReadContinuation IsContinuation =
        typeof(Style).GetProperty("IsContinuation", Internal)!.GetMethod!.CreateDelegate<ReadContinuation>();
    internal static readonly MethodInfo ReadBuffer = typeof(TerminalApp).GetMethod("GetRequiredRenderBuffer", Internal)!;

    private readonly Dictionary<int, int> textIds = [];
    internal List<string> Graphemes { get; } = [];
    internal byte[] Cells { get; private set; } = [];
    internal int Columns { get; private set; }
    internal int Rows { get; private set; }

    internal void Update(CellBuffer buffer) {
        Columns = buffer.Width;
        Rows = buffer.Height;
        int length = Columns * Rows * CellBytes;
        if (Cells.Length != length) {
            Cells = new byte[length];
        }
        textIds.Clear();
        Graphemes.Clear();
        var scalars = ReadScalars(buffer);
        var styles = ReadStyles(buffer);
        for (int index = 0; index < scalars.Length; index++) {
            var style = styles[index];
            int glyph = scalars[index];
            int width = 1;
            if (IsContinuation(in style)) {
                glyph = 0;
                width = 0;
            }
            else if (glyph < 0 && ReadTextElement(buffer, glyph, out string grapheme, out int graphemeWidth)) {
                if (!textIds.TryGetValue(glyph, out int id)) {
                    Graphemes.Add(grapheme);
                    id = -Graphemes.Count;
                    textIds.Add(glyph, id);
                }
                glyph = id;
                width = graphemeWidth;
            }
            else if ((index + 1) % Columns != 0 && IsContinuation(in styles[index + 1])) {
                width = 2;
            }
            var textStyle = style.TextStyle;
            int flags = width << 8;
            if ((textStyle & TextStyle.Bold) != 0) flags |= 1;
            if ((textStyle & TextStyle.Italic) != 0) flags |= 2;
            if ((textStyle & TextStyle.Underline) != 0) flags |= 4;
            if ((textStyle & TextStyle.Strikethrough) != 0) flags |= 8;
            if ((textStyle & TextStyle.Dim) != 0) flags |= 16;

            uint ink = Pack(style.TryGetForeground(out var fg) ? fg : foreground, foreground);
            uint paper = Pack(style.TryGetBackground(out var bg) ? bg : background, background);
            if ((textStyle & TextStyle.Invert) != 0) (ink, paper) = (paper, ink);
            if ((textStyle & TextStyle.Hidden) != 0) glyph = 0;

            var cell = Cells.AsSpan(index * CellBytes, CellBytes);
            BinaryPrimitives.WriteInt32LittleEndian(cell, glyph);
            BinaryPrimitives.WriteUInt32LittleEndian(cell[4..], ink);
            BinaryPrimitives.WriteUInt32LittleEndian(cell[8..], paper);
            BinaryPrimitives.WriteInt32LittleEndian(cell[12..], flags);
        }
    }

    private static uint Pack(Color color, Color fallback) {
        if (color.Kind == ColorKind.Default) {
            color = fallback;
        }
        if (color.Kind is ColorKind.Basic16 or ColorKind.Indexed256) {
            color = color.ToRgb();
        }
        uint alpha = color.Kind == ColorKind.RgbA ? color.A : 255u;
        return (uint)color.R << 24 | (uint)color.G << 16 | (uint)color.B << 8 | alpha;
    }
}
