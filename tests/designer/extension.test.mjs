import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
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
    await page.locator('.tab.active').filter({ hasText: 'contact.tui.json' }).waitFor();
    const original = JSON.parse(await readFile(layout, 'utf8'));

    await page.keyboard.press('Escape');
    await page.keyboard.press('Control+Shift+p');
    await page.locator('.quick-input-widget input:visible').fill('>Reopen Editor With');
    await page.getByText('View: Reopen Editor With...', { exact: true }).click();
    await page.getByText('Fullscreen Designer', { exact: true }).last().click();

    const editor = await waitFor(async () => {
        for (const frame of page.frames()) {
            if (await frame.locator('.terminal-frame').count()) return frame;
        }
    }, 'The installed VSIX should load the WASM editor.', 20000);
    const title = editor.getByLabel('App title', { exact: true });
    assert.equal(await title.inputValue(), original.Title);
    assert.equal(await page.locator('.tab.active.dirty').count(), 0, 'Opening a layout must not mark it as modified.');

    const editedTitle = 'Saved from VS Code';
    await title.fill(editedTitle);
    await title.press('Tab');
    await page.locator('.tab.active.dirty').waitFor();
    assert.deepEqual(JSON.parse(await readFile(layout, 'utf8')), original, 'The disk file should change only on save.');
    await page.keyboard.press('Control+s');
    await waitFor(async () => JSON.parse(await readFile(layout, 'utf8')).Title === editedTitle, 'Ctrl+S should save the designer change.');
    await page.locator('.tab.active.dirty').waitFor({ state: 'hidden' });

    const saved = JSON.parse(await readFile(layout, 'utf8'));
    assert.deepEqual(saved.Root.Children.map(child => child.Id), original.Root.Children.map(child => child.Id));
    await reopenInTerminal(layout, modulePath, editedTitle);
});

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
