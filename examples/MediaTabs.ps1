#Requires -Version 7.6
<#
.SYNOPSIS
Show built-in images and Markdown in two tabs, without optional modules.
.DESCRIPTION
A single-file media example with three PNGs loaded from web URLs. The Images tab combines
a large left image, a centered thumbnail and a right-aligned portrait. The Markdown
tab contains headings, a web image, a table, a task list and a plain code panel.
Images download asynchronously and are cached for the lifetime of their controls.
.PARAMETER Theme
Fullscreen palette name or custom palette. Defaults to Dark Modern.
.PARAMETER Minimal
Hide the surrounding application chrome.
.PARAMETER Protocol
Image transport: Auto, Kitty, Sixel, or Inline (iTerm2). Sixel uses the optional converter.
.PARAMETER DefinitionOnly
Return the validated layout without opening a terminal. Image URLs remain
available so the returned definition can be opened in the designer afterwards.
.EXAMPLE
./MediaTabs.ps1
.EXAMPLE
./MediaTabs.ps1 -Theme Monokai -Minimal
.EXAMPLE
./MediaTabs.ps1 -Protocol Kitty
.EXAMPLE
./MediaTabs.ps1 -DefinitionOnly | Show-TuiDesigner
.OUTPUTS
A layout definition with DefinitionOnly; otherwise the result from Invoke-Tui.
.NOTES
Use a Kitty- or iTerm2-compatible terminal for module-free PNG rendering.
A Sixel-only terminal needs image conversion and cannot show these PNGs directly.
Try a window of at least 100 columns by 38 rows. Scroll each tab as needed.
Internet access is required for the image URLs.
#>
[CmdletBinding()]
param(
    [object]$Theme = 'Dark Modern',
    [ValidateSet('Auto', 'Kitty', 'Sixel', 'Inline')]
    [string]$Protocol = 'Auto',
    [switch]$Minimal,
    [switch]$DefinitionOnly
)

$ErrorActionPreference = 'Stop'
if (-not (Get-Module -Name fullscreen)) {
    $modulePath = Join-Path $PSScriptRoot '../output/fullscreen.psd1'
    if (Test-Path -LiteralPath $modulePath) {
        Import-Module $modulePath
    }
    else {
        Import-Module fullscreen
    }
}

# PNG URLs work directly in Kitty and iTerm2, without an image codec module.

# Width/Height describe the whole Image control, including its two caption rows.
# The terminal preserves the source aspect ratio within the remaining rectangle.
$large = New-TuiControl Image -Id landscape -Text 'Landscape · 48 x 16 cells' -Property @{
    Protocol = $Protocol
    Path = 'https://placehold.co/720x400/183e4b/ffd58c.png?text=Landscape'
    Width = 48
    Height = 16
    HorizontalAlignment = 'Start'
}
$thumbnail = New-TuiControl Image -Id thumbnail -Text 'Square · 24 x 8' -Property @{
    Protocol = $Protocol
    Path = 'https://placehold.co/320x320/306450/ffd58c.png?text=Square'
    Width = 24
    Height = 8
    HorizontalAlignment = 'Center'
}
$portrait = New-TuiControl Image -Id portrait -Text 'Portrait' -Property @{
    Protocol = $Protocol
    Path = 'https://placehold.co/280x480/483f6c/ffd58c.png?text=Portrait'
    # Omitted dimensions use the native footprint and shrink in smaller containers.
    HorizontalAlignment = 'End'
}

$leftColumn = New-TuiControl VStack -Id leftColumn -Property @{
    Width = 52
    Spacing = 1
    VerticalAlignment = 'Start'
} -Child @(
    (New-TuiControl Text -Id largeLabel -Text 'LEFT · large landscape' -Property @{ Bold = $true })
    $large
    (New-TuiControl Text -Id largeCaption -Text "A wide source fits a wide control.`nThe image keeps its aspect ratio." -Property @{ Width = 48 })
)
$rightColumn = New-TuiControl VStack -Id rightColumn -Property @{
    Width = 30
    Spacing = 1
    VerticalAlignment = 'Start'
} -Child @(
    (New-TuiControl Text -Id smallLabel -Text 'CENTER · small square' -Property @{ Bold = $true })
    $thumbnail
    (New-TuiControl Text -Id tallLabel -Text 'RIGHT · automatic native size' -Property @{ Bold = $true })
    $portrait
)
$imageLayout = New-TuiControl VStack -Id imageLayout -Property @{ Spacing = 1 } -Child @(
    (New-TuiControl Text -Id imageIntro -Text 'Three PNGs, two columns, three sizes. Resize the terminal to explore the layout.')
    (New-TuiControl HStack -Id imageColumns -Property @{ Spacing = 4 } -Child $leftColumn, $rightColumn)
    (New-TuiControl Text -Id imageFooter -Text 'The right column centers the thumbnail and right-aligns the portrait within 30 cells.')
)
$imageTab = New-TuiControl ScrollViewer -Id imagesTab -Property @{
    TabTitle = 'Images · placement & sizing'
    Options = @{ HorizontalScrollEnabled = $true }
} -Child $imageLayout

$markdown = @'
# A document with an image

This tab uses the **Markdown** control. Its image is a web PNG from the same
image service as the gallery. No Markdown or image module is loaded.

![Landscape](https://placehold.co/720x400/183e4b/ffd58c.png?text=Landscape)

## Placement and sizing

| Image | Control size | Placement |
| --- | --- | --- |
| Landscape | 48 x 16 cells | Left column |
| Square | 24 x 8 cells | Centered in the right column |
| Portrait | Automatic native size | Right edge of the right column |

The control dimensions include the caption. The remaining area fits the image
without changing its aspect ratio. Omit dimensions for automatic native sizing.
Images shrink when space is limited and never enlarge by default. To enlarge an
Image explicitly, set AllowUpscale to true. Markdown images use the available
document width and a bounded height, with the same no-upscale default.

> Inline Markdown needs only Text. Use BaseDirectory for relative local images,
> or Path by itself to read a real Markdown file.

## A code panel without TextMate

The unnamed fence below uses the built-in, single-color code panel.

```
Get-Process |
    Sort-Object -Property CPU -Descending |
    Select-Object -First 5
```

- [x] Web images loaded without optional modules
- [x] Native Markdown and code panels
- [x] Cached images and layout that reflows when resized
'@
$document = New-TuiControl Markdown -Id document -Text $markdown -Property @{ Protocol = $Protocol }
$markdownTab = New-TuiControl ScrollViewer -Id markdownTab -Property @{
    TabTitle = 'Markdown · web image'
    Options = @{ HorizontalScrollEnabled = $false }
} -Child $document
$tabs = New-TuiControl Tabs -Id mediaTabs -Property @{
    VerticalAlignment = 'Stretch'
} -Child $imageTab, $markdownTab
$layout = New-TuiDefinition -Title 'Images + Markdown · built-in controls' -Root $tabs
if ($DefinitionOnly.IsPresent) {
    return $layout
}
$null = $layout | Invoke-Tui -Theme $Theme -Minimal:$Minimal
