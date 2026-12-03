# Terminal graphics

Charts select Sixel when the terminal reports support, then fall back to terminal
cells. Charts do not require the separate Sixel PowerShell module. Image controls
send PNG directly over Kitty, or PNG/JPEG/GIF over iTerm2 Inline; the optional
Sixel module converts images for Sixel transport.

Use `-ChartRenderer Native` to force terminal cells. Renderer choices vary by
command; use its parameter help for supported modes. ReGIS is an experimental
alternative that requires a compatible terminal and explicit selection.

Press **F12** to inspect renderer selection, graphics support, cell/pixel geometry
and timing, including while a dialog is open. The compact card separates chart
rendering from image transports. Click section headings to expand them, or use
**Shift+F12** for timing and layout details while retaining editor focus.
For misplaced images or stale
regions, record the terminal/version, window dimensions and geometry shown by F12.
Retry after resizing and compare Native mode. SSH and multiplexers may affect
capability detection.

Image and Markdown controls accept `Protocol = 'Auto'`, `'Kitty'`, `'Sixel'`, or
`'Inline'` in their Property hashtable. Explicit selections override detection;
incompatible image files produce a notice instead of switching protocols.
Try `./examples/MediaTabs.ps1 -Protocol Kitty` to select a transport for the demo.

Chart zoom is opt-in with EnableZoom. Shift-drag selects a range where supported.
See the [chart cookbook](charts.md) for input and chart examples.
