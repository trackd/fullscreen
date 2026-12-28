using System.Management.Automation;
using System.Management.Automation.Runspaces;

namespace fullscreen.Commands;

/// <summary>Owns a temporary WinRM session created in the caller's runspace.</summary>
internal sealed class OwnedSession : IDisposable {
    internal PSSession Session { get; }

    internal OwnedSession(string computerName, PSCredential? credential, string? configurationName) {
        using var shell = PowerShell.Create(RunspaceMode.CurrentRunspace);
        shell.AddCommand("Microsoft.PowerShell.Core\\New-PSSession")
            .AddParameters(RemoteSessionOptions.Build(computerName, credential, configurationName ?? "PowerShell.7"));
        var sessions = shell.Invoke<PSSession>();
        if (shell.HadErrors) throw shell.Streams.Error[0].Exception;
        Session = sessions.Single();
    }

    public void Dispose() {
        try {
            using var shell = PowerShell.Create(RunspaceMode.CurrentRunspace);
            shell.AddCommand("Microsoft.PowerShell.Core\\Remove-PSSession")
                .AddParameter("Session", Session).AddParameter("ErrorAction", ActionPreference.SilentlyContinue);
            shell.Invoke();
        }
        catch (PipelineStoppedException) { }
        finally { Session.Runspace.Dispose(); }
    }
}
