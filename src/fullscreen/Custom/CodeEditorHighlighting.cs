using System.Text.RegularExpressions;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Text;

namespace fullscreen.Custom;

internal static partial class CodeEditorHighlighting {
    internal static void Apply(CodeEditor editor, string? language) {
        if (CodeSyntax.ForLanguage(language) is { } lexer) {
            var cache = new SnapshotRuns(source => Tokenize(source, lexer));
            editor.Highlighter(cache.HighlightLine);
        }
#if !FULLSCREEN_BROWSER_DESIGNER
        else if (!string.IsNullOrWhiteSpace(language) && !language.Equals("plaintext", StringComparison.OrdinalIgnoreCase)) {
            var cache = new SnapshotRuns(source => TextMateRuns(source, language));
            editor.Highlighter(cache.HighlightLine);
        }
#endif
    }

    private static StyledRun[] Tokenize(string source, Regex lexer) {
        var ranges = new List<StyledRun>();
        foreach (Match token in lexer.Matches(source)) {
            if (token.Groups["identifier"].Success) {
                continue;
            }

            var color = CodeSyntax.Kind(token) switch {
                "comment" => Color.Rgb(124, 149, 115),
                "string" => Color.Rgb(224, 153, 123),
                "variable" => Color.Rgb(112, 190, 231),
                "number" => Color.Rgb(154, 200, 145),
                "type" => Color.Rgb(81, 194, 179),
                "command" => Color.Rgb(220, 207, 123),
                "parameter" => Color.Rgb(190, 155, 214),
                _ => Color.Rgb(123, 168, 245)
            };
            ranges.Add(new(token.Index, token.Length, Style.None.WithForeground(color)));
        }
        return [.. ranges];
    }

    private sealed class SnapshotRuns(Func<string, StyledRun[]> tokenize) {
        private ITextSnapshot? snapshot;
        private StyledRun[] ranges = [];

        internal void HighlightLine(in CodeEditorLineHighlightRequest request, List<StyledRun> runs) {
            if (!ReferenceEquals(snapshot, request.Snapshot)) {
                snapshot = request.Snapshot;
                // Keep highlighting work bounded for large pasted documents.
                ranges = snapshot.Length <= 262_144
                    ? tokenize(string.Create(snapshot.Length, snapshot, static (span, text) => text.CopyTo(0, span)))
                    : [];
            }

            var line = snapshot!.GetLine(request.LineIndex);
            int low = 0;
            int high = ranges.Length;
            while (low < high) {
                int middle = low + (high - low) / 2;
                var range = ranges[middle];
                if (range.Start + range.Length <= line.Start) {
                    low = middle + 1;
                }
                else {
                    high = middle;
                }
            }

            for (int i = low; i < ranges.Length && ranges[i].Start < line.End; i++) {
                var range = ranges[i];
                int start = Math.Max(range.Start, line.Start);
                int end = Math.Min(range.Start + range.Length, line.End);
                if (end > start) {
                    runs.Add(new(start - line.Start, end - start, range.Style));
                }
            }
        }
    }
}
