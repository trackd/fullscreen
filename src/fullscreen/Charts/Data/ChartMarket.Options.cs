namespace fullscreen.Charts;

internal static partial class ChartMarket {
    internal static bool Supports(GraphKind kind) => kind is GraphKind.Marimekko or GraphKind.Kagi;
    internal static void ValidateOptions(GraphKind kind, double reversal, double? minimum, double? maximum,
        double? minimumX, double? maximumX, ChartScale xScale, ChartScale yScale, int thresholds, int annotations) {
        if (!double.IsFinite(reversal) || reversal <= 0) {
            throw new ArgumentException("ReversalAmount must be finite and greater than zero.");
        }
        if (!Supports(kind)) {
            return;
        }
        if (minimumX is not null || maximumX is not null || xScale == ChartScale.Logarithmic || yScale != ChartScale.Linear
            || thresholds != 0 || annotations != 0) {
            throw new ArgumentException("Marimekko and Kagi use intrinsic category/event spacing, a linear Y axis and no coordinate overlays or X viewport limits.");
        }
        if (kind == GraphKind.Marimekko && (minimum is not null || maximum is not null)) {
            throw new ArgumentException("Marimekko composition uses a fixed 0 to 100 percent Y range.");
        }
    }
}
