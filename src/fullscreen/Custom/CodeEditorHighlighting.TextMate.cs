using System.Management.Automation;
using System.Reflection;
using fullscreen.Files;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Text;

namespace fullscreen.Custom;

internal static partial class CodeEditorHighlighting {
    private static StyledRun[] TextMateRuns(string source, string language) =>
        TextMateRuns(LoadTextMateDocument(source, language), source);

    private static PSObject? LoadTextMateDocument(string source, string language) {
        try {
            using var pipeline = OptionalModule.Open("TextMate");
            if (pipeline is null) {
                return null;
            }

            pipeline.AddCommand("TextMate\\Format-TextMate")
                .AddParameter("Language", language)
                .AddParameter("OutputFormat", "Native")
                .AddParameter("ErrorAction", ActionPreference.Stop);
            return pipeline.Invoke(new object[] { source }) is [var document] ? document : null;
        }
        catch (Exception error) when (error is RuntimeException or InvalidOperationException) {
            // Missing grammars and unavailable runspaces leave the editor usable as plain text.
            return null;
        }
    }

    private static StyledRun[] TextMateRuns(PSObject? document, string source) {
        if (document?.Properties["Text"]?.Value is not string text || text != source
            || document.Properties["Ranges"]?.Value is not { } memory
            || memory.GetType().GetMethod("ToArray")?.Invoke(memory, null) is not Array spans) {
            return [];
        }

        var runs = new List<StyledRun>();
        foreach (object span in spans) {
            var range = PSObject.AsPSObject(span);
            if (range.Properties["Start"]?.Value is not int start
                || range.Properties["Length"]?.Value is not int length
                || range.Properties["Style"]?.Value is not { } style
                || PSObject.AsPSObject(style).Properties["Foreground"]?.Value is not int rgb
                || rgb < 0 || rgb > 0xffffff) {
                continue;
            }

            runs.Add(new(start, length, Style.None.WithForeground(
                Color.Rgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb))));
        }
        return [.. runs];
    }

    internal static Visual CreatePreview(string source, string? language, PSObject? document, string? path) {
        try {
            // The visual owns width-dependent layout. TextMate's document already contains the tokens.
            if (document?.BaseObject is { } native
                && native.GetType().GetMethod("ToFullscreen", Type.EmptyTypes)?.Invoke(native, null) is Visual visual) {
                return visual;
            }
        }
        catch (TargetInvocationException) {
            // Older or incompatible optional adapters can still use the local preview.
        }

        if (language?.TrimStart('.').ToLowerInvariant() is "md" or "markdown") {
            return new fullscreen.Media.MarkdownView(source, baseDirectory: Path.GetDirectoryName(path) ?? "");
        }

        string safeSource = FileReader.Sanitize(source, preserveLines: true);
        return new Paragraph(safeSource) {
            Wrap = true,
            Runs = safeSource.Length <= HighlightLimit && CodeSyntax.ForLanguage(language) is { } lexer
                ? Tokenize(safeSource, lexer)
                : []
        };
    }
}
