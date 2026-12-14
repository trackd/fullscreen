# Fullscreen Designer for VS Code

Install the local VSIX and use **Open With → Fullscreen Designer** on a
`.tui.json` file. Visual changes edit the current VS Code document. Use
**File → Save** to write the layout. To reopen it in the terminal designer:

```powershell
Show-TuiDesigner -Path ./your-layout.tui.json
```

The extension bundles the WASM editor for offline use. It does not execute
PowerShell or launch the generated script.

## Build a local VSIX

From the repository root, use .NET 10, Node.js and PowerShell 7 to build the
VSIX under `artifacts/vscode-designer`.

```powershell
pwsh.exe -NoProfile -File src/fullscreen.Designer.VSCode/Build-Vsix.ps1 -PreRelease
```
