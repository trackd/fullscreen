using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

public partial class PowerShellCode {
    [Parameter, EditorRequired] public string Source { get; set; } = "";

    private readonly List<(string Text, string? Kind)> parts = [];

    protected override void OnParametersSet() {
        parts.Clear();
        int previous = 0;
        try {
            foreach (var token in CodeSyntax.Tokenize(Source, CodeSyntax.ForLanguage("powershell")!)) {
                if (token.Start > previous) {
                    parts.Add((Source[previous..token.Start], null));
                }
                parts.Add((Source.Substring(token.Start, token.Length), "ps-" + token.Kind));
                previous = token.Start + token.Length;
            }
        }
        catch (RegexMatchTimeoutException) {
            // Keep the remaining source visible without coloring.
        }
        if (previous < Source.Length) {
            parts.Add((Source[previous..], null));
        }
    }
}
