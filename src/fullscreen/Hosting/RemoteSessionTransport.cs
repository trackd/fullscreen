using System.Collections;
using System.Collections.ObjectModel;
using System.Management.Automation;
using System.Management.Automation.Runspaces;

namespace fullscreen.Hosting;

/// <summary>Serializes PSRP calls on a caller-owned runspace, including nested calls during interactive commands.</summary>
internal sealed class RemoteSessionTransport(Runspace runspace, Guid invocation = default) : IDisposable {
    private readonly SemaphoreSlim _gate = new(1, 1);
    private const string CommandName = "fullscreen\\Show-CodeEditor";
    private readonly bool _nested = invocation != Guid.Empty;

    internal async Task<object?> InvokeActionAsync(Hashtable request, CancellationToken token) {
        request["Id"] = invocation;
        var result = await InvokeAsync("Action", request, token).ConfigureAwait(false);
        return result.Count == 0 ? null : result.Single().BaseObject;
    }

    internal async Task<IList<PSObject>> InvokeAsync(string operation, Hashtable request, CancellationToken token) {
        request["Operation"] = operation;
        await _gate.WaitAsync(token).ConfigureAwait(false);
        try {
            token.ThrowIfCancellationRequested();
            if (runspace.RunspaceStateInfo.State != RunspaceState.Opened ||
                (!_nested && runspace.RunspaceAvailability != RunspaceAvailability.Available)) {
                throw new InvalidOperationException("The remote session must be open and available.");
            }
            if (_nested) {
                return await Task.Run(() => InvokeNested(request, token), token).ConfigureAwait(false);
            }
            using var shell = PowerShell.Create();
            shell.Runspace = runspace;
            shell.AddCommand(CommandName).AddParameter("RemoteRequest", request).AddParameter("ErrorAction", ActionPreference.Stop);
            var pending = shell.InvokeAsync();
            using var registration = token.Register(() => shell.BeginStop(null, null));
            var output = await pending.ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (shell.HadErrors) throw new IOException(shell.Streams.Error[0].ToString());
            return output;
        }
        catch (RuntimeException error) {
            token.ThrowIfCancellationRequested();
            if (error is CommandNotFoundException or ParameterBindingException ||
                error.ErrorRecord.FullyQualifiedErrorId.StartsWith("CouldNotAutoLoadModule", StringComparison.Ordinal)) {
                throw new IOException("Remote fullscreen commands require a compatible fullscreen module on both computers. Install or update fullscreen on the remote computer.", error);
            }
            throw new IOException(error.Message, error);
        }
        finally {
            _gate.Release();
        }
    }

    private Collection<PSObject> InvokeNested(Hashtable request, CancellationToken token) {
        using var pipeline = runspace.CreateNestedPipeline();
        var command = new Command(CommandName);
        command.Parameters.Add("RemoteRequest", request);
        command.Parameters.Add("ErrorAction", ActionPreference.Stop);
        pipeline.Commands.Add(command);
        using var registration = token.Register(pipeline.StopAsync);
        var output = pipeline.Invoke();
        token.ThrowIfCancellationRequested();
        if (pipeline.HadErrors) throw new IOException(pipeline.Error.Read()?.ToString());
        return output;
    }

    public void Dispose() => _gate.Dispose();
}
