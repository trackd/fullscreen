# Optional integrations

The built-in apps need no other PowerShell modules. These are used when present;
executables must be on `PATH`.

| Dependency | Used by | Setup | Without it |
| --- | --- | --- | --- |
| [TextMate](https://www.powershellgallery.com/packages/TextMate) module | Source syntax highlighting and Markdown fenced code | `Install-Module TextMate -Scope CurrentUser` | Source remains readable as plain text. Markdown rendering is built in. |
| [Sixel](https://www.powershellgallery.com/packages/Sixel) module | Image conversion for Sixel terminals and formats needing a codec | `Install-Module Sixel -Scope CurrentUser`, plus a Sixel-capable terminal | Kitty PNG and iTerm2 PNG/JPEG/GIF previews work directly. Charts are unaffected. |
| [`git`](https://git-scm.com/) | [Show-GitManager](../en-US/Show-GitManager.md) | Install Git. | Git views are unavailable. |
| [GitHub CLI](https://cli.github.com/) (`gh`) | [Show-GitHubManager](../en-US/Show-GitHubManager.md) | Install `gh`, then `gh auth login`. | GitHub views are unavailable. |
| [Azure CLI](https://learn.microsoft.com/cli/azure/) (`az`) | [Show-AzureDevOpsManager](../en-US/Show-AzureDevOpsManager.md) | `az extension add --name azure-devops`, then `az login`. | Azure DevOps views are unavailable. |

Spectre controls display renderables created by the caller; load the module that
produces them, such as TextMate, first.

Markdown uses the Markdig parser shipped with PowerShell. Fullscreen does not
ship another parser assembly. Supply inline Markdown through `Text` or `Bind`,
or use `Path` alone to read a real Markdown file. Local images resolve from that
file's directory; inline documents use `BaseDirectory` or the definition directory.
HTTP(S) images download asynchronously, with a 20-second timeout, cancellation
on source changes or shutdown, and the same image limits as local files.
Image previews preserve aspect ratio and scale down to fit their control. Without
explicit dimensions, they request their native cell footprint. Small images stay
at native pixel size; set the Image control's `AllowUpscale` property to true to
enlarge them. These defaults also apply to images inside Markdown.
The Image and Markdown controls accept `Protocol = 'Auto'`, `'Kitty'`, `'Sixel'`,
or `'Inline'` (iTerm2). This is separate from the chart renderer. Explicit choices
override missing protocol detection; they do not convert incompatible files.
Kitty's protocol also accepts decoded RGB/RGBA and newer palette-indexed pixels;
our dependency-free file transport currently sends PNG payloads directly.
Image previews cache file bytes and fitted terminal payloads. Change `Path` to
show another image; C# callers can use `ImagePreview.Reload()` after editing a file.
Direct image files are limited to 16 MiB and 64 megapixels. Images that intersect
a popup or the edge of a scroll viewport are hidden until fully visible.
