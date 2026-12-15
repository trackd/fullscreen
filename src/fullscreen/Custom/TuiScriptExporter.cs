using System.Globalization;
using System.Text;

namespace fullscreen.Custom;
/// <summary>Exports runnable scaffolding while preserving existing application scripts.</summary>
public static class TuiScriptExporter {
#if !FULLSCREEN_BROWSER_DESIGNER
    /// <summary>Gets the script and optional layout paths for an export.</summary>
    /// <param name="path">The requested .ps1, .psd1 or .json export path.</param>
    /// <param name="linkedLayout">Whether a .ps1 export uses a sibling .tui.psd1 file.</param>
    /// <returns>The script path and optional linked layout path.</returns>
    public static (string Script, string? Layout) Paths(string path, bool linkedLayout = false) {
        string target = Path.GetFullPath(path);
        string extension = Path.GetExtension(target);
        if (extension.Equals(".ps1", StringComparison.OrdinalIgnoreCase)) {
            return (target, linkedLayout ? Path.ChangeExtension(target, ".tui.psd1") : null);
        }
        if (extension.Equals(".psd1", StringComparison.OrdinalIgnoreCase) || extension.Equals(".json", StringComparison.OrdinalIgnoreCase)) {
            return (Path.ChangeExtension(target, ".ps1"), target);
        }
        throw new ArgumentException("Export to a .ps1, .psd1 or .json path.");
    }

    /// <summary>Writes a scaffold or linked definition without overwriting existing scripts.</summary>
    /// <param name="document">The layout document to validate, render, or serialize.</param>
    /// <param name="path">The filesystem or resource path.</param>
    /// <param name="linkedLayout">Whether to write a separate layout file loaded by the script. Defaults to
    /// false.</param>
    /// <param name="overwriteLayout">Whether an existing linked layout file may be replaced. Defaults to
    /// false.</param>
    public static void Export(
        TuiDocument document,
        string path,
        bool linkedLayout = false,
        bool overwriteLayout = false
    ) => Export(document, path, linkedLayout, overwriteLayout, createScript: true);

    /// <summary>Exports a scaffold or definition with optional companion generation.</summary>
    /// <param name="document">The validated layout to export.</param>
    /// <param name="path">The requested .ps1, .psd1 or .json path.</param>
    /// <param name="linkedLayout">Whether a .ps1 export uses a sibling layout.</param>
    /// <param name="overwriteLayout">Whether existing layout data may be replaced.</param>
    /// <param name="createScript">Whether to create a missing scaffold.</param>
    public static void Export(
        TuiDocument document,
        string path,
        bool linkedLayout,
        bool overwriteLayout,
        bool createScript
    ) {
        var (script, layout) = Paths(path, linkedLayout);
        if (layout is null) {
            if (!createScript) {
                throw new ArgumentException("A .ps1 export requires a script. Use .psd1 or .json for a data-only export.");
            }
            if (File.Exists(script)) {
                throw new IOException($"Script '{script}' already exists and will not be overwritten. Choose a new .ps1 path, or export a .psd1 or .json layout with its own companion script.");
            }
            TuiDocument.WriteAtomic(script, Generate(document), overwrite: false);
            return;
        }

        if (!createScript && linkedLayout) {
            throw new ArgumentException("LinkedLayout cannot be combined with Script:$false.");
        }
        string name = Path.GetFileName(layout);
        string marker = LinkedLayoutMarker(name);
        bool exists = File.Exists(script);
        bool scriptTarget = Path.GetExtension(path).Equals(".ps1", StringComparison.OrdinalIgnoreCase);
        string legacyMarker = "# Fullscreen linked layout: " + EscapeCommentText(TuiDataFile.EscapeSingleQuotedStringContent(name));
        if (scriptTarget && exists && !File.ReadLines(script).Any(line => line == marker || line == legacyMarker)) {
            throw new IOException("The existing script is not linked to this layout. Choose a new .ps1 path to preserve its code.");
        }

        if (File.Exists(layout) && !overwriteLayout) {
            throw new IOException($"Layout '{layout}' already exists. Use Force or explicitly approve replacing the layout.");
        }

        string? source = createScript && !exists ? Generate(document, name) : null;
        document.Save(layout, overwriteLayout);
        if (source is not null) {
            TuiDocument.WriteAtomic(script, source, overwrite: false);
        }
    }

#endif
    /// <summary>Generates a runnable PowerShell TUI script.</summary>
    /// <param name="document">The layout document to validate, render, or serialize.</param>
    /// <param name="layoutFile">The optional layout filename loaded by the generated script. Defaults to
    /// null.</param>
    /// <returns>The generated PowerShell source text.</returns>
    public static string Generate(TuiDocument document, string? layoutFile = null) =>
        Generate(document, layoutFile, "Default");

    internal static string Generate(TuiDocument document, string? layoutFile, string defaultTheme) {
        string theme = TuiDataFile.EscapeSingleQuotedStringContent(defaultTheme);
        var script = new StringBuilder($$"""
<#
.SYNOPSIS
Run a custom TUI created with fullscreen's designer.
.DESCRIPTION
Edit the layout with Show-TuiDesigner; wire behavior in Handler and OnTick below.
.PARAMETER Theme
fullscreen theme name.
.PARAMETER DefinitionOnly
Return the layout for designer editing without opening a terminal.
.PARAMETER State
Runtime state overriding layout defaults. Live objects belong here.
.PARAMETER Minimal
Hide surrounding application chrome. F4 toggles it while running.
.PARAMETER TickInterval
Milliseconds between callbacks and binding updates, from 16 to 60000.
.PARAMETER ChartRenderer
Chart presentation mode: Auto, Sixel, Native, or Regis.
.EXAMPLE
./MyTui.ps1
.EXAMPLE
./MyTui.ps1 -DefinitionOnly | Show-TuiDesigner
.EXAMPLE
./MyTui.ps1 -Minimal -State @{ message = 'Ready' } -TickInterval 500
.OUTPUTS
The definition with DefinitionOnly; otherwise the accepted handler result.
.NOTES
Requires fullscreen. The layout contains data; callbacks stay in this script.
#>
[CmdletBinding()]
param(
    [Parameter()]
    [object]$Theme = '{{theme}}',

    [Parameter()]
    [switch]$Minimal,

    [Parameter()]
    [switch]$DefinitionOnly,

    [Parameter()]
    [hashtable]$State = @{},

    [Parameter()]
    [ValidateRange(16, 60000)]
    [int]$TickInterval = 250,

    [Parameter()]
    [string]$ChartRenderer
)
$ErrorActionPreference = 'Stop'
if (-not (Get-Module fullscreen)) {
    Import-Module fullscreen -ErrorAction Stop
}

# Linked exports load a sibling PSD1 or JSON file. Re-exporting updates that layout
# and keeps this script intact. Inline exports embed the layout below; export future
# inline edits to a new script and copy the definition to preserve custom handlers.
$definition =

""");
        if (layoutFile is null) {
            script.AppendLine(TuiDataFile.Generate(document, compact: true));
        }
        else {
            string name = TuiDataFile.EscapeSingleQuotedStringContent(layoutFile);
            script.Append("    Import-TuiDefinition -LiteralPath (Join-Path $PSScriptRoot '").Append(name).AppendLine("')");
            script.AppendLine(LinkedLayoutMarker(layoutFile));
        }

        script.AppendLine(layoutFile is null ? "$layout = $definition | New-TuiDefinition" : "$layout = $definition");
        script.AppendLine("""
if ($DefinitionOnly.IsPresent) {
    return $layout
}
""");
        script.AppendLine();
        script.AppendLine("# STATE REFERENCE · generated for this layout");
        script.AppendLine("# State keys are application-defined; add your own keys as your tool grows.");
        script.AppendLine("# $definition.State supplies defaults; entries in runtime $state override those defaults.");
        script.AppendLine("# Callbacks receive the merged, shared hashtable. Read or assign $state['key'],");
        script.AppendLine("# or return @{ State = @{ key = value } } to update bindings.");
        foreach (var entry in document.State) {
            script.Append("#   ").Append(StateKey(entry.Key)).Append(" : layout default (").Append(entry.Value.ValueKind.ToString().ToLowerInvariant()).AppendLine(").");
        }

        foreach (var node in Nodes(document.Root)) {
            if (node.Bind.Length > 0) {
                script.Append("#   ").Append(StateKey(node.Bind)).Append(" <- ").Append(node.Id).Append(" (").Append(node.Type).Append("): ").AppendLine(BindingDescription(node));
            }

            if (node.SelectionBind.Length > 0) {
                script.Append("#   ").Append(StateKey(node.SelectionBind)).Append(" <- ").Append(node.Id).Append(" selection: ").AppendLine(EventDescription(node, "Selection"));
            }
            if (node.RangeBind.Length > 0) {
                script.Append("#   ").Append(StateKey(node.RangeBind)).Append(" <- ").Append(node.Id).AppendLine(" range: MinimumX/MaximumX, or $null when cleared.");
            }
            if (node.EdgeBind.Length > 0) {
                script.Append("#   ").Append(StateKey(node.EdgeBind)).Append(" -> ").Append(node.Id).AppendLine(": relationship edges; Bind supplies the nodes.");
            }
            if (node.SeriesCountBind.Length > 0) {
                script.Append("#   ").Append(StateKey(node.SeriesCountBind)).Append(" -> ").Append(node.Id).AppendLine(": number of leading YProperty entries to plot; mutable rows are still sampled unless DataVersionBind is set.");
            }
            if (node.HighlightSeriesBind.Length > 0) {
                script.Append("#   ").Append(StateKey(node.HighlightSeriesBind)).Append(" -> ").Append(node.Id).AppendLine(": YProperty name to highlight; use an empty string to clear highlighting.");
            }
            if (node.DataVersionBind.Length > 0) {
                script.Append("#   ").Append(StateKey(node.DataVersionBind)).Append(" -> ").Append(node.Id).AppendLine(": revision value; change it after editing bound rows in place.");
            }
        }
        foreach (var command in document.Commands) {
            if (command.EnabledBind.Length > 0) {
                script.Append("#   ").Append(StateKey(command.EnabledBind)).Append(" -> ").Append(command.Id).AppendLine(": boolean command enablement.");
            }
            if (command.VisibleBind.Length > 0) {
                script.Append("#   ").Append(StateKey(command.VisibleBind)).Append(" -> ").Append(command.Id).AppendLine(": boolean command visibility.");
            }
        }

        script.AppendLine("""

# State is shared by bindings and callbacks. Keep live objects, jobs and secrets
# here rather than in the serialized layout. Assign command output to variables.
# Input controls initialize missing bound keys from their layout defaults.
# Selection keys may be absent until selection changes; allow $null when reading them.
# Enabled, styling and Close are layout properties, not automatic runtime state keys.
$handler = @{
    # $tuiEvent.Id = control ID; $tuiEvent.Kind = event name; $tuiEvent.Value = event payload.
    # Start: empty ID, $null value; delivered once when the application starts.
    # Change: new bound input value (text, boolean, number or enum name); state is already updated.
    # Click: button activation (Close flag), or a native menu/command label.
    # Selection / Submit: original selected object (or file path); selection can be $null.
    # Open/Close: native overlay opened/closed, or an embedded component closed.
    # Tick is delivered to OnTick below, not this event handler.
    # Input changes update their Bind key before this callback runs.
    # Return nothing, or ONE hashtable: @{ State = @{ key = value }; Close = $true; Value = ... }
        ':Start' = {
            param($tuiEvent, $state)
            # Initialize data here. Example: $state.message = 'Ready'
        }
""");
        foreach (var node in Nodes(document.Root)) {
            foreach (string kind in TuiControlCatalog.Get(node.Type).Events) {
                if (kind == "Expand" && !node.Lazy) {
                    continue;
                }
                AppendControlHandler(script, node, kind);
            }
        }

        foreach (var command in document.Commands) {
            script.Append("        '").Append(command.Id).AppendLine(":Command' = {");
            script.AppendLine("            param($tuiEvent, $state)");
            script.AppendLine("            # One shared handler for keyboard, menu, command bar and palette invocation.");
            script.AppendLine("        }");
        }

        script.AppendLine("""
}
$onTick = {
    param($tuiEvent, $state)
    # $tuiEvent.Kind = 'Tick'; Id is empty and Value is $null. Uses the same shared state.
    # Optional periodic updates, e.g. $state.load = @(10.0, 50.0) for a bound Chart.
    # Callbacks run on the UI thread: poll background jobs here rather than waiting.
    # Chart collections contain numbers or $null (gaps); scalar bindings collect history.
}
# Use try/finally to stop and dispose any workers YOU create when the TUI closes.
# See examples/BackgroundJob.ps1 in the fullscreen repository for that pattern.
$options = @{
    State = $State
    Handler = $handler
    OnTick = $onTick
    TickInterval = $TickInterval
}
if ($PSBoundParameters.ContainsKey('Theme') -or $Theme -ne 'Default') {
    $options.Theme = $Theme
}
if ($PSBoundParameters.ContainsKey('Minimal')) {
    $options.Minimal = $Minimal.IsPresent
}
if ($PSBoundParameters.ContainsKey('ChartRenderer')) {
    $options.ChartRenderer = $ChartRenderer
}
""");
        if (layoutFile is null) {
            script.AppendLine("$result = $layout | Invoke-Tui @options");
        }
        else {
            string name = TuiDataFile.EscapeSingleQuotedStringContent(layoutFile);
            script.Append("$result = Invoke-Tui -LiteralPath (Join-Path $PSScriptRoot '").Append(name).AppendLine("') @options");
        }
        script.AppendLine("""
# F12 toggles diagnostics (timings, repaint, focus); F10 exits from any control.
# Result fields: State = final state snapshot; Value = your handler's return value;
# Cancelled = $true after Escape/cancellation, $false after a successful close;
# LastEvent = last processed control ID (may be empty if no control event occurred).
if (-not $result.Cancelled) {
    $result.Value
}
""");
        return script.ToString();
    }

    private static string BindingDescription(TuiNode node) =>
        node.Type switch {
            "TextBox" or "TextArea" => "editable string; user edits update state before Change.",
            "CheckBox" => "boolean ($true / $false); toggles update state before Change.",
            "Select" => "selected string from this control's Items; changes update state before Change.",
            "Chart" when node.EdgeBind.Length > 0 => "relationship nodes; EdgeBind supplies the edges.",
            "Chart" when node.GraphKind.Equals("Gantt", StringComparison.OrdinalIgnoreCase) => "task records with start and end values.",
            "Chart" when node.GraphKind.Equals("Flamegraph", StringComparison.OrdinalIgnoreCase) => "frame records with parent IDs and self weights.",
            "Chart" when node.YProperty.Length > 0 => "object rows projected by XProperty/YProperty into named series; selections retain the original record.",
            "Chart" => "numeric collection with NaN/null gaps; scalar bindings use timestamped history.",
            "Progress" => "number from 0 to 1 (fraction complete).",
            "NumberBox" or "Slider" => "number; edits update state before Change.",
            "Switch" or "RadioButton" or "Collapsible" => "boolean; changes update state before Change.",
            "ColorPicker" => "color string; changes update state before Change.",
            "EnumSelect" => "enum name from EnumType; changes update state before Change.",
            "TabControl" or "ContentSwitcher" or "HScrollBar" or "VScrollBar" => "integer index/offset; changes update state before Change.",
            "Dialog" or "Popup" or "Toast" or "CommandPalette" or "SearchReplacePopup" => "boolean; set true to open and false to close. Dismissal resets this key.",
            "Table" or "DataGridControl" or "TreeView" or "ListBox" or "OptionList"
                or "RadioButtonList"
                or "SelectionList" => "collection of data items; replace the collection to refresh.",
            "BarChart" or "BreakdownChart" or "ProgressTaskGroup" => "collection of Label/Value records (Maximum optional for tasks).",
            "LineChart" or "Sparkline" => "collection of numeric samples; replace to refresh.",
            "LogControl" or "DocumentFlow" => "collection of text entries; replace to refresh.",
            "FTable" => "collection of row objects; replace the collection to refresh rows.",
            "FLogView" => "collection of plain-text or JSON log lines; replace to refresh.",
            "Spectre" => "runtime Spectre IRenderable or $null; keep live objects out of layout defaults.",
            "Code" or "TextMate" => "source text (Markdown unless Language is set); assign state to update the display.",
            "Markdown" => "Markdown source; assign state to update the document.",
            "Image" => "image file path; assign state to show another image.",
            _ => "display value converted to text; assign state to update the display."
        };
    internal static string ControlHandlerStub(TuiNode node, string kind) =>
        AppendControlHandler(new StringBuilder(), node, kind).ToString();

    private static StringBuilder AppendControlHandler(StringBuilder script, TuiNode node, string kind) =>
        script.Append("        '").Append(node.Id).Append(':').Append(kind).AppendLine("' = {")
            .AppendLine("            param($tuiEvent, $state)")
            .Append("            # $tuiEvent.Value: ").AppendLine(EventDescription(node, kind))
            .AppendLine(kind == "Click" ? "            # Handle this button. Example: return @{ Close = $true; Value = $state }" : "            # Inspect $tuiEvent.Value and update bound $state values here.")
            .AppendLine("        }");

    private static string EventDescription(TuiNode node, string kind) =>
        kind switch {
            "Click" => node.Type is "MenuBar" or "CommandBar" or "CommandPalette" ? "activated command label string." : "Close flag ($true or $false). Read other controls' values from $state.",
            "Expand" => "original lazy tree row. Return @{ Value = @(...child rows...) }; null/empty completes a leaf. Results are cached until the root collection is replaced.",
            "Range" => "selected interval with MinimumX/MaximumX, or null when cleared; RangeBind is updated before this callback.",
            "Change" => node.Type is "CheckBox" or "Switch" or "RadioButton" or "Collapsible" ? "$true or $false (new value)." : "new typed input value; see the STATE REFERENCE above.",
            "Selection" when node.Type == "UserList" => "UserViewRow containing typed Logins and an optional Process.",
            "Selection" when node.Type == "SelectionList" => "array of checked strings.",
            "Submit" when node.Type == "PromptEditor" => "accepted prompt text.",
            "Edit" => "TuiGridEdit: Original object and Values dictionary after a native grid edit. Apply values explicitly if required.",
            "Selection" or "Submit" => node.Type == "FileBrowser" ? "selected file path string or $null." : node.Type == "FLogView" ? "original selected log entry or $null." : "original selected row object or $null.",
            "Close" => node.Type is "FileBrowser" or "FileCommander" ? "selected path string or $null." : "$null (overlay or component closed).",
            _ => "$null."
        };
    private static string StateKey(string key) {
        // Keys may contain line breaks. Keep generated references on one comment line.
        return "$state['" + EscapeCommentText(TuiDataFile.EscapeSingleQuotedStringContent(key)) + "']";
    }

    private static string LinkedLayoutMarker(string name) =>
        "# fullscreen linked layout: " + EscapeCommentText(TuiDataFile.EscapeSingleQuotedStringContent(name));

    private static string EscapeCommentText(string literal) {
        var safe = new StringBuilder(literal.Length);
        foreach (char character in literal) {
            if (char.IsControl(character) || character is '\u2028' or '\u2029') {
                safe.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
            }
            else {
                safe.Append(character);
            }
        }

        return safe.ToString();
    }

    private static IEnumerable<TuiNode> Nodes(TuiNode node) {
        yield return node;
        foreach (var child in node.Children) {
            foreach (var descendant in Nodes(child)) {
                yield return descendant;
            }
        }
    }
}
