// Applies DOM edits from C# and forwards events. One markup edit can own several nodes, so each id maps to a list.
const nodes = new Map();
const deferred = new Set();
let page;
let busy = false;

export function attach(root, exports) {
    nodes.set(0, [root]);
    root.replaceChildren();
    page = exports;
}
// The published module bundles its own copy of this file, so app.mjs reaches it through the page.
globalThis.attachDesigner = attach;

const modifiers = event => (event.ctrlKey ? 1 : 0) | (event.shiftKey ? 2 : 0) | (event.altKey ? 4 : 0) | (event.metaKey ? 8 : 0);

function forward(id, element, name, event) {
    if (name === 'onfiles') {
        const files = [...element.files];
        page.files(id, files.map(file => file.name).join('\0'), files.map(file => file.size).join('\0'));
    }
    else if (event instanceof MouseEvent) {
        page.pointer(id, name, event.offsetX, event.offsetY, event.deltaY ?? 0, event.button, event.buttons, modifiers(event));
    }
    else if (event instanceof KeyboardEvent) page.key(id, name, event.key, modifiers(event));
    else if (element.type === 'checkbox') page.check(id, name, element.checked);
    else {
        if (element instanceof HTMLSelectElement) element.wanted = element.value;
        page.change(id, name, element.value);
    }
}

function listen(id, name) {
    const element = nodes.get(id)[0];
    const listeners = element.designerListeners ??= {};
    if (!listeners[name]) {
        const state = listeners[name] = { handled: false, prevent: false };
        element.addEventListener(name === 'onfiles' ? 'change' : name.slice(2), event => {
            if (state.prevent) event.preventDefault();
            if (!state.handled) return;
            // Removing or focusing an element can raise events while C# is still running.
            if (busy) queueMicrotask(() => forward(id, element, name, event));
            else forward(id, element, name, event);
        });
        if (name === 'onfiles') element.addEventListener('click', () => { element.value = ''; });
    }
    return listeners[name];
}

function setAttribute(element, name, value) {
    if (name === 'value' && element instanceof HTMLSelectElement) {
        element.wanted = value ?? '';
        deferred.add(element);
    }
    else if (name === 'value' && (element instanceof HTMLInputElement || element instanceof HTMLTextAreaElement)) element.value = value ?? '';
    else if (name === 'checked' && element instanceof HTMLInputElement) element.checked = value !== null;
    else if (value === null) element.removeAttribute(name);
    else element.setAttribute(name, value);
}

export function apply(edits, text) {
    const strings = text.split('\0');
    busy = true;
    try {
        for (let index = 0; index < edits.length; index += 4) {
            const id = edits[index + 1], first = edits[index + 2], second = edits[index + 3];
            switch (edits[index]) {
                case 1: nodes.set(id, [document.createElement(strings[first])]); break;
                case 2: nodes.set(id, [document.createTextNode(strings[first])]); break;
                case 3: {
                    const template = document.createElement('template');
                    template.innerHTML = strings[first];
                    nodes.set(id, [...document.importNode(template.content, true).childNodes]);
                    break;
                }
                case 4: {
                    const parent = nodes.get(first)[0];
                    const before = second ? nodes.get(second)[0] : null;
                    for (const node of nodes.get(id)) parent.insertBefore(node, before);
                    if (parent instanceof HTMLSelectElement && parent.wanted !== undefined) deferred.add(parent);
                    break;
                }
                case 5: nodes.get(id)[0].data = strings[first]; break;
                case 6: setAttribute(nodes.get(id)[0], strings[first], second < 0 ? null : strings[second]); break;
                case 7: listen(id, strings[first]).handled = true; break;
                case 8: listen(id, strings[first]).prevent = second === 1; break;
                case 9:
                    if (first) for (const node of nodes.get(id)) node.remove();
                    nodes.delete(id);
                    break;
            }
        }
        for (const select of deferred) select.value = select.wanted;
    } finally {
        deferred.clear();
        busy = false;
    }
}

// What Blazor passes for a DotNetObjectReference. Every method the Designer exposes takes at most one string.
const component = id => ({ async invokeMethodAsync(method, argument = '') { page.call(id, method, argument); } });

export async function invoke(identifier, json) {
    const args = JSON.parse(json).map(value => value?.component !== undefined ? component(value.component) : value?.element === undefined ? value : nodes.get(value.element)?.[0]);
    const path = identifier.split('.');
    const name = path.pop();
    const result = await path.reduce((owner, key) => owner[key], globalThis)[name](...args);
    return typeof result === 'string' ? '=' + result : '';
}

export function draw(canvas, columns, rows, cellWidth, cellHeight, cells, graphemes) {
    globalThis.fullscreenCanvas.draw(nodes.get(canvas)[0], columns, rows, cellWidth, cellHeight, cells, graphemes ? graphemes.split('\0') : []);
}

export function focus(id, preventScroll) {
    busy = true;
    try { nodes.get(id)?.[0].focus({ preventScroll }); } finally { busy = false; }
}

export async function readFile(id, index) {
    const bytes = new Uint8Array(await nodes.get(id)[0].files[index].arrayBuffer());
    let binary = '';
    for (let start = 0; start < bytes.length; start += 32768) binary += String.fromCharCode(...bytes.subarray(start, start + 32768));
    return btoa(binary);
}

export function report(error) { console.error(error); }
