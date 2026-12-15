using fullscreen.Custom;

namespace fullscreen.Tests;

[TestClass]
public sealed class CodeSyntaxTests {
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void PowerShellHighlightsCommandsAndTheCodeInExpandableStrings(bool native) {
        const string source = """
            $items | ForEach-Object -Parallel {
                "Finished item $_ $(Get-Thing ($_.Name) 'quoted')"
                'Literal $notExpanded'
                "Escaped `$notExpanded and $env:PATH"
            }
            """;
        var tokens = native ? PowerShellEditorSyntax.Tokenize(source) : CodeSyntax.Tokenize(source, CodeSyntax.ForLanguage("powershell")!);
        var parts = tokens.Select(token => (Text: source.Substring(token.Start, token.Length), token.Kind)).ToArray();
        Assert.Contains(("ForEach-Object", "command"), parts);
        Assert.Contains(("-Parallel", "parameter"), parts);
        Assert.Contains(("$_", "variable"), parts);
        Assert.Contains(("Get-Thing", "command"), parts);
        Assert.Contains(("'quoted'", "string"), parts);
        Assert.Contains(("$env:PATH", "variable"), parts);
        Assert.DoesNotContain(("$notExpanded", "variable"), parts);
        Assert.DoesNotContain(("ForEach", "keyword"), parts);
    }

    [TestMethod]
    public void CSharpHighlightsCodeInsideInterpolationAndKeepsRawQuotesTogether() {
        const string source = """""
            #:package Test@1.2.3
            var value = $"Sum: {Math.Round(.5)}!";
            var raw = """"literal """ content"""";
            var bits = 0b1010_0001u;
            """"";
        var parts = Parts(source, "csharp");
        Assert.Contains(("#:package Test@1.2.3", "parameter"), parts);
        Assert.Contains((".5", "number"), parts);
        Assert.Contains(("0b1010_0001u", "number"), parts);
        Assert.Contains(("\"\"\"\"literal \"\"\" content\"\"\"\"", "string"), parts);
        Assert.Contains(("var", "keyword"), parts);
    }

    [TestMethod]
    public void JsonSeparatesPropertyNamesEscapesAndNumbers() {
        const string source = """{"name":"a\u0020b","count":-1.25e+2,"ok":true,"invalid":012}""";
        var parts = Parts(source, "json");
        Assert.Contains(("\"name\"", "variable"), parts);
        Assert.Contains(("\\u0020", "escape"), parts);
        Assert.Contains(("-1.25e+2", "number"), parts);
        Assert.Contains(("true", "keyword"), parts);
        Assert.DoesNotContain(("012", "number"), parts);
    }

    private static (string Text, string Kind)[] Parts(string source, string language) =>
        CodeSyntax.Tokenize(source, CodeSyntax.ForLanguage(language)!)
            .Select(token => (source.Substring(token.Start, token.Length), token.Kind)).ToArray();
}
