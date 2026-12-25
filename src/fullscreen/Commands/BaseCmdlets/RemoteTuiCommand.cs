using System.Management.Automation;
using System.Management.Automation.Runspaces;

namespace fullscreen.Commands;

/// <summary>Connection options for commands that can render a remote TUI locally.</summary>
public abstract class RemoteTuiCommand : FullscreenCommand {
    /// <summary>An open caller-owned PowerShell session.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    [ValidateNotNull]
    public PSSession? Session { get; set; }

    /// <summary>WinRM target for a temporary session.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    [ValidateNotNullOrEmpty]
    public string? ComputerName { get; set; }

    /// <summary>Optional credential for ComputerName.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    [Credential]
    [ValidateNotNull]
    public PSCredential? Credential { get; set; }

    /// <summary>WinRM endpoint for ComputerName. Defaults to PowerShell.7.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    [ValidateNotNullOrEmpty]
    public string? ConfigurationName { get; set; }

    internal bool RunOnTarget(params (string Name, object? Value)[] input) =>
        RunOnTarget(Session, ComputerName, Credential, ConfigurationName, input);
}
