BeforeDiscovery {
    $manifest = Import-PowerShellDataFile (Join-Path $PSScriptRoot '../module/fullscreen.psd1')
    $commandCases = $manifest.CmdletsToExport | ForEach-Object { @{ CommandName = $_ } }
    $aliasCases = @(
        @{ AliasName = 'ftop'; CommandName = 'Show-SystemMonitor' }
        @{ AliasName = 'ffile'; CommandName = 'Show-FileManager' }
        @{ AliasName = 'fmc'; CommandName = 'Show-Commander' }
        @{ AliasName = 'fedit'; CommandName = 'Show-CodeEditor' }
        @{ AliasName = 'fobject'; CommandName = 'Show-ObjectTable' }
        @{ AliasName = 'flog'; CommandName = 'Show-LogViewer' }
        @{ AliasName = 'fgit'; CommandName = 'Show-GitManager' }
        @{ AliasName = 'fgh'; CommandName = 'Show-GitHubManager' }
        @{ AliasName = 'fado'; CommandName = 'Show-AzureDevOpsManager' }
        @{ AliasName = 'fdesign'; CommandName = 'Show-TuiDesigner' }
        @{ AliasName = 'ftui'; CommandName = 'Invoke-Tui' }
    )
}

BeforeAll {
    $manifestPath = Join-Path $PSScriptRoot '../output/fullscreen.psd1'
    Import-Module $manifestPath -Force
}

Describe 'Module exports and packaging' {
    It 'Exports exactly the documented cmdlets' {
        (Test-ModuleManifest $manifestPath).ExportedCmdlets.Count | Should -Be 18
        @(Get-Command -Module fullscreen -CommandType Cmdlet).Count | Should -Be 18
    }

    It 'Exports <CommandName> through the private assembly context' -ForEach $commandCases {
        $command = Get-Command "fullscreen\$CommandName"
        $context = [Runtime.Loader.AssemblyLoadContext]::GetLoadContext($command.ImplementingType.Assembly)
        $context.Name | Should -BeExactly 'fullscreen'
        if ($command.Parameters.ContainsKey('Theme')) {
            $command.Parameters['Minimal'].ParameterType | Should -Be ([switch])
            $line = "$CommandName -Theme "
            $completions = [Management.Automation.CommandCompletion]::CompleteInput($line, $line.Length, $null).CompletionMatches
            $completions.Count | Should -Be 20
            $completions.ListItemText | Should -Contain 'Dark Modern'
            $completions.ListItemText | Should -Contain 'Default'
            $line = "$CommandName -Theme 'Dark"
            [Management.Automation.CommandCompletion]::CompleteInput($line, $line.Length, $null).CompletionMatches.CompletionText | Should -Contain "'Dark Modern'"
        }
    }

    It 'Maps <AliasName> to <CommandName>' -ForEach $aliasCases {
        (Get-Command $AliasName).Definition | Should -Be $CommandName
    }

    It 'Supports themes and minimal mode on interactive commands' {
        @(Get-Command -Module fullscreen -CommandType Cmdlet | Where-Object { $_.Parameters.ContainsKey('Theme') }).Count | Should -Be 12
    }

    It 'Renders native Markdown with the host parser and ships no duplicate Markdig assembly' {
        $assembly = (Get-Command fullscreen\Invoke-Tui).ImplementingType.Assembly
        $view = [Activator]::CreateInstance($assembly.GetType('fullscreen.Media.MarkdownView'), [object[]]@('# Host parser fixture', '', ''))
        $renderer = $view.GetType().BaseType.Assembly.GetType('XenoAtom.Terminal.UI.Rendering.VisualSnapshotRenderer').GetMethod('Render')
        $snapshot = $renderer.Invoke($null, [object[]]@($view, 60, 10, $null))
        ($snapshot.ToMarkupLines() -join "`n") | Should -Match 'Host parser fixture'
        $parser = [AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetName().Name -eq 'Markdig.Signed' } | Select-Object -First 1
        $parser.Location | Should -Be (Join-Path $PSHOME 'Markdig.Signed.dll')
        Get-ChildItem (Join-Path $PSScriptRoot '../output/lib') -Filter '*Markdig*' -File | Should -BeNullOrEmpty
    }

    It 'Keeps removed dependencies, compatibility copies and debug symbols out of the package' {
        $assembly = (Get-Command fullscreen\Show-SystemMonitor).ImplementingType.Assembly
        $context = [Runtime.Loader.AssemblyLoadContext]::GetLoadContext($assembly)
        $forbidden = '^(SkiaSharp|libSkiaSharp|TextMateSharp|Onigwrap|Microsoft.Identity.Client|Microsoft.IdentityModel.Abstractions|XenoAtom.Terminal.Graphics|XenoAtom.Terminal.UI.Graphics|XenoAtom.Terminal.UI.Extensions.CodeEditor.TextMateSharp|Microsoft.Diagnostics\.|Microsoft.Extensions.DependencyInjection.Abstractions|Microsoft.Extensions.Logging.Abstractions|TraceReloggerLib|Dia2Lib)'
        @($context.Assemblies | Where-Object { $_.GetName().Name -match $forbidden }).Count | Should -Be 0
        $packaged = @(Get-ChildItem (Join-Path $PSScriptRoot '../output/lib') -Recurse -File)
        @($packaged | Where-Object { $_.BaseName -match $forbidden -or $_.Extension -eq '.pdb' }).Count | Should -Be 0
        @($packaged | Where-Object Name -In 'System.Memory.dll', 'System.Buffers.dll', 'System.Runtime.CompilerServices.Unsafe.dll', 'PolySharp.dll').Count | Should -Be 0
        Join-Path $PSScriptRoot '../output/lib/compat' | Should -Not -Exist
        Join-Path $PSScriptRoot '../output/lib/AzureCli.ps1' | Should -Not -Exist
    }

    It 'Uses current Azure CLI authentication parameters and rejects a missing CLI before opening a terminal' {
        $command = Get-Command fullscreen\Show-AzureDevOpsManager
        foreach ($name in 'Organization', 'Project', 'Team', 'StoryType', 'TenantId', 'ReadOnly', 'View', 'RefreshInterval', 'PageSize') {
            $command.Parameters.ContainsKey($name) | Should -BeTrue
        }
        foreach ($name in 'AccessToken', 'PersonalAccessToken', 'Interactive', 'UseAzureCli', 'ClientId', 'LoginHint') {
            $command.Parameters.ContainsKey($name) | Should -BeFalse
        }
        $originalPath = $env:PATH
        try {
            $env:PATH = ''
            { Show-AzureDevOpsManager -Organization fixture -Project fixture -ErrorAction Stop } | Should -Throw '*Azure CLI is required*'
        }
        finally { $env:PATH = $originalPath }
    }

    It 'rejects mixed pipeline targets before connecting or opening an editor or log viewer' {
        $requests = @(
            [pscustomobject]@{ Path = 'first.log'; ComputerName = 'first' }
            [pscustomobject]@{ Path = 'second.log'; ComputerName = 'second' }
        )
        { $requests | Show-CodeEditor -ErrorAction Stop } | Should -Throw -ErrorId 'FullscreenMultipleTargets*'
        { $requests | Show-LogViewer -ErrorAction Stop } | Should -Throw -ErrorId 'FullscreenMultipleTargets*'
    }

    It 'binds a layout path from a pipeline record without treating it as a definition' {
        $request = [pscustomobject]@{ FullName = Join-Path $TestDrive 'missing-layout.json' }
        { $request | Invoke-Tui -ErrorAction Stop } | Should -Throw '*missing-layout.json*'
    }

    It 'keeps target-like properties on data rows local' {
        $rows = @(
            [pscustomobject]@{ ComputerName = 'first'; Count = 1 }
            [pscustomobject]@{ ComputerName = 'second'; Count = 2 }
        )
        { $rows | Show-ObjectTable -MaximumCount 1 -ErrorAction Stop } | Should -Throw -ErrorId 'FullscreenObjectLimit*'
        { $rows | Out-Chart -MaximumCount 1 -ErrorAction Stop } | Should -Throw -ErrorId 'FullscreenChartLimit*'
        foreach ($name in 'Show-ObjectTable', 'Out-Chart') {
            $command = Get-Command -Name "fullscreen\$name"
            $command.Parameters.ComputerName.Attributes.ValueFromPipelineByPropertyName | Should -Not -Contain $true
        }
    }

    It 'Exposes the same connection types for remote-capable TUIs' {
        foreach ($name in 'Show-FileManager', 'Show-Commander', 'Show-LogViewer', 'Show-ObjectTable', 'Out-Chart', 'Invoke-Tui', 'Show-CodeEditor', 'Show-SystemMonitor') {
            $command = Get-Command -Name "fullscreen\$name"
            $command.Parameters.Session.ParameterType | Should -Be ([System.Management.Automation.Runspaces.PSSession])
            $command.Parameters.ComputerName.ParameterType | Should -Be ([string])
            $command.Parameters.Credential.ParameterType | Should -Be ([pscredential])
            $command.Parameters.ConfigurationName.ParameterType | Should -Be ([string])
        }
    }

    It 'Retains monitor parameter sets and optional table columns' {
        $command = Get-Command fullscreen\Show-SystemMonitor
        @($command.ParameterSets.Name | Sort-Object) -join ',' | Should -Be 'Computer,Local,Session'
        foreach ($name in 'Session', 'ComputerName', 'RefreshRate', 'Tree', 'Column', 'ExcludeColumn', 'NetworkColumn', 'ExcludeNetworkColumn', 'GpuColumn', 'ExcludeGpuColumn') {
            $command.Parameters.ContainsKey($name) | Should -BeTrue
        }

        $command.Parameters['Tree'].ParameterType | Should -Be ([switch])
        [Enum]::GetNames($command.Parameters['Column'].ParameterType.GetElementType()) | Should -Contain 'CpuTime'
    }

    It 'Completes Azure tab exclusions and rejects hiding all pages before authenticating' {
        $command = Get-Command fullscreen\Show-AzureDevOpsManager
        $command.Parameters['ExcludeTab'].ParameterType | Should -Be ([string[]])
        $line = 'Show-AzureDevOpsManager -ExcludeTab '
        $completionNames = [Management.Automation.CommandCompletion]::CompleteInput($line, $line.Length, $null).CompletionMatches.ListItemText
        foreach ($name in 'Boards', 'WorkItems', 'Stories', 'Tasks', 'Backlog', 'PullRequests', 'Pipelines') {
            $completionNames | Should -Contain $name
        }
        { Show-AzureDevOpsManager -Organization fixture -Project fixture -ExcludeTab Boards,WorkItems,Stories,Tasks,Backlog,PullRequests,Pipelines -ErrorAction Stop } |
            Should -Throw '*At least one tab must remain visible*'
    }

    It 'Retains the file manager path, selection and navigation parameters' {
        $command = Get-Command fullscreen\Show-FileManager
        foreach ($name in 'Path', 'ShowHidden', 'SortBy', 'Descending', 'NoPreview', 'PassThru', 'SetLocation') {
            $command.Parameters.ContainsKey($name) | Should -BeTrue
        }
    }

    It 'Remains usable after removing and re-importing the module' {
        Remove-Module fullscreen
        Import-Module $manifestPath -Force
        Get-Command fullscreen\Show-SystemMonitor | Should -Not -BeNullOrEmpty
        (Get-Help Show-SystemMonitor -Full).Synopsis | Should -Match 'system monitor'
    }
}
