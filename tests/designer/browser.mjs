import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { extname, resolve, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright-core';

export const repo = fileURLToPath(new URL('../..', import.meta.url));

export async function serve(t, directory) {
    const root = resolve(directory);
    await readFile(resolve(root, 'index.html'));
    const mimeTypes = {
        '.css': 'text/css', '.html': 'text/html', '.js': 'text/javascript',
        '.json': 'application/json', '.mjs': 'text/javascript', '.wasm': 'application/wasm'
    };
    const server = createServer(async (request, response) => {
        try {
            let path = decodeURIComponent(new URL(request.url, 'http://localhost').pathname);
            if (path.endsWith('/')) path += 'index.html';
            const file = resolve(root, '.' + path);
            if (!file.startsWith(root + sep)) {
                response.writeHead(404).end();
                return;
            }
            const contents = await readFile(file);
            response.writeHead(200, {
                'Content-Type': mimeTypes[extname(file)] ?? 'application/octet-stream',
                'Cache-Control': 'no-store'
            }).end(contents);
        } catch {
            response.writeHead(404).end();
        }
    });
    t.after(() => new Promise(resolve => {
        server.close(resolve);
        server.closeAllConnections();
    }));
    await new Promise((resolve, reject) => {
        server.once('error', reject);
        server.listen(0, '127.0.0.1', resolve);
    });
    return 'http://127.0.0.1:' + server.address().port;
}

export async function openBrowser(t, origin) {
    const browser = await chromium.launch({ executablePath: process.env.DESIGNER_BROWSER_EXE || undefined });
    t.after(() => browser.close());
    const context = await browser.newContext({ viewport: { width: 1440, height: 980 } });
    await context.grantPermissions(['clipboard-read', 'clipboard-write'], { origin });
    return context.newPage();
}

export async function readFrame(locator) {
    return locator.locator('.terminal-frame-text').textContent();
}

export async function readFramePixels(locator) {
    return locator.locator('canvas').evaluate(canvas => canvas.toDataURL());
}

export async function readFrameSize(locator) {
    return locator.locator('canvas').evaluate(canvas => [canvas.clientWidth, canvas.clientHeight]);
}

export function normalizeLines(text) {
    return text.replaceAll('\r\n', '\n');
}
