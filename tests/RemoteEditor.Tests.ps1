BeforeAll {
    Import-Module (Join-Path $PSScriptRoot '../output/fullscreen.psd1') -Force
}

Describe 'Remote editor session' -Skip:(-not $IsWindows) {
    BeforeAll {
        $pipeName = 'FullscreenEditorTest' + [guid]::NewGuid().ToString('N')
        $helper = Start-Process -FilePath (Join-Path $PSHOME 'pwsh.exe') -ArgumentList @('-NoProfile', '-NoExit', '-CustomPipeName', $pipeName) -WindowStyle Hidden -PassThru
        $remoteRunspace = $null
        $remoteStore = $null
        try {
            $connection = [System.Management.Automation.Runspaces.NamedPipeConnectionInfo]::new($pipeName, 10000)
            $remoteRunspace = [runspacefactory]::CreateRunspace($connection)
            $remoteRunspace.Open()
            $constructor = [System.Management.Automation.Runspaces.PSSession].GetConstructors([System.Reflection.BindingFlags]'Instance,NonPublic')[0]
            $remoteSession = $constructor.Invoke(@($remoteRunspace))
            $storeType = (Get-Command Show-CodeEditor).ImplementingType.Assembly.GetType('fullscreen.Editing.RemoteEditorStore', $true)
            $storeConstructor = $storeType.GetConstructors([System.Reflection.BindingFlags]'Instance,Public,NonPublic')[0]
            $remoteStore = $storeConstructor.Invoke(@($remoteRunspace))
            $flags = [System.Reflection.BindingFlags]'Instance,NonPublic'
            $resolveWorkspace = $storeType.GetMethod('ResolveWorkspaceAsync', $flags)
            $readDirectory = $storeType.GetMethod('ReadDirectoryAsync', $flags)
            $quickOpen = $storeType.GetMethod('QuickOpenAsync', $flags)
            $complete = $storeType.GetMethod('CompleteAsync', $flags)
            $workspacePath = Join-Path $TestDrive 'workspace'
            $null = New-Item -ItemType Directory -Path (Join-Path $workspacePath 'nested') -Force
            [System.IO.File]::WriteAllText((Join-Path $workspacePath 'nested/remote-sample.ps1'), 'Get-Process')
        }
        catch {
            if ($remoteStore) { $remoteStore.Dispose() }
            if ($remoteRunspace) { $remoteRunspace.Dispose() }
            if (-not $helper.HasExited) { Stop-Process -Id $helper.Id -Force }
            $helper.Dispose()
            throw
        }
    }

    AfterAll {
        if ($remoteStore) { $remoteStore.Dispose() }
        if ($remoteRunspace) { $remoteRunspace.Dispose() }
        if ($helper -and -not $helper.HasExited) { Stop-Process -Id $helper.Id -Force }
        if ($helper) { $helper.Dispose() }
    }

    It 'lists and searches the remote workspace through PSRP' {
        $none = [Threading.CancellationToken]::None
        [string]$resolved = $resolveWorkspace.Invoke($remoteStore, @([string]$workspacePath, $none)).GetAwaiter().GetResult()
        $snapshot = $readDirectory.Invoke($remoteStore, @($resolved, $none)).GetAwaiter().GetResult()
        $snapshot.Entries.Name | Should -Contain 'nested'
        $files = $quickOpen.Invoke($remoteStore, @($resolved, $none)).GetAwaiter().GetResult()
        $files | Should -Contain (Join-Path 'nested' 'remote-sample.ps1')
        $completion = $complete.Invoke($remoteStore, @('Get-Chil', 8, $resolved, $none)).GetAwaiter().GetResult()
        $completion.CompletionMatches.CompletionText | Should -Contain 'Get-ChildItem'
    }

    It 'does not replace an existing remote fedit command' {
        Invoke-Command -Session $remoteSession -ScriptBlock { Set-Item -Path Function:\global:fedit -Value { 'existing' } }
        try {
            { Show-CodeEditor -Session $remoteSession -ErrorAction Stop } | Should -Throw '*already exists*'
            Invoke-Command -Session $remoteSession -ScriptBlock { fedit } | Should -Be 'existing'
            @(Get-EventSubscriber -Force | Where-Object SourceIdentifier -like 'Fullscreen.RemoteEdit.*').Count | Should -Be 0
        }
        finally {
            Invoke-Command -Session $remoteSession -ScriptBlock { Remove-Item -LiteralPath Function:\fedit }
        }
    }

    It 'prepares fedit in the existing session and removes subscriptions when it closes' {
        Show-CodeEditor -Session $remoteSession
        Show-CodeEditor -Session $remoteSession
        $remoteCommand = Invoke-Command -Session $remoteSession -ScriptBlock { (Get-Command fedit).CommandType }
        [int]$remoteCommand | Should -Be ([int][System.Management.Automation.CommandTypes]::Function)
        @(Get-EventSubscriber -Force | Where-Object SourceIdentifier -like 'Fullscreen.RemoteEdit.*').Count | Should -Be 2
        $remoteRunspace.Dispose()
        $remoteRunspace = $null
        @(Get-EventSubscriber -Force | Where-Object SourceIdentifier -like 'Fullscreen.RemoteEdit.*').Count | Should -Be 0
    }
}
