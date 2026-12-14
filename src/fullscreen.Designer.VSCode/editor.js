(() => {
    const vscode = acquireVsCodeApi();
    let editor;
    let initial;
    let version = 0;
    let pending;
    let sending = false;

    function sendNext() {
        if (sending || pending === undefined) {
            return;
        }
        sending = true;
        vscode.postMessage({ kind: 'edit', text: pending, version });
        pending = undefined;
    }

    window.addEventListener('message', ({ data }) => {
        if (data.kind === 'accepted') {
            version = data.version;
            sending = false;
            sendNext();
        } else if (data.kind === 'document') {
            version = data.version;
            sending = false;
            pending = undefined;
            if (initial) {
                initial(data.text);
                initial = undefined;
            } else {
                void editor.invokeMethodAsync('LoadWorkspaceDocument', data.text);
            }
        }
    });

    globalThis.fullscreenEditor = {
        attach(reference) {
            editor = reference;
            return new Promise(resolve => {
                initial = resolve;
                vscode.postMessage({ kind: 'ready' });
            });
        },
        update(text) {
            pending = text;
            sendNext();
        },
        copy(text) {
            vscode.postMessage({ kind: 'copy', text });
        }
    };
})();
