using XenoAtom.Terminal;

namespace fullscreen.Hosting;

/// <summary>Asks the terminal once, through XenoAtom's own input reader, which graphics it supports.</summary>
/// <remarks>Keys typed while waiting stay in the terminal's event queue for the application.</remarks>
internal static class TerminalFeatureProbe {
    internal static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(1500);
    // A terminal that never answers must not delay every app started from the same process.
    private static volatile bool s_unanswered;

    /// <summary>Returns the terminal's answer, or null when it gave none.</summary>
    internal static TerminalGraphicsProbeResult? Get(TerminalInstance terminal, CancellationToken token = default) {
        if (Answer(terminal) is { } known) {
            return known;
        }
        if (s_unanswered || terminal.Options.Graphics.DisableProbing
            || terminal.Capabilities is not { AnsiEnabled: true, IsInputRedirected: false, IsOutputRedirected: false }) {
            return null;
        }
        token.ThrowIfCancellationRequested();
        if (!terminal.IsInputRunning) {
            // The reader keeps these options when the UI starts, so they match what the UI would ask for.
            terminal.StartInput(new TerminalInputOptions { TreatControlCAsInput = true });
        }
        TerminalGraphicsProbeResult? reply;
        try {
            reply = terminal.Graphics.QuerySupportAsync(token).AsTask().GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) {
            s_unanswered = true;
            throw;
        }
        // Null means nothing was sent, so a later attempt is still worthwhile.
        s_unanswered = reply is { DeviceAttributesReceived: false };
        return Answer(terminal);
    }

    /// <summary>Forgets that an earlier terminal stayed silent.</summary>
    internal static void Reset() => s_unanswered = false;

    // Without the closing device attributes reply, other replies are incomplete evidence.
    private static TerminalGraphicsProbeResult? Answer(TerminalInstance terminal) =>
        terminal.Capabilities.VtProbe is { DeviceAttributesReceived: true } answer ? answer : null;

    /// <summary>Whether Kitty image transfer works, or null when the terminal did not say.</summary>
    internal static bool? KittyTransfer(this TerminalGraphicsProbeResult answer) =>
        answer.KittyReply is { } reply ? reply.Status == "OK" : null;

    /// <summary>Whether a Kitty feature works, or null when the terminal did not say.</summary>
    internal static bool? Supports(this TerminalGraphicsProbeResult answer, TerminalKittyGraphicsFeatures feature) =>
        (answer.SupportedKittyFeatures & feature) == feature ? true
            : (answer.KnownKittyFeatures & feature & ~answer.SupportedKittyFeatures) != 0 ? false : null;

    /// <summary>Describes only what the terminal confirmed, without XenoAtom's environment-based guesses.</summary>
    internal static TerminalGraphicsCapabilities ToCapabilities(this TerminalGraphicsProbeResult answer) {
        bool kitty = answer.KittyTransfer() == true;
        bool images = answer.SupportsSixel || answer.SupportsRegis || kitty;
        var protocols = new List<TerminalGraphicsProtocol>(2);
        if (answer.SupportsSixel) { protocols.Add(TerminalGraphicsProtocol.Sixel); }
        if (kitty) { protocols.Add(TerminalGraphicsProtocol.Kitty); }
        return new() {
            SupportState = images ? TerminalGraphicsSupportState.Confirmed : TerminalGraphicsSupportState.Unsupported,
            PreferredProtocol = protocols.Count > 0 ? protocols[0] : TerminalGraphicsProtocol.None,
            SupportedProtocols = protocols,
            SupportsStaticImages = images,
            SupportsRealTimeUpdates = answer.SupportsSixel || answer.SupportsRegis,
            PixelMetrics = answer.PixelMetrics,
            DetectionSource = answer.KittyReply is null ? "VT DA1" : "VT graphics",
            Diagnostics = ["Graphics capabilities confirmed by terminal replies."]
        };
    }
}
