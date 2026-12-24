using System.Text;
using fullscreen.Files;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Input;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Styling;

namespace fullscreen.Editing;

public sealed partial class CodeEditorApp {
    private const int WorkspaceWidth = 28;
    private const int MinimumWorkspaceColumns = 65;
    private const int WorkspaceRailWidth = 3;
    private enum WorkspaceMode { Expanded, Collapsed, Hidden }
    private static readonly TabControlStyle CompactEditorTabs = TabControlStyle.NoBorder with {
        TabPadding = new(1, 0, 1, 0),
        OverflowPreviousRune = new Rune('‹'),
        OverflowNextRune = new Rune('›')
    };
    private readonly TabControl _tabs = new() {
        MinHeight = 1,
        MaxHeight = 1,
        AllowTabDragReorder = false,
        HorizontalAlignment = Align.Stretch
    };
    private readonly TreeView _workspaceTree = new() {
        HorizontalAlignment = Align.Stretch,
        VerticalAlignment = Align.Stretch
    };
    private readonly TextBlock _workspaceHeading = new(" WORKSPACE") { IsSelectable = false };
    private readonly List<Button> _workspaceButtons = [];
    private readonly Grid _workspaceLayout = new() { HorizontalAlignment = Align.Stretch, VerticalAlignment = Align.Stretch };
    private readonly Grid _workspaceRailLayout = new() { HorizontalAlignment = Align.Stretch, VerticalAlignment = Align.Stretch };
    private readonly Grid _workspacePane = new() { HorizontalAlignment = Align.Stretch, VerticalAlignment = Align.Stretch };
    private readonly GridCell _workspaceHost = new() { Row = 1, Column = 0 };
    private readonly GridCell _editorCell = new() { Row = 0, Column = 1 };
    private readonly GridCell _railEditorCell = new() { Row = 0, Column = 1 };
    private readonly HashSet<TreeNode> _unloadedDirectories = [];
    private readonly Dictionary<string, TreeNode> _workspaceNodes;
    private string _workspaceDirectory = "";
    private bool _workspaceVisible = true;
    private bool _forceNarrowWorkspace;
    private WorkspaceMode _workspaceMode = WorkspaceMode.Expanded;
    private int _workspaceActualWidth = WorkspaceWidth;
    private bool _minimal;
    private bool _updatingTabs;
    private bool _revealActiveFile;
    private int _tabStripWidth;
    private bool _tabLabelsChanged;

    internal TreeView WorkspaceTree => _workspaceTree;
    internal TabControl Tabs => _tabs;

    void fullscreen.Hosting.IFullscreenApp.ApplyTheme(fullscreen.Themes.ThemePalette theme) {
        theme.Apply(Root);
        Root.SetStyle(theme.Controls);
        Color editorBackground = Color.Mix(theme.Background, theme.Panel.TryGetBackground(out var panel) ? panel : theme.Background, 0.4f);
        Root.SetStyle(CodeEditorStyle.Default with {
            Background = editorBackground,
            CurrentLineBackground = Color.Mix(editorBackground, theme.Accent, 0.13f),
            MarginBackground = theme.Background,
            LineNumberForeground = theme.Muted.TryGetForeground(out var muted) ? muted : theme.Foreground,
            ActiveLineNumberForeground = theme.Accent,
            MarginSeparatorForeground = Color.Mix(theme.Background, theme.Foreground, 0.25f)
        });
        _tabs.SetStyle(CompactEditorTabs with {
            TabStyle = theme.Muted,
            TabSelectedStyle = theme.Selected | TextStyle.Bold,
            TabHoveredStyle = theme.Panel,
            TabPressedStyle = theme.Selected,
            StripStyle = theme.Body,
            OverflowButtonStyle = theme.AccentStyle,
            CloseButtonHoveredStyle = theme.Hot
        });
        Color headingColor = Color.Mix(theme.Accent, theme.Foreground, 0.25f);
        _workspaceHeading.SetStyle(new TextBlockStyle { Foreground = headingColor, TextStyle = TextStyle.Bold });
        _workspaceTree.SetStyle(TreeViewStyle.Default with {
            Item = theme.Body,
            SelectedFocused = theme.Selected,
            SelectedUnfocused = theme.Selected,
            HierarchyLineStyle = Style.None.WithForeground(Color.Mix(theme.Background, theme.Foreground, 0.35f)),
            IconStyle = Style.None.WithForeground(headingColor),
            FocusMarkerGlyph = new Rune('›')
        });
        foreach (var button in _workspaceButtons) {
            button.SetStyle(ButtonStyle.Default with { ShowBorder = false, Padding = new(0), Normal = theme.Muted, Hovered = theme.Selected, Focused = theme.Selected | TextStyle.Underline, Pressed = theme.Hot });
        }
        StyleEditorHeader(theme);
        StyleStatusBar(theme);
    }

    private Grid CreateWorkspace(string directory) {
        _tabs.SetStyle(CompactEditorTabs);
        _tabs.SelectionChangedRouted += (_, args) => {
            if (!_updatingTabs && args.NewPage?.Data is Buffer buffer) {
                Activate(_buffers.IndexOf(buffer));
            }
        };

        _workspacePane.ColumnDefinitions.Add(new() { Width = GridLength.Star(1) });
        _workspacePane.ColumnDefinitions.Add(new() { Width = GridLength.Fixed(WorkspaceRailWidth) });
        _workspacePane.RowDefinitions.Add(new() { Height = GridLength.Fixed(1) });
        _workspacePane.RowDefinitions.Add(new() { Height = GridLength.Star(1) });
        var heading = new HStack(_workspaceHeading, WorkspaceAction("+", "New workspace file", NewWorkspaceFile)) { Spacing = 1 };
        _workspacePane.Cells.Add(new(heading) { Row = 0, Column = 0 });
        _workspacePane.Cells.Add(new(WorkspaceButton("«", ShortcutLabel("Minimize workspace", "Workspace"))) { Row = 0, Column = 1 });
        _workspacePane.Cells.Add(new(_workspaceTree) { Row = 1, Column = 0, ColumnSpan = 2 });
        _workspaceLayout.RowDefinitions.Add(new() { Height = GridLength.Star(1) });
        _workspaceLayout.ColumnDefinitions.Add(new() { Width = GridLength.Fixed(WorkspaceWidth) });
        _workspaceLayout.ColumnDefinitions.Add(new() { Width = GridLength.Star(1) });
        _editorCell.Content = _editorLayout;
        _workspaceLayout.Cells.Add(new(_workspacePane) { Row = 0, Column = 0 });
        _workspaceLayout.Cells.Add(_editorCell);
        _workspaceLayout.ColumnGap = 1;

        _workspaceRailLayout.RowDefinitions.Add(new() { Height = GridLength.Star(1) });
        _workspaceRailLayout.ColumnDefinitions.Add(new() { Width = GridLength.Fixed(WorkspaceRailWidth) });
        _workspaceRailLayout.ColumnDefinitions.Add(new() { Width = GridLength.Star(1) });
        _workspaceRailLayout.Cells.Add(new(new VStack(WorkspaceButton("»", ShortcutLabel("Restore workspace", "Workspace")))) { Row = 0, Column = 0 });
        _workspaceRailLayout.Cells.Add(_railEditorCell);

        _workspaceTree.KeyDown((_, args) => {
            if (args.RoutingPhase == RoutingPhase.Preview && args.Key == TerminalKey.Enter
                && _workspaceTree.SelectedNode is { } selected && selected.Data is FileEntry entry) {
                if (entry.IsDirectory) {
                    selected.IsExpanded = !selected.IsExpanded;
                }
                else {
                    OpenFile(entry.FullPath);
                }
                args.Handled = true;
            }
        });
        _workspaceTree.PointerPressed((_, args) => {
            if (args.RoutingPhase != RoutingPhase.Preview || args.Button != TerminalMouseButton.Left) {
                return;
            }
            int row = args.UiY - _workspaceTree.Bounds.Y + _workspaceTree.Scroll.OffsetY;
            if (row < 0 || row >= _workspaceTree.Scroll.ExtentHeight || args.UiX >= _workspaceTree.Bounds.Right - 1) {
                return;
            }
            _workspaceTree.SelectedIndex = row;
            if (_workspaceTree.SelectedNode is { } selected && selected.Data is FileEntry entry) {
                if (entry.IsDirectory) {
                    Root.App?.Focus(_workspaceTree);
                    selected.IsExpanded = !selected.IsExpanded;
                }
                else {
                    OpenFile(entry.FullPath);
                }
                args.Handled = true;
            }
        });
        SetWorkspaceDirectory(directory);
        return _workspaceLayout;
    }

    private TooltipHost WorkspaceButton(string label, string description) => WorkspaceAction(label, description, ToggleWorkspace);

    private TooltipHost WorkspaceAction(string label, string description, Action action) {
        var button = new Button(label) {
            MinWidth = WorkspaceRailWidth,
            MaxWidth = WorkspaceRailWidth,
            MinHeight = 1,
            MaxHeight = 1
        }.Click(action);
        _workspaceButtons.Add(button);
        button.SetStyle(ButtonStyle.Default with { ShowBorder = false, Padding = new(0) });
        return new TooltipHost(button) { TooltipContent = new TextBlock(description), MaxHeight = 1 };
    }

    private void NewWorkspaceFile() {
        if (Busy) return;
        string directory = _workspaceTree.SelectedNode?.Data is FileEntry entry
            ? entry.IsDirectory ? entry.FullPath : _remoteStore?.Parent(entry.FullPath) ?? Path.GetDirectoryName(entry.FullPath) ?? _workspaceDirectory
            : _workspaceDirectory;
        PromptPath("New file", _remoteStore?.Combine(directory, "untitled.txt") ?? Path.Combine(directory, "untitled.txt"), OpenFile);
    }

    private void AddTab(Buffer buffer) {
        var page = new TabPage(new TextBlock(TabLabel(buffer)), new TextBlock("")) {
            Data = buffer,
            ShowCloseButton = true
        };
        page.RequestClosing += (_, args) => {
            if (_updatingTabs) return;
            args.Cancel = true;
            _completed.Enqueue(() => CloseBuffer(buffer));
        };
        _updatingTabs = true;
        try { _tabs.AddTab(page); }
        finally { _updatingTabs = false; }
        RefreshTabLabels();
    }

    private void SelectTab(int index) {
        _updatingTabs = true;
        try { _tabs.SelectedIndex = index; }
        finally { _updatingTabs = false; }
    }

    private void CloseTab(Buffer buffer) {
        int index = _buffers.IndexOf(buffer);
        if (index < 0) return;
        Buffer active = Active;
        _updatingTabs = true;
        try {
            if (!_tabs.TryCloseTab(index)) return;
            _buffers.RemoveAt(index);
        }
        finally { _updatingTabs = false; }
        int next = ReferenceEquals(active, buffer) ? Math.Min(index, _buffers.Count - 1) : _buffers.IndexOf(active);
        Activate(next);
        RefreshTabLabels();
    }

    private string TabLabel(Buffer buffer) {
        string name = buffer.Document.Path is { } documentPath ? _remoteStore?.Name(documentPath) ?? Path.GetFileName(documentPath) : (_buffers.Count > 1 ? $"Untitled {_buffers.IndexOf(buffer) + 1}" : "Untitled");
        if (buffer.Document.Path is { } path && _buffers.Any(other => !ReferenceEquals(other, buffer)
            && (_remoteStore?.PathComparer ?? FileManagerModel.PathComparer).Equals(other.Document.Path is { } otherPath ? _remoteStore?.Name(otherPath) ?? Path.GetFileName(otherPath) : null, name))) {
            name = _remoteStore?.Relative(_workspaceDirectory, path) ?? Path.GetRelativePath(_workspaceDirectory, Path.GetFullPath(path, _workspaceDirectory));
        }
        return (buffer.Modified ? "● " : "") + FileReader.Sanitize(name);
    }

    private readonly List<(string? Path, bool Modified)> _observedTabs = [];
    private string? _observedTabWorkspace;
    private void RefreshTabLabels() {
        bool labelsChanged = false;
        bool changed = _observedTabs.Count != _buffers.Count || _observedTabWorkspace != _workspaceDirectory;
        for (int i = 0; i < _buffers.Count && !changed; i++) {
            var buffer = _buffers[i];
            changed = _observedTabs[i] != (buffer.Document.Path, buffer.Modified);
        }
        if (changed) {
            _observedTabs.Clear();
            _observedTabWorkspace = _workspaceDirectory;
            foreach (var buffer in _buffers) _observedTabs.Add((buffer.Document.Path, buffer.Modified));
            foreach (var page in _tabs.Tabs) {
                if (page.Data is Buffer buffer && page.Header is TextBlock header) {
                    string label = TabLabel(buffer);
                    if (header.Text != label) {
                        page.Header = new TextBlock(label);
                        labelsChanged = true;
                    }
                }
            }
        }
        int width = _tabs.Bounds.Width;
        bool reveal = width != _tabStripWidth || _tabLabelsChanged;
        _tabLabelsChanged = labelsChanged;
        if (width > 0 && reveal) {
            _tabStripWidth = width;
            // The native tab strip reveals the selection when it changes, but a resize can hide it.
            if (_tabs.Tabs.Count > ActiveIndex && _tabs.Tabs[ActiveIndex].Header is TextBlock activeHeader
                && activeHeader.Bounds.Width < TerminalTextUtility.GetWidth(activeHeader.Text ?? "")) {
                var style = CompactEditorTabs;
                int overflowWidth = Math.Max(TerminalTextUtility.GetRuneWidth(style.OverflowPreviousRune), TerminalTextUtility.GetRuneWidth(style.OverflowNextRune));
                int remaining = Math.Max(0, width - 2 * Math.Max(1, overflowWidth));
                int closeWidth = Math.Max(1, TerminalTextUtility.GetRuneWidth(style.CloseButtonRune)) + Math.Max(0, style.CloseButtonSpacing);
                int firstVisible = ActiveIndex;
                for (int index = ActiveIndex; index >= 0; index--) {
                    int tabWidth = TerminalTextUtility.GetWidth(TabLabel(_buffers[index])) + style.TabPadding.Horizontal + closeWidth + (index == ActiveIndex ? 0 : 1);
                    if (tabWidth > remaining) break;
                    remaining -= tabWidth;
                    firstVisible = index;
                }
                _tabs.FirstVisibleIndex = firstVisible;
            }
        }
    }

    private void SetWorkspaceDirectory(string directory) {
        _workspaceDirectory = _remoteStore is null ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)) : directory;
        _quickOpenIndex = null;
        _unloadedDirectories.Clear();
        _workspaceNodes.Clear();
        _workspaceTree.Roots.Clear();
        string name = _remoteStore?.Name(_workspaceDirectory) ?? Path.GetFileName(_workspaceDirectory);
        var root = CreateWorkspaceNode(new FileEntry(_workspaceDirectory, name.Length == 0 ? _workspaceDirectory : name, true, false, 0, default, false));
        root.IsExpanded = true;
        _workspaceTree.Roots.Add(root);
        _revealActiveFile = true;
        _last = default;
    }

    private TreeNode CreateWorkspaceNode(FileEntry entry) {
        var node = new TreeNode(new TextBlock(FileReader.Sanitize(entry.Name))) {
            Data = entry,
            Icon = new Rune(entry.IsDirectory ? '▰' : Path.GetExtension(entry.Name).ToLowerInvariant() switch {
                ".ps1" or ".psm1" or ".psd1" => '>',
                ".json" or ".cs" or ".js" or ".ts" => '{',
                ".md" => 'M',
                _ => '·'
            })
        };
        _workspaceNodes[entry.FullPath] = node;
        if (entry.IsDirectory) {
            node.Children.Add(new TreeNode(new TextBlock("Loading…")));
            _unloadedDirectories.Add(node);
        }
        return node;
    }

    private void UpdateWorkspace() {
        UpdateWorkspaceLayout();
        if (_workspaceMode != WorkspaceMode.Expanded || Busy) return;
        if (_revealActiveFile && Active.Document.Path is { } activePath && _workspaceNodes.TryGetValue(activePath, out var activeNode)) {
            if (_workspaceTree.TrySelectNode(activeNode)) _revealActiveFile = false;
        }
        foreach (var node in _unloadedDirectories) {
            if (!node.IsExpanded || node.Data is not FileEntry entry) continue;
            bool visible = true;
            for (var parent = node.Parent; parent is not null; parent = parent.Parent) visible &= parent.IsExpanded;
            if (!visible) continue;
            LoadWorkspaceDirectory(node, entry.FullPath);
            break;
        }
    }

    private void LoadWorkspaceDirectory(TreeNode node, string path) {
        _unloadedDirectories.Remove(node);
        RunIo(async () => {
            try {
                var snapshot = _remoteStore is null ? FileReader.ReadDirectory(path, _stop.Token, includeParent: false) : await _remoteStore.ReadDirectoryAsync(path, _stop.Token).ConfigureAwait(false);
                FileEntry[] entries = [.. snapshot.Entries.OrderByDescending(entry => entry.IsDirectory)
                    .ThenBy(entry => entry.Name, _remoteStore?.PathComparer ?? FileManagerModel.PathComparer)];
                return (Action)(() => {
                    node.Children.Clear();
                    foreach (var entry in entries) node.Children.Add(CreateWorkspaceNode(entry));
                    if (snapshot.Truncated) node.Children.Add(new TreeNode(new TextBlock("… more files omitted")));
                });
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
                return (Action)(() => {
                    node.Children.Clear();
                    node.Children.Add(new TreeNode(new TextBlock("Unable to read directory")));
                    SetMessage(FileReader.Sanitize(error.Message));
                });
            }
        });
    }

    private void UpdateWorkspaceLayout() {
        int width = Root.Bounds.Width;
        var mode = _minimal ? WorkspaceMode.Hidden :
            _workspaceVisible && (width == 0 || width >= MinimumWorkspaceColumns || _forceNarrowWorkspace)
                ? WorkspaceMode.Expanded : WorkspaceMode.Collapsed;
        if (mode == WorkspaceMode.Expanded) {
            int requestedWidth = width > 0 && width < MinimumWorkspaceColumns ? Math.Clamp(width / 3, 8, WorkspaceWidth) : WorkspaceWidth;
            if (requestedWidth != _workspaceActualWidth) {
                _workspaceActualWidth = requestedWidth;
                _workspaceLayout.ColumnDefinitions[0].Width = GridLength.Fixed(requestedWidth);
            }
        }
        if (_workspaceMode == mode) return;
        _workspaceHost.Content = null;
        _editorCell.Content = null;
        _railEditorCell.Content = null;
        _workspaceMode = mode;
        switch (mode) {
            case WorkspaceMode.Expanded:
                _editorCell.Content = _editorLayout;
                _workspaceHost.Content = _workspaceLayout;
                break;
            case WorkspaceMode.Collapsed:
                _railEditorCell.Content = _editorLayout;
                _workspaceHost.Content = _workspaceRailLayout;
                break;
            default:
                _workspaceHost.Content = _editorLayout;
                break;
        }
        Root.App?.Focus(Active.Editor);
    }

    internal void ToggleWorkspace() {
        if (_minimal) return;
        _workspaceVisible = _workspaceMode != WorkspaceMode.Expanded;
        _forceNarrowWorkspace = _workspaceVisible && Root.Bounds.Width is > 0 and < MinimumWorkspaceColumns;
        UpdateWorkspaceLayout();
    }

    private void ChangeWorkspace() {
        if (Busy) return;
        PromptPath("Choose workspace directory", _workspaceDirectory, path => {
            if (_remoteStore is null) {
                if (!Directory.Exists(path)) throw new ArgumentException("Choose an existing directory.");
                SetWorkspaceDirectory(path);
                _workspaceVisible = true;
                _forceNarrowWorkspace = Root.Bounds.Width is > 0 and < MinimumWorkspaceColumns;
                UpdateWorkspaceLayout();
            }
            else {
                RunIo(async () => {
                    string resolved = await _remoteStore.ResolveWorkspaceAsync(path, _stop.Token).ConfigureAwait(false);
                    return () => { SetWorkspaceDirectory(resolved); _workspaceVisible = true; UpdateWorkspaceLayout(); };
                });
            }
        });
    }

    private void RefreshWorkspace() {
        if (!Busy) SetWorkspaceDirectory(_workspaceDirectory);
    }
}
