using fullscreen.Charts;

namespace fullscreen.Monitoring;

/// <summary>Selects the active performance monitor page.</summary>
public enum MonitorView {
    /// <summary>Shows the processes view.</summary>
    Processes,
    /// <summary>Shows the services view.</summary>
    Services,
    /// <summary>Shows the network view.</summary>
    Network,
    /// <summary>Shows the gpu view.</summary>
    Gpu,
    /// <summary>Shows the users view.</summary>
    Users,
    /// <summary>Shows the dashboard view.</summary>
    Dashboard,
    /// <summary>Shows storage devices and filesystem capacity.</summary>
    Disks
}

public sealed partial class MonitorSurface {
    internal static readonly GraphKind[] TimeGraphTypes = [
        GraphKind.Line,
        GraphKind.Area,
        GraphKind.Bars,
        GraphKind.Step,
        GraphKind.Scatter,
        GraphKind.Stem
    ];
}
