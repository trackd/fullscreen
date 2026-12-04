# Object exploration

Pipe objects to [Show-ObjectTable](../en-US/Show-ObjectTable.md) to browse them in an
interactive table. The viewer keeps the original objects available for inspection and
optional output.

```powershell
Get-Process | Show-ObjectTable
```

## Choose a view

| View | What it shows |
| --- | --- |
| Formatted | The object's normal PowerShell table formatting |
| Inspect | Property kinds, short types, values, highlighted method declarations, collection items, or dictionary entries |
| JSON | A highlighted snapshot of the current object |

Switch with Tab, Shift+Tab, 1–3, or the tab headers. Browsing methods never invokes them.
Circular references, depth limits, and failing properties are marked rather than causing
errors.

## Navigate and select

| Key | Action |
| --- | --- |
| Enter or O | Browse properties or collection items in the main Formatted view |
| I | Open the separate Inspect/Details view |
| Backspace, Escape, or Back | Return to the parent |
| Space | Mark a row |
| G | Group rows |
| C | Choose columns |
| M, F10, or right-click | Open the menu |

Returning to a parent restores its selection, filters, sorting, and scroll.

## Search, filter, and sort

Use **/** for global search with plain text, `wildcard:`, or `regex:` patterns. Click a
column or press **S** to sort; **R** reverses the order.

Use **F** or right-click a column header for a case-insensitive column filter. Column
filters combine with AND and with the global search.

Headers show **▾** when filtering is available and **◆** when a filter is active. Clear
removes the current column filter; **F** also offers Clear column filters.

Escape clears all filters before returning to a parent node. Filters survive child
inspection and view changes.

## Explore JSON

| Key or gesture | Action |
| --- | --- |
| Up/Down | Navigate lines |
| Left | Collapse the current object/array or its parent |
| Right | Expand |
| Enter/Space | Toggle a branch |
| Click ▾/▸ in the gutter | Fold with the mouse |
| Drag or Shift+arrows | Select JSON text |
| Ctrl+A/C | Copy the complete original JSON, including folded branches |

Fold state is retained for the latest 16 JSON snapshots. Searching with **/** expands folded
content to find hidden values. Enter during search, or **N**, finds the next match.

Values are colored by type and displayed ANSI colors are retained. Truncated JSON remains
available as plain text.

## Return original objects

With `-PassThru`, Enter in the root Formatted table returns marked objects or the current
selection. **Q** cancels. **O** still browses the current object.

Displaying and serializing objects runs property getters, which can execute custom code.
