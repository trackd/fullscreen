using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using fullscreen.Custom;
using fullscreen.Themes;
using XenoAtom.Terminal;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Collections;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Hosting;
using XenoAtom.Terminal.UI.Rendering;
using XenoAtom.Terminal.UI.Styling;

namespace fullscreen.Designer.Web;

internal sealed class TerminalPreviewSession : IDisposable {
    internal const int MaxTableColumns = 32;
    internal const int MaxTableRows = 64;

    private static readonly Comparer<string> ReverseTableColumnOrder = Comparer<string>.Create(static (left, right) => {
        int comparison = StringComparer.OrdinalIgnoreCase.Compare(right, left);
        return comparison == 0 ? StringComparer.Ordinal.Compare(right, left) : comparison;
    });

    // The pinned XenoAtom package exposes frame stepping internally, like fullscreen's PTY-free tests.
    private static readonly MethodInfo BeginRun = FindStep("BeginRun");
    private static readonly MethodInfo EndRun = FindStep("EndRun");
    private static readonly MethodInfo HandleTerminalEvent = FindStep("HandleTerminalEvent");
    private static readonly MethodInfo TryGetDesiredCursor = FindStep("TryGetDesiredCursor");
    private readonly Dictionary<Visual, string> controlIds = [];
    private readonly Dictionary<string, Visual> visualIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly PreviewOutput output = new();
    private readonly VirtualTerminalBackend backend;
    private readonly TerminalSession terminalSession;
    private readonly TerminalApp app;
    private readonly Action<long?> tick;
    private readonly Visual root;
    private readonly TerminalCanvasFrame canvas;
    private readonly Func<CellBuffer> readBuffer;
    private long capturedVersion = -1;

    internal TerminalPreviewSession(TuiDocument document, int columns, int rows, ThemePalette theme) {
        canvas = new TerminalCanvasFrame(theme.Foreground, theme.Background);
        var styles = new List<(TuiNode Node, Visual Control)>();
        root = new ScrollViewer(new ToastHost(Build(document.Root))) { HorizontalScrollEnabled = false };
        theme.Apply(root);
        foreach (var (_, control) in styles) {
            theme.Apply(control);
        }
        foreach (var (node, control) in styles) {
            TuiVisualFactory.ApplyColors(control, node, theme.Foreground, theme.Background);
        }

        backend = new VirtualTerminalBackend(output, TextWriter.Null, new TerminalSize(columns, rows));
        var terminal = Terminal.Open(backend, new TerminalOptions { ImplicitStartInput = true }, force: true);
        terminalSession = terminal;
        app = new TerminalApp(root, terminal.Instance, new TerminalAppOptions {
            HostKind = TerminalHostKind.Fullscreen,
            EnableMouse = true,
            EnableBracketedPaste = false
        });
        tick = FindStep("Tick").CreateDelegate<Action<long?>>(app);
        readBuffer = TerminalCanvasFrame.ReadBuffer.CreateDelegate<Func<CellBuffer>>(app);
        try {
            BeginRun.Invoke(app, null);
            Frame();
        }
        catch {
            Dispose();
            throw;
        }

        Visual Build(TuiNode node) {
            bool hasBoundValue = document.State.TryGetValue(node.Bind, out var bound);
            object? value = hasBoundValue ? TuiDocument.Plain(bound) : null;
            object? data = hasBoundValue ? value : node.Items.Length > 0 ? node.Items : PreviewSamples.For(node, false);
            string text = value is null ? node.Text : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            var control = TuiVisualFactory.Create(node, value, text, Build, static () => { });
            if (PreviewSamples.IsDesignMarker(node)) {
                control = CreateDesignMarker(node, text, Build);
            }
            else if (!ReferenceEquals(node, document.Root) && PreviewSamples.NeedsChildMarker(node)) {
                control = new Border(new TextBlock($"[{node.Type} · add a child control]"));
            }
            else if (node.Type is "FTable" or "Table" or "DataGridControl") {
                var table = BuildPreviewTable(node.Columns, data);
                if (node.Type == "Table") {
                    NativeTuiControls.Configure(table, node);
                }
                else if (node.Type == "DataGridControl") {
                    NativeTuiControls.ConfigureVisualOptions(table, node);
                }
                control = table;
                if (node.Type == "FTable" && node.Height is not null) {
                    // Give the viewport the fixed height and let the table's border follow its rows.
                    table.VerticalAlignment = Align.Start;
                    control = new ScrollViewer(table) { HorizontalScrollEnabled = false };
                }
            }
            else if (node.Type == "FLogView") {
                control = new LogControl();
                NativeTuiControls.TryApplyPortableState(control, node, data);
            }
            else if (node.Type == "ProgressTaskGroup") {
                control = BuildProgressPreview(data);
                NativeTuiControls.ConfigureVisualOptions(control, node);
            }
            else if (control is not null && NativeTuiControls.Contains(node.Type)) {
                NativeTuiControls.Configure(control, node);
            }
            else if (control is null && NativeTuiControls.Contains(node.Type) && node.Type != "Link") {
                control = NativeTuiControls.BuildVisual(node, Build, static _ => { }, id => visualIds.GetValueOrDefault(id));
                if (control is TreeView tree) {
                    int count = 0;
                    foreach (var item in PreviewItems(data)) {
                        tree.Roots.Add(BuildPreviewTree(item, 0, ref count));
                    }
                }
                else if (control is Canvas canvas) {
                    var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
                    if (node.Height is null) {
                        canvas.MinHeight = Math.Max(canvas.MinHeight, Math.Min(lines.Length, 6));
                    }
                    canvas.Painter(context => {
                        for (int line = 0; line < Math.Min(lines.Length, canvas.Bounds.Height); line++) {
                            context.WriteText(0, line, lines[line]);
                        }
                    });
                }
                else {
                    NativeTuiControls.TryApplyPortableState(control, node, data);
                }
            }
            control ??= CreatePlaceholder(node, text, Build);
            TuiVisualFactory.ApplyLayout(control, node);
            styles.Add((node, control));
            visualIds.Add(node.Id, control);
            controlIds.Add(control, node.Id);
            return control;
        }
    }

    private static Table BuildPreviewTable(string[] columns, object? data) {
        var records = PreviewItems(data);
        if (columns.Length == 0) {
            columns = records.OfType<IDictionary>().FirstOrDefault() is { } first
                ? InferTableColumns(first)
                : ["Value"];
        }
        int columnCount = Math.Min(columns.Length, MaxTableColumns);
        var table = new Table();
        for (int index = 0; index < columnCount; index++) {
            table.HeaderCells.Add(new TextBlock(columns[index]));
        }
        foreach (var record in records.Take(MaxTableRows)) {
            var cells = new VisualList<Visual>(table, nameof(Table.RowCells));
            for (int index = 0; index < columnCount; index++) {
                object? cell = record is IDictionary fields ? fields[columns[index]] : index == 0 ? record : null;
                cells.Add(new TextBlock(Convert.ToString(cell, CultureInfo.InvariantCulture) ?? ""));
            }
            table.RowCells.Add(cells);
        }
        return table;
    }

    private static string[] InferTableColumns(IDictionary record) {
        // Keep only the alphabetically first preview columns, even when dictionary order varies.
        var columns = new PriorityQueue<string, string>(MaxTableColumns, ReverseTableColumnOrder);
        foreach (string column in record.Keys.OfType<string>()) {
            if (columns.Count < MaxTableColumns) {
                columns.Enqueue(column, column);
            }
            else {
                columns.EnqueueDequeue(column, column);
            }
        }
        var ordered = new string[columns.Count];
        for (int index = ordered.Length - 1; index >= 0; index--) {
            ordered[index] = columns.Dequeue();
        }
        return ordered;
    }

    private static object?[] PreviewItems(object? value) => value as object?[] ?? (value is null ? [] : [value]);

    private static VStack BuildProgressPreview(object? data) {
        var tasks = new List<Visual>();
        foreach (var item in PreviewItems(data).Take(64)) {
            var fields = item as IDictionary;
            string label = Convert.ToString(fields?["Label"] ?? fields?["Name"] ?? item, CultureInfo.InvariantCulture) ?? "";
            double value = ReadProgressNumber(fields?["Value"], 0);
            double maximum = ReadProgressNumber(fields?["Maximum"], 100);
            tasks.Add(new TextBlock(label));
            tasks.Add(new ProgressBar(maximum > 0 ? Math.Clamp(value / maximum, 0, 1) : 0));
        }
        if (tasks.Count == 0) {
            tasks.Add(new TextBlock("[ProgressTaskGroup · no tasks]"));
        }
        return new VStack([.. tasks]);
    }

    private static double ReadProgressNumber(object? value, double fallback) =>
        double.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Float,
            CultureInfo.InvariantCulture, out double result) && double.IsFinite(result) ? result : fallback;

    private static TreeNode BuildPreviewTree(object? item, int depth, ref int count) {
        if (++count > 10_000 || depth > 24) {
            throw new ArgumentException("TreeView allows at most 10,000 nodes and 24 levels.");
        }

        var fields = item as IDictionary;
        object? label = fields?["Text"] ?? fields?["Name"] ?? item;
        var node = new TreeNode(new TextBlock(Convert.ToString(label, CultureInfo.InvariantCulture) ?? "")) { Data = item };
        foreach (var child in PreviewItems(fields?["Children"])) {
            node.Children.Add(BuildPreviewTree(child, depth + 1, ref count));
        }
        return node;
    }

    private static Border CreateDesignMarker(TuiNode node, string text, Func<TuiNode, Visual> build) {
        string label = node.Type switch {
            "Backdrop" => "[Backdrop · background layer]",
            "Placeholder" => $"[{text} · reserved space]",
            _ => $"[{node.Type} · opened by the running app]"
        };
        return new Border(new VStack([new TextBlock(label), .. node.Children.Select(build)]));
    }

    private static Visual CreatePlaceholder(TuiNode node, string text, Func<TuiNode, Visual> build) => node.Type switch {
        "Code" or "TextMate" or "Markdown" => new Paragraph(text),
        "Link" => new TextBlock(text),
        _ => new Border(new VStack([new TextBlock($"[{node.Type} · rendered locally]"), .. node.Children.Select(build)]))
    };

    internal bool TryCapture(out TerminalCanvasFrame frame) {
        frame = canvas;
        if (capturedVersion == output.Version) {
            return false;
        }
        canvas.Update(readBuffer());
        capturedVersion = output.Version;
        return true;
    }

    internal (int X, int Y, int Width, int Height)? FindControlBounds(string id) {
        if (!visualIds.TryGetValue(id, out var visual)) {
            return null;
        }
        var bounds = visual.Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0) {
            return null;
        }
        for (var ancestor = visual; ancestor is not null; ancestor = ancestor.Parent) {
            if (!ancestor.IsVisible) {
                return null;
            }
            if (ReferenceEquals(ancestor, root)) {
                return (bounds.X, bounds.Y, bounds.Width, bounds.Height);
            }
        }
        return null;
    }

    internal bool Reveal(TuiNode node, TuiNode selected) {
        bool changed = false;
        RevealPath(node, selected, ref changed);
        return changed;
    }

    private bool RevealPath(TuiNode node, TuiNode selected, ref bool changed) {
        if (node == selected) {
            return true;
        }
        for (int index = 0; index < node.Children.Count; index++) {
            if (!RevealPath(node.Children[index], selected, ref changed)) {
                continue;
            }
            switch (visualIds.GetValueOrDefault(node.Id)) {
                case TabControl tabs when tabs.SelectedIndex != index:
                    tabs.SelectedIndex = index;
                    changed = true;
                    break;
                case ContentSwitcher switcher when switcher.SelectedIndex != index:
                    switcher.SelectedIndex = index;
                    changed = true;
                    break;
                case Collapsible { IsExpanded: false } section:
                    section.IsExpanded = true;
                    changed = true;
                    break;
            }
            return true;
        }
        return false;
    }

    internal IEnumerable<(string Id, string Property)> ClippedControls(TuiNode node, int columns, int rows,
        bool horizontalScroll = false, bool verticalScroll = false) {
        var bounds = FindControlBounds(node.Id);
        if (!horizontalScroll && (node.Width > columns || bounds is { } x && (x.X < 0 || x.X + x.Width > columns || node.Width > x.Width))) {
            yield return (node.Id, "Width");
        }
        else if (!verticalScroll && (node.Height > rows || bounds is { } y && (y.Y < 0 || y.Y + y.Height > rows || node.Height > y.Height))) {
            yield return (node.Id, "Height");
        }
        if (visualIds.GetValueOrDefault(node.Id) is ScrollViewer scroll) {
            horizontalScroll |= scroll.HorizontalScrollEnabled;
            verticalScroll |= scroll.VerticalScrollEnabled;
        }
        foreach (var child in node.Children) {
            foreach (var item in ClippedControls(child, columns, rows, horizontalScroll, verticalScroll)) {
                yield return item;
            }
        }
    }

    internal bool IsNavigationHeader(int column, int row) {
        for (var hit = root.HitTest(column, row); hit is not null; hit = hit.Parent) {
            if (hit is TabControl tabs && tabs.IsEnabled) {
                foreach (var page in tabs.Tabs) {
                    var header = page.Header.Bounds;
                    if (header.Height > 0 && row >= tabs.Bounds.Y && row < header.Y + header.Height) {
                        return true;
                    }
                }
            }
            if (hit is Collapsible { IsEnabled: true, Header: { } heading }) {
                var header = heading.Bounds;
                if (row >= header.Y && row < header.Y + header.Height) {
                    return true;
                }
            }
        }
        return false;
    }

    internal string? FindControl(int column, int row) {
        for (var hit = root.HitTest(column, row); hit is not null; hit = hit.Parent) {
            if (controlIds.TryGetValue(hit, out var id)) {
                return id;
            }
        }
        return null;
    }

    internal LayoutDropPoint FindDropControl(double column, double row) {
        for (var hit = root.HitTest((int)column, (int)row); hit is not null; hit = hit.Parent) {
            if (controlIds.TryGetValue(hit, out var id)) {
                var bounds = hit.Bounds;
                return new(id, (column - bounds.X) / Math.Max(1, bounds.Width),
                    (row - bounds.Y) / Math.Max(1, bounds.Height), FromCanvas: true);
            }
        }

        return new("", .5, .5, FromCanvas: true);
    }

    internal void Send(TerminalEvent input) {
        HandleTerminalEvent.Invoke(app, [input]);
        Frame();
    }

    internal bool FocusAcceptsText => app.FocusedElement is TextEditorBase;

    internal void Resize(int columns, int rows) {
        capturedVersion = -1;
        var size = new TerminalSize(columns, rows);
        backend.SetSize(size);
        Send(new TerminalResizeEvent { Size = size });
    }

    internal (int X, int Y)? Cursor() {
        object?[] position = [0, 0];
        return TryGetDesiredCursor.Invoke(app, position) is true ? ((int)position[0]!, (int)position[1]!) : null;
    }

    internal void Frame() => tick(null);

    // The preview reads cells from TerminalApp, so the ANSI output only signals a changed frame.
    private sealed class PreviewOutput : TextWriter {
        internal long Version { get; private set; }
        public override Encoding Encoding => Encoding.UTF8;
        public override void Write(char value) => Version++;
        public override void Write(string? value) => Version++;
        public override void Write(ReadOnlySpan<char> buffer) => Version++;
    }

    private static MethodInfo FindStep(string name) =>
        typeof(TerminalApp).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)
        ?? throw new InvalidOperationException($"XenoAtom frame stepping method '{name}' is unavailable.");

    public void Dispose() {
        try {
            EndRun.Invoke(app, null);
        }
        finally {
            try {
                app.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
            finally {
                terminalSession.Dispose();
            }
        }
    }
}
