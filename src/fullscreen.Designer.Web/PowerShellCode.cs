using System.Text.RegularExpressions;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

public partial class PowerShellCode {
    public required App Owner { get; init; }
    private readonly record struct Part(int Index, string Text, string? Kind);
    private string? cachedSource;
    private List<Part> cachedParts = [];

    private List<Part> Parts() {
        string source = Owner.valid ? Owner.script : "";
        if (cachedSource == source) return cachedParts;
        var parts = new List<Part>();
        int previous = 0;
        try {
            foreach (var token in CodeSyntax.Tokenize(source, CodeSyntax.ForLanguage("powershell")!)) {
                if (token.Start > previous) parts.Add(new(parts.Count, source[previous..token.Start], null));
                parts.Add(new(parts.Count, source.Substring(token.Start, token.Length), "ps-" + token.Kind));
                previous = token.Start + token.Length;
            }
        }
        catch (RegexMatchTimeoutException) {
            // Keep the remaining source visible without coloring.
        }
        if (previous < source.Length) parts.Add(new(parts.Count, source[previous..], null));
        cachedSource = source;
        return cachedParts = parts;
    }
}
