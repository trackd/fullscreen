---
document type: cmdlet
external help file: fullscreen.dll-Help.xml
HelpUri: https://x64.se/fullscreen/cmdlets/invoke-tui/
Locale: en-US
Module Name: fullscreen
ms.date: 10-28-2026
PlatyPS schema version: 2024-05-01
title: Invoke-Tui
---

# Invoke-Tui

## SYNOPSIS

Run a custom fullscreen TUI from a native PowerShell definition, JSON or PSD1 file.

## SYNTAX

### Definition (Default)

```
Invoke-Tui [-Definition] <psobject> [-State <hashtable>] [-Handler <hashtable>] [-OnEvent <scriptblock>]
 [-OnTick <scriptblock>] [-TickInterval <int>] [-ChartRenderer <ChartRenderer>] [-Theme <Object>] [-Minimal]
 [-Session <PSSession>] [-ComputerName <string>] [-Credential <pscredential>]
 [-ConfigurationName <string>] [<CommonParameters>]
```

### Path

```
Invoke-Tui [-Path] <string> [-State <hashtable>] [-Handler <hashtable>] [-OnEvent <scriptblock>] [-OnTick <scriptblock>]
 [-TickInterval <int>] [-ChartRenderer <ChartRenderer>] [-Theme <Object>] [-Minimal]
 [-Session <PSSession>] [-ComputerName <string>] [-Credential <pscredential>]
 [-ConfigurationName <string>] [<CommonParameters>]
```

## ALIASES

ftui


## DESCRIPTION

Runs a validated TUI definition with shared state and optional event/tick handlers.
Bound controls read and update the supplied state. Handlers can request closure
and return a result; see the callback parameters for their contracts.

Local callbacks run on the UI thread. Keep them short, avoid host output, and use
background jobs for sustained work. Runtime objects belong in State rather than
saved layout files. See the custom TUI guide for commands, trees, linked charts,
styling and export workflows.

For a direct remote invocation, use Session or ComputerName from the local prompt. The target loads Path and runs the supplied handlers. Use serializable state and refer to variables available on the target.

For `Invoke-Tui` inside `Enter-PSSession`, install fullscreen on both computers and run `fedit -Session $session` locally before entering. The UI runs locally and handlers execute in the remote session. Use serializable state. Image, file-backed Markdown, FileBrowser, FileCommander, PerformanceMonitor, UserList and Spectre controls require a local invocation.

## EXAMPLES

### Example 1: Run a saved layout

The layout file is data; no embedded script executes.

```powershell
New-TuiDefinition -Title 'Saved tool' | Export-TuiDefinition -Path ./tool.tui.json -Script:$false -Force
Invoke-Tui -Path ./tool.tui.json -Theme 'Dark Modern'
```

### Example 2: Return a native object from a handler

Handlers emit one reply hashtable. Value preserves the returned object.

```powershell
$layout = New-TuiDefinition -Title 'Your name'
$result = $layout | Invoke-Tui -OnEvent {
    param($tuiEvent, $state)
    if ($tuiEvent.Id -eq 'submit' -and $tuiEvent.Kind -eq 'Click') {
        @{ Close = $true; Value = [pscustomobject]@{ Name = $state.name } }
    }
}
if (-not $result.Cancelled) { $result.Value }
```

### Example 3: Refresh bound display state

Keep tick handlers short; the display binds to state keys.

```powershell
$layout = New-TuiDefinition -Title 'Clock' -Root @{
    Id = 'clock'; Type = 'Text'; Bind = 'now'
}
$layout | Invoke-Tui -Minimal -TickInterval 1000 -OnTick {
    param($tuiEvent, $state)
    @{ State = @{ now = (Get-Date).ToString('T') } }
}
```

### Example 4: Use a remote target

```powershell
$session = New-PSSession -HostName server01 -UserName admin
try {
    [pscustomobject]@{ Session = $session; Path = '/opt/tools/status.tui.json' } | Invoke-Tui
}
finally {
    Remove-PSSession -Session $session
}
```

## PARAMETERS

### -Handler

Map control events to scriptblocks, for example `@{ 'save:Click' = { param($tuiEvent, $state) ... } }`.
Keys are case-insensitive and validated against the layout before opening a terminal.
Use `:Start` and `:Tick` for lifecycle handlers. A matching entry replaces OnEvent
or OnTick for that event; unmatched events use those callbacks as before.
Handlers share the same state, reply contract and UI thread as OnEvent.

```yaml
Type: System.Collections.Hashtable
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -ChartRenderer

Select Auto (Sixel with native fallback), Sixel, Native or Regis (experimental
Contour vectors). Applies to charts throughout the custom TUI.

```yaml
Type: fullscreen.Charts.ChartRenderer
DefaultValue: Auto
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues:
- Auto
- Sixel
- Native
- Regis
HelpMessage: ''
```

### -Definition

One version-1 hashtable, PSCustomObject or JSON string.
Can be passed through the pipeline.
Mutually exclusive with Path.
No runtime assembly-qualified types are accepted in saved documents.

```yaml
Type: System.Management.Automation.PSObject
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: Definition
  Position: 0
  IsRequired: true
  ValueFromPipeline: true
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Minimal

Hide the custom application title, status and footer while keeping its layout visible.
F4 toggles this presentation during the session; existing view shortcuts remain available.

```yaml
Type: System.Management.Automation.SwitchParameter
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -OnEvent

Script block receiving param($tuiEvent, $state).
Event contains Id, Kind and Value. Kinds include Start, Change, Click, Selection,
Submit and Close; use Get-TuiControl to see each control's supported events.
Start has an empty Id. Menu Click events identify the selected action in Value;
ordinary button Click events have a null Value.
Mutate state directly or return one hashtable with State updates, Close and optional Value.
Other success-stream output is rejected.
Handlers execute only in Invoke-Tui, never in the designer preview.

```yaml
Type: System.Management.Automation.ScriptBlock
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -OnTick

Optional periodic script block receiving param($tuiEvent, $state), with Kind Tick.
Uses the same response contract as OnEvent. Keep the script short so the display remains responsive.

```yaml
Type: System.Management.Automation.ScriptBlock
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Path

Literal PSD1 or JSON/JSONC layout file. PSD1 files are parsed as data without executing code.
LiteralPath is an alias.
Mutually exclusive with Definition.

```yaml
Type: System.String
DefaultValue: ''
SupportsWildcards: false
Aliases:
- LiteralPath
- FullName
- PSPath
ParameterSets:
- Name: Path
  Position: 0
  IsRequired: true
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -State

Initial hashtable values overriding definition State.
State is copied into app-owned storage; inputs with Bind populate missing keys.

```yaml
Type: System.Collections.Hashtable
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Theme

Choose a built-in theme or customize the controls in your layout with a color hashtable. Tab completes built-in names. Defaults to the current fullscreen colors.

For example, `-Theme @{ Base = 'Monokai'; Accent = '#58d5e6'; Panel = '#272822' }` changes the accent and panel colors in the TUI.

Unspecified colors inherit from Base (Default when omitted). Overrides accept #RGB or #RRGGBB. Use `(Get-FullscreenTheme Monokai).Colors` to discover the editable color names.

```yaml
Type: System.Object
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -TickInterval

Minimum periodic callback and chart-sampling interval in milliseconds, 16–60000,
default 250. Tick callbacks use Handler[':Tick'] when supplied, otherwise OnTick.
Without either callback, chart sampling still runs at this interval.

```yaml
Type: System.Int32
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Session

An open PowerShell session created over SSH or WinRM. Fullscreen must be available on both computers. The command renders locally and leaves the session open. Specify either Session or ComputerName.

```yaml
Type: System.Management.Automation.Runspaces.PSSession
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: Definition
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
- Name: Path
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -ComputerName

A WinRM target. Fullscreen creates a temporary PowerShell session and removes it when the command finishes. Specify either ComputerName or Session.

```yaml
Type: System.String
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: Definition
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
- Name: Path
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Credential

Optional credential for ComputerName. The default is the current identity. Use Session for SSH authentication.

```yaml
Type: System.Management.Automation.PSCredential
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: Definition
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
- Name: Path
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -ConfigurationName

WinRM endpoint for ComputerName. Defaults to PowerShell.7. The endpoint must support the installed version of Fullscreen.

```yaml
Type: System.String
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: Definition
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
- Name: Path
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### CommonParameters

This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable,
-InformationAction, -InformationVariable, -OutBuffer, -OutVariable, -PipelineVariable,
-ProgressAction, -Verbose, -WarningAction, and -WarningVariable. For more information, see
[about_CommonParameters](https://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

### System.Management.Automation.PSObject

One version-1 definition. Handlers are supplied separately as scriptblocks.

## OUTPUTS

### System.Management.Automation.PSObject

A native PowerShell object with State, Value, Cancelled and LastEvent. Value preserves the object returned by the handler.

## NOTES

## RELATED LINKS

- [fullscreen documentation](https://github.com/trackd/fullscreen)

- [Custom TUI guide](https://github.com/trackd/fullscreen/blob/main/docs/guides/custom-tuis.md)
