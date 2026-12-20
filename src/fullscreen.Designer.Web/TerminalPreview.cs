using System.Runtime.InteropServices.JavaScript;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using XenoAtom.Terminal;
using fullscreen.Custom;
using static NetWasm.UI.Html;

namespace fullscreen.Designer.Web;

public partial class TerminalPreview {
    public required App Owner { get; init; }
    private readonly Signal<bool> shown = new(false);
    private readonly Signal<int> frameVersion = new(0);

    private string Json => Owner.json;
    private string Title => Owner.document.Title;
    private int Columns => Owner.columns;
    private int Rows => Owner.rows;
    private int CellWidth => Owner.cellWidth;
    private int CellHeight => Owner.cellHeight;
    private string Theme => Owner.previewTheme;
    private bool Interactive => Owner.interactWithPreview;
    private TuiNode Selected => Owner.selected;
    private TuiNode LayoutRoot => Owner.document.Root;
    private bool ShowLayoutGuides => Owner.showLayoutGuides;
    private bool DragActive => Owner.DragActive;
    private bool WatchProblems => Owner.showProblems;

    partial void OnInit() {
        App.Preview = this;
        _ = new Effect(() => Guard(Update));
        SetInterval(() => Guard(RefreshFrame), 125);
        OnCleanup(() => {
            if (App.Preview == this) App.Preview = null;
            ResetSession();
        });
    }

    private static void Guard(Action action) {
        try { action(); }
        catch (Exception error) when (error is not OutOfMemoryException) { Browser.Report(error.ToString()); }
        finally { Browser.ReleaseContext(); }
    }

    internal void Pointer(string name, PreviewMouse mouse) => Guard(() => {
        switch (name) {
            case "click": SelectControl(mouse); break;
            case "mousedown": MouseDown(mouse); break;
            case "mouseup": MouseUp(mouse); break;
            case "mousemove": MouseMove(mouse); break;
            case "mouseleave": ClearHover(); break;
            case "wheel": Wheel(mouse); break;
            case "dragstart": StartDrag(); break;
            case "dragend": FinishDrag(); break;
            case "dragover": PreviewDrop(mouse); break;
            case "dragleave": ClearDropPreview(); break;
            case "drop": DropOnFrame(mouse); break;
        }
    });
    internal void Key(PreviewKey key) => Guard(() => KeyDown(key));

    private TerminalPreviewSession? Layout { get { _ = frameVersion.Value; return shown.Value && !Interactive ? session : null; } }
    private (int X, int Y, int Width, int Height)? Hover => hoveredId is { } id && id != Selected.Id ? Layout?.FindControlBounds(id) : null;
    private (int X, int Y, int Width, int Height)? Selection => Layout?.FindControlBounds(Selected.Id);
    private (int X, int Y, int Width, int Height)? DropBounds =>
        DragActive && dropPreview is { } target && Layout is { } active ? active.FindControlBounds(target.Id) ?? (0, 0, Columns, Rows) : null;
    private string? Place((int X, int Y, int Width, int Height)? bounds) => bounds is { } value ? BoundsStyle(value) : null;
    private string[] Guides() => ShowLayoutGuides && Selection is not null
        ? [.. Selected.Children.Select(child => child.Id).Where(id => Layout?.FindControlBounds(id) is not null).Distinct()] : [];
    private string? CaretStyle {
        get {
            _ = frameVersion.Value;
            return shown.Value && Interactive && session?.Cursor() is { } cursor ? $"left: {cursor.X * CellWidth}px; top: {cursor.Y * CellHeight}px" : null;
        }
    }

    private TerminalPreviewSession? session;
    private TerminalCanvasFrame? source;
    private bool pendingPaint;
    [Reactive] private partial string? error { get; set; }
    private (string Json, int Columns, int Rows, string Theme) current;
    private (int Width, int Height) currentCellSize;
    private (int X, int Y, long Buttons)? pointer;
    private string? dragCandidate;
    [Reactive] private partial string? dragLabel { get; set; }
    [Reactive] private partial LayoutDropPlacement? dropPreview { get; set; }
    [Reactive] private partial string? hoveredId { get; set; }
    private TuiNode? renderedSelection;

    internal string? PreviewError => error;

    internal IEnumerable<(string Id, string Property)> ClippedControls(TuiNode root) =>
        session?.ClippedControls(root, Columns, Rows) ?? [];

    internal List<(string Id, string Property, int Columns, int Rows)> CheckPresetClipping(
        TuiNode root, IReadOnlyList<(string Name, int Columns, int Rows)> sizes) {
        var result = new List<(string, string, int, int)>();
        if (session is not { } active) {
            return result;
        }
        try {
            foreach (var size in sizes) {
                active.Resize(size.Columns, size.Rows);
                foreach (var (id, property) in active.ClippedControls(root, size.Columns, size.Rows)) {
                    result.Add((id, property, size.Columns, size.Rows));
                }
            }
        }
        finally {
            active.Resize(Columns, Rows);
            Capture(active);
        }
        return result;
    }

    internal void RevealSelection(TuiNode node) {
        if (session is { } active && active.Reveal(LayoutRoot, node)) {
            active.Frame();
            Capture(active);
        }
    }

    private void Update() {
        if (!DragActive || Interactive) {
            ClearDropPreview();
        }
        var cellSize = (CellWidth, CellHeight);
        if (cellSize != currentCellSize) {
            currentCellSize = cellSize;
            pendingPaint = source is not null;
            ClearHover();
        }
        var next = (Json, Columns, Rows, Theme);
        if (next == current) {
            if (renderedSelection != Selected) {
                renderedSelection = Selected;
                RevealSelection(Selected);
            }
            return;
        }
        bool resized = session is not null && current.Json == Json && current.Theme == Theme;
        current = next;
        try {
            if (resized) {
                session!.Resize(Columns, Rows);
            }
            else {
                ResetSession();
                session = new TerminalPreviewSession(TuiDocument.FromJson(Json), Columns, Rows, fullscreen.Themes.ThemeCatalog.Load(Theme));
            }
            Capture(session!);
            error = null;
            renderedSelection = Selected;
            if (!resized && Selected != LayoutRoot) {
                RevealSelection(Selected);
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException) {
            ShowPreviewError(exception);
        }
    }

    internal void Paint() {
        if (pendingPaint && source is { } preview) {
            pendingPaint = false;
            Browser.Draw(preview.Columns, preview.Rows, CellWidth, CellHeight, preview.Cells, string.Join('\0', preview.Graphemes));
        }
    }

    private bool Capture(TerminalPreviewSession active) {
        if (!active.TryCapture(out var preview)) {
            return false;
        }
        source = preview;
        shown.Value = true;
        frameVersion.Value = frameVersion.Peek() + 1;
        pendingPaint = true;
        return true;
    }

    private void RefreshFrame() {
        if (session is { } active) {
            try {
                active.Frame();
                Capture(active);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException) {
                ShowPreviewError(exception);
            }
        }
    }

    private void SelectControl(PreviewMouse mouse) {
        if (!Interactive && mouse.Button == 0 && session?.IsNavigationHeader(Column(mouse), Row(mouse)) == true) {
            SendMouse(mouse, TerminalMouseKind.Down);
            SendMouse(mouse, TerminalMouseKind.Up);
            return;
        }
        string? id = session?.FindControl(Column(mouse), Row(mouse));
        if (!Interactive && id is not null) {
            Owner.SelectPreviewControl(id);
        }
    }

    private void MouseDown(PreviewMouse mouse) {
        dragCandidate = null;
        dragLabel = null;
        if (Interactive) {
            SendMouse(mouse, TerminalMouseKind.Down);
            Browser.FocusPreview();
        }
        else if (mouse.Button == 0) {
            int column = Column(mouse);
            int row = Row(mouse);
            dragCandidate = session?.IsNavigationHeader(column, row) == false ? session.FindControl(column, row) : null;
            dragLabel = dragCandidate is { } id ? Owner.PreviewDragLabel(id) : null;
        }
    }

    private void StartDrag() {
        if (!Interactive && dragLabel is not null && dragCandidate is { } id) {
            Owner.BeginLayoutDrag(id);
        }
    }

    private void FinishDrag() {
        dragCandidate = null;
        dragLabel = null;
        ClearDropPreview();
        Owner.EndLayoutDrag();
    }

    private LayoutDropPoint DropPoint(PreviewMouse mouse) =>
        session?.FindDropControl(mouse.OffsetX / CellWidth, mouse.OffsetY / CellHeight)
        ?? new("", .5, .5, FromCanvas: true);

    private void PreviewDrop(PreviewMouse mouse) {
        dropPreview = DragActive && !Interactive ? Owner.PreviewDrop(DropPoint(mouse)) : null;
    }

    private void ClearDropPreview() => dropPreview = null;

    private void DropOnFrame(PreviewMouse mouse) {
        ClearDropPreview();
        if (!Interactive) {
            Owner.DropControl(DropPoint(mouse));
        }
    }

    private void MouseUp(PreviewMouse mouse) {
        if (Interactive) {
            SendMouse(mouse, TerminalMouseKind.Up);
        }
    }

    private void MouseMove(PreviewMouse mouse) {
        var cell = (Column(mouse), Row(mouse), mouse.Buttons);
        if (cell == pointer) {
            return;
        }
        pointer = cell;
        if (!Interactive) {
            hoveredId = session?.FindControl(cell.Item1, cell.Item2);
            return;
        }
        Send(new TerminalMouseEvent {
            Kind = mouse.Buttons == 0 ? TerminalMouseKind.Move : TerminalMouseKind.Drag,
            Button = (mouse.Buttons & 1) != 0 ? TerminalMouseButton.Left : TerminalMouseButton.None,
            X = cell.Item1,
            Y = cell.Item2,
            Modifiers = Modifiers(mouse.ShiftKey, mouse.CtrlKey, mouse.AltKey, mouse.MetaKey)
        });
    }

    private void ClearHover() {
        hoveredId = null;
        pointer = null;
    }

    private string BoundsStyle((int X, int Y, int Width, int Height) bounds) =>
        $"left: {bounds.X * CellWidth}px; top: {bounds.Y * CellHeight}px; width: {bounds.Width * CellWidth}px; height: {bounds.Height * CellHeight}px";

    private void Wheel(PreviewMouse wheel) {
        if (Interactive) {
            Send(new TerminalMouseEvent {
                Kind = TerminalMouseKind.Wheel,
                Button = TerminalMouseButton.Wheel,
                X = Column(wheel),
                Y = Row(wheel),
                WheelDelta = Math.Sign(-wheel.DeltaY),
                Modifiers = Modifiers(wheel.ShiftKey, wheel.CtrlKey, wheel.AltKey, wheel.MetaKey)
            });
        }
    }

    private void SendMouse(PreviewMouse mouse, TerminalMouseKind kind) => Send(new TerminalMouseEvent {
        Kind = kind,
        Button = mouse.Button switch { 0 => TerminalMouseButton.Left, 1 => TerminalMouseButton.Middle, 2 => TerminalMouseButton.Right, _ => TerminalMouseButton.None },
        X = Column(mouse),
        Y = Row(mouse),
        Modifiers = Modifiers(mouse.ShiftKey, mouse.CtrlKey, mouse.AltKey, mouse.MetaKey)
    });

    private void KeyDown(PreviewKey args) {
        if (!Interactive || args.Key is "F10" or "F12"
            || (args.CtrlKey || args.MetaKey) && args.Key.Equals("q", StringComparison.OrdinalIgnoreCase)) {
            return;
        }
        if (args.Key == "Escape") {
            Send(new TerminalKeyEvent { Key = TerminalKey.Escape });
            Owner.interactWithPreview = false;
            return;
        }

        string name = args.Key.StartsWith("Arrow", StringComparison.Ordinal) ? args.Key[5..] : args.Key;
        var modifiers = Modifiers(args.ShiftKey, args.CtrlKey, args.AltKey, args.MetaKey);
        if ((args.CtrlKey || args.MetaKey) && !args.AltKey && name.Equals("v", StringComparison.OrdinalIgnoreCase)) {
            App.Run(PasteAsync);
            return;
        }
        if ((modifiers & ~TerminalModifiers.Shift) == 0 && name.EnumerateRunes().Count() == 1
            && (name != " " || session?.FocusAcceptsText == true)) {
            Send(new TerminalTextEvent { Text = name });
            return;
        }
        if (name.Length == 1) {
            char character = name[0];
            char upper = char.ToUpperInvariant(character);
            if ((args.CtrlKey || args.MetaKey) && !args.AltKey && upper is >= 'A' and <= 'Z') {
                character = (char)(upper - 'A' + 1);
                modifiers = (modifiers & ~TerminalModifiers.Meta) | TerminalModifiers.Ctrl;
            }
            Send(new TerminalKeyEvent {
                Key = name[0] == ' ' ? TerminalKey.Space : TerminalKey.Unknown,
                Char = character,
                Modifiers = modifiers
            });
            return;
        }
        if (Enum.TryParse<TerminalKey>(name, true, out var key)) {
            Send(new TerminalKeyEvent { Key = key, Modifiers = modifiers });
        }
    }

    private async Task PasteAsync() {
        var active = session;
        try {
            string text = await Browser.Get("navigator.clipboard.readText");
            if (active == session && Interactive && text.Length > 0) {
                Scheduler.Batch(() => Send(new TerminalPasteEvent { Text = text }));
            }
            error = null;
        }
        catch (JSException) {
            error = "Clipboard access is unavailable in this browser.";
        }
    }

    private void Send(TerminalEvent input) {
        if (session is { } active) {
            active.Send(input);
            if (Capture(active) && WatchProblems) {
                Owner.PreviewLayoutChanged();
            }
        }
    }

    private int Column(PreviewMouse mouse) => (int)(mouse.OffsetX / CellWidth);
    private int Row(PreviewMouse mouse) => (int)(mouse.OffsetY / CellHeight);
    private static TerminalModifiers Modifiers(bool shift, bool ctrl, bool alt, bool meta) =>
        (shift ? TerminalModifiers.Shift : TerminalModifiers.None) | (ctrl ? TerminalModifiers.Ctrl : TerminalModifiers.None)
        | (alt ? TerminalModifiers.Alt : TerminalModifiers.None) | (meta ? TerminalModifiers.Meta : TerminalModifiers.None);

    private void ShowPreviewError(Exception exception) {
        ResetSession();
        error = "Terminal preview unavailable: " + (exception.InnerException?.Message ?? exception.Message);
    }

    private void ResetSession() {
        session?.Dispose();
        session = null;
        source = null;
        shown.Value = false;
        pendingPaint = false;
        dragCandidate = null;
        dragLabel = null;
        ClearDropPreview();
        ClearHover();
    }
}
