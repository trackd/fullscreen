using NetWasm.UI;
using NetWasm.UI.Reactive;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

public partial class LayerActions {
    public required App Owner { get; init; }
}

public partial class LayerTree {
    public required App Owner { get; init; }
    public required TuiNode Node { get; init; }
    [Reactive] private partial LayoutDropPosition? dropPosition { get; set; }

    partial void OnInit() => _ = new Effect(() => { if (!Owner.DragActive) dropPosition = null; });

    private TuiNode Current { get { _ = Owner.document; return Node; } }
    private string Id => Current.Id;
    private string NodeType => Current.Type;
    private string Label => Current is { Text.Length: > 0, Type: not ("TextBox" or "TextArea") } ? Node.Text : Node.Id;
    private TuiNode[] cachedChildren = [];
    private IReadOnlyList<TuiNode> Children {
        get {
            var children = Current.Children;
            bool changed = cachedChildren.Length != children.Count;
            for (int i = 0; i < children.Count && !changed; i++) changed = !ReferenceEquals(cachedChildren[i], children[i]);
            if (changed) cachedChildren = [.. children];
            return cachedChildren;
        }
    }
    private bool IsRoot => Node == Owner.document.Root;
    private bool Shown => IsRoot || MatchesBranch(Current, Owner.layerSearch);
    private bool IsCollapsed => Owner.Collapsed(Id);

    internal static bool MatchesNode(TuiNode node, string search) =>
        node.Id.Contains(search, StringComparison.OrdinalIgnoreCase)
        || node.Type.Contains(search, StringComparison.OrdinalIgnoreCase)
        || (node.Type is not ("TextBox" or "TextArea") && node.Text.Contains(search, StringComparison.OrdinalIgnoreCase));
    private static bool MatchesBranch(TuiNode node, string search) =>
        MatchesNode(node, search) || node.Children.Any(child => MatchesBranch(child, search));

    private LayoutDropPoint DropPoint(DomEvent mouse) => new(Node.Id, .5, (mouse.ClientY - row.GetRect().Top) / 32);
    private void PreviewDrop(DomEvent mouse) => dropPosition = Owner.DragActive ? Owner.PreviewDrop(DropPoint(mouse))?.Position : null;
    private void DropOnLayer(DomEvent mouse) {
        dropPosition = null;
        Owner.DropControl(DropPoint(mouse));
    }
}
