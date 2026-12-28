using System.Management.Automation;
using System.Management.Automation.Remoting;
using System.Management.Automation.Runspaces;
using fullscreen.Hosting;
using System.Collections;
using fullscreen.Themes;

namespace fullscreen.Commands;
/// <summary>Provides theme resolution and shared parameters for fullscreen cmdlets.</summary>
public abstract class FullscreenCommand : PSCmdlet {
    /// <summary>Gets or sets the palette used by the application.</summary>
    [Parameter]
    [ThemeInputTransformation]
    [ValidateNotNull]
    [ValidateTheme]
    [ArgumentCompleter(typeof(ThemeArgumentCompleter))]
    public object Theme { get; set; } = "Default";

    /// <summary>Gets or sets whether reduced-chrome layout is enabled.</summary>
    [Parameter]
    public SwitchParameter Minimal { get; set; }

    internal bool IsRemoteHost => SessionState.PSVariable.GetValue("PSSenderInfo") is PSSenderInfo;
    internal Hashtable RemoteOptions() => new() { ["Theme"] = Theme, ["Minimal"] = Minimal.IsPresent };

    private (PSSession? Session, string? ComputerName, PSCredential? Credential, string? ConfigurationName, string? Workspace)? _target;

    internal void CheckPipelineTarget(PSSession? session, string? computerName, PSCredential? credential,
        string? configurationName, string? workspace = null) {
        var target = (session, computerName, credential, configurationName, workspace);
        if (_target.HasValue && _target.Value != target) {
            ThrowTerminatingError(new ErrorRecord(new ArgumentException("Supply one target and workspace per invocation."),
                "FullscreenMultipleTargets", ErrorCategory.InvalidArgument, computerName ?? (object?)session));
        }
        _target = target;
    }

    internal bool RunOnTarget(PSSession? session, string? computerName, PSCredential? credential,
        string? configurationName, params (string Name, object? Value)[] input) {
        if (computerName is null && (credential is not null || configurationName is not null)) {
            throw new ArgumentException("Credential and ConfigurationName require ComputerName.");
        }
        if (session is null && computerName is null) return false;
        if (session is not null && computerName is not null) {
            throw new ArgumentException("Specify either Session or ComputerName.");
        }
        if (IsRemoteHost) throw new ArgumentException("Specify the target from the local prompt.");

        using var owned = computerName is null ? null : new OwnedSession(computerName, credential, configurationName);
        var runspace = (session ?? owned!.Session).Runspace;
        using var connection = RemoteSessionBridge.Connect(runspace, PipelineStopToken);
        using var pipeline = runspace.CreatePipeline();
        var command = new Command("fullscreen\\" + MyInvocation.MyCommand.Name);
        var parameters = new Hashtable(MyInvocation.BoundParameters, StringComparer.OrdinalIgnoreCase);
        foreach (string name in new[] { "Session", "ComputerName", "Credential", "ConfigurationName" }) {
            parameters.Remove(name);
        }
        foreach (var (name, value) in input) {
            if (value is not null) parameters[name] = value;
        }
        parameters["ErrorAction"] = ActionPreference.Stop;
        foreach (DictionaryEntry parameter in parameters) {
            command.Parameters.Add((string)parameter.Key, parameter.Value);
        }
        pipeline.Commands.Add(command);
        using var registration = PipelineStopToken.Register(pipeline.StopAsync);
        var output = pipeline.Invoke();
        PipelineStopToken.ThrowIfCancellationRequested();
        if (pipeline.HadErrors) throw new InvalidOperationException(pipeline.Error.Read()?.ToString());
        foreach (var item in output) WriteObject(item, false);
        return true;
    }

    /// <summary>Resolves the cmdlet&apos;s named or custom theme.</summary>
    /// <returns>The palette used to render the application.</returns>
    protected ThemePalette ResolveTheme() {
        object value = Theme is PSObject wrapped ? wrapped.BaseObject : Theme;
        return value switch {
            string name => ThemeCatalog.Load(name),
            IDictionary colors => ThemeCatalog.FromDictionary(colors),
            _ => throw new ArgumentException("Theme must be a built-in name or a hashtable of palette colors.")
        };
    }
}
