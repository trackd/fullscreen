using System.Collections;
using System.Globalization;
using System.Management.Automation;
using System.Runtime.CompilerServices;
using System.Text.Json;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Collections;
using XenoAtom.Terminal.UI.Commands;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.DataGrid;
using XenoAtom.Terminal.UI.Design;
using XenoAtom.Terminal.UI.Styling;
using XenoAtom.Terminal.UI.Templating;

#pragma warning disable XATUIEXP001 // The control catalog is experimental upstream; NativeCatalogTests pins what we use.

namespace fullscreen.Custom;
/// <summary>Describes a cell edit emitted by a custom TUI data grid.</summary>
/// <param name="Original">The original source object retained for selection output.</param>
/// <param name="Values">The source values used to initialize the object.</param>
public sealed record TuiGridEdit(object? Original, IReadOnlyDictionary<string, object?> Values);
internal static partial class NativeTuiControls {
    private sealed class NativeRows {
        public object[] Originals { get; set; } = [];
        public TextBlock? ComputedText { get; set; }
        public DataGridDataTableDocument? Document { get; set; }
        public Action<TuiGridEdit>? Edited { get; set; }
        public System.Data.DataRowChangeEventHandler? RowChanged { get; set; }
        public DataGridDocumentView? View { get; set; }
    }

    private static readonly ConditionalWeakTable<Visual, NativeRows> RowSnapshots = [];
    internal static Visual Create(
        TuiNode node,
        object? value,
        Func<TuiNode, Visual> build,
        Action<TuiEvent> enqueue,
        Func<string, Visual?> find
    ) {
        var visual = BuildVisual(node, build, enqueue, find,
            static (control, text) => RowSnapshots.GetOrCreateValue(control).ComputedText = text,
            Selection);
        if (visual is DataGridControl) {
            RowSnapshots.GetOrCreateValue(visual).Edited = edit => enqueue(new(node.Id, "Edit", edit));
        }
        Update(visual, node, value ?? (node.Items.Length > 0 ? node.Items : null));
        return visual;
    }

    private static object? Unwrap(object? value) =>
        value is PSObject wrapper && wrapper.BaseObject is not PSCustomObject ? wrapper.BaseObject : value;
    private static object?[] Items(object? value) {
        value = Unwrap(value);
        if (value is null) {
            return [];
        }

        if (value is string || value is IDictionary) {
            return [value];
        }

        object?[] result = value is IEnumerable enumerable ? [.. enumerable.Cast<object?>().Take(10001)] : [value];
        if (result.Length > 10000) {
            throw new ArgumentException("Native widget data allows at most 10,000 items per snapshot.");
        }

        return result;
    }

    private static string Text(object? value) =>
        Convert.ToString(Unwrap(value), CultureInfo.InvariantCulture) ?? "";
    private static double Number(object? value) =>
        Convert.ToDouble(Unwrap(value), CultureInfo.InvariantCulture);
    internal static void Update(Visual visual, TuiNode node, object? value) {
        value = Unwrap(value);
        if (TryApplyPortableState(visual, node, value, Unwrap, Member)) {
            return;
        }
        switch (visual) {
            case Link link:
                if (value is not null) {
                    link.Uri = Text(value);
                }

                break;
            case ComputedVisual computed:
                if (RowSnapshots.TryGetValue(computed, out var computedRows) && computedRows.ComputedText is { } label) {
                    label.Text = value is null ? node.Text : Text(value);
                }

                break;
            case Table table:
                table.HeaderCells.Clear();
                table.RowCells.Clear();
                if (value is null) {
                    break;
                }

                var model = TuiTableData.Create(value, node);
                foreach (string column in model.Columns) {
                    table.HeaderCells.Add(new TextBlock(column));
                }

                foreach (var row in model.Rows) {
                    var cells = new VisualList<Visual>(table, "RowCells");
                    foreach (string cell in row.Cells) {
                        cells.Add(new TextBlock(cell));
                    }

                    table.RowCells.Add(cells);
                }

                break;
            case DataGridControl grid:
                int selectedRow = grid.SelectedRow;
                var currentCell = grid.CurrentCell;
                var oldView = grid.View?.CurrentSnapshot;
                int DocumentRow(int row) => oldView is not null && (uint)row < (uint)oldView.RowCount ? oldView.MapRowToDocument(row) : row;
                int selectedDocumentRow = DocumentRow(selectedRow), currentDocumentRow = DocumentRow(currentCell.Row);
                DataGridSortDescription[] sort = [.. grid.SortDescriptions];
                grid.ReadOnly = !node.Options.ContainsKey("ReadOnly") || node.Options["ReadOnly"].GetBoolean();
                var data = RowSnapshots.GetOrCreateValue(grid);
                DisposeDocument(data);
                data.Document = DataDocument(value ?? Array.Empty<object>(), node, out var originals);
                grid.Document = data.Document;
                data.View = new DataGridDocumentView(data.Document);
                grid.View = data.View;
                if (node.CellRanges.Length > 0 && node.Options.TryGetValue("MaxHeight", out var heightLimit)) {
                    grid.MaxHeight = Math.Min(heightLimit.GetInt32(), Math.Max(2, data.Document.Table.Rows.Count + 2));
                }
                grid.Columns.Clear();
                for (int column = 0; column < data.Document.CurrentSnapshot.ColumnCount; column++) {
                    var info = data.Document.CurrentSnapshot.GetColumn(column);
                    var gridColumn = GridColumn(info, node.CellColors);
                    if (node.CellRanges.Length > 0) {
                        gridColumn.Width = GridLength.Auto;
                    }
                    if (node.CellRanges.Contains(info.Key, StringComparer.OrdinalIgnoreCase) && gridColumn is DataGridColumn<object> rangeColumn) {
                        rangeColumn.Width = GridLength.Star(1);
                        rangeColumn.Sortable = false;
                        rangeColumn.ReadOnlyCellTemplate = new DataTemplate<object>((DataTemplateValue<object> value, in DataTemplateContext context) => {
                            object? record = value.GetValue();
                            double? Read(string name) {
                                object? field = Member(record, name);
                                return double.TryParse(Convert.ToString(field, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number) ? number : null;
                            }
                            return new LatencyRangeCell(Read("Min"), Read("Avg"), Read("Max"), Read("Scale") ?? 200);
                        }, null, null, null);
                    }
                    grid.Columns.Add(gridColumn);
                }
                DataGridSortDescription[] availableSort = [.. sort.Where(description => grid.Columns.Any(column => column.Key == description.ColumnKey && column.Sortable))];
                data.View.SetSortDescriptions(availableSort);

                data.Originals = originals;
                data.RowChanged = (_, e) => {
                    int index = e.Row.Table.Rows.IndexOf(e.Row);
                    var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (System.Data.DataColumn column in e.Row.Table.Columns) {
                        values.Add(column.ColumnName, e.Row[column] is DBNull ? null : e.Row[column]);
                    }

                    data.Edited?.Invoke(new((uint)index < (uint)data.Originals.Length ? data.Originals[index] : null, values));
                };
                data.Document.Table.RowChanged += data.RowChanged;
                if (data.Document.Table.Rows.Count > 0 && currentCell.Row >= 0 && grid.Columns.Count > 0) {
                    grid.CurrentCell = new DataGridCell(ViewRow(currentDocumentRow), Math.Clamp(currentCell.Column, 0, grid.Columns.Count - 1));
                }
                if (data.Document.Table.Rows.Count > 0 && selectedRow >= 0) {
                    grid.SelectedRow = ViewRow(selectedDocumentRow);
                }
                int ViewRow(int documentRow) {
                    int target = Math.Min(documentRow, data.Document.Table.Rows.Count - 1);
                    var snapshot = data.View.CurrentSnapshot;
                    for (int row = 0; row < snapshot.RowCount; row++) {
                        if (snapshot.MapRowToDocument(row) == target) {
                            return row;
                        }
                    }
                    return 0;
                }
                break;
            case TreeView tree:
                if (node.Lazy) {
                    ReplaceLazyTree(tree, value);
                    break;
                }
                tree.Roots.Clear();
                int count = 0;
                var ancestors = new HashSet<object>(ReferenceEqualityComparer.Instance);
                foreach (var item in Items(value)) {
                    tree.Roots.Add(Tree(item, 0, ref count, ancestors));
                }

                break;
            case Canvas canvas:
                string[] lines = (value is null ? node.Text : Text(value)).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
                canvas.Painter(context => {
                    for (int y = 0; y < Math.Min(lines.Length, canvas.Bounds.Height); y++) {
                        context.WriteText(0, y, lines[y]);
                    }
                });
                break;
            default:
                if (value is not null && IsEnumSelect(visual)) {
                    var property = ConfigurableProperties(visual.GetType()).Single(property => property.Name == "Value");
                    property.SetValue(visual, Enum.Parse(property.PropertyType, Text(value), true));
                }
                else if (DesignerControlCatalog.Find(visual.GetType())?.FindProperty("Text") is DesignerProperty<string> text) {
                    text.SetValue(visual, value is null ? node.Text : Text(value));
                }

                break;
        }
    }

    internal static object? Member(object? value, string name) {
        value = Unwrap(value);
        return value is IDictionary dictionary ? dictionary[name] : value is null ? null : PSObject.AsPSObject(value).Properties[name]?.Value;
    }

    private static DataGridDataTableDocument DataDocument(object value, TuiNode node, out object[] originals) {
        var snapshot = TuiTableData.Create(value, node);
        originals = [.. snapshot.Rows.Select(row => row.Original)];
        var table = new System.Data.DataTable {
            Locale = CultureInfo.InvariantCulture
        };
        for (int column = 0; column < snapshot.Columns.Length; column++) {
            Type?[] types = [.. snapshot.Rows.Select(row => Unwrap(row.Values[column])?.GetType())
                .Where(type => type is not null).Distinct().Take(2)];
            Type type = types.Length == 1 && snapshot.Rows.All(row => Unwrap(row.Values[column]) is not null)
                && (types[0]!.IsPrimitive || types[0] == typeof(decimal) || types[0] == typeof(string)
                || types[0] == typeof(DateTime)
                || types[0] == typeof(DateTimeOffset)) ? types[0]! : typeof(object);
            table.Columns.Add(snapshot.Columns[column], type);
        }

        foreach (var row in snapshot.Rows) {
            table.Rows.Add([.. row.Values.Select(value => Unwrap(value) ?? DBNull.Value)]);
        }

        return new DataGridDataTableDocument(table);
    }

    private static DataGridColumn GridColumn(DataGridColumnInfo info, TuiCellColor[] colors) =>
        Type.GetTypeCode(info.ValueType) switch {
            TypeCode.Boolean => GridColumn<bool>(info, colors),
            TypeCode.Byte => GridColumn<byte>(info, colors),
            TypeCode.Int16 => GridColumn<short>(info, colors),
            TypeCode.Int32 => GridColumn<int>(info, colors),
            TypeCode.Int64 => GridColumn<long>(info, colors),
            TypeCode.Single => GridColumn<float>(info, colors),
            TypeCode.Double => GridColumn<double>(info, colors),
            TypeCode.Decimal => GridColumn<decimal>(info, colors),
            TypeCode.DateTime => GridColumn<DateTime>(info, colors),
            TypeCode.String => GridColumn<string>(info, colors),
            _ => GridColumn<object>(info, colors)
        };
    private static void SetCellColors<T>(DataGridColumn<T> column, TuiCellColor[] rules) {
        (double From, Color Color)[] stops = [.. rules.Select(rule => (rule.From,
            Color: (Color)ConvertValue(JsonSerializer.SerializeToElement(rule.Color, TuiJson.Layout.String), typeof(Color))!))];
        Visual Display(DataTemplateValue<T> value, in DataTemplateContext context) {
            var text = Convert.ToString(value.GetValue(), CultureInfo.InvariantCulture) ?? "";
            var cell = new TextBlock(text);
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) && double.IsFinite(number)) {
                Color? foreground = null;
                foreach (var stop in stops) {
                    if (number < stop.From) {
                        break;
                    }
                    foreground = stop.Color;
                }
                if (foreground is { } color) {
                    cell.SetStyle(new TextBlockStyle { Foreground = color });
                }
            }
            return cell;
        }
        column.ReadOnlyCellTemplate = new DataTemplate<T>(Display, null, null, null);
    }
    private static DataGridColumn<T> GridColumn<T>(DataGridColumnInfo info, TuiCellColor[] colors) {
        var column = new DataGridColumn<T> {
            Key = info.Key,
            Header = new TextBlock(info.HeaderText),
            ReadOnly = info.ReadOnly,
            Sortable = true,
            TypedValueAccessor = new BindingAccessor<T>(
                info.Key,
                row => info.Accessor.GetValueAsObject(row) is T value ? value : default!,
                (
                    row,
                    value
                ) => info.Accessor.SetValueAsObject(row, value)
            )
        };
        TuiCellColor[] rules = [.. colors.Where(rule => string.Equals(rule.Column, info.Key, StringComparison.OrdinalIgnoreCase))];
        if (rules.Length > 0) {
            SetCellColors(column, rules);
        }
        return column;
    }
    private static TreeNode Tree(object? value, int depth, ref int count, HashSet<object> ancestors) {
        if (++count > 10000 || depth > 24) {
            throw new ArgumentException("TreeView allows at most 10,000 nodes and 24 levels.");
        }

        object? identity = Unwrap(value);
        if (identity is not null && !ancestors.Add(identity)) {
            throw new ArgumentException("TreeView data contains a cycle.");
        }

        object? label = Member(value, "Text") ?? Member(value, "Name") ?? value;
        var node = new TreeNode(new TextBlock(Text(label))) {
            Data = value
        };
        foreach (var child in Items(Member(value, "Children"))) {
            node.Children.Add(Tree(child, depth + 1, ref count, ancestors));
        }

        if (identity is not null) {
            ancestors.Remove(identity);
        }

        return node;
    }

    internal static bool IsInput(Visual visual) =>
        visual is MaskedInput or PromptEditor or CodeEditor or NumberBox<double> or Slider<double> or Switch
        or RadioButton
        or ColorPicker
        or HScrollBar
        or VScrollBar
        or ContentSwitcher
        or TabControl
        or Collapsible
        || IsEnumSelect(visual);
    internal static object? Selection(Visual visual) =>
        visual switch {
            TreeView tree => tree.SelectedNode?.Data,
            DataGridControl grid => SelectedGridRow(grid),
            SelectionList<string> list => (string[])[.. list.Items.Where((
                _,
                index
            ) => index < list.Checked.Count && list.Checked[index])],
            ListBox<string> list => list.Items.ElementAtOrDefault(list.SelectedIndex),
            OptionList<string> list => list.Items.ElementAtOrDefault(list.SelectedIndex),
            RadioButtonList<string> list => list.Items.ElementAtOrDefault(list.SelectedIndex),
            Select<string> select => select.Items.ElementAtOrDefault(select.SelectedIndex),
            _ => IsEnumSelect(visual) ? EnumValue(visual) : null
        };
    private static object? SelectedGridRow(DataGridControl grid) {
        var view = grid.View?.CurrentSnapshot;
        // Normal clicks/navigation use CurrentCell, while the row anchor uses SelectedRow.
        int selected = grid.SelectedRow >= 0 ? grid.SelectedRow : grid.CurrentCell.Row;
        int index = view is not null && (uint)selected < (uint)view.RowCount ? view.MapRowToDocument(selected) : selected;
        return RowSnapshots.TryGetValue(grid, out var rows) && (uint)index < (uint)rows.Originals.Length ? rows.Originals[index] : null;
    }

    internal static void Dispose(Visual visual) {
        if (RowSnapshots.TryGetValue(visual, out var data)) {
            DisposeDocument(data);
            RowSnapshots.Remove(visual);
        }
    }

    private static void DisposeDocument(NativeRows data) {
        if (data.Document is not { } document) {
            return;
        }

        if (data.RowChanged is not null) {
            document.Table.RowChanged -= data.RowChanged;
        }

        data.View?.Dispose();
        document.Dispose();
        document.Table.Dispose();
        data.Document = null;
        data.RowChanged = null;
        data.View = null;
    }

    internal static object? Read(Visual visual) =>
        visual switch {
            MaskedInput input => input.Value,
            PromptEditor prompt => prompt.Text,
            CodeEditor editor => editor.Text,
            NumberBox<double> number => number.Value,
            Slider<double> slider => slider.Value,
            Switch toggle => toggle.IsOn,
            RadioButton radio => radio.IsChecked,
            ColorPicker picker => (picker.Value.IsRgbLike ? picker.Value : picker.Value.ToRgb()).ToHexString(picker.Value.A != byte.MaxValue),
            HScrollBar scroll => scroll.Value,
            VScrollBar scroll => scroll.Value,
            TabControl tabs => tabs.SelectedIndex,
            ContentSwitcher content => content.SelectedIndex,
            Collapsible section => section.IsExpanded,
            _ => IsEnumSelect(visual) ? EnumValue(visual)?.ToString() : null
        };
}
