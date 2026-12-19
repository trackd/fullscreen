using System.Runtime.CompilerServices;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Rendering;

namespace fullscreen.Charts;
/// <summary>Painted bounds of windows and F12 overlays that graphics must not cover.</summary>
internal static class TerminalOverlayBounds {
    private static readonly ConditionalWeakTable<TerminalApp, Hosting.TerminalDiagnosticsOverlay> Overlays = new();
    internal static void Register(TerminalApp app, Hosting.TerminalDiagnosticsOverlay overlay) {
        Overlays.Remove(app);
        Overlays.Add(app, overlay);
    }
    internal static void Unregister(TerminalApp app) => Overlays.Remove(app);
    internal static bool ConsumeDebugToggle(TerminalApp app) {
        if (!app.IsDebugOverlayVisible) {
            return false;
        }
        app.IsDebugOverlayVisible = false;
        return true;
    }
    internal static Rectangle Debug(TerminalApp app) =>
        app.IsDebugOverlayVisible ? app.GetFrameDiagnostics().DebugOverlayBounds
            : Overlays.TryGetValue(app, out var overlay) ? overlay.PaintedBounds : default;
    internal static bool DebugVisible(TerminalApp app) =>
        app.IsDebugOverlayVisible || Overlays.TryGetValue(app, out var overlay) && overlay.IsVisible;
    internal static Rectangle Window(Visual visual) => visual switch {
        IPaintedBoundsProvider painted => painted.PaintedBounds,
        Popup { Content: { } popup } => popup.Bounds,
        _ => visual.Bounds
    };
}
