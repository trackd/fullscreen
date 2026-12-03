using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;

namespace fullscreen.Media;

// TextBlock is a single logical line; wrapping it does not preserve hard line breaks.
internal static class MultilineText {
    internal static Visual Create(string text) {
        var lines = new VStack { HorizontalAlignment = Align.Stretch };
        using var reader = new StringReader(Files.FileReader.Sanitize(text, true));
        while (reader.ReadLine() is { } line) {
            lines.Children.Add(new TextBlock(line.Replace("\t", "    ", StringComparison.Ordinal)) {
                MinHeight = 1,
                HorizontalAlignment = Align.Stretch
            });
        }
        if (lines.Children.Count == 0) {
            lines.Children.Add(new TextBlock("") { MinHeight = 1 });
        }
        return lines;
    }
}
