# fullscreen Designer for VS Code

Build terminal interfaces for PowerShell tools and XenoAtom C# apps in a visual
editor inside VS Code.

## What you can do

- **Build visually.** Drag controls into place and edit their properties to
  arrange forms, menus, tables, and dashboards.
- **Try it as you go.** Use the preview to navigate your layout, test inputs, and
  see how it looks at different terminal sizes and with different colors.
- **Start from an example.** Browse editable templates for forms, settings
  screens, and operations dashboards. Data-focused examples include sample
  records to explore.
- **Take it to PowerShell.** Read the generated PowerShell beside the designer,
  then open a companion script to wire up your actions and run it from your
  terminal.
- **Export a XenoAtom C# app.** Turn on **XenoAtom native only** to work with
  native XenoAtom controls. Use **Open C# in Editor** to open the generated
  source beside your design, or **Copy C#** to paste it into your own file.

## Get started

1. In the Command Palette, run **fullscreen Designer: New TUI Layout** to
   create a file and open it in the designer. Use **fullscreen Designer: Open TUI Layout**
   for an existing file, or right-click a `.tui.json` file in Explorer and choose
   **Open TUI Layout**.
2. Select **Templates** to pick an example, or **Blank layout** to start from
   scratch. Save your changes with **File → Save**.

Use the chevrons on the inside edges of the sidebars to collapse each dock to a slim rail. Click the rail chevron to reopen the dock. **Controls**, **Layers**, and **Generated code** also have their own header chevrons. Open **Panels** in the layout preview to hide either sidebar, the preview settings, or the generated code. **Focus preview** hides all four and gives the terminal more room. Toggle it again to restore your previous view. **Reset workspace layout** restores the default panel visibility and sidebar widths. In a wide editor, drag a divider or focus it and use the arrow keys to resize a sidebar.

## Run your design

**PowerShell** — Use **Open PowerShell preview** to see the generated code. When
you’re ready to add behavior, choose **Open companion script**.

Install the fullscreen PowerShell module to run your design in a terminal.
For IntelliSense when editing your companion script, install the Microsoft
PowerShell extension. [fullscreen docs](https://x64.se/fullscreen/) ·
[Microsoft PowerShell extension](https://marketplace.visualstudio.com/items?itemName=ms-vscode.PowerShell)

**XenoAtom C#** — Save the generated source as a `.cs` file and run it with
`dotnet run --file YourApp.cs` using the .NET 10 SDK or later. The export
includes the XenoAtom package reference, the selected preview palette, and an
**Exit (Ctrl+Q)** button. Layout data initializes the native controls. Add your
application actions and live data connections in C#.

Turn on **XenoAtom native only**, then open **Templates**. Choose a starter
to open its C# output. Examples include a project workspace, release desk,
relay dashboard, studio routing panel, and incident runbook.

You can also [try the designer in your browser](https://x64.se/fullscreen/designer/).
