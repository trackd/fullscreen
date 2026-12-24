param(
    [Parameter(Mandatory)]
    [string]$ModulePath,

    [Parameter(Mandatory)]
    [string]$Path
)

$ErrorActionPreference = 'Stop'
$fullscreenRemoteLinkTarget = $env:FULLSCREEN_REMOTE_LINK_TARGET
$env:FULLSCREEN_REMOTE_LINK_TARGET = $null
Import-Module -Name $ModulePath -ErrorAction Stop
Show-CodeEditor -Path $Path
