using System.Globalization;
using System.Runtime.InteropServices.JavaScript;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;

namespace fullscreen.Designer.NetWasm;

/// <summary>Everything that crosses between C# and designer.dom.mjs.</summary>
public static partial class Dom {
    [JSImport("apply", "designer.dom")] internal static extern void Apply(int[] edits, string strings);
    [JSImport("invoke", "designer.dom")] internal static extern Task<string> Invoke(string identifier, string arguments);
    [JSImport("draw", "designer.dom")] internal static extern void Draw(int canvas, int columns, int rows, int cellWidth, int cellHeight, byte[] cells, string graphemes);
    [JSImport("focus", "designer.dom")] internal static extern void Focus(int element, bool preventScroll);
    [JSImport("readFile", "designer.dom")] internal static extern Task<string> ReadFile(int element, int index);
    [JSImport("report", "designer.dom")] internal static extern void Report(string error);

    [JSExport("start")]
    public static void Start() => Renderer.Mount(new fullscreen.Designer.Web.App());

    [JSExport("pointer")]
    public static void Pointer(int element, string name, double x, double y, double deltaY, int button, int buttons, int modifiers) {
        MouseEventArgs args = name.StartsWith("ondr", StringComparison.Ordinal) ? new DragEventArgs()
            : name == "onwheel" ? new WheelEventArgs { DeltaY = deltaY } : new MouseEventArgs();
        (args.OffsetX, args.OffsetY, args.Button, args.Buttons) = (x, y, button, buttons);
        (args.CtrlKey, args.ShiftKey, args.AltKey, args.MetaKey) = ((modifiers & 1) != 0, (modifiers & 2) != 0, (modifiers & 4) != 0, (modifiers & 8) != 0);
        Renderer.Dispatch(element, name, args);
    }

    [JSExport("key")]
    public static void Key(int element, string name, string key, int modifiers) => Renderer.Dispatch(element, name, new KeyboardEventArgs {
        Key = key,
        CtrlKey = (modifiers & 1) != 0,
        ShiftKey = (modifiers & 2) != 0,
        AltKey = (modifiers & 4) != 0,
        MetaKey = (modifiers & 8) != 0
    });

    [JSExport("change")]
    public static void Change(int element, string name, string value) => Renderer.Dispatch(element, name, new ChangeEventArgs { Value = value });

    [JSExport("check")]
    public static void Check(int element, string name, bool value) => Renderer.Dispatch(element, name, new ChangeEventArgs { Value = value });

    [JSExport("call")]
    public static void Call(int component, string method, string argument) =>
        Renderer.Call(Microsoft.JSInterop.DotNetObjectReference.Find(component), method, argument);

    [JSExport("files")]
    public static void Files(int element, string names, string sizes) {
        string[] size = sizes.Split('\0');
        IBrowserFile[] files = names.Length == 0 ? [] : [.. names.Split('\0').Select((name, index) =>
            new BrowserFile(element, index, name, long.Parse(size[index], CultureInfo.InvariantCulture)))];
        Renderer.Dispatch(element, "onfiles", new InputFileChangeEventArgs(files));
    }
}
