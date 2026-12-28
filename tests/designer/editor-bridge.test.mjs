import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import { runInNewContext } from 'node:vm';

test('a concurrent file edit preserves the designer layout until the user resolves it', async () => {
    const calls = [];
    const messages = [];
    let receive;
    const context = {
        acquireVsCodeApi: () => ({ postMessage: message => messages.push(message) }),
        window: { addEventListener: (_, listener) => { receive = data => listener({ data }); } }
    };
    const source = await readFile(new URL('../../src/fullscreen.Designer.VSCode/editor.js', import.meta.url), 'utf8');
    runInNewContext(source, context);
    const editor = context.fullscreenEditor;

    const ready = editor.attach({
        async invokeMethodAsync(method, ...args) {
            calls.push([method, ...args]);
        }
    });
    receive({ kind: 'document', version: 1, text: 'original' });
    assert.equal(await ready, 'original');

    editor.update('first edit');
    const first = messages.at(-1);
    editor.update('latest edit');
    receive({ kind: 'document', version: 2, text: 'external edit' });
    receive({ kind: 'rejected', requestId: first.requestId, version: 2, reason: 'File changed' });
    assert.equal(calls.at(-1)[0], 'ShowWorkspaceConflict');
    assert.equal(messages.at(-1), first);
    assert.ok(calls.every(([method]) => method !== 'LoadWorkspaceDocument'));

    editor.retry('latest edit');
    const retry = messages.at(-1);
    assert.equal(retry.text, 'latest edit');
    assert.equal(retry.version, 2);
    receive({ kind: 'accepted', requestId: retry.requestId, version: 3 });
    assert.equal(calls.at(-1)[0], 'ClearWorkspaceConflict');

    receive({ kind: 'previewClosed' });
    assert.deepEqual(calls.at(-1), ['ClosePowerShellPreview']);
});
