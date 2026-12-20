global using static fullscreen.Custom.TuiDesignerTemplates;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

public partial class App {
    [Reactive] private partial bool showTemplates { get; set; }
    [Reactive] private partial string templateSearch { get; set; }

    private void OpenTemplates() {
        templateSearch = "";
        showTemplates = true;
    }

    private bool MatchesTemplate(LayoutTemplate template) =>
        template.Name.Contains(templateSearch, StringComparison.OrdinalIgnoreCase)
        || template.Description.Contains(templateSearch, StringComparison.OrdinalIgnoreCase)
        || (NativeOnly ? NativeTemplateCategory : template.Category).Contains(templateSearch, StringComparison.OrdinalIgnoreCase)
        || !NativeOnly && template.Source?.Contains(templateSearch, StringComparison.OrdinalIgnoreCase) == true;

    private IEnumerable<LayoutTemplate> AvailableTemplates =>
        InVsCode && NativeOnly
            ? NativeTemplates.Concat(Templates.Where(template => template.Native))
            : Templates;

    private void HandleTemplateKey(DomEvent key) {
        if (key.Key == "Escape") {
            showTemplates = false;
        }
    }

    private void UseTemplate(LayoutTemplate template) {
        if (NativeOnly) {
            showJson = false;
        }
        SetDocument(ReadTemplate(template));
        ResizePreview(template.Columns, template.Rows);
        showTemplates = false;
    }
}
