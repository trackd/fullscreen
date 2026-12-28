(() => {
    const vscode = acquireVsCodeApi();
    let editor;
    let initial;
    let version = 0;
    let layoutName = '';
    let pending;
    let nextRequestId = 0;
    let inFlight;
    let conflicted = false;

    function sendNext(recovering = false) {
        if (conflicted || inFlight || pending === undefined) {
            return;
        }
        inFlight = { id: ++nextRequestId, recovering };
        vscode.postMessage({ kind: "edit", text: pending, version, requestId: inFlight.id });
        pending = undefined;
    }

    function showConflict(reason) {
        conflicted = true;
        void editor.invokeMethodAsync("ShowWorkspaceConflict", reason);
    }

    window.addEventListener("message", ({ data }) => {
        if (data.kind === "accepted" || data.kind === "rejected") {
            if (data.requestId !== inFlight?.id) {
                return;
            }
            const { recovering } = inFlight;
            inFlight = undefined;
            version = Math.max(version, data.version);
            if (data.kind === "rejected") {
                showConflict(data.reason);
            } else if (!conflicted) {
                if (recovering) {
                    void editor.invokeMethodAsync("ClearWorkspaceConflict");
                }
                sendNext();
            }
        } else if (data.kind === "previewClosed") {
            void editor?.invokeMethodAsync("ClosePowerShellPreview");
        } else if (data.kind === "document" && data.version >= version) {
            version = data.version;
            layoutName = data.name ?? layoutName;
            if (conflicted || inFlight || pending !== undefined) {
                showConflict("The file changed while the designer was editing it.");
            } else if (initial) {
                initial(data.text);
                initial = undefined;
            } else {
                void editor.invokeMethodAsync("LoadWorkspaceDocument", data.text);
            }
        }
    });

    globalThis.fullscreenEditor = {
        attach(reference) {
            editor = reference;
            return new Promise(resolve => {
                initial = resolve;
                vscode.postMessage({ kind: "ready" });
            });
        },
        update(text) {
            pending = text;
            sendNext();
        },
        reload() {
            conflicted = false;
            inFlight = undefined;
            pending = undefined;
            vscode.postMessage({ kind: "ready" });
        },
        retry(text) {
            if (!conflicted || inFlight) {
                return;
            }
            conflicted = false;
            pending = text;
            sendNext(true);
        },
        copy(text) {
            vscode.postMessage({ kind: "copy", text });
        },
        layoutName() {
            return layoutName;
        },
        openHandler(key, text) {
            vscode.postMessage({ kind: 'openHandler', key, text });
        },
        openCSharp(text) {
            vscode.postMessage({ kind: "openCSharp", text });
        },
        powerShell(kind, text) {
            vscode.postMessage({ kind, text });
        }
    };
})();
