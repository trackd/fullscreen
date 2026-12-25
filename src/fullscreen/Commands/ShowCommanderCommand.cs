using System.Management.Automation;
using fullscreen.Files;
using fullscreen.Hosting;
using fullscreen.Themes;

namespace fullscreen.Commands;
/// <summary>Opens a fullscreen Midnight Commander-inspired dual-pane file manager.</summary>
[Cmdlet(VerbsCommon.Show, "Commander", HelpUri = "https://x64.se/fullscreen/cmdlets/show-commander/")]
[Alias("fmc")]
[OutputType(typeof(string))]
public sealed class ShowCommanderCommand : RemoteTuiCommand {
    /// <summary>Initial literal FileSystem directory for the left pane. Defaults to the current location.
    /// Path is an alias. Native DirectoryInfo and PathInfo values are accepted.</summary>
    [Parameter(Position = 0, ValueFromPipelineByPropertyName = true)]
    [Alias("Path", "LiteralPath", "FullName", "PSPath")]
    [ValidateNotNullOrEmpty]
    public string? LeftPath { get; set; }

    /// <summary>Initial literal FileSystem directory for the right pane. Defaults to the left directory.
    /// Native DirectoryInfo and PathInfo values are accepted.</summary>
    [Parameter(Position = 1, ValueFromPipelineByPropertyName = true)]
    [ValidateNotNullOrEmpty]
    public string? RightPath { get; set; }

    /// <summary>Initially show dotfiles and hidden entries. The period key toggles this in the
    /// TUI.</summary>
    [Parameter]
    public SwitchParameter ShowHidden { get; set; }

    /// <summary>After closing, emit marked literal paths or the current selected path as strings.</summary>
    [Parameter]
    public SwitchParameter PassThru { get; set; }

    /// <summary>After closing, change the caller location to the currently displayed directory. Omitted by
    /// default.</summary>
    [Parameter]
    public SwitchParameter SetLocation { get; set; }

    private int _records;

    /// <inheritdoc/>
    protected override void ProcessRecord() {
        if (++_records > 1) {
            ThrowTerminatingError(new ErrorRecord(new ArgumentException("Supply one pair of directories."),
                "FullscreenCommanderMultiplePaths", ErrorCategory.InvalidArgument, LeftPath));
        }
    }

    /// <inheritdoc/>
    protected override void EndProcessing() {
        try {
            if (RunOnTarget()) return;
            string left = ResolveDirectory(LeftPath ?? SessionState.Path.CurrentFileSystemLocation.Path);
            string right = ResolveDirectory(RightPath ?? left);
            if (IsRemoteHost) {
                var options = RemoteOptions();
                options["Classic"] = !MyInvocation.BoundParameters.ContainsKey(nameof(Theme));
                var selection = RemoteFileSystem.Open(new(left, right, false, ShowHidden.IsPresent,
                    FileSort.Name, false, false), options, Events, PipelineStopToken);
                if (SetLocation.IsPresent && selection.Directory.Length > 0) SessionState.Path.SetLocation(selection.Directory);
                if (PassThru.IsPresent) WriteObject(selection.Paths, true);
                return;
            }
            using var app = new CommanderApp(left, right, ShowHidden.IsPresent);
            var theme = MyInvocation.BoundParameters.ContainsKey(nameof(Theme)) ? ResolveTheme() : CommanderSurface.ClassicTheme;
            FullscreenHost.Run(app, PipelineStopToken, theme, Minimal.IsPresent);
            if (PipelineStopToken.IsCancellationRequested) {
                return;
            }

            if (SetLocation.IsPresent && app.CurrentPath.Length != 0) {
                SessionState.Path.SetLocation(app.CurrentPath);
            }

            if (PassThru.IsPresent) {
                foreach (string path in app.ChosenPaths) {
                    WriteObject(path);
                }
            }
        }
        catch (PipelineStoppedException) {
            throw;
        }
        catch (Exception error) {
            ThrowTerminatingError(new ErrorRecord(error, "FullscreenCommanderFailed", ErrorCategory.ResourceUnavailable, LeftPath));
        }
    }

    private string ResolveDirectory(string path) {
        string resolved = SessionState.Path.GetUnresolvedProviderPathFromPSPath(path, out var provider, out _);
        if (provider.Name != "FileSystem" || !Directory.Exists(resolved)) {
            throw new ArgumentException("Choose an existing FileSystem directory.");
        }

        return resolved;
    }
}
