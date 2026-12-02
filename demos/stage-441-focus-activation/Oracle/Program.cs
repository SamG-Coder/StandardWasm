using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 441 oracle: SetActiveWindow, SetFocus, EnableWindow, DestroyWindow and DefWindowProcW's
// activation messages, through the fixture, against real user32 on the x86 CLR. Every window is
// hidden and sits at (-32000, -32000); nothing is shown and the process never asks to become the
// foreground application, so this records a background thread's local activation. Every window
// procedure logs every message it receives and passes it to the fixture's DefWindowProcW.
//
// The script never leaves the thread without an active window and then activates again: after a
// background thread loses activation entirely, Windows activates its windows as background windows
// (WM_NCACTIVATE FALSE, no WM_WINDOWPOSCHANGED), which a focused browser page never is. Destroying
// the active window, which deactivates the thread, comes last.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

const uint Popup = 0x80000000, Child = 0x40000000, Disabled = 0x08000000, Overlapped = 0x00cf0000;
const int Off = -32000;
var log = new List<object>();
var operations = new List<object>();
var windows = new Dictionary<string, nint>();
var stale = new Dictionary<string, nint>();
var initial = new Dictionary<string, object>();
WindowProcedure procedure = Procedure;
unsafe
{
    fixed (char* name = "Stage441")
    {
        var type = new WindowClass { procedure = Marshal.GetFunctionPointerForDelegate(procedure), instance = GetModuleHandleW(0), name = name };
        if (RegisterClassW(&type) == 0) throw new InvalidOperationException("RegisterClassW failed.");
    }
}
windows["A"] = Open(Popup, Off, Off, 200, 150, 0, 0);
windows["B"] = Open(Popup, Off, Off, 100, 100, 0, 0);
windows["C"] = Open(Child, 10, 10, 50, 50, windows["A"], 7);
windows["D"] = Open(Child | Disabled, 70, 10, 50, 50, windows["A"], 8);
windows["E"] = Open(Child, 5, 5, 20, 20, windows["C"], 9);
windows["F"] = Open(Overlapped, Off, Off, 300, 200, 0, 0);
windows["G"] = Open(Popup, Off, Off, 50, 50, 0, 0);
// H handles WM_ACTIVATE itself, without DefWindowProcW, as WinForms' Form does.
windows["H"] = Open(Popup, Off, Off, 60, 60, 0, 0);
foreach (var (name, hwnd) in windows)
    initial[name] = new { style = GetWindowLongW(hwnd, -16), extendedStyle = GetWindowLongW(hwnd, -20),
        parent = name is "C" or "D" ? "A" : name == "E" ? "C" : null };
log.Clear();
try
{
    Query();
    // G is the newest window, so it is already on top of the z-order.
    Step("activate", "G");
    Step("activate", "A");
    Query();
    Step("activate", "B");
    Step("activate", "A");
    Step("activate", "A");
    Step("activate", "C");
    Step("activate", "zero");
    Step("activate", "invalid");
    Query();
    Step("focus", "C");
    Step("focus", "E");
    Step("focus", "E");
    Step("focus", "D");
    Step("focus", "B");
    Query();
    Step("focus", "C");
    Step("focus", "zero");
    Query();
    Step("focus", "invalid");
    Step("focus", "A");
    Step("focus", "C");
    Step("enable", "C", 0);
    Query();
    Step("enable", "C", 0);
    Step("enable", "C", 1);
    Step("focus", "C");
    Step("enable", "A", 0);
    Query();
    Step("focus", "C");
    Step("activate", "A");
    Query();
    Step("enable", "A", 1);
    Step("activate", "A");
    Query();
    Step("activate", "F");
    Step("activate", "A");
    Step("activate", "H");
    Query();
    Step("focus", "H");
    Step("activate", "A");
    Query();
    Step("destroy", "B");
    Query();
    // DefWindowProcW's activation defaults, called directly while A is active and C has focus.
    Step("focus", "C");
    Default("A", 0x0006, 1, "zero");
    Query();
    Step("focus", "C");
    Default("A", 0x0006, 0, "F");
    Query();
    Default("A", 0x0006, 2, "zero");
    Query();
    Default("A", 0x0086, 1, 0);
    Default("A", 0x0086, 0, 0);
    Default("F", 0x0086, 1, 0);
    Default("F", 0x0086, 0, -1);
    Default("A", 0x001c, 1, 0);
    Default("A", 0x001c, 0, 0);
    Default("A", 0x0007, 0, 0);
    Default("A", 0x0008, 0, 0);
    Default("A", 0x000a, 1, 0);
    Default("A", 0x001f, 0, 0);
    Default("A", 0x0281, 1, unchecked((int)0xc000000f));
    Default("A", 0x0282, 2, 0);
    // Destroying the active window deactivates the thread.
    Step("activate", "G");
    Step("destroy", "G");
    Query();

    File.WriteAllText(args[0], JsonSerializer.Serialize(new { assembly = typeof(FocusActivation).Assembly.Location,
        clr = Environment.Version.ToString(), initial, operations }));
}
finally
{
    foreach (nint hwnd in windows.Values) FocusActivation.Close(hwnd);
}

nint Handle(string target) => target switch { "zero" => 0, "invalid" => -99, _ => windows.TryGetValue(target, out nint live) ? live : stale[target] };
// A word that is none of the test windows: a small value (an HWND_* constant) by number, any other
// handle as "other".
string Name(nint hwnd) => hwnd == 0 ? "zero" : windows.FirstOrDefault(entry => entry.Value == hwnd).Key ??
    stale.FirstOrDefault(entry => entry.Value == hwnd).Key ?? (hwnd > -100 && hwnd < 100 ? "hwnd:" + hwnd : "other");
object[] TakeLog()
{
    var entries = log.ToArray();
    log.Clear();
    return entries;
}

void Query() => operations.Add(new { kind = "query", expected = new { active = Name(FocusActivation.ActiveWindow()),
    focus = Name(FocusActivation.FocusedWindow()), enabled = new[] { "A", "C", "D" }.Select(name => FocusActivation.Enabled(windows[name])).ToArray() } });

void Step(string kind, string target, int argument = 0)
{
    FocusActivation.SetActivationError(789);
    string result = kind switch
    {
        "activate" => Name(FocusActivation.Activate(Handle(target))),
        "focus" => Name(FocusActivation.Focus(Handle(target))),
        "enable" => FocusActivation.Enable(Handle(target), argument).ToString(),
        _ => FocusActivation.Close(Handle(target)).ToString()
    };
    int error = FocusActivation.ActivationError();
    if (kind == "destroy" && result == "1" && windows.Remove(target, out nint hwnd)) stale[target] = hwnd;
    operations.Add(new { kind, target, argument, expected = new { result, error, log = TakeLog() } });
}

void Default(string target, uint msg, nuint wParam, object lParam)
{
    FocusActivation.SetActivationError(789);
    nint value = lParam is string name ? Handle(name) : (int)lParam;
    nint result = FocusActivation.DefaultActivation(windows[target], msg, wParam, value);
    operations.Add(new { kind = "default", target, msg, wParam = (int)wParam, lParam, expected = new {
        result = (int)result, error = FocusActivation.ActivationError(), log = TakeLog() } });
}

// Names the HWND words of the activation messages and reads WINDOWPOS.
nint Procedure(nint hwnd, uint msg, nuint wParam, nint lParam)
{
    object detail = msg switch
    {
        0x0006 => new object[] { (int)wParam, Name(lParam) },
        0x0007 or 0x0008 => new object[] { Name((nint)wParam), (int)lParam },
        0x001c => new object[] { (int)wParam, lParam == 0 ? "zero" : "thread" },
        // lParam is an internal handle that differs between runs; only whether it is zero is stable.
        0x0086 => new object[] { (int)wParam, lParam == 0 ? "zero" : "handle" },
        0x0046 or 0x0047 => new object[] { Name(FocusActivation.ReadWord(lParam)), Name(FocusActivation.ReadWord(lParam + 4)),
            FocusActivation.ReadWord(lParam + 8), FocusActivation.ReadWord(lParam + 12), FocusActivation.ReadWord(lParam + 16),
            FocusActivation.ReadWord(lParam + 20), FocusActivation.ReadWord(lParam + 24) },
        _ => new object[] { (int)wParam, (int)lParam }
    };
    // WM_GETOBJECT comes from accessibility clients running on the recording machine, not from the
    // window manager; a browser launch has none.
    if (msg != 0x003d) log.Add(new { window = Name(hwnd), msg, detail });
    if (msg == 0x0006 && Name(hwnd) == "H") return 0;
    return FocusActivation.DefaultActivation(hwnd, msg, wParam, lParam);
}

nint Open(uint style, int x, int y, int width, int height, nint parent, int id)
{
    unsafe
    {
        fixed (char* name = "Stage441")
        {
            nint hwnd = CreateWindowExW(0, name, null, style, x, y, width, height, parent, id, 0, 0);
            if (hwnd == 0) throw new InvalidOperationException("Could not open the test window.");
            return hwnd;
        }
    }
}

[UnmanagedFunctionPointer(CallingConvention.StdCall)]
delegate nint WindowProcedure(nint hwnd, uint msg, nuint wParam, nint lParam);

[StructLayout(LayoutKind.Sequential)]
unsafe struct WindowClass
{
    public uint style;
    public nint procedure;
    public int classExtra, windowExtra;
    public nint instance, icon, cursor, background;
    public char* menu, name;
}

static partial class Program
{
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern unsafe ushort RegisterClassW(WindowClass* type);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern unsafe nint CreateWindowExW(uint extended, char* type, char* title, uint style, int x, int y,
        int width, int height, nint parent, nint menu, nint module, nint param);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("KERNEL32.dll", ExactSpelling = true)]
    static extern nint GetModuleHandleW(nint name);
}
