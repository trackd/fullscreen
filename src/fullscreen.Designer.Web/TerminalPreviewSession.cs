using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Xml;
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
    private static readonly CellBufferSvgExportOptions ExportOptions = new() {
        CellWidthPx = CellWidth,
        CellHeightPx = CellHeight,
        FontFamilyCss = "'Cascadia Mono', Consolas, monospace",
        AutoCrop = false,
        FillBackground = true
    };

    private readonly Dictionary<Visual, string> controlIds = [];
    private readonly PreviewOutput output = new();
    private readonly VirtualTerminalBackend backend;
    private readonly TerminalSession terminalSession;
    private readonly TerminalApp app;
    private readonly Action<long?> tick;
    private readonly Visual root;
    private string? lastSource;
    private long capturedVersion = -1;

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

        backend = new VirtualTerminalBackend(output, TextWriter.Null, new TerminalSize(columns, rows));
        var terminal = Terminal.Open(backend, new TerminalOptions { ImplicitStartInput = true }, force: true);
        terminalSession = terminal;
        app = new TerminalApp(root, terminal.Instance, new TerminalAppOptions {
            HostKind = TerminalHostKind.Fullscreen,
            EnableMouse = true,
            EnableBracketedPaste = false
        });
        tick = FindStep("Tick").CreateDelegate<Action<long?>>(app);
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

    internal string Capture() {
        if (capturedVersion != output.Version) {
            lastSource = InlineSvg(app.CaptureSvg(ExportOptions));
            capturedVersion = output.Version;
        }
        return lastSource!;
    }

    private static string InlineSvg(string svg) {
        const string svgNamespace = "http://www.w3.org/2000/svg";
        const string xmlNamespace = "http://www.w3.org/XML/1998/namespace";
        using var reader = XmlReader.Create(new StringReader(svg));
        if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "svg" || reader.NamespaceURI != svgNamespace) {
            throw new InvalidDataException("The terminal renderer did not export an SVG root.");
        }

        var result = new StringBuilder(svg.Length);
        using (var writer = XmlWriter.Create(result, new XmlWriterSettings { OmitXmlDeclaration = true })) {
            while (!reader.EOF) {
                switch (reader.NodeType) {
                    case XmlNodeType.Element:
                        if (reader.NamespaceURI != svgNamespace
                            || reader.LocalName is not ("svg" or "rect" or "text")) {
                            reader.Skip();
                            continue;
                        }
                        writer.WriteStartElement(reader.LocalName, svgNamespace);
                        bool empty = reader.IsEmptyElement;
                        while (reader.MoveToNextAttribute()) {
                            if (reader.NamespaceURI.Length == 0 && reader.LocalName is
                                "viewBox" or "width" or "height" or "x" or "y" or "shape-rendering"
                                or "fill" or "opacity" or "class" or "textLength" or "lengthAdjust"
                                or "font-weight" or "font-style" or "text-decoration") {
                                if (reader.LocalName != "fill" || !reader.Value.Contains("url(", StringComparison.OrdinalIgnoreCase)) {
                                    writer.WriteAttributeString(reader.LocalName, reader.Value);
                                }
                            }
                            else if (reader.NamespaceURI == xmlNamespace && reader.LocalName == "space") {
                                writer.WriteAttributeString("xml", "space", xmlNamespace, reader.Value);
                            }
                        }
                        reader.MoveToElement();
                        if (empty) {
                            writer.WriteEndElement();
                        }
                        break;
                    case XmlNodeType.EndElement:
                        writer.WriteFullEndElement();
                        break;
                    case XmlNodeType.Text:
                    case XmlNodeType.Whitespace:
                    case XmlNodeType.SignificantWhitespace:
                        writer.WriteString(reader.Value);
                        break;
                }
                reader.Read();
            }
        }
        return result.ToString();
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
