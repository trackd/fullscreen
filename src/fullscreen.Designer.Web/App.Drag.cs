using NetWasm.UI;
using NetWasm.UI.Reactive;
using fullscreen.Custom;

namespace fullscreen.Designer.Web;

public readonly record struct LayoutDropPoint(string Id, double X, double Y, bool FromCanvas = false);
public readonly record struct LayoutDropPlacement(string Id, LayoutDropPosition Position, bool Horizontal);

public enum LayoutDropPosition {
    Before,
    Inside,
    After
}

public partial class App {
    [Reactive] private partial string? dragType { get; set; }
    [Reactive] private partial string? dragNodeId { get; set; }
    internal bool DragActive => dragType is not null || dragNodeId is not null;

    internal string? PreviewDragLabel(string id) {
        var node = FindDropNode(document.Root, id)?.Node;
        if (node is null || node == document.Root) {
            return null;
        }
        return node.Type == "Button" && !string.IsNullOrWhiteSpace(node.Text)
            ? node.Text
            : ControlLabel(node.Type);
    }

    private void BeginPaletteDrag(string type) {
        dragType = type;
        dragNodeId = null;
    }

    internal void BeginLayoutDrag(string id) {
        dragNodeId = id;
        dragType = null;
    }

    internal void EndLayoutDrag() {
        dragType = null;
        dragNodeId = null;
    }

    internal LayoutDropPlacement? PreviewDrop(LayoutDropPoint drop) =>
        FindPlacement(drop, out _)?.Preview;

    internal void DropControl(LayoutDropPoint drop) {
        var placement = FindPlacement(drop, out bool full);
        string? type = dragType;
        EndLayoutDrag();
        if (placement is not { } valid) {
            if (full) {
                status = "This container has no room for another control.";
            }
            return;
        }

        ChangeLayout(() => {
            var control = valid.Moving ?? CreatePaletteNode(type!);
            valid.PreviousParent?.Children.Remove(control);
            int index = valid.Preview.Position switch {
                LayoutDropPosition.Inside => valid.Parent.Children.Count,
                LayoutDropPosition.Before => valid.Parent.Children.IndexOf(valid.Target),
                _ => valid.Parent.Children.IndexOf(valid.Target) + 1
            };
            valid.Parent.Children.Insert(index, control);
            Select(control);
        });
    }

    internal (LayoutDropPlacement Preview, TuiNode Target, TuiNode Parent, TuiNode? Moving, TuiNode? PreviousParent)?
        FindPlacement(LayoutDropPoint drop, out bool full) {
        full = false;
        if (WorkspaceBlocked || !DragActive) {
            return null;
        }

        var hovered = drop.Id.Length == 0 ? null : FindDropNode(document.Root, drop.Id);
        var target = hovered?.Node ?? document.Root;
        var source = dragNodeId is { } id ? FindDropNode(document.Root, id) : null;
        var moving = source?.Node;
        if (dragNodeId is not null
            && (moving is null || moving == document.Root || FindDropNode(moving, target.Id) is not null)) {
            return null;
        }

        var targetParent = hovered?.Parent;
        bool horizontal = drop.FromCanvas && targetParent?.Type is ("HStack" or "WrapHStack");
        double fraction = horizontal ? drop.X : drop.Y;
        var previousParent = source?.Parent;
        bool inside = target == document.Root
            || (fraction is >= .25 and <= .75 && (CanContain(target) || target == previousParent));
        var parent = inside ? target : targetParent!;
        if (parent != previousParent && !CanContain(parent)) {
            full = true;
            return null;
        }

        var position = inside ? LayoutDropPosition.Inside
            : fraction < .5 ? LayoutDropPosition.Before : LayoutDropPosition.After;
        return (new LayoutDropPlacement(target.Id, position, horizontal), target, parent, moving, previousParent);
    }

    private static (TuiNode Node, TuiNode? Parent)? FindDropNode(TuiNode node, string id, TuiNode? parent = null) {
        if (node.Id == id) {
            return (node, parent);
        }
        foreach (var child in node.Children) {
            if (FindDropNode(child, id, node) is { } match) {
                return match;
            }
        }
        return null;
    }
}
