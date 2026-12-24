using System.Globalization;
using System.Text;

namespace fullscreen.Development;

internal static class UnifiedDiff {
    private const int Context = 3;
    private const int MaximumCells = 4_000_000;

    internal static string Create(string oldPath, string newPath, string before, string after, CancellationToken token) {
        token.ThrowIfCancellationRequested();
        var result = new StringBuilder().Append("--- ").AppendLine(oldPath).Append("+++ ").AppendLine(newPath);
        if (before == after) {
            return result.AppendLine("No text changes.").ToString();
        }

        string[] oldLines = Lines(before);
        string[] newLines = Lines(after);
        int prefix = 0;
        int shared = Math.Min(oldLines.Length, newLines.Length);
        while (prefix < shared && oldLines[prefix] == newLines[prefix]) {
            prefix++;
        }
        int suffix = 0;
        while (suffix < shared - prefix && oldLines[^(suffix + 1)] == newLines[^(suffix + 1)]) {
            suffix++;
        }
        int removed = oldLines.Length - prefix - suffix;
        int added = newLines.Length - prefix - suffix;
        if ((long)removed * added > MaximumCells) {
            return result.AppendLine("Too many changed lines for a local comparison. Open the full diff in your browser.").ToString();
        }

        // Keep only the changed region in the longest common subsequence table.
        int stride = added + 1;
        int[] lengths = removed == 0 || added == 0 ? [] : new int[(removed + 1) * stride];
        for (int i = removed - 1; i >= 0 && added > 0; i--) {
            token.ThrowIfCancellationRequested();
            for (int j = added - 1; j >= 0; j--) {
                int cell = i * stride + j;
                lengths[cell] = oldLines[prefix + i] == newLines[prefix + j]
                    ? lengths[cell + stride + 1] + 1
                    : Math.Max(lengths[cell + stride], lengths[cell + 1]);
            }
        }

        var lines = new List<(char Kind, string Text)>();
        int start = Math.Max(0, prefix - Context);
        for (int i = start; i < prefix; i++) {
            lines.Add((' ', oldLines[i]));
        }
        int left = 0, right = 0;
        while (left < removed || right < added) {
            int cell = left * stride + right;
            if (left < removed && right < added && oldLines[prefix + left] == newLines[prefix + right]) {
                lines.Add((' ', oldLines[prefix + left++]));
                right++;
            }
            else if (left < removed && (right == added || lengths[cell + stride] >= lengths[cell + 1])) {
                lines.Add(('-', oldLines[prefix + left++]));
            }
            else {
                lines.Add(('+', newLines[prefix + right++]));
            }
        }
        for (int i = 0; i < Math.Min(Context, suffix); i++) {
            lines.Add((' ', oldLines[prefix + removed + i]));
        }
        WriteHunks(result, lines, start, token);
        return result.ToString();
    }

    private static string[] Lines(string text) {
        // Retain the terminator so an EOF newline change is visible in the patch.
        var lines = new List<string>();
        int start = 0;
        while (start < text.Length) {
            int end = text.IndexOf('\n', start);
            if (end < 0) {
                lines.Add(text[start..]);
                break;
            }
            lines.Add(text[start..(end + 1)]);
            start = end + 1;
        }
        return [.. lines];
    }

    private static void WriteHunks(StringBuilder result, List<(char Kind, string Text)> lines, int start, CancellationToken token) {
        int oldLine = start, newLine = start;
        int first = 0;
        while (first < lines.Count) {
            token.ThrowIfCancellationRequested();
            int end = first, lastChange = first;
            while (end < lines.Count && end - lastChange <= 2 * Context + 1) {
                if (lines[end].Kind != ' ') {
                    lastChange = end;
                }
                end++;
            }
            end = Math.Min(lines.Count, lastChange + Context + 1);
            int oldCount = 0, newCount = 0;
            for (int i = first; i < end; i++) {
                if (lines[i].Kind != '+') {
                    oldCount++;
                }
                if (lines[i].Kind != '-') {
                    newCount++;
                }
            }
            result.AppendLine(CultureInfo.InvariantCulture, $"@@ -{oldLine + (oldCount == 0 ? 0 : 1)},{oldCount} +{newLine + (newCount == 0 ? 0 : 1)},{newCount} @@");
            for (int i = first; i < end; i++) {
                var (kind, text) = lines[i];
                result.Append(kind).AppendLine(text.TrimEnd('\n', '\r'));
                if (!text.EndsWith('\n')) {
                    result.AppendLine("\\ No newline at end of file");
                }
            }
            oldLine += oldCount;
            newLine += newCount;
            first = end;
            if (first == lines.Count) {
                break;
            }
            while (first < lines.Count && lines[first].Kind == ' ') {
                first++;
                oldLine++;
                newLine++;
            }
            first -= Context;
            oldLine -= Context;
            newLine -= Context;
        }
    }
}
