namespace fullscreen.Designer.Web;

public partial class App {
    private string? dragType;
    private string? dragNodeId;

    private void BeginPaletteDrag(string type) {
        dragType = type;
        dragNodeId = null;
    }

    private void BeginLayoutDrag(string id) {
        dragNodeId = id;
        dragType = null;
    }

    private void EndLayoutDrag() {
        dragType = null;
        dragNodeId = null;
    }

    private void DropControl((string Id, double Vertical) drop) {
        string? type = dragType;
        string? id = dragNodeId;
        EndLayoutDrag();
        if (WorkspaceBlocked || (type is null && id is null)) {
            return;
        }

        var target = Nodes(document.Root).FirstOrDefault(node => node.Id == drop.Id) ?? document.Root;
        var moving = id is null ? null : Nodes(document.Root).FirstOrDefault(node => node.Id == id);
        if (id is not null && (moving is null || moving == document.Root || Nodes(moving).Contains(target))) {
            return;
        }

        var previousParent = moving is null ? null : ParentOf(document.Root, moving);
        bool inside = target == document.Root
            || (drop.Vertical is >= .25 and <= .75 && (CanContain(target) || target == previousParent));
        var parent = inside ? target : ParentOf(document.Root, target)!;
        if (parent != previousParent && !CanContain(parent)) {
            status = "This container has no room for another control.";
            return;
        }

        ChangeLayout(() => {
            var control = moving ?? fullscreen.Custom.TuiControlCatalog.CreateNode(type!, Nodes(document.Root), document.Commands);
            previousParent?.Children.Remove(control);
            int index = inside ? parent.Children.Count : parent.Children.IndexOf(target) + (drop.Vertical >= .5 ? 1 : 0);
            parent.Children.Insert(index, control);
            selected = control;
        });
    }
}
