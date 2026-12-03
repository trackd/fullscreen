using System.Linq.Expressions;
using System.Reflection;
using XenoAtom.Terminal.UI;

namespace fullscreen.Hosting;

// The pinned toolkit keeps its diagnostic counters internal. Read them without per-frame reflection/boxing.
internal readonly record struct TerminalDiagnosticsMetrics(double Fps, long Frame, long Measure, long Arrange,
    long Render, long Host, int Cells, int Characters, int MeasureHits, int ArrangeHits, int ClipSkips) {
    internal static readonly Func<TerminalApp, TerminalDiagnosticsMetrics> Read = CreateReader();

    private static Func<TerminalApp, TerminalDiagnosticsMetrics> CreateReader() {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var field = typeof(TerminalApp).GetField("_debugOverlayMetrics", flags);
        string[] names = ["Fps", "FrameIndex", "LastRenderMeasureTicks", "LastRenderArrangeTicks",
            "LastRenderTreeTicks", "LastRenderHostTicks", "DiffCellsTouched", "DiffOutputChars",
            "MeasureCacheHits", "ArrangeCacheHits", "RenderClipSkips"];
        if (field is null || names.Any(name => field.FieldType.GetProperty(name, flags) is null)) {
            return _ => default;
        }
        var app = Expression.Parameter(typeof(TerminalApp), "app");
        var metrics = Expression.Field(app, field);
        var constructor = typeof(TerminalDiagnosticsMetrics).GetConstructors()[0];
        var value = Expression.New(constructor, names.Select(name => Expression.Property(metrics, name)));
        var body = Expression.Condition(Expression.Equal(metrics, Expression.Constant(null, field.FieldType)),
            Expression.Default(typeof(TerminalDiagnosticsMetrics)), value);
        return Expression.Lambda<Func<TerminalApp, TerminalDiagnosticsMetrics>>(body, app).Compile();
    }
}
