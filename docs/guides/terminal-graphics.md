# Terminal graphics

Chart rendering and image transport are separate choices.

| Content | Default behavior | Optional module |
| --- | --- | --- |
| Charts | Sixel when reported, otherwise terminal cells | None |
| PNG images | Direct Kitty transport when available | None |
| PNG/JPEG/GIF images | Direct iTerm2 Inline transport when available | None |
| Images needing Sixel conversion | Convert through the Sixel module | Sixel |

## Choose a chart renderer

Use `-ChartRenderer Native` to force terminal cells. Renderer choices vary by command; its
parameter help lists supported modes.

ReGIS is experimental and requires a compatible terminal plus explicit selection. Chart
rendering never requires the separate Sixel PowerShell module.

## Choose an image protocol

Image and Markdown controls accept `Protocol = 'Auto'`, `'Kitty'`, `'Sixel'`, or `'Inline'`
in their Property hashtable. Explicit selections override detection; incompatible image
files produce a notice instead of switching protocols.

Try the media example with an explicit transport:

```powershell
./examples/MediaTabs.ps1 -Protocol Kitty
```

See [optional integrations](integrations.md#images-and-sixel) for supported files, sizing,
decoding, and caching.

## Inspect graphics and timing

Press **F12** for renderer selection, graphics support, cell/pixel geometry, and timing—even
while a dialog is open. The compact card separates chart rendering from image transports.

Click section headings to expand them. **Shift+F12** toggles timing and layout details while
retaining editor focus.

## Diagnose misplaced or stale output

Record the terminal name/version, window dimensions, and geometry shown by F12. Retry after
resizing and compare Native chart mode.

SSH and multiplexers can affect capability detection. An explicit image protocol can test a
known transport independently of chart selection.

### Visible Kitty Base64 on Windows

Concurrent console dimension reads can make ConPTY insert a cursor-position query inside
fragmented graphics output. Fullscreen's Windows host sends complete Kitty packets through
raw UTF-8 writes and restores the previous console writer when the app closes. This also
covers native TextMate visuals hosted by Fullscreen.

For Contour captures, `pty.input` records application-to-terminal traffic. `pty.output`
records the opposite direction and cannot establish image-packet integrity. Check for an
unexpected escape sequence inside an `ESC_G` packet. Independent writers can still
interleave terminal output; a passing stress test does not guarantee atomic I/O in every
host.

## Chart interaction

Zoom is opt-in with `EnableZoom`. Shift-drag selects a range where supported. See the [chart
cookbook](charts.md) for input and chart examples.
