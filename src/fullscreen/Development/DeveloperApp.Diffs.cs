using System.Globalization;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Layout;

namespace fullscreen.Development;

public sealed partial class DeveloperApp {
    private void ShowDiffFiles(DeveloperOperation operation, string[] files) {
        var list = new ListBox<string> {
            HorizontalAlignment = Align.Stretch,
            MaxHeight = Math.Max(1, Surface.Bounds.Height - 8)
        };
        foreach (string file in files) {
            list.Items.Add(Files.FileReader.Sanitize(file));
        }
        list.SelectedIndex = 0;
        Dialog? dialog = null;
        void Open() {
            if (list.SelectedIndex < 0) {
                return;
            }
            dialog!.Close();
            Execute(operation, list.SelectedIndex.ToString(CultureInfo.InvariantCulture));
        }
        dialog = new Dialog {
            Title = new TextBlock("View file diff"),
            IsModal = true,
            Width = Math.Max(20, Surface.Bounds.Width - 6),
            Content = new VStack(list, new HStack(
                DeveloperButton("Open · Enter", Open),
                DeveloperButton("Cancel · Esc", () => dialog!.Close())))
        };
        dialog.KeyDown((_, e) => {
            if (e.Key == TerminalKey.Escape) {
                dialog.Close();
                AppFocus();
                e.Handled = true;
            }
            else if (e.Key == TerminalKey.Enter && list.HasFocus) {
                Open();
                e.Handled = true;
            }
        });
        dialog.Show();
        Surface.App?.Focus(list);
    }
}
