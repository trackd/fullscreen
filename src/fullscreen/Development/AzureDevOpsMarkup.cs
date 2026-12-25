using System.Net;
using System.Text.RegularExpressions;

namespace fullscreen.Development;

internal static partial class AzureDevOpsMarkup {
    // Work item descriptions can contain repeated, unclosed tags. Keep these searches linear.
    private const RegexOptions HtmlOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

    [GeneratedRegex(@"<script\b[^>]*>.*?</script\s*>|<style\b[^>]*>.*?</style\s*>", HtmlOptions | RegexOptions.Singleline)]
    private static partial Regex HiddenBlocks();

    [GeneratedRegex(@"<\s*li\b[^>]*>", HtmlOptions)]
    private static partial Regex ListItems();

    [GeneratedRegex(@"<\s*(?:br|p|div|h[1-6]|tr)\b[^>]*>|<\s*/(?:p|div|li|h[1-6]|tr|table)\s*>", HtmlOptions)]
    private static partial Regex LineBreaks();

    [GeneratedRegex("<[^>]*>", RegexOptions.NonBacktracking)]
    private static partial Regex Tags();

    [GeneratedRegex(@"[ \t]+", RegexOptions.CultureInvariant)]
    private static partial Regex HorizontalWhitespace();

    internal static string Plain(string text) => WebUtility.HtmlDecode(Tags().Replace(text, " "));

    internal static string WorkItemText(string text) {
        text = HiddenBlocks().Replace(text, " ");
        text = ListItems().Replace(text, "\n• ");
        text = LineBreaks().Replace(text, "\n");
        text = Plain(text);
        var lines = text.Replace("\r", "", StringComparison.Ordinal).Split('\n')
            .Select(line => HorizontalWhitespace().Replace(line, " ").Trim());
        return string.Join("\n", lines).Trim();
    }
}
