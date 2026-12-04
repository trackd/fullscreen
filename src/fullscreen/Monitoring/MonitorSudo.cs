using System.Security;
using System.Management.Automation;

namespace fullscreen.Monitoring;

/// <summary>Optional authentication capability for a monitor source.</summary>
public interface IMonitorSudoSource {
    /// <summary>Gets the reason privileged reads are requested on this source.</summary>
    string SudoReason { get; }
    /// <summary>Checks whether sudo requested authentication on the target.</summary>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Whether a password is needed.</returns>
    bool NeedsSudoAuthentication(CancellationToken token);
    /// <summary>Authenticates on the target without elevating monitor actions.</summary>
    /// <param name="password">The password, owned by the caller.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Whether sudo accepted authentication.</returns>
    bool AuthenticateSudo(SecureString password, CancellationToken token);
}

internal enum SudoPreparation { NotNeeded, Authenticated, Failed }
internal static class MonitorSudo {
    internal static SecureString? ResolvePassword(bool enabled, SecureString? password, PSCredential? credential) =>
        !enabled ? null : password is { Length: > 0 } ? password : credential?.Password;

    // Called on the pipeline thread before the TUI owns terminal input, never from a sampling worker.
    internal static SudoPreparation Prepare(IMonitorSource source, SecureString? suppliedPassword, CancellationToken token) {
        token.ThrowIfCancellationRequested();
        if (suppliedPassword is not { Length: > 0 } || source is not IMonitorSudoSource sudo) { return SudoPreparation.NotNeeded; }
        source.Sample(new CollectorFrame(), CollectorMetrics.Gpu, token);
        if (!sudo.NeedsSudoAuthentication(token)) { return SudoPreparation.NotNeeded; }
        token.ThrowIfCancellationRequested();
        using var password = suppliedPassword.Copy(); // Never dispose the caller's secret.
        token.ThrowIfCancellationRequested();
        return sudo.AuthenticateSudo(password, token) ? SudoPreparation.Authenticated : SudoPreparation.Failed;
    }
}
