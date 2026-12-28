using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Rendering;
using XenoAtom.Terminal;
using XenoAtom.Terminal.Backends;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Hosting;
using XenoAtom.Terminal.UI.Testing;
using fullscreen.Editing;

namespace fullscreen.Tests;

[TestClass]
public sealed class CodeEditorTests {
    [TestMethod]
    [DoNotParallelize]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CommandPaletteUsesDefaultOrConfiguredShortcutsAndClickableAction(bool customized) {
        var bindings = customized ? new EditorKeyBindings(new System.Collections.Hashtable {
            ["CommandPalette"] = new[] { "F2", "F3" }, ["Workspace"] = "F5", ["Minimal"] = "F11"
        }) : new EditorKeyBindings();
        using var editor = new CodeEditorApp([new("example")], null, 4, false, false, false, 1, 1,
            Environment.CurrentDirectory, keyBindings: bindings);
        var chrome = new fullscreen.Hosting.FullscreenChrome(editor, fullscreen.Themes.ThemePalette.Default);
        using var backend = new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(100, 24));
        using var session = Terminal.Open(backend, new TerminalOptions { ImplicitStartInput = true }, force: true);
        await using var terminal = new TerminalApp(chrome, session.Instance, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen });
        using var driver = new TerminalAppDriver(terminal);
        void Tick() { editor.Tick(); driver.Tick(TimeSpan.FromMilliseconds(20)); }
        void AssertPalette(bool expected) {
            Tick();
            Assert.AreEqual(expected, driver.Screen.GetText().Contains("Command Palette", StringComparison.Ordinal), driver.Screen.GetText());
        }
        driver.Start();
        try {
            Tick();
            driver.SendKey(customized ? TerminalKey.F1 : TerminalKey.F2);
            AssertPalette(false);
            driver.SendKey(customized ? TerminalKey.F2 : TerminalKey.F1);
            AssertPalette(true);
            driver.SendKey(TerminalKey.Escape);
            AssertPalette(false);
            if (customized) driver.SendKey(TerminalKey.F3);
            else driver.SendKey('p', TerminalModifiers.Alt);
            AssertPalette(true);
            driver.SendKey(TerminalKey.Escape);
            AssertPalette(false);
            if (!customized) {
                driver.SendKey('P', TerminalModifiers.Ctrl | TerminalModifiers.Shift);
                AssertPalette(true);
                driver.SendKey(TerminalKey.Escape);
                AssertPalette(false);
            }
            var actions = editor.Root.EnumerateVisualsDepthFirst().OfType<Button>().Single(button =>
                button.Content is TextBlock text && text.Text == "Actions");
            driver.Click(actions.Bounds.X, actions.Bounds.Y);
            AssertPalette(true);
            driver.SendKey(TerminalKey.Escape);
            AssertPalette(false);
            driver.SendKey(customized ? TerminalKey.F5 : TerminalKey.F9);
            Tick();
            Assert.DoesNotContain("WORKSPACE", driver.Screen.GetText());
            driver.SendKey(customized ? TerminalKey.F11 : TerminalKey.F4);
            Tick();
            Assert.AreEqual(0, editor.Active.Editor.Bounds.Y);
            driver.SendKey(customized ? TerminalKey.F11 : TerminalKey.F4);
            Tick();
            Assert.AreEqual(2, editor.Active.Editor.Bounds.Y);
        }
        finally { driver.Stop(); }
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task QuitShortcutLetsTheEditorCancelClosingAnUnsavedBuffer() {
        using var editor = new CodeEditorApp([new("original")], Environment.CurrentDirectory);
        var chrome = new fullscreen.Hosting.FullscreenChrome(editor, fullscreen.Themes.ThemePalette.Default);
        await using var ui = new DesignerUxTests.UiSession(chrome, () => editor.Tick());
        editor.Active.Editor.TextDocument.Replace(0, 0, "edit ");
        ui.Tick();
        bool HasDialog() => ui.App.Root.EnumerateVisualsDepthFirst().OfType<Dialog>().Any();
        ui.Key(TerminalKey.Unknown, HasDialog, TerminalModifiers.Ctrl, TerminalChar.CtrlQ);
        ui.Key(TerminalKey.Escape, () => !HasDialog());
        Assert.IsTrue(editor.Tick());
        Assert.AreEqual("edit original", editor.Active.Editor.Text);
    }

    [TestMethod]
    public void CompletionLayoutReservesSpaceForDetailsAndChoosesLargerSide() {
        var viewport = new XenoAtom.Terminal.UI.Geometry.Rectangle(29, 2, 91, 27);
        var nearTop = CodeEditorApp.CompletionLayout(viewport, 4, 8, 2);
        Assert.AreEqual(PopupPlacement.Below, nearTop.Placement);
        Assert.AreEqual(6, nearTop.ListHeight);
        Assert.AreEqual(2, nearTop.DetailHeight);
        var nearBottom = CodeEditorApp.CompletionLayout(viewport, 23, 1, 1);
        Assert.AreEqual(PopupPlacement.Above, nearBottom.Placement);
        Assert.AreEqual(1, nearBottom.ListHeight);
        Assert.AreEqual(1, nearBottom.DetailHeight);
        var shortViewport = CodeEditorApp.CompletionLayout(new XenoAtom.Terminal.UI.Geometry.Rectangle(0, 0, 80, 14), 7, 8, 2);
        Assert.AreEqual(PopupPlacement.Above, shortViewport.Placement);
        Assert.AreEqual(2, shortViewport.ListHeight);
        Assert.AreEqual(2, shortViewport.DetailHeight);
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task ParameterCompletionAppearsAboveCaretNearBottom() {
        string source = string.Join('\n', Enumerable.Repeat("# PowerShell", 24)) + "\nGet-Command -Na";
        using var editor = new CodeEditorApp([new(source)], Environment.CurrentDirectory, language: "powershell", line: 25, column: 16);
        var chrome = new fullscreen.Hosting.FullscreenChrome(editor, fullscreen.Themes.ThemePalette.Default);
        using var backend = new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(100, 24));
        using var session = Terminal.Open(backend, new TerminalOptions { ImplicitStartInput = true }, force: true);
        await using var terminal = new TerminalApp(chrome, session.Instance, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen });
        using var driver = new TerminalAppDriver(terminal);
        void Tick() { editor.Tick(); driver.Tick(TimeSpan.FromMilliseconds(20)); }
        driver.Start();
        try {
            Tick();
            Tick();
            driver.SendKey(TerminalKey.Space, TerminalModifiers.Ctrl);
            Assert.IsTrue(SpinWait.SpinUntil(() => {
                Tick();
                return driver.Screen.GetText().Contains("[string[]] Name", StringComparison.Ordinal);
            }, 10000), driver.Screen.GetText());
            var popup = terminal.Root.EnumerateVisualsDepthFirst().OfType<Popup>().Single();
            Assert.AreEqual(PopupPlacement.Above, popup.Placement);
            Assert.IsTrue(popup.AnchorRect.HasValue && popup.Content!.Bounds.Bottom < popup.AnchorRect.Value.Y, driver.Screen.GetText());
            var bounds = popup.Content!.Bounds;
            Assert.IsTrue(driver.Screen.GetLine(bounds.Bottom - 1).Contains('┘') || driver.Screen.GetLine(bounds.Bottom - 1).Contains('╯'), driver.Screen.GetText());
            const int cellHeight = 20;
            var svg = System.Xml.Linq.XDocument.Parse(fullscreen.Hosting.TerminalSvgSnapshot.CorrectText(
                terminal.CaptureSvg(new CellBufferSvgExportOptions { CellWidthPx = 10, CellHeightPx = cellHeight }), cellHeight));
            var root = svg.Root!;
            var ns = root.Name.Namespace;
            var detail = root.Elements(ns + "text").Single(element => element.Value.Contains("[string[]] Name", StringComparison.Ordinal));
            Assert.Contains("font-size:15px", root.Element(ns + "style")!.Value);
            Assert.Contains("dominant-baseline:central", root.Element(ns + "style")!.Value);
            Assert.IsFalse(detail.ElementsAfterSelf().Any(element => element.Name == ns + "rect"), "Later background rows must not obscure the parameter text.");
        }
        finally { driver.Stop(); }
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task CompletionWaitsForIdleAndScrollsToLastNativeResult() {
        using var editor = new CodeEditorApp([new("Get-Command ")], Environment.CurrentDirectory, language: "powershell", line: 1, column: 13);
        var chrome = new fullscreen.Hosting.FullscreenChrome(editor, fullscreen.Themes.ThemePalette.Default);
        using var backend = new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(100, 24));
        using var session = Terminal.Open(backend, new TerminalOptions { ImplicitStartInput = true }, force: true);
        await using var terminal = new TerminalApp(chrome, session.Instance, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen });
        using var driver = new TerminalAppDriver(terminal);
        void Tick() { editor.Tick(); driver.Tick(TimeSpan.FromMilliseconds(20)); }
        Popup? Popup() => terminal.Root.EnumerateVisualsDepthFirst().OfType<Popup>().SingleOrDefault();
        void AssertIdle(int milliseconds) {
            long deadline = Environment.TickCount64 + milliseconds;
            do {
                Tick();
                Assert.IsNull(Popup(), "Completion appeared before the idle delay.");
                Thread.Sleep(10);
            } while (Environment.TickCount64 < deadline);
        }
        driver.Start();
        try {
            Tick();
            driver.SendText("-");
            AssertIdle(300);
            driver.SendText("P");
            AssertIdle(550);
            Assert.IsTrue(SpinWait.SpinUntil(() => { Tick(); return Popup() is not null; }, 10000), driver.Screen.GetText());
            driver.SendKey(TerminalKey.Escape);
            driver.SendKey(TerminalKey.Backspace);
            driver.SendKey(TerminalKey.Space, TerminalModifiers.Ctrl);
            Assert.IsTrue(SpinWait.SpinUntil(() => { Tick(); return Popup() is not null; }, 10000), driver.Screen.GetText());
            var list = Popup()!.EnumerateVisualsDepthFirst().OfType<ListBox<string>>().Single();
            var scrollbar = Popup()!.Content!.EnumerateVisualsDepthFirst().OfType<VScrollBar>().Single(scroll => scroll.Maximum > 0);
            Assert.AreEqual(CodeEditorApp.CompletionVisibleRows, list.Items.Count);
            Assert.IsTrue(scrollbar.Maximum > 0);
            driver.SendKey(TerminalKey.End);
            Tick();
            Assert.AreEqual(scrollbar.Maximum, scrollbar.Value);
            Assert.AreEqual(list.Items.Count - 1, list.SelectedIndex);
            Assert.AreEqual(CodeEditorApp.CompletionVisibleRows, list.Items.Count);
            driver.SendKey(TerminalKey.Enter);
            Tick();
            Assert.IsNull(Popup());
            Assert.IsTrue(editor.Active.Editor.Text!.Length > "Get-Command -".Length);
        }
        finally { driver.Stop(); }
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task CompletionAcceptsKeyboardAndMouseSelectionsAfterScrolling() {
        using var editor = new CodeEditorApp([new("Get-Command -")], Environment.CurrentDirectory, language: "powershell", line: 1, column: 14);
        var chrome = new fullscreen.Hosting.FullscreenChrome(editor, fullscreen.Themes.ThemePalette.Default);
        using var backend = new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(120, 30));
        using var session = Terminal.Open(backend, new TerminalOptions { ImplicitStartInput = true }, force: true);
        await using var terminal = new TerminalApp(chrome, session.Instance, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen, EnableMouse = true });
        using var driver = new TerminalAppDriver(terminal);
        const string prefix = "Get-Command -";
        void Tick() { editor.Tick(); driver.Tick(TimeSpan.FromMilliseconds(20)); }
        Popup? Popup() => terminal.Root.EnumerateVisualsDepthFirst().OfType<Popup>().SingleOrDefault();
        ListBox<string> Open() {
            driver.SendKey(TerminalKey.Tab);
            Assert.IsTrue(SpinWait.SpinUntil(() => { Tick(); return Popup() is not null; }, 10000), driver.Screen.GetText());
            return Popup()!.Content!.EnumerateVisualsDepthFirst().OfType<ListBox<string>>().Single();
        }
        string SelectedName(ListBox<string> list) => list.Items[list.SelectedIndex].Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        void AssertAccepted(string name) {
            Tick();
            Assert.IsNull(Popup());
            Assert.AreEqual(prefix + name, editor.Active.Editor.Text);
            Assert.AreSame(editor.Active.Editor, terminal.FocusedElement);
        }
        void Reset() {
            var code = editor.Active.Editor;
            code.TextDocument.Replace(0, code.TextDocument.CurrentSnapshot.Length, prefix);
            code.GoToPosition(prefix.Length);
            Tick();
        }
        driver.Start();
        try {
            Tick();
            var list = Open();
            var scroll = Popup()!.Content!.EnumerateVisualsDepthFirst().OfType<VScrollBar>().Single(bar => bar.Maximum > 0);
            driver.SendKey(TerminalKey.Down);
            Tick();
            Assert.AreEqual(1, list.SelectedIndex);
            driver.SendKey(TerminalKey.PageDown);
            Tick();
            Assert.IsTrue(scroll.Value > 0);
            int beforeWheel = scroll.Value;
            driver.Wheel(list.Bounds.X + 2, list.Bounds.Y + 2, -1);
            Tick();
            Assert.IsTrue(scroll.Value > beforeWheel, driver.Screen.GetText());
            int afterWheel = scroll.Value + list.SelectedIndex;
            driver.Wheel(list.Bounds.X + 2, list.Bounds.Y + 2, 1);
            Tick();
            Assert.IsTrue(scroll.Value + list.SelectedIndex < afterWheel);
            driver.SendKey(TerminalKey.Home);
            Tick();
            Assert.AreEqual(0, scroll.Value);
            driver.Click(scroll.Bounds.X, scroll.Bounds.Bottom - 1);
            Tick();
            Assert.IsTrue(scroll.Value > 0, driver.Screen.GetText());
            int row = Enumerable.Range(1, list.Items.Count - 1).First(index => !list.Items[index].Contains('…'));
            driver.Click(list.Bounds.X + 2, list.Bounds.Y + row);
            Tick();
            Assert.AreEqual(row, list.SelectedIndex);
            string name = SelectedName(list);
            driver.SendKey(TerminalKey.Tab);
            AssertAccepted(name);

            Reset();
            list = Open();
            driver.SendKey(TerminalKey.End);
            Tick();
            row = Enumerable.Range(0, list.Items.Count).First(index => !list.Items[index].Contains('…'));
            name = list.Items[row].Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
            driver.DoubleClick(list.Bounds.X + 5, list.Bounds.Y + row);
            AssertAccepted(name);

            Reset();
            driver.Click(10, 0);
            Tick();
            Assert.Contains("PowerShell completion", driver.Screen.GetText());
            driver.SendKey(TerminalKey.Enter);
            Assert.IsTrue(SpinWait.SpinUntil(() => {
                Tick();
                return Popup()?.Content?.EnumerateVisualsDepthFirst().OfType<ListBox<string>>().Any() == true;
            }, 10000), driver.Screen.GetText());
            Assert.IsInstanceOfType<ListBox<string>>(terminal.FocusedElement);
        }
        finally { driver.Stop(); }
    }

    [TestMethod]
    public void CompletionRowsIncludeKindAndUsefulTooltipMetadata() {
        var parameter = new System.Management.Automation.CompletionResult("-LiteralPath", "LiteralPath", System.Management.Automation.CompletionResultType.ParameterName, "[string[]] LiteralPath\nAdditional syntax");
        string row = CodeEditorApp.CompletionRow(parameter, 18, 9);
        Assert.StartsWith("LiteralPath", row);
        Assert.EndsWith("Parameter", row);
        Assert.AreEqual("[string[]] LiteralPath", CodeEditorApp.CompletionDetail(parameter, 80));

        var custom = new System.Management.Automation.CompletionResult("Services", "Services", System.Management.Automation.CompletionResultType.ParameterValue, "Services\nList installed services and their current status.");
        Assert.EndsWith("Value", CodeEditorApp.CompletionRow(custom, 18, 9));
        Assert.AreEqual("List installed services and their current status.", CodeEditorApp.CompletionDetail(custom, 100));
        Assert.AreEqual("", CodeEditorApp.CompletionDetail(new System.Management.Automation.CompletionResult("Services"), 80));
        Assert.EndsWith("…", CodeEditorApp.CompletionDetail(custom, 12));
    }
    [TestMethod]
    [DoNotParallelize]
    public async Task QuickOpenFiltersWithBackspaceAndAcceptsWithEnter() {
        string directory = Directory.CreateTempSubdirectory("fullscreen-quick-open-").FullName;
        try {
            string path = Path.Combine(directory, "settings.json");
            await File.WriteAllTextAsync(path, "{}");
            using var app = new CodeEditorApp([new("")], directory);
            var chrome = new fullscreen.Hosting.FullscreenChrome(app, fullscreen.Themes.ThemePalette.Default);
            await using var ui = new DesignerUxTests.UiSession(chrome, () => app.Tick());
            Assert.IsTrue(SpinWait.SpinUntil(() => { ui.Tick(); return !app.Busy; }, 3000));
            ListBox<string>? Choices() => ui.App.Root.EnumerateVisualsDepthFirst().OfType<ListBox<string>>().SingleOrDefault();
            ui.Key(TerminalKey.Unknown, () => Choices() is not null, TerminalModifiers.Ctrl, TerminalChar.CtrlP);
            ui.Text("settingsx", () => Choices()?.Items.Count == 0);
            ui.Key(TerminalKey.Backspace, () => Choices()?.Items.Count == 1);
            ui.Key(TerminalKey.Enter, () => app.Active.Document.Path == path);
            Assert.AreEqual("{}", app.Active.Editor.Text);
            Assert.IsFalse(app.Root.EnumerateVisualsDepthFirst().OfType<TextBlock>().Any(block => block.Text == "Working…"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task QuickOpenPagesThroughLargeResults() {
        string directory = Directory.CreateTempSubdirectory("fullscreen-quick-open-page-").FullName;
        try {
            for (int index = 0; index < 30; index++) {
                await File.WriteAllTextAsync(Path.Combine(directory, $"file-{index:D2}.txt"), index.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            using var app = new CodeEditorApp([new("")], directory);
            var chrome = new fullscreen.Hosting.FullscreenChrome(app, fullscreen.Themes.ThemePalette.Default);
            await using var ui = new DesignerUxTests.UiSession(chrome, () => app.Tick());
            Assert.IsTrue(SpinWait.SpinUntil(() => { ui.Tick(); return !app.Busy; }, 3000));
            ListBox<string>? Choices() => ui.App.Root.EnumerateVisualsDepthFirst().OfType<ListBox<string>>().SingleOrDefault();
            ui.Key(TerminalKey.Unknown, () => Choices() is not null, TerminalModifiers.Ctrl, TerminalChar.CtrlP);
            Assert.HasCount(12, Choices()!.Items);
            ui.Key(TerminalKey.PageDown, () => Choices()?.Items.Contains("file-12.txt") == true);
            ui.Text("file-29", () => Choices()?.Items.Count == 1);
            ui.Key(TerminalKey.Enter, () => app.Active.Document.Path == Path.Combine(directory, "file-29.txt"));
            Assert.AreEqual("29", app.Active.Editor.Text);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task ResizingKeepsTheActiveTabVisible() {
        using var app = new CodeEditorApp([
            new("", "Get-WorkspaceProcess.ps1"), new("", "README.md"), new("{}", "settings.json")
        ], Environment.CurrentDirectory);
        var chrome = new fullscreen.Hosting.FullscreenChrome(app, fullscreen.Themes.ThemePalette.Default);
        using var backend = new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(120, 24));
        using var session = Terminal.Open(backend, new TerminalOptions { ImplicitStartInput = true }, force: true);
        await using var terminal = new TerminalApp(chrome, session.Instance, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen });
        using var driver = new TerminalAppDriver(terminal);
        void Tick() { app.Tick(); driver.Tick(TimeSpan.FromMilliseconds(20)); }
        driver.Start();
        try {
            Tick();
            Tick();
            app.Switch(2);
            Tick();
            driver.Resize(80, 24);
            Assert.IsTrue(SpinWait.SpinUntil(() => {
                Tick();
                return driver.Screen.GetLine(1).Contains("settings.json", StringComparison.Ordinal);
            }, 3000), driver.Screen.GetText());
            app.Active.Editor.TextDocument.Replace(0, 0, " ");
            Assert.IsTrue(SpinWait.SpinUntil(() => {
                Tick();
                return driver.Screen.GetLine(1).Contains("● settings.json", StringComparison.Ordinal);
            }, 3000), driver.Screen.GetText());
        }
        finally { driver.Stop(); }
    }

    [TestMethod]
    public void CompletionReplacementCanBeUndoneAndRedone() {
        var editor = CodeEditorFactory.Create("Get-Chi");
        VisualSnapshotRenderer.Render(editor, 80, 24);
        editor.GoToPosition(7);
        var bindings = new VimEditorBindings(editor, false);
        bindings.ApplyCompletionEdit(0, 7, "Get-ChildItem");
        Assert.AreEqual("Get-ChildItem", editor.Text);
        Assert.IsTrue(bindings.CanUndo);
        bindings.Undo();
        Assert.AreEqual("Get-Chi", editor.Text);
        Assert.IsTrue(bindings.CanRedo);
        bindings.Redo();
        Assert.AreEqual("Get-ChildItem", editor.Text);
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task UndoAndRedoPreserveTypingAcrossCompletionAndDiscardRedoOnNewEdit() {
        using var app = new CodeEditorApp([new("Get-")], Environment.CurrentDirectory, language: "plaintext", column: 5);
        var chrome = new fullscreen.Hosting.FullscreenChrome(app, fullscreen.Themes.ThemePalette.Default);
        using var backend = new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(100, 24));
        using var session = Terminal.Open(backend, new TerminalOptions { ImplicitStartInput = true }, force: true);
        await using var terminal = new TerminalApp(chrome, session.Instance, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen });
        using var driver = new TerminalAppDriver(terminal);
        void Tick() { app.Tick(); driver.Tick(TimeSpan.FromMilliseconds(20)); }
        void Key(char key, string expected) {
            driver.SendKey(key, TerminalModifiers.Ctrl);
            Tick();
            Assert.AreEqual(expected, app.Active.Editor.Text);
        }
        driver.Start();
        try {
            Tick(); Tick();
            driver.SendText("C"); Tick();
            driver.SendText("hi"); Tick();
            Assert.AreEqual("Get-Chi", app.Active.Editor.Text);
            app.Active.Vim!.ApplyCompletionEdit(0, 7, "Get-ChildItem");
            driver.SendText(" -Name"); Tick();
            Assert.AreEqual("Get-ChildItem -Name", app.Active.Editor.Text);
            Key('\u001a', "Get-ChildItem");
            Key('\u001a', "Get-Chi");
            Key('\u001a', "Get-");
            Key('\u0019', "Get-Chi");
            Key('\u0019', "Get-ChildItem");
            Key('\u0019', "Get-ChildItem -Name");
            Key('\u001a', "Get-ChildItem");
            driver.SendText(" -Path"); Tick();
            Assert.AreEqual("Get-ChildItem -Path", app.Active.Editor.Text);
            Assert.IsFalse(app.Active.Vim.CanRedo);
            driver.SendKey(TerminalKey.Backspace); Tick();
            Assert.AreEqual("Get-ChildItem -Pat", app.Active.Editor.Text);
            Key('\u001a', "Get-ChildItem -Path");
            Key('\u0019', "Get-ChildItem -Pat");
        }
        finally { driver.Stop(); }
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task VimNormalMovementDoesNotEditTheDocumentAndInsertModeIsOneUndoGroup() {
        using var app = new CodeEditorApp([new("alpha beta")], null, 4, false, false, false, 1, 1,
            Environment.CurrentDirectory, vim: true);
        var chrome = new fullscreen.Hosting.FullscreenChrome(app, fullscreen.Themes.ThemePalette.Default);
        using var backend = new VirtualTerminalBackend(TextWriter.Null, TextWriter.Null, new TerminalSize(100, 24));
        using var session = Terminal.Open(backend, new TerminalOptions { ImplicitStartInput = true }, force: true);
        await using var terminal = new TerminalApp(chrome, session.Instance, new TerminalAppOptions { HostKind = TerminalHostKind.Fullscreen });
        using var driver = new TerminalAppDriver(terminal);
        void Tick() { app.Tick(); driver.Tick(TimeSpan.FromMilliseconds(20)); }
        driver.Start();
        try {
            Tick(); Tick();
            var editor = app.Active.Editor;
            int version = editor.TextDocument.Version;
            driver.SendText("w"); Tick();
            Assert.AreEqual(version, editor.TextDocument.Version);
            Assert.AreEqual(6, editor.CaretIndex);
            Assert.IsFalse(app.Active.Vim!.CanUndo);
            driver.SendText("i"); Tick();
            driver.SendText("new "); Tick();
            app.Active.Vim.ApplyCompletionEdit(6, 3, "newer");
            driver.SendKey(TerminalKey.Escape); Tick();
            Assert.AreEqual("alpha newer beta", editor.Text);
            driver.SendText("u"); Tick();
            Assert.AreEqual("alpha beta", editor.Text);
            driver.SendKey('\u0012', TerminalModifiers.Ctrl); Tick();
            Assert.AreEqual("alpha newer beta", editor.Text);
        }
        finally { driver.Stop(); }
    }

    [TestMethod]
    public void ChoiceSearchNarrowsAndWidensWithoutLosingResults() {
        string[] paths = ["src/Editor.cs", "src/EditorTests.cs", "docs/Editor.md", "README.md"];
        var choices = new EditorChoiceList(paths);
        CollectionAssert.AreEqual(paths, choices.Matches.ToList());
        Assert.IsTrue(choices.Filter("editor"));
        Assert.HasCount(3, choices.Matches);
        Assert.IsTrue(choices.Filter("EDITORT"));
        CollectionAssert.AreEqual(new[] { "src/EditorTests.cs" }, choices.Matches.ToList());
        Assert.IsFalse(choices.Filter("EDITORT"));
        Assert.IsTrue(choices.Filter("editor"));
        Assert.HasCount(3, choices.Matches);
        Assert.IsTrue(choices.Filter("missing"));
        Assert.IsEmpty(choices.Matches);
        Assert.IsTrue(choices.Filter(""));
        CollectionAssert.AreEqual(paths, choices.Matches.ToList());
    }

    [TestMethod]
    public void UndoToBaselineRecalculatesModifiedState() {
        using var app = new CodeEditorApp([new("alpha")], Environment.CurrentDirectory);
        var buffer = app.Active;
        Assert.IsFalse(buffer.Modified);
        buffer.Vim!.ApplyCompletionEdit(0, 5, "beta");
        Assert.IsTrue(buffer.Modified);
        buffer.Vim.Undo();
        Assert.IsFalse(buffer.Modified);
        buffer.Vim.Redo();
        Assert.IsTrue(buffer.Modified);
    }

    [TestMethod]
    [DataRow("first\r\nsecond", "CRLF", "LF", "first\nsecond")]
    [DataRow("first\nsecond", "LF", "CRLF", "first\r\nsecond")]
    [DataRow("first", "LF", "CRLF", "first")]
    public void UndoAndRedoRestoreLineEndingSetting(string original, string originalFormat, string format, string converted) {
        using var app = new CodeEditorApp([new(original)], Environment.CurrentDirectory);
        var buffer = app.Active;
        app.ChangeLineEnding(format);
        Assert.AreEqual(converted, buffer.Editor.Text);
        Assert.AreEqual(format, buffer.LineEndingName);
        Assert.IsTrue(buffer.Modified);
        buffer.Vim!.Undo();
        Assert.AreEqual(original, buffer.Editor.Text);
        Assert.AreEqual(originalFormat, buffer.LineEndingName);
        Assert.IsFalse(buffer.Modified);
        buffer.Vim.Redo();
        Assert.AreEqual(converted, buffer.Editor.Text);
        Assert.AreEqual(format, buffer.LineEndingName);
        Assert.IsTrue(buffer.Modified);
    }

    [TestMethod]
    [DataRow("first\nsecond", 6)]
    [DataRow("first\r\nsecond", 7)]
    [DoNotParallelize]
    public async Task VimEscapeAtLineStartKeepsCaretOnThatLine(string text, int start) {
        using var app = new CodeEditorApp([new(text)], null, 4, false, false, false, 2, 1,
            Environment.CurrentDirectory, vim: true);
        var chrome = new fullscreen.Hosting.FullscreenChrome(app, fullscreen.Themes.ThemePalette.Default);
        await using var ui = new DesignerUxTests.UiSession(chrome, () => app.Tick());
        ui.Text("i", () => app.Active.Vim!.Mode == "INSERT");
        ui.Key(TerminalKey.Escape, () => app.Active.Vim!.Mode == "NORMAL");
        Assert.AreEqual(start, app.Active.Editor.CaretIndex);
        Assert.AreEqual(text, app.Active.Editor.Text);
        Assert.IsFalse(app.Active.Vim!.CanUndo);
    }
    [TestMethod]
    public async Task PowerShellCompletionUsesNativeReplacementRanges() {
        string directory = Directory.CreateTempSubdirectory("fullscreen-completion-").FullName;
        try {
            using var service = new PowerShellCompletionService();
            var commands = await service.CompleteAsync("Get-Chi", 7, directory, CancellationToken.None);
            Assert.IsNotNull(commands);
            Assert.AreEqual(0, commands.ReplacementIndex);
            Assert.AreEqual(7, commands.ReplacementLength);
            Assert.IsTrue(commands.CompletionMatches.Any(match => match.CompletionText == "Get-ChildItem"));
            const string input = "Get-Command -Na";
            var parameters = await service.CompleteAsync(input, input.Length, directory, CancellationToken.None);
            Assert.IsNotNull(parameters);
            Assert.IsTrue(parameters.CompletionMatches.Any(match => match.CompletionText == "-Name"), string.Join(", ", parameters.CompletionMatches.Select(match => match.CompletionText)));
            const string localFunction = "function Get-EditorLocal { param([ValidateSet('Production','Test')][string]$Environment) }\nGet-EditorLocal -En";
            var localParameters = await service.CompleteAsync(localFunction, localFunction.Length, directory, CancellationToken.None);
            Assert.IsNotNull(localParameters);
            var localParameter = localParameters.CompletionMatches.Single(match => match.CompletionText == "-Environment");
            Assert.AreEqual("Parameter", CodeEditorApp.CompletionKind(localParameter.ResultType));
            Assert.AreEqual("[string] Environment", CodeEditorApp.CompletionDetail(localParameter, 80));
            string localValue = localFunction.Replace("-En", "-Environment Pro", StringComparison.Ordinal);
            var localValues = await service.CompleteAsync(localValue, localValue.Length, directory, CancellationToken.None);
            Assert.IsNotNull(localValues);
            Assert.IsTrue(localValues.CompletionMatches.Any(match => match.CompletionText == "Production"));
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();
            await Assert.ThrowsAsync<OperationCanceledException>(async () => await service.CompleteAsync(input, input.Length, directory, cancelled.Token));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
    [TestMethod]
    public void VimModeProcessesNavigationAndEditingCommands() {
        var editor = CodeEditorFactory.Create("alpha beta");
        VisualSnapshotRenderer.Render(editor, 80, 24);
        editor.CaretIndex = 0;
        var bindings = new VimEditorBindings(editor, true);
        Assert.AreEqual("NORMAL", bindings.Mode);
        bindings.HandleText("w");
        Assert.AreEqual(6, editor.CaretIndex);
        bindings.HandleText("x");
        Assert.AreEqual("alpha eta", editor.Text);
        bindings.HandleText("u");
        Assert.AreEqual("alpha beta", editor.Text);
        bindings.HandleText("0iHello ");
        Assert.AreEqual("INSERT", bindings.Mode);
        Assert.AreEqual("Hello alpha beta", editor.Text);
    }

    [TestMethod]
    public async Task EditorCanSaveWithNewEncodingAndLineEndings() {
        string directory = Directory.CreateTempSubdirectory("fullscreen-editor-encoding-").FullName;
        try {
            string path = Path.Combine(directory, "example.txt");
            await File.WriteAllTextAsync(path, "first\r\nsecond");
            var document = await EditorDocument.OpenAsync(path, CancellationToken.None);
            Assert.AreEqual("CRLF", document.LineEndingName);
            var saved = await document.SaveAsync(document.Text, path, "UTF-16 LE", "\n", CancellationToken.None);
            Assert.AreEqual("UTF-16 LE", saved.EncodingName);
            Assert.AreEqual("LF", saved.LineEndingName);
            Assert.AreEqual("first\nsecond", saved.Text);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [TestMethod]
    public async Task EditorShowsAndFollowsSymbolicLinksWithoutReplacingOrRetargetingThem() {
        string directory = Directory.CreateTempSubdirectory("fullscreen-editor-links-").FullName;
        try {
            string path = Path.Combine(directory, "example.txt");
            string link = Path.Combine(directory, "link.txt");
            string target = Path.Combine(directory, "target.txt");
            await File.WriteAllTextAsync(path, "original");
            await File.WriteAllTextAsync(target, "original");
            var document = await EditorDocument.OpenAsync(path, CancellationToken.None);
            try {
                File.CreateSymbolicLink(link, "target.txt");
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException) {
                Assert.Inconclusive($"Cannot create a symbolic link: {exception.Message}");
            }
            var linked = await EditorDocument.OpenAsync(link, CancellationToken.None);
            Assert.AreEqual(link, linked.Path);
            Assert.AreEqual(target, linked.LinkTarget);
            using (var app = new CodeEditorApp([linked, document], directory)) {
                var chrome = new fullscreen.Hosting.FullscreenChrome(app, fullscreen.Themes.ThemePalette.Default);
                string status = VisualSnapshotRenderer.Render(chrome, 160, 30).ToMarkupLines()[29];
                Assert.Contains("Link →", status);
                Assert.Contains("target.txt", status);
                app.Switch(1);
                Assert.DoesNotContain("Link →", VisualSnapshotRenderer.Render(chrome, 160, 30).ToMarkupLines()[29]);
            }
            linked = await linked.SaveAsync("changed", link, CancellationToken.None);
            Assert.AreEqual("target.txt", new FileInfo(link).LinkTarget);
            Assert.AreEqual("changed", await File.ReadAllTextAsync(target));
            Assert.AreEqual("original", await File.ReadAllTextAsync(linked.RecoveryPath!));
            await File.WriteAllTextAsync(path, "changed");
            File.Delete(link);
            File.CreateSymbolicLink(link, path);
            await Assert.ThrowsAsync<IOException>(() => linked.SaveAsync("wrong file", link, CancellationToken.None));
            Assert.AreEqual("changed", await File.ReadAllTextAsync(path));
            File.Delete(path);
            await Assert.ThrowsAsync<IOException>(() => EditorDocument.OpenAsync(link, CancellationToken.None));
            File.Delete(link);
            File.CreateSymbolicLink(path, target);
            await Assert.ThrowsAsync<IOException>(() => document.SaveAsync("changed", path, CancellationToken.None));
            Assert.AreEqual("changed", await File.ReadAllTextAsync(target));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
    [TestMethod]
    [DataRow(80, 24)]
    [DataRow(120, 40)]
    public void EditorUsesRemainingSpaceBesideWorkspaceAndTabs(int columns, int rows) {
        using var app = new CodeEditorApp([new("first line", "script.ps1")], Environment.CurrentDirectory);
        var chrome = new fullscreen.Hosting.FullscreenChrome(app, fullscreen.Themes.ThemePalette.Default);
        string rendered = string.Join('\n', VisualSnapshotRenderer.Render(chrome, columns, rows).ToMarkupLines());
        Assert.AreEqual(29, app.Active.Editor.Bounds.X, $"normal bounds {app.Active.Editor.Bounds}");
        Assert.AreEqual(2, app.Active.Editor.Bounds.Y);
        Assert.AreEqual(columns - 29, app.Active.Editor.Bounds.Width);
        Assert.AreEqual(rows - 3, app.Active.Editor.Bounds.Height);
        Assert.Contains("WORKSPACE", rendered);
        Assert.Contains("script.ps1", rendered);
        Assert.Contains("«", rendered);
        Assert.DoesNotContain("Markdown preview", rendered);

        app.ToggleWorkspace();
        rendered = string.Join('\n', VisualSnapshotRenderer.Render(chrome, columns, rows).ToMarkupLines());
        Assert.AreEqual(3, app.Active.Editor.Bounds.X);
        Assert.AreEqual(columns - 3, app.Active.Editor.Bounds.Width);
        Assert.DoesNotContain("WORKSPACE", rendered);
        Assert.Contains("»", rendered);

        app.TogglePreview();
        rendered = string.Join('\n', VisualSnapshotRenderer.Render(chrome, columns, rows).ToMarkupLines());
        Assert.AreEqual(2, app.Active.Editor.Bounds.Y);
        Assert.AreEqual(rows - 3, app.Active.Editor.Bounds.Height);
        Assert.AreEqual(columns - 3, app.Active.Editor.Bounds.Width);
        Assert.DoesNotContain("Markdown preview", rendered);

        using var minimal = new CodeEditorApp([new("first line", "script.ps1")], Environment.CurrentDirectory);
        minimal.SetMinimal(true);
        var minimalChrome = new fullscreen.Hosting.FullscreenChrome(minimal, fullscreen.Themes.ThemePalette.Default);
        VisualSnapshotRenderer.Render(minimalChrome, columns, rows);
        Assert.AreEqual(0, minimal.Active.Editor.Bounds.X);
        Assert.AreEqual(0, minimal.Active.Editor.Bounds.Y);
        Assert.AreEqual(rows, minimal.Active.Editor.Bounds.Height);
    }

    [TestMethod]
    public void WorkspaceExpandsDirectoriesAndOpensUniqueFilesInTabs() {
        string directory = Directory.CreateTempSubdirectory("fullscreen-editor-").FullName;
        try {
            string childDirectory = Directory.CreateDirectory(Path.Combine(directory, "scripts")).FullName;
            string childPath = Path.Combine(childDirectory, "example.ps1");
            File.WriteAllText(childPath, "Get-Process");
            using var app = new CodeEditorApp([new("initial", Path.Combine(directory, "initial.ps1"))], directory);
            var chrome = new fullscreen.Hosting.FullscreenChrome(app, fullscreen.Themes.ThemePalette.Default);
            VisualSnapshotRenderer.Render(chrome, 100, 25);
            WaitForEditor(app, () => app.WorkspaceTree.Roots[0].Children.Any(node => node.Data is fullscreen.Files.FileEntry));
            var folder = app.WorkspaceTree.Roots[0].Children.Single(node => node.Data is fullscreen.Files.FileEntry { Name: "scripts" });
            Assert.IsFalse(folder.IsExpanded);
            Assert.IsFalse(folder.Children.Any(node => node.Data is fullscreen.Files.FileEntry));
            folder.IsExpanded = true;
            WaitForEditor(app, () => folder.Children.Any(node => node.Data is fullscreen.Files.FileEntry));
            var file = (fullscreen.Files.FileEntry)folder.Children[0].Data!;
            Assert.AreEqual(childPath, file.FullPath);

            app.OpenFile(file.FullPath);
            WaitForEditor(app, () => app.Buffers.Count == 2);
            Assert.AreEqual("Get-Process", app.Active.Editor.Text);
            Assert.AreEqual(2, app.Tabs.Tabs.Count);
            app.Switch(-1);
            Assert.AreEqual("initial", app.Active.Editor.Text);
            Assert.AreEqual("initial.ps1", ((TextBlock)app.Tabs.Tabs[0].Header).Text);
            app.Active.Editor.TextDocument.Replace(0, 0, "# ");
            app.Tick();
            Assert.AreEqual("● initial.ps1", ((TextBlock)app.Tabs.Tabs[0].Header).Text);
            app.Active.Editor.TextDocument.Replace(0, 2, "");
            app.Tick();
            Assert.IsFalse(app.Active.Modified);
            Assert.AreEqual("initial.ps1", ((TextBlock)app.Tabs.Tabs[0].Header).Text);
            app.OpenFile(file.FullPath);
            Assert.AreEqual(2, app.Buffers.Count);
            Assert.AreEqual(1, app.ActiveIndex);
            app.Tabs.TryCloseTab(1);
            app.Tick();
            Assert.AreEqual(1, app.Buffers.Count);
            Assert.AreEqual(1, app.Tabs.Tabs.Count);
            Assert.AreEqual("initial", app.Active.Editor.Text);
            app.Tabs.TryCloseTab(0);
            Assert.IsTrue(app.Tick());
            Assert.AreEqual(1, app.Buffers.Count);
            Assert.IsNull(app.Active.Document.Path);
            Assert.AreEqual("", app.Active.Editor.Text);
            app.OpenFile(file.FullPath);
            WaitForEditor(app, () => app.Active.Document.Path == childPath);
        }
        finally {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public void WorkspaceCollapsesInNarrowTerminalAndReturnsWhenWidened() {
        using var app = new CodeEditorApp([new("source")], Environment.CurrentDirectory);
        var chrome = new fullscreen.Hosting.FullscreenChrome(app, fullscreen.Themes.ThemePalette.Default);
        VisualSnapshotRenderer.Render(chrome, 60, 20);
        app.Tick();
        string narrow = string.Join('\n', VisualSnapshotRenderer.Render(chrome, 60, 20).ToMarkupLines());
        Assert.DoesNotContain("WORKSPACE", narrow);
        Assert.Contains("»", narrow);
        Assert.AreEqual(57, app.Active.Editor.Bounds.Width);
        VisualSnapshotRenderer.Render(chrome, 100, 25);
        app.Tick();
        string wide = string.Join('\n', VisualSnapshotRenderer.Render(chrome, 100, 25).ToMarkupLines());
        Assert.Contains("WORKSPACE", wide);
        Assert.AreEqual(29, app.Active.Editor.Bounds.X);
    }

    [TestMethod]
    public void CollapsedWorkspaceCanBeRestoredInNarrowTerminal() {
        using var app = new CodeEditorApp([new("source")], Environment.CurrentDirectory);
        var chrome = new fullscreen.Hosting.FullscreenChrome(app, fullscreen.Themes.ThemePalette.Default);
        VisualSnapshotRenderer.Render(chrome, 60, 20);
        app.Tick();
        app.ToggleWorkspace();
        string rendered = string.Join('\n', VisualSnapshotRenderer.Render(chrome, 60, 20).ToMarkupLines());
        Assert.Contains("WORKSPACE", rendered);
        Assert.AreEqual(21, app.Active.Editor.Bounds.X);
        app.ToggleWorkspace();
        rendered = string.Join('\n', VisualSnapshotRenderer.Render(chrome, 60, 20).ToMarkupLines());
        Assert.DoesNotContain("WORKSPACE", rendered);
        Assert.Contains("»", rendered);
    }

    private static void WaitForEditor(CodeEditorApp app, Func<bool> predicate) {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!predicate() && DateTime.UtcNow < deadline) {
            app.Tick();
            Thread.Sleep(10);
        }
        Assert.IsTrue(predicate());
    }

    [TestMethod]
    public void PreviewIsOnlyAvailableForMarkdownAndRestoredPerTab() {
        using var app = new CodeEditorApp([
            new("# Hello\n\n**world**", "README.md"),
            new("Get-Process", "example.ps1"),
            new("# Other Markdown", "notes.markdown")
        ], Environment.CurrentDirectory, column: 3);
        app.TogglePreview();
        var visible = string.Join('\n', VisualSnapshotRenderer.Render(app.Root, 90, 25).ToMarkupLines());
        Assert.Contains("Markdown preview", visible);
        Assert.ContainsSingle(app.Root.EnumerateVisualsDepthFirst().OfType<fullscreen.Media.MarkdownView>());
        app.Switch(1);
        app.TogglePreview();
        var code = string.Join('\n', VisualSnapshotRenderer.Render(app.Root, 90, 25).ToMarkupLines());
        Assert.DoesNotContain("Markdown preview", code);
        Assert.Contains("Get-Process", code);
        app.Switch(1);
        var other = string.Join('\n', VisualSnapshotRenderer.Render(app.Root, 90, 25).ToMarkupLines());
        Assert.DoesNotContain("Markdown preview", other);
        app.Switch(1);
        var restored = string.Join('\n', VisualSnapshotRenderer.Render(app.Root, 90, 25).ToMarkupLines());
        Assert.Contains("Markdown preview", restored);
        Assert.AreEqual(3, app.Active.Editor.Column);
        Assert.IsFalse(app.Active.Modified);
        app.TogglePreview();
        var hidden = string.Join('\n', VisualSnapshotRenderer.Render(app.Root, 90, 25).ToMarkupLines());
        Assert.DoesNotContain("Markdown preview", hidden);
    }

    [TestMethod]
    [DataRow(null, "markdown", true)]
    [DataRow("README.MD", null, true)]
    [DataRow("README.md", "plaintext", false)]
    [DataRow("main.cs", null, false)]
    public void PreviewFollowsTheEffectiveMarkdownLanguage(string? path, string? language, bool expected) {
        using var app = new CodeEditorApp([new("# Heading", path)], Environment.CurrentDirectory, language);
        app.TogglePreview();
        var rendered = string.Join('\n', VisualSnapshotRenderer.Render(app.Root, 100, 25).ToMarkupLines());
        Assert.AreEqual(expected, rendered.Contains("Markdown preview", StringComparison.Ordinal));
    }

    [TestMethod]
    [DataRow("profile.ps1", null, "powershell")]
    [DataRow("module.psm1", null, "powershell")]
    [DataRow("manifest.psd1", null, "powershell")]
    [DataRow("Main.CS", null, "csharp")]
    [DataRow("example.rs", null, ".rs")]
    [DataRow("settings.json", null, ".json")]
    [DataRow("Main.cs", "powershell", "powershell")]
    [DataRow("Main.cs", "plaintext", "plaintext")]
    [DataRow("README", null, null)]
    public void ResolvesFileLanguageAndExplicitOverrides(string path, string? language, string? expected) {
        Assert.AreEqual(expected, CodeEditorFactory.ResolveLanguage(path, language));
    }

    [TestMethod]
    public void SwitchingBufferLanguagePreservesTextAndCaret() {
        using var app = new CodeEditorApp([new("first\nsecond", "script.ps1")], Environment.CurrentDirectory, line: 2, column: 3);
        var buffer = app.Active;
        VisualSnapshotRenderer.Render(app.Root, 100, 25);
        Assert.AreEqual(2, buffer.Editor.Line);
        Assert.AreEqual(3, buffer.Editor.Column);

        buffer.Language = "csharp";
        buffer.RefreshHighlighting();
        Assert.AreEqual("csharp", buffer.EffectiveLanguage);

        buffer.Language = "plaintext";
        buffer.RefreshHighlighting();
        Assert.AreEqual("plaintext", buffer.EffectiveLanguage);

        buffer.Language = null;
        buffer.RefreshHighlighting();
        Assert.AreEqual("powershell", buffer.EffectiveLanguage);
        Assert.AreEqual("first\nsecond", buffer.Editor.Text);
        Assert.AreEqual(2, buffer.Editor.Line);
        Assert.AreEqual(3, buffer.Editor.Column);
        Assert.IsFalse(buffer.Modified);
    }
}
