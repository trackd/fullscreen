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
        foreach (Match token in CodeSyntax.ForLanguage("powershell")!.Matches(Source)) {
            if (token.Index > previous) {
                parts.Add((Source[previous..token.Index], null));
            }
            parts.Add((token.Value, "ps-" + CodeSyntax.Kind(token)));
            previous = token.Index + token.Length;
        }
        if (previous < Source.Length) {
            parts.Add((Source[previous..], null));
        }
    }
}
