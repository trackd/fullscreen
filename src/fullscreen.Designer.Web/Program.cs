using System.Runtime.InteropServices.JavaScript;
using NetWasm.UI.Browser;
using NetWasm.UI.Reactive;

namespace fullscreen.Designer.Web;

// What designer.bridge.mjs and app.mjs call.
public static partial class Program {
    public static void Main() { }

    [JSExport("start")]
    public static void Start() => BrowserApp.Start(new App(), "#app");

    [JSExport("pointer")]
    public static void Pointer(string name, double x, double y, double deltaY, int button, int buttons, int modifiers) =>
        Scheduler.Batch(() => App.Preview?.Pointer(name, new(x, y, deltaY, button, buttons, (modifiers & 1) != 0, (modifiers & 2) != 0, (modifiers & 4) != 0, (modifiers & 8) != 0)));

    [JSExport("key")]
    public static void Key(string key, int modifiers) =>
        Scheduler.Batch(() => App.Preview?.Key(new(key, (modifiers & 1) != 0, (modifiers & 2) != 0, (modifiers & 4) != 0, (modifiers & 8) != 0)));

    [JSExport("call")]
    public static void Call(string method, string argument) => Scheduler.Batch(() => App.Instance.Call(method, argument));
}
