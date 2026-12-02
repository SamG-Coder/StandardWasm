using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 445 oracle: DefWindowProcW's answers to the messages of Windows' move/size loop and to the
// non-client clicks that start it, for hidden windows at (-32000, -32000) in a DPI-unaware process.
// The live loop is never entered: it reads only hardware input and would move, clip or capture the
// owner's real cursor (owner direction: no desktop interaction). So every window procedure logs
// WM_SYSCOMMAND and WM_CONTEXTMENU and answers them itself, without DefWindowProcW, and the
// minimize/maximize/close boxes (which DefWindowProcW tracks with a loop of its own) are not pressed.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

const int Off = -32000;
var log = new List<object>();
var operations = new List<object>();
var windows = new Dictionary<string, nint>();
var initial = new Dictionary<string, object>();
WindowProcedure procedure = Procedure;
unsafe
{
    fixed (char* name = "Stage445")
    {
        var type = new WindowClass { procedure = Marshal.GetFunctionPointerForDelegate(procedure), instance = GetModuleHandleW(0), name = name };
        if (RegisterClassW(&type) == 0) throw new InvalidOperationException("RegisterClassW failed.");
    }
}
windows["F"] = Open(0x00cf0000, 400, 300);
windows["G"] = Open(0x00c80000, 300, 200);
foreach (var (name, hwnd) in windows)
    initial[name] = new { style = GetWindowLongW(hwnd, -16), extendedStyle = GetWindowLongW(hwnd, -20), outer = Outer(hwnd), client = Client(hwnd) };
log.Clear();
int Pack(int x, int y) => (x & 0xffff) | (y << 16);
int caption = Pack(Off + 100, Off + 15);
try
{
    foreach (string target in new[] { "F", "G" })
    {
        Plain(target, 0x0231, 0, 0);
        Plain(target, 0x0232, 0, 0);
        Plain(target, 0x0215, 0, 0);
        Rect(target, 0x0216, 0, Off + 5, Off + 6, Off + 205, Off + 156);
        for (uint edge = 1; edge <= 8; edge++) Rect(target, 0x0214, edge, Off + 5, Off + 6, Off + 205, Off + 156);
        MinMax(target);
        // Non-client button-up, move and right-button-up defaults. Button-down and double-click
        // messages are not sent: on the caption and edges DefWindowProcW waits on real input to
        // tell a click from a drag before it sends SC_MOVE/SC_SIZE (a first recording attempt
        // waited until its timeout), so that mapping is documented, not recorded.
        foreach (int hit in new[] { 2, 20, 8, 9, 1, 10, 13 }) Plain(target, 0x00a2, (uint)hit, caption);
        foreach (int hit in new[] { 2, 20, 8, 9, 1, 10, 13 }) Plain(target, 0x00a0, (uint)hit, caption);
        foreach (int hit in new[] { 2, 3, 1 }) Plain(target, 0x00a5, (uint)hit, caption);
    }
    File.WriteAllText(args[0], JsonSerializer.Serialize(new { assembly = typeof(FrameTracking).Assembly.Location,
        clr = Environment.Version.ToString(), initial, operations }));
}
finally
{
    foreach (nint hwnd in windows.Values) DestroyWindow(hwnd);
}

string Name(nint hwnd) => hwnd == 0 ? "zero" : windows.FirstOrDefault(entry => entry.Value == hwnd).Key ?? "other";
object[] TakeLog()
{
    var entries = log.ToArray();
    log.Clear();
    return entries;
}

void Plain(string target, uint msg, uint wParam, int lParam)
{
    int result = (int)FrameTracking.DefaultTracking(windows[target], msg, wParam, lParam);
    operations.Add(new { kind = "plain", target, msg, wParam, lParam, expected = new { result, log = TakeLog() } });
}

void Rect(string target, uint msg, uint wParam, int left, int top, int right, int bottom)
{
    int result = (int)FrameTracking.DefaultWithRect(windows[target], msg, wParam, left, top, right, bottom);
    operations.Add(new { kind = "rect", target, msg, wParam, rect = new[] { left, top, right, bottom }, expected = new { result,
        rect = Enumerable.Range(0, 4).Select(FrameTracking.Slot).ToArray(), log = TakeLog() } });
}

void MinMax(string target)
{
    int result = (int)FrameTracking.DefaultWithMinMax(windows[target], 1000);
    operations.Add(new { kind = "minmax", target, seed = 1000, expected = new { result,
        info = Enumerable.Range(0, 10).Select(FrameTracking.Slot).ToArray(), log = TakeLog() } });
}

unsafe int[] Outer(nint hwnd)
{
    int* rect = stackalloc int[4];
    GetWindowRect(hwnd, rect);
    return new[] { rect[0], rect[1], rect[2], rect[3] };
}

unsafe int[] Client(nint hwnd)
{
    int* rect = stackalloc int[4];
    GetClientRect(hwnd, rect);
    int* origin = stackalloc int[2];
    ClientToScreen(hwnd, origin);
    return new[] { origin[0], origin[1], origin[0] + rect[2], origin[1] + rect[3] };
}

// Logs every message (WM_GETOBJECT aside: it comes from accessibility clients on the recording
// machine). WM_SYSCOMMAND and WM_CONTEXTMENU stop here, so no loop or menu starts.
nint Procedure(nint hwnd, uint msg, nuint wParam, nint lParam)
{
    if (msg != 0x003d) log.Add(new { window = Name(hwnd), msg, detail = new[] { (int)wParam, (int)lParam } });
    if (msg is 0x0112 or 0x007b) return 0;
    return FrameTracking.DefaultTracking(hwnd, msg, wParam, lParam);
}

nint Open(uint style, int width, int height)
{
    unsafe
    {
        fixed (char* name = "Stage445")
        {
            nint hwnd = CreateWindowExW(0, name, null, style, Off, Off, width, height, 0, 0, 0, 0);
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
