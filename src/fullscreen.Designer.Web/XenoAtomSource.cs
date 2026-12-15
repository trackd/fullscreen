#if FULLSCREEN_VSCODE_DESIGNER
using System.Globalization;
using System.Text;
using System.Text.Json;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

internal static class XenoAtomSource {
    internal static string Generate(TuiDocument document) {
        if (document.Commands.Length != 0) {
            throw new ArgumentException("Remove the fullscreen layout commands before exporting C#.");
        }

        var source = new StringBuilder("""
            #:property TargetFramework=net10.0
            #:package XenoAtom.Terminal.UI@3.10.0

            using XenoAtom.Terminal;
            using XenoAtom.Terminal.UI;
            using XenoAtom.Terminal.UI.Controls;

            // Save as a .cs file and run with dotnet run --file <file.cs>.
            Terminal.Run(BuildUi(), onUpdate: () => TerminalLoopResult.Continue);

            static Visual BuildUi()
            {

            """);
        int nextId = 0;
        string root = WriteNode(document.Root);
        source.Append("    return ").Append(root).AppendLine(";").AppendLine("}");
        return source.ToString();

        string WriteNode(TuiNode node) {
            if (!NativeTuiControls.Contains(node.Type)) {
                throw new ArgumentException($"Replace '{node.Id}' ({node.Type}) with a XenoAtom control before exporting.");
            }
            if (node.Bind.Length != 0 || node.SelectionBind.Length != 0 || node.RangeBind.Length != 0 || node.CommandIds.Length != 0) {
                throw new ArgumentException($"Clear the fullscreen bindings or commands on '{node.Id}' and wire them in C#.");
            }
            if (node.Close) {
                throw new ArgumentException($"Clear Close on '{node.Id}' and wire the exit action in C#.");
            }
            if (node.Foreground.Length != 0 || node.Background.Length != 0 || node.Bold) {
                throw new ArgumentException($"Clear the fullscreen colors or bold style on '{node.Id}' and apply a XenoAtom style in C#.");
            }
            var children = node.Children.Select(WriteNode).ToArray();
            string text = JsonSerializer.Serialize(node.Text);
            string content = children.Length == 0 ? $"new TextBlock({text})" : children[0];
            string arguments = node.Type switch {
                "VStack" or "HStack" => $"[{string.Join(", ", children)}]",
                "Border" or "Button" when children.Length <= 1 => content,
                "TextBlock" or "TextBox" or "TextArea" when children.Length == 0 => text,
                "CheckBox" when children.Length == 0 => $"{text}, {(node.Checked ? "true" : "false")}",
                "Rule" when children.Length == 0 => "",
                "ProgressBar" when children.Length == 0 => node.Value.ToString("R", CultureInfo.InvariantCulture),
                _ => throw new ArgumentException($"C# export does not yet support '{node.Id}' ({node.Type}) with this layout.")
            };
            string name = $"control{++nextId}";
            source.AppendLine(CultureInfo.InvariantCulture, $"    var {name} = new {node.Type}({arguments});");
            if (node.Type is "VStack" or "HStack") {
                source.AppendLine(CultureInfo.InvariantCulture, $"    {name}.Spacing = {node.Spacing};");
            }
            else if (node.Type == "TextArea") {
                source.AppendLine(CultureInfo.InvariantCulture, $"    {name}.MinHeight = 4;")
                    .AppendLine(CultureInfo.InvariantCulture, $"    {name}.MaxHeight = 4;")
                    .AppendLine(CultureInfo.InvariantCulture, $"    {name}.AcceptTab = false;");
            }
            foreach (var (option, value) in node.Options) {
                if (node.Type == "TextBlock" && option.Equals(nameof(TuiNode.Text), StringComparison.OrdinalIgnoreCase)) {
                    // The preview reapplies the layout text after configuring native options.
                    continue;
                }
                var property = NativeTuiControls.ConfigurableProperties(node.Type)
                    .FirstOrDefault(candidate => candidate.Name.Equals(option, StringComparison.OrdinalIgnoreCase));
                string? literal = property?.PropertyType switch {
                    Type type when type == typeof(string) && value.ValueKind == JsonValueKind.String => JsonSerializer.Serialize(value.GetString()),
                    Type type when type == typeof(int) && value.TryGetInt32(out int number) => number.ToString(CultureInfo.InvariantCulture),
                    Type type when type == typeof(bool) && value.ValueKind is JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
                    _ => null
                };
                if (literal is null) {
                    throw new ArgumentException($"C# export does not yet support option '{option}' on '{node.Id}'.");
                }
                source.AppendLine(CultureInfo.InvariantCulture, $"    {name}.{property!.Name} = {literal};");
            }
            if (node.Width is { } width) {
                source.AppendLine(CultureInfo.InvariantCulture, $"    {name}.MinWidth = {width};")
                    .AppendLine(CultureInfo.InvariantCulture, $"    {name}.MaxWidth = {width};");
            }
            if (node.Height is { } height) {
                source.AppendLine(CultureInfo.InvariantCulture, $"    {name}.MinHeight = {height};")
                    .AppendLine(CultureInfo.InvariantCulture, $"    {name}.MaxHeight = {height};");
            }
            source.AppendLine(CultureInfo.InvariantCulture, $"    {name}.IsEnabled = {(node.Enabled ? "true" : "false")};");
            source.AppendLine(CultureInfo.InvariantCulture, $"    {name}.HorizontalAlignment = Align.{Alignment(node.HorizontalAlignment)};");
            source.AppendLine(CultureInfo.InvariantCulture, $"    {name}.VerticalAlignment = Align.{Alignment(node.VerticalAlignment)};");
            source.AppendLine();
            return name;
        }
    }

    private static string Alignment(string value) =>
        Enum.Parse<XenoAtom.Terminal.UI.Align>(value, true).ToString();
}
#endif
