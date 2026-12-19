// NetWasm imports its adapter from a blob, which the webview's security policy blocks.
// Import the packaged file, which has the same content, instead of allowing blob scripts.
import { readFile, readdir, writeFile } from 'node:fs/promises';
const folder = process.argv[2] + '/';
const call = 'importModule:e=>import(e)';
const matches = [];
for (const name of await readdir(folder)) {
    if (!name.endsWith('.mjs')) continue;
    const text = await readFile(folder + name, 'utf8');
    for (let count = text.split(call).length - 1; count > 0; count--) matches.push([name, text]);
}
if (matches.length !== 1) throw new Error(`Expected one adapter import in the NetWasm runtime, found ${matches.length}.`);
const [[name, text]] = matches;
await writeFile(folder + name, text.replace(call, 'importModule:()=>import("./Designer.raw-adapter.mjs")'));
