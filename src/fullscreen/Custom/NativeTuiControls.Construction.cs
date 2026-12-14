using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Commands;
using XenoAtom.Terminal.UI.Controls;

namespace fullscreen.Custom;

internal static partial class NativeTuiControls {
    internal static Visual BuildVisual(
        TuiNode node,
        Func<TuiNode, Visual> build,
        Action<TuiEvent> enqueue,
        Func<string, Visual?> find,
        Action<Visual, TextBlock>? setComputedText = null,
        Func<Visual, object?>? select = null
    ) {
        var children = node.Children.Select(build).ToArray();
        Visual? content = null;
        Visual Content() =>
            content ??= children.Length == 0 ? new TextBlock(node.Text) : children.Length == 1 ? children[0] : new VStack(children);
        Visual visual = node.Type switch {
            "ComputedVisual" => new ComputedVisual(Content),
            "HScrollBar" => new HScrollBar(),
            "VScrollBar" => new VScrollBar(),
            "TabControl" => new TabControl([..children.Select((
                child,
                index
            ) => new TabPage(
                node.Children[index].TabTitle.Length == 0 ? node.Children[index].Id : node.Children[index].TabTitle,
                child
            ))]),
            "HSplitter" => new HSplitter(
                children.ElementAtOrDefault(0) ?? new TextBlock(""),
                children.ElementAtOrDefault(1) ?? new TextBlock("")
            ),
            "VSplitter" => new VSplitter(
                children.ElementAtOrDefault(0) ?? new TextBlock(""),
                children.ElementAtOrDefault(1) ?? new TextBlock("")
            ),
            "Collapsible" => new Collapsible(new TextBlock(node.Text), Content()),
            "Table" => new Table(),
            "SearchReplacePopup" => new SearchReplacePopup(new NativeLogSearchTarget(() => find(node.Target) as LogControl ?? throw new ArgumentException("SearchReplacePopup.Target must identify a LogControl."))),
            _ => (Visual)Activator.CreateInstance(TypeOf(node))!
        };

        if (node.Type is not ("ComputedVisual" or "TabControl" or "HSplitter" or "VSplitter" or "Collapsible"
            or "DockLayout")) {
            if (visual.GetType().GetProperty("Children")?.GetValue(visual) is ICollection<Visual> collection) {
                foreach (var child in children) {
                    collection.Add(child);
                }
            }
            else if (visual.GetType().GetProperty("Content") is { CanWrite: true } property
                && property.PropertyType == typeof(Visual)) {
                property.SetValue(visual, Content());
            }
        }

        switch (visual) {
            case ComputedVisual when children.Length == 0:
                setComputedText?.Invoke(visual, (TextBlock)Content());
                break;
            case Grid grid:
                for (int i = 0; i < children.Length; i++) {
                    grid.Cells.Add(children[i] as GridCell ?? new GridCell(children[i]) { Row = i });
                }

                break;
            case Header header:
                header.Left = children.ElementAtOrDefault(0) ?? new TextBlock(node.Text);
                header.Center = children.ElementAtOrDefault(1);
                header.Right = children.ElementAtOrDefault(2);
                break;
            case Footer footer:
                footer.Left = children.ElementAtOrDefault(0) ?? new TextBlock(node.Text);
                footer.Center = children.ElementAtOrDefault(1);
                footer.Right = children.ElementAtOrDefault(2);
                break;
            case StatusBar status:
                status.LeftText = children.ElementAtOrDefault(0) ?? new TextBlock(node.Text);
                status.RightText = children.ElementAtOrDefault(1);
                break;
            case DockLayout dock:
                dock.Top = children.ElementAtOrDefault(0);
                dock.Content = children.ElementAtOrDefault(1);
                dock.Bottom = children.ElementAtOrDefault(2);
                break;
            case Group group:
                group.TopLeftText = new TextBlock(node.Text);
                break;
            case TooltipHost tooltip:
                tooltip.TooltipContent = new TextBlock(node.Text);
                break;
            case Spinner spinner:
                spinner.Label = Content();
                break;
            case Dialog dialog:
                dialog.Title = new TextBlock(node.Text);
                dialog.IsModal = true;
                if (dialog.Content is { } body && !body.EnumerateVisualsDepthFirst().Any(child => child.Focusable)) {
                    dialog.Content = null;
                    dialog.Content = new VStack(body, new Button("Close").Click(() => dialog.Close()));
                }

                dialog.KeyDown((_, e) => {
                    if (e.Key == TerminalKey.Escape) {
                        dialog.Close();
                        e.Handled = true;
                    }
                });
                break;
            case Popup popup:
                if (popup.Content is { } popupBody
                    && !popupBody.EnumerateVisualsDepthFirst().Any(child => child.Focusable)) {
                    popup.Content = null;
                    popup.Content = new VStack(popupBody, new Button("Close").Click(() => popup.Close()));
                }

                popup.KeyDown((_, e) => {
                    if (e.Key == TerminalKey.Escape) {
                        popup.Close();
                        e.Handled = true;
                    }
                });
                break;
            case RadioButton radio:
                radio.Text = new TextBlock(node.Text);
                break;
            case Link link:
                link.Text = node.Text;
                break;
            case OptionList<string> list:
                list.ItemActivated((_, _) => enqueue(new(node.Id, "Submit", select?.Invoke(list))));
                break;
            case PromptEditor prompt:
                prompt.Accepted((_, e) => enqueue(new(node.Id, "Submit", e.Text)));
                break;
            case MenuBar menu:
                foreach (string item in node.Items) {
                    menu.Items.Add(new MenuItem(item, () => enqueue(new(node.Id, "Click", item))));
                }

                break;
            case CommandBar or CommandPalette:
                foreach (string item in node.Items) {
                    visual.Commands.Add(new Command {
                        Id = node.Id +
                        "." + visual.Commands.Count,
                        LabelMarkup = item,
                        Presentation = CommandPresentation.CommandBar | CommandPresentation.CommandPalette,
                        Execute = _ => enqueue(new(node.Id, "Click", item))
                    });
                }

                break;
        }

        if (visual is not SearchReplacePopup) {
            Configure(visual, node);
        }

        return visual;
    }
}
