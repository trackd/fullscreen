using System.Text.RegularExpressions;

namespace fullscreen.Custom;

internal static partial class CodeSyntax {
    internal static Regex? ForLanguage(string? language) => language?.Trim().ToLowerInvariant() switch {
        "powershell" or "ps1" or ".ps1" or "pwsh" => PowerShell(),
        "csharp" or "c#" or "cs" or ".cs" => CSharp(),
        "json" or ".json" => JsonTokens(),
        _ => null
    };

    internal static string Kind(Match token) => token switch {
        _ when token.Groups["comment"].Success => "comment",
        _ when token.Groups["string"].Success => "string",
        _ when token.Groups["variable"].Success => "variable",
        _ when token.Groups["keyword"].Success => "keyword",
        _ when token.Groups["type"].Success => "type",
        _ when token.Groups["command"].Success => "command",
        _ when token.Groups["parameter"].Success => "parameter",
        _ => "number"
    };

    [GeneratedRegex(""""""
        (?<comment> <\#[\s\S]*?\#> | \#[^\r\n]* )
        | (?<string> @['"][^\S\r\n]*\r?\n[\s\S]*?^['"]@ | "(?:`[\s\S]|[^"`])*" | ['\u2018-\u201b](?:['\u2018-\u201b]{2}|[^'\u2018-\u201b])*['\u2018-\u201b] )
        | (?<variable> [$@][\p{L}_][\p{L}\d_:]* )
        | (?<type> \[[\p{L}_][\p{L}\d_.]*(?=[(\]]) )
        | (?<keyword> \b(?:if|else|return|param|foreach|in)\b | (?<![\w-])-(?:not|and|or)\b )
        | (?<command> \b[A-Z][A-Z\d]*-[A-Z][A-Z\d]+\b )
        | (?<parameter> (?<![\w-])-[A-Z][A-Z\d]*\b )
        | (?<number> (?<![\w.])[-+]?\d+(?:\.\d+)?(?:e[+-]?\d+)?\b )
        """""", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex PowerShell();

    [GeneratedRegex(""""""
        (?<comment> //[^\n]* | /\*[\s\S]*?(?:\*/|\z) )
        | (?<parameter> ^[^\S\r\n]*\#[^\r\n]* )
        | (?<string> \$*(?<fence>"{3,})[\s\S]*?\k<fence> | (?:\$?@|@\$)"(?:""|[^"])*" | \$?"(?:\\[^\r\n]|[^"\\\r\n])*" | '(?:\\[^\r\n]|[^'\\\r\n])*' )
        | (?<identifier> @\w+ )
        | (?<keyword> \b(?:abstract|as|async|await|base|bool|break|byte|case|catch|char|class|const|continue|decimal|default|delegate|do|double|else|enum|event|explicit|extern|false|file|finally|fixed|float|for|foreach|if|implicit|in|init|int|interface|internal|is|lock|long|namespace|new|null|object|out|override|params|partial|private|protected|public|readonly|record|ref|required|return|sbyte|sealed|short|sizeof|stackalloc|static|string|struct|switch|this|throw|true|try|typeof|uint|ulong|unchecked|unsafe|ushort|using|var|virtual|void|volatile|where|with|yield)\b )
        | (?<number> (?<!\w)(?:0[xX][\da-fA-F_]+|0[bB][01_]+|\d[\d_]*(?:\.[\d_]+)?(?:[eE][+-]?[\d_]+)?)[uUlLfFdDmM]*\b )
        """""", RegexOptions.Multiline | RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex CSharp();

    [GeneratedRegex("""
        "(?:[^"\\]|\\.)*"|\b(?:true|false|null)\b|-?[0-9]+(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?|[{}\[\]:,]
        """, RegexOptions.CultureInvariant, 50)]
    internal static partial Regex JsonTokens();
}
