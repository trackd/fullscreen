import assert from 'node:assert/strict';
import test from 'node:test';
import { openBrowser, readFrame, readFramePixels, serve } from './browser.mjs';

test('trackd/web navigation opens the embedded WASM designer', { timeout: 60000 }, async t => {
    const site = process.env.DESIGNER_SITE_ROOT;
    assert.ok(site, 'Set DESIGNER_SITE_ROOT to the built trackd/web output/site directory.');
    const origin = await serve(t, site);
    const page = await openBrowser(t, origin);
    await page.goto(origin);
    const nav = page.getByRole('navigation', { name: 'Main navigation' });
    assert.deepEqual(await nav.getByRole('link').allTextContents(), ['Modules', 'Designer', 'Notes']);
    await nav.getByRole('link', { name: 'Designer' }).click();
    assert.equal(await nav.getByRole('link', { name: 'Designer' }).getAttribute('aria-current'), 'page');
    await page.getByRole('heading', { name: 'fullscreen Designer', exact: true }).waitFor();
    const workspace = page.frameLocator('iframe[title="fullscreen Designer workspace" i]');
    const frame = workspace.locator('.terminal-frame');
    await frame.waitFor();
    assert.equal(await workspace.getByLabel('XenoAtom native only').count(), 0);
    assert.equal(await workspace.locator('h1.brand').textContent(), '⌘fullscreen Designer');
    assert.match(await readFrame(frame), /Contact details/);
    const designerPage = await frame.locator('canvas').evaluate(canvas => ({
        theme: canvas.ownerDocument.documentElement.dataset.siteTheme,
        font: getComputedStyle(canvas).fontFamily
    }));
    assert.match(designerPage.font, /monospace/);
    assert.doesNotMatch(designerPage.font, /Caskaydia|Nerd Font/);
    assert.equal(designerPage.theme, await page.locator('html').getAttribute('data-theme'));
    const fonts = await frame.evaluate(element => element.ownerDocument.defaultView.performance.getEntriesByType('resource')
        .filter(entry => /\.(?:woff2?|ttf)(?:[?#]|$)/.test(entry.name)).map(entry => entry.name));
    assert.deepEqual(fonts, [], 'The Designer should not download playback fonts.');
    const initialCells = await readFramePixels(frame);
    await page.locator('[data-theme-toggle]').click();
    const nextTheme = designerPage.theme === 'light' ? 'dark' : 'light';
    await workspace.locator(`html[data-site-theme="${nextTheme}"]`).waitFor();
    assert.equal(await readFramePixels(frame), initialCells, 'The site theme should not change the selected terminal palette.');
    assert.equal(await workspace.locator('html').evaluate(root => getComputedStyle(root).backgroundColor),
        await page.locator('body').evaluate(body => getComputedStyle(body).backgroundColor));
    await workspace.getByRole('button', { name: 'Copy PowerShell' }).click();
    assert.match(await page.evaluate(() => navigator.clipboard.readText()), /Invoke-Tui/);
    await workspace.getByRole('button', { name: 'Templates', exact: true }).click();
    const library = workspace.getByRole('dialog', { name: 'Templates' });
    await library.getByRole('searchbox').fill('Show-Commander');
    await library.getByRole('button', { name: /File workspace/ }).click();
    assert.equal(await workspace.getByLabel('App title').inputValue(), 'File workspace');
    assert.match(await readFrame(frame), /Release notes\.md/);

    await page.setViewportSize({ width: 320, height: 820 });
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 320);
    for (const route of ['/fullscreen/', '/fullscreen/cmdlets/show-tuidesigner/']) {
        await page.goto(origin + route);
        assert.equal(await page.getByRole('link', { name: 'Open browser designer', exact: true }).getAttribute('href'), '/fullscreen/designer/');
    }
});
