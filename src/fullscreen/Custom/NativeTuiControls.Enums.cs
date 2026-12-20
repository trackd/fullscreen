using System.Globalization;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Design;

#pragma warning disable XATUIEXP001 // The control catalog is experimental upstream; NativeCatalogTests pins what we use.

namespace fullscreen.Custom;

internal static partial class NativeTuiControls {
    /// <summary>Typed access to EnumSelect for one enum.</summary>
    private sealed record EnumControl(Type EnumType, Type ControlType, Func<Visual> Create, Func<Visual, object> GetValue, NativeProperty[] Properties);

    private static EnumControl EnumSelector<T>() where T : struct, Enum => new(
        typeof(T), typeof(EnumSelect<T>), static () => new EnumSelect<T>(), static visual => ((EnumSelect<T>)visual).Value,
        [
            new("SelectedIndex", typeof(int), static (visual, value) => ((EnumSelect<T>)visual).SelectedIndex = (int)value!),
            new("Value", typeof(T), static (visual, value) => ((EnumSelect<T>)visual).Value = (T)value!)
        ]);

    // XenoAtom's catalog only lists the enums its own controls use; layouts may name any of its public enums.
    private static readonly EnumControl[] UncatalogedEnums = [
        EnumSelector<XenoAtom.Terminal.UI.ColorKind>(),
        EnumSelector<XenoAtom.Terminal.UI.ColorMixSpace>(),
        EnumSelector<XenoAtom.Terminal.UI.Commands.CommandImportance>(),
        EnumSelector<XenoAtom.Terminal.UI.Controls.BreakdownLegendLayout>(),
        EnumSelector<XenoAtom.Terminal.UI.Controls.CodeEditorMarginSide>(),
        EnumSelector<XenoAtom.Terminal.UI.Controls.DocumentFlowAlignment>(),
        EnumSelector<XenoAtom.Terminal.UI.Controls.GridUnitType>(),
        EnumSelector<XenoAtom.Terminal.UI.Controls.TabCloseReason>(),
        EnumSelector<XenoAtom.Terminal.UI.Controls.TabControl.TabHeaderPart>(),
        EnumSelector<XenoAtom.Terminal.UI.Controls.ToastDismissReason>(),
        EnumSelector<XenoAtom.Terminal.UI.Controls.TreeNodeRightVisualVisibility>(),
        EnumSelector<XenoAtom.Terminal.UI.Controls.ValidationSeverity>(),
        EnumSelector<XenoAtom.Terminal.UI.DataGrid.DataGridChangeKind>(),
        EnumSelector<XenoAtom.Terminal.UI.DataGrid.DataGridSortDirection>(),
        EnumSelector<XenoAtom.Terminal.UI.Design.DesignerChildSlotKind>(),
        EnumSelector<XenoAtom.Terminal.UI.Hosting.TerminalHostKind>(),
        EnumSelector<XenoAtom.Terminal.UI.ImageScaleMode>(),
        EnumSelector<XenoAtom.Terminal.UI.InitialFocusMode>(),
        EnumSelector<XenoAtom.Terminal.UI.Input.PopupCloseReason>(),
        EnumSelector<XenoAtom.Terminal.UI.ProgressBarVariant>(),
        EnumSelector<XenoAtom.Terminal.UI.RoutingPhase>(),
        EnumSelector<XenoAtom.Terminal.UI.RoutingStrategy>(),
        EnumSelector<XenoAtom.Terminal.UI.Styling.BrushKind>(),
        EnumSelector<XenoAtom.Terminal.UI.Styling.BrushTileMode>(),
        EnumSelector<XenoAtom.Terminal.UI.Styling.RootLoopsFlavor>(),
        EnumSelector<XenoAtom.Terminal.UI.Styling.RootLoopsFruit>(),
        EnumSelector<XenoAtom.Terminal.UI.Styling.RootLoopsMilkAmount>(),
        EnumSelector<XenoAtom.Terminal.UI.Styling.TabControlLayoutMode>(),
        EnumSelector<XenoAtom.Terminal.UI.Styling.TextStyle>(),
        EnumSelector<XenoAtom.Terminal.UI.Styling.ThemeAccentColor>(),
        EnumSelector<XenoAtom.Terminal.UI.Styling.ThemeSchemeBrightness>(),
        EnumSelector<XenoAtom.Terminal.UI.Templating.DataTemplateItemState>(),
        EnumSelector<XenoAtom.Terminal.UI.TerminalGraphicContentKind>(),
        EnumSelector<XenoAtom.Terminal.UI.TerminalGraphicsTextFrameKind>(),
        EnumSelector<XenoAtom.Terminal.UI.TerminalLoopMode>(),
        EnumSelector<XenoAtom.Terminal.UI.TerminalLoopResult>()
    ];
    private static readonly Dictionary<Type, EnumControl> UncatalogedControls = UncatalogedEnums.ToDictionary(entry => entry.ControlType);
    private static readonly Dictionary<string, Type> EnumControls = CreateEnumControls();
    internal static string[] EnumNames => [.. EnumControls.Keys.Order(StringComparer.Ordinal)];

    private static Dictionary<string, Type> CreateEnumControls() {
        var result = UncatalogedEnums.ToDictionary(entry => entry.EnumType.Name, entry => entry.ControlType, StringComparer.Ordinal);
        foreach (var type in DesignerControlCatalog.Controls.Select(control => control.VisualType)) {
            // NumberStyles configures NumberBox; it is not a choice layouts offer.
            if (IsEnumSelect(type) && type.GenericTypeArguments[0] != typeof(NumberStyles)) {
                result.Add(type.GenericTypeArguments[0].Name, type);
            }
        }
        return result;
    }

    private static bool IsEnumSelect(Type type) =>
        type.IsGenericType && type.GetGenericTypeDefinition() == typeof(EnumSelect<>);
    private static bool IsEnumSelect(Visual visual) => IsEnumSelect(visual.GetType());
    private static object? EnumValue(Visual visual) =>
        UncatalogedControls.TryGetValue(visual.GetType(), out var entry)
            ? entry.GetValue(visual)
            : DesignerControlCatalog.Find(visual.GetType())!.FindProperty("Value")!.GetValue(visual);
}
