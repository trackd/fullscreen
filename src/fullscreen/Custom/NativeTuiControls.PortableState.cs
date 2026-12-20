using System.Collections;
using System.Globalization;
using System.Text.Json;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Collections;
using XenoAtom.Terminal.UI.Controls;

namespace fullscreen.Custom;

internal static partial class NativeTuiControls {
    internal static bool TryApplyPortableState(Visual visual, TuiNode node, object? value,
        Func<object?, object?>? unwrap = null, Func<object?, string, object?>? readMember = null) {
        switch (visual) {
            case Markup markup:
                markup.Text = value is null ? node.Text : Text(value);
                return true;
            case Paragraph paragraph:
                paragraph.Text = value is null ? node.Text : Text(value);
                return true;
            case TextBlock text:
                text.Text = value is null ? node.Text : Text(value);
                return true;
            case TextFiglet figlet:
                figlet.Text = value is null ? node.Text : Text(value);
                return true;
            case MaskedInput input:
                input.Value = value is null ? node.Text : Text(value);
                return true;
            case PromptEditor prompt:
                prompt.Text = value is null ? node.Text : Text(value);
                return true;
            case CodeEditor editor:
                editor.Text = value is null ? node.Text : Text(value);
                return true;
            case NumberBox<double> number:
                if (value is not null) {
                    number.Value = Number(value);
                }

                return true;
            case Slider<double> slider:
                if (value is not null) {
                    slider.Value = Number(value);
                }

                return true;
            case Switch toggle:
                if (value is not null) {
                    toggle.IsOn = Convert.ToBoolean(value, CultureInfo.InvariantCulture);
                }

                return true;
            case RadioButton radio:
                if (value is not null) {
                    radio.IsChecked = Convert.ToBoolean(value, CultureInfo.InvariantCulture);
                }

                return true;
            case ColorPicker picker:
                if (value is not null) {
                    picker.Value = value is Color color ? color : (Color)ConvertValue(JsonSerializer.SerializeToElement(Text(value), TuiJson.Layout.String), typeof(Color))!;
                }

                return true;
            case ProgressBar progress:
                if (value is not null) {
                    progress.Value = Math.Clamp(Number(value), 0, 1);
                }

                return true;
            case ContentSwitcher content:
                if (value is not null) {
                    content.SelectedIndex = Convert.ToInt32(value, CultureInfo.InvariantCulture);
                }

                return true;
            case TabControl tabs:
                if (value is not null) {
                    tabs.SelectedIndex = Convert.ToInt32(value, CultureInfo.InvariantCulture);
                }

                return true;
            case Collapsible section:
                if (value is not null) {
                    section.IsExpanded = Convert.ToBoolean(value, CultureInfo.InvariantCulture);
                }

                return true;
            case HScrollBar scroll:
                if (value is not null) {
                    scroll.Value = Convert.ToInt32(value, CultureInfo.InvariantCulture);
                }

                return true;
            case VScrollBar scroll:
                if (value is not null) {
                    scroll.Value = Convert.ToInt32(value, CultureInfo.InvariantCulture);
                }

                return true;
            case EnumSelect<DayOfWeek> select:
                if (value is not null) {
                    select.Value = Enum.Parse<DayOfWeek>(Text(value), true);
                }

                return true;
            case DataPresenter<object> presenter:
                presenter.Value = value ?? node.Text;
                return true;
            case LogControl logs:
                logs.Clear();
                foreach (var line in Items(value)) {
                    logs.AppendLine(Text(line));
                }

                return true;
            case DocumentFlow flow:
                flow.Items.Clear();
                foreach (var item in Items(value)) {
                    flow.Items.Add(new() {
                        Content = new FlowDocument().AddParagraph(Text(item))
                    });
                }

                return true;
            case BarChart bars:
                bars.Title = new TextBlock(node.Text);
                bars.Items.Clear();
                foreach (var item in Items(value)) {
                    bars.Items.Add(new(
                        new TextBlock(Text(Member(item, "Label") ?? Member(item, "Name"))),
                        Number(Member(item, "Value") ?? item)
                    ));
                }

                return true;
            case BreakdownChart breakdown:
                breakdown.Title = new TextBlock(node.Text);
                breakdown.Segments.Clear();
                foreach (var item in Items(value)) {
                    breakdown.Segments.Add(new(
                        Number(Member(item, "Value") ?? item),
                        new TextBlock(Text(Member(item, "Label") ?? Member(item, "Name")))
                    ));
                }

                return true;
            case ProgressTaskGroup group:
                group.Tasks.Clear();
                foreach (var item in Items(value)) {
                    group.Tasks.Add(new(new TextBlock(Text(Member(item, "Label") ?? Member(item, "Name")))) {
                        Value = Number(Member(item, "Value") ?? 0),
                        Maximum = Number(Member(item, "Maximum") ?? 100)
                    });
                }

                return true;
            case LineChart line:
                line.Values.Clear();
                foreach (var item in Items(value)) {
                    line.Values.Add(Number(item));
                }

                return true;
            case Sparkline sparkline:
                sparkline.Values.Clear();
                foreach (var item in Items(value)) {
                    sparkline.Values.Add(Number(item));
                }

                return true;
            case ListBox<string> list:
                SetItems(list.Items, value);
                return true;
            case OptionList<string> list:
                SetItems(list.Items, value);
                return true;
            case RadioButtonList<string> list:
                SetItems(list.Items, value);
                return true;
            case SelectionList<string> list:
                list.Items.Clear();
                list.Checked.Clear();
                foreach (var item in Items(value)) {
                    list.AddItem(Text(item));
                }

                return true;
            default:
                return false;
        }

        string Text(object? item) => Convert.ToString(unwrap is null ? item : unwrap(item), CultureInfo.InvariantCulture) ?? "";
        double Number(object? item) => Convert.ToDouble(unwrap is null ? item : unwrap(item), CultureInfo.InvariantCulture);
        object? Member(object? item, string name) =>
            readMember is null ? (item as IDictionary)?[name] : readMember(item, name);
        object?[] Items(object? source) {
            source = unwrap is null ? source : unwrap(source);
            if (source is null) {
                return [];
            }
            if (source is not IEnumerable items || source is string or IDictionary) {
                return [source];
            }
            object?[] result = [.. items.Cast<object?>().Take(10001)];
            if (result.Length > 10000) {
                throw new ArgumentException("Native widget data allows at most 10,000 items per snapshot.");
            }
            return result;
        }

        void SetItems(BindableList<string> target, object? source) {
            target.Clear();
            foreach (var item in Items(source)) {
                target.Add(Text(item));
            }
        }
    }
}
