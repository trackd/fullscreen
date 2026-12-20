import assert from 'node:assert/strict';
import { resolve } from 'node:path';
import test from 'node:test';
import { openBrowser, readFramePixels, repo, serve } from './browser.mjs';

test('every palette control changes the native preview when added', { timeout: 180000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0-netwasm/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    await page.goto(origin);

    const search = page.getByRole('searchbox', { name: 'Search controls' });
    await search.waitFor();
    const types = await page.locator('[data-control]').evaluateAll(controls => controls.map(control => control.dataset.control));
    assert.ok(types.length > 0);

    const frame = page.locator('.terminal-frame');
    const issues = [];
    for (const type of types) {
        await page.getByRole('button', { name: 'Blank layout', exact: true }).click();
        await frame.waitFor();
        if (type === 'SearchReplacePopup') {
            await search.fill('LogControl');
            await page.locator('[data-control="LogControl"]').click();
            await page.getByRole('button', { name: 'root VStack', exact: true }).click();
        }

        const before = await readFramePixels(frame);
        await search.fill(type);
        await page.locator(`[data-control="${type}"]`).click();

        const error = page.locator('.terminal-body [role=status]');
        if (await page.locator('.selected-control code').textContent() !== type.toLowerCase() + '1') {
            issues.push(`${type}: could not add control`);
        } else if (await error.count()) {
            issues.push(`${type}: ${await error.textContent()}`);
        } else if (await readFramePixels(frame) === before) {
            issues.push(`${type}: preview did not change`);
        }
    }

    assert.deepEqual(issues, [], `Checked ${types.length} controls`);
});
