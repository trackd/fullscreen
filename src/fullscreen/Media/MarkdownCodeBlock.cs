using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Styling;

namespace fullscreen.Media;

/// <summary>A padded code panel with a theme-derived fallback color and optional syntax highlighting.</summary>
internal sealed class MarkdownCodeBlock : Visual {
    private readonly Border _panel;
    private Theme? _theme;

    internal MarkdownCodeBlock(string code, string? language = null) {
        Visual content = language is null
            ? MultilineText.Create(code)
            : new Files.TextMatePreview(code, language) { ShowMissingNotice = false, RenderMarkdown = false };
        if (language is not null) {
            content = new VStack(new TextBlock(Files.FileReader.Sanitize(language, true)), content);
        }
        _panel = new Border(content) {
            Padding = new Thickness(1, 0, 1, 0),
            HorizontalAlignment = Align.Stretch
        };
        HorizontalAlignment = Align.Stretch;
        AttachChild(_panel);
    }

    protected override int ChildrenCount => 1;
    protected override Visual GetChild(int index) => index == 0 ? _panel : throw new ArgumentOutOfRangeException(nameof(index));

    protected override SizeHints MeasureCore(in LayoutConstraints constraints) {
        var theme = GetTheme();
        if (!ReferenceEquals(theme, _theme)) {
            var foreground = theme.Accent ?? theme.Foreground;
            var background = theme.Surface ?? theme.Background;
            var style = Style.None;
            if (foreground is { } color) {
                style = style.WithForeground(color);
            }
            if (background is { } fill) {
                style = style.WithBackground(fill);
            }
            _panel.SetStyle(BorderStyle.Rounded with { BorderCellStyle = style, BackgroundStyle = style });
            _panel.SetStyle(new TextBlockStyle { Foreground = foreground, Background = background, FillBackground = true });
            _theme = theme;
        }
        _panel.Measure(constraints);
        return _panel.MeasureHints;
    }

    protected override void ArrangeCore(in Rectangle finalRect) => _panel.Arrange(finalRect);
}
