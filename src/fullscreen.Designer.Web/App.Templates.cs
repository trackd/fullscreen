using fullscreen.Custom;
using Microsoft.AspNetCore.Components.Web;

namespace Fullscreen.Designer.Web;

public partial class App {
    private sealed record LayoutTemplate(string Id, string Name, string Description, string Category,
        string? Source = null, int Columns = 60, int Rows = 24);

    private static readonly LayoutTemplate[] Templates = [
        new("ContactForm", "Contact form", "Bound text fields and form actions", "Forms and controls", "ContactForm.ps1"),
        new("SettingsTabs", "Settings tabs", "Tabbed preferences with selects and toggles", "Forms and controls", "SettingsTabs.ps1"),
        new("ControlGallery", "Control gallery", "A compact tour of forms, tables, sliders, and native controls", "Forms and controls", "ControlGallery.ps1", 80, 32),
        new("CommandHelp", "Command help", "A command picker and a pane for usage notes", "Forms and controls", "CommandHelp.ps1"),
        new("LaunchChecklist", "Launch checklist", "A release readiness checklist with editable run notes", "Forms and controls"),
        new("ReusableControls", "Deployment workbench", "Deployment inventory, chart, and configuration draft", "Operations", "ReusableControls.ps1", 80, 40),
        new("NightShift", "Night shift", "Service desk dashboard with incidents and capacity", "Operations", Columns: 80),
        new("ServiceCards", "Service cards", "An accordion of service checks and ownership details", "Operations", "ServiceCards.ps1", 80, 32),
        new("LogTail", "Log tail", "A preview of recent application log entries", "Operations", "LogTail.ps1", 80, 24),
        new("BackgroundJob", "Background work", "Progress and output for a sample release job", "Operations", "BackgroundJob.ps1"),
        new("SystemSnapshot", "System snapshot", "CPU, memory, disk usage, and process snapshots", "Operations", "Show-SystemMonitor", 80, 32),
        new("ObjectInventory", "Object inventory", "A table of records with a selection binding", "Data and review", "Show-ObjectTable", 80, 24),
        new("FileWorkspace", "File workspace", "Side-by-side file lists with independent selections", "Data and review", "Show-Commander", 80, 24),
        new("GitReview", "Git review", "Changed files, a sample diff, and review notes", "Data and review", "Show-GitManager", 80, 24),
        new("ChartSampler", "Chart sampler", "Line, bar, and breakdown charts on sample campaign data", "Data and review", "Out-Chart", 80, 32),
        new("MissionControl", "Mission control", "Signal, task progress, and a lunar relay flight log", "Creative", Columns: 80, Rows: 32),
        new("StudioMixer", "Studio mixer", "Channel sliders and cue notes for a studio session", "Creative"),
        new("EventRunSheet", "Event run sheet", "A cue list with a second tab for stage readiness", "Creative", Columns: 80)
    ];

    private bool showTemplates;
    private string templateSearch = "";

    private void OpenTemplates() {
        templateSearch = "";
        showTemplates = true;
    }

    private bool MatchesTemplate(LayoutTemplate template) =>
        template.Name.Contains(templateSearch, StringComparison.OrdinalIgnoreCase)
        || template.Category.Contains(templateSearch, StringComparison.OrdinalIgnoreCase)
        || template.Description.Contains(templateSearch, StringComparison.OrdinalIgnoreCase)
        || template.Source?.Contains(templateSearch, StringComparison.OrdinalIgnoreCase) == true;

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
