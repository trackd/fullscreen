# fullscreen Designer for VS Code

Install the local VSIX and use **Open With → fullscreen Designer** on a
`.tui.json` file. Visual changes edit the current VS Code document. Use
**File → Save** to write the layout. To reopen it in the terminal designer:

```powershell
Show-TuiDesigner -Path ./your-layout.tui.json
```

The extension bundles the WASM editor for offline use. It does not execute
PowerShell or launch the generated script.

Open **Templates** to browse the editable examples by category or search by
layout name, source example, or cmdlet. Operations and data layouts include sample
records so you can explore them before connecting your own data.

Use **Open PowerShell preview** to inspect live generated code in a read-only
editor beside the designer. **Open companion script** opens the sibling
`.ps1` or creates a linked scaffold if the file is absent. Save the layout
before running the companion in your terminal. You can copy new handler stubs
from the preview into the companion as the layout evolves.

Install the [Microsoft PowerShell extension](https://marketplace.visualstudio.com/items?itemName=ms-vscode.PowerShell)
for syntax highlighting and IntelliSense when editing the companion script.

## Build a local VSIX

From the repository root, use .NET 10, Node.js and PowerShell 7 to build the
VSIX under `artifacts/vscode-designer`.

```powershell
pwsh.exe -NoProfile -File src/fullscreen.Designer.VSCode/Build-Vsix.ps1 -PreRelease
```
