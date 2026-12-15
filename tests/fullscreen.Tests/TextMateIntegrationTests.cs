using System.Collections;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using fullscreen.Custom;
using fullscreen.Files;
using fullscreen.Editing;
using fullscreen.Media;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Rendering;

namespace fullscreen.Tests;

[TestClass]
[DoNotParallelize]
public sealed class TextMateIntegrationTests {
    private sealed class ModuleFixture : IDisposable {
        private readonly string _directory = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        private readonly Runspace? _previous = Runspace.DefaultRunspace;
        internal readonly Runspace Runspace = CreateFixtureRunspace();
        internal readonly TextBlock Native = new("Native TextMate output");
        private static Runspace CreateFixtureRunspace() {
            var state = InitialSessionState.CreateDefault2();
            // This runspace loads only our generated fixture module. Avoid inheriting
            // the runner's script policy without changing process or machine policy.
            state.AuthorizationManager = new AuthorizationManager("fullscreen.TextMateFixture");
            return RunspaceFactory.CreateRunspace(state);
        }
        internal ModuleFixture(string version) {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(System.IO.Path.Combine(_directory, "TextMate.psd1"), $"@{{ RootModule = 'TextMate.psm1'\n ModuleVersion = '{version}'\n FunctionsToExport = @('Test-TextMate','Format-TextMate') }}");
            File.WriteAllText(System.IO.Path.Combine(_directory, "TextMate.psm1"), """
                function Test-TextMate {
                    param($File, $Extension, $Language)
                    $global:GrammarSupported
                }
                function Format-TextMate {
                    [CmdletBinding()]
                    param(
                        [Parameter(ValueFromPipeline)]$InputObject,
                        $Language,
                        $OutputFormat
                    )
                    process {
                        $global:FormatCalls++
                        $global:SelectedOutputFormat = $OutputFormat
                        $global:LastInput = $InputObject
                        if ($OutputFormat -eq 'Fullscreen') {
                            $global:NativeResult
                        }
                        elseif ($OutputFormat -eq 'Native') {
                            $global:EditorDocumentResult
                        }
                        else {
                            $global:SpectreResult
                        }
                    }
                }
                Export-ModuleMember -Function Test-TextMate, Format-TextMate
                """);
            Runspace.Open();
            Runspace.DefaultRunspace = Runspace;
            Runspace.SessionStateProxy.SetVariable("NativeResult", Native);
            Runspace.SessionStateProxy.SetVariable("SpectreResult", new Spectre.Console.Markup("[red]Legacy TextMate output[/]"));
            Runspace.SessionStateProxy.SetVariable("GrammarSupported", true);
            Runspace.SessionStateProxy.SetVariable("FormatCalls", 0);
            using var setup = PowerShell.Create(RunspaceMode.CurrentRunspace);
            setup.AddCommand("Import-Module").AddParameter("Name", System.IO.Path.Combine(_directory, "TextMate.psd1")).AddParameter("ErrorAction", ActionPreference.Stop).Invoke();
            Assert.IsFalse(setup.HadErrors);
        }
        public void Dispose() {
            Runspace.DefaultRunspace = _previous;
            Runspace.Dispose();
            Directory.Delete(_directory, recursive: true);
        }
    }

    public sealed class EditorPreviewDocument(string text) {
        public string Text { get; } = text;
        public ReadOnlyMemory<int> Ranges { get; } = ReadOnlyMemory<int>.Empty;
        public int ConversionCount { get; private set; }

        public Visual ToFullscreen() {
            ConversionCount++;
            return new TextBlock("Converted preview " + Text);
        }
    }

    [TestMethod]
    public void EditorPreviewReusesTheHighlightedDocumentUntilSourceChanges() {
        using var module = new ModuleFixture("0.4.1");
        var first = new EditorPreviewDocument("first");
        module.Runspace.SessionStateProxy.SetVariable("EditorDocumentResult", first);
        using var app = new CodeEditorApp([new("first", "example.rs")], Environment.CurrentDirectory);
        app.Active.UpdateHighlighting(0);
        app.Active.UpdateHighlighting(300);
        Assert.AreEqual(1, module.Runspace.SessionStateProxy.GetVariable("FormatCalls"));
        Assert.AreEqual(0, first.ConversionCount);

        app.TogglePreview();
        var output = string.Join('\n', VisualSnapshotRenderer.Render(app.Root, 100, 25).ToMarkupLines());
        Assert.Contains("Converted preview first", output);
        app.TogglePreview();
        app.TogglePreview();
        VisualSnapshotRenderer.Render(app.Root, 85, 25);
        Assert.AreEqual(1, first.ConversionCount);
        Assert.AreEqual(1, module.Runspace.SessionStateProxy.GetVariable("FormatCalls"));

        var next = new EditorPreviewDocument("next");
        module.Runspace.SessionStateProxy.SetVariable("EditorDocumentResult", next);
        app.Active.Editor.TextDocument.Replace(0, first.Text.Length, "next");
        app.Active.UpdateHighlighting(400);
        app.Active.UpdateHighlighting(699);
        Assert.AreEqual(1, module.Runspace.SessionStateProxy.GetVariable("FormatCalls"));
        app.Active.UpdateHighlighting(700);
        Assert.AreEqual(2, module.Runspace.SessionStateProxy.GetVariable("FormatCalls"));
        Assert.AreEqual("next", PSObject.AsPSObject(module.Runspace.SessionStateProxy.GetVariable("LastInput")).BaseObject);
        Assert.AreSame(next, app.Active.HighlightedDocument?.BaseObject);
        app.TogglePreview();
        app.TogglePreview();
        output = string.Join('\n', VisualSnapshotRenderer.Render(app.Root, 100, 25).ToMarkupLines());
        Assert.Contains("Converted preview next", output);
        Assert.AreEqual(1, next.ConversionCount);
        Assert.AreEqual(2, module.Runspace.SessionStateProxy.GetVariable("FormatCalls"));
    }

    [TestMethod]
    [DataRow("TextMate", "0.3.9", false)]
    [DataRow("Code", "0.3.9", false)]
    [DataRow("TextMate", "0.4.0", true)]
    [DataRow("Code", "0.4.0", true)]
    [DataRow("TextMate", "0.5.0", true)]
    public void ControlChoosesVersionedBackendAndRetainsItAcrossReflow(string type, string version, bool native) {
        using var module = new ModuleFixture(version);
        using var app = new CustomTuiApp(new TuiDocument { Title = "", Root = new() { Id = "code", Type = type, Language = "powershell", Bind = "source" } },
            new Hashtable { ["source"] = "Get-Process" });
        var view = Assert.IsInstanceOfType<TextMatePreview>(app.Controls["code"]);
        string rendered = string.Join('\n', VisualSnapshotRenderer.Render(app.Root, 70, 20).ToMarkupLines());
        Assert.Contains(native ? "Native TextMate output" : "Legacy TextMate output", rendered);
        Assert.AreEqual("Get-Process", PSObject.AsPSObject(module.Runspace.SessionStateProxy.GetVariable("LastInput")).BaseObject);
        Assert.AreEqual(native ? "Fullscreen" : null, module.Runspace.SessionStateProxy.GetVariable("SelectedOutputFormat"));
        Assert.AreEqual(native, view.EnumerateVisualsDepthFirst().Any(child => ReferenceEquals(child, module.Native)));
        Assert.AreEqual(!native, view.EnumerateVisualsDepthFirst().Any(child => child is SpectreView));
        VisualSnapshotRenderer.Render(app.Root, 35, 20);
        Assert.AreEqual(1, module.Runspace.SessionStateProxy.GetVariable("FormatCalls"));
        app.State["source"] = "Get-Service";
        app.Tick();
        VisualSnapshotRenderer.Render(app.Root, 70, 20);
        Assert.AreEqual(2, module.Runspace.SessionStateProxy.GetVariable("FormatCalls"));
        Assert.AreEqual("Get-Service", PSObject.AsPSObject(module.Runspace.SessionStateProxy.GetVariable("LastInput")).BaseObject);
    }

    [TestMethod]
    [DataRow("Code")]
    [DataRow("TextMate")]
    public void DefaultMarkdownStillWorksWithoutTextMateAndAliasRoundTrips(string type) {
        var previous = Runspace.DefaultRunspace;
        Runspace.DefaultRunspace = null;
        try {
            var definition = new TuiDocument { Root = new() { Id = "document", Type = type, Text = "# Built-in fallback" } };
            using var app = new CustomTuiApp(TuiDocument.FromJson(definition.ToJson()));
            VisualSnapshotRenderer.Render(app.Root, 60, 20);
            Assert.ContainsSingle(app.Root.EnumerateVisualsDepthFirst().OfType<MarkdownView>());
            Assert.AreEqual(type, definition.Root.Type);
            CollectionAssert.AreEquivalent(TuiControlCatalog.Describe("Code").Properties, TuiControlCatalog.Describe("TextMate").Properties);
        }
        finally {
            Runspace.DefaultRunspace = previous;
        }
    }

    [TestMethod]
    public void NativeTypeMismatchAndUnsupportedGrammarRemainReadable() {
        using var module = new ModuleFixture("0.4.0");
        module.Runspace.SessionStateProxy.SetVariable("NativeResult", new object());
        var view = new TextMatePreview("Get-Process", "powershell", forced: true);
        string output = string.Join('\n', VisualSnapshotRenderer.Render(view, 100, 30).ToMarkupLines());
        Assert.Contains("compatible XenoAtom visual", output);
        Assert.Contains("Get-Process", output);
        module.Runspace.SessionStateProxy.SetVariable("GrammarSupported", false);
        var unknown = new TextMatePreview("source preserved", "unknown", forced: true);
        output = string.Join('\n', VisualSnapshotRenderer.Render(unknown, 100, 30).ToMarkupLines());
        Assert.Contains("no grammar", output);
        Assert.Contains("source preserved", output);
    }

    [TestMethod]
    public void SpectreControlRemainsIndependentOfTextMateVersion() {
        using var module = new ModuleFixture("0.4.0");
        var value = new Spectre.Console.Markup("[blue]Direct Spectre[/]");
        using var app = new CustomTuiApp(new TuiDocument { Root = new() { Id = "spectre", Type = "Spectre", Bind = "content" } }, new Hashtable { ["content"] = value });
        string output = string.Join('\n', VisualSnapshotRenderer.Render(app.Root, 60, 20).ToMarkupLines());
        Assert.Contains("Direct Spectre", output);
        Assert.IsInstanceOfType<SpectreView>(app.Controls["spectre"]);
        Assert.AreEqual(0, module.Runspace.SessionStateProxy.GetVariable("FormatCalls"));
    }
}
