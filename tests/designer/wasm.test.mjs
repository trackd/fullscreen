import assert from 'node:assert/strict';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import test from 'node:test';
import { normalizeLines, openBrowser, readFrame, repo, serve } from './browser.mjs';

test('standalone WASM imports a layout, renders native input, and copies highlighted PowerShell', { timeout: 60000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    const errors = [];
    const responses = [];
    page.on('pageerror', error => errors.push(error.message));
    page.on('response', response => responses.push(response.url()));
    await page.goto(origin);
    await page.getByRole('button', { name: 'Import layout', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: 'Import layout' });
    await dialog.locator('input[type=file]').setInputFiles(fileURLToPath(new URL('./contact.tui.json', import.meta.url)));
    await page.waitForFunction(() => document.querySelector('[aria-label="Paste layout or script"]')?.value.includes('Contact contract'));
    await dialog.getByRole('button', { name: 'Replace layout' }).click();
    await dialog.waitFor({ state: 'hidden' });

    const frame = page.locator('.terminal-frame');
    await frame.waitFor();
    assert.match(await readFrame(frame), /Contact contract/);
    await page.locator('.preview-size').getByLabel('Rows').selectOption('32');
    assert.match(await readFrame(frame), /viewBox="0 0 540 576"/);
    await page.getByLabel('Interact').check();
    await frame.focus();
    await page.keyboard.type('Preview only');
    assert.match(await readFrame(frame), /Preview only/);
    await page.keyboard.press('Escape');

    const code = page.getByRole('region', { name: 'Generated PowerShell' }).locator('code');
    const shown = normalizeLines(await code.textContent());
    assert.match(shown, /Invoke-Tui/);
    assert.doesNotMatch(shown, /Preview only/);
    assert.equal(await code.locator('.ps-string').filter({ hasText: 'Contact contract' }).count(), 2);
    await page.getByRole('button', { name: 'Copy PowerShell' }).click();
    assert.equal(normalizeLines(await page.evaluate(() => navigator.clipboard.readText())), shown);
    assert.ok(responses.some(url => /dotnet\.native\..*\.wasm$/.test(url)), 'The standalone page must load the .NET WASM runtime.');
    assert.ok(!responses.some(url => /System\.Management\.Automation/i.test(url)));
    assert.deepEqual(errors, []);
});
