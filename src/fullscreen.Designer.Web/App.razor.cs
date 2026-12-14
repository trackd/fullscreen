using fullscreen.Custom;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Fullscreen.Designer.Web;

public partial class App {
    private static IReadOnlyList<TuiControlInfo> Controls => TuiControlCatalog.Sorted;

    private TuiDocument document = null!;
    private TuiNode selected = null!;
    private string search = "";
    private int columns = 60;
    private int rows = 24;
    private bool interactWithPreview;
    private bool showJson;
    private bool valid;
    private string json = "";
    private string script = "";
    private string status = "";
    private bool showImport;
    private string importText = "";
    private string importError = "";

    protected override void OnInitialized() => LoadContactForm();

    private static string ControlLabel(string type) => type switch {
        "VStack" => "Vertical stack",
        "HStack" => "Horizontal stack",
        "TextBox" => "Text input",
        "TextArea" => "Text area",
        "CheckBox" => "Checkbox",
        _ => type
    };

    private static string ControlIcon(string type) => type switch {
        "VStack" => "☷",
        "HStack" => "▥",
        "Text" => "Aa",
        "TextBox" or "TextArea" => "I",
        "Button" => "↵",
        "CheckBox" => "☑",
        _ => "▣"
    };

    private bool MatchesSearch(TuiControlInfo control) =>
        ControlLabel(control.Name).Contains(search, StringComparison.OrdinalIgnoreCase)
        || control.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
        || control.Category.Contains(search, StringComparison.OrdinalIgnoreCase);
    private void Select(TuiNode node) => selected = node;

    private void SelectPreviewControl(string id) {
        if (Nodes(document.Root).FirstOrDefault(node => node.Id == id) is { } node) {
            Select(node);
        }
    }

    private void NewLayout() => SetDocument(new TuiDocument {
        Title = "Untitled TUI",
        Root = new TuiNode { Id = "root", Type = "VStack", Spacing = 1 }
    });

    private void LoadContactForm() => SetDocument(new TuiDocument {
        Title = "Contact form",
        Root = new TuiNode {
            Id = "root", Type = "VStack", Spacing = 1,
            Children = [
                new() { Id = "heading", Type = "Text", Text = "Contact details", Bold = true },
                Field("Name", "name", "TextBox"),
                Field("Email", "email", "TextBox"),
                Field("Message", "message", "TextArea"),
                new() { Id = "submit", Type = "Button", Text = "Submit", Close = true }
            ]
        }
    });

    private static TuiNode Field(string label, string key, string type) => new() {
        Id = key + "Field",
        Type = "VStack",
        Children = [
            new() { Id = key + "Label", Type = "Text", Text = label },
            new() { Id = key, Type = type, Bind = key }
        ]
    };

    private void SetDocument(TuiDocument layout) {
        if (document is not null) {
            Remember();
        }

        document = layout;
        selected = document.Root;
        Refresh();
    }

    private void Refresh() {
        try {
            json = document.ToJson();
            script = TuiScriptExporter.Generate(document);
            valid = true;
            status = showJson ? "Paste this JSON into the designer to reopen the layout." :
                "Copy into a .ps1 file and run it with Fullscreen installed.";
        }
        catch (ArgumentException error) {
            valid = false;
            status = error.Message;
        }
    }

    private void ShowFormat(bool layoutJson) {
        showJson = layoutJson;
        Refresh();
    }

    private async Task Copy() {
        try {
            await Browser.InvokeVoidAsync("navigator.clipboard.writeText", showJson ? json : script);
            status = showJson ? "Layout JSON copied." : "PowerShell copied.";
        }
        catch (JSException) {
            status = "Clipboard unavailable. Select and copy the code from the pane.";
        }
    }

    private void OpenImport(bool edit) {
        editingJson = edit;
        importText = edit ? Snapshot().Json : "";
        importError = "";
        showImport = true;
    }

    private void HandleImportKey(KeyboardEventArgs key) {
        if (key.Key == "Escape") {
            showImport = false;
        }
    }

    private void Import() {
        try {
            var layout = TuiDocument.FromJson(importText);
            SetDocument(layout);
            showImport = false;
        }
        catch (ArgumentException error) {
            importError = error.Message;
        }
    }

    private static IEnumerable<TuiNode> Nodes(TuiNode root) {
        yield return root;
        foreach (var child in root.Children) {
            foreach (var descendant in Nodes(child)) {
                yield return descendant;
            }
        }
    }

    private static TuiNode? ParentOf(TuiNode root, TuiNode node) =>
        Nodes(root).FirstOrDefault(candidate => candidate.Children.Contains(node));
}
