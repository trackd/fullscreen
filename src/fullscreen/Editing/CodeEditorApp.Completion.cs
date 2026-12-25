using System.Management.Automation;
using fullscreen.Files;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Commands;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Geometry;
using XenoAtom.Terminal.UI.Input;
using XenoAtom.Terminal.UI.Layout;

namespace fullscreen.Editing;

public sealed partial class CodeEditorApp {
    private sealed record CompletionRequest(Buffer Buffer, long Version, string Text, int Caret, string Directory, bool Explicit);
    private readonly PowerShellCompletionService _completionService = new();
    private CancellationTokenSource? _completionCancellation;
    private Task<CommandCompletion?>? _completionTask;
    private CompletionRequest? _runningCompletion, _queuedCompletion, _shownCompletion;
    private long _completionDue;
    private (Buffer? Buffer, long Version, int Caret) _completionObserved;
    private Popup? _completionPopup;
    private ListBox<string>? _completionList;
    private VScrollBar? _completionScroll;
    private TextBlock? _completionDescription;
    private int _completionOffset, _completionRows, _completionNameWidth, _completionWidth, _completionDetailHeight;
    private int _completionDescribedIndex = -1;
    private const int CompletionKindWidth = 9;
    internal const int CompletionIdleMilliseconds = 800;
    internal const int CompletionVisibleRows = 6;
    private CommandCompletion? _completionResult;

    internal void SetCompletionCaller(System.Management.Automation.Runspaces.Runspace? caller, PSLanguageMode languageMode) {
        _completionService.SetCaller(caller, languageMode);
        _completionService.SetLifetime(_stop.Token);
    }

    private bool CanComplete(Buffer buffer) => ReferenceEquals(buffer, Active) &&
        buffer.IsPowerShell &&
        buffer.Vim?.Mode != "NORMAL";

    private void AddCompletionCommands(Buffer buffer) {
        var editor = buffer.Editor;
        int index = 0;
        foreach (var gesture in _keyBindings.Gestures("Completion")) {
            editor.AddCommand(new Command {
                Id = "fullscreen.editor.complete." + index++, LabelMarkup = "PowerShell completion", Gesture = gesture,
                CanExecute = _ => CanComplete(buffer), ConsumesGestureWhenUnavailable = false, Execute = _ => RequestCompletion(true)
            });
        }
        editor.AddCommand(new Command {
            Id = "fullscreen.editor.complete.tab", LabelMarkup = "Complete PowerShell token", Gesture = new KeyGesture(TerminalKey.Tab),
            CanExecute = _ => CanComplete(buffer) && !editor.HasSelection && ShouldSuggest(editor.Text ?? "", editor.CaretIndex),
            ConsumesGestureWhenUnavailable = false, Execute = _ => RequestCompletion(true)
        });
    }

    private void AddPopupCommands(ListBox<string> list) {
        foreach (var (key, name, action) in new (TerminalKey, string, Action)[] {
            (TerminalKey.Up, "Previous suggestion", () => MoveCompletion(-1)),
            (TerminalKey.Down, "Next suggestion", () => MoveCompletion(1)),
            (TerminalKey.PageUp, "Previous page", () => MoveCompletion(-_completionRows)),
            (TerminalKey.PageDown, "Next page", () => MoveCompletion(_completionRows)),
            (TerminalKey.Home, "First suggestion", () => SelectCompletion(0)),
            (TerminalKey.End, "Last suggestion", () => SelectCompletion((_completionResult?.CompletionMatches.Count ?? 1) - 1)),
            (TerminalKey.Tab, "Accept suggestion (Tab)", AcceptCompletion),
            (TerminalKey.Enter, "Accept suggestion (Enter)", AcceptCompletion),
            (TerminalKey.Escape, "Dismiss suggestions", CancelCompletion),
            (TerminalKey.Backspace, "Delete previous character", () => EditCompletionInput(null))
        }) {
            list.AddCommand(new Command {
                Id = "fullscreen.editor.completion." + key, LabelMarkup = name, Gesture = new KeyGesture(key),
                CanExecute = _ => _completionPopup is not null,
                ConsumesGestureWhenUnavailable = false, Execute = _ => action()
            });
        }
    }

    private void RequestCompletion(bool explicitlyRequested) {
        var buffer = Active;
        if (!CanComplete(buffer) || buffer.Editor.HasSelection) return;
        var editor = buffer.Editor;
        string text = editor.Text ?? "";
        int caret = editor.CaretIndex;
        if (!explicitlyRequested && !ShouldSuggest(text, caret)) return;
        string directory = buffer.Document.Path is { } path ? _remoteStore?.Parent(path) ?? Path.GetDirectoryName(Path.GetFullPath(path, _workspaceDirectory)) ?? _workspaceDirectory : _workspaceDirectory;
        var request = new CompletionRequest(buffer, editor.TextDocument.CurrentSnapshot.Version, text, caret, directory, explicitlyRequested);
        _completionObserved = (buffer, request.Version, caret);
        _queuedCompletion = request;
        _completionDue = Environment.TickCount64 + (explicitlyRequested ? 0 : CompletionIdleMilliseconds);
        _completionCancellation?.Cancel();
    }

    internal static bool ShouldSuggest(string text, int caret) => caret > 0 && caret <= text.Length &&
        (char.IsLetterOrDigit(text[caret - 1]) || text[caret - 1] is '-' or '_' or '$' or '.' or '\\' or '/' or ':' or '[');

    private bool IsCurrent(CompletionRequest request) => CanComplete(request.Buffer) &&
        (ReferenceEquals(Root.App?.FocusedElement, request.Buffer.Editor) || _completionPopup?.HasFocusWithin == true) &&
        request.Version == request.Buffer.Editor.TextDocument.CurrentSnapshot.Version &&
        request.Caret == request.Buffer.Editor.CaretIndex && !request.Buffer.Editor.HasSelection;

    private void UpdateCompletion() {
        var editor = Active.Editor;
        var state = (Active, editor.TextDocument.CurrentSnapshot.Version, editor.CaretIndex);
        bool editorFocused = ReferenceEquals(Root.App?.FocusedElement, editor) || _completionPopup?.HasFocusWithin == true;
        if (!editorFocused || !CanComplete(Active)) {
            CancelCompletion();
        }
        else if (_completionObserved != state) {
            bool typing = ReferenceEquals(_completionObserved.Buffer, Active) && _completionObserved.Version != state.Version;
            CloseCompletionPopup();
            _queuedCompletion = null;
            _completionCancellation?.Cancel();
            if (typing) RequestCompletion(false);
        }
        _completionObserved = state;
        RefreshCompletionDescription();

        if (_completionTask is { IsCompleted: true } completed) {
            var request = _runningCompletion!;
            _completionTask = null;
            _runningCompletion = null;
            bool cancelled = _completionCancellation!.IsCancellationRequested;
            _completionCancellation.Dispose();
            _completionCancellation = null;
            if (completed.IsCompletedSuccessfully && !cancelled && IsCurrent(request)) {
                if (completed.Result is { CompletionMatches.Count: > 0 } result) ShowCompletion(request, result);
                else if (request.Explicit) SetMessage("No PowerShell completions.");
            }
            else if (completed.IsFaulted) {
                _ = completed.Exception;
                if (!cancelled && request.Explicit && IsCurrent(request)) SetMessage("PowerShell completion unavailable.");
            }
        }
        if (_completionTask is null && _queuedCompletion is { } next && Environment.TickCount64 >= _completionDue) {
            _queuedCompletion = null;
            if (!IsCurrent(next)) return;
            _runningCompletion = next;
            if (_remoteStore is null && !_completionService.PrepareCallerSession()) SetMessage("PowerShell completion could not inherit the calling session.");
            _completionCancellation = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            var token = _completionCancellation.Token;
            _completionTask = Task.Run(() => _remoteStore is null
                ? _completionService.CompleteAsync(next.Text, next.Caret, next.Directory, token)
                : _remoteStore.CompleteAsync(next.Text, next.Caret, next.Directory, token), token);
        }
    }

    private void ShowCompletion(CompletionRequest request, CommandCompletion result) {
        if (!IsValidCompletionRange(request.Text, result.ReplacementIndex, result.ReplacementLength)) return;
        CloseCompletionPopup();
        _shownCompletion = request;
        _completionResult = result;
        var matches = result.CompletionMatches;
        CompletionResult[] sample = [.. matches.Take(CompletionVisibleRows)];
        int availableWidth = Math.Clamp(Root.Bounds.Width - 6, 18, 42);
        int longestName = sample.Max(match => TerminalTextUtility.GetWidth(FileReader.Sanitize(match.ListItemText)));
        int longestDetail = sample.Max(match => TerminalTextUtility.GetWidth(CompletionDetail(match, 60)));
        int desiredWidth = Math.Max(24, Math.Max(longestName + CompletionKindWidth + 5, Math.Min(longestDetail + 2, 28)));
        int listWidth = Math.Min(availableWidth, desiredWidth);
        int detailRows = longestDetail > listWidth - 1 ? 2 : 1;
        var editor = request.Buffer.Editor;
        bool hasCursor = editor.TryGetCursorCell(out int x, out int y);
        var layout = hasCursor
            ? CompletionLayout(editor.Bounds, y, matches.Count, detailRows)
            : (Placement: PopupPlacement.Below, ListHeight: Math.Min(CompletionVisibleRows, matches.Count), DetailHeight: detailRows);
        bool scrolling = matches.Count > layout.ListHeight;
        int rowsWidth = listWidth - (scrolling ? 1 : 0);
        _completionOffset = 0;
        _completionDescribedIndex = -1;
        _completionRows = layout.ListHeight;
        _completionNameWidth = Math.Max(1, rowsWidth - CompletionKindWidth - 4);
        _completionWidth = listWidth;
        _completionDetailHeight = layout.DetailHeight;
        var list = new ListBox<string>() {
            MinHeight = layout.ListHeight, MaxHeight = layout.ListHeight, MinWidth = rowsWidth, MaxWidth = rowsWidth
        };
        _completionList = list;
        var description = new TextBlock("") {
            Wrap = true, MaxHeight = Math.Max(1, layout.DetailHeight), MaxWidth = listWidth, HorizontalAlignment = Align.Stretch, IsSelectable = false
        };
        _completionDescription = description;
        var content = new Grid { MinWidth = listWidth, MaxWidth = listWidth };
        content.ColumnDefinitions.Add(new() { Width = GridLength.Fixed(rowsWidth) });
        content.RowDefinitions.Add(new() { Height = GridLength.Fixed(layout.ListHeight) });
        content.Cells.Add(new(list) { Row = 0, Column = 0 });
        if (scrolling) {
            var scroll = new VScrollBar { Maximum = matches.Count - layout.ListHeight, ViewportSize = layout.ListHeight, LargeChange = layout.ListHeight, IsTabStop = false };
            _completionScroll = scroll;
            content.ColumnDefinitions.Add(new() { Width = GridLength.Fixed(1) });
            content.Cells.Add(new(scroll) { Row = 0, Column = 1 });
            scroll.ValueChangedRouted += (_, _) => {
                if (scroll.Value != _completionOffset) {
                    ShowCompletionPage(scroll.Value, scroll.Value);
                    Root.App?.Focus(list);
                }
            };
        }
        if (layout.DetailHeight > 0) {
            content.RowDefinitions.Add(new() { Height = GridLength.Fixed(layout.DetailHeight) });
            content.Cells.Add(new(description) { Row = 1, Column = 0, ColumnSpan = scrolling ? 2 : 1 });
        }
        ShowCompletionPage(0, 0);
        int height = layout.ListHeight + layout.DetailHeight + 2;
        var popup = new Popup(new Border(content) { MinHeight = height, MaxHeight = height }) {
            Anchor = editor, AnchorRect = hasCursor ? new Rectangle(x, y, 1, 1) : null, Placement = layout.Placement,
            OffsetY = layout.Placement == PopupPlacement.Above ? -1 : 1, CloseOnTab = false, MatchAnchorWidth = false
        };
        AddPopupCommands(_completionList);
        list.PointerPressed((_, e) => {
            if (e.RoutingPhase != RoutingPhase.Preview || e.Button != TerminalMouseButton.Left) return;
            int row = e.UiY - list.Bounds.Y + list.Scroll.OffsetY;
            if (row < 0 || row >= list.Items.Count) return;
            Root.App?.Focus(list);
            SelectCompletion(_completionOffset + row);
            e.Handled = true;
            if (e.ClickCount >= 2) AcceptCompletion();
        });
        popup.PointerWheel((_, e) => {
            if (e.RoutingPhase != RoutingPhase.Preview || e.WheelDelta == 0) return;
            MoveCompletion(e.WheelDelta > 0 ? -3 : 3);
            e.Handled = true;
        });
        popup.TextInput((_, e) => { if (!string.IsNullOrEmpty(e.Text)) { e.Handled = true; EditCompletionInput(e.Text); } });
        _completionPopup = popup;
        popup.ClosedRouted += (_, _) => { if (ReferenceEquals(_completionPopup, popup)) CloseCompletionPopup(); };
        popup.Show();
        Root.App?.Focus(_completionList);
    }

    internal static (PopupPlacement Placement, int ListHeight, int DetailHeight) CompletionLayout(Rectangle editorBounds, int caretY, int count, int detailRows) {
        int above = Math.Max(0, caretY - editorBounds.Y - 1);
        int below = Math.Max(0, editorBounds.Bottom - caretY - 2);
        int desiredList = Math.Clamp(count, 1, CompletionVisibleRows);
        // Reserve the entire detail area so navigating to a longer signature never crosses the caret or status bar.
        int desiredHeight = desiredList + 2 + detailRows;
        var placement = below >= Math.Max(8, desiredHeight) || below >= above ? PopupPlacement.Below : PopupPlacement.Above;
        int available = placement == PopupPlacement.Below ? below : above;
        int detailHeight = Math.Clamp(available - 3, 0, detailRows);
        int listHeight = Math.Clamp(available - 2 - detailHeight, 1, desiredList);
        return (placement, listHeight, detailHeight);
    }

    internal static string CompletionKind(CompletionResultType type) => type switch {
        CompletionResultType.ParameterName => "Parameter",
        CompletionResultType.ParameterValue => "Value",
        CompletionResultType.ProviderItem => "Item",
        CompletionResultType.ProviderContainer => "Container",
        CompletionResultType.DynamicKeyword => "Keyword",
        _ => type.ToString()
    };

    internal static string CompletionRow(CompletionResult match, int nameWidth, int kindWidth) {
        string name = FitCompletionText(FileReader.Sanitize(match.ListItemText), nameWidth);
        string kind = CompletionKind(match.ResultType);
        return name + new string(' ', Math.Max(0, nameWidth - TerminalTextUtility.GetWidth(name)) + 2)
            + kind.PadLeft(kindWidth);
    }

    internal static string CompletionDetail(CompletionResult match, int width) {
        ReadOnlySpan<char> remaining = match.ToolTip.AsSpan();
        while (!remaining.IsEmpty) {
            int end = remaining.IndexOfAny('\r', '\n');
            var line = (end < 0 ? remaining : remaining[..end]).Trim();
            if (!line.IsEmpty && !line.SequenceEqual(match.ListItemText) && !line.SequenceEqual(match.CompletionText)) {
                return FitCompletionText(FileReader.Sanitize(line.ToString().Replace('\t', ' ')), width);
            }
            if (end < 0) break;
            remaining = remaining[(end + 1)..];
        }
        return "";
    }

    private static string FitCompletionText(string text, int width) {
        if (TerminalTextUtility.GetWidth(text) <= width) return text;
        if (width <= 0) return "";
        TerminalTextUtility.TryGetIndexAtCell(text, width - 1, out int length);
        return text[..length] + "…";
    }

    private void EditCompletionInput(string? text) {
        if (_shownCompletion is not { } request || !IsCurrent(request)) { CancelCompletion(); return; }
        var editor = request.Buffer.Editor;
        int position = editor.CaretIndex;
        CancelCompletion();
        if (text is null) {
            if (position == 0) return;
            int previous = position - 1;
            if (previous > 0 && char.IsLowSurrogate(request.Text[previous]) && char.IsHighSurrogate(request.Text[previous - 1])) previous--;
            request.Buffer.Vim!.ApplyCompletionEdit(previous, position - previous, "");
        }
        else {
            request.Buffer.Vim!.ApplyCompletionEdit(position, 0, text);
        }
        RequestCompletion(false);
    }

    private void MoveCompletion(int direction) {
        if (_completionList is { } list) SelectCompletion(_completionOffset + list.SelectedIndex + direction);
    }

    private void SelectCompletion(int index) {
        if (_completionList is not { } list || _completionResult is not { } result) return;
        index = Math.Clamp(index, 0, result.CompletionMatches.Count - 1);
        int offset = Math.Clamp(_completionOffset, Math.Max(0, index - _completionRows + 1), index);
        if (offset != _completionOffset) ShowCompletionPage(offset, index);
        else list.SelectedIndex = index - offset;
        RefreshCompletionDescription();
    }

    private void ShowCompletionPage(int offset, int selection) {
        if (_completionList is not { } list || _completionResult is not { } result) return;
        _completionOffset = offset;
        list.Items.Clear();
        for (int i = offset; i < Math.Min(offset + _completionRows, result.CompletionMatches.Count); i++) {
            list.Items.Add(CompletionRow(result.CompletionMatches[i], _completionNameWidth, CompletionKindWidth));
        }
        list.SelectedIndex = selection - offset;
        if (_completionScroll is { } scroll && scroll.Value != offset) scroll.Value = offset;
        RefreshCompletionDescription();
    }

    private void RefreshCompletionDescription() {
        if (_completionList is not { SelectedIndex: >= 0 } list || _completionResult is not { } result || _completionDescription is not { } description) return;
        int index = _completionOffset + list.SelectedIndex;
        if (index >= result.CompletionMatches.Count || index == _completionDescribedIndex) return;
        _completionDescribedIndex = index;
        string detail = CompletionDetail(result.CompletionMatches[index], Math.Max(1, _completionWidth * _completionDetailHeight - 2));
        if (description.Text != detail) description.Text = detail;
    }

    internal static bool IsValidCompletionRange(string text, int index, int length) => index >= 0 && length >= 0 && index <= text.Length && length <= text.Length - index;

    private void AcceptCompletion() {
        if (_shownCompletion is not { } request || _completionResult is not { } result || _completionList is not { } list || !IsCurrent(request)) { CancelCompletion(); return; }
        int selection = list.SelectedIndex;
        if (selection < 0 || selection >= list.Items.Count || !IsValidCompletionRange(request.Text, result.ReplacementIndex, result.ReplacementLength)) { CancelCompletion(); return; }
        string replacement = result.CompletionMatches[_completionOffset + selection].CompletionText;
        var editor = request.Buffer.Editor;
        CancelCompletion();
        request.Buffer.Vim!.ApplyCompletionEdit(result.ReplacementIndex, result.ReplacementLength, replacement);
        _completionObserved = (request.Buffer, editor.TextDocument.CurrentSnapshot.Version, editor.CaretIndex);
    }

    private void CloseCompletionPopup() {
        var popup = _completionPopup;
        _completionPopup = null; _completionList = null; _completionScroll = null; _completionDescription = null; _completionResult = null; _shownCompletion = null;
        popup?.Close();
    }

    private void CancelCompletion() {
        CloseCompletionPopup();
        _queuedCompletion = null;
        _completionCancellation?.Cancel();
    }

    private void DisposeCompletion() {
        _completionCancellation?.Cancel();
        try { _completionTask?.GetAwaiter().GetResult(); }
        catch (Exception error) when (error is OperationCanceledException or RuntimeException or InvalidOperationException or IOException) { }
        finally { _completionCancellation?.Dispose(); _completionService.Dispose(); }
    }
}
