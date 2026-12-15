import assert from 'node:assert/strict';
import { resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import test from 'node:test';
import { normalizeLines, openBrowser, readFrame, readFramePixels, readFrameSize, repo, serve } from './browser.mjs';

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
    await size.getByLabel('Rows').fill('512');
    await size.getByLabel('Rows').press('Tab');
    await page.getByText('Use 1–512 columns and rows, up to 65,536 cells in total.').waitFor();
    assert.deepEqual(await readFrameSize(frame), [1600, 1440]);
    await page.getByLabel('Interact').check();
    await frame.focus();
    await page.keyboard.type('Preview only');
    assert.match(await readFrame(frame), /Preview only/);
    await page.keyboard.press('Escape');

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
    assert.ok(responses.some(url => /dotnet\.native\..*\.wasm$/.test(url)), 'The standalone page must load the .NET WASM runtime.');
    assert.ok(!responses.some(url => /System\.Management\.Automation/i.test(url)));
    assert.deepEqual(errors, []);
});

test('drag and drop adds, nests, and moves controls in the terminal and layout tree', { timeout: 60000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    await page.goto(origin);
    await page.getByRole('button', { name: 'Blank layout' }).click();
    const search = page.getByRole('searchbox', { name: 'Search controls' });
    const frame = page.locator('.terminal-frame');
    const layer = name => page.locator('.layer').filter({ hasText: name }).first();
    await search.fill('Text');
    await page.locator('[data-control="Text"]').dragTo(frame, { targetPosition: { x: 15, y: 10 } });
    await layer('Text').waitFor();
    await search.fill('HStack');
    await page.locator('[data-control="HStack"]').dragTo(layer('root'), { targetPosition: { x: 25, y: 16 } });
    await layer('hstack1').waitFor();
    await search.fill('Button');
    await page.locator('[data-control="Button"]').dragTo(layer('hstack1'), { targetPosition: { x: 25, y: 16 } });
    await layer('Button').waitFor();

    await frame.dragTo(frame, {
        sourcePosition: { x: 15, y: 10 },
        targetPosition: { x: 15, y: 59 }
    });
    await page.getByRole('button', { name: 'Layout JSON', exact: true }).click();
    const outputJson = page.getByRole('textbox', { name: 'Layout JSON', exact: true });
    const moved = JSON.parse(await outputJson.inputValue());
    assert.deepEqual(moved.Root.Children.map(node => node.Type), ['HStack']);
    assert.deepEqual(moved.Root.Children[0].Children.map(node => node.Type), ['Button', 'Text']);
    await page.getByRole('button', { name: 'Undo', exact: true }).click();
    assert.deepEqual(JSON.parse(await outputJson.inputValue()).Root.Children.map(node => node.Type), ['Text', 'HStack']);
});

test('new native data controls and layout markers are visible without adding sample data to exports', { timeout: 60000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0/publish/wwwroot');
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
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0/publish/wwwroot');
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
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0/publish/wwwroot');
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
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0/publish/wwwroot');
    const origin = await serve(t, output);
    const page = await openBrowser(t, origin);
    await page.goto(origin);

    const library = page.getByRole('dialog', { name: 'Templates' });
    await page.getByRole('button', { name: 'Templates', exact: true }).click();
    await library.getByRole('searchbox').waitFor();
    assert.equal(await library.locator('.template-card').count(), 18);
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

test('standalone WASM imports PSD1 and a generated script with a sibling layout', { timeout: 60000 }, async t => {
    const output = process.env.DESIGNER_WASM_ROOT ?? resolve(repo, 'src/fullscreen.Designer.Web/bin/Release/net10.0/publish/wwwroot');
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
    for (const files of [[layout], [script, layout]]) {
        await page.getByRole('button', { name: 'Import layout', exact: true }).click();
        const dialog = page.getByRole('dialog', { name: 'Import layout' });
        await dialog.locator('input[type=file]').setInputFiles(files);
        await page.waitForFunction(() => document.querySelector('[aria-label="Paste layout or script"]')?.value);
        await dialog.getByRole('button', { name: 'Replace layout' }).click();
        await dialog.waitFor({ state: 'hidden' });
        assert.equal(await page.getByLabel('App title').inputValue(), 'Portable layout');
    }
});
