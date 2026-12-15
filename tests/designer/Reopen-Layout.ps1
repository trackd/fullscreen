[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$ModulePath,

    [Parameter(Mandatory)]
    [string]$LayoutPath,

    [Parameter(Mandatory)]
    [string]$ExpectedTitle
)

$ErrorActionPreference = 'Stop'
Import-Module -Name $ModulePath
$definition = Show-TuiDesigner -Path $LayoutPath -PassThru
if ($definition.Title -cne $ExpectedTitle) {
    throw "Show-TuiDesigner returned '$($definition.Title)' instead of '$ExpectedTitle'."
}
Write-Output 'DESIGNER_ROUNDTRIP_OK'
