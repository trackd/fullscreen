import assert from 'node:assert/strict';
import { resolve } from 'node:path';
import test from 'node:test';
import { openBrowser, repo, serve } from './browser.mjs';

const viewportRoot = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0-netwasm/publish/wwwroot');
const svgRoot = process.env.DESIGNER_SVG_ROOT;
const fullCanvasRoot = process.env.DESIGNER_FULL_CANVAS_ROOT;

test('SVG and viewport canvas present identical terminal text and cell placement', { skip: !svgRoot }, async t => {
    const outputs = [];
    for (const kind of ['svg', 'viewport']) {
        const origin = await serve(t, kind === 'svg' ? svgRoot : viewportRoot);
        const page = await openBrowser(t, origin);
        await page.goto(origin);
        const frame = page.locator('.terminal-frame');
        await frame.waitFor();
        const read = () => frame.evaluate(frame => {
            const transcript = frame.querySelector('.terminal-frame-text');
            if (transcript) return transcript.textContent.trimEnd();
            const rows = [];
            for (const segment of frame.querySelectorAll('svg text')) {
                const row = Number(segment.getAttribute('y')) / 20;
                const column = Number(segment.getAttribute('x')) / 10;
                const length = Number(segment.getAttribute('textLength')) / 10;
                const rowText = rows[row] ??= { text: '', end: 0 };
                rowText.text += ' '.repeat(Math.max(0, column - rowText.end)) + segment.textContent;
                rowText.end = column + length;
            }
            return Array.from(rows, row => row?.text.trimEnd() ?? '').join('\n').trimEnd();
        });
        const initial = await read();
        await page.getByLabel('Interact').check();
        await frame.focus();
        await page.keyboard.type('Comparison');
        const edited = await read();
        assert.match(edited, /Comparison/);
        await page.keyboard.press('Escape');
        await page.getByRole('button', { name: 'Edit layout JSON' }).click();
        const dialog = page.getByRole('dialog', { name: 'Edit layout JSON' });
        await dialog.getByRole('textbox').fill(JSON.stringify({ Root: { Id: 'text', Type: 'Text', Text: 'A界e\u0301🧑‍💻Z' } }));
        await dialog.getByRole('button', { name: 'Replace layout' }).click();
        await dialog.waitFor({ state: 'hidden' });
        outputs.push([initial, edited, await read()]);
    }
    assert.deepEqual(outputs[1], outputs[0]);
});

test('viewport canvas matches full-size canvas pixels at three scroll positions', { skip: !fullCanvasRoot }, async t => {
    const fullOrigin = await serve(t, fullCanvasRoot);
    const viewportOrigin = await serve(t, viewportRoot);
    const full = await openBrowser(t, fullOrigin);
    const crop = await openBrowser(t, viewportOrigin);
    for (const [page, origin] of [[full, fullOrigin], [crop, viewportOrigin]]) {
        await page.goto(origin);
        const size = page.locator('.preview-size');
        for (const label of ['Columns', 'Rows']) {
            await size.getByLabel(label).fill('256');
            await size.getByLabel(label).press('Tab');
        }
        await page.getByRole('button', { name: 'Edit layout JSON' }).click();
        const dialog = page.getByRole('dialog', { name: 'Edit layout JSON' });
        const children = Array.from({ length: 10 }, (_, index) => ({
            Id: `row${index}`, Type: 'Text', Height: 20,
            Text: `Line ${index} | A界e\u0301🧑‍💻`.repeat(24)
        }));
        await dialog.getByRole('textbox').fill(JSON.stringify({ Root: { Id: 'root', Type: 'VStack', Children: children } }));
        await dialog.getByRole('button', { name: 'Replace layout' }).click();
        await dialog.waitFor({ state: 'hidden' });
    }
    const pixels = (page, rect) => page.locator('.terminal-frame canvas').evaluate((canvas, { x, y, width, height }) => {
        const data = canvas.getContext('2d').getImageData(x, y, width, height).data;
        const counts = new Map();
        let hash = 2166136261;
        for (let index = 0; index < data.length; index += 4) {
            const rgba = data[index] << 24 | data[index + 1] << 16 | data[index + 2] << 8 | data[index + 3];
            counts.set(rgba, (counts.get(rgba) ?? 0) + 1);
            hash = Math.imul(hash ^ rgba, 16777619);
        }
        let binary = '';
        for (let index = 0; index < data.length; index += 8192) {
            binary += String.fromCharCode(...data.subarray(index, index + 8192));
        }
        return { hash, colors: counts.size, bytes: btoa(binary) };
    }, rect);
    for (const [left, top] of [[0, 0], [350, 420], [900, 1640]]) {
        const stage = crop.locator('.stage');
        await stage.evaluate((node, coords) => node.scrollTo(...coords), [left, top]);
        const rect = await crop.locator('.terminal-frame canvas').evaluate(async canvas => {
            await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
            return { x: canvas.offsetLeft, y: canvas.offsetTop, width: canvas.width, height: canvas.height };
        });
        if (top) assert.ok(rect.y > 0);
        // Compare the visible cells, excluding the bitmap's overscan edge.
        const inner = { x: 10, y: 20, width: rect.width - 20, height: rect.height - 40 };
        const reference = await pixels(full, { ...inner, x: rect.x + inner.x, y: rect.y + inner.y });
        assert.ok(reference.colors > 1, 'Expected visible text in the comparison region.');
        const actual = await pixels(crop, inner);
        const expectedBytes = Buffer.from(reference.bytes, 'base64');
        const actualBytes = Buffer.from(actual.bytes, 'base64');
        let differentPixels = 0;
        let significantPixels = 0;
        let error = 0;
        for (let index = 0; index < expectedBytes.length; index += 4) {
            let difference = 0;
            let maximum = 0;
            for (let channel = 0; channel < 4; channel++) {
                const delta = Math.abs(expectedBytes[index + channel] - actualBytes[index + channel]);
                difference += delta;
                maximum = Math.max(maximum, delta);
            }
            if (difference) differentPixels++;
            if (maximum > 3) significantPixels++;
            error += difference;
        }
        const pixelsCompared = expectedBytes.length / 4;
        console.log(`Scroll ${left},${top}: ${differentPixels}/${pixelsCompared} differing pixels, ${significantPixels} exceed 3/255 per channel, mean channel error ${(error / expectedBytes.length).toFixed(4)}`);
        assert.ok(significantPixels / pixelsCompared < .005 && error / expectedBytes.length < .1, `Scroll position ${left},${top}`);
    }
    console.log('Canvas pixel comparison passed at three scroll positions.');
});
