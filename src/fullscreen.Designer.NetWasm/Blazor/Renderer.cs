// Builds component trees, compares them with the previous ones and sends the DOM edits in one batch.
using System.Text;
using Microsoft.JSInterop;
using fullscreen.Designer.NetWasm;

namespace Microsoft.AspNetCore.Components {
    internal abstract class RenderNode {
        internal int Sequence, Occurrence, Dom;
        internal object? Key;
    }
    internal sealed class TextNode(string text) : RenderNode { internal string Text => text; }
    internal sealed class MarkupNode(string html) : RenderNode { internal string Html => html; }
    internal abstract class ContainerNode : RenderNode {
        internal List<RenderNode> Children = [];
        internal ContainerNode? Parent;
    }
    internal sealed class RegionNode : ContainerNode;
    internal sealed class ElementNode(string tag) : ContainerNode {
        internal string Tag => tag;
        internal readonly List<AttributeEntry> Attributes = [];
        internal Action<ElementReference>? Capture;
    }
    internal sealed class ComponentNode(Type type, Func<ComponentBase> create) : ContainerNode {
        internal Type Type => type;
        internal Func<ComponentBase> Create => create;
        internal readonly List<(string Name, object? Value)> Parameters = [];
        internal Action<object>? Capture;
        internal ComponentBase Instance = null!;
    }
    // A value is a string, true, an event callback or, for names ending in :preventDefault, a flag.
    internal sealed class AttributeEntry(string name, object? value) {
        internal string Name => name;
        internal object? Value = value;
        internal string? Updates;
    }

    internal static class Renderer {
        private static readonly Queue<ComponentBase> Pending = [];
        private static readonly List<ComponentBase> Completed = [];
        private static readonly Dictionary<(int Element, string Event), (IEventCallback Callback, ElementNode Node)> Handlers = [];
        private static readonly EditBatch Batch = new();
        private static readonly BrowserRuntime Browser = new();
        private static bool working;
        private static int nextDom = 1;

        internal static void Mount(ComponentBase root) {
            var host = new ElementNode("div");
            var node = new ComponentNode(root.GetType(), () => root);
            host.Children.Add(node);
            Work(() => Create(node, host));
        }

        internal static void Enqueue(ComponentBase component) {
            component.Queued = true;
            Pending.Enqueue(component);
            if (!working) { Work(null); }
        }

        /// <summary>Runs an event handler or update, then renders everything it changed.</summary>
        private static void Work(Action? action) {
            if (working) {
                action?.Invoke();
                return;
            }
            working = true;
            try {
                action?.Invoke();
                while (Pending.Count > 0) {
                    while (Pending.TryDequeue(out var component)) {
                        component.Queued = false;
                        if (component.Tree is { } node) { Render(component, node); }
                    }
                    Batch.Send();
                    ComponentBase[] completed = [.. Completed];
                    Completed.Clear();
                    foreach (var component in completed) {
                        if (component.Tree is not null) { component.AfterRender(); }
                    }
                }
            }
            finally { working = false; }
        }

        internal static void Dispatch(int element, string name, object args) {
            if (!Handlers.TryGetValue((element, name), out var handler)) { return; }
            if (args is ChangeEventArgs change && handler.Node.Attributes.Find(item => item.Name == name)?.Updates is { } updates) {
                // The control already shows the new value. Recording it lets a rejected edit be written back.
                object? shown = change.Value is false ? null : change.Value;
                if (handler.Node.Attributes.Find(item => item.Name == updates) is { } target) { target.Value = shown; }
                else if (shown is not null) { handler.Node.Attributes.Add(new(updates, shown)); }
            }
            Work(() => Observe(handler.Callback.InvokeUntyped(args)));
        }

        internal static void Call(ComponentBase component, string method, string argument) => Work(() => Observe(component.HandleEventAsync(() => {
            component.InvokeFromBrowser(method, argument);
            return Task.CompletedTask;
        })));

        internal static async void Observe(Task task) {
            try { await task; }
            catch (OperationCanceledException) { }
            catch (Exception error) { Dom.Report(error.ToString()); }
        }

        private static void Render(ComponentBase component, ComponentNode node) {
            var builder = new Rendering.RenderTreeBuilder();
            component.Build(builder);
            var previous = node.Children;
            node.Children = builder.Finish();
            Diff(previous, node.Children, node, -1);
            Completed.Add(component);
        }

        private static int ElementOf(ContainerNode node) {
            while (node is not ElementNode) { node = node.Parent!; }
            return node.Dom;
        }

        // The first DOM node at or below a tree node, or 0.
        private static int FirstDom(RenderNode node) {
            if (node is not (RegionNode or ComponentNode)) { return node.Dom; }
            foreach (var child in ((ContainerNode)node).Children) {
                if (FirstDom(child) is not 0 and int dom) { return dom; }
            }
            return 0;
        }

        // The DOM node that follows a container's content inside its element; 0 means the end.
        private static int NextDom(ContainerNode node) {
            while (node is not ElementNode) {
                var siblings = node.Parent!.Children;
                for (int next = siblings.IndexOf(node) + 1; next < siblings.Count; next++) {
                    if (FirstDom(siblings[next]) is not 0 and int dom) { return dom; }
                }
                node = node.Parent;
            }
            return 0;
        }

        private static bool Same(RenderNode left, RenderNode right) => (left, right) switch {
            (ElementNode a, ElementNode b) => a.Tag == b.Tag,
            (ComponentNode a, ComponentNode b) => a.Type == b.Type,
            (MarkupNode a, MarkupNode b) => a.Html == b.Html,
            (TextNode, TextNode) or (RegionNode, RegionNode) => true,
            _ => false
        };

        private static (object, int) Identity(RenderNode node) => (node.Key ?? node.Sequence, node.Occurrence);

        // Siblings match by key, or by source position and how often that position has occurred.
        // 'end' is the DOM node after this content, or -1 to look it up when needed.
        private static void Diff(List<RenderNode> before, List<RenderNode> after, ContainerNode parent, int end) {
            if (after.Count == 0 && before.Count == 0) { return; }
            int element = ElementOf(parent);
            if (before.Count == 0) {
                foreach (var node in after) { Create(node, parent); }
                if (end < 0) { end = NextDom(parent); }
                foreach (var node in after) { Insert(node, element, end); }
                return;
            }
            var order = new int[after.Count];
            bool aligned = before.Count == after.Count;
            for (int index = 0; aligned && index < order.Length; index++) {
                var (old, node) = (before[index], after[index]);
                aligned = old.Sequence == node.Sequence && old.Occurrence == node.Occurrence && Equals(old.Key, node.Key) && Same(old, node);
                order[index] = index;
            }
            if (!aligned) {
                var available = new Dictionary<(object, int), int>(before.Count);
                for (int index = 0; index < before.Count; index++) { available[Identity(before[index])] = index; }
                for (int index = 0; index < order.Length; index++) {
                    var identity = Identity(after[index]);
                    order[index] = available.TryGetValue(identity, out int old) && Same(before[old], after[index]) && available.Remove(identity) ? old : -1;
                }
                foreach (int index in available.Values) { Remove(before[index], true); }
            }
            // Walk backwards so that each node is placed before one that is already in position.
            int next = end;
            int lowest = int.MaxValue;
            for (int index = order.Length - 1; index >= 0; index--) {
                var node = after[index];
                int old = order[index];
                if (old >= 0) {
                    if (next < 0 && node is RegionNode) { next = NextDom(parent); }
                    Update(before[old], node, parent, next);
                }
                else { Create(node, parent); }
                if (old >= 0 && old < lowest) { lowest = old; }
                else {
                    if (next < 0) { next = NextDom(parent); }
                    Insert(node, element, next);
                }
                if (FirstDom(node) is not 0 and int dom) { next = dom; }
            }
        }

        private static void Insert(RenderNode node, int element, int before) {
            if (node is RegionNode or ComponentNode) {
                foreach (var child in ((ContainerNode)node).Children) { Insert(child, element, before); }
            }
            else { Batch.Insert(element, node.Dom, before); }
        }

        private static void Create(RenderNode node, ContainerNode parent) {
            if (node is ContainerNode container) { container.Parent = parent; }
            switch (node) {
                case TextNode text:
                    text.Dom = nextDom++;
                    Batch.Text(text.Dom, text.Text);
                    break;
                case MarkupNode markup:
                    markup.Dom = nextDom++;
                    Batch.Markup(markup.Dom, markup.Html);
                    break;
                case ElementNode element:
                    element.Dom = nextDom++;
                    Batch.Element(element.Dom, element.Tag);
                    foreach (var attribute in element.Attributes) { Set(element, attribute, null); }
                    foreach (var child in element.Children) { Create(child, element); }
                    foreach (var child in element.Children) { Insert(child, element.Dom, 0); }
                    element.Capture?.Invoke(new ElementReference(element.Dom));
                    break;
                case RegionNode region:
                    foreach (var child in region.Children) { Create(child, region); }
                    break;
                case ComponentNode component:
                    component.Instance = component.Create();
                    component.Instance.Tree = component;
                    component.Instance.Inject(Browser);
                    component.Capture?.Invoke(component.Instance);
                    component.Instance.ApplyParameters(component.Parameters);
                    break;
            }
        }

        private static void Update(RenderNode old, RenderNode node, ContainerNode parent, int next) {
            node.Dom = old.Dom;
            if (node is ContainerNode container) { container.Parent = parent; }
            switch (old, node) {
                case (TextNode before, TextNode after):
                    if (before.Text != after.Text) { Batch.SetText(node.Dom, after.Text); }
                    break;
                case (RegionNode before, RegionNode after):
                    Diff(before.Children, after.Children, after, next);
                    break;
                case (ElementNode before, ElementNode after):
                    UpdateAttributes(before, after);
                    Diff(before.Children, after.Children, after, 0);
                    break;
                case (ComponentNode before, ComponentNode after):
                    after.Instance = before.Instance;
                    after.Children = before.Children;
                    foreach (var child in after.Children) {
                        if (child is ContainerNode nested) { nested.Parent = after; }
                    }
                    after.Instance.Tree = after;
                    if (Changed(before.Parameters, after.Parameters)) { after.Instance.ApplyParameters(after.Parameters); }
                    break;
            }
        }

        // Like Blazor, only skip a child when every parameter is an unchanged immutable value.
        private static bool Changed(List<(string Name, object? Value)> before, List<(string Name, object? Value)> after) {
            if (before.Count != after.Count) { return true; }
            for (int index = 0; index < after.Count; index++) {
                object? value = after[index].Value;
                if (before[index].Name != after[index].Name || value is not (null or string or bool or int) || !Equals(before[index].Value, value)) { return true; }
            }
            return false;
        }

        private static void UpdateAttributes(ElementNode before, ElementNode after) {
            bool aligned = before.Attributes.Count == after.Attributes.Count;
            for (int index = 0; aligned && index < after.Attributes.Count; index++) { aligned = before.Attributes[index].Name == after.Attributes[index].Name; }
            if (!aligned) {
                foreach (var attribute in before.Attributes) {
                    if (after.Attributes.Exists(item => item.Name == attribute.Name)) { continue; }
                    if (attribute.Value is IEventCallback) { Handlers.Remove((after.Dom, attribute.Name)); }
                    else { Batch.Attribute(after.Dom, attribute.Name, null); }
                }
            }
            for (int index = 0; index < after.Attributes.Count; index++) {
                var attribute = after.Attributes[index];
                Set(after, attribute, aligned ? before.Attributes[index] : before.Attributes.Find(item => item.Name == attribute.Name));
            }
        }

        private static void Set(ElementNode node, AttributeEntry attribute, AttributeEntry? old) {
            if (attribute.Value is IEventCallback callback) {
                Handlers[(node.Dom, attribute.Name)] = (callback, node);
                if (old is null) { Batch.Listen(node.Dom, attribute.Name); }
            }
            else if (!Equals(old?.Value, attribute.Value)) {
                if (attribute.Name.EndsWith(":preventDefault", StringComparison.Ordinal)) {
                    Batch.Prevent(node.Dom, attribute.Name[..^":preventDefault".Length], attribute.Value is true);
                }
                else { Batch.Attribute(node.Dom, attribute.Name, attribute.Value is true ? "" : (string?)attribute.Value); }
            }
        }

        private static void Remove(RenderNode node, bool detach) {
            if (node is RegionNode or ComponentNode) {
                foreach (var child in ((ContainerNode)node).Children) { Remove(child, detach); }
                if (node is ComponentNode component) {
                    component.Instance.Tree = null;
                    (component.Instance as IDisposable)?.Dispose();
                }
                return;
            }
            if (node is ElementNode element) {
                foreach (var attribute in element.Attributes) {
                    if (attribute.Value is IEventCallback) { Handlers.Remove((element.Dom, attribute.Name)); }
                }
                foreach (var child in element.Children) { Remove(child, false); }
            }
            Batch.Remove(node.Dom, detach);
        }
    }

    /// <summary>DOM edits as numbers plus one string, so that a batch crosses into JavaScript once.</summary>
    internal sealed class EditBatch {
        private readonly List<int> edits = [];
        private readonly StringBuilder text = new();
        private readonly Dictionary<string, int> ids = new(StringComparer.Ordinal);

        private int Id(string value) {
            if (!ids.TryGetValue(value, out int id)) {
                id = ids.Count;
                ids.Add(value, id);
                if (id > 0) { text.Append('\0'); }
                text.Append(value.Replace('\0', '\ufffd'));
            }
            return id;
        }
        private void Add(int operation, int node, int first, int second = 0) {
            edits.Add(operation);
            edits.Add(node);
            edits.Add(first);
            edits.Add(second);
        }
        internal void Element(int node, string tag) => Add(1, node, Id(tag));
        internal void Text(int node, string value) => Add(2, node, Id(value));
        internal void Markup(int node, string html) => Add(3, node, Id(html));
        internal void Insert(int parent, int node, int before) => Add(4, node, parent, before);
        internal void SetText(int node, string value) => Add(5, node, Id(value));
        internal void Attribute(int node, string name, string? value) => Add(6, node, Id(name), value is null ? -1 : Id(value));
        internal void Listen(int node, string name) => Add(7, node, Id(name));
        internal void Prevent(int node, string name, bool prevent) => Add(8, node, Id(name), prevent ? 1 : 0);
        internal void Remove(int node, bool detach) => Add(9, node, detach ? 1 : 0);
        internal void Send() {
            if (edits.Count == 0) { return; }
            int[] sent = [.. edits];
            string strings = text.ToString();
            edits.Clear();
            text.Clear();
            ids.Clear();
            Dom.Apply(sent, strings);
        }
    }
}

namespace Microsoft.AspNetCore.Components.Rendering {
    public sealed class RenderTreeBuilder {
        private readonly List<RenderNode> root = [];
        private readonly Stack<ContainerNode> open = [];

        private void Add(int sequence, RenderNode node) {
            node.Sequence = sequence;
            (open.TryPeek(out var parent) ? parent.Children : root).Add(node);
        }
        internal List<RenderNode> Finish() {
            Number(root);
            return root;
        }
        // Repeated source positions, such as the body of a loop, get an occurrence number.
        private static void Number(List<RenderNode> nodes) {
            Dictionary<object, int>? counts = null;
            int highest = -1;
            for (int index = 0; index < nodes.Count; index++) {
                var node = nodes[index];
                if (counts is null && (node.Key is not null || node.Sequence <= highest)) {
                    counts = [];
                    for (int earlier = 0; earlier < index; earlier++) { Count(counts, nodes[earlier]); }
                }
                if (counts is not null) { Count(counts, node); }
                highest = Math.Max(highest, node.Sequence);
                if (node is ElementNode or RegionNode) { Number(((ContainerNode)node).Children); }
            }
        }
        private static void Count(Dictionary<object, int> counts, RenderNode node) {
            object identity = node.Key ?? node.Sequence;
            counts.TryGetValue(identity, out node.Occurrence);
            counts[identity] = node.Occurrence + 1;
        }

        public void OpenElement(int sequence, string name) {
            var node = new ElementNode(name);
            Add(sequence, node);
            open.Push(node);
        }
        public void CloseElement() => open.Pop();
        public void OpenComponent<T>(int sequence) where T : ComponentBase, new() {
            var node = new ComponentNode(typeof(T), static () => new T());
            Add(sequence, node);
            open.Push(node);
        }
        public void CloseComponent() => open.Pop();
        public void SetKey(object? value) => open.Peek().Key = value;
        public void AddMarkupContent(int sequence, string markup) =>
            Add(sequence, string.IsNullOrWhiteSpace(markup) ? new TextNode(markup) : new MarkupNode(markup));
        public void AddContent(int sequence, string? text) => Add(sequence, new TextNode(text ?? ""));
        public void AddContent(int sequence, object? value) => Add(sequence, new TextNode(value?.ToString() ?? ""));
        public void AddContent(int sequence, RenderFragment? fragment) {
            if (fragment is null) { return; }
            var region = new RegionNode();
            Add(sequence, region);
            open.Push(region);
            fragment(this);
            open.Pop();
        }

        private void Append(string name, object? value) {
            if (open.Peek() is ComponentNode component) { component.Parameters.Add((name, value)); }
            else if (value is not (null or false)) { ((ElementNode)open.Peek()).Attributes.Add(new(name, value)); }
        }
        public void AddAttribute(int sequence, string name) => Append(name, open.Peek() is ComponentNode ? true : "");
        public void AddAttribute(int sequence, string name, bool value) => Append(name, value);
        public void AddAttribute(int sequence, string name, string? value) => Append(name, value);
        public void AddAttribute(int sequence, string name, EventCallback value) => Append(name, value.HasDelegate || open.Peek() is ComponentNode ? value : null);
        public void AddAttribute<T>(int sequence, string name, EventCallback<T> value) => Append(name, value.HasDelegate || open.Peek() is ComponentNode ? value : null);
        public void AddAttribute(int sequence, string name, object? value) =>
            Append(name, open.Peek() is ComponentNode || value is string or bool or null ? value : value.ToString());
        public void AddComponentParameter(int sequence, string name, object? value) => Append(name, value);
        public void AddEventPreventDefaultAttribute(int sequence, string name, bool value) => Append(name + ":preventDefault", value);
        public void SetUpdatesAttributeName(string name) => ((ElementNode)open.Peek()).Attributes[^1].Updates = name;
        public void AddElementReferenceCapture(int sequence, Action<ElementReference> capture) => ((ElementNode)open.Peek()).Capture = capture;
        public void AddComponentReferenceCapture(int sequence, Action<object> capture) => ((ComponentNode)open.Peek()).Capture = capture;
    }
}
