function Get-DeploymentReport {
    <#
    .SYNOPSIS
    Lists sample deployments for a service.
    .DESCRIPTION
    Filters the local deployment inventory. The Service parameter offers
    completion with a description for each service.
    .PARAMETER Service
    Selects a service by name. Omit to list every service.
    .EXAMPLE
    Get-DeploymentReport
    .EXAMPLE
    Get-DeploymentReport -Service Inventory | Show-ObjectTable
    .OUTPUTS
    Deployment service records.
    .NOTES
    This module only reads the included sample inventory.
    #>
    [CmdletBinding()]
    param(
        [string]$Service
    )

    $inventoryPath = Join-Path $PSScriptRoot 'config/deployments.json'
    $deployments = Get-Content -LiteralPath $inventoryPath -Raw | ConvertFrom-Json
    if ($Service) {
        $deployments | Where-Object Service -EQ $Service
    }
    else {
        $deployments
    }
}

Register-ArgumentCompleter -CommandName Get-DeploymentReport -ParameterName Service -ScriptBlock {
    param($commandName, $parameterName, $wordToComplete)

    $services = [ordered]@{
        Api = 'Public API gateway'
        Billing = 'Payments and invoices'
        Catalog = 'Product catalog'
        Identity = 'Authentication and access'
        Inventory = 'Warehouse stock levels'
        Notifications = 'Email and push delivery'
        Orders = 'Order processing'
        Search = 'Product search index'
        Shipping = 'Shipment tracking'
        Workers = 'Background job processing'
    }

    foreach ($service in $services.GetEnumerator()) {
        if ($service.Key -like "$wordToComplete*") {
            [System.Management.Automation.CompletionResult]::new(
                $service.Key, $service.Key, 'ParameterValue', $service.Value
            )
        }
    }
}

Export-ModuleMember -Function Get-DeploymentReport
