using System.Management.Automation;
using System.Management.Automation.Runspaces;

namespace fullscreen.Editing;

internal sealed class PowerShellCompletionService : IDisposable {
    private Runspace? _runspace;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Runspace? _caller;
    private PowerShellCompletionSession? _session;
    private PSLanguageMode _callerLanguageMode = PSLanguageMode.FullLanguage;
    private CancellationToken _lifetimeToken;
    internal bool IsInitialized => _runspace is not null;

    internal void SetCaller(Runspace? caller, PSLanguageMode languageMode) {
        _caller = caller;
        _callerLanguageMode = languageMode;
    }

    internal void SetLifetime(CancellationToken token) => _lifetimeToken = token;

    // Called on the editor thread at the first request, while the originating pipeline is paused.
    internal bool PrepareCallerSession() {
        if (_caller is null) return true;
        try {
            _session = PowerShellCompletionSession.Capture(_caller);
            return _session is not null;
        }
        catch (Exception error) when (error is System.Reflection.TargetInvocationException or InvalidOperationException or NotSupportedException) {
            return false;
        }
        finally { _caller = null; }
    }

    internal async Task<CommandCompletion?> CompleteAsync(string text, int caret, string directory, CancellationToken token) {
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try {
            token.ThrowIfCancellationRequested();
            if (_runspace is null) {
                var initial = _session?.CreateInitialState() ?? InitialSessionState.CreateDefault2();
                if (_session is null || _callerLanguageMode != PSLanguageMode.FullLanguage) initial.LanguageMode = _callerLanguageMode;
                var runspace = RunspaceFactory.CreateRunspace(initial);
                try {
                    runspace.Open();
                    // A stale completion request must not restart module initialization on every keystroke.
                    _session?.Initialize(runspace, _lifetimeToken);
                    _runspace = runspace;
                    _session = null;
                }
                catch { runspace.Dispose(); throw; }
            }
            token.ThrowIfCancellationRequested();
            _runspace.SessionStateProxy.Path.SetLocation(directory);
            using var pipeline = PowerShell.Create();
            pipeline.Runspace = _runspace;
            pipeline.AddCommand("TabExpansion2").AddParameter("inputScript", text).AddParameter("cursorColumn", caret);
            token.ThrowIfCancellationRequested();
            var invocation = pipeline.InvokeAsync();
            using var registration = token.Register(() => { try { _ = pipeline.StopAsync(null, null); } catch (InvalidPowerShellStateException) { } });
            var results = await invocation.ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return results.FirstOrDefault()?.BaseObject as CommandCompletion;
        }
        finally { _gate.Release(); }
    }

    public void Dispose() {
        _runspace?.Dispose();
        _gate.Dispose();
    }
}
