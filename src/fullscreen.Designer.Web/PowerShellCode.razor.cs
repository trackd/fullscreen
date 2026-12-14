using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;

namespace Fullscreen.Designer.Web;

public partial class PowerShellCode {
    [Parameter, EditorRequired] public string Source { get; set; } = "";

    private readonly List<(string Text, string? Kind)> parts = [];

    protected override void OnParametersSet() {
        parts.Clear();
        int previous = 0;
        foreach (Match token in Tokens().Matches(Source)) {
            if (token.Index > previous) {
                parts.Add((Source[previous..token.Index], null));
            }
            parts.Add((token.Value, TokenKind(token)));
            previous = token.Index + token.Length;
        }
        if (previous < Source.Length) {
            parts.Add((Source[previous..], null));
        }
    }

    private static string TokenKind(Match token) => token switch {
        _ when token.Groups["comment"].Success => "ps-comment",
        _ when token.Groups["string"].Success => "ps-string",
        _ when token.Groups["variable"].Success => "ps-variable",
        _ when token.Groups["keyword"].Success => "ps-keyword",
        _ when token.Groups["type"].Success => "ps-type",
        _ when token.Groups["command"].Success => "ps-command",
        _ when token.Groups["parameter"].Success => "ps-parameter",
        _ => "ps-number"
    };

    // The exporter emits literal strings and a fixed PowerShell scaffold.
    // Scan whole comments and literals before considering other token types.
    [GeneratedRegex("""
        (?<comment> <\#[\s\S]*?\#> | \#[^\r\n]* )
        | (?<string> ['\u2018-\u201b](?:['\u2018-\u201b]{2}|[^'\u2018-\u201b])*['\u2018-\u201b] )
        | (?<variable> [$@][\p{L}_][\p{L}\d_:]* )
        | (?<type> \[[\p{L}_][\p{L}\d_.]*(?=[(\]]) )
        | (?<keyword> \b(?:if|else|return|param|foreach|in)\b | (?<![\w-])-(?:not|and|or)\b )
        | (?<command> \b[A-Z][A-Z\d]*-[A-Z][A-Z\d]+\b )
        | (?<parameter> (?<![\w-])-[A-Z][A-Z\d]*\b )
        | (?<number> (?<![\w.])[-+]?\d+(?:\.\d+)?(?:e[+-]?\d+)?\b )
        """, RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex Tokens();
}
