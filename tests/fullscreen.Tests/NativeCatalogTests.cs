#pragma warning disable XATUIEXP001
using fullscreen.Custom;
using XenoAtom.Terminal.UI;
using XenoAtom.Terminal.UI.Controls;
using XenoAtom.Terminal.UI.Design;
using XenoAtom.Terminal.UI.Input;

namespace fullscreen.Tests;

[TestClass]
public sealed class NativeCatalogTests {
    private static readonly Type[] OptionTypes = [
        typeof(object), typeof(string), typeof(bool), typeof(int), typeof(long), typeof(float), typeof(double), typeof(decimal),
        typeof(TimeSpan), typeof(Color), typeof(XenoAtom.Terminal.UI.Geometry.Thickness), typeof(ValidationMessage)
    ];

    /// <summary>An upstream catalog change must not silently drop an option that saved documents use.</summary>
    [TestMethod]
    public void OptionsCoverEveryEditablePublicProperty() {
        foreach (var type in NativeTuiControls.Names.Select(NativeTuiControls.TypeOf).Append(typeof(Visual))) {
            string[] expected = [.. type.GetProperties()
                .Where(property => property.SetMethod?.IsPublic == true && property.GetIndexParameters().Length == 0)
                .Where(property => (Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) is var value
                    && (value.IsEnum || OptionTypes.Contains(value)))
                .Select(property => $"{property.Name}:{property.PropertyType}").Order(StringComparer.Ordinal)];
            string[] actual = [.. NativeTuiControls.ConfigurableProperties(type)
                .Select(property => $"{property.Name}:{property.PropertyType}").Order(StringComparer.Ordinal)];
            CollectionAssert.AreEqual(expected, actual, type.Name);
        }
    }

    [TestMethod]
    public void DefaultSlotsMatchTheChildrenAndContentProperties() {
        var differences = new List<string>();
        foreach (string name in NativeTuiControls.Names) {
            var type = NativeTuiControls.TypeOf(name);
            var control = DesignerControlCatalog.Find(type);
            Assert.IsNotNull(control, name);
            string? expected = typeof(ICollection<Visual>).IsAssignableFrom(type.GetProperty("Children")?.PropertyType) ? "Children"
                : type.GetProperty("Content") is { CanWrite: true } content && content.PropertyType == typeof(Visual) ? "Content" : null;
            if (expected != control.DefaultSlot?.Name) { differences.Add(name); }
        }
        // These build their own content from items or a value, so a child would replace the control itself.
        CollectionAssert.AreEqual(new[] { "EnumSelect", "Select" }, differences);
    }

    [TestMethod]
    [DataRow("TextBox", "CaretIndex", 2)]
    [DataRow("ScrollViewer", "VerticalOffset", 3)]
    [DataRow("ScrollViewer", "HorizontalOffset", 4)]
    [DataRow("TabControl", "FirstVisibleIndex", 1)]
    public void RuntimeStateOptionsStillValidate(string type, string option, int value) {
        var node = new TuiNode { Id = "control", Type = type, Text = "hello" };
        node.Options[option] = System.Text.Json.JsonSerializer.SerializeToElement(value);
        NativeTuiControls.Validate(node);
        var visual = NativeTuiControls.BuildVisual(node, _ => throw new InvalidOperationException(), _ => { }, _ => null);
        Assert.IsNotNull(visual);
    }

    /// <summary>The lists are typed, so a XenoAtom update that adds an enum or color must extend them.</summary>
    [TestMethod]
    public void EnumSelectCoversEveryPublicEnum() {
        Type[] enums = [.. typeof(Visual).Assembly.GetExportedTypes().Where(type => type.IsEnum), typeof(DayOfWeek), typeof(ConsoleColor)];
        string[] enumNames = [.. enums.Select(type => type.Name).Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(enumNames, NativeTuiControls.EnumNames);
        foreach (var type in enums) {
            var node = new TuiNode { Id = "choice", Type = "EnumSelect", EnumType = type.Name };
            var control = NativeTuiControls.TypeOf(node);
            Assert.AreEqual(type, control.GenericTypeArguments[0]);
            string[] expected = [.. control.GetProperties()
                .Where(property => property.SetMethod?.IsPublic == true && property.GetIndexParameters().Length == 0)
                .Where(property => (Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType) is var value && (value.IsEnum || OptionTypes.Contains(value)))
                .Select(property => $"{property.Name}:{property.PropertyType}").Order(StringComparer.Ordinal)];
            string[] configurableProperties = [.. NativeTuiControls.ConfigurableProperties(control)
                .Select(property => $"{property.Name}:{property.PropertyType}").Order(StringComparer.Ordinal)];
            CollectionAssert.AreEqual(expected, configurableProperties, type.Name);
            string last = Enum.GetNames(type)[^1];
            node.Options["Value"] = System.Text.Json.JsonSerializer.SerializeToElement(last);
            node.Options["SelectedIndex"] = System.Text.Json.JsonSerializer.SerializeToElement(0);
            node.Options["IsEnabled"] = System.Text.Json.JsonSerializer.SerializeToElement(false);
            NativeTuiControls.Validate(node);
            Assert.AreEqual(control, NativeTuiControls.BuildVisual(node, _ => throw new InvalidOperationException(), _ => { }, _ => null)!.GetType());
        }
    }

    [TestMethod]
    public void ThemeColorsCoverEveryPublicColor() {
        var theme = fullscreen.Themes.ThemePalette.Default.Controls;
        (string Name, Color? Color)[] expected = [.. theme.GetType().GetProperties()
            .Where(property => property.PropertyType == typeof(Color?) && property.GetIndexParameters().Length == 0)
            .Select(property => (property.Name, (Color?)property.GetValue(theme)))];
        (string Name, Color? Color)[] actual = [.. fullscreen.Designer.Web.ThemeColors.Of(theme)];
        CollectionAssert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void LayoutPropertiesMatchThePublicModel() {
        System.Reflection.PropertyInfo[] expected = [.. typeof(TuiNode).GetProperties().Where(property => property.CanWrite)];
        (string Name, Type PropertyType)[] modelProperties = [.. expected.Select(property => (property.Name, property.PropertyType))];
        (string Name, Type PropertyType)[] layoutProperties = [.. TuiNodeProperty.All.Select(property => (property.Name, property.PropertyType))];
        CollectionAssert.AreEqual(modelProperties, layoutProperties);
        var node = new TuiNode { Language = "rust", Protocol = "Kitty", Width = 12, Items = ["a"] };
        foreach (var property in expected) {
            Assert.AreEqual(property.GetValue(node), TuiNodeProperty.Get(property.Name).GetValue(node), property.Name);
        }
    }

    [TestMethod]
    [DataRow("\"stretch\"", true)]
    [DataRow("1", true)]
    [DataRow("\"sideways\"", false)]
    [DataRow("1.5", false)]
    [DataRow("true", false)]
    public void EnumOptionsAcceptNamesAndNumbers(string json, bool valid) {
        using var value = System.Text.Json.JsonDocument.Parse(json);
        if (valid) { Assert.IsInstanceOfType<Align>(NativeTuiControls.ConvertValue(value.RootElement, typeof(Align))); }
        else { Assert.Throws<ArgumentException>(() => NativeTuiControls.ConvertValue(value.RootElement, typeof(Align))); }
    }

    [TestMethod]
    public void EnumSelectAcceptsEnumsOutsideTheCatalog() {
        var node = new TuiNode { Id = "color", Type = "EnumSelect", EnumType = nameof(PopupCloseReason) };
        Assert.IsNull(DesignerControlCatalog.Find(NativeTuiControls.TypeOf(node)));
        node.Options["Value"] = System.Text.Json.JsonSerializer.SerializeToElement("OutsidePointerPress");
        var visual = NativeTuiControls.BuildVisual(node, _ => throw new InvalidOperationException(), _ => { }, _ => null);
        Assert.AreEqual(PopupCloseReason.OutsidePointerPress, ((EnumSelect<PopupCloseReason>)visual).Value);
    }
}
