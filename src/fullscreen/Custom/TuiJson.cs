using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace fullscreen.Custom;

/// <summary>Compile-time JSON metadata for layouts, so reading and writing them needs no reflection.</summary>
[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(TuiDocument))]
[JsonSerializable(typeof(JsonElement))]
// Literal layouts and state values: everything TuiDocument.Normalize, TuiDocument.Plain and LayoutImport can return.
[JsonSerializable(typeof(Dictionary<string, object?>))]
[JsonSerializable(typeof(object[]))]
[JsonSerializable(typeof(List<object?>))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(byte))]
[JsonSerializable(typeof(short))]
[JsonSerializable(typeof(int))]
[JsonSerializable(typeof(long))]
[JsonSerializable(typeof(float))]
[JsonSerializable(typeof(double))]
[JsonSerializable(typeof(decimal))]
[JsonSerializable(typeof(TimeSpan))]
internal sealed partial class TuiJson : JsonSerializerContext {
    internal static TuiJson Layout { get; } = new(new JsonSerializerOptions {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        MaxDepth = 64,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    });

    /// <summary>Gets the metadata of a type listed above.</summary>
    internal static JsonTypeInfo For(Type type) =>
        Layout.GetTypeInfo(type) ?? throw new ArgumentException($"'{type.Name}' is not a layout value.");
}

/// <summary>A settable layout property, accessed through the code the JSON generator emits.</summary>
internal sealed class TuiNodeProperty {
    private readonly Func<object, object?> _get;
    private readonly Action<object, object?> _set;

    private TuiNodeProperty(JsonPropertyInfo property) {
        Name = property.Name;
        PropertyType = property.PropertyType;
        _get = property.Get!;
        _set = property.Set!;
    }

    internal static TuiNodeProperty[] All { get; } = [
        .. TuiJson.Layout.TuiNode.Properties.Where(property => property.Set is not null).Select(property => new TuiNodeProperty(property))
    ];
    internal string Name { get; }
    internal Type PropertyType { get; }
    internal static TuiNodeProperty? Find(string name) =>
        Array.Find(All, property => property.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    internal static TuiNodeProperty Get(string name) =>
        Find(name) ?? throw new ArgumentException($"Unknown layout property '{name}'.");
    internal object? GetValue(TuiNode node) => _get(node);
    internal void SetValue(TuiNode node, object? value) => _set(node, value);
}
