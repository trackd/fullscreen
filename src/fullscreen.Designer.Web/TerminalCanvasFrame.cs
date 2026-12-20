using System.Buffers.Binary;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Rendering;
using XenoAtom.Terminal.UI.Styling;

namespace fullscreen.Designer.Web;

internal sealed class TerminalCanvasFrame(Color foreground, Color background) {
    private const int CellBytes = 16;
    private readonly Dictionary<string, int> textIds = new(StringComparer.Ordinal);
    private TerminalGlyphCell[] rowCells = [];
    internal List<string> Graphemes { get; } = [];
    internal byte[] Cells { get; private set; } = [];
    internal int Columns { get; private set; }
    internal int Rows { get; private set; }

    internal void Update(ReadOnlyCellBuffer screen) {
        Columns = screen.Width;
        Rows = screen.Height;
        int length = Columns * Rows * CellBytes;
        if (Cells.Length != length) {
            Cells = new byte[length];
        }
        textIds.Clear();
        Graphemes.Clear();
        if (rowCells.Length < Columns) {
            rowCells = new TerminalGlyphCell[Columns];
        }
        Style previousStyle = default;
        uint ink = 0;
        uint paper = 0;
        int flags = 0;
        bool hidden = false;
        for (int row = 0; row < Rows; row++) {
            screen.CopyRow(row, rowCells);
            for (int column = 0; column < Columns; column++) {
                int index = row * Columns + column;
                ref readonly var rendered = ref rowCells[column];
                var style = rendered.Style;
                if (index == 0 || !style.Equals(previousStyle)) {
                    previousStyle = style;
                    var textStyle = style.TextStyle;
                    flags = 0;
                    if ((textStyle & TextStyle.Bold) != 0) flags |= 1;
                    if ((textStyle & TextStyle.Italic) != 0) flags |= 2;
                    if ((textStyle & TextStyle.Underline) != 0) flags |= 4;
                    if ((textStyle & TextStyle.Strikethrough) != 0) flags |= 8;
                    if ((textStyle & TextStyle.Dim) != 0) flags |= 16;
                    hidden = (textStyle & TextStyle.Hidden) != 0;
                    ink = Pack(style.TryGetForeground(out var fg) ? fg : foreground, foreground);
                    paper = Pack(style.TryGetBackground(out var bg) ? bg : background, background);
                    if ((textStyle & TextStyle.Invert) != 0) (ink, paper) = (paper, ink);
                }
                int glyph = rendered.Width == 0 ? 0 : rendered.Rune.Value;
                if (rendered.Grapheme is { } grapheme) {
                    if (!textIds.TryGetValue(grapheme, out glyph)) {
                        Graphemes.Add(grapheme);
                        glyph = -Graphemes.Count;
                        textIds.Add(grapheme, glyph);
                    }
                }

                var cell = Cells.AsSpan(index * CellBytes, CellBytes);
                BinaryPrimitives.WriteInt32LittleEndian(cell, hidden ? 0 : glyph);
                BinaryPrimitives.WriteUInt32LittleEndian(cell[4..], ink);
                BinaryPrimitives.WriteUInt32LittleEndian(cell[8..], paper);
                BinaryPrimitives.WriteInt32LittleEndian(cell[12..], flags | rendered.Width << 8);
            }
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
