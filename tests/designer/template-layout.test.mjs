import assert from 'node:assert/strict';
import { resolve } from 'node:path';
import test from 'node:test';
import { openBrowser, readFrame, repo, serve } from './browser.mjs';

test('templates keep table borders clear of records and support nested navigation in Design mode', { timeout: 60000 }, async t => {
    const root = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0-netwasm/publish/wwwroot');
    const origin = await serve(t, root);
    const page = await openBrowser(t, origin);
    await page.goto(origin);
    const frame = page.locator('.terminal-frame');
    const transcript = frame.locator('.terminal-frame-text');

    async function load(name) {
        await page.getByRole('button', { name: 'Templates', exact: true }).click();
        await page.getByRole('dialog', { name: 'Templates' }).getByRole('button', { name }).click();
    }

    async function clickText(text) {
        const lines = (await readFrame(frame)).split('\n');
        const row = lines.findIndex(line => line.includes(text));
        assert.ok(row >= 0, 'Preview should contain ' + text);
        const column = lines[row].indexOf(text);
        await frame.click({ position: { x: column * 10 + 5, y: row * 20 + 10 } });
    }

    async function checkTableEnd(record) {
        await transcript.filter({ hasText: record }).waitFor({ state: 'attached' });
        const lines = (await readFrame(frame)).split('\n');
        const row = lines.findIndex(line => line.includes(record));
        const column = lines[row].indexOf(record);
        assert.ok(lines[row + 1]?.slice(0, column).match(/[└╰╚]/), 'Expected a bottom border directly below ' + record);
    }

    await load(/^File workspace/);
    await checkTableEnd('README.md');
    await page.getByText('Terminal sizes and layout rules', { exact: true }).click();
    await page.getByRole('button', { name: /Compact/ }).click();
    const outline = frame.locator('.terminal-selection-size');
    await page.locator('.layer').filter({ hasText: 'sourceCell' }).click();
    const fixedWidth = (await outline.textContent()).trim().split(' ')[0];
    await page.locator('.layer').filter({ hasText: 'destinationCell' }).click();
    const narrow = Number((await outline.textContent()).trim().split(' ')[0]);
    await page.getByRole('button', { name: /Wide/ }).click();
    assert.ok(Number((await outline.textContent()).trim().split(' ')[0]) > narrow);
    await page.locator('.layer').filter({ hasText: 'sourceCell' }).click();
    assert.equal((await outline.textContent()).trim().split(' ')[0], fixedWidth);
    assert.equal(fixedWidth, '30');
    await page.getByRole('navigation', { name: 'Control ancestors' }).getByRole('button', { name: 'filePanes' }).click();
    await page.getByLabel('Layout guides').check();
    assert.equal(await frame.locator('.terminal-guide').count(), 2);

    await load(/^System snapshot/);
    await checkTableEnd('gateway');
    await load(/^Object inventory/);
    await checkTableEnd('backup-03');
    await load(/^Git review/);
    await checkTableEnd('README.md');
    await load(/^Event run sheet/);
    await checkTableEnd('Coffee break');
    await clickText('Readiness');
    await transcript.filter({ hasText: 'Sound check complete' }).waitFor({ state: 'attached' });
    await page.getByLabel('Interact').check();
    await clickText('Cue list');
    await checkTableEnd('Coffee break');
    await page.getByLabel('Interact').uncheck();
    await load(/^Control gallery/);
    await clickText('Data');
    await transcript.filter({ hasText: 'Instances' }).waitFor({ state: 'attached' });
    await load(/^Service cards/);
    await clickText('Service 2');
    await transcript.filter({ hasText: 'Active jobs: 2' }).waitFor({ state: 'attached' });
    await clickText('Service 2');
    assert.doesNotMatch(await readFrame(frame), /Active jobs: 2/);
});
