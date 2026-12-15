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
        _ when token.Groups["escape"].Success => "escape",
        _ when token.Groups["comment"].Success => "comment",
        _ when token.Groups["string"].Success => "string",
        _ when token.Groups["variable"].Success => "variable",
        _ when token.Groups["keyword"].Success => "keyword",
        _ when token.Groups["type"].Success => "type",
        _ when token.Groups["command"].Success => "command",
        _ when token.Groups["parameter"].Success => "parameter",
        _ => "number"
    };


    internal readonly record struct Token(int Start, int Length, string Kind);

    internal static IEnumerable<Token> Tokenize(string source, Regex lexer, int offset = 0, int depth = 0) {
        bool powershell = ReferenceEquals(lexer, PowerShell());
        bool json = ReferenceEquals(lexer, JsonTokens());
        foreach (Match token in lexer.Matches(source)) {
            if (token.Groups["identifier"].Success) {
                continue;
            }

            string kind = json ? JsonKind(source, token) : Kind(token);
            int start = offset + token.Index;
            Regex? embedded = kind switch {
                "string" when powershell && token.Groups["expandable"].Success => PowerShellExpansion(),
                "string" or "variable" when json && source[token.Index] == '"' => JsonEscape(),
                "string" when token.Groups["interpolated"].Success => CSharpExpansion(),
                _ => null
            };
            if (embedded is null || depth == 8) {
                yield return new(start, token.Length, kind);
                continue;
            }

            string value = token.Value;
            int previous = 0;
            foreach (Match inner in embedded.Matches(value)) {
                if (inner.Index > previous) {
                    yield return new(start + previous, inner.Index - previous, kind);
                }

                int innerStart = start + inner.Index;
                if (inner.Groups["expression"].Success) {
                    int opening = powershell ? 2 : 1;
                    yield return new(innerStart, opening, "keyword");
                    foreach (var nested in Tokenize(inner.Value[opening..^1], lexer, innerStart + opening, depth + 1)) {
                        yield return nested;
                    }
                    yield return new(innerStart + inner.Length - 1, 1, "keyword");
                }
                else {
                    string innerKind = inner.Groups["variable"].Success ? "variable" : "escape";
                    yield return new(innerStart, inner.Length, innerKind);
                }
                previous = inner.Index + inner.Length;
            }
            if (previous < token.Length) {
                yield return new(start + previous, token.Length - previous, kind);
            }
        }
    }

    private static string JsonKind(string source, Match token) => source[token.Index] switch {
        '"' => source.AsSpan(token.Index + token.Length).TrimStart().StartsWith(":") ? "variable" : "string",
        't' or 'f' or 'n' => "keyword",
        '{' or '}' or '[' or ']' or ':' or ',' => "punctuation",
        _ => "number"
    };

    private const string PowerShellVariable = """\$(?:\{(?:`[\s\S]|[^}])*\}|[?$^]|[\p{L}\d_]+(?::[\p{L}\d_?]+)?)""";
    private const string PowerShellExpression = """
        \$\( (?> `[\s\S] | '(?:''|[^'])*' | "(?:`[\s\S]|[^"`])*" | (?<paren>\() | (?<-paren>\)) | [^()'"`] )*
        (?(paren)(?!)) \)
        """;
    private const string CSharpExpression = """
        \{ (?> "(?:\\.|[^"\\\r\n])*" | '(?:\\.|[^'\\\r\n])*' | (?<brace>\{) | (?<-brace>\}) | [^{}'"] )*
        (?(brace)(?!)) \}
        """;

    [GeneratedRegex("""(?<escape>`[\s\S])|(?<expression>""" + PowerShellExpression + """)|(?<variable>""" + PowerShellVariable + ")",
        RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant, 100)]
    private static partial Regex PowerShellExpansion();

    [GeneratedRegex("""(?<escape>\{\{|\}\}|\\(?:u[0-9A-Fa-f]{4}|U[0-9A-Fa-f]{8}|x[0-9A-Fa-f]{1,4}|.))|(?<expression>""" + CSharpExpression + ")",
        RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant, 100)]
    private static partial Regex CSharpExpansion();

    [GeneratedRegex("""\\(?:u[0-9A-Fa-f]{4}|["\\/bfnrt])""", RegexOptions.CultureInvariant, 50)]
    private static partial Regex JsonEscape();

    [GeneratedRegex(""""""
        (?<comment> <\#[\s\S]*?(?:\#>|\z) | \#[^\r\n]* )
        | (?<escape> `[\s\S] )
        | (?<string>
            (?<expandable> @"[^\S\r\n]*\r?\n[\s\S]*?(?:^"@|\z)
                | ["\u201c-\u201e](?> `[\s\S] | ["\u201c-\u201e]{2} |
        """""" + PowerShellExpression + """"""
            | [^"`$\u201c-\u201e] | \$ )*(?:["\u201c-\u201e]|\z) )
            | @'[^\S\r\n]*\r?\n[\s\S]*?(?:^'@|\z)
            | ['\u2018-\u201b](?>['\u2018-\u201b]{2}|[^'\u2018-\u201b])*(?:['\u2018-\u201b]|\z) )
        | (?<variable>
        """""" + PowerShellVariable + """"""
        | @[\p{L}_][\p{L}\d_]* )
        | (?<type> \[[\p{L}_][\p{L}\d_.]*(?=[(\]]) )
        | (?<command> \b[A-Z][A-Z\d]*-[A-Z][A-Z\d]*(?:-[A-Z][A-Z\d]*)*\b )
        | (?<keyword> \b(?:begin|break|catch|class|continue|data|do|dynamicparam|else|elseif|end|enum|exit|filter|finally|for|foreach|function|if|in|param|process|return|switch|throw|trap|try|until|using|while|workflow)\b
            | (?<![\w-])-(?:[ci]?(?:eq|ne|lt|le|gt|ge|like|notlike|match|notmatch|replace|contains|notcontains|in|notin|split)|join|is|isnot|as|and|or|xor|not|band|bor|bxor|bnot|shl|shr|f)\b )
        | (?<parameter> (?<![\w-])-[A-Z][A-Z\d]*\b )
        | (?<number> (?<![\w.])(?:0x[0-9a-f_]+|0b[01_]+|\d[\d_]*(?:\.[\d_]+)?(?:e[+-]?[\d_]+)?)\b )
        """""", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant, 100)]
    private static partial Regex PowerShell();

    [GeneratedRegex(""""""
        (?<comment> //[^\n]* | /\*[\s\S]*?(?:\*/|\z) )
        | (?<parameter> ^[^\S\r\n]*\#[^\r\n]* )
        | (?<string>
            (?<!") \$*(?<fence>(?>"{3,}))(?!")[\s\S]*?(?:(?<!")\k<fence>(?!")|\z)
            | (?<interpolated>
                (?:\$@|@\$)"(?> "" | \{\{ | \}\} |
        """""" + CSharpExpression + """"""
                    | [^"] )*(?:"|\z)
                | \$"(?> \\[^\r\n] | \{\{ | \}\} |
        """""" + CSharpExpression + """"""
                    | [^"\\\r\n] )*(?:"|(?=\r?$)) )
            | @"(?>""|[^"])*(?:"|\z)
            | "(?:\\[^\r\n]|[^"\\\r\n])*(?:"|(?=\r?$))
            | '(?:\\[^\r\n]|[^'\\\r\n])*' )
        | (?<identifier> @\w+ )
        | (?<keyword> \b(?:abstract|as|async|await|base|bool|break|byte|case|catch|char|class|const|continue|decimal|default|delegate|do|double|else|enum|event|explicit|extern|false|file|finally|fixed|float|for|foreach|if|implicit|in|init|int|interface|internal|is|lock|long|namespace|new|null|object|out|override|params|partial|private|protected|public|readonly|record|ref|required|return|sbyte|sealed|short|sizeof|stackalloc|static|string|struct|switch|this|throw|true|try|typeof|uint|ulong|unchecked|unsafe|ushort|using|var|virtual|void|volatile|where|with|yield)\b )
        | (?<number> (?<![\w.])(?:0[xX][\da-fA-F_]+|0[bB][01_]+|(?:\d[\d_]*(?:\.[\d_]+)?|\.\d[\d_]*)(?:[eE][+-]?\d[\d_]*)?)[uUlLfFdDmM]*\b )
        """""", RegexOptions.Multiline | RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant, 100)]
    private static partial Regex CSharp();

    [GeneratedRegex("""
        "(?:[^"\\\u0000-\u001f]|\\[^\r\n])*(?:"|(?=[\r\n]|\z))|\b(?:true|false|null)\b|(?<![\w.+-])-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?(?![\w.])|[{}\[\]:,]
        """, RegexOptions.CultureInvariant, 50)]
    internal static partial Regex JsonTokens();
}
