---
document type: cmdlet
external help file: fullscreen.dll-Help.xml
HelpUri: https://x64.se/fullscreen/cmdlets/show-filemanager/
Locale: en-US
Module Name: fullscreen
ms.date: 10-28-2026
PlatyPS schema version: 2024-05-01
title: Show-FileManager
---

# Show-FileManager

## SYNOPSIS

Opens a fullscreen file manager with rich previews.

## SYNTAX

### __AllParameterSets

```
Show-FileManager [[-Path] <string>] [-ShowHidden] [-SortBy <FileSort>] [-Descending] [-NoPreview]
 [-PassThru] [-SetLocation] [-Theme <Object>] [-Minimal]
 [-Session <PSSession>] [-ComputerName <string>] [-Credential <pscredential>]
 [-ConfigurationName <string>] [<CommonParameters>]
```

## ALIASES

ffile


## DESCRIPTION

Opens a fullscreen file browser with parent, current and preview panes. Navigate
with the arrow keys or hjkl, preview text, Markdown, directories, images and
binary files, and copy, move, rename or create folders. File operations are
confirmed and never overwrite existing destinations. Previewed files are read,
never executed, and paths are treated literally, including wildcard characters.

Space marks items, / filters and Q quits. Right-click for available actions or
press ? for the full key reference.

With PassThru, the selected paths are returned when you accept them. Syntax
highlighting uses the optional TextMate module (L chooses the language), and
Markdown rendering is built in. Image previews use Kitty/iTerm2 directly, or
the optional Sixel module in a Sixel-capable terminal; a
notice is shown otherwise.

For a direct remote invocation, use Session or ComputerName from the local prompt. Paths and SetLocation use the target session.

For `ffile` inside `Enter-PSSession`, install fullscreen on both computers and run `fedit -Session $session` locally before entering. Paths, selections and file operations belong to the remote computer. Use Ctrl+R to refresh the listing. Remote images show file information.

## EXAMPLES

### Example 1: Browse the current directory

PathInfo values transform to literal FileSystem paths.

```powershell
Show-FileManager -Path (Get-Location)
```

### Example 2: Return selected paths

PassThru emits literal paths for downstream PowerShell commands.

```powershell
$paths = Show-FileManager -Path . -PassThru
$paths | ForEach-Object { Get-Item -LiteralPath $_ }
```

### Example 3: Focus on a single file list

Minimal mode avoids loading hidden preview panes.

```powershell
Show-FileManager -Minimal -ShowHidden -SortBy Modified -Descending
```

### Example 4: Use a remote target

```powershell
$credential = Get-Credential
ffile -ComputerName server01 -Credential $credential -Path C:\Logs
```

## PARAMETERS

### -Descending

Initially reverse sorting.
Lowercase r toggles the direction in the TUI.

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

### -Minimal

Hide surrounding chrome, the parent pane and the preview pane.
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

### -NoPreview

Disable the preview pane and content reads.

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

After closing, emit marked literal paths or the current selected path as strings.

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

Initial literal file or directory path; LiteralPath is an alias.
Defaults to the current filesystem location.
A file path selects that file in its parent.
Only FileSystem paths are accepted.

```yaml
Type: System.String
DefaultValue: ''
SupportsWildcards: false
Aliases:
- LiteralPath
- FullName
- PSPath
ParameterSets:
- Name: (All)
  Position: 0
  IsRequired: false
  ValueFromPipeline: true
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -SetLocation

After closing, change the caller location to the currently displayed directory.
Omitted by default.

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

### -ShowHidden

Initially show dotfiles and hidden entries.
The period key toggles this in the TUI.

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

### -SortBy

Name, Size, Modified or Type.
Folders stay first.
Lowercase s cycles sorting inside the TUI.

```yaml
Type: fullscreen.Files.FileSort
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

Choose a built-in theme or customize the file browser and previews with a color hashtable. Tab completes built-in names. Defaults to the current fullscreen colors.

For example, `-Theme @{ Base = 'Monokai'; Accent = '#58d5e6'; Selection = '#49483e' }` changes the navigation accent and selected file highlight.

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

### System.String

With PassThru, marked paths or the current selection after closing.
Otherwise no output.

## NOTES

## RELATED LINKS

- [fullscreen documentation](https://github.com/trackd/fullscreen)
