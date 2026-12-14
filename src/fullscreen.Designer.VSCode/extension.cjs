const vscode = require('vscode');

const viewType = 'fullscreen.designer';
const maxLayoutLength = 1024 * 1024;

function activate(context) {
    const assets = vscode.Uri.joinPath(context.extensionUri, 'media');
    context.subscriptions.push(vscode.window.registerCustomEditorProvider(viewType, {
        resolveCustomTextEditor(document, panel) {
            const webview = panel.webview;
            webview.options = { enableScripts: true, localResourceRoots: [assets] };
            const sendDocument = () => webview.postMessage({
                kind: 'document', text: document.getText(), version: document.version
            });
            let applying;
            const documentChanges = vscode.workspace.onDidChangeTextDocument(event => {
                if (event.document === document && event.contentChanges.length && document.getText() !== applying) {
                    void sendDocument();
                }
            });
            const messages = webview.onDidReceiveMessage(async message => {
                if (message.kind === 'ready') {
                    await sendDocument();
                    return;
                }
                if (message.kind === 'copy' && typeof message.text === 'string') {
                    await vscode.env.clipboard.writeText(message.text);
                    return;
                }
                if (message.kind !== 'edit' || typeof message.text !== 'string' || message.text.length > maxLayoutLength
                    || applying !== undefined || message.version !== document.version) {
                    await sendDocument();
                    return;
                }
                const text = message.text.replace(/\r\n|\r|\n/g, document.eol === vscode.EndOfLine.CRLF ? '\r\n' : '\n');
                if (document.getText() === text) {
                    await webview.postMessage({ kind: 'accepted', version: document.version });
                    return;
                }
                const edit = new vscode.WorkspaceEdit();
                edit.replace(document.uri, new vscode.Range(document.positionAt(0), document.positionAt(document.getText().length)), text);
                applying = text;
                let accepted;
                try {
                    accepted = await vscode.workspace.applyEdit(edit) && document.getText() === text;
                } finally {
                    applying = undefined;
                }
                if (accepted) {
                    await webview.postMessage({ kind: 'accepted', version: document.version });
                } else {
                    await sendDocument();
                }
            });
            panel.onDidDispose(() => {
                documentChanges.dispose();
                messages.dispose();
            });
            const uri = (...path) => webview.asWebviewUri(vscode.Uri.joinPath(assets, ...path)).toString();
            const source = webview.cspSource;
            webview.html = `<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src ${source} 'wasm-unsafe-eval'; connect-src ${source}; style-src ${source} 'unsafe-inline'; img-src data:;">
<title>Fullscreen Designer</title>
<link rel="stylesheet" href="${uri('designer.css')}">
</head>
<body>
<div id="app"><p class="loading" role="status">Loading Fullscreen Designer…</p></div>
<script src="${uri('editor.js')}"></script>
<script src="${uri('_framework', 'blazor.webassembly.js')}"></script>
</body>
</html>`;
        }
    }));
}

module.exports = { activate };
