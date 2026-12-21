<#
.SYNOPSIS
Lists published fullscreen Designer extension versions.
.DESCRIPTION
Queries the public VS Code Marketplace and returns all published versions,
including pre-releases. Fails if the existing extension cannot be found.
.EXAMPLE
./.github/Get-DesignerMarketplaceVersion.ps1
.OUTPUTS
System.String
.NOTES
No Marketplace credentials are required.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$request = @{
    filters = @(@{
        criteria = @(@{ filterType = 7; value = 'trackd.fullscreen-designer' })
        pageNumber = 1
        pageSize = 1
    })
    flags = 1
} | ConvertTo-Json -Depth 8

$response = Invoke-RestMethod -Uri 'https://marketplace.visualstudio.com/_apis/public/gallery/extensionquery' -Method Post -ContentType 'application/json' -Headers @{ Accept = 'application/json;api-version=7.1-preview.1' } -Body $request
$extension = @($response.results.extensions | Where-Object { $_.extensionName -eq 'fullscreen-designer' -and $_.publisher.publisherName -eq 'trackd' })
if ($extension.Count -ne 1 -or -not $extension[0].versions.version) {
    throw 'The Marketplace did not return the existing fullscreen Designer versions.'
}
$extension[0].versions.version
