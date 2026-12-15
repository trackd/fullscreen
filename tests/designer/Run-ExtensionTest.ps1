[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$VsixPath,

    [Parameter(Mandatory)]
    [string]$ModulePath,

    [Parameter()]
    [string]$CodePath
)

$ErrorActionPreference = 'Stop'
$vsix = (Resolve-Path -LiteralPath $VsixPath).Path
$env:DESIGNER_MODULE = (Resolve-Path -LiteralPath $ModulePath).Path
if ($CodePath) {
    $codeExe = (Resolve-Path -LiteralPath $CodePath).Path
    $codeCli = Join-Path (Split-Path $codeExe) 'bin/code.cmd'
}
else {
    $codeCli = (Get-Command code.cmd -ErrorAction Stop).Source
    $codeExe = Join-Path (Split-Path (Split-Path $codeCli)) 'Code.exe'
}
$testId = [guid]::NewGuid().ToString('N').Substring(0, 8)
$testRoot = New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot "../../artifacts/designer-tests/$testId")
$profile = Join-Path $testRoot.FullName 'profile'
$userSettings = New-Item -ItemType Directory -Force -Path (Join-Path $profile 'User')
[ordered]@{
    'workbench.startupEditor' = 'none'
    'workbench.tips.enabled' = $false
    'workbench.editorAssociations' = @{ '*.tui.json' = 'fullscreen.designer' }
    'update.mode' = 'none'
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $userSettings.FullName 'settings.json') -Encoding utf8
$extensions = Join-Path $testRoot.FullName 'extensions'
$workspace = New-Item -ItemType Directory -Path (Join-Path $testRoot.FullName 'workspace')
$env:DESIGNER_VSCODE_LAYOUT = Join-Path $workspace.FullName 'contact.tui.json'
$fixture = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'contact.tui.json')
[IO.File]::WriteAllText($env:DESIGNER_VSCODE_LAYOUT, ($fixture -replace '\r?\n', "`r`n"))
[IO.File]::WriteAllText((Join-Path $workspace.FullName 'recovery-check.txt'), 'Switching tabs must preserve recovery state.')

& $codeCli --user-data-dir $profile --extensions-dir $extensions --install-extension $vsix
if ($LASTEXITCODE -ne 0) {
    throw 'VS Code could not install the test VSIX.'
}

$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
$listener.Start()
try {
    $port = $listener.LocalEndpoint.Port
}
finally {
    $listener.Stop()
}
$env:DESIGNER_VSCODE_CDP = "http://127.0.0.1:$port"
$arguments = @(
    '--user-data-dir', ('"{0}"' -f $profile),
    '--extensions-dir', ('"{0}"' -f $extensions),
    '--remote-debugging-address=127.0.0.1', "--remote-debugging-port=$port",
    '--disable-workspace-trust', '--disable-telemetry', '--skip-welcome', '--skip-release-notes', '--locale=en', '--verbose',
    '--new-window', ('"{0}"' -f $workspace.FullName), ('"{0}"' -f $env:DESIGNER_VSCODE_LAYOUT)
)
$instance = Start-Process -FilePath $codeExe -ArgumentList $arguments -WorkingDirectory $workspace.FullName -WindowStyle Hidden -PassThru -RedirectStandardError (Join-Path $testRoot.FullName 'vscode-stderr.log') -RedirectStandardOutput (Join-Path $testRoot.FullName 'vscode-stdout.log')
try {
    $deadline = (Get-Date).AddSeconds(45)
    while ($true) {
        try {
            $targets = Invoke-RestMethod "$env:DESIGNER_VSCODE_CDP/json/list" -TimeoutSec 1
            if ($targets.url -match '/workbench/workbench\.html$') {
                break
            }
        }
        catch {
            # The endpoint is unavailable until Electron starts listening.
        }
        if ($instance.HasExited -or (Get-Date) -ge $deadline) {
            throw "The isolated VS Code workbench did not start. Logs: $($testRoot.FullName)"
        }
        Start-Sleep -Milliseconds 250
    }

    node --test --test-force-exit (Join-Path $PSScriptRoot 'extension.test.mjs')
    if ($LASTEXITCODE -ne 0) {
        throw 'The VS Code extension integration test failed.'
    }
}
finally {
    if (!$instance.HasExited) {
        Stop-Process -InputObject $instance
    }
}
