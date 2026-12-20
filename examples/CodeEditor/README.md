# Deployment report

Review the rollout status of the services in a sample deployment inventory.

## Getting started

Open the workspace from this directory.

```powershell
Show-CodeEditor -Path ./Get-DeploymentReport.ps1, ./README.md -Workspace . -Theme 'Dark Modern'
```

- Use **Ctrl+P** or **Alt+O** to open `config/deployments.json`.
- Switch tabs using **Ctrl+PageDown**.
- Toggle the Markdown preview with **F8**.
- Reclaim the editor width with **F9**.

## Review the rollout

```powershell
./Get-DeploymentReport.ps1 -Environment Production | Show-ObjectTable
```

## PowerShell completion

Import the sample command before opening the editor.

```powershell
Import-Module ./DeploymentTools.psm1
Show-CodeEditor -InputObject 'Get-DeploymentReport -Service ' -Language powershell -Line 1 -Column 31 -PassThru
```

Press **Ctrl+Space** to browse the available services and their descriptions. Use the arrow keys or mouse wheel, and press **Tab** to insert a service. Press **Ctrl+Enter** to return the edited command as text.

All deployment records are local sample data.
