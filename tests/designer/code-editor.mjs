import assert from 'node:assert/strict';
import { readFramePixels } from './browser.mjs';

export async function verifyCodeEditorLanguages(editor) {
    await editor.getByRole('button', { name: 'Edit layout JSON' }).click();
    const dialog = editor.getByRole('dialog', { name: 'Edit layout JSON' });
    await dialog.getByRole('textbox').fill(JSON.stringify({
        Version: 1,
        Title: 'Code editor languages',
        Root: {
            Id: 'source', Type: 'CodeEditor', Language: 'powershell',
            Text: '#:package Example@1.0.0\nvar text = """sample""";\n$service = Get-Process\nForEach-Object { "Finished item $_ $(Get-Thing $value)" }\n{"enabled":true}'
        }
    }));
    await dialog.getByRole('button', { name: 'Replace layout' }).click();
    await dialog.waitFor({ state: 'hidden' });
    const frame = editor.locator('.terminal-frame');
    await editor.locator('.stage').evaluate(stage => stage.scrollTo(0, 0));
    const pixels = async () => {
        await frame.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
        return readFramePixels(frame);
    };
    await frame.locator('.terminal-frame-text').filter({ hasText: 'Get-Process' }).waitFor({ state: 'attached' });
    const language = editor.getByLabel('Language', { exact: true });
    assert.equal(await language.inputValue(), 'powershell');
    const powershell = await pixels();

    await language.fill('csharp');
    await language.press('Tab');
    await editor.getByRole('button', { name: 'Layout JSON', exact: true }).click();
    const json = editor.getByRole('textbox', { name: 'Layout JSON', exact: true });
    assert.equal(JSON.parse(await json.inputValue()).Root.Language, 'csharp');
    const csharp = await pixels();

    await language.fill('rust');
    await language.press('Tab');
    assert.equal(JSON.parse(await json.inputValue()).Root.Language, 'rust');
    const plain = await pixels();
    await language.fill('json');
    await language.press('Tab');
    assert.equal(JSON.parse(await json.inputValue()).Root.Language, 'json');
    assert.ok(await pixels() !== plain, 'JSON should highlight the preview without TextMate.');
    assert.ok(powershell !== plain, 'PowerShell should highlight the preview.');
    assert.ok(csharp !== plain, 'C# should highlight the preview.');
    assert.ok(powershell !== csharp, 'The same source should highlight differently between languages.');
}
