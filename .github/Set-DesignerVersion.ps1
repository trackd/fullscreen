#Requires -Version 7.0
<#
.SYNOPSIS
Updates the VS Code Designer extension version.
.DESCRIPTION
Changes the version field of the extension manifest while preserving its formatting.
.PARAMETER Version
The three-component release version.
.PARAMETER Path
The extension manifest path.
.EXAMPLE
./.github/Set-DesignerVersion.ps1 -Version 0.1.7
.OUTPUTS
None.
.NOTES
The script updates the manifest in place.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [version]$Version,

    [string]$Path = (Join-Path $PSScriptRoot '../src/fullscreen.Designer.VSCode/package.json')
)

$ErrorActionPreference = 'Stop'
$content = Get-Content -LiteralPath $Path -Raw
$pattern = [regex]::new('(?m)^(\s*"version"\s*:\s*")[^"]+("\s*,?\s*)$')
if ($pattern.Matches($content).Count -ne 1 -or $Version.Build -lt 0 -or $Version.Revision -ne -1) {
    throw "Expected one version declaration in $Path and a three-component extension version."
}
$updated = $pattern.Replace($content, { param($match) "$($match.Groups[1].Value)$Version$($match.Groups[2].Value)" })
[IO.File]::WriteAllText([IO.Path]::GetFullPath($Path), $updated)
