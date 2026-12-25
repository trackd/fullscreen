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
            $manifestPath = (Resolve-Path (Join-Path $PSScriptRoot '../output/fullscreen.psd1')).Path
            Invoke-Command -Session $remoteSession -ScriptBlock {
                $env:PSModulePath = $PSHOME
            }
            $storeType = (Get-Command Show-CodeEditor).ImplementingType.Assembly.GetType('fullscreen.Editing.RemoteEditorStore', $true)
            $storeConstructor = $storeType.GetConstructor([System.Reflection.BindingFlags]'Instance,NonPublic', $null, @([runspace]), $null)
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

    It 'requires the remote module for direct editing and interactive setup' {
        { Show-CodeEditor -Session $remoteSession -Path $workspacePath -ErrorAction Stop } | Should -Throw '*fullscreen*remote*'
        { Show-CodeEditor -Session $remoteSession -ErrorAction Stop } | Should -Throw '*fullscreen*remote*'
        Invoke-Command -Session $remoteSession -ScriptBlock {
            [bool](Get-Command fedit -ErrorAction SilentlyContinue)
        } | Should -BeFalse
    }

    It 'lists and searches the remote workspace through PSRP' {
        Invoke-Command -Session $remoteSession -ArgumentList $manifestPath -ScriptBlock {
            param($modulePath)
            Import-Module $modulePath -Global -ErrorAction Stop
        }
        $none = [Threading.CancellationToken]::None
        [string]$resolved = $resolveWorkspace.Invoke($remoteStore, @([string]$workspacePath, $none)).GetAwaiter().GetResult()
        $snapshot = $readDirectory.Invoke($remoteStore, @($resolved, $none)).GetAwaiter().GetResult()
        $snapshot.Entries.Name | Should -Contain 'nested'
        $files = $quickOpen.Invoke($remoteStore, @($resolved, $none)).GetAwaiter().GetResult()
        $files | Should -Contain (Join-Path 'nested' 'remote-sample.ps1')
        $completion = $complete.Invoke($remoteStore, @('Get-Chil', 8, $resolved, $none)).GetAwaiter().GetResult()
        $completion.CompletionMatches.CompletionText | Should -Contain 'Get-ChildItem'
    }

    It 'resolves a direct file manager path on the remote side and releases its connection after an error' {
        $missingPath = Join-Path $workspacePath 'missing'
        $request = [pscustomobject]@{ FullName = $missingPath; Session = $remoteSession }
        { $request | Show-FileManager -ErrorAction Stop } |
            Should -Throw '*File or directory not found*'
        $remoteSession.Availability | Should -Be 'Available'
        Invoke-Command -Session $remoteSession -ScriptBlock {
            @(Get-EventSubscriber -Force | Where-Object SourceIdentifier -like 'Fullscreen.Remote.*').Count
        } | Should -Be 0
    }

    It 'binds a session and both panes from the same record' {
        $request = [pscustomobject]@{
            Session = $remoteSession
            LeftPath = $workspacePath
            RightPath = Join-Path $workspacePath 'missing'
        }
        { $request | Show-Commander -ErrorAction Stop } | Should -Throw '*existing FileSystem directory*'
        $remoteSession.Availability | Should -Be 'Available'
    }

    It 'rejects conflicting targets and credentials without a computer name' {
        { Show-Commander -Session $remoteSession -ComputerName server01 -ErrorAction Stop } |
            Should -Throw '*either Session or ComputerName*'
        { Show-LogViewer -Path 'missing.log' -Credential ([pscredential]::Empty) -ErrorAction Stop } |
            Should -Throw '*require ComputerName*'
    }

    It 'routes bare and dot invocations to the remote workspace before opening the terminal' {
        {
            Invoke-Command -Session $remoteSession -ScriptBlock {
                Show-CodeEditor -ErrorAction Stop
            } -ErrorAction Stop
        } | Should -Throw '*fedit -Session*'
        {
            Invoke-Command -Session $remoteSession -ScriptBlock {
                Show-CodeEditor -Path . -ErrorAction Stop
            } -ErrorAction Stop
        } | Should -Throw '*fedit -Session*'
    }

    It 'requires a local terminal connection for a remote file manager' {
        {
            Invoke-Command -Session $remoteSession -ArgumentList $workspacePath -ScriptBlock {
                param($directory)
                Show-FileManager -Path $directory -ErrorAction Stop
            } -ErrorAction Stop
        } | Should -Throw '*fedit -Session*'
    }

    It 'connects the installed alias without defining a remote function' {
        $remoteSession | Show-CodeEditor -ErrorAction Stop
        Show-CodeEditor -Session $remoteSession
        $remoteCommand = Invoke-Command -Session $remoteSession -ScriptBlock {
            $alias = Get-Command fedit
            $alias.ResolvedCommand.Name
            $alias.ResolvedCommand.CommandType.ToString()
            Test-Path -LiteralPath Function:\fedit
        }
        $remoteCommand[0] | Should -Be 'Show-CodeEditor'
        $remoteCommand[1] | Should -Be 'Cmdlet'
        $remoteCommand[2] | Should -BeFalse
        $remoteRunspace.Dispose()
        $remoteRunspace = $null
        @(Get-EventSubscriber -Force | Where-Object SourceIdentifier -like 'Fullscreen.Remote.*').Count | Should -Be 0
    }
}
