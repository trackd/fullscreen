import assert from 'node:assert/strict';
import { verifyCodeEditorLanguages } from './code-editor.mjs';
import { appendFile, readFile, writeFile } from 'node:fs/promises';
import { setTimeout as delay } from 'node:timers/promises';
import { fileURLToPath } from 'node:url';
import test from 'node:test';
import { spawn } from 'node-pty';
import { chromium } from 'playwright-core';

test('installed VSIX edits and saves a layout that Show-TuiDesigner reopens', { timeout: 90000 }, async t => {
    const { DESIGNER_VSCODE_CDP: endpoint, DESIGNER_VSCODE_LAYOUT: layout, DESIGNER_MODULE: modulePath } = process.env;
    assert.ok(endpoint && layout && modulePath, 'Start this test with Run-ExtensionTest.ps1.');
    const browser = await chromium.connectOverCDP(endpoint);
    t.after(() => browser.close());
    const page = await waitFor(
        () => browser.contexts().flatMap(context => context.pages()).find(item => item.url().includes('workbench')),
        'The isolated VS Code workbench should be open.',
        20000
    );
    page.setDefaultTimeout(15000);
    const tab = page.locator('.tab.active').filter({ hasText: 'contact.tui.json' });
    await tab.waitFor();

    const original = JSON.parse(await readFile(layout, 'utf8'));

    const editor = await waitFor(async () => {
        for (const frame of page.frames()) {
            if (await frame.locator('.terminal-frame').count()) return frame;
        }
    }, 'The installed VSIX should load the WASM editor.', 20000);
    const logo = editor.locator('.brand-logo');
    assert.ok(await logo.evaluate(async element => {
        const url = getComputedStyle(element).backgroundImage.match(/^url\("(.+)"\)$/)?.[1];
        if (!url) return false;
        const image = new Image();
        image.src = url;
        await image.decode();
        return image.naturalWidth > 0;
    }), 'The designer header should load the packaged logo.');
    await page.waitForFunction(() => {
        const editorTab = [...document.querySelectorAll('.tab.active')]
            .find(element => element.textContent.includes('contact.tui.json'));
        return editorTab && [editorTab, ...editorTab.querySelectorAll('*')].some(element =>
            [null, '::before', '::after'].some(pseudo => {
                const style = getComputedStyle(element, pseudo);
                return style.backgroundImage.includes('designer-logo.png') || style.content.includes('designer-logo.png');
            }));
    });
    const title = editor.getByLabel('App title', { exact: true });
    const waitForTitle = expected => editor.waitForFunction(
        title => [...document.querySelectorAll('label')].some(label => label.textContent.trim() === 'App title' && label.control?.value === title),
        expected
    );
    await waitForTitle(original.Title);
    await tab.click();
    await page.keyboard.press('F1');
    const commandInput = page.locator('.quick-input-widget input:focus');
    await commandInput.fill('>fullscreen Designer');
    await page.getByRole('option', { name: /New TUI Layout/ }).waitFor();
    await page.getByRole('option', { name: /Open TUI Layout/ }).waitFor();
    await page.keyboard.press('Escape');
    assert.equal(await page.locator('.tab.active.dirty').count(), 0, 'Opening a layout must not mark it as modified.');

    const panels = editor.locator('.workspace-menu summary');
    await panels.click();
    const focusPreview = editor.getByRole('button', { name: 'Focus preview' });
    await focusPreview.click();
    await editor.locator('#workspace-controls').waitFor({ state: 'hidden' });
    await editor.locator('#workspace-properties').waitFor({ state: 'hidden' });
    await focusPreview.click();
    await editor.locator('#workspace-controls').waitFor();
    await editor.locator('#workspace-properties').waitFor();
    assert.equal(await page.locator('.tab.active.dirty').count(), 0, 'Workspace preferences should stay out of the layout file.');

    await focusPreview.press('Escape');
    const controlsPanel = editor.locator('[data-workspace-panel="palette"] > summary');
    await controlsPanel.click();
    await editor.getByRole('searchbox', { name: 'Search controls' }).waitFor({ state: 'hidden' });
    await editor.getByRole('searchbox', { name: 'Search layers' }).waitFor();
    await controlsPanel.click();
    await editor.getByRole('searchbox', { name: 'Search controls' }).waitFor();
    const leftDock = editor.locator('[data-workspace-dock="controls"]');
    const rightDock = editor.locator('[data-workspace-dock="properties"]');
    await leftDock.click();
    await rightDock.click();
    await editor.locator('#controls-dock-content').waitFor({ state: 'hidden' });
    await editor.locator('#properties-dock-content').waitFor({ state: 'hidden' });
    await leftDock.click();
    await rightDock.click();
    await editor.locator('#controls-dock-content').waitFor();
    await editor.locator('#properties-dock-content').waitFor();
    const previewSize = editor.locator('.preview-size');
    await previewSize.getByLabel('Columns').fill('132');
    await previewSize.getByLabel('Columns').press('Tab');
    await previewSize.getByLabel('Rows').fill('52');
    await previewSize.getByLabel('Rows').press('Tab');
    await editor.waitForFunction(() => {
        const frame = document.querySelector('.terminal-frame');
        return frame?.clientWidth === 1320 && frame.clientHeight === 1040;
    });
    assert.equal(await page.locator('.tab.active.dirty').count(), 0, 'Preview sizing should stay out of the layout file.');

    const editedTitle = 'Saved from VS Code';
    await title.fill(editedTitle);
    await title.press('Tab');
    await tab.and(page.locator('.dirty')).waitFor();
    assert.deepEqual(JSON.parse(await readFile(layout, 'utf8')), original, 'The disk file should change only on save.');
    await editor.getByRole('button', { name: 'Undo', exact: true }).click();
    await waitForTitle(original.Title);
    await editor.getByRole('button', { name: 'Redo', exact: true }).click();
    await waitForTitle(editedTitle);
    await editor.getByRole('button', { name: 'Templates', exact: true }).click();
    const library = editor.getByRole('dialog', { name: 'Templates' });
    assert.equal(await library.getByRole('button', { name: /^Project workspace/ }).count(), 0);
    const description = library.getByText('A compact tour of forms, tables, sliders, and native controls', { exact: true });
    assert.ok(await description.evaluate(element => {
        const card = element.closest('.template-card');
        const previousWidth = card.style.width;
        card.style.width = '180px';
        try {
            const range = document.createRange();
            range.selectNodeContents(element);
            return range.getClientRects().length > 1;
        } finally {
            card.style.width = previousWidth;
        }
    }), 'The VS Code template description should wrap.');
    await library.getByRole('searchbox').fill('Studio mixer');
    await library.getByRole('button', { name: /Studio mixer/ }).click();
    await waitForTitle('Studio mixer');
    await editor.getByRole('button', { name: 'Undo', exact: true }).click();
    await waitForTitle(editedTitle);

    await page.keyboard.press('Control+s');
    await waitFor(() => hasSavedTitle(layout, editedTitle), 'Ctrl+S should save the designer change.');
    await page.locator('.tab.active.dirty').waitFor({ state: 'hidden' });

    const saved = JSON.parse(await readFile(layout, 'utf8'));
    assert.deepEqual(saved.Root.Children.map(child => child.Id), original.Root.Children.map(child => child.Id));

    await editor.evaluate(() => fullscreenEditor.update('é'.repeat(524287) + '\nx'));
    const conflict = editor.getByRole('region', { name: 'VS Code layout conflict' });
    await conflict.getByText(/exceeds the VS Code designer limit of 1 MiB in UTF-8/).waitFor();
    assert.equal(await title.inputValue(), editedTitle);
    assert.ok(await editor.getByRole('button', { name: 'Try a practice layout' }).isDisabled());
    await page.keyboard.press('Control+Shift+e');
    await page.getByRole('treeitem', { name: /recovery-check\.txt/ }).click();
    await page.getByRole('tab', { name: /recovery-check\.txt/, selected: true }).waitFor();
    await page.getByRole('tab', { name: /contact\.tui\.json/ }).click();
    await conflict.waitFor();
    await conflict.getByRole('button', { name: 'Reload file layout' }).click();
    await conflict.waitFor({ state: 'hidden' });
    assert.equal(await title.inputValue(), editedTitle);
    for (const name of ['Templates', 'Import layout']) {
        await editor.getByRole('button', { name, exact: true }).click();
        const dialog = editor.getByRole('dialog', { name });
        await dialog.waitFor();
        await writeFile(layout, '{');
        const invalid = editor.getByRole('alert').filter({ hasText: /Fix the layout in VS Code/ });
        await invalid.waitFor();
        assert.notEqual(await editor.locator('header').getAttribute('inert'), null);
        await dialog.waitFor({ state: 'hidden' });
        await writeFile(layout, JSON.stringify(saved));
        await invalid.waitFor({ state: 'hidden' });
        await waitForTitle(editedTitle);
    }
    await reopenInTerminal(layout, modulePath, editedTitle);

    await editor.getByRole('button', { name: 'Open PowerShell preview' }).click();
    const previewTab = page.getByRole('tab', { name: /contact\.generated\.ps1/ });
    await previewTab.waitFor();
    assert.equal(await page.locator('.editor-group-container').count() >= 2, true);

    await title.fill('Live scaffold refresh');
    await title.press('Tab');
    await previewTab.click();
    await page.locator('.statusbar').getByText('PowerShell', { exact: true }).waitFor();
    const previewGroup = page.locator('.editor-group-container').filter({ has: previewTab });
    await previewGroup.locator('.view-lines:visible').click();
    await page.keyboard.press('Control+f');
    const search = previewGroup.locator('.find-widget').locator('input:visible, textarea:visible').first();
    await search.fill('Live scaffold refresh');
    await previewGroup.locator('.find-widget:visible .matchesCount').filter({ hasText: /[1-9] of [1-9]/ }).waitFor({ state: 'attached' });
    await page.keyboard.press('Escape');

    await previewTab.click();
    await page.keyboard.press('Control+w');
    await previewTab.waitFor({ state: 'detached' });
    await title.fill('Reopened scaffold');
    await title.press('Tab');
    await editor.getByRole('button', { name: 'Open PowerShell preview' }).click();
    await previewTab.waitFor();
    await previewTab.click();
    await previewGroup.locator('.view-lines:visible').click();
    await page.keyboard.press('Control+f');
    await search.fill('Reopened scaffold');
    await previewGroup.locator('.find-widget:visible .matchesCount').filter({ hasText: /[1-9] of [1-9]/ }).waitFor({ state: 'attached' });
    await page.keyboard.press('Escape');

    await editor.getByRole('button', { name: 'Open companion script' }).click();
    const companion = layout.replace(/\.tui\.json$/i, '.ps1');
    await page.getByRole('tab', { name: /^contact\.ps1/, selected: true }).waitFor();
    const scaffold = await readFile(companion, 'utf8');
    assert.match(scaffold, /Import-TuiDefinition -LiteralPath \(Join-Path \$PSScriptRoot 'contact\.tui\.json'\)/);
    const customHandler = '\n# Handwritten handler code\n';
    await appendFile(companion, customHandler);
    await previewTab.click();
    await editor.getByRole('button', { name: 'Open companion script' }).click();
    await page.getByRole('tab', { name: /^contact\.ps1/, selected: true }).waitFor();
    assert.equal(await readFile(companion, 'utf8'), scaffold + customHandler);
    await editor.locator('.layer[data-layer-id="send"]').click();
    await editor.getByText('PowerShell handler', { exact: true }).click();
    await editor.getByLabel('Event', { exact: true }).selectOption('Click');
    await editor.getByRole('button', { name: 'Go to handler' }).click();
    await page.getByRole('tab', { name: /^contact\.ps1/, selected: true }).waitFor();
    assert.equal(await readFile(companion, 'utf8'), scaffold + customHandler);

    await editor.getByLabel('XenoAtom native only').check();
    assert.equal(await editor.locator('[data-control="FTable"]').count(), 0);
    assert.equal(await editor.locator('[data-control="TextBlock"]').count(), 1);
    assert.ok(await editor.getByRole('button', { name: 'Open C# in Editor' }).isDisabled(),
        'A mixed layout cannot export native C#.');
    await editor.getByRole('button', { name: 'Blank layout' }).click();
    const paletteSearch = editor.getByRole('searchbox', { name: 'Search controls' });
    await paletteSearch.fill('TextArea');
    await editor.locator('[data-control="TextArea"]').click();
    await paletteSearch.fill('CheckBox');
    await editor.locator('[data-control="CheckBox"]').click();
    const csharpSource = editor.getByRole('textbox', { name: 'C# source' });
    const source = await csharpSource.inputValue();
    const pinnedVersion = async project => {
        const manifest = await readFile(new URL(project, import.meta.url), 'utf8');
        return manifest.match(/<PackageReference Include="XenoAtom\.Terminal\.UI" Version="([^"]+)"/)?.[1];
    };
    const [designerVersion, moduleVersion] = await Promise.all([
        pinnedVersion('../../src/fullscreen.Designer.Web/fullscreen.Designer.Web.csproj'),
        pinnedVersion('../../src/fullscreen/fullscreen.csproj')
    ]);
    assert.ok(designerVersion, 'The Designer should pin XenoAtom.Terminal.UI.');
    assert.equal(designerVersion, moduleVersion, 'The Designer and module should use the same XenoAtom.Terminal.UI version.');
    const exportedVersion = source.match(/^#:property TargetFramework=net10\.0\r?\n#:package XenoAtom\.Terminal\.UI@([^\r\n]+)/)?.[1];
    assert.equal(exportedVersion, designerVersion, 'Generated C# should use the Designer version of XenoAtom.Terminal.UI.');
    assert.match(source, /new TextArea\([^\r\n]*\)\s*\{\s*MinHeight = 4,\s*MaxHeight = 4,\s*AcceptTab = false,/);
    assert.match(source, /new CheckBox\(/);

    await editor.getByRole('button', { name: 'Layout JSON', exact: true }).click();
    const nativeLayout = JSON.parse(await editor.getByRole('textbox', { name: 'Layout JSON' }).inputValue());
    const [textArea, checkBox] = nativeLayout.Root.Children;
    assert.ok(!textArea.Bind && !checkBox.Bind, 'Native palette controls should not acquire fullscreen bindings.');
    const replaceNativeLayout = async () => {
        await editor.getByRole('button', { name: 'Edit layout JSON' }).click();
        const dialog = editor.getByRole('dialog', { name: 'Edit layout JSON' });
        await dialog.getByRole('textbox').fill(JSON.stringify(nativeLayout));
        await dialog.getByRole('button', { name: 'Replace layout' }).click();
        await dialog.waitFor({ state: 'hidden' });
    };
    textArea.Options = { IsEnabled: false };
    nativeLayout.Root.Children.push(
        { Id: 'exit', Type: 'Button', Text: 'Exit', Close: true },
        { Id: 'projectTree', Type: 'TreeView', Bind: 'project' }
    );
    nativeLayout.State.project = [{ Text: 'Project', Children: [{ Text: 'README.md' }] }];
    await replaceNativeLayout();
    await editor.getByRole('button', { name: 'C#', exact: true }).click();
    const treeSource = await csharpSource.inputValue();
    assert.match(treeSource, /new TreeView\s*\{/);
    assert.match(treeSource, /new TreeNode\(new TextBlock\("README\.md"\)\)/);
    assert.match(treeSource, /new Button\("Exit \(Ctrl\+Q\)"\)/);
    assert.match(treeSource, /\.Click\(\(\) => control\d+\.App\?\.Stop\(\)\)/);
    nativeLayout.Root.Children.push({ Id: 'heading', Type: 'TextBlock', Text: 'Layout heading', Options: { Text: 'Native override' } });
    await replaceNativeLayout();
    const updatedSource = await csharpSource.inputValue();
    assert.match(updatedSource, /var control1 = new TextArea\([^\r\n]*\)\s*\{[^}]*IsEnabled = true,/);
    assert.doesNotMatch(updatedSource, /IsEnabled = false/);
    assert.match(updatedSource, /new TextBlock\("Layout heading"\)/);
    assert.doesNotMatch(updatedSource, /Native override/);
    const terminalTheme = editor.getByLabel('Terminal theme');
    await terminalTheme.selectOption('Light 2026');
    assert.match(await csharpSource.inputValue(), /Background = Color\.RgbA\(255, 255, 255, 255\)/);
    await terminalTheme.selectOption('Default');
    const layoutWidth = editor.getByLabel('Width', { exact: true });
    await layoutWidth.fill('0');
    await layoutWidth.press('Tab');
    assert.equal(await csharpSource.inputValue(), '', 'Invalid layouts must clear selectable C#.');
    await editor.getByRole('button', { name: 'Undo', exact: true }).click();
    assert.equal(await csharpSource.inputValue(), updatedSource);

    Object.assign(nativeLayout.State, { enabled: 1, count: 42, destination: 'https://example.com/docs', choice: 'A' });
    nativeLayout.Root.Children.push(
        { Id: 'checked', Type: 'CheckBox', Text: 'Enabled', Bind: 'enabled' },
        { Id: 'radio', Type: 'RadioButton', Text: 'Radio', Bind: 'enabled' },
        { Id: 'count', Type: 'TextBlock', Bind: 'count' },
        { Id: 'docs', Type: 'Link', Text: 'Docs', Bind: 'destination' },
        { Id: 'defaultChoice', Type: 'Select', Text: 'B', Items: ['A', 'B'] },
        { Id: 'explicitChoice', Type: 'Select', Bind: 'choice', Items: ['A', 'B'], Options: { SelectedIndex: 1 } }
    );
    await replaceNativeLayout();
    const boundSource = await csharpSource.inputValue();
    assert.match(boundSource, /new CheckBox\("Enabled", true\)/);
    assert.match(boundSource, /new RadioButton\("Radio", isChecked: true\)/);
    assert.match(boundSource, /new TextBlock\("42"\)/);
    assert.match(boundSource, /new Link\s*\{\s*Text = "Docs",\s*Uri = "https:\/\/example\.com\/docs",/);
    const selects = [...boundSource.matchAll(/var (control\d+) = new Select<global::System\.String>/g)].map(match => match[1]);
    assert.equal(selects.length, 2);
    for (const control of selects) {
        const itemsAt = boundSource.indexOf(control + '.Items.Add("B");');
        assert.ok(itemsAt >= 0);
        assert.ok(boundSource.indexOf(control + '.SelectedIndex = 1;') > itemsAt);
    }

    const nativeExamples = [
        ['Project workspace', /new TreeView\s*\{/, 'Program.cs'],
        ['Release desk', /new DataGridControl\s*\{/, 'Confirm migration backup'],
        ['Relay dashboard', /new LineChart\s*\{/, 'Relay acquired'],
        ['Studio routing', /new Slider</, 'Headphone monitor'],
        ['Incident runbook', /new SearchReplacePopup\(/, 'Response guide'],
        ['Service cards', /new Accordion\(/, 'Service 1']
    ];
    for (const [name, control, previewText] of nativeExamples) {
        await editor.getByRole('button', { name: 'Templates', exact: true }).click();
        const library = editor.getByRole('dialog', { name: 'Templates' });
        assert.equal(await library.locator('.template-card').count(), nativeExamples.length);
        assert.equal(await library.locator('.template-source').count(), 0);
        await library.getByRole('searchbox').fill('XenoAtom');
        await library.getByRole('button', { name: new RegExp('^' + name) }).click();
        assert.ok(await editor.getByLabel('XenoAtom native only').isChecked());
        assert.match(await csharpSource.inputValue(), control);
        await editor.locator('.terminal-frame-text').filter({ hasText: previewText }).waitFor({ state: 'attached' });
    }
    await editor.getByRole('button', { name: 'Templates', exact: true }).click();
    const nativeLibrary = editor.getByRole('dialog', { name: 'Templates' });
    assert.equal(await nativeLibrary.getByRole('button', { name: /^Contact form/ }).count(), 0);
    await nativeLibrary.getByRole('button', { name: 'Cancel', exact: true }).click();
    await editor.getByRole('button', { name: 'Open C# in Editor' }).click();
    await page.locator('.view-lines:visible').getByText(/XenoAtom\.Terminal\.UI@/).first().waitFor();
    await page.keyboard.press('Control+w');
    await tab.waitFor();
    await verifyCodeEditorLanguages(editor);
    await tab.and(page.locator('.dirty')).waitFor();
    await tab.click();
    await page.keyboard.press('Control+s');
    await waitFor(async () => JSON.parse(await readFile(layout, 'utf8')).Root.Language === 'json',
        'Saving the designer document should persist the CodeEditor language.');
});

async function hasSavedTitle(layout, expected) {
    const text = await readFile(layout, 'utf8');
    try {
        return JSON.parse(text).Title === expected;
    } catch (error) {
        if (!(error instanceof SyntaxError)) throw error;
        return false;
    }
}

async function waitFor(probe, message, milliseconds = 10000) {
    const deadline = Date.now() + milliseconds;
    do {
        const result = await probe();
        if (result) return result;
        await delay(100);
    } while (Date.now() < deadline);
    assert.fail(message);
}

async function reopenInTerminal(layout, modulePath, expected) {
    const script = fileURLToPath(new URL('./Reopen-Layout.ps1', import.meta.url));
    const term = spawn('pwsh.exe', ['-NoProfile', '-File', script, '-ModulePath', modulePath,
        '-LayoutPath', layout, '-ExpectedTitle', expected], {
        name: 'xterm-256color', cols: 120, rows: 40, env: process.env
    });
    let output = '';
    let opened = false;
    let closeTimer;
    const deadline = setTimeout(() => term.kill(), 20000);
    term.onData(data => {
        output += data;
        if (!opened && output.includes('PROPERTIES')) {
            opened = true;
            closeTimer = setTimeout(() => term.write('\x1b[21~'), 400);
        }
    });
    const result = await new Promise(resolve => term.onExit(resolve));
    clearTimeout(deadline);
    clearTimeout(closeTimer);
    assert.equal(result.exitCode, 0, output.slice(-1500));
    assert.ok(opened && output.includes('DESIGNER_ROUNDTRIP_OK'), output.slice(-1500));
}
