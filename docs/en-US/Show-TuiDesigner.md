---
document type: cmdlet
external help file: fullscreen.dll-Help.xml
HelpUri: https://x64.se/fullscreen/cmdlets/show-tuidesigner/
Locale: en-US
Module Name: fullscreen
ms.date: 10-30-2026
PlatyPS schema version: 2024-05-01
title: Show-TuiDesigner
---

# Show-TuiDesigner

## SYNOPSIS

Design a custom fullscreen TUI with a live visual preview.

## SYNTAX

### __AllParameterSets

```
Show-TuiDesigner [[-Path] <string>] [-Definition <psobject>] [-PassThru] [-Theme <Object>]
 [-Minimal] [<CommonParameters>]
```

## ALIASES

fdesign


## DESCRIPTION

Build custom TUI layouts visually by adding controls to the canvas and editing
their properties. Browse the control catalog or choose a starting layout from
the same template library used by the browser and VS Code Designer.

The sidebar has searchable Controls and Layers tabs. Select an item in the
Layers tab to inspect it, expand or collapse its children with the Left and
Right arrow keys or the branch buttons, or change its order with Shift+Up and
Shift+Down. Drag layer rows into containers or after another control. Right-click
a layer or the canvas, or press F7, for control actions such as duplicate, wrap and move.

Use the Panels menu (gear icon on smaller terminals) to resize or hide the sidebar and
properties, focus the preview, or reset the workspace layout. Panel preferences
are saved separately from the layout. Choose a compact, standard or wide
preview size, constrained by the available terminal space, and try a different
preview theme without changing the saved layout. Interact with preview controls
in preview interaction mode. PowerShell handlers remain disabled. Escape
returns to design mode.

| Shortcut | Action |
| --- | --- |
| F2 | Focus Controls |
| F3 | Show properties |
| F4 | Toggle minimal view |
| F5 | Rebuild preview |
| F6 | Focus Layers |
| F7 | Selected control actions |
| F8 | Browse templates |
| F10 | Close Designer |

Click the toolbar buttons if your terminal intercepts a shortcut. Template
replacement, property edits and structural changes can be undone or redone.
View and copy generated PowerShell, layout JSON or runnable XenoAtom C# for
native-only layouts from the preview menu. Choose Show XenoAtom controls only
to filter the palette and template library when building a native C# app.

Save layouts as PSD1 or JSON, or export a runnable script. A companion script
provides a starting point for application behavior and is never overwritten.
Linked layouts allow later design changes without replacing custom code.
Unsaved changes require confirmation before closing.

## EXAMPLES

### Example 1: Design a new layout

Save targets the supplied literal path.

```powershell
Show-TuiDesigner -Path ./tool.tui.json
```

### Example 2: Edit an existing layout

F5 rebuilds the live preview.

```powershell
New-TuiDefinition -Title 'Editable tool' | Export-TuiDefinition -Path ./editable-tool.tui.json -Script:$false -Force
Show-TuiDesigner -Path ./editable-tool.tui.json -Theme 'Light Modern'
```

### Example 3: Edit native PowerShell data

PassThru returns the current valid definition after the designer closes.

```powershell
$layout = New-TuiDefinition -Title 'My form'
$edited = $layout | Show-TuiDesigner -PassThru
$edited | Export-TuiDefinition -Path ./edited.tui.json
```

### Example 4: Start from a template

Open the Designer, press F8, and search for a template such as Contact form,
Studio mixer or Project workspace. Select Use template, then open Layers (F6)
to inspect the controls and adjust their properties. Undo restores the layout
that was open before the template was selected.

```powershell
Show-TuiDesigner -Path ./studio.tui.json
```

## PARAMETERS

### -Definition

One version-1 definition as a hashtable, PSCustomObject or JSON string, directly or from the pipeline.
With Path, this definition takes precedence and Path is the save target.

```yaml
Type: System.Management.Automation.PSObject
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: true
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -Minimal

Hide surrounding designer chrome while editing the layout.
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

### -PassThru

Return the current valid layout as a plain PowerShell object after the designer closes, including edits not saved to disk.
Pass the returned definition to Invoke-Tui or Export-TuiDefinition.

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

Literal local layout file to load and save.
If missing, opens a starter document targeted at this path.
Without Path, Save prompts for a filename.
LiteralPath is an alias.
The parent directory must exist.

```yaml
Type: System.String
DefaultValue: ''
SupportsWildcards: false
Aliases:
- LiteralPath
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

### -Theme

Choose a built-in theme or customize the designer and its layout preview with a color hashtable. Tab completes built-in names. Defaults to the current fullscreen colors.

For example, `-Theme @{ Base = 'Monokai'; Accent = '#58d5e6'; Panel = '#272822' }` changes the accent and panel colors while designing a layout.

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

### CommonParameters

This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable,
-InformationAction, -InformationVariable, -OutBuffer, -OutVariable, -PipelineVariable,
-ProgressAction, -Verbose, -WarningAction, and -WarningVariable. For more information, see
[about_CommonParameters](https://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

### System.Management.Automation.PSObject

An optional version-1 definition to edit.

## OUTPUTS

### System.Management.Automation.PSObject

With PassThru, the current valid definition, including unsaved edits. Otherwise no objects are emitted.

## NOTES

## RELATED LINKS

- [fullscreen documentation](https://github.com/trackd/fullscreen)
