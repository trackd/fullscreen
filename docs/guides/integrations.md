# Optional integrations

Fullscreen's built-in apps and Markdown control work without additional PowerShell modules.
Optional integrations add syntax highlighting, image decoding, or access to an external
service.

- [Choose a rendering control](#choose-a-rendering-control)
- [TextMate versions and native output](#textmate-versions-and-native-output)
- [Spectre renderables](#spectre-renderables)
- [Images and Sixel](#images-and-sixel)
- [External command-line tools](#external-command-line-tools)

## Choose a rendering control

| You have | Use | Optional dependency |
| --- | --- | --- |
| Plain text | `Text` | None |
| A Markdown document | `Markdown` | None; uses PowerShell's Markdig parser |
| Source text to highlight | `TextMate`, or its `Code` alias | TextMate module |
| An existing Spectre `IRenderable` | `Spectre` | The module or assembly that created it |
| An image path or HTTP(S) URL | `Image` | Sixel only when conversion is needed |

`Bind` supplies source text to TextMate/Code, a runtime renderable to Spectre, and an image
path or URL to Image. Keep runtime objects in `Invoke-Tui -State`, rather than serialized
layout defaults.

## TextMate versions and native output

| TextMate version | Rendering path |
| --- | --- |
| Earlier than 0.4.0 | Existing Spectre renderable through fullscreen's Spectre bridge |
| 0.4.0 or newer | `Format-TextMate -OutputFormat Fullscreen`, attached as a native XenoAtom visual |
| Not available | Source stays readable as plain text; default Markdown uses the built-in renderer |

**TextMate 0.4.0 is still in development.** Native output is being refined in [TextMate PR
#45](https://github.com/trackd/TextMate/pull/45). Installing the current Gallery release
does not provide that unreleased API. Older releases continue to work through the Spectre
bridge.

### Highlight source text

The same definition works with both supported TextMate paths:

```powershell
$source = New-TuiControl TextMate -Id source -Bind source -Property @{
    Language = 'powershell'
    Height = 12
}
New-TuiDefinition -Title 'Source' -Root $source -State @{
    source = 'Get-Process | Sort-Object CPU -Descending'
} | Invoke-Tui
```

`Code` is a compatibility name for the same control. Existing definitions do not need to be
renamed. `Language` accepts a TextMate language ID or an extension, such as `powershell` or
`.ps1`.

Fullscreen loads an installed TextMate module when highlighting is requested; it never
installs one automatically. To use a development build, import that build before starting
the TUI. Load fullscreen first so native output uses its XenoAtom assembly and load context.

Resizing reuses the returned visual or renderable. Changing the bound source requests a new
highlighted result. A missing grammar or failed conversion leaves the source readable;
explicitly requested languages include an explanatory notice.

### Use the native API directly

TextMate 0.4.0+ also exposes `.ToFullscreen()` on its document object:

```powershell
$document = 'Get-Process' | Format-TextMate -Language powershell
$visual = $document.ToFullscreen()
```

This returns a native visual for a XenoAtom host. Ordinary fullscreen definitions can use
the TextMate control instead; it requests native output automatically. The built-in Markdown
control remains independent of TextMate.

## Spectre renderables

The Spectre control still accepts existing `Spectre.Console.Rendering.IRenderable` objects,
regardless of the installed TextMate version. It uses the producer's Spectre assembly and
supports objects from a separate assembly load context.

Load the producer before creating its objects. For example:

```powershell
Import-Module PwshSpectreConsole
$renderable = [Spectre.Console.Panel]::new(
    [Spectre.Console.Markup]::new('[green]Ready[/]')
)
$panel = New-TuiControl Spectre -Id panel -Bind panel
New-TuiDefinition -Root $panel | Invoke-Tui -State @{ panel = $renderable }
```

For TextMate source, prefer the `TextMate` control (`Code` alias). It selects native
XenoAtom output with TextMate 0.4.0+ and uses the Spectre bridge automatically with older
versions. An existing Spectre object from an older TextMate version can also be passed
directly to the `Spectre` control.

## Images and Sixel

Kitty can display PNG files directly. The iTerm2 inline protocol can display PNG, JPEG, and
GIF files directly. These paths need neither TextMate nor Sixel.

The optional [Sixel module](https://www.powershellgallery.com/packages/Sixel) handles Sixel
conversion and formats needing a decoder:

```powershell
Install-Module Sixel -Scope CurrentUser
```

### Placement and protocol selection

Image previews preserve aspect ratio and shrink to fit their controls. With no explicit
dimensions, they request their native cell footprint. Small images stay at native pixel size
unless `AllowUpscale` is enabled on the Image control.

Image and Markdown accept `Protocol = 'Auto'`, `'Kitty'`, `'Sixel'`, or `'Inline'` (iTerm2).
This is separate from the chart renderer. An explicit choice overrides detection but does
not convert an incompatible file silently.

Kitty also accepts decoded RGB/RGBA and palette-indexed pixels. Fullscreen's dependency-free
file transport sends PNG data directly; it does not decode those pixel formats itself.

Images crossing a popup or scroll-viewport edge remain hidden until fully visible. See
[terminal graphics](terminal-graphics.md) for diagnostics and overrides.

### Sources, limits, and caching

Local and remote image sources have a **16 MiB / 64-megapixel** limit before direct
rendering or optional Sixel decoding. HTTP(S) downloads run asynchronously with a 20-second
timeout and cancellation on source changes or shutdown.

Within one application, successfully loaded sources share a **16-entry, 32 MiB LRU cache**.
Repeated URLs share an in-flight download. Changing one control does not cancel a request
still used by another.

Each control keeps its own placement ID and fitted payload. Cache eviction leaves visible
images intact; closing the application releases the shared cache.

Change `Path` to show another image. C# callers can use `ImagePreview.Reload()` after
editing a file. Reload invalidates the shared source for future reads while other controls
keep their existing images.

### Images inside Markdown

Use `Text` or `Bind` for inline Markdown, or `Path` alone for a real Markdown file. Relative
images resolve from that file's directory. Inline documents use `BaseDirectory`, defaulting
to the definition directory.

The [control cookbook](controls.md#example-7-highlight-source-and-show-an-image) has a
complete example. The runnable [MediaTabs.ps1](../../examples/MediaTabs.ps1) demonstrates
web images, sizing, and Markdown without optional modules.

## External command-line tools

These executables must be on `PATH`. Authentication belongs to the tool and the current user
session.

| Tool | Used by | Setup | Without it |
| --- | --- | --- | --- |
| [`git`](https://git-scm.com/) | [Show-GitManager](../en-US/Show-GitManager.md) | Install Git | Git views are unavailable |
| [GitHub CLI](https://cli.github.com/) (`gh`) | [Show-GitHubManager](../en-US/Show-GitHubManager.md) | Install `gh`, then `gh auth login` | GitHub views are unavailable |
| [Azure CLI](https://learn.microsoft.com/cli/azure/) (`az`) | [Show-AzureDevOpsManager](../en-US/Show-AzureDevOpsManager.md) | Add the `azure-devops` extension, then `az login` | Azure DevOps views are unavailable |
