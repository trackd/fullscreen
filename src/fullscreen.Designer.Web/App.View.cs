using NetWasm.UI;
using NetWasm.UI.Reactive;
using fullscreen.Custom;
using static NetWasm.UI.Html;

namespace fullscreen.Designer.Web;

// The document and its nodes change in place, so one version signal stands for all of them.
public partial class App {
    private readonly Signal<int> layoutVersion = new(0);
    private readonly Signal<int> collapsedVersion = new(0);
    private readonly Signal<int> problemsVersion = new(0);
    private readonly Signal<int> sizeVersion = new(0);
    private readonly Signal<TuiNode> selection = new(null!);
    private TuiDocument current = null!;
    private bool rendered;

    internal static App Instance { get; private set; } = null!;
    internal static TerminalPreview? Preview { get; set; }
    private static TerminalPreview? terminalPreview => Preview;

    internal TuiDocument document {
        get { _ = layoutVersion.Value; return current; }
        set { current = value; Touch(layoutVersion); }
    }
    internal TuiNode selected {
        get { _ = layoutVersion.Value; return selection.Value; }
        set => selection.Value = value;
    }
    private bool CanUndo { get { _ = layoutVersion.Value; return undo.Count > 0; } }
    private bool CanRedo { get { _ = layoutVersion.Value; return redo.Count > 0; } }

    private static void Touch(Signal<int> version) => version.Value = version.Peek() + 1;
    internal static void Run(Func<Task> work) => _ = Report(work);
    private static async Task Report(Func<Task> work) {
        Browser.ReleaseContext();
        try { await work(); }
        catch (Exception error) { Browser.Report(error.ToString()); }
    }
    private static int Number(string text) => int.TryParse(text, out int value) ? value : 0;

    // Writes the size inputs again after every change, so a rejected number does not stay in the box.
    private int SizeInput(int size) { _ = sizeVersion.Value; return size; }
    private void ChangeSize(Action change) {
        change();
        Touch(sizeVersion);
    }

    partial void OnInit() {
        Instance = this;
        SetInitialState();
        waitingForWorkspace = InVsCode;
        LoadContactForm();
        OnMount(() => {
            Scheduler.Flushed += Updated;
            Updated();
            if (InVsCode) {
                Run(Attach);
            }
        });
    }

    // Reactive properties cannot have initializers.
    private void SetInitialState() {
        search = "";
        columns = 60;
        rows = 24;
        cellWidth = DefaultCellWidth;
        cellHeight = DefaultCellHeight;
        previewTheme = "Default";
        json = "";
        script = "";
        status = "";
        importText = "";
        importError = "";
        layerSearch = "";
        handlerEvent = "";
        templateSearch = "";
    }

    private void Updated() {
        bool first = !rendered;
        rendered = true;
        Preview?.Paint();
        Run(async () => {
            await AfterDesignerRender(first);
            if (!InPractice) {
                await (InVsCode ? UpdateEditor() : StoreDraft(first));
            }
        });
    }

    // What the template lists. Rows are matched by object, so these return the same objects while nothing changed.
    private TuiNode[] SelectedNodes() => [selected];
    private TuiNode[] HandlerNodes() => !NativeOnly && valid && SelectedEvents.Length > 0 ? [selected] : [];
    private TuiNode[] Roots() => [document.Root];
    private (string Search, bool Native)? controlSearchKey;
    private string[] shownCategories = [];
    private Dictionary<string, TuiControlInfo[]> shownByCategory = [];

    private void RefreshControlSearch() {
        var key = (search, NativeOnly);
        if (controlSearchKey == key) return;
        shownByCategory = Controls.Where(control => (!key.NativeOnly || NativeTuiControls.Contains(control.Name)) && MatchesSearch(control))
            .GroupBy(control => control.Category).ToDictionary(group => group.Key, group => (TuiControlInfo[])[.. group]);
        shownCategories = [.. shownByCategory.Keys];
        controlSearchKey = key;
    }

    private string[] Categories() { RefreshControlSearch(); return shownCategories; }
    private TuiControlInfo[] ControlsIn(string category) { RefreshControlSearch(); return shownByCategory.GetValueOrDefault(category) ?? []; }
    private string TypeOf(TuiNode node) { _ = layoutVersion.Value; return node.Type; }
    private string[] PropertyGroups(TuiNode node) => [.. TuiControlCatalog.GetProperties(TypeOf(node)).Select(property => property.Group).Distinct()];
    private TuiPropertyInfo[] PropertiesIn(TuiNode node, string group) => [.. TuiControlCatalog.GetProperties(TypeOf(node)).Where(property => property.Group == group)];
    private TuiPropertyInfo[] NativeProperties(TuiNode node) => TuiControlCatalog.Get(TypeOf(node)).NativeProperties ?? [];
    private DesignerProblem[] ShownProblems() { _ = problemsVersion.Value; return [.. problems.Distinct()]; }
    private string TemplateCategory(LayoutTemplate template) => NativeOnly ? NativeTemplateCategory : template.Category;
    private string[] TemplateCategories() => [.. AvailableTemplates.Where(MatchesTemplate).Select(TemplateCategory).Distinct()];
    private LayoutTemplate[] TemplatesIn(string category) => [.. AvailableTemplates.Where(MatchesTemplate).Where(template => TemplateCategory(template) == category)];
    internal bool ParentCanContain => ParentOf(document.Root, selected) is { } parent && CanContain(parent);
    internal int SiblingIndex => ParentOf(document.Root, selected)?.Children.IndexOf(selected) ?? 0;
    internal int SiblingCount => ParentOf(document.Root, selected)?.Children.Count ?? 0;
    private bool CanIndent => SiblingIndex > 0 && ParentOf(document.Root, selected) is { } parent && CanContain(parent.Children[SiblingIndex - 1]);
    internal bool Collapsed(string id) { _ = collapsedVersion.Value; return layerSearch.Length == 0 && collapsedLayers.Contains(id); }
    private string FormatName => showJson ? "JSON" : NativeOnly ? "C#" : "PowerShell";

    internal void Call(string method, string argument) {
        switch (method) {
            case "LoadWorkspaceDocument": LoadWorkspaceDocument(argument); break;
            case "ShowWorkspaceConflict": ShowWorkspaceConflict(argument); break;
            case "ClearWorkspaceConflict": ClearWorkspaceConflict(); break;
            case "ClosePowerShellPreview": ClosePowerShellPreview(); break;
            case "DraftStorageFailed": ReportUnavailableDraftStorage(); break;
        }
    }
}
