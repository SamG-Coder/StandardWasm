using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 371 oracle: SetWindowPos, MoveWindow, GetParent and DestroyWindow on a hidden popup and
// its hidden children, through the fixture, against real user32 on the x86 CLR. Every window
// procedure logs what it receives and passes it to the fixture's DefWindowProcW. The browser
// host registers windows with the recorded geometry and the same procedure.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

var log = new List<object>();
var operations = new List<object>();
var windows = new Dictionary<string, nint>();
var initial = new Dictionary<string, object>();
var stale = new Dictionary<string, nint>();
WindowProcedure procedure = Procedure;
const string className = "StandardWasmStage371";
unsafe
{
    fixed (char* name = className)
    {
        var type = new WindowClass { procedure = Marshal.GetFunctionPointerForDelegate(procedure), instance = GetModuleHandleW(0), name = name };
        if (RegisterClassW(&type) == 0) throw new InvalidOperationException("RegisterClassW failed.");
    }
}
windows["A"] = Open(0x80000000, 10, 20, 100, 50, 0, 0);
windows["C"] = Open(0x40000000, 3, 4, 20, 10, windows["A"], 7);
windows["D"] = Open(0x40000000, 6, 7, 8, 9, windows["A"], 8);
windows["E"] = Open(0x40000000, 1, 1, 5, 5, windows["C"], 9);
windows["F"] = Open(0x40000000, 2, 2, 6, 6, windows["A"], 10);
foreach (string name in new[] { "A", "C", "D", "E", "F" })
{
    WindowGeometry.WindowRect(windows[name]);
    int[] outer = Rect();
    WindowGeometry.ClientRect(windows[name]);
    initial[name] = new { outer, client = Rect() };
}
log.Clear();
try
{
    Query("A");
    Query("C");
    Parent("C");
    Parent("A");
    SetPosition("A", 30, 40, 200, 80, 0x14);
    Query("A");
    Query("C");
    SetPosition("A", 31, 41, 0, 0, 0x15);
    SetPosition("A", 31, 41, 200, 80, 0x14);
    SetPosition("A", 0, 0, 150, 60, 0x16);
    Query("A");
    SetPosition("A", 0, 0, 0, 0, 0x17);
    SetPosition("A", 12, 13, -5, -6, 0x14);
    Query("A");
    Move("A", 5, 6, 70, 30, 1);
    Query("A");
    Query("C");
    SetPosition("C", 1, 2, 30, 40, 0x14);
    Query("C");
    SetPosition("C", 9, 9, 0, 0, 0x15);
    Query("C");
    Move("D", 2, 3, 4, 5, 0);
    Query("D");
    SetPosition("invalid", 1, 2, 3, 4, 0x14);
    Move("invalid", 1, 2, 3, 4, 0);
    Query("E");
    Destroy("E");
    Destroy("C");
    Parent("C");
    Destroy("A");
    Parent("D");
    Parent("F");
    Destroy("invalid");
    File.WriteAllText(args[0], JsonSerializer.Serialize(new { assembly = typeof(WindowGeometry).Assembly.Location,
        clr = Environment.Version.ToString(), initial, operations }));
}
finally
{
    foreach (nint hwnd in windows.Values) DestroyWindow(hwnd);
}

nint Handle(string target) => target == "invalid" ? -99 : target == "zero" ? 0 : windows.TryGetValue(target, out nint live) ? live : stale[target];
string Name(nint hwnd) => hwnd == 0 ? "zero" : windows.FirstOrDefault(entry => entry.Value == hwnd).Key ?? "unknown";
int[] Rect() => new[] { WindowGeometry.Left(), WindowGeometry.Top(), WindowGeometry.Right(), WindowGeometry.Bottom() };
object[] TakeLog()
{
    var entries = log.ToArray();
    log.Clear();
    return entries;
}

void Query(string target)
{
    int outerResult = WindowGeometry.WindowRect(Handle(target));
    int[] outer = Rect();
    int clientResult = WindowGeometry.ClientRect(Handle(target));
    operations.Add(new { kind = "query", target, expected = new { outerResult, outer, clientResult, client = Rect() } });
}

void Parent(string target)
{
    WindowGeometry.SetSavedError(789);
    string parent = Name(WindowGeometry.Parent(Handle(target)));
    operations.Add(new { kind = "parent", target, expected = new { parent, error = WindowGeometry.SavedError() } });
}

void SetPosition(string target, int x, int y, int width, int height, uint flags)
{
    WindowGeometry.SetSavedError(789);
    int result = WindowGeometry.SetPosition(Handle(target), 0, x, y, width, height, flags);
    operations.Add(new { kind = "set-position", target, x, y, width, height, flags,
        expected = new { result, error = WindowGeometry.SavedError(), log = TakeLog() } });
}

void Move(string target, int x, int y, int width, int height, int repaint)
{
    WindowGeometry.SetSavedError(789);
    int result = WindowGeometry.Move(Handle(target), x, y, width, height, repaint);
    operations.Add(new { kind = "move", target, x, y, width, height, repaint,
        expected = new { result, error = WindowGeometry.SavedError(), log = TakeLog() } });
}

void Destroy(string target)
{
    WindowGeometry.SetSavedError(789);
    int result = WindowGeometry.Destroy(Handle(target));
    if (result != 0)
    {
        // A stale HWND stays addressable; the children went with their parent.
        foreach (string name in target == "A" ? new[] { "A", "C", "D", "E", "F" } : target == "C" ? new[] { "C", "E" } : new[] { target })
            if (windows.Remove(name, out nint hwnd)) stale[name] = hwnd;
    }
    operations.Add(new { kind = "destroy", target, expected = new { result, error = WindowGeometry.SavedError(), log = TakeLog() } });
}

// Logs the message and the fields its lParam points to, then defers to DefWindowProcW. Window
// names are resolved before a window is removed from the map.
nint Procedure(nint hwnd, uint msg, nuint wParam, nint lParam)
{
    string self = Name(hwnd);
    object detail = msg switch
    {
        0x0046 or 0x0047 => Enumerable.Range(2, 5).Select(i => WindowGeometry.ReadInt(lParam + 4 * i)).ToArray(),
        0x0083 => Enumerable.Range(0, 4).Select(i => WindowGeometry.ReadInt(lParam + 4 * i)).ToArray(),
        0x0210 => new object[] { (int)wParam, Name(lParam) },
        _ => new object[] { (int)wParam, (int)lParam }
    };
    log.Add(new { window = self, msg, detail });
    return WindowGeometry.DefaultProcedure(hwnd, msg, wParam, lParam);
}

nint Open(uint style, int x, int y, int width, int height, nint parent, int id)
{
    unsafe
    {
        fixed (char* name = className)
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
    static extern int DestroyWindow(nint hwnd);
    [DllImport("KERNEL32.dll", ExactSpelling = true)]
    static extern nint GetModuleHandleW(nint name);
}
