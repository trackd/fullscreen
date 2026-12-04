using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Reflection;
using fullscreen.Charts;
using fullscreen.Files;
using XenoAtom.Ansi;
using XenoAtom.Terminal;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Hosting;
using XenoAtom.Terminal.UI.Layout;

namespace fullscreen.Tests;

[TestClass]
[DoNotParallelize]
public sealed class OptionalModuleTests {
    [TestMethod]
    [DataRow("pixels")]
    [DataRow("bytes")]
    [DataRow("invalid")]
    public void SixelDecoderReceivesOnlyValidatedBoundedSources(string failure) {
        string path = System.IO.Path.GetTempFileName();
        byte[] source = MediaRenderingTests.Png;
        if (failure == "pixels") {
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(16), 10000);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(source.AsSpan(20), 10000);
        }
        File.WriteAllBytes(path, failure == "invalid" ? "invalid"u8.ToArray() : source);
        if (failure == "bytes") {
            using var file = File.OpenWrite(path);
            file.SetLength(16 * 1024 * 1024 + 1);
        }
        using var runspace = RunspaceFactory.CreateRunspace(InitialSessionState.CreateDefault2());
        runspace.Open();
        var previousRunspace = Runspace.DefaultRunspace;
        Runspace.DefaultRunspace = runspace;
        try {
            using (var setup = PowerShell.Create(RunspaceMode.CurrentRunspace)) {
                setup.AddScript("""
                    $global:DecoderCalls = 0
                    New-Module -Name Sixel -ScriptBlock {
                        function ConvertTo-Sixel {
                            param($Path, $Stream, $Width, $Height, $Protocol, [switch]$Force)
                            $global:DecoderCalls++
                            "$([char]27)P0;1q#0~$([char]27)\"
                        }
                    } | Import-Module
                    """).Invoke();
            }
            using var image = new ImagePreview(path) { Protocol = fullscreen.Media.ImageProtocol.Sixel };
            string notice = Arrange(image);
            Assert.IsNull(image.Payload);
            Assert.Contains(failure == "bytes" ? "16 MiB" : "64 megapixels", notice);
            Assert.AreEqual(0, runspace.SessionStateProxy.GetVariable("DecoderCalls"));
        }
        finally {
            Runspace.DefaultRunspace = previousRunspace;
            File.Delete(path);
        }
    }
    [TestMethod]
    [DataRow("README.MD", null)]
    [DataRow("README.MarkDown", null)]
    [DataRow("README.txt", "MARKDOWN")]
    [DataRow("README.txt", "MD")]
    public void MarkdownPreviewIgnoresExtensionAndLanguageCase(string path, string? language) {
        var preview = SyntaxPreview.File("# Native heading", path, language);
        preview.Measure(new LayoutConstraints(0, 60, 0, 15));
        Assert.ContainsSingle(preview.EnumerateVisualsDepthFirst().OfType<fullscreen.Media.MarkdownView>());
        Assert.IsFalse(preview.EnumerateVisualsDepthFirst().OfType<TextBlock>().Any(text => text.Text?.Contains(SyntaxPreview.MissingNotice, StringComparison.Ordinal) == true));
    }
    private static string Arrange(ImagePreview preview, int width = 40, int height = 10) {
        preview.Measure(new LayoutConstraints(0, width, 0, height));
        preview.Arrange(new Rectangle(0, 0, width, height));
        return preview.EnumerateVisualsDepthFirst().OfType<TextBlock>().Single().Text ?? "";
    }
    [TestMethod]
    public async Task ImageFilesReturnMetadataWithoutReading() {
        using var fixture = new FileManagerTests.Fixture();
        fixture.File("broken.png", "not an image");
        var entry = FileReader.ReadDirectory(fixture.Root, CancellationToken.None).Entries.Single(e => e.Name == "broken.png");
        var preview = await FileReader.ReadPreviewAsync(entry, false, CancellationToken.None);
        Assert.AreEqual(PreviewKind.Image, preview.Kind);
        Assert.AreEqual("broken.png · 12 bytes", preview.Text);
    }
    [TestMethod]
    public void TextMatePreviewFallsBackToPlainText() {
        static string Text(TextMatePreview preview) {
            preview.Measure(new LayoutConstraints(0, 60, 0, 10));
            return string.Join('\n', preview.EnumerateVisualsDepthFirst().OfType<TextBlock>().Select(line => line.Text));
        }
        Assert.AreEqual(SyntaxPreview.MissingNotice + "\n\nvar a = 1;", Text(SyntaxPreview.File("var a = 1;", "a.cs")), "Without TextMate the file stays readable, with an install notice.");
        Assert.AreEqual("plain", Text(SyntaxPreview.File("plain", "LICENSE")), "Files without an extension are plain text.");
    }
    [TestMethod]
    public void NoticesExplainMissingGraphicsOrModule() {
        try {
            ImagePreview.SixelPresenter = false;
            Assert.Contains(ImagePreview.GraphicsNotice, Arrange(new("a.png", "a.png")));
            ImagePreview.SixelPresenter = true;
            var preview = new ImagePreview("a.png", "a.png");
            Assert.Contains(ImagePreview.MissingNotice, Arrange(preview), "Without a runspace the Sixel module cannot load.");
            Assert.IsNull(preview.Payload);
        }
        finally { ImagePreview.SixelPresenter = false; }
    }
    [TestMethod]
    public async Task SixelModulePayloadIsConvertedOncePresentedOnceAndErased() {
        string path = System.IO.Path.GetTempFileName();
        byte[] image = MediaRenderingTests.Png;
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(image.AsSpan(16), 800);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(image.AsSpan(20), 320);
        File.WriteAllBytes(path, image);
        using var runspace = RunspaceFactory.CreateRunspace(InitialSessionState.CreateDefault2());
        runspace.Open();
        var previousRunspace = Runspace.DefaultRunspace;
        Runspace.DefaultRunspace = runspace;
        ImagePreview.SixelPresenter = true;
        try {
            using (var setup = PowerShell.Create(RunspaceMode.CurrentRunspace)) {
                setup.AddScript("New-Module -Name Sixel -ScriptBlock { function ConvertTo-Sixel { param($Path, $Stream, $Width, $Height, $Protocol, [switch]$Force) $global:SixelCalls += \"$Width x $Height;\"; $s = [psobject]::new(\"$([char]27)P0;1q#0~$([char]27)\\\"); $s.PSObject.Properties.Add([psnoteproperty]::new(\"Height\", $Height + 1)); $s } } | Import-Module").Invoke();
            }

            var preview = new ImagePreview(path, "a.png");
            Assert.AreEqual("a.png", Arrange(preview));
            Arrange(preview);
            Assert.AreEqual("\x1bP0;1q#0~\x1b\\", preview.Payload);
            Assert.AreEqual("40 x 8;40 x 7;", runspace.SessionStateProxy.GetVariable("SixelCalls"), "A one-row overshoot is retried once to fit the 8 rows below the info line, once per size.");

            using var backend = new InMemoryTerminalBackend(new TerminalSize(80, 24));
            using var session = Terminal.Open(backend, new TerminalOptions { ImplicitStartInput = true }, force: true);
            await using var app = new TerminalApp(new TextBlock(""), session.Instance);
            var context = (TerminalGraphicsPresentContext)Activator.CreateInstance(typeof(TerminalGraphicsPresentContext), BindingFlags.Instance | BindingFlags.NonPublic,
                null, [app, session.Instance, TerminalHostKind.Fullscreen, new Rectangle(0, 0, 80, 24), 0, default(Rectangle), TerminalGraphicsTextFrameKind.None], null)!;
            var bounds = new Rectangle(0, 2, 40, 8);
            var commands = new GraphicsCommandBuffer {
                new GraphicsCommand(1, bounds, bounds, TerminalGraphicContent.FromObject(preview), ImageScaleMode.Stretch, false, 0, true, null)
            };
            using var presenter = new SixelChartPresenter(TerminalGraphicsCapabilities.None, new TerminalPixelMetrics(400, 288, 4, 12, 100, 24));
            using var output = new StringWriter();
            var writer = new AnsiWriter(output);
            Assert.IsTrue(presenter.HasPendingOutput(commands, context));
            await presenter.PresentAsync(commands, context, writer, CancellationToken.None);
            Assert.Contains(preview.Payload!, output.ToString());
            Assert.IsFalse(presenter.HasPendingOutput(commands, context), "An unchanged image is not sent again.");
            output.GetStringBuilder().Clear();
            await presenter.PresentAsync([], context, writer, CancellationToken.None);
            Assert.Contains("\x1b[40X", output.ToString(), "A removed image must erase its cells.");
        }
        finally {
            ImagePreview.SixelPresenter = false;
            Runspace.DefaultRunspace = previousRunspace;
            File.Delete(path);
        }
    }

    [TestMethod]
    public void UnsupportedDirectFormatFallsBackToSixelWithNativeSizeLimitAndOptionalUpscaling() {
        string path = System.IO.Path.GetTempFileName();
        // A GIF header with native dimensions; the mocked module owns decoding.
        File.WriteAllBytes(path, [71, 73, 70, 56, 57, 97, 160, 0, 160, 0]);
        using var runspace = RunspaceFactory.CreateRunspace(InitialSessionState.CreateDefault2());
        runspace.Open();
        var previousRunspace = Runspace.DefaultRunspace;
        Runspace.DefaultRunspace = runspace;
        ImagePreview.SixelPresenter = true;
        ImagePreview.Capabilities = new TerminalGraphicsCapabilities {
            SupportState = TerminalGraphicsSupportState.Confirmed,
            SupportedProtocols = [TerminalGraphicsProtocol.Kitty, TerminalGraphicsProtocol.Sixel]
        };
        try {
            using (var setup = PowerShell.Create(RunspaceMode.CurrentRunspace)) {
                setup.AddScript("New-Module -Name Sixel -ScriptBlock { function ConvertTo-Sixel { param($Path, $Stream, $Width, $Height, $Protocol, [switch]$Force) $global:FittedCalls += \"$Width x $Height;\"; $s = [psobject]::new(\"$([char]27)P0;1q#0~$([char]27)\\\"); $s.PSObject.Properties.Add([psnoteproperty]::new('Height', $Height)); $s } } | Import-Module").Invoke();
            }
            var preview = new ImagePreview(path);
            Arrange(preview, 100, 100);
            Assert.AreEqual(TerminalGraphicsProtocol.Sixel, preview.ActualProtocol);
            Assert.IsNotNull(preview.Payload);
            Assert.AreEqual("20 x 10;", runspace.SessionStateProxy.GetVariable("FittedCalls"));
            preview.AllowUpscale = true;
            Arrange(preview, 101, 100);
            Assert.AreEqual("20 x 10;101 x 51;", runspace.SessionStateProxy.GetVariable("FittedCalls"));
        }
        finally {
            ImagePreview.SixelPresenter = false;
            ImagePreview.Capabilities = TerminalGraphicsCapabilities.None;
            Runspace.DefaultRunspace = previousRunspace;
            File.Delete(path);
        }
    }
}
