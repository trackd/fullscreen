// The part of the Blazor component API that the Designer's generated Razor code uses.
using System.Globalization;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.JSInterop;

namespace Microsoft.AspNetCore.Components {
    public delegate void RenderFragment(RenderTreeBuilder builder);

    [AttributeUsage(AttributeTargets.Property)] public sealed class ParameterAttribute : Attribute;
    [AttributeUsage(AttributeTargets.Property)] public sealed class EditorRequiredAttribute : Attribute;
    [AttributeUsage(AttributeTargets.Property)] public sealed class InjectAttribute : Attribute;

    public class ChangeEventArgs : EventArgs { public object? Value { get; set; } }

    internal interface IEventCallback { Task InvokeUntyped(object? arg); }

    public readonly struct EventCallback(object? receiver, MulticastDelegate? callback) : IEventCallback {
        public static readonly EventCallbackFactory Factory = new();
        internal object? Receiver => receiver;
        public bool HasDelegate => callback is not null;
        public Task InvokeAsync(object? arg) {
            var target = callback;
            return EventRunner.Run(receiver, () => EventRunner.Call(target, arg!));
        }
        public Task InvokeAsync() => InvokeAsync(null);
        Task IEventCallback.InvokeUntyped(object? arg) => InvokeAsync(arg);
    }

    public readonly struct EventCallback<T>(object? receiver, MulticastDelegate? callback) : IEventCallback {
        public bool HasDelegate => callback is not null;
        public Task InvokeAsync(T? arg) {
            var target = callback;
            return EventRunner.Run(receiver, () => EventRunner.Call(target, arg!));
        }
        public Task InvokeAsync() => InvokeAsync(default);
        Task IEventCallback.InvokeUntyped(object? arg) => InvokeAsync((T?)arg);
    }

    internal static class EventRunner {
        internal static Task Call<T>(MulticastDelegate? callback, T arg) {
            switch (callback) {
                case null: return Task.CompletedTask;
                case Action action: action(); return Task.CompletedTask;
                case Func<Task> task: return task();
                case Action<T> action: action(arg); return Task.CompletedTask;
                case Func<T, Task> task: return task(arg);
                default: throw new InvalidOperationException("Unsupported event callback.");
            }
        }
        internal static Task Run(object? receiver, Func<Task> work) =>
            receiver is ComponentBase component ? component.HandleEventAsync(work) : work();
    }

    public sealed class EventCallbackFactory {
        public EventCallback Create(object receiver, EventCallback callback) => callback;
        public EventCallback Create(object receiver, Action callback) => new(receiver, callback);
        public EventCallback Create(object receiver, Action<object> callback) => new(receiver, callback);
        public EventCallback Create(object receiver, Func<Task> callback) => new(receiver, callback);
        public EventCallback Create(object receiver, Func<object, Task> callback) => new(receiver, callback);
        public EventCallback<T> Create<T>(object receiver, EventCallback callback) => new(callback.Receiver ?? receiver, (Func<Task>)callback.InvokeAsync);
        public EventCallback<T> Create<T>(object receiver, EventCallback<T> callback) => callback;
        public EventCallback<T> Create<T>(object receiver, Action callback) => new(receiver, callback);
        public EventCallback<T> Create<T>(object receiver, Action<T> callback) => new(receiver, callback);
        public EventCallback<T> Create<T>(object receiver, Func<Task> callback) => new(receiver, callback);
        public EventCallback<T> Create<T>(object receiver, Func<T, Task> callback) => new(receiver, callback);
    }

    public static class EventCallbackFactoryBinderExtensions {
        public static EventCallback<ChangeEventArgs> CreateBinder(this EventCallbackFactory factory, object receiver, Action<string> setter, string existing, CultureInfo? culture = null) =>
            factory.Create<ChangeEventArgs>(receiver, args => setter((args.Value as string)!));
        public static EventCallback<ChangeEventArgs> CreateBinder(this EventCallbackFactory factory, object receiver, Func<string, Task> setter, string existing, CultureInfo? culture = null) =>
            factory.Create<ChangeEventArgs>(receiver, args => setter((args.Value as string)!));
        public static EventCallback<ChangeEventArgs> CreateBinder(this EventCallbackFactory factory, object receiver, Action<bool> setter, bool existing, CultureInfo? culture = null) =>
            factory.Create<ChangeEventArgs>(receiver, args => setter(args.Value is true));
        public static EventCallback<ChangeEventArgs> CreateBinder(this EventCallbackFactory factory, object receiver, Func<bool, Task> setter, bool existing, CultureInfo? culture = null) =>
            factory.Create<ChangeEventArgs>(receiver, args => setter(args.Value is true));
        public static EventCallback<ChangeEventArgs> CreateBinder(this EventCallbackFactory factory, object receiver, Func<int, Task> setter, int existing, CultureInfo? culture = null) =>
            factory.Create<ChangeEventArgs>(receiver, args => {
                // Blazor binds a cleared number field as the type's default value and ignores other invalid text.
                string text = args.Value as string ?? "";
                int value = 0;
                return text.Length == 0 || int.TryParse(text, NumberStyles.Integer, culture ?? CultureInfo.CurrentCulture, out value) ? setter(value) : Task.CompletedTask;
            });
    }

    public static class BindConverter {
        public static string? FormatValue(string? value, CultureInfo? culture = null) => value;
        public static bool FormatValue(bool value, CultureInfo? culture = null) => value;
        public static string FormatValue(int value, CultureInfo? culture = null) => value.ToString(culture ?? CultureInfo.CurrentCulture);
    }

    public readonly struct ElementReference(int id) { internal int Id => id; }

    public static class ElementReferenceExtensions {
        public static ValueTask FocusAsync(this ElementReference element, bool preventScroll = false) {
            fullscreen.Designer.NetWasm.Dom.Focus(element.Id, preventScroll);
            return ValueTask.CompletedTask;
        }
    }

    public abstract class ComponentBase {
        internal ComponentNode? Tree;
        internal bool Queued;
        private bool initialized, rendered;
        protected virtual void BuildRenderTree(RenderTreeBuilder builder) { }
        protected virtual void OnInitialized() { }
        protected virtual Task OnInitializedAsync() => Task.CompletedTask;
        protected virtual void OnParametersSet() { }
        protected virtual Task OnAfterRenderAsync(bool firstRender) => Task.CompletedTask;
        protected void StateHasChanged() { if (!Queued) { Renderer.Enqueue(this); } }

        // Generated for each component: Blazor does these two through reflection.
        internal virtual void SetParameter(string name, object? value) => throw new InvalidOperationException($"{GetType().Name} has no parameter '{name}'.");
        internal virtual void Inject(IJSRuntime browser) { }
        /// <summary>Calls a [JSInvokable] method; generated for components that have one.</summary>
        internal virtual void InvokeFromBrowser(string method, string argument) => throw new InvalidOperationException($"{GetType().Name} has no browser method '{method}'.");

        internal void Build(RenderTreeBuilder builder) => BuildRenderTree(builder);
        internal void ApplyParameters(List<(string Name, object? Value)> parameters) {
            var context = SynchronizationContext.Current;
            foreach (var (name, value) in parameters) { SetParameter(name, value); }
            if (!initialized) {
                initialized = true;
                OnInitialized();
                var initialization = OnInitializedAsync();
                if (!initialization.IsCompletedSuccessfully) { Renderer.Observe(RefreshAfter(initialization)); }
            }
            OnParametersSet();
            SynchronizationContext.SetSynchronizationContext(context);
            StateHasChanged();
        }
        internal void AfterRender() {
            bool first = !rendered;
            rendered = true;
            Renderer.Observe(OnAfterRenderAsync(first));
        }
        internal Task HandleEventAsync(Func<Task> work) {
            // A terminal session installs its own context, which must not capture what components await next.
            var context = SynchronizationContext.Current;
            var task = work();
            SynchronizationContext.SetSynchronizationContext(context);
            StateHasChanged();
            return task.IsCompletedSuccessfully ? task : RefreshAfter(task);
        }
        private async Task RefreshAfter(Task task) {
            await task;
            StateHasChanged();
        }
    }
}

namespace Microsoft.AspNetCore.Components.CompilerServices {
    public static class RuntimeHelpers {
        public static T TypeCheck<T>(T value) => value;
        public static Func<T, Task> CreateInferredBindSetter<T>(Func<T, Task> callback, T value) => callback;
        public static Func<T, Task> CreateInferredBindSetter<T>(Action<T> callback, T value) => argument => { callback(argument); return Task.CompletedTask; };
        public static Task InvokeAsynchronousDelegate(Action callback) { callback(); return Task.CompletedTask; }
        public static Task InvokeAsynchronousDelegate(Func<Task> callback) => callback();
    }
}

namespace Microsoft.AspNetCore.Components.Web {
    public class MouseEventArgs : EventArgs {
        public double OffsetX { get; set; }
        public double OffsetY { get; set; }
        public long Button { get; set; }
        public long Buttons { get; set; }
        public bool CtrlKey { get; set; }
        public bool ShiftKey { get; set; }
        public bool AltKey { get; set; }
        public bool MetaKey { get; set; }
    }
    public class DragEventArgs : MouseEventArgs;
    public class WheelEventArgs : MouseEventArgs { public double DeltaY { get; set; } }
    public class KeyboardEventArgs : EventArgs {
        public string Key { get; set; } = "";
        public bool CtrlKey { get; set; }
        public bool ShiftKey { get; set; }
        public bool AltKey { get; set; }
        public bool MetaKey { get; set; }
    }
}

namespace Microsoft.AspNetCore.Components.Forms {
    public interface IBrowserFile { string Name { get; } Stream OpenReadStream(long maxAllowedSize = 512000); }

    public sealed class InputFileChangeEventArgs(IReadOnlyList<IBrowserFile> files) : EventArgs {
        public int FileCount => files.Count;
        public IReadOnlyList<IBrowserFile> GetMultipleFiles(int maximumFileCount = 10) => files.Count <= maximumFileCount ? files
            : throw new InvalidOperationException($"The maximum number of files accepted is {maximumFileCount}, but {files.Count} were supplied.");
    }

    public sealed class InputFile : ComponentBase {
        private readonly List<(string Name, object? Value)> attributes = [];
        public EventCallback<InputFileChangeEventArgs> OnChange { get; set; }
        internal override void SetParameter(string name, object? value) {
            if (name == nameof(OnChange)) { OnChange = (EventCallback<InputFileChangeEventArgs>)value!; return; }
            attributes.RemoveAll(item => item.Name == name);
            attributes.Add((name, value));
        }
        protected override void BuildRenderTree(RenderTreeBuilder builder) {
            builder.OpenElement(0, "input");
            foreach (var (name, value) in attributes) { builder.AddAttribute(1, name, value); }
            builder.AddAttribute(2, "type", "file");
            builder.AddAttribute(3, "onfiles", OnChange);
            builder.CloseElement();
        }
    }

    internal sealed class BrowserFile(int element, int index, string name, long size) : IBrowserFile {
        public string Name => name;
        public Stream OpenReadStream(long maxAllowedSize = 512000) => size <= maxAllowedSize
            ? new FileContent(element, index)
            : throw new IOException($"Supplied file with size {size} bytes exceeds the maximum of {maxAllowedSize} bytes.");

        private sealed class FileContent(int element, int index) : Stream {
            private MemoryStream? content;
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) {
                content ??= new(Convert.FromBase64String(await fullscreen.Designer.NetWasm.Dom.ReadFile(element, index)));
                return content.Read(buffer.Span);
            }
            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
                ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
            public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("Read browser files asynchronously.");
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
    }
}

namespace Microsoft.JSInterop {
    using System.Text;
    using System.Text.Json;
    using Microsoft.AspNetCore.Components;
    using fullscreen.Designer.NetWasm;

    public sealed class JSException(string message, Exception inner) : Exception(message, inner);
    public interface IJSRuntime { ValueTask<T> InvokeAsync<T>(string identifier, params object?[] args); }
    public interface IJSInProcessRuntime : IJSRuntime { void InvokeVoid(string identifier, params object?[] args); }
    public static class JSRuntimeExtensions {
        public static async ValueTask InvokeVoidAsync(this IJSRuntime runtime, string identifier, params object?[] args) => await runtime.InvokeAsync<string?>(identifier, args);
    }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class JSInvokableAttribute : Attribute;

    /// <summary>Lets JavaScript call a component until it is disposed.</summary>
    public abstract class DotNetObjectReference : IDisposable {
        private static readonly Dictionary<int, DotNetObjectReference> Live = [];
        private static int next;
        internal int Id { get; } = ++next;
        private ComponentBase component = null!;
        public static DotNetObjectReference<T> Create<T>(T value) where T : ComponentBase {
            var reference = new DotNetObjectReference<T> { component = value };
            Live.Add(reference.Id, reference);
            return reference;
        }
        internal static ComponentBase Find(int id) => Live.TryGetValue(id, out var reference)
            ? reference.component : throw new ObjectDisposedException(nameof(DotNetObjectReference));
        public void Dispose() {
            Live.Remove(Id);
            GC.SuppressFinalize(this);
        }
    }
    public sealed class DotNetObjectReference<T> : DotNetObjectReference;

    internal sealed class BrowserRuntime : IJSInProcessRuntime {
        public async ValueTask<T> InvokeAsync<T>(string identifier, params object?[] args) {
            try {
                // A leading '=' marks a string, so that null stays distinct from an empty one.
                string result = await Dom.Invoke(identifier, Arguments(args));
                return (T)(object?)(result.Length == 0 ? null : result[1..])!;
            }
            catch (System.Runtime.InteropServices.JavaScript.JSException error) { throw new JSException(error.Message, error); }
        }
        public void InvokeVoid(string identifier, params object?[] args) {
            if (identifier != "fullscreenCanvas.draw") { throw new NotSupportedException(identifier); }
            Dom.Draw(((ElementReference)args[0]!).Id, (int)args[1]!, (int)args[2]!, (int)args[3]!, (int)args[4]!, (byte[])args[5]!, string.Join('\0', (List<string>)args[6]!));
        }
        private static string Arguments(object?[] args) {
            using var buffer = new MemoryStream();
            using (var writer = new Utf8JsonWriter(buffer)) {
                writer.WriteStartArray();
                foreach (object? arg in args) {
                    switch (arg) {
                        case null: writer.WriteNullValue(); break;
                        case string text: writer.WriteStringValue(text); break;
                        case ElementReference element: writer.WriteStartObject(); writer.WriteNumber("element", element.Id); writer.WriteEndObject(); break;
                        case DotNetObjectReference reference: writer.WriteStartObject(); writer.WriteNumber("component", reference.Id); writer.WriteEndObject(); break;
                        default: throw new NotSupportedException(arg.GetType().Name);
                    }
                }
                writer.WriteEndArray();
            }
            return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        }
    }
}
