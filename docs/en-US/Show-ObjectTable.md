---
document type: cmdlet
external help file: fullscreen.dll-Help.xml
HelpUri: https://x64.se/fullscreen/cmdlets/show-objecttable/
Locale: en-US
Module Name: fullscreen
ms.date: 10-28-2026
PlatyPS schema version: 2024-05-01
title: Show-ObjectTable
---

# Show-ObjectTable

## SYNOPSIS

Explore PowerShell objects in a fullscreen table.

## SYNTAX

### __AllParameterSets

```
Show-ObjectTable [[-InputObject] <psobject[]>] [-Property <string[]>] [-ExcludeProperty <string[]>]
 [-Title <string>] [-Filter <string>] [-SortBy <string>] [-GroupBy <string>] [-Descending]
 [-PassThru] [-View <ObjectView>] [-JsonDepth <int>] [-MaximumCount <int>] [-Theme <Object>]
 [-Minimal]
 [-Session <PSSession>] [-ComputerName <string>] [-Credential <pscredential>]
 [-ConfigurationName <string>] [-ScriptBlock <scriptblock>] [<CommonParameters>]
```

## ALIASES

fobject


## DESCRIPTION

Collects pipeline objects and opens an interactive table with Formatted, Inspect
and JSON views. Enter or O browses children; I opens details. Press ? for controls.
Column selection, sorting, grouping and filters help explore large collections.

With PassThru, Enter in the root Formatted table returns marked objects or the
current selection; Q cancels. O still browses in that mode. Displaying and
serializing objects runs their property getters, which can execute custom code.
Browsing method declarations does not invoke them.

See the object exploration guide for navigation, filtering and JSON folding.

For a direct remote invocation, use Session or ComputerName from the local prompt. Use ScriptBlock to collect objects on the target. Pipeline input is sent to the target as serialized data. PassThru returns selected objects through PowerShell remoting.

For `fobject` inside `Enter-PSSession`, install fullscreen on both computers and run `fedit -Session $session` locally before entering. The local table displays serialized snapshots. PassThru returns the selected original objects to the remote pipeline.

## EXAMPLES

### Example 1: Pick processes as original objects

PassThru returns the selected objects rather than formatted strings.

```powershell
$chosen = Get-Process |
    Show-ObjectTable -Property ProcessName,Id,CPU,WorkingSet -PassThru
$chosen | Select-Object ProcessName, Id
```

### Example 2: Inspect JSON lazily

The JSON view is generated only when opened.

```powershell
Get-Process | Show-ObjectTable -View Json -JsonDepth 3
```

### Example 3: Use native objects and property completion

Property completion uses explicitly bound input without evaluating upstream commands.

```powershell
$items = @(
    [pscustomobject]@{ Name = 'api'; Environment = 'prod'; Count = 3 }
    [pscustomobject]@{ Name = 'worker'; Environment = 'test'; Count = 1 }
)
Show-ObjectTable -InputObject $items -Property Name,Environment,Count -GroupBy Environment -Minimal
```

### Example 4: Explore nested arrays and properties

Open the Services property in Inspect. The array shows Name and Port columns;
filter with /, click a header to sort, and open an individual service. Switch
between Inspect and JSON without leaving that node. Back returns one level.

```powershell
[pscustomobject]@{
    Name = 'production'
    Services = @(
        [pscustomobject]@{ Name = 'api'; Port = 443; Health = @{ Ready = $true } }
        [pscustomobject]@{ Name = 'worker'; Port = 8080; Health = @{ Ready = $false } }
    )
} | fobject -View Inspect
```

### Example 5: Use a remote target

```powershell
$session = New-PSSession -HostName server01 -UserName admin
try {
    fobject -Session $session -ScriptBlock { Get-Process } -PassThru
}
finally {
    Remove-PSSession -Session $session
}
```

## PARAMETERS

### -Descending

Reverse the initial sort direction within groups.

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

### -ExcludeProperty

Literal property names initially hidden.
C can reveal them.
At least one column must remain visible.

```yaml
Type: System.String[]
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

### -Filter

Initial case-insensitive filter across displayed cell values. Plain text matches
substrings; regex: and wildcard: prefixes select regular-expression and wildcard
matching. Slash edits the filter. Regular expressions have a 50 ms timeout.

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

### -GroupBy

Literal property name used as the primary sort key, arranging equal values contiguously.
SortBy orders rows within each group.
G cycles grouping.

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

### -InputObject

Objects from the pipeline or an explicit array.
Null entries are skipped; input is collected before the UI opens.

```yaml
Type: System.Management.Automation.PSObject[]
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: (All)
  Position: 0
  IsRequired: false
  ValueFromPipeline: true
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -JsonDepth

Maximum depth of the bounded JSON snapshot, 1 through 20; default 4.
Only the selected object is snapshotted when first viewed. Circular references,
depth limits and failing getters become markers. Collections and property maps
are limited to 1000 entries each, with a shared budget of 10000 complex values.
Display is capped at 1 MiB.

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

### -MaximumCount

Maximum buffered input objects, default 100000.
Exceeding the limit raises a terminating error rather than silently dropping records.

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

Hide surrounding navigation, summaries and help bars while retaining the active view.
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

Return original marked objects, or the current object, when Enter accepts in the root
Formatted table. Enter inside Inspect or JSON does not accept.
Q or Escape cancels with no output.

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

### -Property

Literal property names for the Formatted table, in order.
Overrides automatic display metadata.
Missing properties produce empty cells.
Without Property, Formatted uses display metadata.

```yaml
Type: System.String[]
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

Initial displayed column label for typed sorting.
In Formatted this can be a custom label such as CPU(s).
With Property, use the supplied names.
Raw numeric and timestamp values sort by type.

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

### -Theme

Choose a built-in theme or customize the table and object inspector with a color hashtable. Tab completes built-in names. Defaults to the current fullscreen colors.

For example, `-Theme @{ Base = 'Monokai'; Selection = '#49483e'; SelectedText = '#f8f8f2' }` changes the selected row background and text colors.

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

### -Title

Table title.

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

### -View

Initial tab: Formatted (default), Inspect or Json.
Unopened tabs perform no metadata lookup, getter evaluation or serialization.

```yaml
Type: fullscreen.Objects.ObjectView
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
  ValueFromPipelineByPropertyName: false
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
  ValueFromPipelineByPropertyName: false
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
  ValueFromPipelineByPropertyName: false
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
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -ScriptBlock

A script block that collects objects for the table in the current or target session. Use it without InputObject.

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

### CommonParameters

This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable,
-InformationAction, -InformationVariable, -OutBuffer, -OutVariable, -PipelineVariable,
-ProgressAction, -Verbose, -WarningAction, and -WarningVariable. For more information, see
[about_CommonParameters](https://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

### System.Management.Automation.PSObject

Original input objects are retained for selection and PassThru. Accepts individual objects from the pipeline or an explicit array through InputObject.

## OUTPUTS

### System.Management.Automation.PSObject

With PassThru, the selected original input objects. Without PassThru, no objects are emitted.

## NOTES

## RELATED LINKS

- [fullscreen documentation](https://github.com/trackd/fullscreen)

- [Object exploration](https://github.com/trackd/fullscreen/blob/main/docs/guides/objects.md)
