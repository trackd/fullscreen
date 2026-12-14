namespace fullscreen.Charts;

internal sealed partial class ChartSchedule {
    internal static void ValidateOptions(double? minimum, double? maximum, ChartScale x, ChartScale y, int thresholds, int annotations, int offset) {
        if (minimum is not null || maximum is not null || x is ChartScale.Logarithmic or ChartScale.Category
            || y == ChartScale.Logarithmic || thresholds != 0 || annotations != 0 || offset < 0) {
            throw new ArgumentException("Gantt uses absolute time intervals and ordered task lanes; Y bounds, logarithmic/category X, overlays and negative TaskOffset are unsupported.");
        }
    }
}
