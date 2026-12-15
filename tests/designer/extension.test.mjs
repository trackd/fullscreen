import assert from 'node:assert/strict';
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
    const title = editor.getByLabel('App title', { exact: true });
    const waitForTitle = expected => editor.waitForFunction(
        title => [...document.querySelectorAll('label')].some(label => label.textContent.trim() === 'App title' && label.control?.value === title),
        expected
    );
    await waitForTitle(original.Title);
    assert.equal(await page.locator('.tab.active.dirty').count(), 0, 'Opening a layout must not mark it as modified.');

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
    await page.locator('.tab.active.dirty').waitFor();
    assert.deepEqual(JSON.parse(await readFile(layout, 'utf8')), original, 'The disk file should change only on save.');
    await editor.getByRole('button', { name: 'Undo', exact: true }).click();
    await waitForTitle(original.Title);
    await editor.getByRole('button', { name: 'Redo', exact: true }).click();
    await waitForTitle(editedTitle);
    await editor.getByRole('button', { name: 'Templates', exact: true }).click();
    const library = editor.getByRole('dialog', { name: 'Templates' });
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
    await editor.locator('[data-control="CheckBox"]').dragTo(editor.locator('.layers .layer').first(),
        { targetPosition: { x: 25, y: 16 } });
    const csharpSource = editor.getByRole('textbox', { name: 'C# source' });
    const source = await csharpSource.inputValue();
    assert.match(source, /^#:property TargetFramework=net10.0\r?\n#:package XenoAtom\.Terminal\.UI@/);
    assert.match(source, /new TextArea\(.+\.MinHeight = 4;.+\.MaxHeight = 4;.+\.AcceptTab = false;/s);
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
    nativeLayout.Root.Children.push({ Id: 'exit', Type: 'Button', Text: 'Exit', Close: true });
    await replaceNativeLayout();
    await editor.getByRole('button', { name: 'C#', exact: true }).click();
    await editor.getByText("Clear Close on 'exit' and wire the exit action in C#.").waitFor();
    nativeLayout.Root.Children.pop();
    nativeLayout.Root.Children.push({ Id: 'heading', Type: 'TextBlock', Text: 'Layout heading', Options: { Text: 'Native override' } });
    await replaceNativeLayout();
    const updatedSource = await csharpSource.inputValue();
    assert.match(updatedSource, /control1\.IsEnabled = false;\s+control1\.IsEnabled = true;/);
    assert.match(updatedSource, /new TextBlock\("Layout heading"\)/);
    assert.doesNotMatch(updatedSource, /Native override/);
    const layoutWidth = editor.getByLabel('Width', { exact: true });
    await layoutWidth.fill('0');
    await layoutWidth.press('Tab');
    assert.equal(await csharpSource.inputValue(), '', 'Invalid layouts must clear selectable C#.');
    await editor.getByRole('button', { name: 'Undo', exact: true }).click();
    assert.equal(await csharpSource.inputValue(), updatedSource);
    await editor.getByRole('button', { name: 'Open C# in Editor' }).click();
    await page.locator('.view-lines:visible').getByText(/XenoAtom\.Terminal\.UI@/).first().waitFor();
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
