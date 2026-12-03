BeforeAll {
    $ErrorActionPreference = 'Stop'
    Import-Module (Join-Path $PSScriptRoot '../output/fullscreen.psd1') -Force
}

Describe 'Cmdlet review regressions' -Tag 'Integration' {
    It 'Propagates <Protocol> to gallery and Markdown images' -ForEach @(
        @{ Protocol = 'Auto' }
        @{ Protocol = 'Kitty' }
        @{ Protocol = 'Sixel' }
        @{ Protocol = 'Inline' }
    ) {
        $definition = & (Join-Path $PSScriptRoot '../examples/MediaTabs.ps1') -DefinitionOnly -Protocol $Protocol
        $pending = [Collections.Generic.Queue[object]]::new()
        $mediaControls = [Collections.Generic.List[object]]::new()
        $pending.Enqueue($definition.Root)
        while ($pending.Count -gt 0) {
            $control = $pending.Dequeue()
            if ($control.Type -in 'Image', 'Markdown') {
                $mediaControls.Add($control)
            }
            foreach ($child in $control.Children) {
                $pending.Enqueue($child)
            }
        }
        $mediaControls | Should -HaveCount 4
        foreach ($control in $mediaControls) {
            $control.Protocol | Should -Be $Protocol
        }
        { New-TuiControl Image -Id invalid -Property @{ Protocol = 'invalid' } -ErrorAction Stop } | Should -Throw
    }

    It 'Returns independently mutable cached metadata and preserves literal and wildcard discovery' {
        $first = Get-TuiControl text
        $second = Get-TuiControl Text
        $first.Name = 'changed'
        $first.Properties[0] = 'changed'
        $first.PropertyDetails[0].Name = 'changed'
        $second.Name | Should -Be 'Text'
        $second.Properties[0] | Should -Not -Be 'changed'
        $second.PropertyDetails[0].Name | Should -Not -Be 'changed'
        @(Get-TuiControl 'NoSuch*') | Should -HaveCount 0
        { Get-TuiControl NoSuchControl -ErrorAction Stop } | Should -Throw -ErrorId 'FullscreenTuiControlNotFound*'
        @(Get-TuiControl Text, Image).Name | Should -Be @('Text', 'Image')
    }

    It 'Accepts exported shared command handlers and retains reply case-insensitivity and closures' {
        $command = Get-Command fullscreen\Invoke-Tui
        $assembly = $command.ImplementingType.Assembly
        $definition = New-TuiDefinition -Root (New-TuiControl Text -Id root -Text 'fixture') -Command @{ Id = 'save'; Label = 'Save' }
        $document = $assembly.GetType('fullscreen.Custom.TuiDocument').GetMethod('FromObject').Invoke($null, @($definition))
        $expected = 'saved from closure'
        $script = { param($tuiEvent, $state) @{ vAlUe = $expected; cLoSe = $true; sTaTe = @{ seen = $tuiEvent.Kind } } }.GetNewClosure()
        $method = $command.ImplementingType.GetMethod('CreateDispatcher', [Reflection.BindingFlags]'Static,NonPublic')
        $dispatcher = $method.Invoke($null, @($document, @{ 'SAVE:command' = $script }, $null, $null))
        $eventType = $assembly.GetType('fullscreen.Custom.TuiEvent')
        $tuiEvent = [Activator]::CreateInstance($eventType, @('save', 'Command', $null))
        $reply = $dispatcher.Invoke($tuiEvent, @{})
        $reply.Close | Should -BeTrue
        $reply.Value | Should -Be $expected
        $reply.State['seen'] | Should -Be 'Command'
        { $method.Invoke($null, @($document, @{ 'unknown:Command' = $script }, $null, $null)) } | Should -Throw '*Unknown TUI handler*'
    }

    It 'Rejects multiple monitor targets before opening a remote session or terminal' {
        { 'host-one', 'host-two' | Show-SystemMonitor -ErrorAction Stop } |
            Should -Throw -ErrorId 'FullscreenMonitorMultipleTargets*'
    }

    It 'Builds the media example with web images and inline Markdown without a fabricated path' {
        $definition = & (Join-Path $PSScriptRoot '../examples/MediaTabs.ps1') -DefinitionOnly
        $definition.Root.Children | Should -HaveCount 2
        $markdown = $definition.Root.Children[1].Children[0]
        $markdown.Type | Should -Be 'Markdown'
        $markdown.Path | Should -BeNullOrEmpty
        $markdown.Text | Should -Match '!\[Landscape\]\(https://'
    }
}
