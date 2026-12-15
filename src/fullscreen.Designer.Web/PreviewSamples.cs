using System.Collections;
using fullscreen.Custom;

namespace Fullscreen.Designer.Web;

internal static class PreviewSamples {
    private static readonly string[] Choices = ["Sample first item", "Sample second item", "Sample third item"];
    private static readonly string[] Lines = ["Sample · Application started", "Sample · Job completed"];
    private static readonly double[] Series = [3, 5, 4, 8, 6, 9];
    private static readonly Hashtable[] Values = [
        new() { ["Label"] = "Sample A", ["Value"] = 6 },
        new() { ["Label"] = "Sample B", ["Value"] = 4 }
    ];

    internal static object? For(TuiNode node, bool hasBoundValue) {
        if (hasBoundValue || node.Items.Length != 0) {
            return null;
        }

        return node.Type switch {
            "ListBox" or "OptionList" or "RadioButtonList" or "SelectionList" or "TreeView" => Choices,
            "LogControl" or "FLogView" or "DocumentFlow" => Lines,
            "LineChart" or "Sparkline" => Series,
            "BarChart" or "BreakdownChart" => Values,
            "ProgressTaskGroup" => Values,
            "Table" or "FTable" or "DataGridControl" => Choices,
            _ => null
        };
    }

    internal static bool IsDesignMarker(TuiNode node) =>
        node.Type is "Backdrop" or "Placeholder" or "Dialog" or "Popup" or "CommandPalette"
            or "Toast" or "SearchReplacePopup";

    internal static bool NeedsChildMarker(TuiNode node) => node.Children.Count == 0
        && node.Type is "HStack" or "VStack" or "Accordion" or "ContentSwitcher" or "DockLayout"
            or "Grid" or "Tabs" or "TabControl" or "WrapHStack" or "WrapVStack" or "ZStack";
}
