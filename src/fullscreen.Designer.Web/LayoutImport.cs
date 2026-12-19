using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

internal static partial class LayoutImport {
    internal const int MaximumFileSize = 2 * 1024 * 1024;
    private const string LinkedCommand = "Import-TuiDefinition -LiteralPath (Join-Path $PSScriptRoot ";

    internal static TuiDocument Read(string source, IReadOnlyDictionary<string, string>? files = null, string? fileName = null) {
        if (Encoding.UTF8.GetByteCount(source) > MaximumFileSize) {
            throw new ArgumentException("Import files are limited to 2 MiB.");
        }
        source = source.TrimStart('\ufeff');
        var assignment = InlineDefinition().Match(source);
        if (fileName?.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) == true
            || (fileName is null && assignment.Success)) {
            if (!assignment.Success) {
                throw new ArgumentException("Choose a fullscreen-generated script or import its layout JSON.");
            }
            var script = new LiteralReader(source, assignment.Index + assignment.Length);
            if (script.Take(LinkedCommand)) {
                string sibling = script.ReadQuotedString();
                if (!script.Take(")") || !script.Take("$layout = $definition") || !IsLayoutName(sibling)) {
                    throw new ArgumentException("The generated script must reference a sibling JSON or PSD1 layout.");
                }
                if (files is null || !files.TryGetValue(sibling, out var linked)) {
                    throw new ArgumentException($"Select '{sibling}' with the script, or open that layout directly.");
                }
                return Read(linked, fileName: sibling);
            }
            var layout = script.ReadTable();
            if (!script.Take("$layout = $definition | New-TuiDefinition")) {
                throw new ArgumentException("Expected a literal layout in a fullscreen-generated script.");
            }
            return FromLiteral(layout);
        }
        if (fileName?.EndsWith(".json", StringComparison.OrdinalIgnoreCase) == true
            || (fileName is null && source.AsSpan().TrimStart().StartsWith("{", StringComparison.Ordinal))) {
            return TuiDocument.FromJson(source);
        }
        var reader = new LiteralReader(source);
        var data = reader.ReadTable();
        if (!reader.AtEnd()) {
            throw new ArgumentException("A PSD1 layout must contain a single literal hashtable.");
        }
        return FromLiteral(data);
    }

    private static bool IsLayoutName(string name) =>
        name.IndexOfAny(['/', '\\', ':', '\r', '\n']) < 0
        && (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".psd1", StringComparison.OrdinalIgnoreCase));

    private static TuiDocument FromLiteral(Dictionary<string, object?> data) =>
        TuiDocument.FromJson(JsonSerializer.Serialize(data, TuiJson.Layout.DictionaryStringObject));

    [GeneratedRegex(@"(?im)^# inline edits to a new script and copy the definition to preserve custom handlers\.\r?\n[ \t]*\$definition[ \t]*=", RegexOptions.CultureInvariant)]
    private static partial Regex InlineDefinition();

    private sealed class LiteralReader(string source, int start = 0) {
        private int position = start;

        internal bool Take(string token) {
            int previous = position;
            SkipTrivia();
            if (!source.AsSpan(position).StartsWith(token, StringComparison.OrdinalIgnoreCase)) {
                position = previous;
                return false;
            }
            position += token.Length;
            return true;
        }

        internal bool AtEnd() {
            SkipTrivia();
            return position == source.Length;
        }

        internal Dictionary<string, object?> ReadTable(int depth = 0) {
            CheckDepth(depth);
            Require("@{");
            var table = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            while (!Take("}")) {
                SkipTrivia();
                string key = IsQuote(Peek()) ? ReadQuotedString() : ReadBareKey();
                Require("=");
                if (!table.TryAdd(key, ReadValue(depth + 1))) {
                    throw Error($"Duplicate key '{key}'.");
                }
                bool newline = SkipTrivia();
                if (!Take(";") && !newline && Peek() != '}') {
                    throw Error("Separate hashtable entries with a newline or semicolon.");
                }
            }
            return table;
        }

        private object? ReadValue(int depth) {
            var first = ReadAtom(depth);
            if (!Take(",")) {
                return first;
            }
            var items = new List<object?> { first };
            do {
                items.Add(ReadAtom(depth));
            } while (Take(","));
            return items;
        }

        private object? ReadAtom(int depth) {
            CheckDepth(depth);
            SkipTrivia();
            if (IsQuote(Peek())) {
                return ReadQuotedString();
            }
            if (Take("@'")) {
                return ReadHereString();
            }
            if (source.AsSpan(position).StartsWith("@{", StringComparison.Ordinal)) {
                return ReadTable(depth);
            }
            if (Take("@(")) {
                var items = new List<object?>();
                while (!Take(")")) {
                    bool wrapped = Take(",");
                    items.Add(ReadAtom(depth + 1));
                    bool newline = SkipTrivia();
                    if (Peek() == ')' || newline || Take(";")) {
                        continue;
                    }
                    if (Peek() != ',' || wrapped) {
                        throw Error("Expected an array separator.");
                    }
                    Require(",");
                }
                return items;
            }
            if (Peek() == '$') {
                int begin = position++;
                while (char.IsAsciiLetterOrDigit(Peek()) || Peek() == '_') {
                    position++;
                }
                return source[begin..position].ToLowerInvariant() switch {
                    "$true" => true,
                    "$false" => false,
                    "$null" => null,
                    _ => throw Error("Only literal PowerShell values can be imported.")
                };
            }
            int numberStart = position;
            while (char.IsAsciiDigit(Peek()) || Peek() is '-' or '+' or '.' or 'e' or 'E') {
                position++;
            }
            if (position != numberStart) {
                string number = source[numberStart..position];
                try {
                    using var literal = JsonDocument.Parse(number);
                    return literal.RootElement.Clone();
                }
                catch (JsonException) {
                    // PowerShell also permits literals such as +2 and .5.
                }
                if (long.TryParse(number, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out long integer)) {
                    return integer;
                }
                if (double.TryParse(number, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double approximate)
                    && double.IsFinite(approximate)) {
                    return approximate;
                }
            }
            throw Error("Expected a literal string, number, boolean, null, array, or hashtable.");
        }

        internal string ReadQuotedString() {
            SkipTrivia();
            char opening = Peek();
            if (!IsQuote(opening)) {
                throw Error("Expected a quoted string.");
            }
            position++;
            bool single = IsSingleQuote(opening);
            var text = new StringBuilder();
            while (position < source.Length) {
                char character = source[position++];
                if (single ? IsSingleQuote(character) : IsDoubleQuote(character)) {
                    if (!(single ? IsSingleQuote(Peek()) : IsDoubleQuote(Peek()))) {
                        return text.ToString();
                    }
                    position++;
                }
                else if (!single && character is '$' or '\x60') {
                    throw Error("Use single quotes for strings containing interpolation or escapes.");
                }
                text.Append(character);
            }
            throw Error("Unterminated string.");
        }

        private string ReadHereString() {
            if (Peek() == '\r') {
                position++;
            }
            if (Peek() != '\n') {
                throw Error("A here-string must start on a new line.");
            }
            int begin = ++position;
            while (position < source.Length) {
                if (source.AsSpan(position).StartsWith("'@", StringComparison.Ordinal)) {
                    int end = position;
                    position += 2;
                    if (end > begin) {
                        end--;
                        if (end > begin && source[end - 1] == '\r') {
                            end--;
                        }
                    }
                    return source[begin..end];
                }
                int newline = source.IndexOf('\n', position);
                if (newline < 0) {
                    break;
                }
                position = newline + 1;
            }
            throw Error("Unterminated here-string.");
        }

        private string ReadBareKey() {
            int begin = position;
            while (char.IsAsciiLetterOrDigit(Peek()) || Peek() is '_' or '-') {
                position++;
            }
            return position == begin ? throw Error("Expected a hashtable key.") : source[begin..position];
        }

        private bool SkipTrivia() {
            bool newline = false;
            while (position < source.Length) {
                char character = Peek();
                if (char.IsWhiteSpace(character)) {
                    newline |= character is '\r' or '\n';
                    position++;
                }
                else if (character == '#') {
                    while (position < source.Length && Peek() is not ('\r' or '\n')) {
                        position++;
                    }
                }
                else if (source.AsSpan(position).StartsWith("<#", StringComparison.Ordinal)) {
                    int end = source.IndexOf("#>", position + 2, StringComparison.Ordinal);
                    if (end < 0) {
                        throw Error("Unterminated comment.");
                    }
                    newline |= source.AsSpan(position, end - position).IndexOfAny('\r', '\n') >= 0;
                    position = end + 2;
                }
                else {
                    break;
                }
            }
            return newline;
        }

        private char Peek() => position < source.Length ? source[position] : '\0';
        private void Require(string token) {
            if (!Take(token)) {
                throw Error($"Expected '{token}'.");
            }
        }
        private void CheckDepth(int depth) {
            if (depth > 48) {
                throw Error("The layout is nested too deeply.");
            }
        }
        private ArgumentException Error(string message) => new($"{message} (character {position + 1})");
        private static bool IsQuote(char value) => IsSingleQuote(value) || IsDoubleQuote(value);
        private static bool IsSingleQuote(char value) => value is '\'' or '\u2018' or '\u2019' or '\u201a' or '\u201b';
        private static bool IsDoubleQuote(char value) => value is '"' or '\u201c' or '\u201d' or '\u201e';
    }
}
