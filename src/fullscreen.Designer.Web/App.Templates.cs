using fullscreen.Custom;
using Microsoft.AspNetCore.Components.Web;

namespace Fullscreen.Designer.Web;

public partial class App {
    private sealed record LayoutTemplate(string Id, string Name, string Description, int Columns = 60, int Rows = 24);

    private static readonly LayoutTemplate[] Templates = [
        new("ContactForm", "Contact form", "Bound text fields and form actions"),
        new("SettingsTabs", "Settings tabs", "Tabbed preferences with selects and toggles"),
        new("ReusableControls", "Deployment workbench", "A deployment inventory, chart, and editable configuration", 80, 40),
        new("NightShift", "Night shift", "A service desk dashboard with sample incidents and capacity", 80, 24),
        new("LaunchChecklist", "Launch checklist", "A release readiness checklist with editable run notes")
    ];

    private bool showTemplates;

    private void HandleTemplateKey(KeyboardEventArgs key) {
        if (key.Key == "Escape") {
            showTemplates = false;
        }
    }

    private static TuiDocument ReadTemplate(LayoutTemplate template) {
        var assembly = typeof(App).Assembly;
        using var stream = assembly.GetManifestResourceStream($"Templates/{template.Id}.json")!;
        using var reader = new StreamReader(stream);
        return TuiDocument.FromJson(reader.ReadToEnd());
    }

    private void UseTemplate(LayoutTemplate template) {
        SetDocument(ReadTemplate(template));
        columns = template.Columns;
        rows = template.Rows;
        showTemplates = false;
    }
}
