using System.Text.Json;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

public partial class PropertyEditor {
    public required App Owner { get; init; }
    public required TuiPropertyInfo Property { get; init; }
    public required TuiNode Node { get; init; }
    public bool Native { get; init; }

    private string Kind => Property.Choices.Length > 0 ? "choice" : Native ? "json" : Property.Type switch {
        "Boolean" => "check",
        "String" or "String?" => "text",
        "Int32" or "Int32?" or "Double" or "Double?" => "number",
        _ => "json"
    };

    private object? CurrentValue {
        get {
            _ = Owner.document;
            return Native
                ? Node.Options.FirstOrDefault(entry => entry.Key.Equals(Property.Name, StringComparison.OrdinalIgnoreCase)).Value
                : TuiNodeProperty.Get(Property.Name).GetValue(Node);
        }
    }

    private string DisplayValue => CurrentValue switch {
        null or JsonElement { ValueKind: JsonValueKind.Undefined } => "",
        JsonElement element when Property.Choices.Length > 0 && element.ValueKind == JsonValueKind.String => element.GetString()!,
        JsonElement element => element.GetRawText(),
        string text => text,
        var value => JsonSerializer.Serialize(value, TuiJson.Layout.Object)
    };

    private string[] Choices() => !Native && Owner.NativeOnly && Property.Name == nameof(TuiNode.Type)
        ? [.. Property.Choices.Where(choice => choice == DisplayValue || NativeTuiControls.Contains(choice))] : Property.Choices;

    private void Change(object value) => Owner.EditProperty(new PropertyChange(Property, Native, value));

    public sealed record PropertyChange(TuiPropertyInfo Property, bool Native, object? Value);
}
