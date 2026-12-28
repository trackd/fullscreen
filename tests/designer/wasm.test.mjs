import assert from 'node:assert/strict';
import { verifyCodeEditorLanguages } from './code-editor.mjs';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import test from 'node:test';
import { normalizeLines, openBrowser, readFrame, readFramePixels, readFrameSize, repo, serve } from './browser.mjs';

test('standalone WASM imports a layout, renders native input, and copies highlighted PowerShell', { timeout: 60000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0-netwasm/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    const errors = [];
    const responses = [];
    page.on('pageerror', error => errors.push(error.message));
    page.on('response', response => responses.push(response.url()));
    await page.goto(origin);
    const toolbar = page.locator('.topbar');
    await toolbar.getByRole('button', { name: 'Undo', exact: true }).waitFor();
    const icons = await toolbar.locator('.action-icon').evaluateAll(elements => elements.map(element => {
        const style = getComputedStyle(element);
        return { source: style.maskImage, position: style.maskPosition, width: element.clientWidth };
    }));
    assert.equal(icons.length, 7);
    assert.equal(new Set(icons.map(icon => icon.position)).size, icons.length);
    assert.ok(icons.every(icon => icon.source.includes('/designer-icons.png') && icon.width === 16));
    await page.waitForFunction(() => performance.getEntriesByType('resource').some(entry =>
        entry.name.endsWith('/designer-icons.png') && entry.decodedBodySize > 0));
    await page.getByRole('button', { name: 'Import layout', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: 'Import layout' });
    await dialog.locator('input[type=file]').setInputFiles(fileURLToPath(new URL('./contact.tui.json', import.meta.url)));
    await page.waitForFunction(() => document.querySelector('[aria-label="Paste layout or script"]')?.value.includes('Contact contract'));
    await dialog.getByRole('button', { name: 'Replace layout' }).click();
    await dialog.waitFor({ state: 'hidden' });

    const frame = page.locator('.terminal-frame');
    await frame.waitFor();
    assert.match(await readFrame(frame), /Contact contract/);
    assert.deepEqual(await readFrameSize(frame), [600, 480]);
    const size = page.locator('.preview-size');
    await size.getByLabel('Columns').fill('160');
    await size.getByLabel('Columns').press('Tab');
    await size.getByLabel('Rows').fill('72');
    await size.getByLabel('Rows').press('Tab');
    assert.deepEqual(await readFrameSize(frame), [1600, 1440]);
    assert.ok(await page.locator('.stage').evaluate(stage =>
        stage.scrollWidth > stage.clientWidth && stage.scrollHeight > stage.clientHeight));
    await frame.click({ position: { x: 15, y: 10 } });
    await page.locator('.selected-control code').filter({ hasText: 'heading' }).waitFor();
    const selection = frame.locator('.terminal-selection');
    await selection.waitFor();
    assert.equal(await selection.evaluate(outline => getComputedStyle(outline).pointerEvents), 'none');
    assert.equal(await selection.evaluate(outline => outline.offsetHeight), 20);
    await page.getByText('Terminal sizes and layout rules', { exact: true }).click();
    const cellWidth = page.getByLabel('Cell width (px)');
    const cellHeight = page.getByLabel('Cell height (px)');
    await cellWidth.fill('14');
    await cellWidth.press('Tab');
    await cellHeight.fill('24');
    await cellHeight.press('Tab');
    assert.deepEqual(await readFrameSize(frame), [2240, 1728]);
    assert.equal(await selection.evaluate(outline => outline.offsetHeight), 24);
    assert.equal(await frame.locator('canvas').evaluate(canvas => getComputedStyle(canvas).fontSize), '24px');
    assert.match(await readFrame(frame), /Contact contract/);
    await page.getByRole('button', { name: 'Reset cell size' }).click();
    assert.deepEqual(await readFrameSize(frame), [1600, 1440]);
    await size.getByLabel('Rows').fill('512');
    await size.getByLabel('Rows').press('Tab');
    await page.getByText('Use 1–512 columns and rows, up to 65,536 cells in total.').waitFor();
    assert.deepEqual(await readFrameSize(frame), [1600, 1440]);
    await page.getByLabel('Interact').check();
    await selection.waitFor({ state: 'detached' });
    await frame.focus();
    await page.keyboard.type('Preview only');
    assert.match(await readFrame(frame), /Preview only/);
    const caret = page.locator('.terminal-caret');
    await caret.waitFor();
    await page.keyboard.press('Escape');
    await caret.waitFor({ state: 'detached' });

    const themes = size.getByLabel('Terminal theme');
    const names = await themes.locator('option').allTextContents();
    assert.ok(names.includes('Light 2026') && names.includes('Dark 2026') && names.length > 10);
    const dark = await readFramePixels(frame);
    await themes.selectOption('Light 2026');
    assert.notEqual(await readFramePixels(frame), dark);

    const code = page.getByRole('region', { name: 'Generated PowerShell' }).locator('code');
    const shown = normalizeLines(await code.textContent());
    assert.match(shown, /Invoke-Tui/);
    assert.match(shown, /\$Theme = 'Light 2026'/);
    assert.doesNotMatch(shown, /Preview only/);
    assert.equal(await code.locator('.ps-string').filter({ hasText: 'Contact contract' }).count(), 2);
    await page.getByRole('button', { name: 'Copy PowerShell' }).click();
    assert.equal(normalizeLines(await page.evaluate(() => navigator.clipboard.readText())), shown);
    assert.ok(responses.some(url => /\/browser\/Designer\.wasm$/.test(url)), 'The standalone page must load the NetWasm module.');
    assert.ok(!responses.some(url => /System\.Management\.Automation/i.test(url)));
    assert.deepEqual(errors, []);
});

test('drag and drop adds, nests, and moves controls in the terminal and layout tree', { timeout: 60000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0-netwasm/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    await page.addInitScript(() => {
        const setDragImage = DataTransfer.prototype.setDragImage;
        DataTransfer.prototype.setDragImage = function (element, x, y) {
            window.dragPreview = { text: element.textContent, width: element.offsetWidth, height: element.offsetHeight };
            setDragImage.call(this, element, x, y);
        };
    });
    await page.goto(origin);
    await page.getByRole('button', { name: 'Blank layout' }).click();
    const search = page.getByRole('searchbox', { name: 'Search controls' });
    const frame = page.locator('.terminal-frame');
    const layer = name => page.locator('.layer').filter({ hasText: name }).first();
    async function dragPointer(source, from, target, to) {
        await source.scrollIntoViewIfNeeded();
        await target.scrollIntoViewIfNeeded();
        const origin = await source.boundingBox();
        const destination = await target.boundingBox();
        await page.mouse.move(origin.x + from.x, origin.y + from.y);
        await page.mouse.down();
        await page.mouse.move(destination.x + to.x, destination.y + to.y, { steps: 8 });
        await page.mouse.move(destination.x + to.x + 1, destination.y + to.y);
    }

    await search.fill('Text');
    await dragPointer(page.locator('[data-control="Text"]'), { x: 15, y: 10 }, frame, { x: 15, y: 10 });
    await frame.locator('.terminal-drop-marker[data-position="Inside"]').waitFor();
    await page.mouse.up();
    await layer('Text').waitFor();
    await search.fill('HStack');
    await page.locator('[data-control="HStack"]').dragTo(layer('root'), { targetPosition: { x: 25, y: 16 } });
    await layer('hstack1').waitFor();
    await search.fill('Button');
    await dragPointer(page.locator('[data-control="Button"]'), { x: 15, y: 10 }, layer('hstack1'), { x: 25, y: 16 });
    await page.locator('.layer[data-drop-position="Inside"]').filter({ hasText: 'hstack1' }).waitFor();
    await page.mouse.up();
    await layer('Button').waitFor();

    await page.getByText('Terminal sizes and layout rules', { exact: true }).click();
    await page.getByLabel('Cell width (px)').fill('14');
    await page.getByLabel('Cell height (px)').fill('28');
    await page.getByLabel('Cell height (px)').press('Tab');
    await layer('Button').click();
    const buttonBounds = await frame.locator('.terminal-selection').evaluate(element => ({
        x: element.offsetLeft, y: element.offsetTop, width: element.offsetWidth, height: element.offsetHeight
    }));
    await dragPointer(frame, { x: 21, y: 14 }, frame, {
        x: buttonBounds.x + Math.floor(buttonBounds.width * .8),
        y: buttonBounds.y + Math.floor(buttonBounds.height / 2)
    });
    await frame.locator('.terminal-drop-marker[data-position="After"][data-horizontal="true"]').waitFor();
    await page.mouse.up();
    const preview = await page.evaluate(() => window.dragPreview);
    assert.equal(preview.text, 'Text');
    assert.ok(preview.width > 0 && preview.width < 220 && preview.height > 0 && preview.height < 50);
    await page.locator('.designer-drag-preview').waitFor({ state: 'detached' });
    await page.getByRole('button', { name: 'Layout JSON', exact: true }).click();
    const outputJson = page.getByRole('textbox', { name: 'Layout JSON', exact: true });
    const moved = JSON.parse(await outputJson.inputValue());
    assert.deepEqual(moved.Root.Children.map(node => node.Type), ['HStack']);
    assert.deepEqual(moved.Root.Children[0].Children.map(node => node.Type), ['Button', 'Text']);
    await frame.locator('.terminal-drop-marker').waitFor({ state: 'detached' });
    await dragPointer(layer('Text'), { x: 20, y: 12 }, frame, { x: 2, y: 14 });
    await frame.locator('.terminal-drop-marker[data-position="Before"][data-horizontal="true"]').waitFor();
    await page.mouse.up();
    assert.deepEqual(JSON.parse(await outputJson.inputValue()).Root.Children[0].Children.map(node => node.Type), ['Text', 'Button']);
    await page.getByRole('button', { name: 'Undo', exact: true }).click();
    await page.getByRole('button', { name: 'Undo', exact: true }).click();
    assert.deepEqual(JSON.parse(await outputJson.inputValue()).Root.Children.map(node => node.Type), ['Text', 'HStack']);
    await dragPointer(frame, { x: 21, y: 70 }, frame, { x: 21, y: 4 });
    await frame.locator('.terminal-drop-marker[data-position="Before"][data-horizontal="false"]').waitFor();
    await page.mouse.up();
    assert.equal(await page.evaluate(() => window.dragPreview.text), 'Button');
    assert.deepEqual(JSON.parse(await outputJson.inputValue()).Root.Children.map(node => node.Type), ['Button', 'Text', 'HStack']);
});

test('designer practice preserves the draft and layout problems reveal the affected tab', { timeout: 60000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0-netwasm/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    await page.goto(origin);
    const layer = text => page.locator('.layer').filter({ hasText: text }).first();
    const title = page.getByLabel('App title');
    await title.fill('Keep this draft');
    await title.press('Tab');
    await page.waitForFunction(() => localStorage.getItem('fullscreen-designer.layout-draft.v1')?.includes('Keep this draft'));

    await layer('Submit').click();
    await page.getByText('PowerShell handler', { exact: true }).click();
    await page.getByLabel('Event', { exact: true }).selectOption('Click');
    await page.getByRole('button', { name: 'Copy handler stub' }).click();
    assert.match(await page.evaluate(() => navigator.clipboard.readText()), /'submit:Click' = \{/);

    await page.getByRole('button', { name: 'Try a practice layout' }).click();
    assert.equal(await title.inputValue(), 'Practice contact form');
    await page.getByRole('searchbox', { name: 'Search controls' }).fill('Button');
    await page.locator('[data-control="Button"]').click();
    await page.getByText(/Drag a button inside practiceActions/).waitFor();
    await page.locator('.layer[data-layer-id="button1"]').dragTo(layer('practiceActions'), { targetPosition: { x: 25, y: 16 } });
    await page.getByText(/Select Compact to check the layout/).waitFor();
    await page.getByRole('button', { name: /^Compact/ }).click();
    await page.getByText(/Practice complete/).waitFor();
    assert.match(await page.evaluate(() => localStorage.getItem('fullscreen-designer.layout-draft.v1')), /Keep this draft/);
    await page.getByRole('button', { name: 'Exit practice' }).click();
    await layer('root').click();
    assert.equal(await title.inputValue(), 'Keep this draft');
    await page.getByRole('button', { name: 'Undo', exact: true }).click();
    assert.equal(await title.inputValue(), 'Contact details');

    await page.getByRole('button', { name: 'Edit layout JSON' }).click();
    const dialog = page.getByRole('dialog', { name: 'Edit layout JSON' });
    await dialog.getByRole('textbox').fill(JSON.stringify({
        Version: 1, Title: 'Clipping check',
        Root: { Id: 'root', Type: 'Tabs', Children: [
            { Id: 'overview', Type: 'TextBlock', TabTitle: 'Overview', Text: 'Overview content' },
            { Id: 'wide', Type: 'TextBlock', TabTitle: 'Details', Text: 'Wide details content', Width: 100 }
        ] }
    }));
    await dialog.getByRole('button', { name: 'Replace layout' }).click();
    await page.getByLabel('Collapse root', { exact: true }).click();
    assert.equal(await layer('Wide details content').count(), 0);
    await page.getByRole('searchbox', { name: 'Search layers' }).fill('wide');
    await layer('Wide details content').waitFor();
    await page.getByRole('searchbox', { name: 'Search layers' }).clear();
    await page.getByRole('button', { name: 'Problems', exact: true }).click();
    await page.getByRole('button', { name: 'Check all presets', exact: true }).click();
    await page.getByRole('button', { name: /wide may be clipped at 60 × 20/ }).click();
    assert.equal(await page.locator('.preview-size').getByLabel('Columns').inputValue(), '60');
    await page.locator('.terminal-frame-text').filter({ hasText: 'Wide details content' }).waitFor({ state: 'attached' });
    assert.equal(await layer('Wide details content').getAttribute('aria-pressed'), 'true');
    await page.waitForFunction(() => document.activeElement?.closest('label')?.firstChild?.textContent.trim() === 'Width');
    await page.getByLabel('Actions for wide', { exact: true }).click();
    await page.getByRole('button', { name: 'Wrap in vertical stack' }).click();
    await page.locator('.selected-control').filter({ hasText: 'Vertical stack' }).waitFor();
    await page.getByRole('button', { name: 'Edit layout JSON' }).click();
    await dialog.getByRole('textbox').fill(JSON.stringify({
        Version: 1, Title: 'Scroll axis clipping',
        Root: { Id: 'root', Type: 'VStack', Children: [
            { Id: 'blockedScroll', Type: 'ScrollViewer', Options: { HorizontalScrollEnabled: false }, Children: [
                { Id: 'blockedWidth', Type: 'TextBlock', Text: 'Clipped', Width: 100 }
            ] },
            { Id: 'allowedScroll', Type: 'ScrollViewer', Options: { HorizontalScrollEnabled: true }, Children: [
                { Id: 'reachableWidth', Type: 'TextBlock', Text: 'Scrollable', Width: 100 }
            ] }
        ] }
    }));
    await dialog.getByRole('button', { name: 'Replace layout' }).click();
    await page.getByRole('button', { name: 'Check all presets', exact: true }).click();
    await page.getByRole('button', { name: /blockedWidth may be clipped at 60 × 20/ }).waitFor();
    assert.equal(await page.getByRole('button', { name: /reachableWidth may be clipped/ }).count(), 0);

});

test('new native data controls and layout markers are visible without adding sample data to exports', { timeout: 60000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0-netwasm/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    await page.goto(origin);
    await page.getByRole('button', { name: 'Blank layout' }).click();
    const rows = page.locator('.preview-size').getByLabel('Rows');
    await rows.fill('64');
    await rows.press('Tab');
    const search = page.getByRole('searchbox', { name: 'Search controls' });
    for (const type of ['ListBox', 'Placeholder', 'Backdrop', 'Table', 'TreeView', 'LogControl']) {
        await search.fill(type);
        await page.locator(`[data-control="${type}"]`).click();
    }

    const rendered = await readFrame(page.locator('.terminal-frame'));
    assert.match(rendered, /Sample first item/);
    assert.match(rendered, /reserved space/);
    assert.match(rendered, /background layer/);
    assert.match(rendered, /\bValue\b/);
    assert.match(rendered, /Application started/);
    await page.getByRole('button', { name: 'Layout JSON', exact: true }).click();
    const json = JSON.parse(await page.getByRole('textbox', { name: 'Layout JSON' }).inputValue());
    assert.deepEqual(json.State, {});
    assert.deepEqual(json.Root.Children.map(node => node.Type), ['ListBox', 'Placeholder', 'Backdrop', 'Table', 'TreeView', 'LogControl']);

    json.State.table1 = [{ Status: 'Author supplied row </text><script>alert(1)</script>' }];
    json.State.tasks = [{ Name: 'Named task', Value: 50 }];
    json.Root.Children.push({ Id: 'tasks', Type: 'ProgressTaskGroup', Bind: 'tasks' });
    for (const [type, field] of [['DataGridControl', 'Value'], ['ProgressTaskGroup', 'Name']]) {
        json.State[type] = Array.from({ length: 10 }, (_, index) => ({ [field]: `${type} row ${index}` }));
        json.Root.Children.push({
            Id: type, Type: type, Bind: type, Options: { MaxHeight: 4 }
        });
    }
    await page.getByRole('button', { name: 'Edit layout JSON' }).click();
    const dialog = page.getByRole('dialog', { name: 'Edit layout JSON' });
    await dialog.getByRole('textbox').fill(JSON.stringify(json));
    await dialog.getByRole('button', { name: 'Replace layout' }).click();
    await dialog.waitFor({ state: 'hidden' });
    assert.match(await readFrame(page.locator('.terminal-frame')), /Author supplied row/);
    assert.match(await readFrame(page.locator('.terminal-frame')), /Named task/);
    for (const type of ['DataGridControl', 'ProgressTaskGroup']) {
        const preview = await readFrame(page.locator('.terminal-frame'));
        assert.match(preview, new RegExp(`${type} row 0`));
        assert.doesNotMatch(preview, new RegExp(`${type} row 9`));
    }
    assert.equal(await page.locator('.terminal-frame svg, .terminal-frame script').count(), 0);
    assert.equal(await page.locator('.terminal-frame canvas').evaluate(canvas => getComputedStyle(canvas).fontSize), '20px');
});

test('table previews bound inferred and explicit columns without truncating exported layouts', { timeout: 60000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0-netwasm/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    await page.goto(origin);
    const columns = Array.from({ length: 256 }, (_, index) => `K${String(index).padStart(3, '0')}`);
    const row = Object.fromEntries(columns.map(column => [column, '']));
    const layout = {
        Title: 'Wide table', State: { rows: [row] },
        Root: { Id: 'table', Type: 'Table', Bind: 'rows' }
    };
    const width = page.locator('.preview-size').getByLabel('Columns');
    await width.fill('512');
    await width.press('Tab');
    for (const explicit of [false, true]) {
        if (explicit) layout.Root.Columns = columns;
        await page.getByRole('button', { name: 'Edit layout JSON' }).click();
        const dialog = page.getByRole('dialog', { name: 'Edit layout JSON' });
        await dialog.getByRole('textbox').fill(JSON.stringify(layout));
        await dialog.getByRole('button', { name: 'Replace layout' }).click();
        await dialog.waitFor({ state: 'hidden' });
        const frame = page.locator('.terminal-frame');
        assert.deepEqual((await readFrame(frame)).match(/K\d{3}/g), columns.slice(0, 32));
        await page.getByRole('button', { name: 'Layout JSON', exact: true }).click();
        const saved = JSON.parse(await page.getByRole('textbox', { name: 'Layout JSON' }).inputValue());
        assert.equal(Object.keys(saved.State.rows[0]).length, 256);
        if (explicit) assert.deepEqual(saved.Root.Columns, columns);
    }
});

test('canvas preview preserves wide glyphs and combining text at their terminal columns', { timeout: 60000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0-netwasm/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    await page.goto(origin);
    const text = 'A界e\u0301🧑‍💻Z';
    await page.getByRole('button', { name: 'Edit layout JSON' }).click();
    const dialog = page.getByRole('dialog', { name: 'Edit layout JSON' });
    await dialog.getByRole('textbox').fill(JSON.stringify({ Root: { Id: 'text', Type: 'Text', Text: text } }));
    await dialog.getByRole('button', { name: 'Replace layout' }).click();
    await dialog.waitFor({ state: 'hidden' });
    const frame = page.locator('.terminal-frame');
    assert.equal((await readFrame(frame)).split('\n')[0].normalize(), text.normalize());
    assert.equal(await frame.locator('svg').count(), 0);
    assert.deepEqual(await readFrameSize(frame), [600, 480]);

    const previewSize = page.locator('.preview-size');
    for (const axis of ['Columns', 'Rows']) {
        await previewSize.getByLabel(axis).fill('256');
        await previewSize.getByLabel(axis).press('Tab');
    }
    assert.deepEqual(await readFrameSize(frame), [2560, 5120]);
    const canvas = frame.locator('canvas');
    const size = await canvas.evaluate(node => ({ width: node.width, height: node.height }));
    assert.ok(size.width < 2560 && size.height < 5120, 'Only the viewport needs a bitmap.');
    await page.locator('.stage').evaluate(stage => stage.scrollTo(540, 600));
    await page.waitForFunction(() => {
        const node = document.querySelector('.terminal-frame canvas');
        return node?.offsetLeft > 400 && node.offsetTop > 400;
    });
    assert.equal((await readFrame(frame)).split('\n')[0].normalize(), text.normalize());
});

test('standalone WASM searches and opens every template and restores a browser draft', { timeout: 90000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0-netwasm/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    await page.goto(origin);

    const library = page.getByRole('dialog', { name: 'Templates' });
    await page.getByRole('button', { name: 'Templates', exact: true }).click();
    await library.getByRole('searchbox').waitFor();
    assert.equal(await library.locator('.template-card').count(), 18);
    await page.setViewportSize({ width: 340, height: 820 });
    const description = library.getByText('A compact tour of forms, tables, sliders, and native controls', { exact: true });
    const wrapped = await description.evaluate(element => {
        const range = document.createRange();
        range.selectNodeContents(element);
        const maxRight = element.getBoundingClientRect().right;
        const lines = [...range.getClientRects()];
        return lines.length > 1 && lines.every(line => line.right <= maxRight + 1);
    });
    assert.ok(wrapped, 'Descriptions should wrap inside the card at narrow viewport widths.');
    await page.setViewportSize({ width: 1440, height: 980 });
    await library.getByRole('searchbox').fill('Show-Commander');
    await page.waitForFunction(() => document.querySelectorAll('.template-card').length === 1);
    assert.equal(await library.locator('.template-card').count(), 1);
    assert.match(await library.locator('.template-card').textContent(), /File workspace/);
    await library.getByRole('searchbox').fill('not a template');
    await library.getByText('No templates match your search.').waitFor();
    await library.getByRole('button', { name: 'Cancel' }).click();

    for (const [name, text] of [
        ['Contact form', 'Contact details'],
        ['Settings tabs', 'Application name'],
        ['Control gallery', 'Inputs update shared state'],
        ['Command help', 'Get-Process'],
        ['Deployment workbench', 'DEPLOYMENT INVENTORY'],
        ['Night shift', 'RECENT INCIDENTS'],
        ['Service cards', 'Service 1'],
        ['Log tail', 'Recent log entries'],
        ['Background work', '13 of 20 tasks completed'],
        ['System snapshot', 'indexer'],
        ['Object inventory', 'edge-01'],
        ['File workspace', 'Release notes.md'],
        ['Git review', 'Release.ps1'],
        ['Chart sampler', 'REACH BY REGION'],
        ['Mission control', 'Beacon acquired'],
        ['Studio mixer', 'CUE NOTES'],
        ['Event run sheet', 'Doors open'],
        ['Launch checklist', 'Smoke tests passed']
    ]) {
        await page.getByRole('button', { name: 'Templates', exact: true }).click();
        await library.getByRole('button', { name: new RegExp(name, 'i') }).click();
        await library.waitFor({ state: 'hidden' });
        await page.waitForFunction(text => {
            const frame = document.querySelector('.terminal-frame');
            return frame?.querySelector('.terminal-frame-text')?.textContent.includes(text);
        }, text, { timeout: 6000 }).catch(error => {
            throw new Error(`${name} did not render ${text}`, { cause: error });
        });
        assert.match(await page.getByRole('region', { name: 'Generated PowerShell' }).textContent(), /Invoke-Tui/);
        if (name === 'Night shift') {
            assert.match(await readFrame(page.locator('.terminal-frame')), /Payments/);
        }
    }

    await page.reload();
    const recovery = page.getByRole('region', { name: 'Browser draft' });
    assert.match(await recovery.textContent(), /Launch checklist/);
    await recovery.getByRole('button', { name: 'Restore draft' }).click();
    assert.equal(await page.getByLabel('App title').inputValue(), 'Launch checklist');
    await page.reload();
    await recovery.getByRole('button', { name: 'Discard draft' }).click();
    await page.reload();
    await page.getByRole('button', { name: 'Templates', exact: true }).waitFor();
    assert.equal(await recovery.count(), 0);
});

test('browser drafts coalesce edits and flush the last change on reload', { timeout: 60000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0-netwasm/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    await page.goto(origin);
    const title = page.getByLabel('App title', { exact: true });
    await title.waitFor();
    const key = 'fullscreen-designer.layout-draft.v1';
    await title.evaluate((input, key) => {
        const setItem = Storage.prototype.setItem;
        window.draftWrites = [];
        Storage.prototype.setItem = function (name, value) {
            if (name === key) window.draftWrites.push(JSON.parse(value).Title);
            return setItem.call(this, name, value);
        };
        for (const value of ['First change', 'Second change', 'Last change']) {
            input.value = value;
            input.dispatchEvent(new Event('change', { bubbles: true }));
        }
    }, key);
    await page.waitForFunction(() => window.draftWrites.length > 0);
    assert.deepEqual(await page.evaluate(() => window.draftWrites), ['Last change']);

    await title.fill('Saved on reload');
    await title.press('Tab');
    await page.reload();
    const recovery = page.getByRole('region', { name: 'Browser draft' });
    await recovery.waitFor();
    assert.match(await recovery.textContent(), /Saved on reload/);
    await recovery.getByRole('button', { name: 'Discard draft' }).click();
    await recovery.waitFor({ state: 'hidden' });
    assert.equal(await page.evaluate(key => localStorage.getItem(key), key), null);

    await page.evaluate(key => {
        const setItem = Storage.prototype.setItem;
        Storage.prototype.setItem = function (name, value) {
            if (name === key) throw new DOMException('Storage full', 'QuotaExceededError');
            return setItem.call(this, name, value);
        };
    }, key);
    await title.fill('Storage unavailable');
    await title.press('Tab');
    await page.getByText(/Browser draft recovery is unavailable/).waitFor();
    assert.equal(await title.inputValue(), 'Storage unavailable');
});

test('standalone WASM imports PSD1 and a generated script with a sibling layout', { timeout: 60000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0-netwasm/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    await page.goto(origin);

    const layout = {
        name: 'portable.tui.psd1',
        mimeType: 'text/plain',
        buffer: Buffer.from("@{ Version = 1; Title = 'Portable layout'; Root = @{ Id = 'root'; Type = 'Text'; Text = 'Portable fixture' } }")
    };
    const script = {
        name: 'portable.ps1',
        mimeType: 'text/plain',
        buffer: Buffer.from([
            '# Inline edits to a new script and copy the definition to preserve custom handlers.',
            "$definition = Import-TuiDefinition -LiteralPath (Join-Path $PSScriptRoot 'portable.tui.psd1')",
            '$layout = $definition',
            "throw 'Import must not run this script.'"
        ].join('\n'))
    };
    // Windows PowerShell saves UTF-16 by default.
    const unicodeLayout = { ...layout, buffer: Buffer.from('\ufeff' + layout.buffer, 'utf16le') };
    for (const files of [[layout], [script, layout], [unicodeLayout]]) {
        await page.getByRole('button', { name: 'Import layout', exact: true }).click();
        const dialog = page.getByRole('dialog', { name: 'Import layout' });
        await dialog.locator('input[type=file]').setInputFiles(files);
        await page.waitForFunction(() => document.querySelector('[aria-label="Paste layout or script"]')?.value);
        await dialog.getByRole('button', { name: 'Replace layout' }).click();
        await dialog.waitFor({ state: 'hidden' });
        assert.equal(await page.getByLabel('App title').inputValue(), 'Portable layout');
    }
});

test('WASM CodeEditor persists languages and renders PowerShell and C# highlighting', { timeout: 60000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0-netwasm/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    await page.goto(origin);
    await verifyCodeEditorLanguages(page);
});


test('workspace panels collapse, resize, and restore without changing the layout', { timeout: 60000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0-netwasm/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    await page.goto(origin);
    await page.locator('.terminal-frame').waitFor();
    for (const [label, rejected, kept] of [['Columns', '9999', '60'], ['Rows', '', '24'], ['Cell width (px)', '1', '4'], ['Cell width (px)', '1', '4']]) {
        const input = page.getByLabel(label, { exact: true });
        if (label.startsWith('Cell')) await page.locator('.preview-sizing').evaluate(sizing => { sizing.open = true; });
        await input.fill(rejected);
        await input.press('Tab');
        assert.equal(await input.inputValue(), kept, `${label} should not keep a value the preview rejected.`);
    }
    await page.getByRole('button', { name: 'Reset cell size' }).click();
    await page.locator('.preview-sizing').evaluate(sizing => { sizing.open = false; });
    const width = selector => page.locator(selector).evaluate(element => element.clientWidth);
    const menu = page.locator('.workspace-menu summary');
    const settings = page.getByRole('button', { name: 'Preview settings' });
    const source = page.getByRole('button', { name: 'Generated code' });
    const focus = page.getByRole('button', { name: 'Focus preview' });
    const controls = page.getByRole('button', { name: 'Controls & Layers' });
    const properties = page.getByRole('button', { name: 'Properties', exact: true });
    const stage = page.locator('.stage');
    await stage.waitFor();
    await page.getByRole('button', { name: 'Layout JSON', exact: true }).click();
    const json = page.getByRole('textbox', { name: 'Layout JSON', exact: true });
    const original = await json.inputValue();
    const columns = page.getByLabel('Columns');
    await columns.fill('160');
    await columns.press('Tab');
    const initialStageWidth = await width('.stage');
    const canvas = stage.locator('canvas');
    const initialPaintWidth = await canvas.evaluate(element => element.width);

    const resize = page.getByRole('separator', { name: 'Resize Controls and Layers' });
    const initialSidebarWidth = await width('#workspace-controls');
    const bounds = await resize.boundingBox();
    assert.ok(bounds);
    await page.mouse.move(bounds.x + bounds.width / 2, bounds.y + 24);
    await page.mouse.down();
    await page.mouse.move(bounds.x + bounds.width / 2 + 60, bounds.y + 24);
    await page.mouse.up();
    assert.equal(await width('#workspace-controls'), initialSidebarWidth + 60);
    await page.getByRole('separator', { name: 'Resize Properties' }).press('ArrowLeft');
    assert.equal(await page.getByRole('separator', { name: 'Resize Properties' }).getAttribute('aria-valuenow'), '265');

    await menu.press('Enter');
    await controls.click();
    await source.click();
    await json.waitFor({ state: 'hidden' });
    await page.locator('#workspace-controls').waitFor({ state: 'hidden' });
    assert.ok(await width('.stage') > initialStageWidth);
    await page.waitForFunction(initialWidth => document.querySelector('.stage canvas')?.width > initialWidth, initialPaintWidth);
    await focus.click();
    await page.locator('#workspace-properties').waitFor({ state: 'hidden' });
    assert.equal(await focus.getAttribute('aria-pressed'), 'true');
    assert.ok(await controls.isDisabled());
    await columns.waitFor({ state: 'hidden' });
    await focus.click();
    await page.locator('#workspace-properties').waitFor();
    assert.equal(await controls.getAttribute('aria-pressed'), 'false');
    assert.equal(await properties.getAttribute('aria-pressed'), 'true');
    await columns.waitFor();
    await json.waitFor({ state: 'hidden' });
    await source.click();
    await json.waitFor();
    assert.equal(await json.inputValue(), original);
    await settings.click();
    await columns.waitFor({ state: 'hidden' });
    await settings.press('Escape');
    await settings.waitFor({ state: 'hidden' });

    await page.reload();
    await page.waitForFunction(() => document.querySelector('.workspace')?.dataset.controlsVisible === 'false');
    await menu.click();
    await columns.waitFor({ state: 'hidden' });
    await settings.click();
    await columns.waitFor();
    await controls.click();
    assert.equal(await width('#workspace-controls'), initialSidebarWidth + 60);
    await page.setViewportSize({ width: 650, height: 900 });
    await focus.click();
    assert.ok(await page.locator('#workspace-properties').isHidden());
    assert.equal(await page.getByRole('separator', { name: 'Resize Controls and Layers' }).count(), 0);
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 650);
    await focus.click();
    await focus.press('Escape');
    await page.setViewportSize({ width: 1600, height: 900 });

    const panel = name => page.locator(`[data-workspace-panel="${name}"] > summary`);
    const expandedWidth = await width('.stage');
    await panel('palette').press('Enter');
    await page.getByRole('searchbox', { name: 'Search controls' }).waitFor({ state: 'hidden' });
    await page.getByRole('searchbox', { name: 'Search layers' }).waitFor();
    await panel('layers').click();
    await page.getByRole('searchbox', { name: 'Search layers' }).waitFor({ state: 'hidden' });
    assert.ok(await width('.stage') > expandedWidth);

    const leftDock = page.locator('[data-workspace-dock="controls"]');
    const rightDock = page.locator('[data-workspace-dock="properties"]');
    const dockWidth = await width('.stage');
    await leftDock.press('Enter');
    await rightDock.click();
    assert.equal(await leftDock.getAttribute('aria-label'), 'Expand Controls and Layers');
    assert.equal(await rightDock.getAttribute('aria-label'), 'Expand Properties');
    assert.ok(await width('#workspace-controls') < 40);
    assert.ok(await width('#workspace-properties') < 40);
    assert.ok(await width('.stage') > dockWidth);
    await page.getByLabel('App title').waitFor({ state: 'hidden' });
    await page.setViewportSize({ width: 1400, height: 900 });
    await columns.fill('120');
    await columns.press('Tab');
    await page.waitForFunction(() => {
        const stage = document.querySelector('.stage');
        return stage.querySelector('.terminal').offsetWidth >= 1200 && stage.scrollWidth === stage.clientWidth;
    });
    const collapsedPadding = await stage.evaluate(element => getComputedStyle(element).paddingInlineStart);
    assert.ok(parseFloat(collapsedPadding) <= 8);
    await page.setViewportSize({ width: 650, height: 900 });
    assert.equal(await page.evaluate(() => document.documentElement.scrollWidth), 650);
    await leftDock.waitFor();
    await rightDock.waitFor();
    await page.setViewportSize({ width: 1600, height: 900 });
    await panel('source').click();
    await json.waitFor({ state: 'hidden' });
    await page.waitForFunction(() => JSON.parse(localStorage.getItem('fullscreen-designer.workspace.v1'))?.collapsed?.source);
    await page.reload();
    await panel('source').waitFor();
    await page.waitForFunction(() => document.querySelector('.workspace')?.dataset.focusPreview === 'false');
    assert.equal(await page.locator('.dock-panel[open]').count(), 0);
    assert.equal(await leftDock.getAttribute('aria-expanded'), 'false');
    assert.equal(await rightDock.getAttribute('aria-expanded'), 'false');
    await leftDock.click();
    await rightDock.click();
    await page.getByRole('searchbox', { name: 'Search layers' }).waitFor({ state: 'hidden' });
    for (const name of ['palette', 'layers', 'source']) {
        await panel(name).click();
    }
    await page.getByRole('searchbox', { name: 'Search controls' }).waitFor();
    await page.getByRole('searchbox', { name: 'Search layers' }).waitFor();
    await page.getByLabel('App title').waitFor();
    await leftDock.click();
    await panel('source').click();
    await menu.click();
    await focus.click();
    await page.getByRole('button', { name: 'Reset workspace layout' }).click();
    assert.equal(await leftDock.getAttribute('aria-expanded'), 'true');
    assert.equal(await width('#workspace-controls'), 250);
    assert.equal(await page.getByRole('separator', { name: 'Resize Properties' }).getAttribute('aria-valuenow'), '255');
    assert.equal(await page.locator('.dock-panel[open]').count(), 3);
    await columns.waitFor();
    await page.getByRole('button', { name: 'Layout JSON', exact: true }).click();
    assert.equal(await json.inputValue(), original);
});
