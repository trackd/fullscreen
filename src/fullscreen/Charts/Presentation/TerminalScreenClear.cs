using System.Linq.Expressions;
using System.Reflection;
using XenoAtom.Terminal.UI;

namespace fullscreen.Charts;

// Scene-wide layout is not a terminal clear. The pinned toolkit exposes only the
// former to presenters, so inspect its diff state before it writes the frame.
internal static class TerminalScreenClear {
    internal static readonly Func<TerminalApp, int, int, bool> Pending = CreateReader();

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
