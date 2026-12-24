using System.Management.Automation;
using System.Management.Automation.Runspaces;

namespace fullscreen.Editing;

/// <summary>Forwards one remote editor event and detaches its subscribers when the session closes.</summary>
public sealed class RemoteEventBridge : IDisposable {
    private readonly Runspace _runspace;
    private readonly PSEventManager _localEvents;
    private readonly PSEventSubscriber _subscriber;
    private readonly PSEventSubscriber _discardSubscriber;
    private readonly string _remoteName;
    private readonly string _localName;
    private readonly object _context;
    private int _disposed;

    /// <summary>Attaches the event forwarder to an existing runspace.</summary>
    public RemoteEventBridge(Runspace runspace, PSEventManager localEvents, PSEventSubscriber subscriber,
        PSEventSubscriber discardSubscriber, string remoteName, string localName, object context) {
        _runspace = runspace;
        _localEvents = localEvents;
        _subscriber = subscriber;
        _discardSubscriber = discardSubscriber;
        _remoteName = remoteName;
        _localName = localName;
        _context = context;
        _runspace.Events.ReceivedEvents.PSEventReceived += Forward;
        _runspace.StateChanged += OnStateChanged;
        if (_runspace.RunspaceStateInfo.State is RunspaceState.Closed or RunspaceState.Broken) Dispose();
    }

    private void Forward(object sender, PSEventArgs args) {
        if (Volatile.Read(ref _disposed) == 0 && args.SourceIdentifier == _remoteName) {
            _localEvents.GenerateEvent(_localName, _context, args.SourceArgs, args.MessageData);
        }
    }

    private void OnStateChanged(object? sender, RunspaceStateEventArgs args) {
        if (args.RunspaceStateInfo.State is RunspaceState.Closed or RunspaceState.Broken) Dispose();
    }

    /// <summary>Removes the event handlers and local subscriptions.</summary>
    public void Dispose() {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _runspace.StateChanged -= OnStateChanged;
        _runspace.Events.ReceivedEvents.PSEventReceived -= Forward;
        try { _localEvents.UnsubscribeEvent(_subscriber); }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        try { _localEvents.UnsubscribeEvent(_discardSubscriber); }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
    }
}
