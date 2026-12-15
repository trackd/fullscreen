using System.Management.Automation;
using fullscreen.Files;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Text;

namespace fullscreen.Custom;

internal static partial class CodeEditorHighlighting {
    private static StyledRun[] TextMateRuns(string source, string language) {
        try {
            using var pipeline = OptionalModule.Open("TextMate");
            if (pipeline is null) {
                return [];
            }

            pipeline.AddCommand("TextMate\\Format-TextMate")
                .AddParameter("Language", language)
                .AddParameter("OutputFormat", "Native")
                .AddParameter("ErrorAction", ActionPreference.Stop);
            if (pipeline.Invoke(new object[] { source }) is not [var document]
                || document.Properties["Text"]?.Value is not string text || text != source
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
        catch (Exception error) when (error is RuntimeException or InvalidOperationException) {
            // Missing grammars and unavailable runspaces leave the editor usable as plain text.
            return [];
        }
    }
}
