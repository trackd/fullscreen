using System.Collections;
using System.Management.Automation;
using System.Text;
using System.Text.Json;

namespace fullscreen.Custom;

public sealed partial class TuiDocument {
    /// <summary>Converts a PowerShell-compatible layout object into a validated document.</summary>
    /// <param name="value">The JSON-compatible object or PowerShell layout definition to convert.</param>
    /// <returns>The converted document.</returns>
    public static TuiDocument FromObject(object value) {
        if (value is PSObject wrapper && wrapper.BaseObject is not PSCustomObject) {
            value = wrapper.BaseObject;
        }

        return value is string json ? FromJson(json) : FromJson(JsonSerializer.Serialize(Normalize(value, 0), TuiJson.Layout.Object));
    }

    internal static TuiDocument FromControl(object value) =>
        ParseJson(JsonSerializer.Serialize(Normalize(value, 0), TuiJson.Layout.Object), validateTargets: false);
    /// <summary>Reads and validates a layout from a file.</summary>
    /// <param name="path">The filesystem or resource path.</param>
    /// <returns>The loaded document.</returns>
    public static TuiDocument Load(string path) {
        using var stream = File.OpenRead(path);
        if (stream.Length > 1024 * 1024) {
            throw new ArgumentException("TUI definitions are limited to 1 MiB.");
        }

        using var reader = new StreamReader(stream);
        string text = reader.ReadToEnd();
        return Path.GetExtension(path).Equals(".psd1", StringComparison.OrdinalIgnoreCase) ? TuiDataFile.Parse(text) : FromJson(text);
    }

    /// <summary>Writes the document to a layout file.</summary>
    /// <param name="path">The filesystem or resource path.</param>
    public void Save(string path) => Save(path, overwrite: true);

    /// <summary>Writes the document to a layout file, optionally preserving an existing file.</summary>
    /// <param name="path">The filesystem path.</param>
    /// <param name="overwrite">Whether an existing layout may be replaced.</param>
    public void Save(string path, bool overwrite) {
        string text = Path.GetExtension(path).Equals(".psd1", StringComparison.OrdinalIgnoreCase) ? TuiDataFile.Generate(this) : ToJson();
        if (Encoding.UTF8.GetByteCount(text) > 1024 * 1024) {
            throw new ArgumentException("TUI definitions are limited to 1 MiB.");
        }

        WriteAtomic(path, text, overwrite);
    }

    internal static void WriteAtomic(string path, string text, bool overwrite = true) {
        string target = Path.GetFullPath(path);
        string temporary = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            File.WriteAllText(temporary, text, new System.Text.UTF8Encoding(false));
            File.Move(temporary, target, overwrite);
        }
        finally {
            if (File.Exists(temporary)) {
                File.Delete(temporary);
            }
        }
    }

    /// <summary>Converts the document into objects suitable for PowerShell inspection.</summary>
    /// <returns>The PowerShell representation of the layout.</returns>
    public PSObject ToPowerShell() =>
        Object(JsonSerializer.SerializeToElement(this, TuiJson.Layout.TuiDocument));
    private static PSObject Object(JsonElement value) {
        var result = new PSObject();
        foreach (var property in value.EnumerateObject()) {
            result.Properties.Add(new PSNoteProperty(property.Name, Plain(property.Value)));
        }

        return result;
    }

    private static object? Normalize(object? value, int depth) {
        if (depth > 60) {
            throw new ArgumentException("TUI definition nesting is too deep.");
        }

        if (value is PSObject wrapper) {
            if (wrapper.BaseObject is not PSCustomObject) {
                return Normalize(wrapper.BaseObject, depth + 1);
            }

            return wrapper.Properties.ToDictionary(x => x.Name, x => Normalize(x.Value, depth + 1));
        }

        if (value is IDictionary dictionary) {
            var result = new Dictionary<string, object?>();
            foreach (DictionaryEntry pair in dictionary) {
                if (pair.Key is not string key) {
                    throw new ArgumentException("TUI keys must be strings.");
                }

                result.Add(key, Normalize(pair.Value, depth + 1));
            }

            return result;
        }

        if (value is string or bool or byte or short or int or long or float or double or decimal || value is null) {
            return value;
        }

        if (value is IEnumerable sequence) {
            return sequence.Cast<object?>().Select(x => Normalize(x, depth + 1)).ToArray();
        }

        throw new ArgumentException("Definitions contain only PowerShell objects, dictionaries, arrays and JSON values; pass handlers separately to Invoke-Tui.");
    }


}
