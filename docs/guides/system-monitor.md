# System monitor

Run `ftop` for processes or `ftop -View Dashboard` for hardware history. See
[Show-SystemMonitor](../en-US/Show-SystemMonitor.md) for all parameters.

[Screenshots of every monitor view](screenshots.md#system-monitor), including
minimal layouts, details and keyboard action confirmations.

## Views and controls

| Key | View | Main use |
| --- | --- | --- |
| 1 | Processes | Sort/filter processes, inspect details and process trees |
| 2 | Services | Inspect state and available service actions |
| 3 | Network | Interface rates, history and addresses |
| 4 | GPU | Device and process activity where exposed |
| 5 | Disks | Read/write throughput, IOPS, capacity and latency |
| 6 | Users | Logged-in users and their processes |
| 7 | Dashboard | CPU, memory, disk read/write, network and GPU overview |

Press **?** for keys. **D** toggles details, **P** pauses display, **T** toggles trees, **C**
chooses columns, and **A** or right-click opens actions.
**Esc** dismisses the active popup or filter first; from the normal view it exits the app.
Histories continue collecting across tabs and while an embedded monitor is hidden;
hidden views defer rendering until shown.
Read/write and receive/send histories share a plot and scale: green is read/receive,
purple is write/send. Their relative heights show their actual relative rates.
The dashboard shows current rates only, with each direction paired on one row.
Per-core readings and the memory breakdown are available with **D**; the dashboard
reserves that space for history graphs. CPU temperature stays beside the core/thread
count. Other resource views show per-direction current, peak and average values.

### Actions and permissions

Actions require confirmation and use your existing permissions. Logging off a Windows
session closes applications and may lose unsaved work.

The footer shows the current view's action keys: **F7** stops the selected process;
services use **F5** to start, **F7** to stop and **F9** to restart. In Users, **X** opens
the session logoff picker. **A** opens the full action menu.

### Network and disk navigation

In Network, **[** and **]** select aggregate or individual-interface history. In Disks,
arrow keys select a drive or switch activity/latency details. Drive cards combine mapped
filesystem capacity with device activity. Identified stacked storage layers are excluded
from overview totals.

## Reading the metrics

A missing counter is unknown, not zero. Some rates need a second sample.

### CPU and temperatures

CPU load describes logical processors. Temperatures are physical sensors; package readings
are not duplicated across threads. Missing temperatures stay hidden. Windows/macOS CPU
temperature currently needs another sensor provider.

### Memory

Available memory includes reclaimable memory. Cache, free, commit and swap have different
meanings and must not be added together. Commit is reserved virtual memory, not physical RAM
use; Linux may allow it to exceed its limit.

### Disks

Disk capacity describes mapped filesystems; device I/O covers the whole disk. Busy
percentage is not a reliable saturation measure for parallel storage. Queue and latency
semantics vary by OS. A filesystem spanning several disks may appear separately rather than
receive guessed I/O attribution.

### GPU

GPU engine counters can overlap. Shared/unified memory is not dedicated VRAM; summing
process allocations may double-count buffers. Detection of a display adapter does not
guarantee acceleration counters.

### Virtual machines

VMs show guest devices and counters. Hyper-V/VMware synthetic displays do not imply access
to the host GPU; assigned hardware needs a guest driver.

### Users

Users lists login sessions, not every service account owning a process.

## Remote monitoring

The caller owns the session:

```powershell
$session = New-PSSession -ComputerName server01
try {
    Show-SystemMonitor -Session $session -View Dashboard -SampleInterval 2000
}
finally {
    Remove-PSSession -Session $session
}
```

Use a larger SampleInterval on slow links. Errors retain the last snapshot and show
stale/error status while retrying. Hardware support and access checks apply on the target.
With `-Sudo`, the target's collector can elevate protected telemetry reads when needed;
the client displaying the TUI is not elevated.

## Permissions and optional Linux elevation

Start without elevation. Some driver counters need additional access. Supplying `-Sudo`
opts into fallback on the collector host. Pass `$null` or an empty SecureString to reuse
`-Credential.Password`, when supplied, or otherwise use passwordless or cached sudo:

```powershell
ftop -View Gpu -Sudo $null
```

To provide a password, pass a SecureString. Read it before starting the UI:

```powershell
$sudoPassword = Read-Host -Prompt 'Sudo password on the collector host' -AsSecureString
ftop -View Gpu -Sudo $sudoPassword
```

`-Sudo` also accepts a PSCredential and uses its password. For remote monitoring, you can
reuse the same credential explicitly or let an empty `-Sudo` reuse it:

```powershell
$credential = Get-Credential -UserName 'linux-user'
ftop -ComputerName linux-host -Credential $credential -Sudo $credential
ftop -ComputerName linux-host -Credential $credential -Sudo $null
```

An explicit nonempty sudo password takes precedence over `-Credential.Password`.
The monitor authenticates only when ordinary permissions and non-interactive sudo are
insufficient. Authentication happens before the UI starts; a rejected password leaves
unprivileged telemetry available. Omit `-Sudo` entirely to disable elevation. The password
belongs to the current user on the collector host; the sudo credential's username is
ignored. A supplied `-Credential` alone never enables sudo.

For remote monitoring, these sudo attempts run on the target computer and can expose
protected counters there. The UI and monitor actions keep the remote account's normal
permissions.

## Troubleshooting

Use **F12** for timing, terminal geometry and renderer diagnostics. See [terminal
graphics](terminal-graphics.md) for chart display issues. Missing sensor values may mean
that the OS/driver does not expose them to this process. Provider implementation and
validation limits are documented for [contributors](../maintainers/telemetry.md).
