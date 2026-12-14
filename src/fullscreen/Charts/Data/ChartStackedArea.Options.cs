namespace fullscreen.Charts;

internal static partial class ChartStackedArea {
    internal static bool Supports(GraphKind kind) => kind is GraphKind.StackedArea or GraphKind.PercentStackedArea;
    internal static void ValidateOptions(GraphKind kind, double? minimum, double? maximum, ChartScale xScale, ChartScale yScale) {
        if (!Supports(kind)) {
            return;
        }
        if (xScale == ChartScale.Logarithmic || yScale != ChartScale.Linear) {
            throw new ArgumentException("Stacked areas require non-logarithmic X coordinates and a linear Y axis.");
        }
        if (kind == GraphKind.PercentStackedArea && (minimum is not null || maximum is not null)) {
            throw new ArgumentException("PercentStackedArea uses a fixed 0 to 100 percent Y range.");
        }
    }
}
