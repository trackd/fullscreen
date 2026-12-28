---
document type: cmdlet
external help file: fullscreen.dll-Help.xml
HelpUri: https://x64.se/fullscreen/cmdlets/get-fullscreentheme/
Locale: en-US
Module Name: fullscreen
ms.date: 10-24-2026
PlatyPS schema version: 2024-05-01
title: Get-FullscreenTheme
---

# Get-FullscreenTheme

## SYNOPSIS

Inspect built-in fullscreen palettes as native PowerShell data.

## SYNTAX

### __AllParameterSets

```
Get-FullscreenTheme [[-Name] <string[]>] [<CommonParameters>]
```

## ALIASES

None.


## DESCRIPTION

Lists built-in palette names and a Colors hashtable for each. The default table shows actual theme foreground, accent, success, warning and error swatches on the theme background. Preview contains the ANSI-styled swatch text; Colors retains the editable hex values. Redirected output follows PowerShell output-rendering settings.
Copy or edit Colors and pass it to any interactive cmdlet with Theme.
Returns plain PowerShell objects and opens no terminal.

Colors includes independent UI/status, syntax, and chart roles. Syntax roles are DefaultToken, Comment, Keyword, String, Operator, Variable, Command, Parameter, Type, Number, Property, Function, and Punctuation.
Use Property for property names, Command for shell commands and Function for method or function declarations.
Chart series use ChartBlue, ChartOrange, ChartPurple, ChartGreen, ChartCyan, ChartRed, ChartYellow, and ChartPink, repeating after eight series. Explicit series colors still take precedence.
ChartGrid, ChartAxis, and ChartLabel control chart grid lines, axes and labels. ChartSequentialLow and ChartSequentialHigh control heatmaps. Gauge colors transition through ChartPositive, ChartNeutral and ChartNegative as load increases.
Success, Warning, and Error retain their status meaning, including gains/losses and pass/fail.

All color roles accept #RGB or #RRGGBB overrides. A partial hashtable inherits unspecified roles from Base (Default when omitted) without changing the built-in.

## EXAMPLES

### Example 1: List built-in themes

Inspect the available built-in names and editable palettes.

```powershell
Get-FullscreenTheme
```

### Example 2: Customize a built-in palette

Colors is a native hashtable; editing it does not mutate the built-in.

```powershell
$colors = (Get-FullscreenTheme -Name Monokai).Colors
$colors.Accent = '#58d5e6'
$colors.Purple = '#bd93f9'
Show-SystemMonitor -Theme $colors
```

For a partial override of the same monitor colors, use `-Theme @{ Base = 'Monokai'; Accent = '#58d5e6'; Purple = '#bd93f9' }`.

### Example 3: Find light themes

Name accepts wildcard patterns, so you can list matching light themes.

```powershell
Get-FullscreenTheme -Name 'Light*'
```

## PARAMETERS

### -Name

Built-in palette names or wildcard patterns.
Defaults to all themes.
Names and historical VS Code aliases are case-insensitive; Tab completes canonical names.

```yaml
Type: System.String[]
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: 0
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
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

### System.Management.Automation.PSObject

Each object has Name and an editable Colors hashtable suitable for the Theme parameter.

## NOTES

## RELATED LINKS

- [fullscreen documentation](https://github.com/trackd/fullscreen)
