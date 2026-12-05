---
document type: cmdlet
external help file: fullscreen.dll-Help.xml
HelpUri: ''
Locale: en-US
Module Name: fullscreen
ms.date: 10-28-2026
PlatyPS schema version: 2024-05-01
title: Show-SystemMonitor
---

# Show-SystemMonitor

## SYNOPSIS

Opens the interactive fullscreen system monitor.

## SYNTAX

### Local (Default)

```
Show-SystemMonitor [-RefreshRate <int>] [-SampleInterval <int>] [-Filter <string>]
 [-SortBy <ProcessSort>] [-View <MonitorView>] [-GraphType <GraphKind>] [-ChartRenderer <ChartRenderer>] [-Tree] [-Column <ProcessColumn[]>]
 [-ExcludeColumn <ProcessColumn[]>] [-NetworkColumn <NetworkColumn[]>]
 [-ExcludeNetworkColumn <NetworkColumn[]>] [-GpuColumn <GpuColumn[]>]
 [-ExcludeGpuColumn <GpuColumn[]>] [-TimeoutSeconds <int>] [-Sudo <securestring>] [-Theme <Object>] [-Minimal]
 [<CommonParameters>]
```

### Session

```
Show-SystemMonitor -Session <PSSession> [-RefreshRate <int>] [-SampleInterval <int>]
 [-Filter <string>] [-SortBy <ProcessSort>] [-View <MonitorView>] [-GraphType <GraphKind>] [-ChartRenderer <ChartRenderer>] [-Tree]
 [-Column <ProcessColumn[]>] [-ExcludeColumn <ProcessColumn[]>] [-NetworkColumn <NetworkColumn[]>]
 [-ExcludeNetworkColumn <NetworkColumn[]>] [-GpuColumn <GpuColumn[]>]
 [-ExcludeGpuColumn <GpuColumn[]>] [-TimeoutSeconds <int>] [-Sudo <securestring>] [-Theme <Object>] [-Minimal]
 [<CommonParameters>]
```

### Computer

```
Show-SystemMonitor -ComputerName <string> [-RefreshRate <int>] [-SampleInterval <int>]
 [-Filter <string>] [-SortBy <ProcessSort>] [-View <MonitorView>] [-GraphType <GraphKind>] [-ChartRenderer <ChartRenderer>] [-Tree]
 [-Column <ProcessColumn[]>] [-ExcludeColumn <ProcessColumn[]>] [-NetworkColumn <NetworkColumn[]>]
 [-ExcludeNetworkColumn <NetworkColumn[]>] [-GpuColumn <GpuColumn[]>]
 [-ExcludeGpuColumn <GpuColumn[]>] [-Credential <pscredential>] [-ConfigurationName <string>]
 [-TimeoutSeconds <int>] [-Sudo <securestring>] [-Theme <Object>] [-Minimal] [<CommonParameters>]
```

## ALIASES

ftop


## DESCRIPTION

Opens an interactive monitor for processes, services, network, graphics devices,
disks, login sessions and a hardware dashboard. Use -Session or -ComputerName to
monitor another computer. Collection and display intervals are independent.

Press 1 through 7 to switch views, ? for keys, D to toggle details, P to pause and Q to
quit. F7 stops the selected process or service; services also use F5 to start and
F9 to restart. X opens the user-session logoff picker. The footer shows available
action shortcuts. Actions use your existing permissions and require confirmation. Logging off
a Windows session closes its applications and may lose unsaved work.

Available metrics depend on the operating system, hardware, drivers and access.
Missing values are not measured zero. VMs report the guest's view; GPU shared
memory and per-process totals are not necessarily physical VRAM usage.

Linux sudo is opt-in by supplying -Sudo. Pass a SecureString or PSCredential;
null or empty reuses -Credential.Password when supplied, otherwise permits only
passwordless/cached sudo. Remote collection starts with the remote account's
permissions and, when Sudo is supplied, can elevate protected telemetry reads
with sudo on the target. The UI and monitor actions retain the account's permissions.

See the system monitor guide for views, metric interpretation and troubleshooting.

## EXAMPLES

### Example 1: Monitor local processes

Use the process tree with optional cumulative CPU time.

```powershell
Show-SystemMonitor -Tree -Column Name,Id,UserName,Cpu,CpuTime,Memory
```

### Example 2: Show a fullscreen network table

Minimal mode hides surrounding UI.

```powershell
Show-SystemMonitor -View Network -Minimal -SampleInterval 250
```

### Example 3: Monitor a remote session

The caller owns the PSSession and removes it when finished.

```powershell
$session = New-PSSession -ComputerName server01
try {
    Show-SystemMonitor -Session $session -View Dashboard -SampleInterval 2000
}
finally {
    Remove-PSSession -Session $session
}
```

### Example 4: Keep dashboard histories current while managing sessions

Start in Users and continue sampling dashboard metrics when switching views.

```powershell
ftop -View Users -SampleInterval 2000
```

### Example 5: Opt in to passwordless sudo or supply a password

```powershell
Show-SystemMonitor -View Gpu -Sudo $null

$sudoPassword = Read-Host -Prompt 'Sudo password on the collector host' -AsSecureString
Show-SystemMonitor -View Gpu -Sudo $sudoPassword
```

Null or an empty SecureString reuses Credential.Password when supplied, otherwise
permits only passwordless or cached sudo. Sudo also accepts a PSCredential directly:

```powershell
$credential = Get-Credential -UserName 'linux-user'
Show-SystemMonitor -ComputerName linux-host -Credential $credential -Sudo $credential
Show-SystemMonitor -ComputerName linux-host -Credential $credential -Sudo $null
```

A supplied nonempty sudo password takes precedence and is used only when
authentication is required, before the UI starts. Omitting Sudo disables elevation,
even with Credential. There is no implicit password prompt.

## PARAMETERS

### -ChartRenderer

Select Auto (Sixel with native fallback), Sixel, Native or Regis (experimental
Contour vectors). Use GraphType independently to choose the plot shape.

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

### -Column

Ordered process columns.
Id, ParentId, UserName, Cpu, Memory, MemoryPercent, Gpu, GpuMemory, Threads, Name, CpuTime, Status, Disk, Network.
Defaults to Name, UserName, Cpu, Memory, Network, Gpu, Threads, Id.
CpuTime is cumulative CPU time and is off by default. Unsupported target columns
are hidden; supported counters with missing samples show as unknown. C opens the chooser. Left/Right scrolls overflow columns
(Shift+Left/Right in tree mode); column widths remain fixed between samples.

```yaml
Type: fullscreen.Monitoring.ProcessColumn[]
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

A WinRM target.
Creates a temporary session and removes it on exit.
The target must already have a suitable endpoint configured.
Cannot combine with Session.

```yaml
Type: System.String
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: Computer
  Position: Named
  IsRequired: true
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -ConfigurationName

Existing WinRM endpoint used with ComputerName.
Default PowerShell.7.
Windows PowerShell endpoints can use Microsoft.PowerShell.
The endpoint must permit assembly loading.

```yaml
Type: System.String
DefaultValue: PowerShell.7
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: Computer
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

Optional credential for ComputerName.
Otherwise uses the caller identity.
For SSH authentication, create a PSSession yourself and use Session.

```yaml
Type: System.Management.Automation.PSCredential
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: Computer
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -ExcludeColumn

Remove columns from the requested or default process selection.
At least one column must remain.
Tree mode requires Name.

```yaml
Type: fullscreen.Monitoring.ProcessColumn[]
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

### -ExcludeGpuColumn

Hide GPU device columns from the requested or default selection.

```yaml
Type: fullscreen.Monitoring.GpuColumn[]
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

### -ExcludeNetworkColumn

Hide network interface columns from the requested or default selection.

```yaml
Type: fullscreen.Monitoring.NetworkColumn[]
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

Initial case-insensitive name, PID or username substring.
Press / to edit and Enter to finish. Escape dismisses the active popup or filter first; from the normal view with no filters it exits the monitor. Ctrl+U clears only the search text and keeps editing when the search is open.
Header dropdown filters combine with this text filter.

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

### -GpuColumn

GPU device columns: Device, Provider, Utilization, UsedMemory, TotalMemory,
Temperature, Render, Compute, Copy, Video, VideoEnhance, Encode, Decode,
MemoryActivity, Clock and Power.
C changes this table independently.

```yaml
Type: fullscreen.Monitoring.GpuColumn[]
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

Fill the terminal with the active view, hiding navigation, summaries, previews and help bars.
F4 toggles this presentation during the session; existing view shortcuts remain available.
The performance monitor collects metrics needed by the visible view, columns, sorts and filters.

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

### -NetworkColumn

Network interface columns: Interface, Receive, Send, Link, TotalReceived, TotalSent, Errors.
C changes this table independently.

```yaml
Type: fullscreen.Monitoring.NetworkColumn[]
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

### -RefreshRate

Maximum data-presentation refresh rate, 1 to 60 Hz.
Default 30.
The framework redraws when state changes.

```yaml
Type: System.Int32
DefaultValue: 30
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

### -SampleInterval

Delay in milliseconds between completed samples, 100 to 60000.
Default 1000 locally or 2000 remotely.
Sampling runs independently of input/rendering.

```yaml
Type: System.Int32
DefaultValue: 1000 local, 2000 remote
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

A dedicated open PSSession created through WinRM or SSH.
The caller owns the session; closing the monitor removes its collector but keeps the session open.
Cannot combine with ComputerName.

```yaml
Type: System.Management.Automation.Runspaces.PSSession
DefaultValue: ''
SupportsWildcards: false
Aliases: []
ParameterSets:
- Name: Session
  Position: Named
  IsRequired: true
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -SortBy

Cpu, Memory, Id, Name, Threads, Gpu, GpuMemory, UserName, ParentId, CpuTime, Status, Disk or Network.
Default Cpu. Use SortBy Memory to sort processes by memory usage.
Missing counters stay last in either direction.

```yaml
Type: fullscreen.Monitoring.ProcessSort
DefaultValue: Cpu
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

### -Sudo

Opt into sudo for protected Linux device telemetry. Pass a SecureString password
or PSCredential (its Password is used; its username is ignored). Null or an empty
SecureString reuses an explicitly supplied Credential.Password, or otherwise permits
only passwordless or cached sudo. A nonempty explicit sudo password takes precedence.
Omit Sudo to disable sudo, even with Credential. The collector first tries its
current permissions and non-interactive sudo; a nonempty password authenticates once before the UI starts
only when required. Rejected authentication leaves unprivileged telemetry available.

Passwords go through sudo's standard input on the collector host, never process
arguments or logs. The caller retains ownership of the supplied SecureString;
the monitor disposes its temporary copy. Sudo authenticates the collector's current
user. It does not elevate the UI, process inspection or monitor actions. Applies
to the target computer when using Session or ComputerName.

```yaml
Type: System.Security.SecureString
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
```

### -TimeoutSeconds

Remote request timeout, 1 to 120 seconds.
Default 15.
Collection errors preserve the last snapshot and display stale/error status while retrying with backoff.

```yaml
Type: System.Int32
DefaultValue: 15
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

### -Tree

Group processes by parent.
T toggles the tree; Left collapses, Right expands, Enter toggles a branch.
Filtering retains matching processes and their ancestors.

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

### -GraphType

Selects Line, Area (default), Bars, Step, Scatter or Stem for all monitor histories.
Press G to cycle these styles while the monitor is open. Applies to local and remote
monitoring, dashboard panels and detail/header graphs. Sixel is selected automatically
when supported; other terminals use native XenoAtom line/sparkline controls.
Histogram and BoxPlot summarize distributions and are available on reusable Chart
controls rather than monitor panels with time axes.

```yaml
Type: fullscreen.Charts.GraphKind
DefaultValue: Area
SupportsWildcards: false
Aliases:
- GraphKind
ParameterSets:
- Name: (All)
  Position: Named
  IsRequired: false
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: false
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues:
- Line
- Area
- Bars
- Step
- Scatter
- Stem
HelpMessage: ''
```

### -View

Processes, Services, Network, Gpu, Users, Dashboard or Disks.
Overview remains an alias for Processes.
Keys 1 through 7 switch to Processes, Services, Network, GPU, Disks, Users and Dashboard respectively. F8 also opens Users.
Processes is the default. Press A or right-click a process/service for confirmed actions.
Service headers provide sorting and column filters; F6 cycles sort columns and R reverses.
P pauses; Q or Ctrl+Q exits.

```yaml
Type: fullscreen.Monitoring.MonitorView
DefaultValue: Processes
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

## OUTPUTS

## NOTES

## RELATED LINKS

- [fullscreen documentation](https://github.com/trackd/fullscreen)

- [System monitor guide](https://github.com/trackd/fullscreen/blob/main/docs/guides/system-monitor.md)
