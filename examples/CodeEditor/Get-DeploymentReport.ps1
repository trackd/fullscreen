<#
.SYNOPSIS
Lists deployment status for the selected environment.
.DESCRIPTION
Reads the sample deployment inventory and returns service records with their
current version, target environment and rollout status.
.PARAMETER Environment
Selects the environment to report on. Defaults to Production.
.EXAMPLE
./Get-DeploymentReport.ps1
.EXAMPLE
./Get-DeploymentReport.ps1 -Environment Staging | Show-ObjectTable
.OUTPUTS
Deployment service records.
.NOTES
Uses the sample inventory in config/deployments.json.
#>
[CmdletBinding()]
param(
    [ValidateSet('Production', 'Staging', 'Development')]
    [string]$Environment = 'Production'
)

$inventoryPath = Join-Path $PSScriptRoot 'config/deployments.json'
$deployments = Get-Content -LiteralPath $inventoryPath -Raw | ConvertFrom-Json

$deployments | Where-Object Environment -EQ $Environment
