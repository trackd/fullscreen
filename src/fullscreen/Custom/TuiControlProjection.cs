using System.Management.Automation;
using System.Runtime.CompilerServices;

namespace fullscreen.Custom;

// Keep detailed metadata lazy without exposing collector or UI types to PowerShell.
internal static class TuiControlProjection {
    private sealed class Details(TuiControlInfo control) {
        internal TuiControlInfo Control { get; } = control;
        internal object? Native { get; set; }
        internal object? Properties { get; set; }
        internal bool HasNative { get; set; }
        internal bool HasProperties { get; set; }
    }
    private static readonly ConditionalWeakTable<PSObject, Details> Projections = new();
    private static readonly System.Reflection.MethodInfo NativeGetter = typeof(TuiControlProjection).GetMethod(nameof(GetNativeProperties))!;
    private static readonly System.Reflection.MethodInfo NativeSetter = typeof(TuiControlProjection).GetMethod(nameof(SetNativeProperties))!;
    private static readonly System.Reflection.MethodInfo DetailsGetter = typeof(TuiControlProjection).GetMethod(nameof(GetPropertyDetails))!;
    private static readonly System.Reflection.MethodInfo DetailsSetter = typeof(TuiControlProjection).GetMethod(nameof(SetPropertyDetails))!;
    internal static PSObject Create(TuiControlInfo control) {
        var result = new PSObject();
        result.TypeNames.Insert(0, "fullscreen.TuiControl");
        result.Properties.Add(new PSNoteProperty("Name", control.Name));
        result.Properties.Add(new PSNoteProperty("Category", control.Category));
        result.Properties.Add(new PSNoteProperty("Description", control.Description));
        result.Properties.Add(new PSNoteProperty("ReusedBy", control.ReusedBy));
        result.Properties.Add(new PSNoteProperty("Binding", control.Binding));
        result.Properties.Add(new PSNoteProperty("Events", (string[])control.Events.Clone()));
        result.Properties.Add(new PSNoteProperty("Properties", (string[])control.Properties.Clone()));
        result.Properties.Add(new PSNoteProperty("Live", control.Live));
        Projections.Add(result, new(control));
        result.Properties.Add(new PSCodeProperty("NativeProperties", NativeGetter, NativeSetter));
        result.Properties.Add(new PSCodeProperty("PropertyDetails", DetailsGetter, DetailsSetter));
        return result;
    }

    /// <summary>Materializes native property metadata when first read by PowerShell.</summary>
    public static object? GetNativeProperties(PSObject instance) {
        var details = Projections.GetValue(instance, static value => new(TuiControlCatalog.Get((string)value.Properties["Name"].Value)));
        if (!details.HasNative) {
            details.Native = details.Control.NativeProperties.Select(ToNativeProperty).ToArray();
            details.HasNative = true;
        }
        return details.Native;
    }

    /// <summary>Replaces this result's native property metadata.</summary>
    public static void SetNativeProperties(PSObject instance, object? value) {
        var details = Projections.GetValue(instance, static item => new(TuiControlCatalog.Get((string)item.Properties["Name"].Value)));
        details.Native = value;
        details.HasNative = true;
    }

    /// <summary>Materializes full property metadata when first read by PowerShell.</summary>
    public static object? GetPropertyDetails(PSObject instance) {
        var details = Projections.GetValue(instance, static value => new(TuiControlCatalog.Get((string)value.Properties["Name"].Value)));
        if (!details.HasProperties) {
            details.Properties = TuiControlCatalog.GetProperties(details.Control.Name).Select(ToPropertyDetail).ToArray();
            details.HasProperties = true;
        }
        return details.Properties;
    }

    /// <summary>Replaces this result's full property metadata.</summary>
    public static void SetPropertyDetails(PSObject instance, object? value) {
        var details = Projections.GetValue(instance, static item => new(TuiControlCatalog.Get((string)item.Properties["Name"].Value)));
        details.Properties = value;
        details.HasProperties = true;
    }

    private static PSObject ToNativeProperty(TuiPropertyInfo property) {
        var detail = new PSObject();
        detail.Properties.Add(new PSNoteProperty("Name", property.Name));
        detail.Properties.Add(new PSNoteProperty("Type", property.Type));
        detail.Properties.Add(new PSNoteProperty("Choices", (string[])property.Choices.Clone()));
        detail.Properties.Add(new PSNoteProperty("Description", property.Description));
        return detail;
    }

    private static PSObject ToPropertyDetail(TuiPropertyInfo property) {
        var detail = new PSObject();
        detail.Properties.Add(new PSNoteProperty("Name", property.Name));
        detail.Properties.Add(new PSNoteProperty("Type", property.Type));
        detail.Properties.Add(new PSNoteProperty("DefaultValue", TuiControlCatalog.CopyDefault(property.DefaultValue)));
        detail.Properties.Add(new PSNoteProperty("Choices", (string[])property.Choices.Clone()));
        detail.Properties.Add(new PSNoteProperty("Group", property.Group));
        detail.Properties.Add(new PSNoteProperty("Description", property.Description));
        return detail;
    }
}
