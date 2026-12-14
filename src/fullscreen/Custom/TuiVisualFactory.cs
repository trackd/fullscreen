using System.Globalization;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Styling;

namespace fullscreen.Custom;

internal static class TuiVisualFactory {
    internal static Visual? Create(
        TuiNode node,
        object? value,
        string text,
        Func<TuiNode, Visual> build,
        Action buttonClicked
    ) => node.Type switch {
        "VStack" => new VStack([.. node.Children.Select(build)]) { Spacing = node.Spacing },
        "HStack" => new HStack([.. node.Children.Select(build)]) { Spacing = node.Spacing },
        "Border" => new Border(node.Children.Count == 0 ? new TextBlock("") : build(node.Children[0])),
        "Tabs" => new TabControl([.. node.Children.Select(child => new TabPage(
            new TextBlock(child.TabTitle.Length == 0 ? child.Id : child.TabTitle), build(child)))]),
        "Text" => new TextBlock(text),
        "TextBox" => new TextBox(text),
        "TextArea" => new TextArea(text) {
            MinHeight = node.Height ?? 4,
            MaxHeight = node.Height ?? 4,
            AcceptTab = false
        },
        "Button" => new Button(node.Children.Count == 0 ? new TextBlock(node.Text) : build(node.Children[0])).Click(buttonClicked),
        "CheckBox" => new CheckBox(node.Text, value is null ? node.Checked : Convert.ToBoolean(value, CultureInfo.InvariantCulture)),
        "Select" => new Select<string>(node.Items, node.Items.Length == 0 ? -1 : Math.Max(0, Array.IndexOf(node.Items, text))),
        "Progress" => new ProgressBar(value is null ? node.Value : Math.Clamp(Convert.ToDouble(value, CultureInfo.InvariantCulture), 0, 1)),
        "Rule" => new Rule(),
        _ => null
    };

    internal static void ApplyLayout(Visual control, TuiNode node) {
        if (node.Width is { } width) {
            control.MinWidth = width;
            control.MaxWidth = width;
        }
        if (node.Height is { } height) {
            control.MinHeight = height;
            control.MaxHeight = height;
        }
        control.IsEnabled = node.Enabled;
        control.HorizontalAlignment = control is Popup ? Align.Stretch : Enum.Parse<Align>(node.HorizontalAlignment, true);
        control.VerticalAlignment = control is Popup ? Align.Stretch : Enum.Parse<Align>(node.VerticalAlignment, true);
    }

    internal static void ApplyColors(Visual control, TuiNode node, Color foreground, Color background) {
        if (node.Foreground.Length == 0 && node.Background.Length == 0 && !node.Bold) {
            return;
        }
        foreground = ReadColor(node.Foreground) ?? foreground;
        background = ReadColor(node.Background) ?? background;
        var basis = control.GetTheme();
        control.SetStyle(new Theme {
            Foreground = foreground,
            Background = background,
            Surface = background,
            SurfaceAlt = basis.SurfaceAlt,
            PopupSurface = basis.PopupSurface,
            ControlFill = background,
            ControlFillHover = basis.ControlFillHover,
            ControlFillPressed = basis.ControlFillPressed,
            InputFill = background,
            InputFillFocused = basis.InputFillFocused,
            Border = basis.Border,
            FocusBorder = basis.FocusBorder,
            Accent = basis.Accent,
            Selection = basis.Selection,
            Disabled = basis.Disabled,
            Primary = basis.Primary,
            Success = basis.Success,
            Warning = basis.Warning,
            Error = basis.Error,
            Muted = basis.Muted
        });
        control.SetStyle(new TextBlockStyle {
            Foreground = foreground,
            Background = background,
            FillBackground = node.Background.Length > 0,
            TextStyle = node.Bold ? TextStyle.Bold : TextStyle.None
        });
    }

    internal static Color? ReadColor(string value) =>
        value.Length == 0 ? null : Color.Rgb(
            Convert.ToByte(value.Substring(1, 2), 16),
            Convert.ToByte(value.Substring(3, 2), 16),
            Convert.ToByte(value.Substring(5, 2), 16)
        );
}
