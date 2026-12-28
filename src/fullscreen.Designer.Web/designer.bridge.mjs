// What NetWasm.UI's events do not carry (offsets, wheel, held buttons), the canvas, and calls to the host page.
let page;
const modifiers = event => (event.ctrlKey ? 1 : 0) | (event.shiftKey ? 2 : 0) | (event.altKey ? 4 : 0) | (event.metaKey ? 8 : 0);
const frameOf = event => event.target instanceof Element ? event.target.closest('.terminal-frame') : null;

globalThis.attachDesigner = (root, exports) => {
    root.replaceChildren();
    page = exports;
    for (const name of ['click', 'mousedown', 'mouseup', 'mousemove', 'mouseleave', 'wheel', 'dragstart', 'dragend', 'dragover', 'dragleave', 'drop']) {
        // designer-drag.js also listens for dragstart on the document and must run first.
        document.addEventListener(name, event => {
            const frame = frameOf(event);
            if (!frame || name === 'mouseleave' && event.target !== frame) return;
            const interactive = !frame.draggable;
            if (name === 'wheel' ? interactive : (name === 'dragover' || name === 'drop') && !interactive) event.preventDefault();
            page.pointer(name, event.offsetX, event.offsetY, event.deltaY ?? 0, event.button, event.buttons, modifiers(event));
        }, { capture: name === 'mouseleave', passive: false });
    }
    document.addEventListener('keydown', event => {
        const frame = frameOf(event);
        if (!frame) return;
        if (!frame.draggable) event.preventDefault();
        page.key(event.key, modifiers(event));
    });
    document.addEventListener('click', event => { if (event.target.matches?.('input[type=file]')) event.target.value = ''; });
};

export async function invoke(identifier, count, first, second) {
    const path = identifier.split('.');
    const name = path.pop();
    const result = await path.reduce((owner, key) => owner[key], globalThis)[name](...[first, second].slice(0, count));
    return typeof result === 'string' ? result : '';
}
export const inVsCode = () => 'fullscreenEditor' in globalThis;
let draftTimer;
let pendingDraft;

export function cancelDraft() {
    clearTimeout(draftTimer);
    pendingDraft = undefined;
}

function flushDraft() {
    if (!pendingDraft) return;
    const { key, layout } = pendingDraft;
    cancelDraft();
    try {
        localStorage.setItem(key, layout);
    } catch {
        page.call('DraftStorageFailed', '');
    }
}

export function scheduleDraft(key, layout) {
    clearTimeout(draftTimer);
    pendingDraft = { key, layout };
    draftTimer = setTimeout(flushDraft, 250);
}

window.addEventListener('pagehide', flushDraft);

export const attachEditor = () => globalThis.fullscreenEditor.attach({ async invokeMethodAsync(method, argument = '') { page.call(method, argument); } });
export const startWorkspace = () => { globalThis.fullscreenWorkspace(document.querySelector('.workspace')); };
export function draw(columns, rows, cellWidth, cellHeight, cells, graphemes) {
    const canvas = document.querySelector('.terminal-frame canvas');
    if (canvas) globalThis.fullscreenCanvas.draw(canvas, columns, rows, cellWidth, cellHeight, cells, graphemes ? graphemes.split('\0') : []);
}
export const focusPreview = () => { document.querySelector('.terminal-frame')?.focus({ preventScroll: true }); };
const files = () => [...document.querySelector('.import input[type=file]')?.files ?? []];
export const fileNames = () => files().map(file => file.name).join('\0');
export async function readFile(index, maximum) {
    const file = files()[index];
    if (file.size > maximum) return `Supplied file with size ${file.size} bytes exceeds the maximum of ${maximum} bytes.`;
    const bytes = new Uint8Array(await file.arrayBuffer());
    // Windows PowerShell saves UTF-16 by default.
    const encoding = bytes[0] === 0xff && bytes[1] === 0xfe ? 'utf-16le' : bytes[0] === 0xfe && bytes[1] === 0xff ? 'utf-16be' : 'utf-8';
    return '=' + new TextDecoder(encoding).decode(bytes);
}
export function report(error) { console.error(error); }
