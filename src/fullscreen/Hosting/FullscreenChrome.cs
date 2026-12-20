using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Commands;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Input;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Styling;

namespace fullscreen.Hosting;
/// <summary>One shared close target over the existing first row; consumes no content rows.</summary>
internal sealed class FullscreenChrome : Visual {
    private readonly IFullscreenApp _app;
    private readonly Visual _content;
    private readonly Themes.ThemePalette _palette;
    private readonly Button _close;
    private readonly TerminalDiagnosticsOverlay _diagnostics = new();
    private const string DiagnosticsDetailsCommand = "fullscreen.Diagnostics.Details";
    private Command? _diagnosticsCommand;
    private Visual? _layer;
    private Visual? _diagnosticsFocus;
    private long _diagnosticsUpdated;
    private ITerminalGraphicsPresenter? _diagnosticsPresenter;
    private Charts.ChartRenderer _diagnosticsRenderer;
    internal Rectangle CloseBounds => _close.Bounds;
    internal Rectangle DiagnosticsBounds => _diagnostics.PaintedBounds;
    internal IReadOnlyList<string> DiagnosticsLines => _diagnostics.Lines;

    internal void UpdateDiagnostics(Charts.ChartRenderer requested, ITerminalGraphicsPresenter? graphics) {
        if (App is not { } app) {
            return;
        }
        bool toggled = Charts.TerminalOverlayBounds.ConsumeDebugToggle(app);
        if (toggled) {
            _diagnostics.IsVisible = !_diagnostics.IsVisible;
            app.IsFrameDiagnosticsEnabled = _diagnostics.IsVisible;
            app.RequestFullRender();
        }
        if (!_diagnostics.IsVisible) {
            _diagnostics.Refresh();
            return;
        }
        _diagnosticsFocus = app.FocusedElement;
        BringDiagnosticsToFront();
        long timestamp = System.Diagnostics.Stopwatch.GetTimestamp();
        if (!toggled && ReferenceEquals(graphics, _diagnosticsPresenter) && requested == _diagnosticsRenderer
            && timestamp - _diagnosticsUpdated < System.Diagnostics.Stopwatch.Frequency / 4) {
            return;
        }
        _diagnosticsUpdated = timestamp;
        _diagnosticsPresenter = graphics;
        _diagnosticsRenderer = requested;
        var capabilities = graphics?.Capabilities ?? app.Terminal.Graphics.Capabilities;
        var pixels = graphics is Charts.SixelChartPresenter sixel ? sixel.PixelMetrics : capabilities.PixelMetrics;
        string geometry = pixels is { } size
            ? $"cell {size.CellPixelWidth}x{size.CellPixelHeight}px; surface {size.WindowPixelWidth}x{size.WindowPixelHeight}px"
            : "pixel geometry unavailable";
        string actual = graphics switch {
            null => "Native",
            Charts.SixelChartPresenter { ImagesOnly: true } => "Native",
            Charts.SixelChartPresenter => "Sixel",
            Charts.RegisChartPresenterPrototype => "Regis",
            _ => graphics.GetType().Name
        };
        _diagnostics.TerminalDetails = $"{app.Terminal.Size.Columns}x{app.Terminal.Size.Rows} cells · {Safe(Environment.GetEnvironmentVariable("TERM_PROGRAM"))}";
        _diagnostics.GraphicsDetails = $"{requested} -> {actual}; source={Safe(capabilities.DetectionSource)}";
        int kitty = 0, inline = 0, sixelImages = 0;
        foreach (var visual in _content.EnumerateVisualsDepthFirst()) {
            if (visual is not Files.ImagePreview { Payload: not null } image) {
                continue;
            }
            switch (image.ActualProtocol) {
                case XenoAtom.Terminal.TerminalGraphicsProtocol.Kitty:
                    kitty++;
                    break;
                case XenoAtom.Terminal.TerminalGraphicsProtocol.ITerm2:
                    inline++;
                    break;
                case XenoAtom.Terminal.TerminalGraphicsProtocol.Sixel:
                    sixelImages++;
                    break;
            }
        }
        _diagnostics.ImageDetails = kitty + inline + sixelImages == 0 ? "none ready" : $"Kitty {kitty}  ·  Inline {inline}  ·  Sixel {sixelImages} ready";
        if (graphics is Charts.SixelChartPresenter { Probe: { } probe } && probe.KittyTransfer() == true) {
            _diagnostics.ImageDetails += $" · placeholders {probe.Supports(XenoAtom.Terminal.TerminalKittyGraphicsFeatures.UnicodePlaceholders) switch { true => "supported", false => "unsupported", null => "unknown" }}";
        }
        _diagnostics.GeometryDetails = geometry + (graphics is Charts.SixelChartPresenter { UsesFallbackMetrics: true } ? " (8x16 fallback)" : "");
        _diagnostics.Refresh();
    }

    private static string Safe(string? value) =>
        string.IsNullOrEmpty(value) ? "unknown" : string.Create(Math.Min(80, value.Length), value, static (output, source) => {
            for (int index = 0; index < output.Length; index++) {
                output[index] = char.IsControl(source[index]) ? '?' : source[index];
            }
        });

    internal FullscreenChrome(IFullscreenApp app, Themes.ThemePalette palette) {
        _app = app;
        _palette = palette;
        _content = app.Root;
        _close = new Button("×") {
            MinHeight = 1,
            MaxHeight = 1,
            MinWidth = 3,
            MaxWidth = 3
        }.Click(app.RequestClose);
        _close.SetStyle(ButtonStyle.Default with {
            Padding = new(1, 0, 1, 0),
            ShowBorder = false,
            Normal = palette.AccentStyle,
            Hovered = palette.Hot,
            Pressed = palette.Selected,
            Focused = palette.Hot | TextStyle.Underline
        });
        HorizontalAlignment = Align.Stretch;
        VerticalAlignment = Align.Stretch;
        AttachChild(_content);
        AttachChild(_close);
        if (app is Editing.CodeEditorApp editor) {
            AddHandler(TextInputEvent, (_, e) => editor.OnEditorTextInput(e), true);
            AddHandler(KeyDownEvent, (_, e) => { if (e.Key != TerminalKey.Escape) editor.OnEditorKeyDown(e); }, true);
        }
    }

    // Modal windows live in the app window layer (our parent) and scope hit-testing
    // to themselves; preview pointer presses there so the close target stays live.
    protected override void OnAttachedToApp(TerminalApp app) {
        base.OnAttachedToApp(app);
        app.Root.SetStyle(_palette.Controls);
        _layer = Parent;
        Charts.TerminalOverlayBounds.Register(app, _diagnostics);
        _layer?.PointerPressedRouted += OnLayerPointerPressed;
        _layer?.KeyDownRouted += OnLayerKeyDown;
        _diagnosticsCommand = new Command {
            Id = DiagnosticsDetailsCommand,
            LabelMarkup = "Expand diagnostics details",
            Gesture = new KeyGesture(TerminalKey.F12, TerminalModifiers.Shift),
            Presentation = CommandPresentation.None,
            CanExecute = _ => _diagnostics.IsVisible,
            IsVisible = _ => _diagnostics.IsVisible,
            ConsumesGestureWhenUnavailable = false,
            Execute = _ => {
                _diagnostics.ToggleDetails();
                BringDiagnosticsToFront();
            }
        };
        // Scoped command routing climbs through the root even when a modal disables global commands.
        app.Root.AddCommand(_diagnosticsCommand);
        if (_layer is WindowLayer layer) {
            layer.AddWindow(_diagnostics);
        }
    }

    protected override void OnDetachedFromApp(TerminalApp app) {
        _layer?.PointerPressedRouted -= OnLayerPointerPressed;
        _layer?.KeyDownRouted -= OnLayerKeyDown;
        if (_diagnosticsCommand is not null) {
            app.Root.Commands.Remove(_diagnosticsCommand);
            _diagnosticsCommand = null;
        }
        if (_layer is WindowLayer layer) {
            layer.RemoveWindow(_diagnostics);
        }
        _layer = null;
        Charts.TerminalOverlayBounds.Unregister(app);
        base.OnDetachedFromApp(app);
    }

    private void OnLayerKeyDown(object? sender, KeyEventArgs e) {
        if (e.Handled || e.RoutingPhase == RoutingPhase.Preview || e.Key != TerminalKey.Escape) { return; }
        for (Visual? visual = App?.FocusedElement; visual is not null; visual = visual.Parent) {
            if (visual is Dialog dialog) {
                e.Handled = true;
                dialog.Close();
                return;
            }
        }
    }

    private void OnLayerPointerPressed(object? sender, PointerEventArgs e) {
        if (!e.Handled && e.RoutingPhase == RoutingPhase.Preview
            && e.RawEvent?.Button == XenoAtom.Terminal.TerminalMouseButton.Left && _diagnostics.HandlePointer(e)) {
            e.Handled = true;
            if (_diagnosticsFocus is { IsVisible: true, IsEnabled: true } focus && App is { } app && focus.App == app && app.FocusedElement != focus) {
                app.Focus(focus);
            }
            BringDiagnosticsToFront();
            return;
        }
        if (e.Handled
            || e.RoutingPhase != RoutingPhase.Preview
            || e.RawEvent?.Button != XenoAtom.Terminal.TerminalMouseButton.Left
            || ReferenceEquals(e.OriginalSource, _close)
            || !_close.IsVisible
            || !_close.Bounds.Contains(e.UiX, e.UiY)) {
            return;
        }
        e.Handled = true;
        _app.RequestClose();
    }

    private void BringDiagnosticsToFront() {
        if (_diagnostics.IsVisible && _layer is WindowLayer layer
            && !ReferenceEquals(layer.EnumerateVisualsDepthFirst().LastOrDefault(visual => ReferenceEquals(visual.Parent, layer)), _diagnostics)) {
            layer.RemoveWindow(_diagnostics);
            layer.AddWindow(_diagnostics);
        }
    }


    protected override int ChildrenCount => 2;

    protected override void OnKeyDown(KeyEventArgs e) {
        if (e.Key == TerminalKey.Escape && _app is Editing.CodeEditorApp editor) editor.OnEditorKeyDown(e);
        if (!e.Handled && e.RoutingPhase != RoutingPhase.Preview && e.Key == TerminalKey.Escape) {
            e.Handled = true;
            _app.RequestClose();
        }
    }

    protected override Visual GetChild(int index) =>
        index switch {
            0 => _content,
            1 => _close,
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };
    protected override SizeHints MeasureCore(in LayoutConstraints constraints) {
        _content.Measure(new(constraints.MaxWidth, constraints.MaxHeight));
        _close.Measure(new(3, 1));
        return SizeHints.Flex(new(0, 0), new(100, 40), new(int.MaxValue, int.MaxValue), 1, 1, 1, 1);
    }

    protected override void ArrangeCore(in Rectangle finalRect) {
        _content.Arrange(finalRect);
        int width = Math.Min(3, finalRect.Width);
        _close.Arrange(new(finalRect.Right - width, finalRect.Y, width, Math.Min(1, finalRect.Height)));
    }
}
