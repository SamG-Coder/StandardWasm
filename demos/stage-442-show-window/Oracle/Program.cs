using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 442 oracle: ShowWindow, IsWindowVisible and SetWindowPos show/hide, through the fixture,
// against real user32 on the x86 CLR. Every top-level window is a tool window (no taskbar button) at
// (-32000, -32000), entirely off every monitor, so a window that becomes visible is never on screen
// and has nothing to paint. Every top-level window also has WS_EX_NOACTIVATE, and only
// non-activating commands are recorded (SW_HIDE, SW_SHOWNA, SW_SHOWNOACTIVATE, SW_SHOW on children,
// SetWindowPos show and hide): a process that is not the foreground activates as a background
// thread, which a focused browser page never is, so the activating commands are documented rather
// than recorded. Minimize and maximize are not called: a maximized window fills the monitor. Every
// window procedure logs every message it receives and passes it to the fixture's DefWindowProcW.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

const uint Popup = 0x80000000, Child = 0x40000000, Overlapped = 0x00cf0000;
const uint Tool = 0x00000080, NoActivate = 0x08000000;
const int Off = -32000;
var log = new List<object>();
var operations = new List<object>();
var windows = new Dictionary<string, nint>();
var initial = new Dictionary<string, object>();
WindowProcedure procedure = Procedure;
unsafe
{
    fixed (char* name = "Stage442")
    {
        var type = new WindowClass { procedure = Marshal.GetFunctionPointerForDelegate(procedure), instance = GetModuleHandleW(0), name = name };
        if (RegisterClassW(&type) == 0) throw new InvalidOperationException("RegisterClassW failed.");
    }
}
// The first ShowWindow of a process may take its command from STARTUPINFO. A throwaway window
// absorbs that before anything is recorded.
nint warmUp = Open(Tool | NoActivate, Popup, Off, Off, 10, 10, 0, 0);
ShowVisibility.Show(warmUp, 10);
ShowVisibility.Show(warmUp, 0);
DestroyWindow(warmUp);
windows["A"] = Open(Tool | NoActivate, Popup, Off, Off, 200, 150, 0, 0);
windows["C"] = Open(0, Child, 10, 10, 50, 40, windows["A"], 7);
windows["F"] = Open(Tool | NoActivate, Overlapped, Off, Off, 300, 200, 0, 0);
windows["E"] = Open(0, Child, 5, 5, 40, 30, windows["F"], 9);

foreach (var (name, hwnd) in windows)
    initial[name] = new { style = GetWindowLongW(hwnd, -16), extendedStyle = GetWindowLongW(hwnd, -20),
        outer = Outer(hwnd), client = Client(hwnd) };
Drain();
log.Clear();
try
{
    Show("A", 8);
    Show("A", 8);
    Show("C", 5);
    Show("C", 0);
    Show("C", 1);
    Show("A", 0);
    Show("A", 0);
    Show("C", 0);
    Show("C", 5);
    Show("A", 4);
    Show("A", 0);
    Show("F", 8);
    Show("E", 0);
    Show("E", 5);
    Show("E", 5);
    Show("F", 0);
    Show("F", 4);
    Show("F", 0);
    Show("invalid", 8);
    Show("zero", 8);
    Place("C", 0x0097);
    Place("C", 0x0057);
    Place("C", 0x0057);
    Show("A", 8);
    Place("C", 0x0097);
    Place("C", 0x0097);
    Place("C", 0x0057);
    Show("A", 0);
    Default("A", 0x0018, 1, 0);
    Default("A", 0x0018, 0, 1);
    Default("A", 0x0018, 1, 3);
    Default("C", 0x0018, 0, 0);

    File.WriteAllText(args[0], JsonSerializer.Serialize(new { assembly = typeof(ShowVisibility).Assembly.Location,
        clr = Environment.Version.ToString(), initial, operations }));
}
finally
{
    foreach (nint hwnd in windows.Values) DestroyWindow(hwnd);
}

nint Handle(string target) => target switch { "zero" => 0, "invalid" => -99, _ => windows[target] };
string Name(nint hwnd) => hwnd == 0 ? "zero" : windows.FirstOrDefault(entry => entry.Value == hwnd).Key ??
    (hwnd > -100 && hwnd < 100 ? "hwnd:" + hwnd : "other");
object[] TakeLog()
{
    var entries = log.ToArray();
    log.Clear();
    return entries;
}

unsafe int[] Outer(nint hwnd)
{
    int* rect = stackalloc int[4];
    GetWindowRect(hwnd, rect);
    return new[] { rect[0], rect[1], rect[2], rect[3] };
}

// The client rectangle in screen coordinates.
unsafe int[] Client(nint hwnd)
{
    int* rect = stackalloc int[4];
    GetClientRect(hwnd, rect);
    int* origin = stackalloc int[2];
    ClientToScreen(hwnd, origin);
    return new[] { origin[0], origin[1], origin[0] + rect[2], origin[1] + rect[3] };
}

object[] Drain()
{
    var posted = new List<object>();
    while (ShowVisibility.TakeOne() != 0)
        posted.Add(new { window = Name(ShowVisibility.TakenWindow()), msg = ShowVisibility.TakenMessage(),
            wParam = (int)ShowVisibility.TakenWParam(), lParam = (int)ShowVisibility.TakenLParam() });
    return posted.ToArray();
}

object State() => new { visible = new[] { "A", "C", "F", "E" }.Select(name => ShowVisibility.Visible(windows[name])).ToArray(),
    active = Name(ShowVisibility.Active()) };

void Activate(string target)
{
    ShowVisibility.SetShowError(789);
    string result = Name(ShowVisibility.Activate(Handle(target)));
    operations.Add(new { kind = "activate", target, expected = new { result, log = TakeLog(), posted = Drain(), state = State() } });
}

void Show(string target, int command)
{
    ShowVisibility.SetShowError(789);
    int result = ShowVisibility.Show(Handle(target), command);
    int error = ShowVisibility.ShowError();
    operations.Add(new { kind = "show", target, command, expected = new { result, error, log = TakeLog(), posted = Drain(), state = State() } });
}

void Place(string target, uint flags)
{
    ShowVisibility.SetShowError(789);
    int result = ShowVisibility.Place(Handle(target), 0, 0, 0, 0, 0, flags);
    int error = ShowVisibility.ShowError();
    operations.Add(new { kind = "place", target, flags, expected = new { result, error, log = TakeLog(), posted = Drain(), state = State() } });
}

void Default(string target, uint msg, nuint wParam, nint lParam)
{
    ShowVisibility.SetShowError(789);
    int result = (int)ShowVisibility.DefaultShow(windows[target], msg, wParam, lParam);
    operations.Add(new { kind = "default", target, msg, wParam = (int)wParam, lParam = (int)lParam, expected = new {
        result, error = ShowVisibility.ShowError(), log = TakeLog(), posted = Drain(), state = State() } });
}

// Names the HWND words of the activation messages and reads WINDOWPOS and NCCALCSIZE rectangles.
nint Procedure(nint hwnd, uint msg, nuint wParam, nint lParam)
{
    object detail = msg switch
    {
        0x0006 => new object[] { (int)wParam, Name(lParam) },
        0x0007 or 0x0008 => new object[] { Name((nint)wParam), (int)lParam },
        0x001c => new object[] { (int)wParam, lParam == 0 ? "zero" : "thread" },
        0x0086 => new object[] { (int)wParam, lParam == 0 ? "zero" : "handle" },
        0x0046 or 0x0047 => new object[] { Name(ShowVisibility.ReadShowWord(lParam)), Name(ShowVisibility.ReadShowWord(lParam + 4)),
            ShowVisibility.ReadShowWord(lParam + 8), ShowVisibility.ReadShowWord(lParam + 12), ShowVisibility.ReadShowWord(lParam + 16),
            ShowVisibility.ReadShowWord(lParam + 20), ShowVisibility.ReadShowWord(lParam + 24) },
        0x0083 when wParam != 0 => Enumerable.Range(0, 4).Select(i => ShowVisibility.ReadShowWord(lParam + 4 * i)).ToArray(),
        _ => new object[] { (int)wParam, (int)lParam }
    };
    // WM_GETOBJECT comes from accessibility clients on the recording machine, not the window manager.
    if (msg != 0x003d) log.Add(new { window = Name(hwnd), msg, detail });
    return ShowVisibility.DefaultShow(hwnd, msg, wParam, lParam);
}

nint Open(uint extended, uint style, int x, int y, int width, int height, nint parent, int id)
{
    unsafe
    {
        fixed (char* name = "Stage442")
        {
            nint hwnd = CreateWindowExW(extended, name, null, style, x, y, width, height, parent, id, 0, 0);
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

static unsafe partial class Program
{
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern ushort RegisterClassW(WindowClass* type);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern nint CreateWindowExW(uint extended, char* type, char* title, uint style, int x, int y,
        int width, int height, nint parent, nint menu, nint module, nint param);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern int DestroyWindow(nint hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern int GetWindowRect(nint hwnd, int* rect);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern int GetClientRect(nint hwnd, int* rect);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern int ClientToScreen(nint hwnd, int* point);
    [DllImport("KERNEL32.dll", ExactSpelling = true)]
    static extern nint GetModuleHandleW(nint name);
}
