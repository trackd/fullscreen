using System.Text.Json;
using fullscreen.Custom;
using Fullscreen.Designer.Web;

namespace fullscreen.Tests;

[TestClass]
public sealed class BrowserLayoutImportTests {
    [TestMethod]
    public void ReadsAllExportedLayoutFormats() {
        var document = TuiDocument.Starter();
        document.Title = "Sam’s 'workbench'";
        document.State["nested"] = JsonSerializer.SerializeToElement(new[] { new[] { 1, 2 }, [3] });
        string expected = document.ToJson();

        Assert.AreEqual(expected, LayoutImport.Read(expected).ToJson());
        Assert.AreEqual(expected, LayoutImport.Read(TuiDataFile.Generate(document), fileName: "tool.tui.psd1").ToJson());
        Assert.AreEqual(expected, LayoutImport.Read(TuiScriptExporter.Generate(document), fileName: "tool.ps1").ToJson());

        const string sibling = "Sam's layout.tui.psd1";
        string linked = TuiScriptExporter.Generate(document, sibling);
        Assert.ThrowsExactly<ArgumentException>(() => LayoutImport.Read(linked, fileName: "tool.ps1"));
        Assert.AreEqual(expected, LayoutImport.Read(linked, new Dictionary<string, string> {
            [sibling] = TuiDataFile.Generate(document)
        }, "tool.ps1").ToJson());
    }

    [TestMethod]
    public void ReadsHandwrittenLiteralDataAndRejectsExecutableExpressions() {
        var layout = LayoutImport.Read("""
            # Comment before the layout
            @{
                Title = "Contact details"; State = @{
                    values = @(1, 2, 3)
                    literal = @'
            First line
            $literal
            '@
                }
                Root = @{ Id = 'root'; Type = 'Select'; Items = 'First', 'Second' }
            }
            """);
        CollectionAssert.AreEqual(new[] { "First", "Second" }, layout.Root.Items);
        Assert.AreEqual(3, layout.State["values"].GetArrayLength());
        Assert.AreEqual("First line\n$literal", layout.State["literal"].GetString()!.ReplaceLineEndings("\n"));

        Assert.ThrowsExactly<ArgumentException>(() => LayoutImport.Read("@{ Title = (Get-Date) }"));
        Assert.ThrowsExactly<ArgumentException>(() => LayoutImport.Read("@{ Title = \"$env:USERNAME\" }"));
        Assert.ThrowsExactly<ArgumentException>(() => LayoutImport.Read("@{ Title = 'literal' }; Get-Date"));
        string script = TuiScriptExporter.Generate(TuiDocument.Starter());
        Assert.ThrowsExactly<ArgumentException>(() => LayoutImport.Read(script.Replace("'Version' = 1", "'Version' = (Get-Date)", StringComparison.Ordinal), fileName: "tool.ps1"));
    }
}
