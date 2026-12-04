using System.Globalization;

namespace fullscreen.Hosting;

[Flags]
internal enum KittyFeatures {
    None = 0, UnicodePlaceholders = 1, CursorMovementPolicy = 2, SourceRectangle = 4,
    RelativePlacements = 8, Png = 16, Deflate = 32, Animation = 64, FrameComposition = 128
}
internal enum CapabilitySupport { Unknown, Supported, Unsupported }

internal readonly record struct KittyCapabilities(bool? Transmission, KittyFeatures Supported, KittyFeatures Known) {
    internal bool AnimationControl { get; init; }
    internal bool FrameData { get; init; }
    internal CapabilitySupport GetSupport(KittyFeatures feature) =>
        (Known & feature & ~Supported) != 0 ? CapabilitySupport.Unsupported
        : feature != KittyFeatures.None && (Supported & feature) == feature ? CapabilitySupport.Supported
        : CapabilitySupport.Unknown;

    internal KittyCapabilities WithVersion(string identity) {
        if (!identity.StartsWith("kitty(", StringComparison.OrdinalIgnoreCase) && !identity.StartsWith("kitty ", StringComparison.OrdinalIgnoreCase)) {
            return this;
        }
        ReadOnlySpan<char> version = identity.AsSpan(6);
        int end = 0;
        while (end < version.Length && (char.IsAsciiDigit(version[end]) || version[end] == '.')) { end++; }
        if (!Version.TryParse(version[..end], out var parsed)) { return this; }
        var supported = KittyFeatures.SourceRectangle | KittyFeatures.Png | KittyFeatures.Deflate;
        if (parsed >= new Version(0, 20)) { supported |= KittyFeatures.CursorMovementPolicy | KittyFeatures.Animation; }
        if (parsed >= new Version(0, 22)) { supported |= KittyFeatures.FrameComposition; }
        if (parsed >= new Version(0, 28)) { supported |= KittyFeatures.UnicodePlaceholders; }
        if (parsed >= new Version(0, 31)) { supported |= KittyFeatures.RelativePlacements; }
        const KittyFeatures all = (KittyFeatures)255;
        return this with { Supported = Supported | supported & ~Known, Known = Known | all };
    }
}

internal static class KittyFeatureProbe {
    internal const string Query = "\x1b_Gi=31,s=1,v=1,a=q,t=d,f=24;AAAA\x1b\\"
        + "\x1b_Ga=q,i=32,e=p,x=1,y=1,w=1,h=1,C=1,U=1\x1b\\"
        + "\x1b_Ga=q,i=33,e=p,P=1,Q=1,H=1,V=1\x1b\\"
        + "\x1b_Ga=q,i=34,e=T,f=100,t=d,o=z,s=1,v=1,U=1\x1b\\"
        + "\x1b_Ga=q,i=35,e=a\x1b\\\x1b_Ga=q,i=36,e=f\x1b\\\x1b_Ga=q,i=37,e=c\x1b\\\x1b[>q";

    internal static bool TryRead(string response, ref KittyCapabilities capabilities) {
        if (response.StartsWith("\x1bP>|", StringComparison.Ordinal) && response.EndsWith("\x1b\\", StringComparison.Ordinal)) {
            capabilities = capabilities.WithVersion(response[4..^2]);
            return true;
        }
        if (!response.StartsWith("\x1b_G", StringComparison.Ordinal) || !response.EndsWith("\x1b\\", StringComparison.Ordinal)) { return false; }
        var body = response.AsSpan(3, response.Length - 5);
        int separator = body.IndexOf(';');
        if (separator <= 0) { return true; }
        var controls = body[..separator];
        ulong seen = 0;
        foreach (var range in controls.Split(',')) {
            var entry = controls[range];
            if (entry.Length < 3 || entry[1] != '=' || !char.IsAsciiLetter(entry[0])) { return true; }
            ulong bit = 1UL << (entry[0] - 'A');
            if ((seen & bit) != 0) { return true; }
            seen |= bit;
        }
        if (!uint.TryParse(Value(controls, 'i'), NumberStyles.None, CultureInfo.InvariantCulture, out uint id)) { return true; }
        bool ok = body[(separator + 1)..].SequenceEqual("OK");
        if (id == 31) { capabilities = capabilities with { Transmission = ok }; return true; }
        if (!ok) { return true; } // A failed extension query does not prove which field was rejected.
        var action = Value(controls, 'e');
        if (id == 32 && action.SequenceEqual("p")) {
            if (Value(controls, 'U').SequenceEqual("1") || capabilities.GetSupport(KittyFeatures.UnicodePlaceholders) != CapabilitySupport.Supported) {
                Assess(ref capabilities, KittyFeatures.UnicodePlaceholders, Value(controls, 'U').SequenceEqual("1"));
            }
            Assess(ref capabilities, KittyFeatures.CursorMovementPolicy, Value(controls, 'C').SequenceEqual("1"));
            Assess(ref capabilities, KittyFeatures.SourceRectangle, Value(controls, 'x').SequenceEqual("1") && Value(controls, 'y').SequenceEqual("1") && Value(controls, 'w').SequenceEqual("1") && Value(controls, 'h').SequenceEqual("1"));
        }
        else if (id == 33 && action.SequenceEqual("p")) {
            Assess(ref capabilities, KittyFeatures.RelativePlacements, Value(controls, 'P').SequenceEqual("1") && Value(controls, 'Q').SequenceEqual("1") && Value(controls, 'H').SequenceEqual("1") && Value(controls, 'V').SequenceEqual("1"));
        }
        else if (id == 34 && action.SequenceEqual("T")) {
            // Either placement or transmission can positively confirm placeholders.
            if (Value(controls, 'U').SequenceEqual("1") || capabilities.GetSupport(KittyFeatures.UnicodePlaceholders) != CapabilitySupport.Supported) {
                Assess(ref capabilities, KittyFeatures.UnicodePlaceholders, Value(controls, 'U').SequenceEqual("1"));
            }
            Assess(ref capabilities, KittyFeatures.Png, Value(controls, 'f').SequenceEqual("100"));
            Assess(ref capabilities, KittyFeatures.Deflate, Value(controls, 'o').SequenceEqual("z"));
        }
        else if (id == 35 && action.SequenceEqual("a")) { capabilities = capabilities with { AnimationControl = true }; }
        else if (id == 36 && action.SequenceEqual("f")) { capabilities = capabilities with { FrameData = true }; }
        else if (id == 37 && action.SequenceEqual("c")) { Assess(ref capabilities, KittyFeatures.FrameComposition, true); }
        if (capabilities.AnimationControl && capabilities.FrameData) { Assess(ref capabilities, KittyFeatures.Animation, true); }
        return true;
    }

    private static void Assess(ref KittyCapabilities capabilities, KittyFeatures feature, bool supported) =>
        capabilities = capabilities with { Known = capabilities.Known | feature, Supported = supported ? capabilities.Supported | feature : capabilities.Supported & ~feature };

    private static ReadOnlySpan<char> Value(ReadOnlySpan<char> controls, char key) {
        foreach (var range in controls.Split(',')) {
            var entry = controls[range];
            if (entry[0] == key) { return entry[2..]; }
        }
        return [];
    }
}
