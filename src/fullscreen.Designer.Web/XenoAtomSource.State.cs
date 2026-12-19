#if FULLSCREEN_VSCODE_DESIGNER
using System.Collections;
using System.Globalization;
using fullscreen.Custom;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Styling;

namespace fullscreen.Designer.Web;

internal sealed partial class XenoAtomSource {
    private static void AddInitialProperties(TuiNode node, Type type, ControlInitializer initializer, object? state) {
        switch (node.Type) {
            case "BarChart" or "BreakdownChart":
                initializer.Set("Title", $"new TextBlock({StringLiteral(node.Text)})");
                break;
            case "MaskedInput":
                initializer.Set("Value", StringLiteral(Text(state ?? node.Text)));
                break;
            case "DataPresenter":
                initializer.Set("Value", Literal(state ?? node.Text));
                break;
            case "ProgressBar" when state is not null || !HasOption(node, "Value"):
                initializer.Set("Value", Number(Math.Clamp(ReadNumber(state, node.Value), 0, 1)));
                break;
            case "DataGridControl" when !HasOption(node, "ReadOnly"):
                initializer.Set("ReadOnly", "true");
                break;
        }
        if (state is null) {
            return;
        }
        string? property = node.Type switch {
            "EnumSelect" or "HScrollBar" or "VScrollBar" or "Slider" or "NumberBox" or "ColorPicker" => "Value",
            "ContentSwitcher" or "TabControl" => "SelectedIndex",
            "Switch" => "IsOn",
            "Link" => "Uri",
            "Collapsible" => "IsExpanded",
            _ => null
        };
        if (property is not null) {
            Type propertyType = NativeTuiControls.ConfigurableProperties(type).First(candidate => candidate.Name == property).PropertyType;
            var json = System.Text.Json.JsonSerializer.SerializeToElement(state, TuiJson.Layout.Object);
            initializer.Set(property, Literal(NativeTuiControls.ConvertValue(json, propertyType)));
        }
    }

    private void WriteInitialState(TuiNode node, string name, object? state) {
        var items = state as object?[] ?? (state is null ? node.Items : [state]);
        switch (node.Type) {
            case "TreeView":
                foreach (var item in items) {
                    Line($"{name}.Roots.Add({Tree(item, 0)});");
                }
                break;
            case "Table" or "DataGridControl":
                WriteRows(node, name, items);
                break;
            case "ListBox" or "OptionList" or "Select" or "RadioButtonList":
                foreach (var item in node.Type == "Select" ? node.Items : items) {
                    Line($"{name}.Items.Add({StringLiteral(Text(item))});");
                }
                if (node.Type == "Select" && node.Items.Length > 0) {
                    var option = node.Options.FirstOrDefault(pair => pair.Key.Equals("SelectedIndex", StringComparison.OrdinalIgnoreCase)).Value;
                    int index = option.ValueKind == System.Text.Json.JsonValueKind.Undefined
                        ? Math.Max(0, Array.IndexOf(node.Items, Text(state ?? node.Text)))
                        : (int)NativeTuiControls.ConvertValue(option, typeof(int))!;
                    Line($"{name}.SelectedIndex = {index};");
                }
                break;
            case "SelectionList":
                foreach (var item in items) {
                    Line($"_ = {name}.AddItem({StringLiteral(Text(item))});");
                }
                break;
            case "LogControl":
                foreach (var item in items) {
                    Line($"{name}.AppendLine({StringLiteral(Text(item))});");
                }
                break;
            case "DocumentFlow":
                foreach (var item in items) {
                    Line($"{name}.Items.Add(new() {{ Content = new FlowDocument().AddParagraph({StringLiteral(Text(item))}) }});");
                }
                break;
            case "BarChart" or "BreakdownChart" or "ProgressTaskGroup":
                foreach (var item in items) {
                    string label = $"new TextBlock({StringLiteral(Text(Field(item, "Label") ?? Field(item, "Name") ?? item))})";
                    string value = Number(ReadNumber(Field(item, "Value") ?? item));
                    Line(node.Type switch {
                        "BarChart" => $"{name}.Items.Add(new({label}, {value}));",
                        "BreakdownChart" => $"{name}.Segments.Add(new({value}, {label}));",
                        _ => $"{name}.Tasks.Add(new({label}) {{ Value = {value}, Maximum = {Number(ReadNumber(Field(item, "Maximum"), 100))} }});"
                    });
                }
                break;
            case "Sparkline" or "LineChart":
                foreach (var item in items) {
                    Line($"{name}.Values.Add({Number(ReadNumber(item))});");
                }
                break;
            case "MenuBar" or "CommandBar" or "CommandPalette":
                usesCommands |= node.Type != "MenuBar" && node.Items.Length > 0;
                for (int index = 0; index < node.Items.Length; index++) {
                    string label = StringLiteral(node.Items[index]);
                    Line(node.Type == "MenuBar"
                        ? $"{name}.Items.Add(new MenuItem({label}, () => {{ /* Add application action. */ }}));"
                        : $"{name}.Commands.Add(new Command {{ Id = {StringLiteral(node.Id + "." + index)}, LabelMarkup = {label}, Presentation = CommandPresentation.CommandBar | CommandPresentation.CommandPalette, Execute = _ => {{ /* Add application action. */ }} }});");
                }
                break;
            case "Canvas":
                string[] lines = Text(state ?? node.Text).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
                if (node.Height is null) {
                    Line($"{name}.MinHeight = Math.Max({name}.MinHeight, {Math.Min(lines.Length, 6)});");
                }
                string linesName = name + "Lines";
                Line($"string[] {linesName} = [{string.Join(", ", lines.Select(StringLiteral))}];");
                Line($"_ = {name}.Painter(context =>");
                Line("{");
                Line($"    int visibleRows = Math.Min({name}.Bounds.Height, {linesName}.Length);");
                Line("    for (int row = 0; row < visibleRows; row++)");
                Line("    {");
                Line($"        context.WriteText(0, row, {linesName}[row]);");
                Line("    }");
                Line("});");
                break;
        }
    }

    private void WriteRows(TuiNode node, string name, object?[] rows) {
        string[] columns = node.Columns.Length > 0 ? node.Columns
            : rows.OfType<IDictionary>().FirstOrDefault() is { } fields ? FieldNames(fields).ToArray() : ["Value"];
        string gridData = name + "Data";
        if (node.Type == "DataGridControl") {
            usesDataGrid = true;
            Line($"var {gridData} = new System.Data.DataTable();");
        }
        else {
            usesTableRows |= rows.Length > 0;
        }
        foreach (string column in columns) {
            Line(node.Type == "Table"
                ? $"{name}.HeaderCells.Add(new TextBlock({StringLiteral(column)}));"
                : $"_ = {gridData}.Columns.Add({StringLiteral(column)}, typeof(object));");
        }
        foreach (var row in rows) {
            var cells = columns.Select((column, index) => row is IDictionary record
                ? record[column] : index == 0 ? row : null);
            if (node.Type == "Table") {
                string cellVisuals = string.Join(", ", cells.Select(cell => $"new TextBlock({StringLiteral(Text(cell))})"));
                Line($"{name}.RowCells.Add(new VisualList<Visual>({name}, nameof(Table.RowCells)) {{ {cellVisuals} }});");
            }
            else {
                Line($"_ = {gridData}.Rows.Add([{string.Join(", ", cells.Select(Literal))}]);");
            }
        }
        if (node.Type == "DataGridControl") {
            string gridDocument = name + "Document";
            Line($"var {gridDocument} = new DataGridDataTableDocument({gridData});");
            Line($"{name}.Document = {gridDocument};");
            Line($"for (int column = 0; column < {gridDocument}.CurrentSnapshot.ColumnCount; column++)");
            Line("{");
            Line($"    DataGridColumnInfo info = {gridDocument}.CurrentSnapshot.GetColumn(column);");
            Line($"    {name}.Columns.Add(new DataGridColumn<object>");
            Line("    {");
            Line("        Key = info.Key,");
            Line("        Header = new TextBlock(info.HeaderText),");
            Line("        ReadOnly = info.ReadOnly,");
            Line("        Sortable = true,");
            Line("        TypedValueAccessor = new BindingAccessor<object>(info.Key,");
            Line("            row => info.Accessor.GetValueAsObject(row)!,");
            Line("            (row, value) => info.Accessor.SetValueAsObject(row, value))");
            Line("    });");
            Line("}");
        }
    }

    private static string Tree(object? item, int depth) {
        if (depth > 24) {
            throw new ArgumentException("TreeView allows at most 24 levels.");
        }
        string expression = $"new TreeNode(new TextBlock({StringLiteral(Text(Field(item, "Text") ?? Field(item, "Name") ?? item))}))";
        if (Field(item, "Children") is object?[] { Length: > 0 } children) {
            string data = Literal(Field(item, "Data") ?? Field(item, "Text") ?? Field(item, "Name"));
            return $"{expression} {{ Data = {data}, Children = {{ {string.Join(", ", children.Select(child => Tree(child, depth + 1)))} }} }}";
        }
        return $"{expression} {{ Data = {Literal(Field(item, "Data") ?? item)} }}";
    }

    private static bool HasOption(TuiNode node, string option) =>
        node.Options.Keys.Contains(option, StringComparer.OrdinalIgnoreCase);
    private static IOrderedEnumerable<string> FieldNames(IDictionary fields) =>
        fields.Keys.Cast<string>().Order(StringComparer.OrdinalIgnoreCase);
    private static object? Field(object? value, string name) => (value as IDictionary)?[name];
    private static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
    private static double ReadNumber(object? value, double fallback = 0) =>
        double.TryParse(Text(value), NumberStyles.Float, CultureInfo.InvariantCulture, out double result) && double.IsFinite(result)
            ? result : fallback;

    private void WriteControlStyle(TuiNode node, string name) {
        bool textInput = node.Type is "TextBox" or "TextArea";
        if (!palette.IsDefault || textInput) {
            Line($"{name}.SetStyle({(palette.IsDefault ? "inputPalette" : "palette")});");
        }
        if (node.Foreground.Length == 0 && node.Background.Length == 0 && !node.Bold) {
            return;
        }
        string foreground = Literal(TuiVisualFactory.ReadColor(node.Foreground) ?? palette.Foreground);
        string background = Literal(TuiVisualFactory.ReadColor(node.Background) ?? palette.Background);
        string basis = palette.IsDefault ? textInput ? "inputPalette" : "Theme.Default" : "palette";
        Line($"{name}.SetStyle(new Theme");
        Line("{");
        Line($"    Foreground = {foreground},");
        Line($"    Background = {background},");
        foreach (string property in new[] { "Surface", "SurfaceAlt", "PopupSurface", "ControlFill", "ControlFillHover", "ControlFillPressed", "InputFill", "InputFillFocused" }) {
            Line($"    {property} = {background},");
        }
        foreach (string property in new[] { "Border", "FocusBorder", "Accent", "Selection", "Disabled", "Primary", "Success", "Warning", "Error", "Muted" }) {
            Line($"    {property} = {basis}.{property},");
        }
        Line("});");
        Line($"{name}.SetStyle(new TextBlockStyle {{ Foreground = {foreground}, Background = {background}, FillBackground = {Literal(node.Background.Length > 0)}, TextStyle = TextStyle.{(node.Bold ? "Bold" : "None")} }});");
    }

    private void WriteTheme() {
        if (palette.IsDefault) {
            if (needsInputPalette) {
                WritePalette("CreateInputPalette");
            }
        }
        else {
            WritePalette("CreatePalette");
        }
    }

    private void WritePalette(string method) {
        source.AppendLine(CultureInfo.InvariantCulture, $"static Theme {method}()")
            .AppendLine("{")
            .AppendLine("    return new()")
            .AppendLine("    {");
        foreach (var (name, value) in ThemeColors.Of(palette.Controls)) {
            if (value is { } color) {
                Line($"    {name} = {Literal(color)},");
            }
        }
        source.AppendLine("    };").AppendLine("}").AppendLine();
    }
}
#endif
