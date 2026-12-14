namespace fullscreen.Custom;

/// <summary>Describes an interaction delivered to a custom TUI event handler.</summary>
/// <param name="Id">The stable resource or process identifier.</param>
/// <param name="Kind">The operation or event category.</param>
/// <param name="Value">The input value to format, display, or append. Defaults to null.</param>
public sealed record TuiEvent(string Id, string Kind, object? Value = null) {
    internal Action<object?>? Complete { get; init; }
}
