using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Xml.Linq;
using fullscreen.Custom;
using fullscreen.Themes;
using XenoAtom.Terminal;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Collections;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Hosting;
using XenoAtom.Terminal.UI.Rendering;

namespace fullscreen.Designer.Web;

internal sealed class TerminalPreviewSession : IDisposable {
    internal const int CellWidth = 10;
    internal const int CellHeight = 20;

    // The pinned XenoAtom package exposes frame stepping internally, like fullscreen's PTY-free tests.
    private static readonly MethodInfo BeginRun = FindStep("BeginRun");
    private static readonly MethodInfo Tick = FindStep("Tick");
    private static readonly MethodInfo EndRun = FindStep("EndRun");
    private static readonly MethodInfo HandleTerminalEvent = FindStep("HandleTerminalEvent");
    private static readonly MethodInfo TryGetDesiredCursor = FindStep("TryGetDesiredCursor");
    private static readonly CellBufferSvgExportOptions ExportOptions = new() {
        CellWidthPx = CellWidth,
        CellHeightPx = CellHeight,
        FontFamilyCss = "'Cascadia Mono', Consolas, monospace",
        AutoCrop = false,
        FillBackground = true
    };

    private readonly Dictionary<Visual, string> controlIds = [];
    private readonly InMemoryTerminalBackend backend;
    private readonly TerminalSession terminalSession;
    private readonly TerminalApp app;
    private readonly Visual root;
    private string? lastSvg;
    private string? lastSource;

    internal TerminalPreviewSession(TuiDocument document, int columns, int rows, ThemePalette theme) {
        var styles = new List<(TuiNode Node, Visual Control)>();
        var visualIds = new Dictionary<string, Visual>(StringComparer.OrdinalIgnoreCase);
        root = new ScrollViewer(new ToastHost(Build(document.Root))) { HorizontalScrollEnabled = false };
        theme.Apply(root);
        foreach (var (_, control) in styles) {
            theme.Apply(control);
        }
        foreach (var (node, control) in styles) {
            TuiVisualFactory.ApplyColors(control, node, theme.Foreground, theme.Background);
        }

        backend = new InMemoryTerminalBackend(new TerminalSize(columns, rows));
        var terminal = Terminal.Open(backend, new TerminalOptions { ImplicitStartInput = true }, force: true);
        terminalSession = terminal;
        app = new TerminalApp(root, terminal.Instance, new TerminalAppOptions {
            HostKind = TerminalHostKind.Fullscreen,
            EnableMouse = true,
            EnableBracketedPaste = false
        });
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
                ? [.. first.Keys.OfType<string>().Order(StringComparer.OrdinalIgnoreCase)]
                : ["Value"];
        }
        var table = new Table();
        foreach (string column in columns) {
            table.HeaderCells.Add(new TextBlock(column));
        }
        foreach (var record in records.Take(64)) {
            var cells = new VisualList<Visual>(table, nameof(Table.RowCells));
            for (int index = 0; index < columns.Length; index++) {
                object? cell = record is IDictionary fields ? fields[columns[index]] : index == 0 ? record : null;
                cells.Add(new TextBlock(Convert.ToString(cell, CultureInfo.InvariantCulture) ?? ""));
            }
            table.RowCells.Add(cells);
        }
        return table;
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

    internal string Capture() {
        string svg = app.CaptureSvg(ExportOptions);
        if (svg != lastSvg) {
            lastSvg = svg;
            lastSource = InlineSvg(svg);
        }
        return lastSource!;
    }

    private static string InlineSvg(string svg) {
        var root = XElement.Parse(svg, LoadOptions.PreserveWhitespace);
        foreach (var element in root.DescendantsAndSelf().ToArray()) {
            if (element.Name.NamespaceName != "http://www.w3.org/2000/svg"
                || element.Name.LocalName is not ("svg" or "g" or "rect" or "text" or "tspan" or "line" or "path" or "defs" or "clipPath")) {
                element.Remove();
                continue;
            }
            foreach (var attribute in element.Attributes().ToArray()) {
                string name = attribute.Name.LocalName;
                if (name.StartsWith("on", StringComparison.OrdinalIgnoreCase) || name is "href" or "src"
                    || attribute.Value.Contains("url(", StringComparison.OrdinalIgnoreCase) && name != "clip-path") {
                    attribute.Remove();
                }
            }
        }
        return root.ToString(SaveOptions.DisableFormatting);
    }

    internal string? FindControl(int column, int row) {
        for (var hit = root.HitTest(column, row); hit is not null; hit = hit.Parent) {
            if (controlIds.TryGetValue(hit, out var id)) {
                return id;
            }
        }
        return null;
    }

    internal (string Id, double Vertical)? FindDropControl(int column, double row) {
        for (var hit = root.HitTest(column, (int)row); hit is not null; hit = hit.Parent) {
            if (controlIds.TryGetValue(hit, out var id)) {
                var bounds = hit.Bounds;
                return (id, (row - bounds.Y) / Math.Max(1, bounds.Height));
            }
        }

        return null;
    }

    internal void Send(TerminalEvent input) {
        HandleTerminalEvent.Invoke(app, [input]);
        Frame();
    }

    internal bool FocusAcceptsText => app.FocusedElement is TextEditorBase;

    internal void Resize(int columns, int rows) {
        var size = new TerminalSize(columns, rows);
        backend.SetSize(size);
        Send(new TerminalResizeEvent { Size = size });
    }

    internal (int X, int Y)? Cursor() {
        object?[] position = [0, 0];
        return TryGetDesiredCursor.Invoke(app, position) is true ? ((int)position[0]!, (int)position[1]!) : null;
    }

    internal void Frame() => Tick.Invoke(app, [null]);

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
