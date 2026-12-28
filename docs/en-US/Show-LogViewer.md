---
document type: cmdlet
external help file: fullscreen.dll-Help.xml
HelpUri: https://x64.se/fullscreen/cmdlets/show-logviewer/
Locale: en-US
Module Name: fullscreen
ms.date: 10-28-2026
PlatyPS schema version: 2024-05-01
title: Show-LogViewer
---

# Show-LogViewer

## SYNOPSIS

Browse and follow text or JSON log files in a fullscreen table.

## SYNTAX

### Path (Default)

```
Show-LogViewer [-Path] <string[]> [-Follow] [-MaximumCount <int>] [-PollInterval <int>]
 [-MinimumLevel <LogLevel>] [-Filter <string>] [-Theme <Object>] [-Minimal]
 [-Session <PSSession>] [-ComputerName <string>] [-Credential <pscredential>]
 [-ConfigurationName <string>] [<CommonParameters>]
```

### LiteralPath

```
Show-LogViewer -LiteralPath <string[]> [-Follow] [-MaximumCount <int>] [-PollInterval <int>]
 [-MinimumLevel <LogLevel>] [-Filter <string>] [-Theme <Object>] [-Minimal]
 [-Session <PSSession>] [-ComputerName <string>] [-Credential <pscredential>]
 [-ConfigurationName <string>] [<CommonParameters>]
```

## ALIASES

flog


## DESCRIPTION

Opens up to 64 UTF-8 text or JSON log files in a fullscreen viewer that merges
entries by timestamp and colors them by severity. Common JSON and Serilog compact
fields and ISO timestamp prefixes are recognized; entries without a timestamp use
their arrival time, and malformed JSON and unknown severities stay visible as
plain entries.

Search with / or a column filter, choose minimum severity with L, and inspect
the source and raw entry with Enter. Space bookmarks entries and B shows only
bookmarks. F toggles following new entries; Q closes the viewer.

Supports following growing files and detecting rotation. Reads and retained
entries are bounded; oversized lines are truncated.

For a direct remote invocation, use Session or ComputerName from the local prompt. The target session expands wildcards and follows the selected logs.

For `flog` inside `Enter-PSSession`, install fullscreen on both computers and run `fedit -Session $session` locally before entering. The remote reader follows files and sends parsed entries to the local viewer.

## EXAMPLES

### Example 1: Browse existing log files

Path supports FileSystem wildcards.

```powershell
Show-LogViewer -Path ./logs/*.log
```

### Example 2: Follow warnings and errors

The viewer retains bounded recent entries and detects rotation.

```powershell
Show-LogViewer -LiteralPath ./app.log -Follow -MinimumLevel Warning -MaximumCount 20000
```

### Example 3: Pass native file objects

LiteralPath accepts FileInfo arrays without wildcard expansion.

```powershell
$files = Get-ChildItem -Path ./logs -Filter '*.log' -File
Show-LogViewer -LiteralPath $files -Filter timeout -Minimal -Theme Monokai
```

### Example 4: Use a remote target

```powershell
$session = New-PSSession -HostName server01 -UserName admin
try {
    flog -Session $session -Path /var/log/*.log -Follow
}
finally {
    Remove-PSSession -Session $session
}
```

## PARAMETERS

### -Filter

Initial case-insensitive filter across table cells. Plain text matches substrings;
`regex:^error.*timeout` uses a regular expression and `wildcard:*timeout*` uses
`*` (any characters) and `?` (one character). The interactive `/` filter supports
the same prefixes. Invalid regex patterns display an error and can be edited;
regular expression matching has a 50 ms timeout.
Slash edits it inside the UI.

```yaml
Type: System.String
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

### -Follow

Keep polling for appended lines and file rotation.
Initially scrolls to the newest entry; F toggles tail scrolling.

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

### -LiteralPath

Exact filesystem paths without wildcard expansion. Pipe FileInfo objects to bind FullName or PSPath.
With Follow, missing files are retried.

```yaml
Type: System.String[]
DefaultValue: ''
SupportsWildcards: false
Aliases:
- PSPath
- FullName
ParameterSets:
- Name: LiteralPath
  Position: Named
  IsRequired: true
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -MaximumCount

Maximum retained entries across all files, default 10000.
Oldest arrival entries are evicted as new entries arrive.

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

### -Minimal

Hide surrounding navigation, summaries and help bars while retaining the log table.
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

### -MinimumLevel

Initial minimum severity.
Trace, Debug, Information, Warning, Error, Critical or Unknown.
Unknown entries remain visible at every threshold.

```yaml
Type: fullscreen.Logs.LogLevel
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

One or more filesystem log paths, supporting PowerShell wildcards.
Choose at most 64 resolved files.

```yaml
Type: System.String[]
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: Path
  Position: 0
  IsRequired: true
  ValueFromPipeline: true
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -PollInterval

File polling interval in milliseconds, 50 through 60000; default 250.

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

### -Theme

Choose a built-in theme or customize the colors used to distinguish log severity. Tab completes built-in names. Defaults to the current fullscreen colors.

For example, `-Theme @{ Base = 'Monokai'; Warning = '#ffb86c'; Error = '#ff5555' }` changes the warning and error or critical entry colors.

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

### -Session

An open PowerShell session created over SSH or WinRM. Fullscreen must be available on both computers. The command renders locally and leaves the session open. Specify either Session or ComputerName.

```yaml
Type: System.Management.Automation.Runspaces.PSSession
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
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
- Name: (All)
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
- Name: (All)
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
- Name: (All)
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

## OUTPUTS

## NOTES

## RELATED LINKS

- [fullscreen documentation](https://github.com/trackd/fullscreen)
