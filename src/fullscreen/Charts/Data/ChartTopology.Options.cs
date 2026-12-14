namespace fullscreen.Charts;

internal sealed partial class ChartTopology {
    internal static bool Supports(GraphKind kind) => kind is GraphKind.FlowChart or GraphKind.NetworkDiagram;
    internal static void ValidateOptions(double? minimum, double? maximum, double? minimumX, double? maximumX,
        ChartScale x, ChartScale y, int thresholds, int annotations, ChartSelectedRange? selectedRange) {
        if (minimum is not null || maximum is not null || minimumX is not null || maximumX is not null
            || x != ChartScale.Linear || y != ChartScale.Linear || thresholds != 0 || annotations != 0 || selectedRange is not null) {
            throw new ArgumentException("Relationship diagrams use intrinsic topology layout, not numeric axes, bounds, ranges or coordinate overlays.");
        }
    }
}
