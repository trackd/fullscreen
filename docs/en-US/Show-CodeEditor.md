---
document type: cmdlet
external help file: fullscreen.dll-Help.xml
HelpUri: https://x64.se/fullscreen/cmdlets/show-codeeditor/
Locale: en-US
Module Name: fullscreen
ms.date: 12-15-2026
PlatyPS schema version: 2024-05-01
title: Show-CodeEditor
---

# Show-CodeEditor

## SYNOPSIS

Edit files and text in a fullscreen terminal editor with workspace browsing, tabs and PowerShell completion.

## SYNTAX

### Text (Default)

```
Show-CodeEditor [-InputObject <string>] [-Language <string>] [-IndentationSize <int>] [-UseTab]
 [-NoLineNumber] [-Vim] [-KeyBindings <Hashtable>] [-Line <int>] [-Column <int>] [-Workspace <string>] [-PassThru] [-Theme <Object>] [-Minimal]
 [<CommonParameters>]
```

### Path

```
Show-CodeEditor [-Path] <string[]> [-Language <string>] [-IndentationSize <int>] [-UseTab]
 [-NoLineNumber] [-Vim] [-KeyBindings <Hashtable>] [-Line <int>] [-Column <int>] [-Workspace <string>] [-PassThru] [-Theme <Object>] [-Minimal]
 [<CommonParameters>]
```

### RemotePath

```
Show-CodeEditor [-Path] <string[]> -Session <PSSession> [-Language <string>] [-IndentationSize <int>]
 [-UseTab] [-NoLineNumber] [-Vim] [-KeyBindings <Hashtable>] [-Line <int>] [-Column <int>]
 [-Workspace <string>] [-PassThru] [-Theme <Object>] [-Minimal] [<CommonParameters>]
```

### RemoteSetup

```
Show-CodeEditor -Session <PSSession> [-Language <string>] [-IndentationSize <int>] [-UseTab]
 [-NoLineNumber] [-Vim] [-KeyBindings <Hashtable>] [-Line <int>] [-Column <int>]
 [-PassThru] [-Theme <Object>] [-Minimal] [<CommonParameters>]
```

### RemoteWorkspace

```
Show-CodeEditor -Session <PSSession> -Workspace <string> [-Language <string>] [-IndentationSize <int>]
 [-UseTab] [-NoLineNumber] [-Vim] [-KeyBindings <Hashtable>] [-Line <int>] [-Column <int>]
 [-PassThru] [-Theme <Object>] [-Minimal] [<CommonParameters>]
```

### ComputerPath

```
Show-CodeEditor [-Path] <string[]> -ComputerName <string> [-Credential <PSCredential>]
 [-ConfigurationName <string>] [-Workspace <string>] [-Language <string>] [-IndentationSize <int>]
 [-UseTab] [-NoLineNumber] [-Vim] [-KeyBindings <Hashtable>] [-Line <int>] [-Column <int>]
 [-PassThru] [-Theme <Object>] [-Minimal] [<CommonParameters>]
```

### ComputerWorkspace

```
Show-CodeEditor -ComputerName <string> [-Credential <PSCredential>] [-ConfigurationName <string>]
 [-Workspace <string>] [-Language <string>] [-IndentationSize <int>] [-UseTab] [-NoLineNumber]
 [-Vim] [-KeyBindings <Hashtable>] [-Line <int>] [-Column <int>] [-PassThru] [-Theme <Object>]
 [-Minimal] [<CommonParameters>]
```

## ALIASES

This cmdlet has the following aliases,
  fedit

## DESCRIPTION

Open up to 16 files or start with an empty editor. Both `fedit` and `fedit .` open the current directory as a workspace. Pass one directory path to browse that directory. Open files from the tree or use Ctrl+P or Alt+O to find them by name. Switch between tabs with the mouse or Ctrl+PageUp and Ctrl+PageDown. Tabs show unsaved changes. Press F9 or click the workspace collapse control to reclaim screen space.

PowerShell, C# and JSON have built-in syntax highlighting. Install the optional TextMate module for more languages. The editor detects the language from each filename. Press F6 to change it, or F8 to toggle the rendered preview for a Markdown file.

Quick Open displays a scrollable list of matching files. Type to filter the list and use the arrow keys or Page Up and Page Down to move through the results. Markdown preview refreshes after a short pause while you type. Undo and redo include ordinary edits and accepted completions.

PowerShell completion suggests commands, parameters, argument values, variables and paths, including functions declared in the editor and available commands and argument completers from your PowerShell session. After a short typing pause, suggestions appear automatically. Ctrl+Space or Tab after a partial token requests suggestions immediately. Use Up, Down, Page Up, Page Down, Home, End, the mouse wheel or scrollbar to browse the list. Tab or Enter inserts the selected suggestion, and Escape dismisses the list. Click a suggestion to select it or double-click to insert it. Suggestions display their kind and available descriptions or parameter types. Relative paths complete from the current file's directory, or from the workspace for untitled text. Completions that depend on live session state may be unavailable.

Common shortcuts and actions:

| Shortcut | Action |
| --- | --- |
| Ctrl+S | Save the current file |
| Ctrl+Shift+S | Save as a new file |
| Ctrl+Q | Close the editor |
| Ctrl+W | Close the active tab |
| Ctrl+P / Alt+O | Quick Open |
| F1 / Alt+P / Ctrl+Shift+P | Command palette |
| Ctrl+F / Ctrl+H | Find / Replace |
| Ctrl+G | Go to line |
| Ctrl+Z / Ctrl+Y | Undo / Redo |
| Alt+Z | Toggle word wrap |
| F4 | Toggle minimal view |
| F7 | Format PowerShell with optional PSScriptAnalyzer |
| F8 | Toggle Markdown preview |
| F9 | Toggle workspace sidebar |

Click Actions in the editor header to open the command palette. Click the status bar to go to a line, change indentation, save encoding, line endings, language or word wrap. Menus are also accessible with F10 or by right-clicking the editor.

Terminal hosts can intercept shortcuts. VS Code may handle F1, Ctrl+Shift+P, Ctrl+P, Ctrl+F, Ctrl+G, Ctrl+Space and other keys itself. Contour also uses Ctrl+Shift+P for its command palette. Ctrl+W and Ctrl+PageUp or Ctrl+PageDown can conflict with terminal tab actions, and Ctrl+S or Ctrl+Q may be used for terminal flow control. Use Actions, the menus, or KeyBindings to choose shortcuts that your terminal forwards. In VS Code, the terminal.integrated.commandsToSkipShell setting controls which VS Code commands take priority.

Use the Vim switch to start in Normal mode, or click the mode indicator to toggle Vim editing. In Normal mode, i enters Insert mode and Escape returns to Normal mode. Movement, editing and undo bindings include h/j/k/l, w/b, gg/G, x, dd, yy, p and u. PowerShell suggestions are available in Insert mode.

Changes are saved explicitly. Closing with unsaved edits asks for confirmation. Files up to 1 MiB are supported, and Save As creates a new file. Use PassThru and Ctrl+Enter (or Done / return) to return edited text and file information for use in another PowerShell command without saving.

When editing a symbolic link, the status bar shows its target. Saving updates the target and preserves the link. If the link points to a different file before saving, reopen it to review the new target.

Remote editing requires compatible versions of fullscreen on both computers and PowerShell 7.6 or newer. Use Session and Path to open a remote file in the local editor, or Session and Workspace to browse a remote directory. Quick Open, file operations and PowerShell completion use that session. Saving writes to the remote session, and a file changed since opening is not overwritten. Session must be open and available; it remains owned by the caller. Relative images in remote Markdown previews are not loaded.

ComputerName opens a temporary WinRM session for the editor and closes it on exit. Credential and ConfigurationName can configure that connection; the default endpoint is PowerShell.7. For SSH, create a PSSession and use Session.

To use `fedit` after entering a session, first run `fedit -Session $session` locally to connect the editor to the remote module. Enter the session with `Enter-PSSession -Session $session` and run `fedit` or `fedit .` to browse the current remote directory. You can also pass one remote file or directory path. Ctrl+S writes the file immediately and shows Saved after the remote computer confirms the write. If the file changed on disk, the editor reports a conflict and keeps your unsaved text open. Use Ctrl+Shift+S to save a copy under a new name. A disconnect can lose unsaved edits.

The same connection lets `ftop`, `fobject`, `ffile`, `fmc`, `flog`, `Out-Chart` and `Invoke-Tui` use the local terminal from inside that session. Run the setup once per session.

## EXAMPLES

### Example: Edit a remote file

```powershell
$session = New-PSSession -HostName server01 -UserName admin
fedit -Session $session -Path /etc/example.conf
```

### Example: Open a remote workspace

```powershell
$session = New-PSSession -HostName server01 -UserName admin
fedit -Session $session -Path /home/admin/project
```

### Example: Connect with WinRM

```powershell
$credential = Get-Credential
fedit -ComputerName server01 -Credential $credential -Workspace C:\Projects
```

### Example: Edit from an interactive session

```powershell
$session = New-PSSession -HostName server01 -UserName admin
fedit -Session $session
Enter-PSSession -Session $session
fedit /etc/example.conf
```

### Example 1: Edit a PowerShell file

Open a file at a specific line. Ctrl+S saves; Ctrl+Q closes.

```powershell
Show-CodeEditor -Path ./build.ps1 -Line 10
```

### Example 2: Work with a script and its documentation

In a directory containing a PowerShell script and its README, open both in the same workspace. Use Ctrl+P to open additional files, Ctrl+PageDown to switch tabs and F8 to preview Markdown.

```powershell
Show-CodeEditor -Path ./Get-DeploymentReport.ps1, ./README.md -Workspace . -Theme 'Dark Modern'
```

To open an empty buffer in the current directory, run `fedit .` and choose files from the sidebar.

### Example 3: Return edited text without saving a file

Choose Done / return or Ctrl+Enter to accept the buffer.

```powershell
$result = 'Get-Process | Select-Object -First 5' | Show-CodeEditor -Language powershell -PassThru
$result.Text
```

### Example 4: Open files from the pipeline

Open the selected files in one editor session, with one buffer per unique path.

```powershell
Get-ChildItem -File -Filter '*.ps1' | Select-Object -First 16 | Show-CodeEditor
```

### Example 5: Complete a PowerShell parameter

Start with a partial parameter name. Press Tab to request completion if the suggestions have not appeared. Select LiteralPath and press Tab again to insert it. Ctrl+Enter returns the edited text.

```powershell
$result = Show-CodeEditor -InputObject 'Get-ChildItem -Li' -Language powershell -Line 1 -Column 18 -PassThru
$result.Text
```

### Example 6: Complete custom command arguments

Define a command with a set of allowed service names. Use Ctrl+Space to browse the available values in the editor. Navigate the list and press Tab to insert the selected service.

```powershell
function Get-DeploymentReport {
    param([ValidateSet('Api', 'Billing', 'Inventory', 'Shipping')][string]$Service)
    $Service
}
$result = Show-CodeEditor -InputObject 'Get-DeploymentReport -Service ' -Language powershell -Line 1 -Column 31 -PassThru
$result.Text
```

### Example 7: Opt into Vim editing

```powershell
Show-CodeEditor -Path ./build.ps1 -Vim
```

### Example 8: Customize shortcuts for your terminal

Replace the command palette and Quick Open shortcuts for this session. Keep the same choices across invocations by assigning the hashtable to `$PSDefaultParameterValues['Show-CodeEditor:KeyBindings']` in your PowerShell profile.

```powershell
$bindings = @{
    CommandPalette = @('Alt+P', 'F2')
    QuickOpen = 'Alt+O'
    Find = 'Alt+F'
    Quit = 'Alt+Q'
}
Show-CodeEditor -Workspace . -KeyBindings $bindings
```

## PARAMETERS

### -KeyBindings

Override the default editor shortcuts with a hashtable of action names and key combinations. A value can be a single string or an array of strings for alternative shortcuts. An empty string, empty array or null disables an action's shortcut. The Minimal action must retain a shortcut so the full interface can be restored. Actions remain accessible through the menus or command palette.

Supported action names are CommandPalette, QuickOpen, New, Open, Save, SaveAs, CloseBuffer, Quit, PreviousBuffer, NextBuffer, Return, Completion, Find, Replace, GoToLine, Language, Format, MarkdownPreview, Workspace, WordWrap, Menu, ContextMenu and Minimal. Return applies when PassThru is set. Menu and ContextMenu open the menu bar and editor context menu.

Use F1–F11, modified letters or digits, Ctrl+Space, Ctrl+Enter, Ctrl+PageUp or Ctrl+PageDown. Shortcut names and action names are case-insensitive. Duplicate and reserved shortcuts produce an error. Standard text editing keys, Vim navigation, completion navigation and F12 diagnostics keep their usual behavior.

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

### -Vim

Starts the editor in Vim Normal mode. The status bar mode control toggles modal editing.

```yaml
Type: System.Management.Automation.SwitchParameter
DefaultValue: False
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


### -Column

Initial one-based column on the requested line. Defaults to 1.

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

Number of spaces per indentation level, or the displayed tab width when UseTab is specified. Range 1 through 16. Defaults to 4.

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

Hide the workspace sidebar, tabs, menus and status row so the editor fills the terminal. F4 toggles this view by default. Change the Minimal shortcut with KeyBindings.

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

Hide line numbers.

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

One directory or up to sixteen literal FileSystem file paths. A single directory opens as the workspace with an untitled buffer. Native FileInfo, DirectoryInfo and PathInfo values are accepted. Pipe files or objects with a Path, FullName, LiteralPath or PSPath property to open their unique paths in one editor session. Piped strings are editor text. Missing files start empty buffers if their parent directory exists; opening never creates a file. Duplicate paths are opened once. LiteralPath, FullName and PSPath are aliases.

```yaml
Type: System.String[]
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
- Name: RemotePath
  Position: 0
  IsRequired: true
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
- Name: ComputerPath
  Position: 0
  IsRequired: true
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Session

An open, available PSSession. With Path, edits those remote files. Without Path, prepares the session so its interactive `fedit` command opens the local editor. The caller retains ownership of the session.

```yaml
Type: System.Management.Automation.Runspaces.PSSession
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: RemotePath
  Position: Named
  IsRequired: true
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
- Name: RemoteSetup
  Position: Named
  IsRequired: true
  ValueFromPipeline: true
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
- Name: RemoteWorkspace
  Position: Named
  IsRequired: true
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -ComputerName

Connect to this computer over WinRM using a temporary session. The session closes when the editor exits.

```yaml
Type: System.String
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: ComputerPath
  Position: Named
  IsRequired: true
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
- Name: ComputerWorkspace
  Position: Named
  IsRequired: true
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Credential

Credential for a ComputerName connection. For SSH authentication, create a PSSession and use Session.

```yaml
Type: System.Management.Automation.PSCredential
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: ComputerPath
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
- Name: ComputerWorkspace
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

WinRM endpoint for ComputerName. Defaults to PowerShell.7.

```yaml
Type: System.String
DefaultValue: PowerShell.7
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: ComputerPath
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
- Name: ComputerWorkspace
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Theme

Choose a built-in theme or customize its colors with a hashtable. Tab completes built-in names. Defaults to the current fullscreen colors.

For example, `-Theme @{ Base = 'Monokai'; Keyword = '#ff79c6'; String = '#f1fa8c' }` changes syntax highlighting for keywords and string literals. Unspecified colors inherit from Base (Default when omitted). Overrides accept #RGB or #RRGGBB.

Use `(Get-FullscreenTheme Monokai).Colors` to discover the editable color names.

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

### -Workspace

Existing literal FileSystem directory to browse in the workspace sidebar. With Session or ComputerName, the directory is on the remote computer. Defaults to the current filesystem location on the selected computer. The workspace can also be changed from the View menu.

```yaml
Type: System.String
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: Text
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
- Name: Path
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
- Name: RemotePath
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
- Name: RemoteWorkspace
  Position: Named
  IsRequired: true
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
- Name: ComputerPath
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
- Name: ComputerWorkspace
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

### System.String

One complete text value for an in-memory buffer.

### System.IO.FileInfo

Files from the pipeline bind by path property. Up to 16 unique files open in one editor session.

## OUTPUTS

### System.Management.Automation.PSObject

With PassThru and acceptance, native buffer objects containing Path, Text, Modified, WasSaved and RecoveryPath. Otherwise no output.

## NOTES

File saves preserve supported encodings and detect changes made to the file outside the editor. Use the status bar to choose a different encoding. Code is edited as text and is never executed by the editor. Clipboard support depends on the terminal.

## RELATED LINKS

- [Fullscreen documentation](https://github.com/trackd/fullscreen)
