using System.Management.Automation;
using fullscreen.Editing;
using fullscreen.Hosting;

namespace fullscreen.Commands;

[Cmdlet(VerbsCommon.Show, "CodeEditor", DefaultParameterSetName = "Text")]
[Alias("fedit")]
[OutputType(typeof(PSObject))]
public sealed class ShowCodeEditorCommand : FullscreenCommand {
    private int _records;
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Path")]
    [Alias("LiteralPath", "FullName")] [ValidateNotNullOrEmpty] [ValidateCount(1, 16)] public string[]? Path { get; set; }
    [Parameter(ValueFromPipeline = true, ParameterSetName = "Text")] [AllowEmptyString] [ValidateNotNull] public string InputObject { get; set; } = "";
    [Parameter] [ArgumentCompletions("plaintext", "powershell", "csharp", "json", "yaml", "xml", "markdown", "javascript", "typescript", "python", "shellscript", "sql", "toml", "diff")]
    [ValidatePattern(@"\A[A-Za-z0-9.][A-Za-z0-9_.+#-]{0,63}\z")] public string? Language { get; set; }
    [Parameter] [ValidateRange(1, 16)] public int IndentationSize { get; set; } = 4;
    [Parameter] public SwitchParameter UseTab { get; set; }
    [Parameter] public SwitchParameter NoLineNumber { get; set; }
    [Parameter] [ValidateRange(1, int.MaxValue)] public int Line { get; set; } = 1;
    [Parameter] [ValidateRange(1, int.MaxValue)] public int Column { get; set; } = 1;
    [Parameter] public SwitchParameter PassThru { get; set; }
    protected override void ProcessRecord() {
        if (++_records > 1) ThrowTerminatingError(new ErrorRecord(new ArgumentException("Supply one text value; use Get-Content -Raw for a whole file."), "FullscreenMultipleEditorInputs", ErrorCategory.InvalidArgument, InputObject));
    }
    protected override void EndProcessing() {
        try {
            var documents = new List<EditorDocument>();
            if (Path is not null) {
                var seen = new HashSet<string>(Files.FileManagerModel.PathComparer);
                foreach (string requested in Path) {
                    string path = SessionState.Path.GetUnresolvedProviderPathFromPSPath(requested, out var provider, out _);
                    if (provider.Name != "FileSystem") throw new ArgumentException("Choose literal FileSystem file paths.");
                    if (seen.Add(path)) documents.Add(EditorDocument.OpenAsync(path, PipelineStopToken).GetAwaiter().GetResult());
                }
            }
            else {
                if (System.Text.Encoding.UTF8.GetByteCount(InputObject) > 1024 * 1024) throw new ArgumentException("Editor input is limited to 1 MiB.");
                documents.Add(new(InputObject));
            }
            using var app = new CodeEditorApp(documents, SessionState.Path.CurrentFileSystemLocation.Path, Language, IndentationSize, UseTab.IsPresent, NoLineNumber.IsPresent, PassThru.IsPresent, Line, Column);
            FullscreenHost.Run(app, PipelineStopToken, ResolveTheme(), Minimal.IsPresent);
            if (PassThru.IsPresent && app.Accepted) foreach (var buffer in app.Buffers) {
                var result = new PSObject();
                result.Properties.Add(new PSNoteProperty("Path", buffer.Document.Path));
                result.Properties.Add(new PSNoteProperty("Text", buffer.Editor.Text ?? ""));
                result.Properties.Add(new PSNoteProperty("Modified", buffer.Modified));
                result.Properties.Add(new PSNoteProperty("WasSaved", buffer.WasSaved));
                result.Properties.Add(new PSNoteProperty("RecoveryPath", buffer.Document.RecoveryPath));
                WriteObject(result, false);
            }
        }
        catch (PipelineStoppedException) { throw; }
        catch (Exception error) { ThrowTerminatingError(new ErrorRecord(error, "FullscreenCodeEditorFailed", ErrorCategory.InvalidOperation, Path)); }
    }
}
