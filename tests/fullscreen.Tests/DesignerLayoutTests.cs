using System.Reflection;
using fullscreen.Custom;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Styling;
using fullscreen.Themes;

namespace fullscreen.Tests;

[TestClass]
[DoNotParallelize]
public sealed class DesignerLayoutTests {
    private static T Field<T>(TuiDesignerApp designer, string name) =>
        (T)typeof(TuiDesignerApp).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(designer)!;
    private static Visual Editor(TuiDesignerApp designer, string name) =>
        Field<Dictionary<string, Visual>>(designer, "_editors")[name];
    private static Button Button(TuiDesignerApp designer, string text) =>
        designer.Root.EnumerateVisualsDepthFirst().OfType<Button>().Single(button => button.Content is TextBlock label && label.Text == text);

    [TestMethod]
    public async Task LayersSearchSelectsControlsAndCollapsesBranchesWithoutEditing() {
        using var designer = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { });
        await using var ui = new DesignerUxTests.UiSession(designer.Root, () => designer.Tick());
        var layers = Field<ListBox<string>>(designer, "_layerList");
        var search = Field<TextBox>(designer, "_layerSearch");
        ui.Key(TerminalKey.F6, () => ui.App.FocusedElement == search);
        Assert.HasCount(4, layers.Items);
        ui.App.Focus(layers);
        ui.Key(TerminalKey.Left, () => layers.Items.Count == 1);
        ui.Key(TerminalKey.Right, () => layers.Items.Count == 4);
        string firstRow = layers.Items[0];
        layers.SelectedIndex = 2;
        ui.Tick();
        Assert.AreSame(firstRow, layers.Items[0]);
        search.Text = "submit";
        ui.Tick();
        Assert.HasCount(2, layers.Items);
        layers.SelectedIndex = 1;
        ui.Tick();
        Assert.AreEqual("submit", ((TextBox)Editor(designer, "Id")).Text);
        Assert.AreEqual(3, designer.Tree.SelectedIndex);
        Assert.IsFalse(designer.Dirty);
        search.Text = "";
        ui.Tick();
        int x = layers.Bounds.X + 8, y = layers.Bounds.Y;
        ui.Mouse(TerminalMouseKind.Down, TerminalMouseButton.Left, x, y + 1,
            () => designer.Tree.SelectedIndex == 1);
        ui.Mouse(TerminalMouseKind.Move, TerminalMouseButton.Left, x + 3, y + 2,
            () => Field<string>(designer, "_dropId") == "name");
        ui.Mouse(TerminalMouseKind.Up, TerminalMouseButton.Left, x + 3, y + 2,
            () => designer.Document.Root.Children[1].Id == "heading");
        designer.Undo();
        Assert.IsFalse(designer.Dirty);
        layers.SelectedIndex = 2;
        ui.Tick();
        ui.App.Focus(layers);
        ui.Key(TerminalKey.Up, () => designer.Document.Root.Children[0].Id == "name", TerminalModifiers.Shift);
        designer.Undo();
        Assert.IsFalse(designer.Dirty);
        ui.Key(TerminalKey.F2, () => Field<Visual>(designer, "_controlsPanel").IsVisible);
        Assert.IsFalse(Field<Visual>(designer, "_layersPanel").IsVisible);
    }

    [TestMethod]
    public async Task PreviewFocusAndWorkspaceResetPreserveTheLayout() {
        using var designer = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { });
        await using var ui = new DesignerUxTests.UiSession(designer.Root, () => designer.Tick());
        string original = designer.Document.ToJson();
        var sidebar = Field<Border>(designer, "_sidebar");
        var inspector = Field<Padder>(designer, "_inspectorHost");
        void Invoke(string name, params object[] arguments) {
            typeof(TuiDesignerApp).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(designer, arguments);
            ui.Tick();
        }
        Invoke("ResizeSidebar", 8);
        Assert.AreEqual(36, sidebar.Bounds.Width);
        Invoke("ToggleFocusPreview");
        Assert.IsFalse(sidebar.IsVisible);
        Assert.IsFalse(inspector.IsVisible);
        Invoke("SetPreviewSize", 60, 20);
        Assert.AreEqual(60, Field<Padder>(designer, "_previewContent").Bounds.Width);
        Assert.AreEqual(20, Field<Padder>(designer, "_previewContent").Bounds.Height);
        Invoke("SetPreviewTheme", "Light Modern");
        Invoke("ToggleFocusPreview");
        Assert.IsTrue(sidebar.IsVisible);
        Assert.IsTrue(inspector.IsVisible);
        Invoke("ResetWorkspace");
        Assert.AreEqual(28, sidebar.Bounds.Width);
        Assert.AreEqual(original, designer.Document.ToJson());
        Assert.IsFalse(designer.Dirty);
    }

    [TestMethod]
    public async Task PreviewInteractionEditsOnlySandboxState() {
        using var designer = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { });
        await using var ui = new DesignerUxTests.UiSession(designer.Root, () => designer.Tick());
        string original = designer.Document.ToJson();
        typeof(TuiDesignerApp).GetMethod("ToggleInteraction", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(designer, null);
        ui.Tick();
        var input = designer.Preview.EnumerateVisualsDepthFirst().OfType<TextBox>().Single();
        ui.App.Focus(input);
        ui.Text("!", () => (input.Text ?? "").Contains('!'));
        Assert.AreEqual(original, designer.Document.ToJson());
        ui.Key(TerminalKey.Escape, () => !Field<bool>(designer, "_interactPreview"));
        Assert.AreEqual("World", designer.Preview.EnumerateVisualsDepthFirst().OfType<TextBox>().Single().Text);
        Assert.IsFalse(designer.Dirty);
    }

    [TestMethod]
    public async Task SearchableTemplatesUseSharedResourcesAndUndoRestoresTheDraft() {
        using var designer = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { });
        await using var ui = new DesignerUxTests.UiSession(designer.Root, () => designer.Tick());
        string original = designer.Document.ToJson();
        ui.Key(TerminalKey.F8, () => Field<TextBox>(designer, "_templateSearch") is not null);
        var search = Field<TextBox>(designer, "_templateSearch");
        var list = Field<ListBox<string>>(designer, "_templateList");
        search.Text = "Studio mixer";
        ui.Tick();
        Assert.HasCount(1, list.Items);
        ui.Key(TerminalKey.Enter, () => designer.Document.Title == "Studio mixer");
        Assert.IsTrue(designer.Dirty);
        designer.Undo();
        Assert.AreEqual(original, designer.Document.ToJson());
        Assert.IsFalse(designer.Dirty);
        foreach (var template in TuiDesignerTemplates.Templates.Concat(TuiDesignerTemplates.NativeTemplates)) {
            Assert.IsNotNull(TuiDesignerTemplates.ReadTemplate(template).Root, template.Name);
            if (template.Native) {
                string source = XenoAtomSource.Generate(TuiDesignerTemplates.ReadTemplate(template), ThemePalette.Default);
                Assert.Contains("#:package XenoAtom.Terminal.UI@", source, template.Name);
            }
        }
    }

    [TestMethod]
    public async Task PaletteRowsReserveSeparateColumnsForCategoryIconsAndAddActions() {
        using var designer = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { });
        await using var ui = new DesignerUxTests.UiSession(designer.Root, () => designer.Tick());
        var sidebar = Field<Border>(designer, "_sidebar");
        var labels = sidebar.EnumerateVisualsDepthFirst().OfType<TextBlock>().ToArray();
        var heading = labels.Single(label => label.Text == "APPLICATION");
        var control = labels.Single(label => label.Text == "FileBrowser");
        var row = Assert.IsInstanceOfType<Button>(control.Parent);
        Assert.AreEqual(heading.Bounds.X + 3, control.Bounds.X);
        Assert.AreEqual(sidebar.Bounds.X + 1, row.Bounds.X);
        Assert.AreEqual(Field<ScrollViewer>(designer, "_paletteViewport").ViewportWidth, heading.Bounds.Width, "Category color bars must fill the list width.");
        string rendered = ui.ScreenLine(row.Bounds.Y);
        Assert.AreEqual('▣', rendered[row.Bounds.X + 1]);
        Assert.AreEqual('+', rendered[row.Bounds.Right - 2]);
        Assert.Contains("FileBrowser", rendered);
        Assert.IsGreaterThan(0, control.Bounds.Width);
    }

    [TestMethod]
    public void PaletteContainsTheEntireCatalogAndCategoryBarsFollowTheTheme() {
        using var designer = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { });
        var palette = Field<List<(string Type, Visual Visual)>>(designer, "_palette");
        CollectionAssert.AreEquivalent(TuiDocument.ControlTypes, palette.Select(item => item.Type).ToArray());
        Assert.AreEqual("CONTROLS · " + TuiDocument.ControlTypes.Length, Field<TextBlock>(designer, "_paletteHeading").Text);
        foreach (string themeName in new[] { "Dark Modern", "Light Modern" }) {
            var theme = ThemeCatalog.Load(themeName);
            designer.ApplyTheme(theme);
            var categories = Field<List<(string Category, Visual Visual)>>(designer, "_paletteCategories");
            var data = categories.Single(item => item.Category == "Data").Visual.GetStyle<TextBlockStyle>();
            var input = categories.Single(item => item.Category == "Input").Visual.GetStyle<TextBlockStyle>();
            Assert.AreEqual(Color.Mix(theme.Background, theme.Success, 0.18f), data.Background);
            Assert.AreEqual(Color.Mix(theme.Background, theme.Warning, 0.18f), input.Background);
            Assert.AreNotEqual(data.Background, input.Background);
            Assert.AreEqual(theme.Success, data.Foreground);
            Assert.AreEqual(theme.Warning, input.Foreground);
            Assert.IsTrue(data.FillBackground);
            Assert.IsTrue(input.FillBackground);
            foreach (var item in palette) {
                var category = categories.Single(category => category.Category == TuiControlCatalog.Describe(item.Type).Category);
                var button = Assert.IsInstanceOfType<Button>(((TooltipHost)item.Visual).Content);
                Assert.AreEqual(theme.Foreground, button.Content!.GetStyle<TextBlockStyle>().Foreground);
                Assert.AreNotEqual(category.Visual.GetStyle<TextBlockStyle>().TextStyle, button.Content.GetStyle<TextBlockStyle>().TextStyle);
            }
            Assert.AreEqual("DATA", ((TextBlock)categories.Single(item => item.Category == "Data").Visual).Text);
        }
    }

    [TestMethod]
    public async Task SelectedRootHasCompleteBorderWithoutObscuringPreviewText() {
        using var designer = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { });
        await using var ui = new DesignerUxTests.UiSession(designer.Root, () => designer.Tick(), 100, 30);
        var root = Field<CustomTuiApp>(designer, "_preview").Controls["root"];
        var bounds = root.Bounds;
        Assert.AreEqual('┏', ui.ScreenLine(bounds.Y - 1)[bounds.X - 1]);
        Assert.AreEqual('┓', ui.ScreenLine(bounds.Y - 1)[bounds.Right]);
        Assert.AreEqual('┗', ui.ScreenLine(bounds.Bottom)[bounds.X - 1]);
        Assert.AreEqual('┛', ui.ScreenLine(bounds.Bottom)[bounds.Right]);
        Assert.IsTrue(Enumerable.Range(bounds.Y, bounds.Height).Any(y => ui.ScreenLine(y).Contains("Welcome to your TUI", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow("TextBox")]
    [DataRow("TextArea")]
    [DataRow("Grid")]
    public async Task SearchFindsControlsBeyondTheViewportAndEnterPrefersAnExactName(string name) {
        using var designer = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { });
        await using var ui = new DesignerUxTests.UiSession(designer.Root, () => designer.Tick());
        var search = Field<TextBox>(designer, "_paletteSearch");
        var scroll = Field<ScrollViewer>(designer, "_paletteViewport");
        scroll.VerticalOffset = 50;
        search.Text = name;
        ui.Tick();
        Assert.AreEqual(0, scroll.VerticalOffset);
        Assert.IsTrue(Field<TextBlock>(designer, "_paletteHeading").Text!.StartsWith("FOUND · ", StringComparison.Ordinal));
        ui.App.Focus(search);
        ui.Key(TerminalKey.Enter, () => designer.Document.Root.Children.Count == 4);
        Assert.AreEqual(name, designer.Document.Root.Children[^1].Type);
    }

    [TestMethod]
    [DataRow(80, 40)]
    [DataRow(100, 40)]
    [DataRow(120, 40)]
    public async Task CanvasUsesRemainingWidthWithControlsRightAndShallowPropertiesBelow(int width, int height) {
        using var designer = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { }, path: new string('x', 160) + ".tui.psd1");
        await using var ui = new DesignerUxTests.UiSession(designer.Root, () => designer.Tick(), width, height);
        ui.Tick();
        var canvas = Field<Padder>(designer, "_previewHost");
        var sidebar = Field<Border>(designer, "_sidebar");
        var properties = Field<Padder>(designer, "_inspectorHost");
        Assert.AreEqual(0, canvas.Bounds.X);
        Assert.AreEqual(1, canvas.Bounds.Y, "The entire header must occupy exactly one row, even with a long filename.");
        var heading = Field<TextBlock>(designer, "_heading");
        Assert.AreEqual(1, heading.Bounds.Height);
        var headerButtons = designer.Root.EnumerateVisualsDepthFirst().OfType<TooltipHost>().Where(host => host.Bounds.Y == 0 && host.Bounds.Height == 1).ToArray();
        Assert.HasCount(10, headerButtons);
        foreach (var button in headerButtons) {
            Assert.AreEqual(0, button.Bounds.Y);
            Assert.AreEqual(1, button.Bounds.Height);
            Assert.IsLessThanOrEqualTo(width, button.Bounds.Right);
            var icon = Assert.IsInstanceOfType<TextBlock>(((Button)button.Content!).Content);
            Assert.Contains(icon.Text!, ui.Output, "Every toolbar icon must actually render, including symbols wider than one cell.");
        }
        Assert.AreEqual(28, sidebar.Bounds.Width);
        Assert.AreEqual(width, sidebar.Bounds.Right);
        Assert.IsLessThanOrEqualTo(sidebar.Bounds.X, canvas.Bounds.Right);
        Assert.AreEqual(width, properties.Bounds.Width);
        Assert.IsGreaterThanOrEqualTo(canvas.Bounds.Bottom, properties.Bounds.Y);
        Assert.AreEqual(4, properties.Bounds.Height);
        Assert.AreEqual(height, properties.Bounds.Bottom, "No footer may reserve space below the properties panel.");
        Assert.AreEqual(width - 29, canvas.Bounds.Width);
        Assert.IsTrue(Field<Visual>(designer, "_controlsPanel").IsVisible);
        Assert.IsFalse(Field<Visual>(designer, "_layersPanel").IsVisible, "Controls are the initial sidebar tab.");
        Assert.IsGreaterThanOrEqualTo(8, canvas.Bounds.Height);
        Assert.IsFalse(designer.Dirty, "View layout must not modify the document.");
    }

    [TestMethod]
    public async Task AlwaysVisiblePropertiesFollowSelectionAndEscapeDismissesUntilNextSelection() {
        using var designer = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { });
        await using var ui = new DesignerUxTests.UiSession(designer.Root, () => designer.Tick());
        var panel = Field<Padder>(designer, "_inspectorHost");
        designer.Tree.SelectedIndex = 1;
        ui.Tick();
        Assert.AreEqual("Welcome to your TUI", ((TextArea)Editor(designer, "Text")).Text);
        Assert.AreEqual(4, panel.Bounds.Height);
        Assert.AreEqual(1, Editor(designer, "Text").Bounds.Height);
        Assert.AreEqual(panel.Bounds.Bottom, Editor(designer, "Text").Bounds.Bottom, "The panel must end at the value row, without blank rows below it.");
        ui.Key(TerminalKey.F3, () => ui.App.FocusedElement == Editor(designer, "Id"));
        ui.Key(TerminalKey.Escape, () => !panel.IsVisible);
        Assert.AreSame(Field<Padder>(designer, "_previewHost"), ui.App.FocusedElement);
        designer.Tree.SelectedIndex = 2;
        ui.Tick();
        Assert.IsTrue(panel.IsVisible);
        Assert.AreEqual("World", ((TextArea)Editor(designer, "Text")).Text);
        Assert.Contains("root / name", Field<TextBlock>(designer, "_selectionCaption").Text!);
        Assert.IsFalse(designer.Dirty);
    }

    [TestMethod]
    [DataRow("Always", true)]
    [DataRow("OnDemand", false)]
    [DataRow("Hidden", false)]
    public async Task PropertyVisibilityAndHeightAreRememberedOutsideTheDocument(string mode, bool visible) {
        string directory = Directory.CreateTempSubdirectory("fullscreen-designer-").FullName;
        try {
            string path = Path.Combine(directory, "designer.json");
            using (var designer = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { }, preferencesPath: path)) {
                await using var ui = new DesignerUxTests.UiSession(designer.Root, () => designer.Tick());
                designer.SetPropertiesMode(Enum.Parse<DesignerPropertiesMode>(mode));
                typeof(TuiDesignerApp).GetMethod("ResizeInspector", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(designer, [2]);
                typeof(TuiDesignerApp).GetMethod("ResizeSidebar", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(designer, [4]);
                typeof(TuiDesignerApp).GetMethod("ToggleSidebar", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(designer, null);
                Assert.IsFalse(designer.Dirty);
            }
            using var restored = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { }, preferencesPath: path);
            await using var next = new DesignerUxTests.UiSession(restored.Root, () => restored.Tick());
            restored.Tree.SelectedIndex = 1;
            next.Tick();
            var panel = Field<Padder>(restored, "_inspectorHost");
            Assert.AreEqual(visible, panel.IsVisible);
            Assert.AreEqual(7, TuiDesignerPreferences.Load(path).Height);
            Assert.AreEqual(32, TuiDesignerPreferences.Load(path).SidebarWidth);
            Assert.IsFalse(Field<Border>(restored, "_sidebar").IsVisible);
            next.Key(TerminalKey.F2, () => Field<Border>(restored, "_sidebar").IsVisible);
            Assert.AreEqual(32, Field<Border>(restored, "_sidebar").Bounds.Width);
            if (!visible) {
                next.Key(TerminalKey.F3, () => panel.IsVisible && next.App.FocusedElement == Editor(restored, "Id"));
            }
            Assert.AreEqual(4, panel.Bounds.Height, "A remembered height is a maximum; simple fields must not leave empty rows.");
            Assert.IsFalse(restored.Document.ToJson().Contains("OnDemand", StringComparison.Ordinal));
            Assert.IsFalse(restored.Dirty);
        }
        finally {
            Directory.Delete(directory, true);
        }
    }

    [TestMethod]
    public async Task LayoutGroupEditsRemainUndoableAndValidationRevealsAHiddenPanel() {
        using var designer = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { });
        await using var ui = new DesignerUxTests.UiSession(designer.Root, () => designer.Tick());
        var width = (TextBox)Editor(designer, "Width");
        ui.Activate(Button(designer, "Layout"), () => width.Parent!.IsVisible);
        ui.Key(TerminalKey.F3, () => ui.App.FocusedElement == width);
        width.Text = "24";
        Assert.IsTrue(designer.ApplyProperties());
        Assert.AreEqual(24, designer.Document.Root.Width);
        designer.Undo();
        Assert.IsNull(designer.Document.Root.Width);
        designer.SetPropertiesMode(DesignerPropertiesMode.Hidden);
        width.Text = "bad width";
        Assert.IsFalse(designer.ApplyProperties());
        ui.Tick();
        Assert.IsTrue(Field<Padder>(designer, "_inspectorHost").IsVisible);
        Assert.AreSame(width, ui.App.FocusedElement);
        Assert.AreEqual("bad width", width.Text);
        Assert.IsNull(designer.Document.Root.Width);
    }

    [TestMethod]
    public async Task CanvasRightClickSelectsTheClickedControlAndKeyboardOpensTheSameActions() {
        using var designer = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { });
        await using var ui = new DesignerUxTests.UiSession(designer.Root, () => designer.Tick());
        var text = designer.Preview.EnumerateVisualsDepthFirst().OfType<TextBlock>().Single(label => label.Text == "Welcome to your TUI");
        ui.Mouse(TerminalMouseKind.Down, TerminalMouseButton.Right, text.Bounds.X + 1, text.Bounds.Y,
            () => designer.Tree.SelectedIndex == 1 && ui.Output.Contains("Duplicate", StringComparison.Ordinal));
        ui.Key(TerminalKey.Escape, () => ui.App.FocusedElement?.GetType().Name != "ContextMenuList");
        ui.Key(TerminalKey.F7, () => ui.App.FocusedElement?.GetType().Name == "ContextMenuList");
        Assert.IsFalse(designer.Dirty);
    }

    [TestMethod]
    public void DuplicateAndWrapKeepUniqueIdsAndUndoRestoresTheOriginalStructure() {
        using var designer = new TuiDesignerApp(TuiDocument.Starter(), (_, _) => { });
        designer.Tree.SelectedIndex = 2;
        designer.Tick();
        typeof(TuiDesignerApp).GetMethod("DuplicateSelected", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(designer, null);
        CollectionAssert.AreEqual(new[] { "heading", "name", "name_copy", "submit" }, designer.Document.Root.Children.Select(node => node.Id).ToArray());
        Assert.AreEqual("World", designer.Document.Root.Children[2].Text);
        typeof(TuiDesignerApp).GetMethod("WrapSelected", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(designer, ["HStack"]);
        Assert.AreEqual("HStack", designer.Document.Root.Children[2].Type);
        Assert.AreEqual("name_copy", designer.Document.Root.Children[2].Children.Single().Id);
        designer.Undo();
        Assert.AreEqual("name_copy", designer.Document.Root.Children[2].Id);
        designer.Undo();
        CollectionAssert.AreEqual(new[] { "heading", "name", "submit" }, designer.Document.Root.Children.Select(node => node.Id).ToArray());
    }
}
