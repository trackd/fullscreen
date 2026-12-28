using System.Collections;
using System.Management.Automation;
using System.Management.Automation.Runspaces;
using System.Runtime.CompilerServices;
using fullscreen.Commands;
using fullscreen.Editing;
using fullscreen.Files;
using fullscreen.Logs;
using fullscreen.Monitoring;
using fullscreen.Themes;

namespace fullscreen.Hosting;

/// <summary>Connects a remote fullscreen command to the local terminal using PSRP events.</summary>
internal sealed class RemoteSessionBridge : IDisposable {
    private static readonly ConditionalWeakTable<Runspace, RemoteSessionBridge> Clients = new();
    private static readonly ConditionalWeakTable<Runspace, Endpoint> Servers = new();
    private sealed class Endpoint(PSEventSubscriber subscriber) {
        internal PSEventSubscriber Subscriber { get; } = subscriber;
        internal Guid Pending { get; set; }
        internal Hashtable? Response { get; set; }
        internal Func<Hashtable, CancellationToken, object?>? Handler { get; set; }
    }

    private readonly Runspace _runspace;
    private readonly string _eventName = "Fullscreen.Remote." + Guid.NewGuid().ToString("N");
    private readonly CancellationTokenSource _stop = new();
    private int _disposed;
    private readonly object _invocationLock = new();
    private Guid _activeId;
    private CancellationTokenSource? _active;
    private Task _worker = Task.CompletedTask;

    private RemoteSessionBridge(Runspace runspace) {
        _runspace = runspace;
        _runspace.Events.ReceivedEvents.PSEventReceived += OnRequest;
        _runspace.StateChanged += OnStateChanged;
    }

    internal static RemoteSessionBridge? Connect(Runspace runspace, CancellationToken token) {
        if (Clients.TryGetValue(runspace, out _)) return null;
        var client = new RemoteSessionBridge(runspace);
        try {
            using var store = new RemoteSessionTransport(runspace);
            store.InvokeAsync("Connect", new Hashtable { ["EventName"] = client._eventName }, token)
                .GetAwaiter().GetResult();
            Clients.Add(runspace, client);
            return client;
        }
        catch {
            client.Dispose();
            throw;
        }
    }

    internal static void Attach(PSEventManager events, string eventName) {
        var runspace = Runspace.DefaultRunspace;
        if (Servers.TryGetValue(runspace, out var previous)) {
            events.UnsubscribeEvent(previous.Subscriber);
            Servers.Remove(runspace);
        }
        var subscriber = events.SubscribeEvent(null, eventName, eventName, null,
            (PSEventReceivedEventHandler)null!, supportEvent: true, forwardEvent: true);
        Servers.Add(runspace, new Endpoint(subscriber));
    }

    internal static Hashtable Open(string command, Hashtable options, PSEventManager events, CancellationToken token,
        Func<Hashtable, CancellationToken, object?>? handler = null) {
        if (!Servers.TryGetValue(Runspace.DefaultRunspace, out var server)) {
            throw new InvalidOperationException("Run fedit -Session $session locally before entering this session.");
        }
        if (server.Pending != Guid.Empty) throw new InvalidOperationException("This session already has an active fullscreen command.");
        server.Pending = Guid.NewGuid();
        server.Handler = handler;
        try {
            events.GenerateEvent(server.Subscriber.SourceIdentifier, null, [server.Pending, command, options], null);
            // Yield to PowerShell so PSRP can process nested calls while the prompt is occupied.
            using var wait = PowerShell.Create(RunspaceMode.CurrentRunspace);
            wait.AddCommand("Microsoft.PowerShell.Utility\\Start-Sleep").AddParameter("Milliseconds", 100);
            while (server.Response is null) {
                token.ThrowIfCancellationRequested();
                wait.Invoke();
            }
            if (server.Response["Error"] is string error) throw new IOException(error);
            return server.Response;
        }
        finally {
            try {
                if (server.Response is null) {
                    events.GenerateEvent(server.Subscriber.SourceIdentifier, null, [server.Pending, "Cancel"], null);
                }
            }
            finally {
                server.Pending = Guid.Empty;
                server.Response = null;
                server.Handler = null;
            }
        }
    }

    internal static PSObject[] ReadObjects(string serialized) {
        var objects = LanguagePrimitives.ConvertTo<IList>(PSSerializer.Deserialize(serialized));
        return [.. objects.Cast<object>().Select(PSObject.AsPSObject)];
    }

    internal static object? Handle(Hashtable request, SessionState state, PSEventManager events, CancellationToken token) {
        string operation = (string)request["Operation"]!;
        if (operation == "Connect") {
            Attach(events, (string)request["EventName"]!);
            return null;
        }
        if (operation == "Disconnect") {
            var runspace = Runspace.DefaultRunspace;
            if (Servers.TryGetValue(runspace, out var endpoint) && endpoint.Subscriber.SourceIdentifier.Equals(request["EventName"])) {
                events.UnsubscribeEvent(endpoint.Subscriber);
                Servers.Remove(runspace);
            }
            return null;
        }
        if (operation is "Reply" or "Action") {
            if (!Servers.TryGetValue(Runspace.DefaultRunspace, out var server) ||
                server.Pending == Guid.Empty || !server.Pending.Equals(request["Id"])) {
                throw new InvalidOperationException("The remote fullscreen command is no longer active.");
            }
            if (operation == "Reply") {
                server.Response = request;
                return null;
            }
            return (server.Handler ?? throw new InvalidOperationException("This command does not accept callbacks."))(request, token);
        }
        return RemoteEditorEndpoint.Execute(operation, request, state, token);
    }

    private void OnRequest(object? sender, PSEventArgs args) {
        if (args.SourceIdentifier != _eventName) return;
        var received = _runspace.Events.ReceivedEvents;
        lock (received.SyncRoot) {
            for (int i = received.Count - 1; i >= 0; i--) {
                if (received[i] == args) {
                    received.RemoveAt(i);
                    break;
                }
            }
        }
        var id = (Guid)args.SourceArgs[0];
        lock (_invocationLock) {
            if (args.SourceArgs[1] is "Cancel") {
                if (_activeId == id) _active?.Cancel();
                return;
            }
            if (_stop.IsCancellationRequested) return;
            _active?.Cancel();
            var invocation = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            _activeId = id;
            _active = invocation;
            // A stopped command may release the remote prompt before its local UI has disposed the terminal.
            _worker = _worker.ContinueWith(_ => {
                try {
                    if (!invocation.IsCancellationRequested) RunApplication(args.SourceArgs, invocation.Token);
                }
                finally {
                    lock (_invocationLock) {
                        if (_active == invocation) {
                            _active = null;
                            _activeId = Guid.Empty;
                        }
                        invocation.Dispose();
                    }
                }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    private void RunApplication(object[] arguments, CancellationToken token) {
        using var transport = new RemoteSessionTransport(_runspace, (Guid)arguments[0]);
        var reply = new Hashtable { ["Id"] = arguments[0] };
        try {
            var options = LanguagePrimitives.ConvertTo<Hashtable>(arguments[2]);
            var theme = options["Theme"] switch {
                string name => ThemeCatalog.Load(name),
                IDictionary colors => ThemeCatalog.FromDictionary(colors),
                _ => throw new ArgumentException("Invalid remote theme.")
            };
            bool minimal = (bool)options["Minimal"]!;
            switch (arguments[1]) {
                case "Editor":
                    RemoteEditorEndpoint.Run(transport, options, reply, theme, minimal, token);
                    break;
                case "Monitor":
                    InteractiveMonitorSource.Run(transport, options, theme, minimal, token);
                    break;
                case "Objects":
                    ShowObjectTableCommand.RunRemote(options, reply, theme, minimal, token);
                    break;
                case "Chart":
                    OutChartCommand.RunRemote(transport, options, reply, theme, minimal, token);
                    break;
                case "Tui":
                    InvokeTuiCommand.RunRemote(transport, options, reply, theme, minimal, token);
                    break;
                case "Files":
                    RemoteFileSystem.Run(transport, options, reply, theme, minimal, token);
                    break;
                case "Logs":
                    using (var app = new LogViewerApp(new LogReader(transport, (int)options["PollInterval"]!),
                        (bool)options["Follow"]!, (int)options["MaximumCount"]!,
                        (LogLevel)(int)options["MinimumLevel"]!, (string)options["Filter"]!)) {
                        FullscreenHost.Run(app, token, theme, minimal);
                    }
                    break;
                default:
                    throw new ArgumentException("Unknown remote fullscreen command.");
            }
        }
        catch (Exception error) {
            reply["Error"] = error.Message;
        }
        if (token.IsCancellationRequested) return;
        try {
            transport.InvokeAsync("Reply", reply, token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) {
            Console.Error.WriteLine(error.Message);
        }
    }

    private void OnStateChanged(object? sender, RunspaceStateEventArgs args) {
        if (args.RunspaceStateInfo.State is RunspaceState.Closed or RunspaceState.Broken) Disconnect();
    }

    public void Dispose() {
        Disconnect();
        // The worker needs the invocation lock to finish. Never wait in a PSRP state callback.
        _worker.Wait(TimeSpan.FromSeconds(2));
    }

    private void Disconnect() {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _runspace.Events.ReceivedEvents.PSEventReceived -= OnRequest;
        _runspace.StateChanged -= OnStateChanged;
        lock (_invocationLock) {
            _stop.Cancel();
            _stop.Dispose();
        }
        if (Clients.Remove(_runspace) && _runspace.RunspaceStateInfo.State == RunspaceState.Opened &&
            _runspace.RunspaceAvailability == RunspaceAvailability.Available) {
            using var transport = new RemoteSessionTransport(_runspace);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try {
                transport.InvokeAsync("Disconnect", new Hashtable { ["EventName"] = _eventName }, timeout.Token)
                    .GetAwaiter().GetResult();
            }
            catch (Exception error) when (error is IOException or OperationCanceledException or InvalidOperationException) {
                Console.Error.WriteLine(error.Message);
            }
        }
    }
}
