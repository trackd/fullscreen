using System.Management.Automation.Language;

namespace fullscreen.Custom;

internal static class PowerShellEditorSyntax {
    internal static IEnumerable<CodeSyntax.Token> Tokenize(string source) {
        Parser.ParseInput(source, out var tokens, out _);
        return ReadTokens(tokens);
    }

    private static IEnumerable<CodeSyntax.Token> ReadTokens(IEnumerable<Token> tokens) {
        foreach (var token in tokens) {
            var extent = token.Extent;
            int start = extent.StartOffset;
            int end = extent.EndOffset;
            if (end <= start) {
                continue;
            }

            if (token is StringExpandableToken { NestedTokens: { Count: > 0 } nested }) {
                int previous = start;
                int expressionDepth = 0;
                foreach (var inner in nested) {
                    int innerStart = inner.Extent.StartOffset;
                    if (expressionDepth == 0 && innerStart > previous) {
                        yield return new(previous, innerStart - previous, "string");
                    }

                    foreach (var item in ReadToken(inner)) {
                        yield return item;
                    }

                    expressionDepth = inner.Kind switch {
                        TokenKind.DollarParen or TokenKind.AtParen or TokenKind.LParen => expressionDepth + 1,
                        TokenKind.RParen => Math.Max(0, expressionDepth - 1),
                        _ => expressionDepth
                    };
                    previous = Math.Max(previous, inner.Extent.EndOffset);
                }

                if (expressionDepth == 0 && end > previous) {
                    yield return new(previous, end - previous, "string");
                }
            }
            else if (Kind(token) is { } kind) {
                yield return new(start, end - start, kind);
            }
        }
    }

    private static IEnumerable<CodeSyntax.Token> ReadToken(Token token) => ReadTokens([token]);

    private static string? Kind(Token token) => token.Kind switch {
        TokenKind.Comment => "comment",
        TokenKind.StringLiteral or TokenKind.StringExpandable or TokenKind.HereStringLiteral
            or TokenKind.HereStringExpandable => "string",
        TokenKind.Variable or TokenKind.SplattedVariable => "variable",
        TokenKind.Number => "number",
        TokenKind.Parameter => "parameter",
        TokenKind.DollarParen or TokenKind.AtParen or TokenKind.LParen or TokenKind.RParen => "keyword",
        _ when (token.TokenFlags & TokenFlags.CommandName) != 0 => "command",
        _ when (token.TokenFlags & (TokenFlags.TypeName | TokenFlags.AttributeName)) != 0 => "type",
        _ when (token.TokenFlags & (TokenFlags.Keyword | TokenFlags.BinaryOperator | TokenFlags.UnaryOperator
            | TokenFlags.AssignmentOperator | TokenFlags.SpecialOperator)) != 0 => "keyword",
        _ => null
    };
}
