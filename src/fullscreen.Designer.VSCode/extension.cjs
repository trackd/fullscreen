const vscode = require('vscode');
const { randomUUID } = require('node:crypto');
const { posix } = require('node:path');

const viewType = 'fullscreen.designer';
const maxLayoutBytes = 1024 * 1024;
const externalEditDelay = 120;
const previewScheme = 'fullscreen-powershell';

async function showPowerShell(uri, designerColumn, preserveFocus = false) {
    let document = await vscode.workspace.openTextDocument(uri);
    if (document.languageId !== 'powershell' && (await vscode.languages.getLanguages()).includes('powershell')) {
        document = await vscode.languages.setTextDocumentLanguage(document, 'powershell');
    }
    const openGroup = vscode.window.tabGroups.all.find(group => group.tabs.some(tab =>
        tab.input instanceof vscode.TabInputText && tab.input.uri.toString() === uri.toString()));
    const viewColumn = openGroup?.viewColumn ?? (designerColumn && designerColumn < vscode.ViewColumn.Nine
        ? designerColumn + 1
        : vscode.ViewColumn.Beside);
    return vscode.window.showTextDocument(document, { viewColumn, preserveFocus, preview: false });
}

function findHandler(document, key) {
    const quoted = ["'" + key.toLowerCase() + "'", '"' + key.toLowerCase() + '"'];
    for (let line = 0; line < document.lineCount; line++) {
        const text = document.lineAt(line).text.trimStart().toLowerCase();
        if (quoted.some(prefix => text.startsWith(prefix) && /^\s*=\s*\{/.test(text.slice(prefix.length)))) {
            return line;
        }
    }
    return -1;
}

function revealHandler(editor, key) {
    const line = findHandler(editor.document, key);
    if (line >= 0) {
        const range = editor.document.lineAt(line).range;
        editor.selection = new vscode.Selection(range.start, range.end);
        editor.revealRange(range, vscode.TextEditorRevealType.InCenter);
    }
}

async function openCompanion(layout, layoutName, source, designerColumn) {
    const name = layoutName.replace(/\.tui\.json$/i, '.ps1');
    if (name === layoutName || layout.scheme === 'untitled') {
        throw new Error('Save the layout as a .tui.json file before creating its companion script.');
    }
    const uri = vscode.Uri.joinPath(layout, '..', name);
    try {
        await vscode.workspace.fs.stat(uri);
    } catch (error) {
        if (error.code !== 'FileNotFound') {
            throw error;
        }
        const edit = new vscode.WorkspaceEdit();
        edit.createFile(uri, { contents: Buffer.from(source, 'utf8'), overwrite: false, ignoreIfExists: true });
        if (!await vscode.workspace.applyEdit(edit)) {
            throw new Error('VS Code could not create the companion script.');
        }
    }
    await showPowerShell(uri, designerColumn);
}

async function openLayout(uri) {
    if (!uri) {
        [uri] = await vscode.window.showOpenDialog({
            title: 'Open TUI Layout',
            filters: { 'TUI layouts': ['tui.json'] }
        }) ?? [];
    }
    if (!uri) return;
    if (!/\.tui\.json$/i.test(uri.path)) {
        await vscode.window.showErrorMessage('Choose a .tui.json file to open in fullscreen Designer.');
        return;
    }
    await vscode.commands.executeCommand('vscode.openWith', uri, viewType);
}

async function newLayout() {
    const folder = vscode.workspace.workspaceFolders?.[0]?.uri;
    const destination = await vscode.window.showSaveDialog({
        title: 'New TUI Layout',
        defaultUri: folder && vscode.Uri.joinPath(folder, 'Untitled.tui.json'),
        filters: { 'TUI layouts': ['tui.json'] }
    });
    if (!destination) return;
    const uri = /\.tui\.json$/i.test(destination.path)
        ? destination
        : destination.with({ path: destination.path.replace(/\.json$/i, '') + '.tui.json' });
    const layout = {
        Version: 1,
        Title: 'Untitled TUI',
        Root: { Id: 'root', Type: 'VStack', Spacing: 1 }
    };
    const edit = new vscode.WorkspaceEdit();
    edit.createFile(uri, {
        overwrite: false,
        contents: Buffer.from(JSON.stringify(layout, null, 2) + '\n', 'utf8')
    });
    if (!await vscode.workspace.applyEdit(edit)) {
        await vscode.window.showErrorMessage('Could not create the layout. Choose a new filename and try again.');
        return;
    }
    await openLayout(uri);
}

function activate(context) {
    const assets = vscode.Uri.joinPath(context.extensionUri, 'media');
    const previews = new Map();
    const previewChanged = new vscode.EventEmitter();
    context.subscriptions.push(
        previewChanged,
        vscode.commands.registerCommand('fullscreen.designer.newLayout', newLayout),
        vscode.commands.registerCommand('fullscreen.designer.openLayout', openLayout),
        vscode.workspace.registerTextDocumentContentProvider(previewScheme, {
            onDidChange: previewChanged.event,
            provideTextDocumentContent: uri => previews.get(uri.toString())?.source ?? ''
        }),
        vscode.window.tabGroups.onDidChangeTabs(({ closed }) => {
            for (const tab of closed) {
                if (tab.input instanceof vscode.TabInputText && tab.input.uri.scheme === previewScheme) {
                    const key = tab.input.uri.toString();
                    const preview = previews.get(key);
                    previews.delete(key);
                    if (preview) void preview.webview.postMessage({ kind: 'previewClosed' });
                }
            }
        })
    );
    context.subscriptions.push(vscode.window.registerCustomEditorProvider(viewType, {
        resolveCustomTextEditor(document, panel) {
            const webview = panel.webview;
            const layoutName = posix.basename(document.uri.path);
            const previewName = layoutName.replace(/\.tui\.json$/i, '');
            const previewUri = vscode.Uri.from({ scheme: previewScheme, path: `/${previewName}.generated.ps1`, query: randomUUID() });
            const previewKey = previewUri.toString();
            panel.iconPath = vscode.Uri.joinPath(assets, 'designer-logo.png');
            webview.options = { enableScripts: true, localResourceRoots: [assets] };
            let externalEditTimer;
            const sendDocument = (reason, requestId) => {
                clearTimeout(externalEditTimer);
                return webview.postMessage({
                    kind: reason ? 'rejected' : 'document', text: document.getText(), version: document.version, name: layoutName, reason, requestId
                });
            };
            let applying;
            const documentChanges = vscode.workspace.onDidChangeTextDocument(event => {
                if (event.document === document && event.contentChanges.length && document.getText() !== applying) {
                    clearTimeout(externalEditTimer);
                    externalEditTimer = setTimeout(() => { void sendDocument(); }, externalEditDelay);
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
                if (message.kind === 'openCSharp' && typeof message.text === 'string') {
                    const source = await vscode.workspace.openTextDocument({ language: 'csharp', content: message.text });
                    await vscode.window.showTextDocument(source, { viewColumn: vscode.ViewColumn.Beside, preview: false });
                    return;
                }
                if (message.kind === 'openHandler' && typeof message.key === 'string' && typeof message.text === 'string') {
                    try {
                        const companionName = layoutName.replace(/\.tui\.json$/i, '.ps1');
                        if (companionName !== layoutName && document.uri.scheme !== 'untitled') {
                            const companion = vscode.Uri.joinPath(document.uri, '..', companionName);
                            try {
                                await vscode.workspace.fs.stat(companion);
                                const existing = await vscode.workspace.openTextDocument(companion);
                                if (findHandler(existing, message.key) >= 0) {
                                    if (!previews.has(previewKey)) await webview.postMessage({ kind: 'previewClosed' });
                                    revealHandler(await showPowerShell(companion, panel.viewColumn), message.key);
                                    return;
                                }
                            } catch (error) {
                                if (error.code !== 'FileNotFound') throw error;
                            }
                        }
                        previews.set(previewKey, { source: message.text, webview });
                        previewChanged.fire(previewUri);
                        revealHandler(await showPowerShell(previewUri, panel.viewColumn), message.key);
                    } catch (error) {
                        void vscode.window.showErrorMessage(`fullscreen Designer: ${error.message}`);
                    }
                    return;
                }
                if (typeof message.text === 'string' && ['previewPowerShell', 'updatePowerShell', 'openCompanion'].includes(message.kind)) {
                    try {
                        if (message.kind === 'openCompanion') {
                            await openCompanion(document.uri, layoutName, message.text, panel.viewColumn);
                        } else if (message.kind === 'previewPowerShell') {
                            previews.set(previewKey, { source: message.text, webview });
                            previewChanged.fire(previewUri);
                            await showPowerShell(previewUri, panel.viewColumn, true);
                        } else if (previews.has(previewKey) && previews.get(previewKey).source !== message.text) {
                            previews.get(previewKey).source = message.text;
                            previewChanged.fire(previewUri);
                        }
                    } catch (error) {
                        void vscode.window.showErrorMessage(`fullscreen Designer: ${error.message}`);
                    }
                    return;
                }
                if (message.kind !== 'edit' || typeof message.text !== 'string' || !Number.isSafeInteger(message.requestId)) {
                    return;
                }
                const text = message.text.replace(/\r\n|\r|\n/g, document.eol === vscode.EndOfLine.CRLF ? '\r\n' : '\n');
                if (Buffer.byteLength(text, 'utf8') > maxLayoutBytes) {
                    await sendDocument('This layout exceeds the VS Code designer limit of 1 MiB in UTF-8.', message.requestId);
                    return;
                }
                if (applying !== undefined || message.version !== document.version) {
                    await sendDocument('The file changed while the designer was editing it.', message.requestId);
                    return;
                }
                const current = document.getText();
                if (current === text) {
                    await webview.postMessage({ kind: 'accepted', version: document.version, requestId: message.requestId });
                    return;
                }
                const edit = new vscode.WorkspaceEdit();
                edit.replace(document.uri, new vscode.Range(document.positionAt(0), document.positionAt(current.length)), text);
                applying = text;
                let accepted;
                try {
                    accepted = await vscode.workspace.applyEdit(edit) && document.getText() === text;
                } catch {
                    accepted = false;
                } finally {
                    applying = undefined;
                }
                if (accepted) {
                    await webview.postMessage({ kind: 'accepted', version: document.version, requestId: message.requestId });
                } else {
                    await sendDocument('VS Code could not apply the designer edit.', message.requestId);
                }
            });
            panel.onDidDispose(() => {
                clearTimeout(externalEditTimer);
                previews.delete(previewKey);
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
<meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src ${source} 'wasm-unsafe-eval'; connect-src ${source}; style-src ${source} 'unsafe-inline'; img-src ${source} data:;">
<title>fullscreen Designer</title>
<link rel="stylesheet" href="${uri('designer.css')}">
<style>:root { --designer-logo: url("${uri('designer-logo.png')}"); }</style>
</head>
<body>
<div id="app"><p class="loading" role="status">Loading fullscreen Designer…</p></div>
<script src="${uri('editor.js')}"></script>
<script src="${uri('designer-drag.js')}"></script>
<script src="${uri('designer-workspace.js')}"></script>
<script src="${uri('designer-canvas.js')}"></script>
<script type="module" src="${uri('app.mjs')}"></script>
</body>
</html>`;
        }
    }, { webviewOptions: { retainContextWhenHidden: true } }));
}

module.exports = { activate };
