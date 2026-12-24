using System.Management.Automation;
using fullscreen.Custom;

namespace fullscreen.Commands;
/// <summary>Discover reusable fullscreen controls as native PowerShell data.</summary>
[Cmdlet(VerbsCommon.Get, "TuiControl", HelpUri = "https://x64.se/fullscreen/cmdlets/get-tuicontrol/")]
[OutputType(typeof(PSObject))]
public sealed class GetTuiControlCommand : PSCmdlet {
    /// <summary>Control names or wildcard patterns. Defaults to all controls. Literal names complete
    /// without I/O.</summary>
    [Parameter(Position = 0)]
    [ValidateNotNullOrEmpty]
    [ArgumentCompleter(typeof(TuiControlArgumentCompleter))]
    public string[] Name { get; set; } = ["*"];

    /// <inheritdoc/>
    protected override void ProcessRecord() {
        foreach (string name in Name) {
            if (!WildcardPattern.ContainsWildcardCharacters(name)) {
                string? canonical = TuiDocument.ControlTypes.FirstOrDefault(candidate => candidate.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (canonical is not null) {
                    WriteObject(TuiControlProjection.Create(TuiControlCatalog.Get(canonical)), false);
                }
                else {
                    WriteError(new ErrorRecord(new ArgumentException($"Unknown TUI control '{name}'."),
                        "FullscreenTuiControlNotFound", ErrorCategory.ObjectNotFound, name));
                }
                continue;
            }
            var pattern = new WildcardPattern(name, WildcardOptions.IgnoreCase);
            foreach (var control in TuiControlCatalog.Sorted) {
                if (pattern.IsMatch(control.Name)) {
                    WriteObject(TuiControlProjection.Create(control), false);
                }
            }
        }
    }

}
