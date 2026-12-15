---
document type: cmdlet
external help file: fullscreen.dll-Help.xml
HelpUri: ''
Locale: en-US
Module Name: fullscreen
ms.date: 12-15-2026
PlatyPS schema version: 2024-05-01
title: Show-CodeEditor
---

# Show-CodeEditor

## SYNOPSIS

Opens a fullscreen code editor with syntax highlighting and native PowerShell output.

## SYNTAX

### Text (Default)

```
Show-CodeEditor [-InputObject <string>] [-Language <string>] [-IndentationSize <int>] [-UseTab]
 [-NoLineNumber] [-Line <int>] [-Column <int>] [-PassThru] [-Theme <Object>] [-Minimal]
 [<CommonParameters>]
```

### Path

```
Show-CodeEditor [-Path] <string[]> [-Language <string>] [-IndentationSize <int>] [-UseTab]
 [-NoLineNumber] [-Line <int>] [-Column <int>] [-PassThru] [-Theme <Object>] [-Minimal]
 [<CommonParameters>]
```

## ALIASES

This cmdlet has the following aliases,
  fedit

## DESCRIPTION

Edit up to 16 file or in-memory buffers with built-in PowerShell, C# and JSON highlighting. The file extension selects the initial language unless you supply Language. Press F6 or choose Language to switch the current buffer between automatic detection, plain text, or a language of your choice. Install the optional TextMate module for other languages. TextMate highlights the active buffer after a short typing pause. The editor reserves one row for menus and one for status. Press F10 to open the menu bar, or right-click the buffer or press Shift+F10 for its context menu. The preview starts closed. Choose View → Toggle preview or press F8 to open a read-only pane for Markdown or source. It reuses the current TextMate document when available. PowerShell, C# and JSON previews use built-in highlighting. Markdown has a built-in renderer, and other files fall back to plain text. Includes line numbers, undo/redo, Find/Replace, Go To Line, configurable indentation and mouse support. Saves are explicit, cancellable worker operations; unsaved closing asks for confirmation. Files up to 1 MiB are supported. New files are created only on Save, and Save As never overwrites another existing file. With PassThru, Done or Ctrl+Enter returns native objects containing Path, Text, Modified, WasSaved and RecoveryPath without implicitly writing files. Choose Wrap or press Alt+Z to toggle visual line wrapping without changing the file. With the optional PSScriptAnalyzer module installed, choose Format or press F7 to format the current PowerShell buffer. Formatting updates the buffer. Save writes the changes to disk.

## EXAMPLES

### Example 1: Edit a PowerShell file

Open a file at a specific line. Ctrl+S saves; Ctrl+Q closes.

```powershell
Show-CodeEditor -Path ./build.ps1 -Line 10
```

### Example 2: Open multiple buffers

Switch with Previous/Next or Ctrl+PageUp/PageDown.

```powershell
fedit -Path ./build.ps1, ./README.md -Theme 'Dark Modern'
```

### Example 3: Return edited text without saving a file

Choose Done / return or Ctrl+Enter to accept the buffer.

```powershell
$result = 'Get-Process | Select-Object -First 5' | Show-CodeEditor -Language powershell -PassThru
$result.Text
```

## PARAMETERS

### -Column

Initial one-based column on the requested line; clamped to the document.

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

### -IndentationSize

Spaces inserted by Tab, or the rendered tab width with UseTab. Range 1 through 16; default 4.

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

### -InputObject

One complete text string, including an empty string, for an in-memory buffer. Accepts pipeline input. Use Get-Content -Raw; multiple pipeline records are rejected.

```yaml
Type: System.String
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: Text
  Position: Named
  IsRequired: false
  ValueFromPipeline: true
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Language

Initial language identifier or file extension, such as powershell, csharp, .json or yaml. Omit to infer from each filename. Use plaintext to turn highlighting off. Common identifiers tab complete.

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

### -Line

Initial one-based line; clamped to the document. Default 1.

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

Hide title, toolbar and status/help rows so the editor fills the terminal. F4 toggles this view.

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

### -NoLineNumber

Hide the adaptive line-number gutter.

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

### -PassThru

Enable Done / return and Ctrl+Enter. On acceptance, emit one native object per remaining buffer with Path, Text, Modified, WasSaved and RecoveryPath. Returning edits does not save files. Quitting without acceptance emits no objects.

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

### -Path

One to sixteen literal FileSystem file paths. Native FileInfo and PathInfo values are accepted. Missing files start empty buffers if their parent directory exists; opening never creates a file. Duplicate paths are opened once. LiteralPath and FullName are aliases.

```yaml
Type: System.String[]
DefaultValue: ''
SupportsWildcards: false
Aliases:
- LiteralPath
- FullName
ParameterSets:
- Name: Path
  Position: 0
  IsRequired: true
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Theme

Built-in theme name or hashtable of palette colors.
Tab completes built-in names.
Default preserves the current fullscreen colors.
Hashtable keys: Base (built-in name, default Default), Name, Background, Foreground, Panel, Muted, Accent, Selection, SelectedText, Success, Warning, Error and Purple.
Individual syntax and chart colors can also be overridden; unspecified colors inherit from Base.
For example: `-Theme @{ Base = 'Monokai'; Keyword = '#ff79c6'; ChartBlue = '#58d5e6' }`.
Use `(Get-FullscreenTheme Monokai).Colors` to discover all editable keys. See Get-FullscreenTheme for the syntax, series, grid/axis/label and ramp roles.
Colors accept #RGB or #RRGGBB.
Get-FullscreenTheme returns editable Colors hashtables.
Theme files are not supported.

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

### -UseTab

Insert real tab characters instead of spaces when pressing Tab. IndentationSize controls their rendered width.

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

### CommonParameters

This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable,
-InformationAction, -InformationVariable, -OutBuffer, -OutVariable, -PipelineVariable,
-ProgressAction, -Verbose, -WarningAction, and -WarningVariable. For more information, see
[about_CommonParameters](https://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

### System.String

One complete text value for an in-memory buffer.

## OUTPUTS

### System.Management.Automation.PSObject

With PassThru and acceptance, native buffer objects containing Path, Text, Modified, WasSaved and RecoveryPath. Otherwise no output.

## NOTES

File saves preserve supported encodings and reject stale content. Save As creates a new UTF-8 file. This is a source editor, not a PowerShell execution host. Clipboard access follows the terminal and framework capabilities.

## RELATED LINKS

- [Fullscreen documentation](https://github.com/trackd/fullscreen)
- [XenoAtom CodeEditor](https://xenoatom.github.io/terminal/docs/controls/codeeditor/)
