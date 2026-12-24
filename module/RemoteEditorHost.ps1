param(
    [Parameter(Mandatory)]
    [string]$ModulePath,

    [Parameter(Mandatory)]
    [string]$Path
)

$ErrorActionPreference = 'Stop'
Import-Module -Name $ModulePath -ErrorAction Stop
Show-CodeEditor -Path $Path
