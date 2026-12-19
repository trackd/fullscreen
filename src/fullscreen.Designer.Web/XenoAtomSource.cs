#if FULLSCREEN_VSCODE_DESIGNER
using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;
using fullscreen.Custom;
using fullscreen.Themes;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Styling;

namespace fullscreen.Designer.Web;

internal sealed partial class XenoAtomSource(TuiDocument document, ThemePalette palette) {
    private readonly StringBuilder source = new();
    private readonly Dictionary<string, string> controls = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Control, string Target)> anchors = [];
    private readonly HashSet<string> searchTargets = new(StringComparer.OrdinalIgnoreCase);
    private int nextId;
    private bool needsInputPalette;
    private bool hasOverlays;
    private bool needsToastHost;
    private bool needsHostBounds;
    private bool usesTableRows;
    private bool usesCommands;
    private bool usesDataGrid;

    internal static string Generate(TuiDocument document, ThemePalette palette) => new XenoAtomSource(document, palette).Generate();

    private string Generate() {
        if (document.Commands.Length != 0) {
            throw new ArgumentException("Remove the fullscreen layout commands before exporting C#.");
        }
        InspectLayout(document.Root);
        source.AppendLine("""
            // Save as a .cs file and run with dotnet run --file <file.cs>.
            bool quit = false;
            Button exitButton = new Button("Exit (Ctrl+Q)").Click(() => quit = true);
            """);
        var arguments = new List<string>();
        var parameters = new List<string>();
        if (!palette.IsDefault) {
            source.AppendLine("Theme palette = CreatePalette();");
            arguments.Add("palette");
            parameters.Add("Theme palette");
        }
        string host = "view";
        if (hasOverlays) {
            source.AppendLine("var actions = new WrapHStack(exitButton);");
            arguments.Add("actions");
            parameters.Add("WrapHStack actions");
        }
        if (needsToastHost) {
            source.AppendLine("var view = new DockLayout { Bottom = actions };")
                .AppendLine("var host = new ToastHost(view);");
            host = "host";
            arguments.Add("host");
            parameters.Add("ToastHost host");
        }
        else if (needsHostBounds) {
            source.AppendLine("var view = new DockLayout { Bottom = actions };");
            arguments.Add("view");
            parameters.Add("Visual view");
        }
        string build = $"BuildUi({string.Join(", ", arguments)})";
        if (needsToastHost || needsHostBounds) {
            source.AppendLine(CultureInfo.InvariantCulture, $"view.Content = {build};");
        }
        else {
            string bottom = hasOverlays ? "actions" : "exitButton";
            source.AppendLine(CultureInfo.InvariantCulture, $"var view = new DockLayout {{ Content = {build}, Bottom = {bottom} }};");
        }
        source.AppendLine(CultureInfo.InvariantCulture, $"{host}.SetStyle({(palette.IsDefault ? "Theme.Default" : "palette")});")
            .AppendLine(CultureInfo.InvariantCulture, $"Terminal.Run({host}, onUpdate: () => quit ? TerminalLoopResult.Stop : TerminalLoopResult.Continue);")
            .AppendLine()
            .AppendLine(CultureInfo.InvariantCulture, $"static Visual BuildUi({string.Join(", ", parameters)})")
            .AppendLine("{");
        if (needsInputPalette) {
            Line("Theme inputPalette = CreateInputPalette();");
        }
        if (searchTargets.Count > 0) {
            Line("var searchLogs = new Dictionary<string, LogControl>(StringComparer.OrdinalIgnoreCase);");
        }
        string root = WriteNode(document.Root);
        foreach (var (control, target) in anchors) {
            Line($"{control}.Anchor = {controls[target]};");
        }
        Line($"return {root};");
        source.AppendLine("}").AppendLine();
        WriteTheme();
        if (searchTargets.Count > 0) {
            source.AppendLine(SearchAdapter);
        }
        return source.Insert(0, WriteImports()).ToString();
    }

    private string WriteImports() {
        var imports = new StringBuilder("""
            #:property TargetFramework=net10.0
            #:package XenoAtom.Terminal.UI@3.13.0

            using XenoAtom.Terminal;
            using XenoAtom.Terminal.UI;

            """);
        if (usesTableRows) {
            imports.AppendLine("using XenoAtom.Terminal.UI.Collections;");
        }
        if (usesCommands) {
            imports.AppendLine("using XenoAtom.Terminal.UI.Commands;");
        }
        imports.AppendLine("using XenoAtom.Terminal.UI.Controls;");
        if (usesDataGrid) {
            imports.AppendLine("using XenoAtom.Terminal.UI.DataGrid;");
        }
        return imports.AppendLine("using XenoAtom.Terminal.UI.Styling;").AppendLine().ToString();
    }

    private void InspectLayout(TuiNode node) {
        needsInputPalette |= palette.IsDefault && node.Type is ("TextBox" or "TextArea");
        hasOverlays |= node.Type is "Dialog" or "Popup" or "CommandPalette" or "Toast" or "SearchReplacePopup";
        needsToastHost |= node.Type == "Toast";
        if (node.Type == "SearchReplacePopup") {
            searchTargets.Add(node.Target);
            needsHostBounds = true;
        }
        foreach (var child in node.Children) {
            InspectLayout(child);
        }
    }

    private string WriteNode(TuiNode node) {
        if (!NativeTuiControls.Contains(node.Type)) {
            throw new ArgumentException($"Replace '{node.Id}' ({node.Type}) with a XenoAtom control before exporting.");
        }
        if (node.CommandIds.Length != 0) {
            throw new ArgumentException($"Clear the fullscreen commands on '{node.Id}' and wire them in C#.");
        }
        var type = NativeTuiControls.TypeOf(node);
        string typeName = type.IsGenericType
            ? $"{node.Type}<{TypeName(type.GetGenericArguments()[0])}>"
            : node.Type;
        var children = node.Children.Select(WriteNode).ToArray();
        object? state = node.Bind.Length > 0 && document.State.TryGetValue(node.Bind, out var bound)
            ? TuiDocument.Plain(bound) : null;
        string text = StringLiteral(node.Type switch {
            "TextBlock" or "TextBox" or "TextArea" or "CodeEditor" or "Markup" or "Paragraph" or "TextFiglet"
                or "PromptEditor" or "ComputedVisual" => Text(state ?? node.Text),
            _ => node.Text
        });
        string body = children.Length switch {
            0 => $"new TextBlock({text})",
            1 => children[0],
            _ => $"new VStack([{string.Join(", ", children)}])"
        };
        string name = $"control{++nextId}";
        controls.Add(node.Id, name);
        string arguments = node.Type switch {
            "VStack" or "HStack" or "WrapVStack" or "WrapHStack" or "ZStack" or "Accordion" or "ContentSwitcher"
                => $"[{string.Join(", ", children)}]",
            "Border" or "Button" or "Center" or "Dialog" or "GridCell" or "Padder" or "Popup" or "ScrollViewer"
                or "Switch" or "Toast" or "ToastHost" or "TooltipHost" or "ValidationPresenter" or "WindowLayer" => body,
            "Group" or "Collapsible" => $"new TextBlock({text}), {body}",
            "ComputedVisual" => $"() => {body}",
            "HSplitter" or "VSplitter" => $"{Child(0) ?? "new TextBlock()"}, {Child(1) ?? "new TextBlock()"}",
            "TabControl" => $"[{string.Join(", ", children.Select((child, index) =>
                $"new TabPage({StringLiteral(NodeTabTitle(node.Children[index]))}, {child})"))}]",
            "TextBlock" or "TextBox" or "TextArea" or "CodeEditor" or "Markup" or "Paragraph" or "TextFiglet"
                or "Placeholder" or "PromptEditor" => text,
            "CheckBox" => $"{StringLiteral(node.Text)}, {Literal(Convert.ToBoolean(state ?? node.Checked, CultureInfo.InvariantCulture))}",
            "RadioButton" => $"{StringLiteral(node.Text)}, isChecked: {Literal(Convert.ToBoolean(state ?? node.Checked, CultureInfo.InvariantCulture))}",
            "SearchReplacePopup" => $"new LogSearchTarget(() => searchLogs[{StringLiteral(node.Target)}])",
            _ => ""
        };
        var initializer = new ControlInitializer();
        switch (node.Type) {
            case "VStack" or "HStack":
                initializer.Set("Spacing", Literal(node.Spacing));
                break;
            case "TextArea":
                initializer.Set("MinHeight", "4");
                initializer.Set("MaxHeight", "4");
                initializer.Set("AcceptTab", "false");
                break;
            case "Header" or "Footer":
                initializer.Set("Left", Child(0) ?? body);
                initializer.Set("Center", Child(1) ?? "null");
                initializer.Set("Right", Child(2) ?? "null");
                break;
            case "StatusBar":
                initializer.Set("LeftText", Child(0) ?? body);
                initializer.Set("RightText", Child(1) ?? "null");
                break;
            case "DockLayout":
                initializer.Set("Top", Child(0) ?? "null");
                initializer.Set("Content", Child(1) ?? "null");
                initializer.Set("Bottom", Child(2) ?? "null");
                break;
            case "OptionListItem":
                initializer.Set("Content", body);
                break;
            case "TooltipHost":
                initializer.Set("TooltipContent", $"new TextBlock({text})");
                break;
            case "Spinner":
                initializer.Set("Label", body);
                break;
            case "Dialog":
                initializer.Set("Title", $"new TextBlock({text})");
                initializer.Set("IsModal", "true");
                break;
            case "Popup" when node.Target.Length > 0:
                anchors.Add((name, node.Target));
                break;
            case "Link":
                initializer.Set("Text", text);
                break;
        }

        AddOptions(node, type, initializer);
        AddInitialProperties(node, type, initializer, state);
        if (node.Width is { } width) {
            initializer.Set("MinWidth", Literal(width));
            initializer.Set("MaxWidth", Literal(width));
        }
        if (node.Height is { } height) {
            initializer.Set("MinHeight", Literal(height));
            initializer.Set("MaxHeight", Literal(height));
        }
        initializer.Set("IsEnabled", Literal(node.Enabled));
        initializer.Set("HorizontalAlignment", $"Align.{Enum.Parse<Align>(node.HorizontalAlignment, true)}");
        initializer.Set("VerticalAlignment", $"Align.{Enum.Parse<Align>(node.VerticalAlignment, true)}");
        Line($"var {name} = {(arguments.Length == 0 ? $"new {typeName}" : $"new {typeName}({arguments})")}");
        Line("{");
        for (int index = 0; index < initializer.Properties.Count; index++) {
            var (property, expression) = initializer.Properties[index];
            string comma = index < initializer.Properties.Count - 1 ? "," : "";
            Line($"    {property} = {expression}{comma}");
        }
        Line("};");
        if (node.Type == "Grid") {
            for (int index = 0; index < children.Length; index++) {
                string child = children[index];
                string cell = node.Children[index].Type == "GridCell" ? child : $"new GridCell({child}) {{ Row = {index} }}";
                Line($"{name}.Cells.Add({cell});");
            }
            WriteGridTracks(node, name);
        }
        if (node.Type == "LogControl" && searchTargets.Contains(node.Id)) {
            Line($"searchLogs.Add({StringLiteral(node.Id)}, {name});");
        }
        WriteInitialState(node, name, state);
        WriteControlStyle(node, name);
        if (node.Close && node.Type == "Button") {
            Line($"_ = {name}.Click(() => {name}.App?.Stop());");
        }
        if (node.Type is "Dialog" or "Popup") {
            Line($"_ = {name}.KeyDown((_, e) =>");
            Line("{");
            Line("    if (e.Key == TerminalKey.Escape)");
            Line("    {");
            Line($"        {name}.Close();");
            Line("        e.Handled = true;");
            Line("    }");
            Line("});");
        }
        if (node.Type is "Dialog" or "CommandPalette" or "Popup" or "Toast" or "SearchReplacePopup") {
            string label = StringLiteral(node.Text.Length > 0 ? node.Text : node.Id);
            WriteOverlayLauncher(node.Type, name, label);
            string placeholder = name + "Placeholder";
            Line($"var {placeholder} = new TextBlock {{ IsVisible = false }};");
            name = placeholder;
        }
        source.AppendLine();
        return name;

        string? Child(int index) => children.ElementAtOrDefault(index);
    }

    private void WriteOverlayLauncher(string type, string name, string label) {
        if (type is "Dialog" or "CommandPalette") {
            Line($"actions.Children.Add(new Button({label}).Click({name}.Show));");
            return;
        }
        Line($"actions.Children.Add(new Button({label}).Click(() =>");
        Line("{");
        switch (type) {
            case "Popup":
                Line($"    {name}.Anchor ??= actions.App?.FocusedElement;");
                Line($"    {name}.Show();");
                break;
            case "Toast":
                Line($"    _ = host.Show(() => {name});");
                break;
            case "SearchReplacePopup":
                string host = needsToastHost ? "host" : "view";
                Line($"    {name}.ArrangeWithin({host}.Bounds);");
                Line($"    _ = {name}.OpenFind();");
                break;
        }
        Line("}));");
    }

    private static void AddOptions(TuiNode node, Type type, ControlInitializer initializer) {
        foreach (var (option, value) in node.Options) {
            if ((node.Type == "Grid" && option is "Rows" or "Columns")
                || (node.Type == "Select" && option.Equals("SelectedIndex", StringComparison.OrdinalIgnoreCase))) {
                continue;
            }
            if (node.Type is "TextBlock" or "Markup" or "Paragraph" or "TextFiglet" or "Link" or "PromptEditor" or "CodeEditor"
                && option.Equals(nameof(TuiNode.Text), StringComparison.OrdinalIgnoreCase)) {
                continue;
            }
            var property = NativeTuiControls.ConfigurableProperties(type)
                .First(candidate => candidate.Name.Equals(option, StringComparison.OrdinalIgnoreCase));
            initializer.Set(property.Name, Literal(NativeTuiControls.ConvertValue(value, property.PropertyType)));
        }
    }

    private void WriteGridTracks(TuiNode node, string name) {
        foreach (var (option, value) in node.Options) {
            if (option is not ("Rows" or "Columns")) {
                continue;
            }
            string collection = option == "Rows" ? "RowDefinitions" : "ColumnDefinitions";
            string propertyName = option == "Rows" ? "Height" : "Width";
            foreach (var length in NativeTuiControls.GridLengths(value)) {
                Line($"{name}.{collection}.Add(new() {{ {propertyName} = new GridLength(GridUnitType.{length.Type}, {Number(length.Value)}) }});");
            }
        }
    }

    private sealed class ControlInitializer {
        internal List<(string Property, string Value)> Properties { get; } = [];

        internal void Set(string property, string value) {
            for (int index = 0; index < Properties.Count; index++) {
                if (Properties[index].Property == property) {
                    Properties.RemoveAt(index);
                    break;
                }
            }
            Properties.Add((property, value));
        }
    }

    private void Line(string line) => source.Append("    ").AppendLine(line);
    private static string NodeTabTitle(TuiNode node) => node.TabTitle.Length > 0 ? node.TabTitle : node.Id;
    private static string StringLiteral(string value) => JsonSerializer.Serialize(value, TuiJson.Layout.String);
    private static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);
    private static string TypeName(Type type) => "global::" + type.FullName!.Replace('+', '.');

    private static string Literal(object? value) => value switch {
        null => "null",
        string text => StringLiteral(text),
        bool flag => flag ? "true" : "false",
        Enum option => Enum.GetName(option.GetType(), option) is { } member
            ? $"{TypeName(option.GetType())}.{member}" : $"({TypeName(option.GetType())}){option.ToString("D")}",
        byte number => number.ToString(CultureInfo.InvariantCulture),
        int number => number.ToString(CultureInfo.InvariantCulture),
        long number => number.ToString(CultureInfo.InvariantCulture) + "L",
        double number => Number(number) + "D",
        float number => number.ToString("R", CultureInfo.InvariantCulture) + "F",
        decimal number => number.ToString(CultureInfo.InvariantCulture) + "M",
        TimeSpan time => $"TimeSpan.FromTicks({time.Ticks}L)",
        Color color => $"Color.RgbA({color.R}, {color.G}, {color.B}, {color.A})",
        Thickness thickness => $"new {TypeName(typeof(Thickness))}({thickness.Left}, {thickness.Top}, {thickness.Right}, {thickness.Bottom})",
        ValidationMessage message when message.Content is TextBlock content =>
            $"new ValidationMessage({Literal(message.Severity)}, new TextBlock({StringLiteral(content.Text ?? "")}))",
        IDictionary fields =>
            $"new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) {{ {string.Join(", ", FieldNames(fields).Select(key => $"[{StringLiteral(key)}] = {Literal(fields[key])}"))} }}",
        object?[] items => $"new object?[] {{ {string.Join(", ", items.Select(Literal))} }}",
        _ => throw new ArgumentException($"No C# literal for {value.GetType().Name}.")
    };

    private const string SearchAdapter = """
        internal sealed class LogSearchTarget(Func<LogControl> find) : ISearchReplaceTarget
        {
            public string Title => "Search log";
            public bool SupportsReplace => false;

            public void SetQuery(in SearchQuery query)
            {
                LogControl log = find();
                log.SearchCaseSensitive = query.CaseSensitive;
                log.SearchWholeWord = query.WholeWord;
                log.SearchRegex = query.UseRegex;
                log.Search(query.Text ?? "");
            }

            public void NextMatch()
            {
                find().GoToNextMatch();
            }

            public void PreviousMatch()
            {
                find().GoToPreviousMatch();
            }

            public int ReplaceCurrent(string replacement)
            {
                return 0;
            }

            public int ReplaceAll(string replacement)
            {
                return 0;
            }

            public string GetStatusText()
            {
                return find().MatchCount + " matches";
            }

            public string? GetErrorText()
            {
                return null;
            }
        }
        """;
}
#endif
