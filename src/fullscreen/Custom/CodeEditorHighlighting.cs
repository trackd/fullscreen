using System.Text.RegularExpressions;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Text;

namespace fullscreen.Custom;

internal static partial class CodeEditorHighlighting {
    private const int HighlightLimit = 262_144;

    internal static void Apply(CodeEditor editor, string? language, bool allowTextMate = true) {
        editor.Highlighter = default;
        if (CodeSyntax.ForLanguage(language) is { } lexer) {
            var cache = new SnapshotRuns(source => Tokenize(source, lexer));
            editor.Highlighter(cache.HighlightLine);
        }
#if !FULLSCREEN_BROWSER_DESIGNER
        else if (allowTextMate && UsesTextMate(language)) {
            var cache = new SnapshotRuns(source => TextMateRuns(source, language!));
            editor.Highlighter(cache.HighlightLine);
        }
#endif
    }

    private static StyledRun[] Tokenize(string source, Regex lexer) {
        var ranges = new List<StyledRun>();
        try {
#if !FULLSCREEN_BROWSER_DESIGNER
            var tokens = ReferenceEquals(lexer, CodeSyntax.ForLanguage("powershell"))
                ? PowerShellEditorSyntax.Tokenize(source)
                : CodeSyntax.Tokenize(source, lexer);
#else
            var tokens = CodeSyntax.Tokenize(source, lexer);
#endif
            foreach (var token in tokens) {
                var color = token.Kind switch {
                    "escape" => Color.Rgb(205, 166, 242),
                    "punctuation" => Color.Rgb(168, 178, 191),
                    "comment" => Color.Rgb(124, 149, 115),
                    "string" => Color.Rgb(224, 153, 123),
                    "variable" => Color.Rgb(112, 190, 231),
                    "number" => Color.Rgb(154, 200, 145),
                    "type" => Color.Rgb(81, 194, 179),
                    "command" => Color.Rgb(220, 207, 123),
                    "parameter" => Color.Rgb(190, 155, 214),
                    _ => Color.Rgb(123, 168, 245)
                };
                ranges.Add(new(token.Start, token.Length, Style.None.WithForeground(color)));
            }
        }
        catch (RegexMatchTimeoutException) {
            // Preserve the completed runs and render the rest as ordinary text.
        }
        return [.. ranges];
    }

#if !FULLSCREEN_BROWSER_DESIGNER
    internal static bool UsesTextMate(string? language) =>
        !string.IsNullOrWhiteSpace(language) && !language.Equals("plaintext", StringComparison.OrdinalIgnoreCase)
        && CodeSyntax.ForLanguage(language) is null;

    internal static System.Management.Automation.PSObject? ApplyTextMateSnapshot(CodeEditor editor, ITextSnapshot snapshot, string language) {
        if (snapshot.Length > HighlightLimit) {
            editor.Highlighter = default;
            return null;
        }

        string source = ReadSnapshot(snapshot);
        var document = LoadTextMateDocument(source, language);
        var cache = new SnapshotRuns(null) { Snapshot = snapshot, Ranges = TextMateRuns(document, source) };
        editor.Highlighter(cache.HighlightLine);
        return document;
    }
#endif

    private static string ReadSnapshot(ITextSnapshot snapshot) =>
        string.Create(snapshot.Length, snapshot, static (span, text) => text.CopyTo(0, span));

    private sealed class SnapshotRuns(Func<string, StyledRun[]>? tokenize) {
        internal ITextSnapshot? Snapshot;
        internal StyledRun[] Ranges = [];

        internal void HighlightLine(in CodeEditorLineHighlightRequest request, List<StyledRun> runs) {
            if (Snapshot?.Version != request.Snapshot.Version) {
                Snapshot = request.Snapshot;
                // Keep highlighting work bounded for large pasted documents.
                Ranges = tokenize is not null && Snapshot.Length <= HighlightLimit
                    ? tokenize(ReadSnapshot(Snapshot))
                    : [];
            }

            var line = request.Snapshot.GetLine(request.LineIndex);
            int low = 0;
            int high = Ranges.Length;
            while (low < high) {
                int middle = low + (high - low) / 2;
                var range = Ranges[middle];
                if (range.Start + range.Length <= line.Start) {
                    low = middle + 1;
                }
                else {
                    high = middle;
                }
            }

            for (int i = low; i < Ranges.Length && Ranges[i].Start < line.End; i++) {
                var range = Ranges[i];
                int start = Math.Max(range.Start, line.Start);
                int end = Math.Min(range.Start + range.Length, line.End);
                if (end > start) {
                    runs.Add(new(start - line.Start, end - start, range.Style));
                }
            }
        }
    }
}
