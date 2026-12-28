using System.Collections;
using System.Management.Automation.Runspaces;
using System.Management.Automation;
using fullscreen.Custom;
using fullscreen.Hosting;
using fullscreen.Themes;

namespace fullscreen.Commands;
/// <summary>Run a custom fullscreen TUI from a native PowerShell definition, JSON or PSD1 file.</summary>
[Cmdlet(VerbsLifecycle.Invoke, "Tui", HelpUri = "https://x64.se/fullscreen/cmdlets/invoke-tui/", DefaultParameterSetName = "Definition")]
[Alias("ftui")]
[OutputType(typeof(PSObject))]
public sealed class InvokeTuiCommand : CustomTuiCommand {
    /// <summary>An open caller-owned PowerShell session.</summary>
    [Parameter(ParameterSetName = "Definition", ValueFromPipelineByPropertyName = true)]
    [Parameter(ParameterSetName = "Path", ValueFromPipelineByPropertyName = true)]
    [ValidateNotNull]
    public PSSession? Session { get; set; }

    /// <summary>WinRM target for a temporary session.</summary>
    [Parameter(ParameterSetName = "Definition", ValueFromPipelineByPropertyName = true)]
    [Parameter(ParameterSetName = "Path", ValueFromPipelineByPropertyName = true)]
    [ValidateNotNullOrEmpty]
    public string? ComputerName { get; set; }

    /// <summary>Optional credential for ComputerName.</summary>
    [Parameter(ParameterSetName = "Definition", ValueFromPipelineByPropertyName = true)]
    [Parameter(ParameterSetName = "Path", ValueFromPipelineByPropertyName = true)]
    [Credential]
    [ValidateNotNull]
    public PSCredential? Credential { get; set; }

    /// <summary>WinRM endpoint for ComputerName. Defaults to PowerShell.7.</summary>
    [Parameter(ParameterSetName = "Definition", ValueFromPipelineByPropertyName = true)]
    [Parameter(ParameterSetName = "Path", ValueFromPipelineByPropertyName = true)]
    [ValidateNotNullOrEmpty]
    public string? ConfigurationName { get; set; }

    /// <summary>One version-1 hashtable, PSCustomObject or JSON string. Can be passed through the pipeline.
    /// Mutually exclusive with Path. No runtime assembly-qualified types are accepted in saved
    /// documents.</summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true, ParameterSetName = "Definition")]
    [ValidateNotNull]
    public PSObject? Definition { get; set; }

    /// <summary>Literal PSD1 or JSON/JSONC layout file. PSD1 files are parsed as data without executing
    /// code. LiteralPath is an alias. Mutually exclusive with Definition.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Path", ValueFromPipelineByPropertyName = true)]
    [Alias("LiteralPath", "FullName", "PSPath")]
    [ValidateNotNullOrEmpty]
    public string? Path { get; set; }

    /// <summary>Initial hashtable values overriding definition State. State is copied into app-owned
    /// storage; inputs with Bind populate missing keys.</summary>
    [Parameter]
    public Hashtable? State { get; set; }

    /// <summary>Script block receiving param($tuiEvent, $state). Event contains Id, Kind and Value. Kinds
    /// include Start, Change, Click, Selection, Submit and Close; use Get-TuiControl to see each
    /// control&apos;s supported events. Start has an empty Id; menu Click values identify the action. Mutate state
    /// directly or return one hashtable with State updates, Close and optional Value. Other success-stream
    /// output is rejected. Handlers execute only in Invoke-Tui, never in the designer preview.</summary>
    [Parameter]
    [RemoteScriptBlock]
    public ScriptBlock? OnEvent { get; set; }

    /// <summary>Optional periodic script block receiving param($tuiEvent, $state), with Kind Tick. Same
    /// response contract as OnEvent; runs on the PowerShell/UI thread, without a background
    /// runspace.</summary>
    [Parameter]
    [RemoteScriptBlock]
    public ScriptBlock? OnTick { get; set; }

    /// <summary>Map control events to scriptblocks, for example @{ &apos;save:Click&apos; = {
    /// param($tuiEvent, $state) ... } }. Keys are case-insensitive and validated against the layout before
    /// opening a terminal. Use :Start and :Tick for lifecycle handlers. A matching entry replaces OnEvent
    /// or OnTick for that event; unmatched events use those callbacks as before. Handlers share the same
    /// state, reply contract and UI thread as OnEvent.</summary>
    [Parameter]
    public Hashtable? Handler { get; set; }

    /// <summary>Minimum periodic callback and chart-sampling interval in milliseconds, 16–60000, default
    /// 250. Tick callbacks use Handler[&apos;:Tick&apos;] when supplied, otherwise OnTick. Without either
    /// callback, chart sampling still runs at this interval.</summary>
    [Parameter]
    [ValidateRange(16, 60000)]
    public int TickInterval { get; set; } = 250;

    /// <summary>Select Auto (Sixel with native fallback), Sixel, Native or Regis (experimental Contour
    /// vectors). Applies to charts throughout the custom TUI. DRCS chart rendering is disabled.</summary>
    [Parameter]
    public Charts.ChartRenderer ChartRenderer { get; set; }

    /// <inheritdoc/>
    protected override void EndProcessing() {
        RunCustom(stop => {
            // PowerShell binds a whole record to PSObject before trying its path properties.
            if (MyInvocation.ExpectingInput && Definition is not null && Definition.Properties["Root"] is null) {
                var path = Definition.Properties["Path"] ?? Definition.Properties["LiteralPath"]
                    ?? Definition.Properties["FullName"] ?? Definition.Properties["PSPath"];
                if (Unwrap(path?.Value) is string value) {
                    Path = value;
                    MyInvocation.BoundParameters.Remove(nameof(Definition));
                    MyInvocation.BoundParameters[nameof(Path)] = value;
                }
            }
            if (RunOnTarget(Session, ComputerName, Credential, ConfigurationName)) return;
            if (IsRemoteHost && Handler is not null) {
                foreach (var key in Handler.Keys.Cast<object>().ToArray()) {
                    if (Unwrap(Handler[key]) is string script) Handler[key] = ScriptBlock.Create(script);
                }
            }
            ThemePalette theme = ResolveTheme();
            string? source = Path is not null ? FilePath(Path) : null;
            TuiDocument document = source is not null ? TuiDocument.Load(source) : TuiDocument.FromObject(Definition!);
            Func<TuiEvent, Hashtable, TuiReply?>? dispatch = Handler is { Count: > 0 } || OnEvent is not null || OnTick is not null
                ? CreateDispatcher(document, Handler, OnEvent, OnTick) : null;
            bool ticks = OnTick is not null || Handler is not null && Handler.Keys.Cast<object>()
                .Any(key => string.Equals(key as string, ":Tick", StringComparison.OrdinalIgnoreCase));
            if (IsRemoteHost) {
                RunRemoteTui(document, dispatch, ticks, stop);
                return;
            }
            using var app = new CustomTuiApp(
                document,
                State,
                dispatch,
                ticks ? dispatch : null,
                TickInterval,
                directory: source is null ? SessionState.Path.CurrentFileSystemLocation.ProviderPath : System.IO.Path.GetDirectoryName(source),
                cancellationToken: stop
            );
            FullscreenHost.Run(app, stop, theme, Minimal.IsPresent, ChartRenderer);
            WriteResult((Hashtable)app.State.Clone(), app.Value, app.Cancelled || stop.IsCancellationRequested, app.LastEvent);
        }, "FullscreenInvokeTuiFailed");
    }

    private void WriteResult(Hashtable state, object? value, bool cancelled, string lastEvent) {
        var result = new PSObject();
        result.Properties.Add(new PSNoteProperty("State", state));
        result.Properties.Add(new PSNoteProperty("Value", value));
        result.Properties.Add(new PSNoteProperty("Cancelled", cancelled));
        result.Properties.Add(new PSNoteProperty("LastEvent", lastEvent));
        WriteObject(result, false);
    }

    private void RunRemoteTui(TuiDocument document, Func<TuiEvent, Hashtable, TuiReply?>? dispatch, bool ticks, CancellationToken token) {
        ValidateRemoteControls(document.Root);
        var options = RemoteOptions();
        options["Document"] = document.ToJson();
        options["State"] = PSSerializer.Serialize(State ?? new Hashtable(), 4);
        options["Events"] = dispatch is not null;
        options["Ticks"] = ticks;
        options["Interval"] = TickInterval;
        options["Renderer"] = (int)ChartRenderer;
        object? accepted = null;
        object Handle(Hashtable request, CancellationToken cancellation) {
            cancellation.ThrowIfCancellationRequested();
            var data = DeserializeTable((string)request["Event"]!);
            var state = LanguagePrimitives.ConvertTo<Hashtable>(data["State"]);
            var ev = new TuiEvent((string)data["Id"]!, (string)data["Kind"]!, Unwrap(data["Value"]));
            var result = dispatch!(ev, state);
            if (result?.Close == true) accepted = result.Value;
            if (result?.State is not null) {
                foreach (DictionaryEntry pair in result.State) state[pair.Key] = pair.Value;
            }
            return PSSerializer.Serialize(new Hashtable {
                ["State"] = state, ["Close"] = result?.Close ?? false, ["Value"] = result?.Value
            }, 4);
        }
        var reply = RemoteSessionBridge.Open("Tui", options, Events, token, dispatch is null ? null : Handle);
        WriteResult(DeserializeTable((string)reply["State"]!), accepted, (bool)reply["Cancelled"]!, (string)reply["LastEvent"]!);
    }

    private static Hashtable DeserializeTable(string serialized) =>
        LanguagePrimitives.ConvertTo<Hashtable>(PSSerializer.Deserialize(serialized));

    private static void ValidateRemoteControls(TuiNode node) {
        if (node.Type is "Image" or "FileBrowser" or "FileCommander" or "PerformanceMonitor" or "UserList" or "Spectre"
            || node.Type == "Markdown" && node.Path.Length > 0) {
            throw new ArgumentException($"The {node.Type} control requires a local TUI host.");
        }
        foreach (var child in node.Children) ValidateRemoteControls(child);
    }

    internal static void RunRemote(RemoteSessionTransport transport, Hashtable options, Hashtable reply,
        ThemePalette theme, bool minimal, CancellationToken token) {
        var document = TuiDocument.FromJson((string)options["Document"]!);
        ValidateRemoteControls(document.Root);
        var initial = DeserializeTable((string)options["State"]!);
        TuiReply? Dispatch(TuiEvent ev, Hashtable state) {
            var request = new Hashtable {
                ["Id"] = ev.Id, ["Kind"] = ev.Kind, ["Value"] = ev.Value, ["State"] = state
            };
            string response = (string)transport.InvokeActionAsync(new() {
                ["Event"] = PSSerializer.Serialize(request, 4)
            }, token).GetAwaiter().GetResult()!;
            var result = DeserializeTable(response);
            state.Clear();
            foreach (DictionaryEntry pair in LanguagePrimitives.ConvertTo<Hashtable>(result["State"])) state[pair.Key] = pair.Value;
            return new(null, LanguagePrimitives.IsTrue(result["Close"]), Unwrap(result["Value"]));
        }
        using var app = new CustomTuiApp(document, initial, (bool)options["Events"]! ? Dispatch : null,
            (bool)options["Ticks"]! ? Dispatch : null, (int)options["Interval"]!, preview: false,
            directory: null, remote: true, cancellationToken: token);
        FullscreenHost.Run(app, token, theme, minimal, (Charts.ChartRenderer)(int)options["Renderer"]!);
        reply["State"] = PSSerializer.Serialize(app.State, 4);
        reply["Cancelled"] = app.Cancelled;
        reply["LastEvent"] = app.LastEvent;
    }

    internal static Func<TuiEvent, Hashtable, TuiReply?> CreateDispatcher(
        TuiDocument document,
        Hashtable? handlers,
        ScriptBlock? onEvent,
        ScriptBlock? onTick
    ) {
        if (handlers is not { Count: > 0 }) {
            return (ev, state) => {
                ScriptBlock? script = ev.Kind == "Tick" ? onTick : onEvent;
                return script is null ? null : Callback(script, ev, state);
            };
        }
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ":Start",
            ":Tick"
        };
        AddControlEvents(document.Root, allowed);
        foreach (var command in document.Commands) {
            allowed.Add(command.Id + ":Command");
        }
        var map = new Dictionary<string, ScriptBlock>(StringComparer.OrdinalIgnoreCase);
        if (handlers is not null) {
            foreach (DictionaryEntry entry in handlers) {
                if (entry.Key is not string key || !allowed.Contains(key)) {
                    throw new ArgumentException($"Unknown TUI handler '{entry.Key}'. Use a control ID and supported event, such as 'save:Click', or ':Start' / ':Tick'.");
                }

                object? value = entry.Value is PSObject wrapper ? wrapper.BaseObject : entry.Value;
                if (value is not ScriptBlock script) {
                    throw new ArgumentException($"Handler '{key}' must be a scriptblock.");
                }

                if (!map.TryAdd(key, script)) {
                    throw new ArgumentException($"Duplicate TUI handler '{key}'.");
                }
            }
        }

        return (ev, state) => {
            ScriptBlock? script = map.TryGetValue(ev.Id +
                ":" + ev.Kind, out var specific) ? specific : ev.Kind == "Tick" ? onTick : onEvent;
            return script is null ? null : Callback(script, ev, state);
        };
    }

    private static void AddControlEvents(TuiNode node, HashSet<string> allowed) {
        foreach (string kind in TuiControlCatalog.Get(node.Type).Events) {
            allowed.Add(node.Id + ":" + kind);
        }
        foreach (var child in node.Children) {
            AddControlEvents(child, allowed);
        }
    }

    /// <summary>Invokes a PowerShell event handler and converts its response to a TUI reply.</summary>
    /// <param name="script">The PowerShell callback script.</param>
    /// <param name="ev">The control interaction delivered to the callback.</param>
    /// <param name="state">The state exposed to the current view or callback.</param>
    /// <returns>The converted reply, or null when the handler returns no reply.</returns>
    public static TuiReply? Callback(ScriptBlock script, TuiEvent ev, Hashtable state) {
        var eventObject = new PSObject();
        eventObject.Properties.Add(new PSNoteProperty("Id", ev.Id));
        eventObject.Properties.Add(new PSNoteProperty("Kind", ev.Kind));
        eventObject.Properties.Add(new PSNoteProperty("Value", ev.Kind == "Click" && ev.Value is bool ? null : ev.Value));
        var output = script.Invoke(eventObject, state);
        if (output.Count == 0) {
            return null;
        }

        if (output.Count != 1 || output[0].BaseObject is not IDictionary response) {
            throw new ArgumentException("TUI handlers must emit no output or one hashtable with State, Close and/or Value. Assign other command output to a variable.");
        }

        return ReadReply(response);
    }

    private static TuiReply ReadReply(IDictionary response) {
        object? update = null, close = null, value = null;
        bool hasState = false, hasClose = false, hasValue = false;
        foreach (DictionaryEntry pair in response) {
            string? key = pair.Key.ToString();
            if (!hasState && string.Equals(key, "State", StringComparison.OrdinalIgnoreCase)) {
                update = Unwrap(pair.Value);
                hasState = true;
            }
            else if (!hasClose && string.Equals(key, "Close", StringComparison.OrdinalIgnoreCase)) {
                close = Unwrap(pair.Value);
                hasClose = true;
            }
            else if (!hasValue && string.Equals(key, "Value", StringComparison.OrdinalIgnoreCase)) {
                value = Unwrap(pair.Value);
                hasValue = true;
            }
        }
        if (update is not null && update is not IDictionary) {
            throw new ArgumentException("Handler State must be a dictionary.");
        }

        return new(update as IDictionary, LanguagePrimitives.IsTrue(close), value);
    }

    private static object? Unwrap(object? value) => value is PSObject item && item.BaseObject is not PSCustomObject ? item.BaseObject : value;
}
