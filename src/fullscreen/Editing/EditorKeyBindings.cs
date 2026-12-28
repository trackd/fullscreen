using System.Collections;
using System.Management.Automation;
using XenoAtom.Terminal;
using XenoAtom.Terminal.UI.Input;

namespace fullscreen.Editing;

internal sealed class EditorKeyBindings {
    private readonly Dictionary<string, string[]> _bindings = new(StringComparer.OrdinalIgnoreCase) {
        ["CommandPalette"] = ["F1", "Ctrl+Shift+P", "Alt+P"],
        ["QuickOpen"] = ["Ctrl+P", "Alt+O"],
        ["New"] = ["Ctrl+N"], ["Open"] = ["Ctrl+O"],
        ["Save"] = ["Ctrl+S"], ["SaveAs"] = ["Ctrl+Shift+S"],
        ["CloseBuffer"] = ["Ctrl+W"], ["Quit"] = ["Ctrl+Q"],
        ["PreviousBuffer"] = ["Ctrl+PageUp"], ["NextBuffer"] = ["Ctrl+PageDown"],
        ["Return"] = ["Ctrl+Enter"], ["Completion"] = ["Ctrl+Space"],
        ["Find"] = ["Ctrl+F"], ["Replace"] = ["Ctrl+H"], ["GoToLine"] = ["Ctrl+G"],
        ["Language"] = ["F6"], ["Format"] = ["F7"], ["MarkdownPreview"] = ["F8"],
        ["Workspace"] = ["F9"], ["WordWrap"] = ["Alt+Z"],
        ["Menu"] = ["F10"], ["ContextMenu"] = ["Shift+F10"], ["Minimal"] = ["F4"]
    };

    public EditorKeyBindings(IDictionary? overrides = null) {
        if (overrides is not null) {
            foreach (DictionaryEntry entry in overrides) {
                if (entry.Key is not string action || !_bindings.ContainsKey(action)) {
                    throw new ArgumentException($"Unknown editor shortcut action '{entry.Key}'. Choose from {string.Join(", ", _bindings.Keys)}.");
                }
                var overrideValue = entry.Value is PSObject wrapped ? wrapped.BaseObject : entry.Value;
                _bindings[action] = overrideValue switch {
                    null => [],
                    string value => string.IsNullOrWhiteSpace(value) ? [] : [value],
                    IEnumerable values => [.. values.Cast<object>().Select(value =>
                        (value is PSObject item ? item.BaseObject : value) as string
                        ?? throw new ArgumentException($"Shortcut values for '{action}' must be strings."))],
                    _ => throw new ArgumentException($"Shortcut values for '{action}' must be strings.")
                };
            }
        }

        if (_bindings["Minimal"].Length == 0) {
            throw new ArgumentException("The Minimal action must have a shortcut to restore the editor menus.");
        }

        var assigned = new Dictionary<KeyGesture, string>();
        foreach (var (action, values) in _bindings) {
            foreach (string value in values) {
                foreach (var gesture in Parse(value)) {
                    var canonical = gesture.Char is { } c && char.IsLetter(c) ? new KeyGesture(char.ToUpperInvariant(c), gesture.Modifiers) : gesture;
                    if (assigned.TryGetValue(canonical, out string? other)) {
                        throw new ArgumentException($"Shortcut '{value}' for '{action}' is already assigned to '{other}'.");
                    }
                    assigned.Add(canonical, action);
                }
            }
        }
    }

    public string Hint(string action) => string.Join(" / ", _bindings[action]);

    public IEnumerable<KeyGesture> Gestures(string action) => _bindings[action].SelectMany(Parse);

    private static IEnumerable<KeyGesture> Parse(string value) {
        if (!KeyGesture.TryParse(value, out var gesture) ||
            (gesture.Key == TerminalKey.Unknown && gesture.Char is null) ||
            (gesture.Key != TerminalKey.Unknown && gesture.Key is not (>= TerminalKey.F1 and <= TerminalKey.F11) &&
                !(gesture.Modifiers == TerminalModifiers.Ctrl && gesture.Key is TerminalKey.Enter or TerminalKey.Space or TerminalKey.PageUp or TerminalKey.PageDown)) ||
            (gesture.Char is { } character && !char.IsAsciiLetterOrDigit(character) && character is not (>= '\u0001' and <= '\u001a')) ||
            (gesture.Modifiers == TerminalModifiers.None && gesture.Key is not (>= TerminalKey.F1 and <= TerminalKey.F11)) ||
            gesture.Key is TerminalKey.F12 or TerminalKey.Escape or TerminalKey.Tab ||
            gesture.Modifiers == TerminalModifiers.Ctrl && gesture.Char is '\u0001' or '\u0003' or '\u0016' or '\u0018' or '\u0019' or '\u001a' or '\u0012') {
            throw new ArgumentException($"Invalid or reserved editor shortcut '{value}'. Use a function key or modified key such as Alt+P.");
        }

        yield return gesture;
        if (gesture.Modifiers.HasFlag(TerminalModifiers.Ctrl) && gesture.Char is >= '\u0001' and <= '\u001a') {
            yield return new KeyGesture((char)('A' + gesture.Char.Value - 1), gesture.Modifiers);
        }
        else if (gesture.Key == TerminalKey.Space && gesture.Modifiers == TerminalModifiers.Ctrl) {
            yield return new KeyGesture(' ', gesture.Modifiers);
            yield return new KeyGesture('\0', gesture.Modifiers);
        }
    }
}
