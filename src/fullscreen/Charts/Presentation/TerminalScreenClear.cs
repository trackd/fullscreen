using System.Linq.Expressions;
using System.Reflection;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Geometry;

namespace fullscreen.Charts;

// Scene-wide layout is not a terminal clear. The pinned toolkit exposes only the
// former to presenters, so inspect its diff state before it writes the frame.
internal static class TerminalScreenClear {
    internal static readonly Func<TerminalApp, int, int, bool> Pending = CreateReader();
    private static readonly Func<TerminalApp, int[]?>? Scalars = CreateScalarReader();
    internal static bool CanInvalidate => Scalars is not null;

    // Graphics placeholders are painted after the text diff. Before their footprint
    // changes, force the next diff to restore the actual scene cells there. Never
    // erase after text presentation, which would wipe newly revealed document text.
    internal static void Invalidate(TerminalApp app, Rectangle bounds, int width, int height) {
        var scalars = Scalars?.Invoke(app);
        if (scalars is null || scalars.Length != (long)width * height) { return; }
        int left = Math.Clamp(bounds.X, 0, width), right = Math.Clamp(bounds.Right, 0, width);
        int top = Math.Clamp(bounds.Y, 0, height), bottom = Math.Clamp(bounds.Bottom, 0, height);
        for (int y = top; y < bottom; y++) {
            scalars.AsSpan(y * width + left, right - left).Fill(0x10eeee);
        }
    }

    private static Func<TerminalApp, int[]?>? CreateScalarReader() {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var hostField = typeof(TerminalApp).GetField("_fullscreenHost", flags);
        var rendererField = hostField?.FieldType.GetField("_renderer", flags);
        var scalarsField = rendererField?.FieldType.GetField("_lastScalars", flags);
        if (hostField is null || rendererField is null || scalarsField?.FieldType != typeof(int[])) { return null; }
        var app = Expression.Parameter(typeof(TerminalApp), "app");
        var host = Expression.Field(app, hostField);
        var renderer = Expression.Field(host, rendererField);
        return Expression.Lambda<Func<TerminalApp, int[]?>>(Expression.Condition(
            Expression.Equal(host, Expression.Constant(null, host.Type)), Expression.Constant(null, typeof(int[])),
            Expression.Field(renderer, scalarsField)), app).Compile();
    }

    private static Func<TerminalApp, int, int, bool> CreateReader() {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var hostField = typeof(TerminalApp).GetField("_fullscreenHost", flags);
        var rendererField = hostField?.FieldType.GetField("_renderer", flags);
        var scalarsField = rendererField?.FieldType.GetField("_lastScalars", flags);
        var widthField = rendererField?.FieldType.GetField("_lastWidth", flags);
        var heightField = rendererField?.FieldType.GetField("_lastHeight", flags);
        if (hostField is null || rendererField is null || scalarsField is null || widthField is null || heightField is null) {
            return (_, _, _) => true;
        }
        var app = Expression.Parameter(typeof(TerminalApp), "app");
        var width = Expression.Parameter(typeof(int), "width");
        var height = Expression.Parameter(typeof(int), "height");
        var host = Expression.Field(app, hostField);
        var renderer = Expression.Field(host, rendererField);
        var clear = Expression.OrElse(Expression.Equal(host, Expression.Constant(null, host.Type)),
            Expression.OrElse(Expression.Equal(Expression.Field(renderer, scalarsField), Expression.Constant(null, scalarsField.FieldType)),
                Expression.OrElse(Expression.NotEqual(Expression.Field(renderer, widthField), width),
                    Expression.NotEqual(Expression.Field(renderer, heightField), height))));
        return Expression.Lambda<Func<TerminalApp, int, int, bool>>(clear, app, width, height).Compile();
    }
}
