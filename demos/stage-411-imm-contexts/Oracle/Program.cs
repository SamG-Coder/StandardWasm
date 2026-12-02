using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 411 (#354, lane E of #329, decision 0122). Run on the 32-bit CLR (record with
// STANDARDWASM_RECORD_ORACLE=1): two hidden STATIC windows, never shown, then a fixed script of
// IMM32 calls through the fixture. Handles are recorded by role, not value: windows by name and
// input contexts as ctx1, ctx2, ... in the order they first appear, so the browser can replay the
// same script on its own guest windows and compare.
if (Environment.Is64BitProcess) throw new InvalidOperationException("Run the oracle on a 32-bit CLR.");

var windows = new Dictionary<string, nint>
{
    ["w1"] = Native.CreateWindowExW(0, "STATIC", "w1", 0, 0, 0, 10, 10, 0, 0, 0, 0),
    ["w2"] = Native.CreateWindowExW(0, "STATIC", "w2", 0, 0, 0, 10, 10, 0, 0, 0, 0),
    ["zero"] = 0,
    ["bogusWindow"] = 0x1234,
};
if (windows["w1"] == 0 || windows["w2"] == 0) throw new InvalidOperationException("Could not create the hidden windows.");
var contexts = new Dictionary<string, nint> { ["null"] = 0, ["bogus"] = 0x1234 };
string Label(nint context)
{
    if (context == 0) return "null";
    foreach (var (name, value) in contexts) if (value == context && name.StartsWith("ctx")) return name;
    string label = "ctx" + (contexts.Count(pair => pair.Key.StartsWith("ctx")) + 1);
    contexts[label] = context;
    return label;
}

// kind, then arguments: window names, context labels or integers.
string[][] script =
[
    ["get", "w1"], ["get", "w1"], ["get", "w2"],
    ["release", "w1", "ctx1"], ["release", "w1", "bogus"],
    ["getOpen", "ctx1"], ["getConversion", "ctx1"],
    ["setOpen", "ctx1", "1"], ["getOpen", "ctx1"], ["setOpen", "ctx1", "0"],
    ["setConversion", "ctx1", "9", "1"], ["getConversion", "ctx1"], ["setConversion", "ctx1", "1", "8"],
    ["notify", "ctx1", "21", "4"], ["notify", "ctx1", "21", "1"], ["notify", "ctx1", "153", "0"],
    ["create"], ["getOpen", "ctx2"], ["getConversion", "ctx2"],
    ["associate", "w1", "ctx2"], ["get", "w1"], ["get", "w2"],
    ["associate", "w1", "null"], ["get", "w1"],
    ["associate", "w1", "ctx1"], ["get", "w1"],
    ["destroy", "ctx2"], ["destroy", "ctx2"], ["destroy", "ctx1"],
    ["getOpen", "bogus"], ["setOpen", "bogus", "1"], ["getConversion", "bogus"], ["setConversion", "bogus", "1", "8"],
    ["notify", "bogus", "21", "4"], ["associate", "w1", "bogus"],
    ["getOpen", "null"], ["getConversion", "null"], ["notify", "null", "21", "4"], ["destroy", "null"],
    ["get", "zero"], ["get", "bogusWindow"], ["associate", "zero", "null"], ["associate", "bogusWindow", "null"], ["release", "zero", "null"],
    ["destroyWindow", "w1"], ["get", "w1"], ["associate", "w1", "ctx1"], ["get", "w2"],
];

var operations = new List<object>();
foreach (string[] step in script)
{
    string kind = step[0];
    nint Window(int i) => windows[step[i]];
    nint Context(int i) => contexts[step[i]];
    int Number(int i) => int.Parse(step[i]);
    ImmContexts.SetSavedError(789);
    object value = kind switch
    {
        "get" => Label(ImmContexts.Get(Window(1))),
        "release" => ImmContexts.Release(Window(1), Context(2)),
        "create" => Label(ImmContexts.Create()),
        "destroy" => ImmContexts.Destroy(Context(1)),
        "associate" => Label(ImmContexts.Associate(Window(1), Context(2))),
        "getOpen" => ImmContexts.GetOpen(Context(1)),
        "setOpen" => ImmContexts.SetOpen(Context(1), Number(2)),
        "getConversion" => ImmContexts.GetConversion(Context(1)),
        "setConversion" => ImmContexts.SetConversion(Context(1), Number(2), Number(3)),
        "notify" => ImmContexts.Notify(Context(1), Number(2), Number(3)),
        "destroyWindow" => Native.DestroyWindow(Window(1)),
        _ => throw new InvalidOperationException(kind),
    };
    int error = kind == "destroyWindow" ? 0 : ImmContexts.SavedError();
    operations.Add(new { kind, args = step[1..], expected = new { value, error } });
}
Native.DestroyWindow(windows["w2"]);
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    clr = Environment.Version.ToString(), os = RuntimeInformation.OSDescription,
    architecture = RuntimeInformation.ProcessArchitecture.ToString(), operations
}));

static class Native
{
    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint CreateWindowExW(int exStyle, string className, string title, int style, int x, int y, int width,
        int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32")] internal static extern int DestroyWindow(nint window);
}
