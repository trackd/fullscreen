// NetWasm 0.17.1 downloads its type names twice, once ahead of time and once when it needs them. Share one response.
const load = globalThis.fetch;
let names;
globalThis.fetch = (url, options) => String(url?.url ?? url).endsWith('.type-symbols')
    ? (names ??= load(url, options)).then(response => response.clone())
    : load(url, options);
