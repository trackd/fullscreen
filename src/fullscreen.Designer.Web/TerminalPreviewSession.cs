using System.Globalization;
using System.Reflection;
using System.Text;
using fullscreen.Custom;
using fullscreen.Themes;
using XenoAtom.Terminal;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Hosting;
using XenoAtom.Terminal.UI.Rendering;

namespace Fullscreen.Designer.Web;

internal sealed class TerminalPreviewSession : IDisposable {
    internal const int CellWidth = 9;
    internal const int CellHeight = 18;

    // The pinned XenoAtom package exposes frame stepping internally, like Fullscreen's PTY-free tests.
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

    internal TerminalPreviewSession(TuiDocument document, int columns, int rows) {
        var theme = ThemePalette.Default;
        var styles = new List<(TuiNode Node, Visual Control)>();
        var visualIds = new Dictionary<string, Visual>(StringComparer.OrdinalIgnoreCase);
        root = new ScrollViewer(new ToastHost(Build(document.Root))) { HorizontalScrollEnabled = false };
        theme.Apply(root);
        foreach (var (node, control) in styles) {
            theme.Apply(control);
            TuiVisualFactory.ApplyColors(control, node, theme.Foreground, theme.Background);
            if (control is SearchReplacePopup) {
                NativeTuiControls.Configure(control, node);
            }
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
            object? value = document.State.TryGetValue(node.Bind, out var bound) ? TuiDocument.Plain(bound) : null;
            string text = value is null ? node.Text : Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
            var control = TuiVisualFactory.Create(node, value, text, Build, static () => { });
            bool builtIn = control is not null;
            control ??= NativeTuiControls.Contains(node.Type) && node.Type != "Link"
                ? NativeTuiControls.BuildVisual(node, Build, static _ => { }, id => visualIds.GetValueOrDefault(id))
                : CreatePlaceholder(node, Build);
            if (builtIn && NativeTuiControls.Contains(node.Type)) {
                NativeTuiControls.Configure(control, node);
            }
            if (!builtIn) {
                ApplyPreviewState(control, node, value, text);
            }
            TuiVisualFactory.ApplyLayout(control, node);
            styles.Add((node, control));
            visualIds.Add(node.Id, control);
            controlIds.Add(control, node.Id);
            return control;
        }
    }

    private static Visual CreatePlaceholder(TuiNode node, Func<TuiNode, Visual> build) => node.Type switch {
        "Code" or "TextMate" or "Markdown" => new Paragraph(node.Text),
        "Link" => new TextBlock(node.Text),
        _ => new Border(new VStack([new TextBlock($"[{node.Type}]"), .. node.Children.Select(build)]))
    };

    private static void ApplyPreviewState(Visual control, TuiNode node, object? value, string text) {
        switch (control) {
            case TextBlock label: label.Text = text; break;
            case Paragraph paragraph: paragraph.Text = text; break;
            case Markup markup: markup.Text = text; break;
            case TextFiglet figlet: figlet.Text = text; break;
            case MaskedInput input: input.Value = text; break;
            case PromptEditor prompt: prompt.Text = text; break;
            case LogControl log:
                foreach (string line in node.Items) {
                    log.AppendLine(line);
                }
                break;
            case ListBox<string> list:
                foreach (string item in node.Items) {
                    list.Items.Add(item);
                }
                break;
            case Switch toggle when value is bool flag: toggle.IsOn = flag; break;
            case RadioButton radio when value is bool flag: radio.IsChecked = flag; break;
            case Collapsible section when value is bool flag: section.IsExpanded = flag; break;
        }
    }

    internal string Capture() {
        return "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(app.CaptureSvg(ExportOptions)));
    }

    internal string? FindControl(int column, int row) {
        for (var hit = root.HitTest(column, row); hit is not null; hit = hit.Parent) {
            if (controlIds.TryGetValue(hit, out var id)) {
                return id;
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
