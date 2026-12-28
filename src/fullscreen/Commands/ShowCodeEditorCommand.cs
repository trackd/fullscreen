using System.Collections;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using fullscreen.Editing;
using fullscreen.Hosting;

namespace fullscreen.Commands;

[Cmdlet(VerbsCommon.Show, "CodeEditor", HelpUri = "https://x64.se/fullscreen/cmdlets/show-codeeditor/", DefaultParameterSetName = "Text")]
[Alias("fedit")]
[OutputType(typeof(PSObject))]
public sealed class ShowCodeEditorCommand : FullscreenCommand, IDynamicParameters {
    private RuntimeDefinedParameter? _remoteRequest;

    object? IDynamicParameters.GetDynamicParameters() {
        if (!IsRemoteHost) return null;
        _remoteRequest = new RuntimeDefinedParameter("RemoteRequest", typeof(Hashtable), [
            new ParameterAttribute { ParameterSetName = "RemoteRequest", Mandatory = true, DontShow = true }
        ]);
        return new RuntimeDefinedParameterDictionary { ["RemoteRequest"] = _remoteRequest };
    }
    private readonly List<string> _paths = [];
    private int _records;
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Path", ValueFromPipelineByPropertyName = true)]
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "RemotePath", ValueFromPipelineByPropertyName = true)]
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "ComputerPath", ValueFromPipelineByPropertyName = true)]
    [Alias("LiteralPath", "FullName", "PSPath")] [ValidateNotNullOrEmpty] [ValidateCount(1, 16)] public string[]? Path { get; set; }
    [Parameter(Mandatory = true, ParameterSetName = "RemotePath", ValueFromPipelineByPropertyName = true)]
    [Parameter(Mandatory = true, ParameterSetName = "RemoteSetup", ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [Parameter(Mandatory = true, ParameterSetName = "RemoteWorkspace", ValueFromPipelineByPropertyName = true)]
    [ValidateNotNull] public PSSession? Session { get; set; }
    [Parameter(Mandatory = true, ParameterSetName = "ComputerPath", ValueFromPipelineByPropertyName = true)]
    [Parameter(Mandatory = true, ParameterSetName = "ComputerWorkspace", ValueFromPipelineByPropertyName = true)]
    [ValidateNotNullOrEmpty] public string? ComputerName { get; set; }
    [Parameter(ParameterSetName = "ComputerPath", ValueFromPipelineByPropertyName = true)]
    [Parameter(ParameterSetName = "ComputerWorkspace", ValueFromPipelineByPropertyName = true)]
    [Credential] [ValidateNotNull] public PSCredential? Credential { get; set; }
    [Parameter(ParameterSetName = "ComputerPath", ValueFromPipelineByPropertyName = true)]
    [Parameter(ParameterSetName = "ComputerWorkspace", ValueFromPipelineByPropertyName = true)]
    [ValidateNotNullOrEmpty] public string? ConfigurationName { get; set; }
    [Parameter(ValueFromPipeline = true, ParameterSetName = "Text")] [AllowEmptyString] [ValidateNotNull] public string InputObject { get; set; } = "";
    [Parameter] [ArgumentCompletions("plaintext", "powershell", "csharp", "json", "yaml", "xml", "markdown", "javascript", "typescript", "python", "shellscript", "sql", "toml", "diff")]
    [ValidateEditorLanguage]
    public string? Language { get; set; }
    [Parameter] [ValidateRange(1, 16)] public int IndentationSize { get; set; } = 4;
    [Parameter] public SwitchParameter UseTab { get; set; }
    [Parameter] public SwitchParameter NoLineNumber { get; set; }
    [Parameter] public SwitchParameter Vim { get; set; }
    [Parameter] public System.Collections.Hashtable? KeyBindings { get; set; }
    [Parameter] [ValidateRange(1, int.MaxValue)] public int Line { get; set; } = 1;
    [Parameter] [ValidateRange(1, int.MaxValue)] public int Column { get; set; } = 1;
    [Parameter(ParameterSetName = "Text")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "RemotePath", ValueFromPipelineByPropertyName = true)]
    [Parameter(Mandatory = true, ParameterSetName = "RemoteWorkspace", ValueFromPipelineByPropertyName = true)]
    [Parameter(ParameterSetName = "ComputerPath", ValueFromPipelineByPropertyName = true)]
    [Parameter(ParameterSetName = "ComputerWorkspace", ValueFromPipelineByPropertyName = true)]
    [ValidateNotNullOrEmpty] public string? Workspace { get; set; }
    [Parameter] public SwitchParameter PassThru { get; set; }
    protected override void ProcessRecord() {
        CheckPipelineTarget(Session, ComputerName, Credential, ConfigurationName, Workspace);
        if (ParameterSetName is "RemoteRequest" or "RemoteSetup" or "RemoteWorkspace" or "ComputerWorkspace") return;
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
        OwnedSession? ownedSession = null;
        try {
            if (ParameterSetName == "RemoteRequest" && _remoteRequest?.Value is Hashtable request) {
                var result = RemoteSessionBridge.Handle(request, SessionState, Events, PipelineStopToken);
                if (result is not null) WriteObject(result);
                return;
            }
            if (IsRemoteHost) {
                bool openWorkspace = ParameterSetName == "Text" && !MyInvocation.BoundParameters.ContainsKey(nameof(InputObject));
                if (!openWorkspace && (ParameterSetName != "Path" || _paths.Count != 1)) {
                    throw new ArgumentException("Inside a remote session, use fedit with no arguments or one file or directory path.");
                }
                var settings = new RemoteEditorEndpoint.Settings(Language, IndentationSize, UseTab.IsPresent,
                    NoLineNumber.IsPresent, PassThru.IsPresent, Line, Column, Vim.IsPresent, Workspace);
                string? path = openWorkspace ? null : _paths[0];
                foreach (var edited in RemoteEditorEndpoint.Edit(path, settings, KeyBindings, RemoteOptions(), Events, PipelineStopToken)) {
                    WriteObject(edited.ToPowerShell(), false);
                }
                return;
            }
            if (ComputerName is not null) {
                ownedSession = new OwnedSession(ComputerName, Credential, ConfigurationName);
            }
            if (ParameterSetName == "RemoteSetup" && Session is not null) {
                RemoteSessionBridge.Connect(Session.Runspace, PipelineStopToken);
                return;
            }
            var remoteSession = Session ?? ownedSession?.Session;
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
            if (_paths.Count == 1 && remoteStore is not null) {
                string path = remoteStore.Combine(workspace, _paths[0]);
                var (directory, file) = remoteStore.OpenPathAsync(path, PipelineStopToken).GetAwaiter().GetResult();
                if (directory is not null) workspace = directory;
                else documents.Add(EditorDocument.FromRemoteSnapshot(remoteStore, file!));
            }
            else if (_paths.Count == 1 && Directory.Exists(_paths[0])) {
                workspace = _paths[0];
            }
            else if (ParameterSetName is "Path" or "RemotePath" or "ComputerPath") {
                foreach (string path in _paths) {
                    var document = remoteStore is null
                        ? EditorDocument.OpenAsync(path, PipelineStopToken).GetAwaiter().GetResult()
                        : EditorDocument.OpenRemoteAsync(remoteStore, remoteStore.Combine(workspace, path), PipelineStopToken).GetAwaiter().GetResult();
                    if (!documents.Any(existing => (remoteStore?.PathComparer ?? Files.FileManagerModel.PathComparer).Equals(existing.Path, document.Path))) documents.Add(document);
                }
            }
            else if (remoteStore is null) {
                if (System.Text.Encoding.UTF8.GetByteCount(InputObject) > 1024 * 1024) throw new ArgumentException("Editor input is limited to 1 MiB.");
                documents.Add(new(InputObject));
            }
            var bindings = new EditorKeyBindings(KeyBindings);
            using var app = new CodeEditorApp(documents, Language, IndentationSize, UseTab.IsPresent, NoLineNumber.IsPresent, PassThru.IsPresent, Line, Column, workspace, Vim.IsPresent, bindings, remoteStore);
            if (remoteStore is null) app.SetCompletionCaller(Runspace.DefaultRunspace, SessionState.LanguageMode);
            FullscreenHost.Run(app, PipelineStopToken, ResolveTheme(), Minimal.IsPresent);
            if (PassThru.IsPresent && app.Accepted) foreach (var buffer in app.Buffers) {
                WriteObject(RemoteEditorEndpoint.BufferResult.From(buffer).ToPowerShell(), false);
            }
        }
        catch (PipelineStoppedException) { throw; }
        catch (Exception error) { ThrowEditorError(error, ParameterSetName is "Path" or "RemotePath" or "ComputerPath" ? (string[])[.. _paths] : ComputerName); }
        finally {
            ownedSession?.Dispose();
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
