using System.Diagnostics.CodeAnalysis;
using System.Text;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Commands;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Input;
using XenoAtom.Terminal.UI.Layout;
using XenoAtom.Terminal.UI.Styling;

namespace fullscreen.Custom;

public sealed partial class TuiDesignerApp {
    private readonly TextBox _layerSearch = new() { Placeholder = "Search layers" };
    private readonly ListBox<string> _layerList = new() { VerticalAlignment = Align.Stretch, MinHeight = 2 };
    private readonly TextBlock _layerHeading = new("LAYERS");
    private readonly HashSet<string> _collapsedLayers = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<int> _visibleLayers = [];
    private readonly HashSet<TuiNode> _matchingLayers = [];
    private List<Row>? _layerRows;
    private bool _layerStructureChanged;
    private int _layerSelection = -1;
    private string _layerQuery = "";
    private Visual _controlsPanel = null!;
    private Visual _layersPanel = null!;
    private Button _controlsTab = null!;
    private Button _layersTab = null!;
    private bool _showLayers, _focusPreview, _interactPreview, _nativeOnly;
    private Themes.ThemePalette? _previewTheme;
    private string _previewThemeName = "Application theme";
    private int _previewColumns, _previewRows;

    [MemberNotNull(nameof(_paletteViewport))]
    private Grid CreateSidebar() {
        _controlsTab = new Button("Controls").Click(() => ShowControls());
        _layersTab = new Button("Layers").Click(ShowLayers);
        foreach (var button in new[] { _controlsTab, _layersTab }) {
            button.SetStyle(ButtonStyle.Default with { ShowBorder = false, Padding = new(0) });
        }
        var collapse = new Button("»").Click(ToggleSidebar);
        collapse.SetStyle(ButtonStyle.Default with { ShowBorder = false, Padding = new(0) });
        var tabs = new HStack(_controlsTab, _layersTab, new TooltipHost(collapse) { TooltipContent = new TextBlock("Hide sidebar") }) { Spacing = 2 };
        _controlsPanel = SidebarPanel(_paletteHeading, _paletteSearch, CreatePalette());
        var collapseLayer = new Button("−").Click(() => SetLayerCollapsed(true));
        var expandLayer = new Button("+").Click(() => SetLayerCollapsed(false));
        foreach (var button in new[] { collapseLayer, expandLayer }) button.SetStyle(ButtonStyle.Default with { ShowBorder = false, Padding = new(0) });
        var layerBar = new HStack(_layerHeading,
            new TooltipHost(collapseLayer) { TooltipContent = new TextBlock("Collapse selected branch") },
            new TooltipHost(expandLayer) { TooltipContent = new TextBlock("Expand selected branch") }) { Spacing = 1 };
        _layersPanel = SidebarPanel(layerBar, _layerSearch, _layerList);
        _layersPanel.IsVisible = false;
        ApplySidebarStyles();
        var stack = new ZStack(_controlsPanel, _layersPanel) { VerticalAlignment = Align.Stretch, HorizontalAlignment = Align.Stretch };
        _layerList.KeyDown((_, e) => {
            if (e.Handled || e.RoutingPhase == RoutingPhase.Preview) return;
            if (e.Key is TerminalKey.Left or TerminalKey.Right) {
                SetLayerCollapsed(e.Key == TerminalKey.Left);
                e.Handled = true;
            }
            else if (e.Key == TerminalKey.Delete) {
                Confirm("Delete selected control and its children?", DeleteSelected);
                e.Handled = true;
            }
        });
        foreach (var (key, direction) in new[] { (TerminalKey.Up, -1), (TerminalKey.Down, 1) }) {
            _layerList.AddCommand(new Command {
                Id = "fullscreen.designer.layers.move." + key, LabelMarkup = "Move layer", Gesture = new KeyGesture(key, TerminalModifiers.Shift),
                Execute = _ => Move(direction)
            });
        }
        _layerSearch.KeyDown((_, e) => {
            if (e.Key == TerminalKey.Enter && e.RoutingPhase != RoutingPhase.Preview && _visibleLayers.Count > 0) {
                Root.App?.Focus(_layerList);
                int firstMatch = _visibleLayers.FindIndex(index => LayerMatches(_rows[index].Node, _layerQuery));
                if (firstMatch >= 0) {
                    _layerList.SelectedIndex = firstMatch;
                    _tree.SelectedIndex = _visibleLayers[firstMatch];
                }
                e.Handled = true;
            }
        });
        var sidebar = new Grid { HorizontalAlignment = Align.Stretch, VerticalAlignment = Align.Stretch };
        sidebar.ColumnDefinitions.Add(new() { Width = GridLength.Star(1) });
        sidebar.RowDefinitions.Add(new() { Height = GridLength.Auto });
        sidebar.RowDefinitions.Add(new() { Height = GridLength.Star(1) });
        sidebar.Cells.Add(new(tabs) { Row = 0, Column = 0 });
        sidebar.Cells.Add(new(stack) { Row = 1, Column = 0 });
        return sidebar;
    }

    private static Grid SidebarPanel(Visual heading, TextBox search, Visual content) {
        var panel = new Grid { HorizontalAlignment = Align.Stretch, VerticalAlignment = Align.Stretch };
        panel.ColumnDefinitions.Add(new() { Width = GridLength.Star(1) });
        panel.RowDefinitions.Add(new() { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new() { Height = GridLength.Auto });
        panel.RowDefinitions.Add(new() { Height = GridLength.Star(1) });
        panel.Cells.Add(new(heading) { Row = 0, Column = 0 });
        panel.Cells.Add(new(search) { Row = 1, Column = 0 });
        panel.Cells.Add(new(content) { Row = 2, Column = 0 });
        return panel;
    }

    private void ShowControls() => ShowSidebar(false);
    private void ShowLayers() => ShowSidebar(true);

    private void ShowSidebar(bool layers) {
        _showLayers = layers;
        _focusPreview = false;
        _paletteOpen = true;
        if (!_preferences.SidebarVisible) {
            _preferences.SidebarVisible = true;
            SavePreferences();
        }
        _controlsPanel.IsVisible = !layers;
        _layersPanel.IsVisible = layers;
        ApplySidebarStyles();
        if (layers) RefreshLayers(revealSelection: true);
        UpdatePanes();
        if (!_minimal) Root.App?.Focus(layers ? _layerSearch : _paletteSearch);
    }

    private void ApplySidebarStyles() {
        _layerList.SetStyle(ListBoxStyle.Default with {
            MarkerGlyph = new Rune('▌'), Item = _theme.Body,
            SelectedFocused = _theme.Selected | TextStyle.Bold,
            SelectedUnfocused = _theme.Body.WithBackground(Color.Mix(_theme.Background, _theme.Accent, 0.26f)) | TextStyle.Bold
        });
        foreach (var (button, selected) in new[] { (_controlsTab, !_showLayers), (_layersTab, _showLayers) }) {
            button.SetStyle(ButtonStyle.Default with {
                ShowBorder = false, Padding = new(0), Normal = selected ? _theme.Selected | TextStyle.Bold : _theme.Body,
                Hovered = _theme.Selected, Focused = _theme.Selected | TextStyle.Underline, Pressed = _theme.Hot
            });
        }
    }

    private void UpdateLayers() {
        if (_layerQuery != (_layerSearch.Text?.Trim() ?? "")) RefreshLayers();
        int index = _layerList.SelectedIndex;
        if (!_showLayers || index == _layerSelection || index < 0 || index >= _visibleLayers.Count) return;
        _layerSelection = index;
        _tree.SelectedIndex = _visibleLayers[index];
    }

    private void RefreshLayers(bool revealSelection = false) {
        string query = _layerSearch.Text?.Trim() ?? "";
        bool rebuild = _layerStructureChanged || query != _layerQuery || !SameLayerRows(_layerRows, _rows, query.Length > 0);
        var selected = _rows[_selection].Node;
        if (revealSelection) {
            if (query.Length != 0 && !LayerMatches(selected, query)) {
                _layerSearch.Text = query = "";
                rebuild = true;
            }
            for (var parent = _rows[_selection].Parent; parent is not null; parent = _rows.First(row => row.Node == parent).Parent) {
                rebuild |= _collapsedLayers.Remove(parent.Id);
            }
        }
        _layerRows = _rows;
        _layerQuery = query;
        if (!rebuild) {
            SyncLayerSelection();
            return;
        }
        _layerStructureChanged = false;
        _matchingLayers.Clear();
        if (query.Length > 0) {
            for (int index = _rows.Count - 1; index >= 0; index--) {
                var row = _rows[index];
                if (!_matchingLayers.Contains(row.Node) && !LayerMatches(row.Node, query)) continue;
                _matchingLayers.Add(row.Node);
                if (row.Parent is not null) _matchingLayers.Add(row.Parent);
            }
        }
        _visibleLayers.Clear();
        _layerList.Items.Clear();
        int hiddenDepth = int.MaxValue;
        for (int index = 0; index < _rows.Count; index++) {
            var row = _rows[index];
            if (row.Depth > hiddenDepth) continue;
            hiddenDepth = int.MaxValue;
            if (query.Length > 0 && row.Parent is not null && !_matchingLayers.Contains(row.Node)) continue;
            bool collapsed = _layerQuery.Length == 0 && _collapsedLayers.Contains(row.Node.Id);
            string marker = row.Node.Children.Count == 0 ? "  " : collapsed ? "▸ " : "▾ ";
            _visibleLayers.Add(index);
            _layerList.Items.Add(new string(' ', row.Depth * 2) + marker + row.Node.Id + " · " + row.Node.Type);
            if (collapsed) hiddenDepth = row.Depth;
        }
        _layerHeading.Text = $"LAYERS · {_visibleLayers.Count}/{_rows.Count}";
        SyncLayerSelection();
        _collapsedLayers.IntersectWith(_rows.Select(row => row.Node.Id));
    }

    private void SyncLayerSelection() {
        _layerList.SelectedIndex = _visibleLayers.IndexOf(_selection);
        _layerSelection = _layerList.SelectedIndex;
    }

    private static bool SameLayerRows(List<Row>? oldRows, List<Row> newRows, bool searching) {
        if (ReferenceEquals(oldRows, newRows)) return true;
        if (oldRows is null || oldRows.Count != newRows.Count) return false;
        for (int index = 0; index < newRows.Count; index++) {
            var old = oldRows[index];
            var next = newRows[index];
            if (old.Depth != next.Depth || old.Node.Id != next.Node.Id || old.Node.Type != next.Node.Type
                || old.Node.Children.Count != next.Node.Children.Count || searching && old.Node.Text != next.Node.Text) return false;
        }
        return true;
    }

    private static bool LayerMatches(TuiNode node, string query) =>
        node.Id.Contains(query, StringComparison.OrdinalIgnoreCase) || node.Type.Contains(query, StringComparison.OrdinalIgnoreCase)
        || (node.Type is not ("TextBox" or "TextArea") && node.Text.Contains(query, StringComparison.OrdinalIgnoreCase));

    private void SetLayerCollapsed(bool collapse) {
        if (_layerQuery.Length != 0 || _rows[_selection].Node.Children.Count == 0) return;
        string id = _rows[_selection].Node.Id;
        _layerStructureChanged |= collapse ? _collapsedLayers.Add(id) : _collapsedLayers.Remove(id);
        RefreshLayers();
    }

    private void ResizeSidebar(int delta) {
        _preferences.SidebarWidth = Math.Clamp(_preferences.SidebarWidth + delta, 20, 42);
        UpdatePanes();
        SavePreferences();
    }

    private void UpdateToolbar(int width) {
        static void SetLabel(TooltipHost host, string label) {
            var button = (Button)host.Content!;
            ((TextBlock)button.Content!).Text = label;
            button.MinWidth = button.MaxWidth = Math.Max(5, label.Length + 2);
        }
        SetLabel(_panelsButton, width >= 95 ? "Panels" : "⚙");
        SetLabel(_templatesButton, width >= 95 ? "Templates" : "▧");
    }

    private void ToggleSidebar() {
        _focusPreview = false;
        _paletteOpen = !_paletteOpen;
        _preferences.SidebarVisible = _paletteOpen;
        UpdatePanes();
        SavePreferences();
    }

    private void ToggleNativeControls() {
        _nativeOnly = !_nativeOnly;
        UpdatePalette(force: true);
        _status.Text = _nativeOnly ? "Showing native XenoAtom controls" : "Showing all controls";
    }

    private void ToggleFocusPreview() {
        _focusPreview = !_focusPreview;
        UpdatePanes();
        Root.App?.Focus(_previewHost);
    }

    private void ResetWorkspace() {
        _preferences.Height = 5;
        _preferences.SidebarWidth = TuiDesignerPreferences.DefaultSidebarWidth;
        _preferences.SidebarVisible = true;
        _preferences.Properties = DesignerPropertiesMode.Always;
        _inspectorOpen = true;
        _focusPreview = false;
        ShowControls();
        SavePreferences();
    }

    private void SetPreviewSize(int columns, int rows) {
        _previewColumns = columns;
        _previewRows = rows;
        UpdatePreviewSize();
        _status.Text = columns == 0 ? "Preview · fit workspace" : $"Preview · up to {columns} × {rows} cells";
    }

    private void UpdatePreviewSize() {
        int width = _previewColumns == 0 ? 0 : Math.Min(_previewColumns, Math.Max(0, _previewHost.Bounds.Width - 2));
        int height = _previewRows == 0 ? 0 : Math.Min(_previewRows, Math.Max(0, _previewHost.Bounds.Height - 2));
        if (_previewContent.MinWidth == width && _previewContent.MinHeight == height &&
            _previewContent.MaxWidth == (width == 0 ? int.MaxValue : width) && _previewContent.MaxHeight == (height == 0 ? int.MaxValue : height)) return;
        _previewContent.MinWidth = width;
        _previewContent.MinHeight = height;
        _previewContent.MaxWidth = width == 0 ? int.MaxValue : width;
        _previewContent.MaxHeight = height == 0 ? int.MaxValue : height;
        _previewContent.HorizontalAlignment = _previewColumns == 0 ? Align.Stretch : Align.Start;
        _previewContent.VerticalAlignment = _previewRows == 0 ? Align.Stretch : Align.Start;
        _markers?.Refresh();
    }

    private void SetPreviewTheme(string name) {
        _previewThemeName = name;
        _previewTheme = name == "Application theme" ? null : Themes.ThemeCatalog.Load(name);
        _preview.ApplyTheme(_previewTheme ?? _theme);
        _status.Text = "Preview theme · " + name;
    }

    private void ToggleInteraction() {
        _interactPreview = !_interactPreview;
        if (_markers is not null) _markers.IsVisible = !_interactPreview;
        _status.Text = _interactPreview ? "Preview interaction · handlers disabled · Escape returns to design" : "Design mode · select and drag controls";
        if (_interactPreview) {
            Root.App?.Focus(_preview.Root.EnumerateVisualsDepthFirst().FirstOrDefault(visual => visual.Focusable && visual.IsTabStop));
        }
        else {
            Root.App?.Focus(_previewHost);
            RefreshPreview();
        }
    }
}
