using System.Text.Json;
using NetWasm.UI;
using NetWasm.UI.Reactive;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

public partial class App {
    private readonly List<LayoutSnapshot> undo = [];
    private readonly List<LayoutSnapshot> redo = [];
    [Reactive] private partial bool editingJson { get; set; }
    private sealed record LayoutSnapshot(string Json, string Selection);

    private static bool CanContain(TuiNode node) =>
        node.IsContainer && (node.Type is not ("Border" or "Button") || node.Children.Count == 0);

    // Invalid edits still need their own snapshot because json holds the last valid layout.
    private LayoutSnapshot Snapshot() =>
        new(valid ? json : JsonSerializer.Serialize(document, TuiJson.Layout.TuiDocument), selected.Id);

    private void Remember() {
        PushHistory(undo, Snapshot());
        redo.Clear();
    }

    private static void PushHistory(List<LayoutSnapshot> history, LayoutSnapshot snapshot) {
        history.Add(snapshot);
        if (history.Count > 64) {
            history.RemoveAt(0);
        }
    }

    private void Undo() => RestoreHistory(undo, redo);
    private void Redo() => RestoreHistory(redo, undo);

    private void RestoreHistory(List<LayoutSnapshot> source, List<LayoutSnapshot> destination) {
        if (source.Count == 0) {
            return;
        }
        PushHistory(destination, Snapshot());
        var snapshot = source[^1];
        source.RemoveAt(source.Count - 1);
        Restore(snapshot);
        Refresh();
    }

    private void Restore(LayoutSnapshot snapshot) {
        document = JsonSerializer.Deserialize(snapshot.Json, TuiJson.Layout.TuiDocument)!;
        selected = Nodes(document.Root).FirstOrDefault(node => node.Id == snapshot.Selection) ?? document.Root;
    }

    private void ChangeLayout(Action change) {
        var before = Snapshot();
        try {
            change();
            int count = 0;
            CheckStructure(document.Root, 0, ref count);
            RememberChange(before);
            Refresh();
        }
        catch (Exception error) when (error is ArgumentException or JsonException) {
            Restore(before);
            status = error.InnerException?.Message ?? error.Message;
        }
    }

    private static void CheckStructure(TuiNode node, int depth, ref int count) {
        if (++count > 512 || depth > 24) {
            throw new ArgumentException("TUI definitions allow at most 512 controls and 24 levels.");
        }
        foreach (var child in node.Children) {
            CheckStructure(child, depth + 1, ref count);
        }
    }

    private void RememberChange(LayoutSnapshot before) {
        PushHistory(undo, before);
        redo.Clear();
    }

    private void EditTitle(DomEvent args) =>
        ChangeLayout(() => document.Title = args.Value);

    internal void EditProperty(PropertyEditor.PropertyChange change) => ChangeLayout(() => {
        var descriptor = change.Property;
        string text = change.Value as string ?? "";
        if (change.Native) {
            string key = selected.Options.Keys.FirstOrDefault(name => name.Equals(descriptor.Name, StringComparison.OrdinalIgnoreCase)) ?? descriptor.Name;
            if (text.Length == 0) {
                selected.Options.Remove(key);
            }
            else {
                selected.Options[key] = descriptor.Choices.Length > 0 ? JsonSerializer.SerializeToElement(text, TuiJson.Layout.String) : JsonSerializer.Deserialize(text, TuiJson.Layout.JsonElement);
            }
            return;
        }

        var property = TuiNodeProperty.Get(descriptor.Name);
        object? value = property.PropertyType == typeof(string) ? text
            : property.PropertyType == typeof(bool) ? change.Value
            : string.IsNullOrWhiteSpace(text) ? TuiControlCatalog.CopyDefault(descriptor.DefaultValue)
            : JsonSerializer.Deserialize(text, TuiJson.For(property.PropertyType));
        if (descriptor.Name == nameof(TuiNode.Options) && value is null) {
            throw new ArgumentException("Options must be a JSON object.");
        }
        string previousId = selected.Id;
        property.SetValue(selected, value);
        switch (descriptor.Name) {
            case "Type":
                TuiControlCatalog.ResetUnsupported(selected);
                break;
            case "Id":
                foreach (var node in Nodes(document.Root).Where(node => node.Target.Equals(previousId, StringComparison.OrdinalIgnoreCase))) {
                    node.Target = selected.Id;
                }
                foreach (var command in document.Commands.Where(command => command.Scope.Equals(previousId, StringComparison.OrdinalIgnoreCase))) {
                    command.Scope = selected.Id;
                }
                break;
        }
    });

    private void Add(string type) {
        var parent = CanContain(selected) ? selected : ParentOf(document.Root, selected);
        if (parent is null || !CanContain(parent)) {
            status = "Select a container with room for another control.";
            return;
        }
        ChangeLayout(() => {
            var node = CreatePaletteNode(type);
            parent.Children.Add(node);
            Select(node);
        });
    }

    private TuiNode CreatePaletteNode(string type) {
        var node = TuiControlCatalog.CreateNode(type, Nodes(document.Root), document.Commands);
        if (NativeOnly) {
            node.Bind = "";
        }
        return node;
    }

    internal void Move(int offset) {
        var siblings = ParentOf(document.Root, selected)!.Children;
        int index = siblings.IndexOf(selected);
        int destination = index + offset;
        if (destination >= 0 && destination < siblings.Count) {
            ChangeLayout(() => {
                siblings.RemoveAt(index);
                siblings.Insert(destination, selected);
            });
        }
    }

    internal void Remove() => ChangeLayout(() => {
        var parent = ParentOf(document.Root, selected)!;
        parent.Children.Remove(selected);
        selected = parent;
    });

    private void Indent() => ChangeLayout(() => {
        var parent = ParentOf(document.Root, selected)!;
        int index = parent.Children.IndexOf(selected);
        var destination = parent.Children[index - 1];
        parent.Children.Remove(selected);
        destination.Children.Add(selected);
    });

    private void Outdent() => ChangeLayout(() => {
        var parent = ParentOf(document.Root, selected)!;
        var grandparent = ParentOf(document.Root, parent)!;
        if (!CanContain(grandparent)) {
            throw new ArgumentException("The outer container has no room for another control.");
        }
        parent.Children.Remove(selected);
        grandparent.Children.Insert(grandparent.Children.IndexOf(parent) + 1, selected);
    });

    private void Wrap(DomEvent args) {
        string type = args.Value;
        if (type.Length == 0) {
            return;
        }
        WrapIn(type);
    }

    internal void WrapIn(string type) {
        ChangeLayout(() => {
            var parent = ParentOf(document.Root, selected)!;
            var wrapper = TuiControlCatalog.CreateNode(type, Nodes(document.Root), document.Commands);
            wrapper.TabTitle = selected.TabTitle;
            selected.TabTitle = "";
            wrapper.Children.Add(selected);
            parent.Children[parent.Children.IndexOf(selected)] = wrapper;
            Select(wrapper);
        });
    }

    internal void Duplicate() => ChangeLayout(() => {
        var parent = ParentOf(document.Root, selected)!;
        if (!CanContain(parent)) {
            throw new ArgumentException("The parent has no room for another control.");
        }
        var copy = JsonSerializer.Deserialize(JsonSerializer.Serialize(selected, TuiJson.Layout.TuiNode), TuiJson.Layout.TuiNode)!;
        var ids = Nodes(document.Root).Select(node => node.Id)
            .Concat(document.Commands.Select(command => command.Id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var renames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in Nodes(copy)) {
            string stem = node.Id[..Math.Min(node.Id.Length, 48)] + "_copy";
            string id = stem;
            for (int suffix = 2; !ids.Add(id); suffix++) {
                id = stem + suffix;
            }
            renames.Add(node.Id, id);
            node.Id = id;
        }
        foreach (var node in Nodes(copy)) {
            if (renames.TryGetValue(node.Target, out string? target)) {
                node.Target = target;
            }
        }
        parent.Children.Insert(parent.Children.IndexOf(selected) + 1, copy);
        Select(copy);
    });
}
