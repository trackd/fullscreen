BeforeAll {
    Import-Module (Join-Path $PSScriptRoot '../output/fullscreen.psd1') -Force
}

Describe 'Show-CodeEditor' {
    It 'Separates caller-owned sessions and computer connections' {
        $command = Get-Command Show-CodeEditor
        $sets = @{}
        foreach ($parameterSet in $command.ParameterSets) {
            $sets[$parameterSet.Name] = @($parameterSet.Parameters | Where-Object IsMandatory | ForEach-Object Name)
        }
        $sets.RemotePath | Should -Contain 'Session'
        $sets.RemotePath | Should -Contain 'Path'
        $sets.RemoteWorkspace | Should -Contain 'Session'
        $sets.RemoteWorkspace | Should -Contain 'Workspace'
        $sets.ComputerPath | Should -Contain 'ComputerName'
        $sets.ComputerPath | Should -Contain 'Path'
        $sets.ComputerWorkspace | Should -Contain 'ComputerName'
        $sets.ComputerWorkspace | Should -Not -Contain 'Workspace'
        $command.Parameters.Credential.ParameterType | Should -Be ([System.Management.Automation.PSCredential])
        $command.Parameters.Session.ParameterType | Should -Be ([System.Management.Automation.Runspaces.PSSession])
    }

    It 'Lazily inherits imported modules, functions, aliases and registered completers' {
        $serviceType = (Get-Command Show-CodeEditor).ImplementingType.Assembly.GetType('fullscreen.Editing.PowerShellCompletionService')
        $flags = [System.Reflection.BindingFlags]'Instance, NonPublic'
        $service = [Activator]::CreateInstance($serviceType, $true)
        $modulePath = Join-Path $TestDrive 'FullscreenCompletionFixture.psm1'
        @'
$script:privateCompletionValue = 'fixture-module-state'
function Get-FullscreenCompletionModuleItem { param([string]$Name) }
Register-ArgumentCompleter -CommandName Get-FullscreenCompletionModuleItem -ParameterName Name -ScriptBlock {
    param($commandName, $parameterName, $wordToComplete)
    $script:privateCompletionValue
}
Export-ModuleMember -Function Get-FullscreenCompletionModuleItem
'@ | Set-Content -LiteralPath $modulePath
        try {
            $serviceType.GetMethod('SetCaller', $flags).Invoke($service, @([runspace]::DefaultRunspace, $ExecutionContext.SessionState.LanguageMode))
            $serviceType.GetProperty('IsInitialized', $flags).GetValue($service) | Should -BeFalse

            # Register these after configuring the service to prove that capture is deferred.
            Import-Module $modulePath -Global -Force
            function global:Get-FullscreenCompletionFunction { param([string]$Name) }
            Set-Alias -Name fseditorfixture -Value Get-FullscreenCompletionFunction -Scope Global
            $global:FullscreenCompletionValue = 'fixture-value'
            Register-ArgumentCompleter -CommandName Get-FullscreenCompletionFunction -ParameterName Name -ScriptBlock {
                param($commandName, $parameterName, $wordToComplete)
                if ($global:FullscreenCompletionValue -eq 'fixture-value' -and 'fixture-custom' -like "$wordToComplete*") {
                    $global:FullscreenCompletionValue = 'changed-in-completion-runspace'
                    'fixture-custom'
                }
            }
            Register-ArgumentCompleter -Native -CommandName fullscreen-fixture-native -ScriptBlock { 'fixture-native' }

            $serviceType.GetMethod('PrepareCallerSession', $flags).Invoke($service, @()) | Should -BeTrue
            $serviceType.GetProperty('IsInitialized', $flags).GetValue($service) | Should -BeFalse
            $complete = $serviceType.GetMethod('CompleteAsync', $flags)
            $cases = @(
                @{ Text = 'Get-FullscreenCompletionModuleI'; Expected = 'Get-FullscreenCompletionModuleItem' }
                @{ Text = 'Get-FullscreenCompletionFun'; Expected = 'Get-FullscreenCompletionFunction' }
                @{ Text = 'fseditorfix'; Expected = 'fseditorfixture' }
                @{ Text = '$FullscreenCompletionVal'; Expected = '$FullscreenCompletionValue' }
                @{ Text = 'Get-FullscreenCompletionFunction -Name fixture-'; Expected = 'fixture-custom' }
                @{ Text = 'Get-FullscreenCompletionModuleItem -Name fixture-'; Expected = 'fixture-module-state' }
                @{ Text = 'fullscreen-fixture-native fi'; Expected = 'fixture-native' }
            )
            foreach ($case in $cases) {
                $task = $complete.Invoke($service, @($case.Text, $case.Text.Length, $TestDrive, [System.Threading.CancellationToken]::None))
                $result = $task.GetAwaiter().GetResult()
                $result.CompletionMatches.CompletionText | Should -Contain $case.Expected -Because $case.Text
            }
            $serviceType.GetProperty('IsInitialized', $flags).GetValue($service) | Should -BeTrue
            $global:FullscreenCompletionValue | Should -Be 'fixture-value'
        }
        finally {
            $service.Dispose()
            Remove-Module FullscreenCompletionFixture -ErrorAction SilentlyContinue
            Remove-Item -LiteralPath Function:\Get-FullscreenCompletionFunction, Alias:\fseditorfixture, Variable:\FullscreenCompletionValue -ErrorAction SilentlyContinue
        }
    }

    It 'Completes native parameters and paths using the PowerShell host' {
        $serviceType = (Get-Command Show-CodeEditor).ImplementingType.Assembly.GetType('fullscreen.Editing.PowerShellCompletionService')
        $service = [Activator]::CreateInstance($serviceType, $true)
        $complete = $serviceType.GetMethod('CompleteAsync', [System.Reflection.BindingFlags]'Instance, NonPublic')
        $file = New-Item -ItemType File -Path (Join-Path $TestDrive 'example-file.ps1')
        try {
            $parameterText = 'Get-ChildItem -Li'
            $parameterTask = $complete.Invoke($service, @($parameterText, $parameterText.Length, $TestDrive, [System.Threading.CancellationToken]::None))
            $parameterResult = $parameterTask.GetAwaiter().GetResult()
            $parameterResult.CompletionMatches.CompletionText | Should -Contain '-LiteralPath'
            $pathText = 'Get-Item ./example-f'
            $pathTask = $complete.Invoke($service, @($pathText, $pathText.Length, $TestDrive, [System.Threading.CancellationToken]::None))
            $pathResult = $pathTask.GetAwaiter().GetResult()
            @($pathResult.CompletionMatches | Where-Object CompletionText -Like '*example-file.ps1').Count | Should -BeGreaterThan 0
        }
        finally {
            $service.Dispose()
        }
    }

    It 'Restores a completer associated with a binary module without requiring script module state' {
        Import-Module Microsoft.PowerShell.Utility
        $binaryModule = Get-Module -All -Name Microsoft.PowerShell.Commands.Utility | Select-Object -First 1
        $binaryModule.ModuleType | Should -Be 'Binary'
        $binaryModule.SessionState | Should -BeNullOrEmpty

        $sessionType = (Get-Command Show-CodeEditor).ImplementingType.Assembly.GetType('fullscreen.Editing.PowerShellCompletionSession')
        $completerType = $sessionType.GetNestedType('Completer', [System.Reflection.BindingFlags]'NonPublic')
        $completers = [Activator]::CreateInstance([System.Collections.Generic.Dictionary`2].MakeGenericType([string], $completerType))
        $constructor = $completerType.GetConstructors([System.Reflection.BindingFlags]'Instance, Public, NonPublic') |
            Where-Object { $_.GetParameters().Count -eq 2 }
        $completers.Add('Get-FullscreenBinaryFixture:Name', $constructor.Invoke(@("'binary-fixture'", $binaryModule.Name)))
        $modules = [System.Collections.Generic.Dictionary[string, System.Management.Automation.PSModuleInfo]]::new()
        $modules.Add($binaryModule.Path, $binaryModule)

        $completionRunspace = [runspacefactory]::CreateRunspace([System.Management.Automation.Runspaces.InitialSessionState]::CreateDefault2())
        $pipeline = [powershell]::Create()
        try {
            $completionRunspace.Open()
            $pipeline.Runspace = $completionRunspace
            $context = $completionRunspace.GetType().GetProperty('ExecutionContext', [System.Reflection.BindingFlags]'Instance, NonPublic').GetValue($completionRunspace)
            $restore = $sessionType.GetMethod('RestoreCompleters', [System.Reflection.BindingFlags]'Static, NonPublic')
            $restore.Invoke($null, @($context, 'CustomArgumentCompleters', $completers, $modules))
            $null = $pipeline.AddScript('function global:Get-FullscreenBinaryFixture { param([string]$Name) }').Invoke()
            $pipeline.Commands.Clear()
            $completionText = 'Get-FullscreenBinaryFixture -Name binary-'
            $completion = $pipeline.AddCommand('TabExpansion2').AddParameter('inputScript', $completionText).AddParameter('cursorColumn', $completionText.Length).Invoke()
            $completion.CompletionMatches.CompletionText | Should -Contain 'binary-fixture'
        }
        finally {
            $pipeline.Dispose()
            $completionRunspace.Dispose()
        }
    }
    It 'Separates piped text from file paths and declares its return type' {
        $command = Get-Command Show-CodeEditor
        $textSet = $command.ParameterSets | Where-Object Name -eq 'Text'
        $pathSet = $command.ParameterSets | Where-Object Name -eq 'Path'
        ($textSet.Parameters | Where-Object Name -eq 'InputObject').ValueFromPipeline | Should -BeTrue
        ($pathSet.Parameters | Where-Object Name -eq 'Path').ValueFromPipelineByPropertyName | Should -BeTrue
        ($pathSet.Parameters | Where-Object Name -eq 'Path').ValueFromPipeline | Should -BeFalse
        $command.OutputType.Type | Should -Be ([System.Management.Automation.PSObject])
        $command.Parameters['PassThru'].ParameterType | Should -Be ([switch])
        $command.Parameters['Vim'].ParameterType | Should -Be ([switch])
        $command.Parameters['KeyBindings'].ParameterType | Should -Be ([hashtable])
    }

    It 'Rejects invalid or conflicting shortcuts before opening the editor' -ForEach @(
        @{ Bindings = @{ MissingAction = 'F2' }; Message = '*Unknown editor shortcut action*' }
        @{ Bindings = @{ CommandPalette = 'F9' }; Message = '*already assigned*' }
        @{ Bindings = @{ CommandPalette = 'a' }; Message = '*Invalid or reserved editor shortcut*' }
        @{ Bindings = @{ CommandPalette = 'F12' }; Message = '*Invalid or reserved editor shortcut*' }
    ) {
        { Show-CodeEditor -KeyBindings $Bindings -ErrorAction Stop } |
            Should -Throw $Message -ErrorId 'FullscreenCodeEditorFailed*'
    }

    It 'Rejects multiple text records before starting the editor' {
        { 'first', 'second' | Show-CodeEditor -ErrorAction Stop } |
            Should -Throw '*Supply one text value*' -ErrorId 'FullscreenMultipleEditorInputs*'
    }

    It 'Rejects oversized text from the pipeline as an invalid argument' {
        $failure = $null
        try {
            ('x' * (1MB + 1)) | Show-CodeEditor -ErrorAction Stop
        }
        catch {
            $failure = $_
        }
        $failure.FullyQualifiedErrorId | Should -BeLike 'FullscreenCodeEditorFailed*'
        $failure.Exception.Message | Should -BeLike '*Editor input is limited to 1 MiB*'
        $failure.CategoryInfo.Category | Should -Be 'InvalidArgument'
    }

    It 'Resolves piped file objects as files and validates every record in the session' {
        $file = New-Item -ItemType File -Path (Join-Path $TestDrive 'example.ps1')
        $directory = New-Item -ItemType Directory -Path (Join-Path $TestDrive 'duplicate-directory')
        { $file, $directory | Show-CodeEditor -ErrorAction Stop } |
            Should -Throw '*Choose a file rather than a directory*' -ErrorId 'FullscreenCodeEditorFailed*'
    }

    It 'Deduplicates piped paths and limits a session to 16 unique files' {
        $files = 1..16 | ForEach-Object {
            [pscustomobject]@{ FullName = Join-Path $TestDrive "file$_.ps1" }
        }
        $directory = New-Item -ItemType Directory -Path (Join-Path $TestDrive 'directory')
        { (@($files[0]) * 16 + @($directory)) | Show-CodeEditor -ErrorAction Stop } |
            Should -Throw '*Choose a file rather than a directory*' -ErrorId 'FullscreenCodeEditorFailed*'
        { @($files) + @([pscustomobject]@{ FullName = Join-Path $TestDrive 'excess.ps1' }) | Show-CodeEditor -ErrorAction Stop } |
            Should -Throw '*Open at most 16 editor buffers*' -ErrorId 'FullscreenCodeEditorFailed*'
    }

    It 'Rejects non-FileSystem providers' {
        { Show-CodeEditor -LiteralPath 'Env:PATH' -ErrorAction Stop } |
            Should -Throw '*Choose literal FileSystem file paths*' -ErrorId 'FullscreenCodeEditorFailed*'
    }

    It 'Rejects a nonexistent workspace directory' {
        { Show-CodeEditor -Workspace (Join-Path $TestDrive 'missing-workspace') -ErrorAction Stop } |
            Should -Throw '*Choose an existing FileSystem workspace directory*' -ErrorId 'FullscreenCodeEditorFailed*'
    }

    It 'Resolves a bracketed directory literally as a workspace' {
        $directory = New-Item -ItemType Directory -Path (Join-Path $TestDrive '[literal]')
        { Show-CodeEditor -LiteralPath $directory.FullName -KeyBindings @{ MissingAction = 'F2' } -ErrorAction Stop } |
            Should -Throw '*Unknown editor shortcut action*' -ErrorId 'FullscreenCodeEditorFailed*'
    }

    It 'Opens the current directory as a workspace and keeps piped text separate' {
        Push-Location -LiteralPath $TestDrive
        try {
            { fedit . -KeyBindings @{ MissingAction = 'F2' } -ErrorAction Stop } |
                Should -Throw '*Unknown editor shortcut action*'
            { '.' | Show-CodeEditor -Workspace (Join-Path $TestDrive 'missing') -ErrorAction Stop } |
                Should -Throw '*Choose an existing FileSystem workspace directory*'
        }
        finally {
            Pop-Location
        }
    }

    It 'Rejects invalid <Name> during parameter binding' -ForEach @(
        @{ Name = 'line'; Arguments = @{ Line = 0 } }
        @{ Name = 'column'; Arguments = @{ Column = 0 } }
        @{ Name = 'indentation size'; Arguments = @{ IndentationSize = 17 } }
        @{ Name = 'language identifier'; Arguments = @{ Language = 'invalid language' } }
        @{ Name = 'path and text combination'; Arguments = @{ Path = 'example.ps1'; InputObject = 'text' } }
    ) {
        { Show-CodeEditor @Arguments -ErrorAction Stop } |
            Should -Throw -ExceptionType ([System.Management.Automation.ParameterBindingException])
    }

    It 'Completes known languages and themes' {
        foreach ($case in @(
            @{ Text = 'Show-CodeEditor -Language power'; Expected = 'powershell' }
            @{ Text = 'Show-CodeEditor -Theme Dark'; Expected = 'Dark Modern' }
        )) {
            $matches = [Management.Automation.CommandCompletion]::CompleteInput($case.Text, $case.Text.Length, $null).CompletionMatches
            $matches.ListItemText | Should -Contain $case.Expected
        }
    }
}
