using System.Collections;
using System.Management.Automation;
using System.Text.Json;
using fullscreen.Charts;
using fullscreen.Hosting;
using fullscreen.Themes;

namespace fullscreen.Monitoring;

/// <summary>Samples the monitor owned by the active remote command through nested PSRP calls.</summary>
internal sealed class InteractiveMonitorSource(RemoteSessionTransport transport, string label, int timeoutSeconds)
    : IMonitorSource, IMonitorControlSource, IMonitorProcessDetailSource {
    internal sealed record Settings(
        int RefreshRate, int SampleInterval, string Filter, ProcessSort SortBy, MonitorView View,
        ProcessColumn[]? Column, ProcessColumn[]? ExcludeColumn, bool Tree,
        NetworkColumn[]? NetworkColumn, NetworkColumn[]? ExcludeNetworkColumn,
        GpuColumn[]? GpuColumn, GpuColumn[]? ExcludeGpuColumn,
        GraphKind GraphType, ChartRenderer ChartRenderer, int TimeoutSeconds, string Label);

    public string Label => label;
    public bool IsRemote => true;

    internal static void Open(LocalMonitorSource source, Settings settings, Hashtable options,
        PSEventManager events, CancellationToken token) {
        options["Settings"] = JsonSerializer.Serialize(settings);
        var frame = new CollectorFrame();
        object? Handle(Hashtable request, CancellationToken cancellation) {
            switch (request["Action"]) {
                case "Sample":
                    source.Sample(frame, (CollectorMetrics)(int)request["Metrics"]!, cancellation);
                    return FrameCodec.Encode(frame);
                case "CommandLine":
                    return source.ReadCommandLine(new ProcessRow((int)request["ProcessId"]!, "", 0, 0, 0,
                        StartTimeTicks: (long)request["StartTimeTicks"]!), cancellation);
                case "Execute":
                    var action = JsonSerializer.Deserialize<MonitorActionRequest>((string)request["Target"]!)
                        ?? throw new InvalidDataException("Invalid monitor action.");
                    source.Execute(action, cancellation);
                    return null;
                default:
                    throw new ArgumentException("Unknown monitor operation.");
            }
        }
        RemoteSessionBridge.Open("Monitor", options, events, token, Handle);
    }

    internal static void Run(RemoteSessionTransport transport, Hashtable options,
        ThemePalette theme, bool minimal, CancellationToken token) {
        var settings = JsonSerializer.Deserialize<Settings>((string)options["Settings"]!)
            ?? throw new InvalidDataException("Invalid remote monitor settings.");
        var columns = new ProcessColumns();
        columns.Configure(settings.Column, settings.ExcludeColumn, settings.Tree);
        var source = new InteractiveMonitorSource(transport, settings.Label, settings.TimeoutSeconds);
        using var app = new MonitorApp(settings.RefreshRate, settings.SampleInterval, settings.Filter,
            settings.SortBy, settings.View, source, columns, settings.Tree, settings.NetworkColumn,
            settings.ExcludeNetworkColumn, settings.GpuColumn, settings.ExcludeGpuColumn, minimal);
        app.GraphType = settings.GraphType;
        FullscreenHost.Run(app, token, theme, minimal, settings.ChartRenderer);
    }

    private object? Invoke(Hashtable request, CancellationToken token) {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
        try {
            return transport.InvokeActionAsync(request, timeout.Token).GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) {
            throw new TimeoutException($"Remote collection exceeded {timeoutSeconds} seconds.");
        }
    }

    public void Sample(CollectorFrame destination, CancellationToken token) =>
        Sample(destination, CollectorMetrics.All, token);

    public void Sample(CollectorFrame destination, CollectorMetrics metrics, CancellationToken token) {
        var result = Invoke(new Hashtable { ["Action"] = "Sample", ["Metrics"] = (int)metrics }, token);
        if (result is not byte[] data) throw new InvalidDataException("Invalid remote monitor snapshot.");
        FrameCodec.Decode(data, destination);
    }

    public string ReadCommandLine(ProcessRow process, CancellationToken token) =>
        (string)Invoke(new Hashtable {
            ["Action"] = "CommandLine", ["ProcessId"] = process.Id, ["StartTimeTicks"] = process.StartTimeTicks
        }, token)!;

    public void Execute(MonitorActionRequest request, CancellationToken token) =>
        Invoke(new Hashtable { ["Action"] = "Execute", ["Target"] = JsonSerializer.Serialize(request) }, token);

    // The remote command owns the collector and the bridge owns the transport.
    public void Dispose() { }
}
