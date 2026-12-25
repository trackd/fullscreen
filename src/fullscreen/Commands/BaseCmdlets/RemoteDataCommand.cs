using System.Management.Automation;
using System.Management.Automation.Runspaces;

namespace fullscreen.Commands;

/// <summary>Explicit target options for commands that accept arbitrary data rows.</summary>
public abstract class RemoteDataCommand : FullscreenCommand {
    /// <summary>An open caller-owned PowerShell session.</summary>
    [Parameter]
    [ValidateNotNull]
    public PSSession? Session { get; set; }

    /// <summary>WinRM target for a temporary session.</summary>
    [Parameter]
    [ValidateNotNullOrEmpty]
    public string? ComputerName { get; set; }

    /// <summary>Optional credential for ComputerName.</summary>
    [Parameter]
    [Credential]
    [ValidateNotNull]
    public PSCredential? Credential { get; set; }

    /// <summary>WinRM endpoint for ComputerName. Defaults to PowerShell.7.</summary>
    [Parameter]
    [ValidateNotNullOrEmpty]
    public string? ConfigurationName { get; set; }

    internal bool RunOnTarget(params (string Name, object Value)[] input) =>
        RunOnTarget(Session, ComputerName, Credential, ConfigurationName, input);
}
