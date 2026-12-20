using System.Globalization;
using System.Xml.Linq;

namespace fullscreen.Hosting;

internal static class TerminalSvgSnapshot {
    internal static XDocument PrepareText(string svg, int cellHeight) {
        var document = XDocument.Parse(svg);
        var root = document.Root!;
        var ns = root.Name.Namespace;
        var style = root.Element(ns + "style")!;
        // Font size is an em, not a cell's line-box height. Center a smaller em
        // within the row and clip font fallback glyphs to that row.
        style.Value = style.Value
            .Replace($"font-size:{cellHeight}px", $"font-size:{(cellHeight * .75).ToString(CultureInfo.InvariantCulture)}px", StringComparison.Ordinal)
            .Replace("dominant-baseline:text-before-edge", "dominant-baseline:central", StringComparison.Ordinal);
        var definitions = new XElement(ns + "defs");
        var rows = new HashSet<int>();
        foreach (var text in root.Elements(ns + "text")) {
            int y = int.Parse(text.Attribute("y")!.Value, CultureInfo.InvariantCulture);
            text.SetAttributeValue("y", y + cellHeight / 2d);
            text.SetAttributeValue("lengthAdjust", "spacingAndGlyphs");
            string id = "terminal-text-row-" + y.ToString(CultureInfo.InvariantCulture);
            text.SetAttributeValue("clip-path", $"url(#{id})");
            if (rows.Add(y)) {
                definitions.Add(new XElement(ns + "clipPath",
                    new XAttribute("id", id),
                    new XAttribute("clipPathUnits", "userSpaceOnUse"),
                    new XElement(ns + "rect",
                        new XAttribute("x", 0),
                        new XAttribute("y", y),
                        new XAttribute("width", root.Attribute("width")!.Value),
                        new XAttribute("height", cellHeight))));
            }
        }
        root.AddFirst(definitions);
        return document;
    }

    internal static string CorrectText(string svg, int cellHeight) {
        var document = PrepareText(svg, cellHeight);
        var root = document.Root!;
        XElement[] elements = [.. root.Elements(root.Name.Namespace + "text")];
        foreach (var text in elements) {
            // Box drawing characters need the full cell height to join adjacent rows.
            if (text.Value.Any(character => character is >= '\u2500' and <= '\u257f') &&
                text.Value.All(character => character == ' ' || character is >= '\u2500' and <= '\u257f')) {
                text.SetAttributeValue("style", $"font-size:{cellHeight.ToString(CultureInfo.InvariantCulture)}px");
            }
            text.Remove();
            root.Add(text);
        }
        return document.ToString(SaveOptions.DisableFormatting);
    }
}
