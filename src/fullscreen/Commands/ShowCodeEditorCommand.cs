using System.Management.Automation;
using System.Management.Automation.Runspaces;
using fullscreen.Editing;
using fullscreen.Hosting;

namespace fullscreen.Commands;

[Cmdlet(VerbsCommon.Show, "CodeEditor", HelpUri = "https://x64.se/fullscreen/cmdlets/show-codeeditor/", DefaultParameterSetName = "Text")]
[Alias("fedit")]
[OutputType(typeof(PSObject))]
public sealed class ShowCodeEditorCommand : FullscreenCommand {
    private readonly List<string> _paths = [];
    private int _records;
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Path", ValueFromPipelineByPropertyName = true)]
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "RemotePath", ValueFromPipelineByPropertyName = true)]
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "ComputerPath", ValueFromPipelineByPropertyName = true)]
    [Alias("LiteralPath", "FullName", "PSPath")] [ValidateNotNullOrEmpty] [ValidateCount(1, 16)] public string[]? Path { get; set; }
    [Parameter(Mandatory = true, ParameterSetName = "RemotePath")]
    [Parameter(Mandatory = true, ParameterSetName = "RemoteSetup")]
    [Parameter(Mandatory = true, ParameterSetName = "RemoteWorkspace")]
    [ValidateNotNull] public PSSession? Session { get; set; }
    [Parameter(Mandatory = true, ParameterSetName = "ComputerPath")]
    [Parameter(Mandatory = true, ParameterSetName = "ComputerWorkspace")]
    [ValidateNotNullOrEmpty] public string? ComputerName { get; set; }
    [Parameter(ParameterSetName = "ComputerPath")]
    [Parameter(ParameterSetName = "ComputerWorkspace")]
    [Credential] [ValidateNotNull] public PSCredential? Credential { get; set; }
    [Parameter(ParameterSetName = "ComputerPath")]
    [Parameter(ParameterSetName = "ComputerWorkspace")]
    [ValidateNotNullOrEmpty] public string? ConfigurationName { get; set; }
    [Parameter(ValueFromPipeline = true, ParameterSetName = "Text")] [AllowEmptyString] [ValidateNotNull] public string InputObject { get; set; } = "";
    [Parameter] [ArgumentCompletions("plaintext", "powershell", "csharp", "json", "yaml", "xml", "markdown", "javascript", "typescript", "python", "shellscript", "sql", "toml", "diff")]
    [ValidatePattern(@"\A[A-Za-z0-9.][A-Za-z0-9_.+#-]{0,63}\z")] public string? Language { get; set; }
    [Parameter] [ValidateRange(1, 16)] public int IndentationSize { get; set; } = 4;
    [Parameter] public SwitchParameter UseTab { get; set; }
    [Parameter] public SwitchParameter NoLineNumber { get; set; }
    [Parameter] public SwitchParameter Vim { get; set; }
    [Parameter] public System.Collections.Hashtable? KeyBindings { get; set; }
    [Parameter] [ValidateRange(1, int.MaxValue)] public int Line { get; set; } = 1;
    [Parameter] [ValidateRange(1, int.MaxValue)] public int Column { get; set; } = 1;
    [Parameter(ParameterSetName = "Text")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "RemotePath")]
    [Parameter(Mandatory = true, ParameterSetName = "RemoteWorkspace")]
    [Parameter(ParameterSetName = "ComputerPath")]
    [Parameter(ParameterSetName = "ComputerWorkspace")]
    [ValidateNotNullOrEmpty] public string? Workspace { get; set; }
    [Parameter] public SwitchParameter PassThru { get; set; }
    protected override void ProcessRecord() {
        if (ParameterSetName is "RemoteSetup" or "RemoteWorkspace" or "ComputerWorkspace") return;
        if (ParameterSetName == "Text") {
            if (++_records > 1) {
                ThrowTerminatingError(new ErrorRecord(new ArgumentException("Supply one text value; use Get-Content -Raw for a whole file."), "FullscreenMultipleEditorInputs", ErrorCategory.InvalidArgument, InputObject));
            }
            return;
        }

        foreach (string requested in Path!) {
            try {
                if (ParameterSetName is "RemotePath" or "ComputerPath") {
                    if (!_paths.Contains(requested, StringComparer.Ordinal)) {
                        if (_paths.Count == 16) throw new ArgumentException("Open at most 16 editor buffers.");
                        _paths.Add(requested);
                    }
                    continue;
                }
                string path = SessionState.Path.GetUnresolvedProviderPathFromPSPath(requested, out var provider, out _);
                if (provider.Name != "FileSystem") {
                    throw new ArgumentException("Choose literal FileSystem file paths.");
                }
                if (_paths.Contains(path, Files.FileManagerModel.PathComparer)) {
                    continue;
                }
                if (_paths.Count == 16) {
                    throw new ArgumentException("Open at most 16 editor buffers.");
                }
                _paths.Add(path);
            }
            catch (PipelineStoppedException) {
                throw;
            }
            catch (Exception error) {
                ThrowEditorError(error, requested);
            }
        }
    }
    protected override void EndProcessing() {
        PSSession? ownedSession = null;
        try {
            if (ComputerName is not null) {
                var sessions = InvokeCommand.InvokeScript(false, ScriptBlock.Create("""
                    param($Options)
                    Microsoft.PowerShell.Core\New-PSSession @Options
                    """), null, RemoteSessionOptions.Build(ComputerName, Credential, ConfigurationName ?? "PowerShell.7"));
                ownedSession = (PSSession)sessions[0].BaseObject;
            }
            if (ParameterSetName == "RemoteSetup" && Session is not null) {
                InvokeCommand.InvokeScript(false, ScriptBlock.Create("""
                    param($RemoteSession)
                    & (Get-Module -Name fullscreen) {
                        param($RemoteSession)
                        Initialize-FullscreenRemoteEditor -Session $RemoteSession
                    } $RemoteSession
                    """), null, Session);
                return;
            }
            var remoteSession = Session ?? ownedSession;
            using var remoteStore = remoteSession is null ? null : new RemoteEditorStore(remoteSession.Runspace);
            string workspace;
            if (remoteStore is not null) {
                workspace = remoteStore.ResolveWorkspaceAsync(Workspace ?? ".", PipelineStopToken).GetAwaiter().GetResult();
            }
            else {
                workspace = SessionState.Path.CurrentFileSystemLocation.Path;
                if (Workspace is not null) {
                    workspace = SessionState.Path.GetUnresolvedProviderPathFromPSPath(Workspace, out var provider, out _);
                    if (provider.Name != "FileSystem" || !Directory.Exists(workspace)) {
                        throw new ArgumentException("Choose an existing FileSystem workspace directory.");
                    }
                }
            }
            var documents = new List<EditorDocument>();
            if (ParameterSetName is "Path" or "RemotePath" or "ComputerPath") {
                foreach (string path in _paths) {
                    var document = remoteStore is null
                        ? EditorDocument.OpenAsync(path, PipelineStopToken).GetAwaiter().GetResult()
                        : EditorDocument.OpenRemoteAsync(remoteStore, remoteStore.Combine(workspace, path), PipelineStopToken).GetAwaiter().GetResult();
                    if (!documents.Any(existing => (remoteStore?.PathComparer ?? Files.FileManagerModel.PathComparer).Equals(existing.Path, document.Path))) documents.Add(document);
                }
            }
            else if (remoteStore is not null) {
                documents.Add(EditorDocument.NewRemote(remoteStore));
            }
            else {
                if (System.Text.Encoding.UTF8.GetByteCount(InputObject) > 1024 * 1024) throw new ArgumentException("Editor input is limited to 1 MiB.");
                documents.Add(new(InputObject));
            }
            var bindings = new EditorKeyBindings(KeyBindings);
            using var app = new CodeEditorApp(documents, Language, IndentationSize, UseTab.IsPresent, NoLineNumber.IsPresent, PassThru.IsPresent, Line, Column, workspace, Vim.IsPresent, bindings, remoteStore);
            if (remoteStore is null && documents.Count == 1 && SessionState.PSVariable.GetValue("fullscreenRemoteLinkTarget") is string { Length: > 0 } target) {
                app.SetRemoteLinkHint(documents[0].Path!, target);
            }
            if (remoteStore is null) app.SetCompletionCaller(Runspace.DefaultRunspace, SessionState.LanguageMode);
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
        catch (Exception error) { ThrowEditorError(error, ParameterSetName is "Path" or "RemotePath" or "ComputerPath" ? (string[])[.. _paths] : ComputerName); }
        finally {
            if (ownedSession is not null) {
                ownedSession.Runspace.Dispose();
                try {
                    InvokeCommand.InvokeScript(false, ScriptBlock.Create("param($OwnedSession) Microsoft.PowerShell.Core\\Remove-PSSession -Session $OwnedSession -ErrorAction SilentlyContinue"), null, ownedSession);
                }
                catch (PipelineStoppedException) { }
            }
        }
    }

    private void ThrowEditorError(Exception error, object? target) =>
        ThrowTerminatingError(new ErrorRecord(error, "FullscreenCodeEditorFailed", error switch {
            ArgumentException => ErrorCategory.InvalidArgument,
            DirectoryNotFoundException => ErrorCategory.ObjectNotFound,
            UnauthorizedAccessException => ErrorCategory.PermissionDenied,
            IOException => ErrorCategory.ReadError,
            _ => ErrorCategory.InvalidOperation
        }, target));
}
