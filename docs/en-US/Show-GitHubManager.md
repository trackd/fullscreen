---
document type: cmdlet
external help file: fullscreen.dll-Help.xml
HelpUri: https://x64.se/fullscreen/cmdlets/show-githubmanager/
Locale: en-US
Module Name: fullscreen
ms.date: 10-28-2026
PlatyPS schema version: 2024-05-01
title: Show-GitHubManager
---

# Show-GitHubManager

## SYNOPSIS

Monitor and review GitHub development activity in a fullscreen TUI.

## SYNTAX

### __AllParameterSets

```
Show-GitHubManager [[-Path] <string>] [-Repository <string>] [-HostName <string>]
 [-View <GitHubView>] [-ReadOnly] [-RefreshInterval <int>] [-PageSize <int>] [-Theme <Object>]
 [-Minimal] [<CommonParameters>]
```

## ALIASES

fgh


## DESCRIPTION

Browse repository issues, open pull requests, workflow runs and workflows in a
fullscreen terminal app. Inspect discussions, diffs, checks and reviews, with
status colors matching GitHub conventions.

In Pull requests, press Enter to inspect the full patch. Press A and choose
**View file diff** to jump to one file from the downloaded patch.

Enter opens details or a run monitor with jobs, steps, published logs and artifact
downloads. GitHub normally makes job logs available after a job completes; this
is not a live console stream. A or right-click opens actions such as commenting,
reviewing, rerunning jobs and dispatching workflows. Changes require confirmation
and remain subject to GitHub permissions and protection rules.

Requires the GitHub CLI (gh), already signed in with gh auth login. The command
does not sign in for you and produces no pipeline output.

## EXAMPLES

### Example 1: Review repository pull requests

Uses the existing gh CLI authentication.

```powershell
Show-GitHubManager -Repository trackd/fullscreen -View PullRequests
```

### Example 2: Monitor workflow runs

ReadOnly disables write actions such as approvals and reruns.

```powershell
Show-GitHubManager -Repository trackd/fullscreen -View Runs -RefreshInterval 15 -ReadOnly
```

### Example 3: Browse issues fullscreen

PageSize bounds each request.

```powershell
Show-GitHubManager -Repository trackd/fullscreen -View Issues -PageSize 25 -Minimal -Theme Monokai
```

## PARAMETERS

### -HostName

GitHub hostname, default github.com.
Supports authenticated GitHub Enterprise hosts through gh.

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

### -PageSize

List results per page, 1 through 100; default 50.
Bracket keys move pages.
The issues endpoint also returns PRs, which are excluded from the issue grid.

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

### -Path

Literal filesystem working directory for gh repository inference.
Defaults to the current filesystem directory; not required to be a Git checkout when Repository is provided.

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
  ValueFromPipeline: false
  ValueFromPipelineByPropertyName: true
  ValueFromRemainingArguments: false
DontShow: false
AcceptedValues: []
HelpMessage: ''
```

### -ReadOnly

Hide all GitHub mutations; retain inspection and failed-step log viewing.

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

### -RefreshInterval

Refresh the active tab every 1 through 3600 seconds, default 30.
Expanded details pause automatic refresh.
F5 refreshes manually.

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

### -Repository

GitHub owner/name.
Repo is an alias.
When omitted, gh infers it from the current Git checkout.

```yaml
Type: System.String
DefaultValue: ''
SupportsWildcards: false
Aliases:
- Repo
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

### -Theme

Choose a built-in theme or customize the colors used for pull requests, issues and workflow runs. Tab completes built-in names. Defaults to the current fullscreen colors.

For example, `-Theme @{ Base = 'Monokai'; Success = '#a6e22e'; Error = '#ff5555' }` changes approved or successful indicators and failed or rejected indicators.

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

### -View

Initial tab: Issues, PullRequests, Runs or Workflows.
Defaults to PullRequests.

```yaml
Type: fullscreen.Commands.GitHubView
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

## OUTPUTS

## NOTES

## RELATED LINKS

- [fullscreen documentation](https://github.com/trackd/fullscreen)
