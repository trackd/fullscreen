using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Commands;
using XenoAtom.Terminal.UI.Input;
using static fullscreen.Custom.TuiDesignerTemplates;

namespace fullscreen.Custom;

public sealed partial class TuiDesignerApp {
    private Dialog? _templateDialog;
    private TextBox? _templateSearch;
    private ListBox<string>? _templateList;
    private Paragraph? _templateDescription;
    private LayoutTemplate[] _matchingTemplates = [];
    private string? _templateQuery;
    private int _templateSelection = -1;

    private void ShowTemplates() {
        if (_templateDialog is not null || !ApplyProperties()) return;
        _templateSearch = new TextBox("") { Placeholder = "Search templates by name or category" };
        _templateList = new ListBox<string> { MaxHeight = Math.Clamp(Root.Bounds.Height - 11, 3, 12) };
        _templateDescription = new Paragraph("") { Wrap = true };
        _templateDialog = new Dialog {
            Title = new TextBlock("Templates"), IsModal = true, Width = Math.Min(76, Math.Max(20, Root.Bounds.Width - 4)),
            Content = new VStack(_templateSearch, _templateList, _templateDescription,
                new Paragraph("Use a template to replace the current layout. Undo restores your previous design.") { Wrap = true },
                new HStack(new Button("Use template").Click(UseSelectedTemplate), new Button("Cancel").Click(CloseTemplates)))
        };
        foreach (var target in new Visual[] { _templateSearch, _templateList }) {
            target.AddCommand(new Command { Id = "fullscreen.designer.template.select", LabelMarkup = "Use template", Gesture = new KeyGesture(TerminalKey.Enter), Execute = _ => UseSelectedTemplate() });
        }
        _templateDialog.AddCommand(new Command { Id = "fullscreen.designer.template.cancel", LabelMarkup = "Cancel", Gesture = new KeyGesture(TerminalKey.Escape), Execute = _ => CloseTemplates() });
        foreach (var (key, direction) in new[] { (TerminalKey.Up, -1), (TerminalKey.Down, 1) }) {
            _templateSearch.AddCommand(new Command { Id = "fullscreen.designer.template." + key, LabelMarkup = key.ToString(), Gesture = new KeyGesture(key), Execute = _ => {
                if (_matchingTemplates.Length > 0) _templateList.SelectedIndex = Math.Clamp(_templateList.SelectedIndex + direction, 0, _matchingTemplates.Length - 1);
            } });
        }
        _templateQuery = null;
        UpdateTemplateSearch();
        _templateDialog.Show();
        Root.App?.Focus(_templateSearch);
    }

    private void UpdateTemplateSearch() {
        if (_templateDialog is null || _templateSearch is null || _templateList is null || _templateDescription is null) return;
        string query = _templateSearch.Text?.Trim() ?? "";
        if (_templateQuery != query) {
            _templateQuery = query;
            _matchingTemplates = [.. Templates.Concat(NativeTemplates).Where(template =>
                (!_nativeOnly || template.Native) && (template.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || template.Category.Contains(query, StringComparison.OrdinalIgnoreCase)
                || template.Description.Contains(query, StringComparison.OrdinalIgnoreCase)))];
            _templateList.Items.Clear();
            foreach (var template in _matchingTemplates) _templateList.Items.Add(template.Name + " · " + template.Category);
            _templateList.SelectedIndex = _matchingTemplates.Length > 0 ? 0 : -1;
            _templateSelection = -2;
        }
        if (_templateSelection == _templateList.SelectedIndex) return;
        _templateSelection = _templateList.SelectedIndex;
        _templateDescription.Text = _templateSelection >= 0 && _templateSelection < _matchingTemplates.Length
            ? _matchingTemplates[_templateSelection].Description : "No matching templates.";
    }

    private void CloseTemplates() {
        _templateDialog?.Close();
        _templateDialog = null;
        _templateSearch = null;
        _templateList = null;
        _templateDescription = null;
        Root.App?.Focus(_previewHost);
    }

    private void UseSelectedTemplate() {
        UpdateTemplateSearch();
        if (_templateSelection < 0 || _templateSelection >= _matchingTemplates.Length) return;
        var template = _matchingTemplates[_templateSelection];
        var document = ReadTemplate(template);
        ReplaceLayout(document);
        SetPreviewSize(template.Columns, template.Rows);
        CloseTemplates();
        _status.Text = "Template loaded · " + template.Name + " · Undo to restore";
    }

    private void NewBlankLayout() {
        if (!ApplyProperties()) return;
        ReplaceLayout(new TuiDocument());
        SetPreviewSize(0, 0);
        _status.Text = "Blank layout · Undo to restore the previous layout";
    }

    private void ReplaceLayout(TuiDocument document) {
        Remember();
        Document = document;
        _collapsedLayers.Clear();
        _layerStructureChanged = true;
        _layerSearch.Text = "";
        Rebuild(0);
    }
}
