using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Styling;

namespace fullscreen.Designer.Web;

/// <summary>The Theme colors written to generated C#, in declaration order.</summary>
internal static class ThemeColors {
    internal static IEnumerable<(string Name, Color? Color)> Of(Theme theme) => [
        (nameof(Theme.Foreground), theme.Foreground),
        (nameof(Theme.Background), theme.Background),
        (nameof(Theme.Surface), theme.Surface),
        (nameof(Theme.SurfaceAlt), theme.SurfaceAlt),
        (nameof(Theme.PopupSurface), theme.PopupSurface),
        (nameof(Theme.ControlFill), theme.ControlFill),
        (nameof(Theme.ControlFillHover), theme.ControlFillHover),
        (nameof(Theme.ControlFillPressed), theme.ControlFillPressed),
        (nameof(Theme.InputFill), theme.InputFill),
        (nameof(Theme.InputFillFocused), theme.InputFillFocused),
        (nameof(Theme.Border), theme.Border),
        (nameof(Theme.FocusBorder), theme.FocusBorder),
        (nameof(Theme.Accent), theme.Accent),
        (nameof(Theme.Selection), theme.Selection),
        (nameof(Theme.Disabled), theme.Disabled),
        (nameof(Theme.Primary), theme.Primary),
        (nameof(Theme.Success), theme.Success),
        (nameof(Theme.Warning), theme.Warning),
        (nameof(Theme.Error), theme.Error),
        (nameof(Theme.Muted), theme.Muted)
    ];
}
