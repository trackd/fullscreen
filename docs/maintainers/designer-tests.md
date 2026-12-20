# Designer integration tests

Run these commands from the fullscreen repository root with Node.js 24 and PowerShell 7.

```powershell
npm ci --prefix tests/designer
npx --prefix tests/designer playwright-core install chromium
```

You can set `DESIGNER_BROWSER_EXE` to an installed Edge or Chromium executable for the first two suites.

## Standalone WASM

```powershell
dotnet publish src/fullscreen.Designer.Web -c Release
npm run test:wasm --prefix tests/designer
```

Publishing needs the .NET 11 SDK and takes a few minutes, most of it optimizing the module. Set `DESIGNER_WASM_ROOT` to the published `wwwroot` directory if you choose a custom publish location. The tests cover JSON and PowerShell layout import, native preview input, bundled templates, browser draft recovery, syntax highlighting, and clipboard output.

## Renderer parity

Publish the SVG revision (`3be7910`), the full-size canvas revision
(`72629a8`), and the current viewport canvas into separate directories.
Point the environment variables at each build's published `wwwroot`.

```powershell
$env:DESIGNER_SVG_ROOT = 'path/to/svg/wwwroot'
$env:DESIGNER_FULL_CANVAS_ROOT = 'path/to/full-canvas/wwwroot'
$env:DESIGNER_WASM_ROOT = 'path/to/viewport-canvas/wwwroot'
node --test tests/designer/renderer-parity.test.mjs
```

The SVG comparison checks terminal text and cell placement. The canvas
comparison checks visible pixels at three scroll positions with a small
tolerance for rasterization differences.

## trackd/web

Build the Astro site with `FULLSCREEN_DESIGNER_DIST` pointing to the published WASM assets. Set `DESIGNER_SITE_ROOT` to the resulting static directory that contains `fullscreen/designer/index.html`.

```powershell
npm run test:web --prefix tests/designer
```

The test checks the header and documentation links, the embedded renderer, copying generated code, and the narrow layout.

## VS Code

Build a VSIX under `artifacts/vscode-designer` with the .NET 11 SDK, Node.js 24 and PowerShell 7.

```powershell
pwsh.exe -NoProfile -File src/fullscreen.Designer.VSCode/Build-Vsix.ps1 -PreRelease
```

The extension and the standalone Designer ship the same build of `src/fullscreen.Designer.Web`, so `Build-Vsix.ps1` also publishes the site that the standalone tests open. The UI is written with [NetWasm.UI](https://github.com/matengo/NetWasm.UI): `.nwui` files hold the markup and compile to C#, and `designer.bridge.mjs` holds the JavaScript. The Designer shows its VS Code features when `editor.js` has run before it.

When you update NetWasm, run the integration test below. The `PublishSite` target changes one import in NetWasm's output so that it passes the webview's security policy, and stops the build if that import is gone. NetWasm's compiler has its own [community license](https://github.com/zion-sati/netwasm), which allows unpaid open-source work like this; the runtime in the extension is MIT.

For the integration test, have a built fullscreen module available. The test requires Windows and desktop VS Code with `code.cmd` on PATH or a portable installation.

```powershell
pwsh.exe -NoProfile -File tests/designer/Run-ExtensionTest.ps1 -VsixPath artifacts/vscode-designer/fullscreen-designer-0.1.2.vsix -ModulePath path/to/fullscreen.psd1
```

Pass `-CodePath` to use a portable VS Code installation. The launcher uses an isolated profile and a copy of the contact layout. It verifies editing, template selection, undo and redo, rejected edit recovery, and saving a layout that reopens in `Show-TuiDesigner`. The test profile and saved fixture are under `artifacts/designer-tests`.

Run `npm run test:bridge --prefix tests/designer` to exercise the editor's concurrent edit handling without launching VS Code.
