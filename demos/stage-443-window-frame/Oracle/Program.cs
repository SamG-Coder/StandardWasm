using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 443 oracle: the non-client frame of hidden windows at (-32000, -32000), through the fixture,
// against real user32 on the x86 CLR (a DPI-unaware process, so every value is at 96 DPI): the frame
// metrics, AdjustWindowRectEx, DefWindowProcW(WM_NCCALCSIZE) and a dense grid of
// DefWindowProcW(WM_NCHITTEST) results over five framed styles, plus WM_SYSCOMMAND(SC_CLOSE) on a
// throwaway window. Nothing is shown and no input is synthesized.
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
    fixed (char* name = "Stage443")
    {
        var type = new WindowClass { procedure = Marshal.GetFunctionPointerForDelegate(procedure), instance = GetModuleHandleW(0), name = name };
        if (RegisterClassW(&type) == 0) throw new InvalidOperationException("RegisterClassW failed.");
    }
}
// WS_OVERLAPPEDWINDOW; a fixed caption with a system menu; a tool window; sizable without a maximize
// box; WinForms' FixedDialog (WS_EX_DLGMODALFRAME).
var styles = new (string name, uint style, uint extended)[]
{
    ("F", 0x00cf0000, 0), ("G", 0x00c80000, 0), ("T", 0x00cf0000, 0x80), ("K", 0x00ce0000, 0), ("D", 0x00c80000, 0x1)
};
foreach (var (name, style, extended) in styles) windows[name] = Open(extended, style, Off, Off, 400, 300);
foreach (var (name, hwnd) in windows)
    initial[name] = new { style = GetWindowLongW(hwnd, -16), extendedStyle = GetWindowLongW(hwnd, -20), outer = Outer(hwnd), client = Client(hwnd) };
log.Clear();
try
{
    foreach (int index in new[] { 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 15, 20, 21, 28, 29, 30, 31, 32, 33, 34, 35, 45, 46,
        49, 50, 51, 52, 53, 54, 55, 56, 57, 71, 72, 83, 84, 92 })
        operations.Add(new { kind = "metric", index, expected = WindowFrame.FrameMetric(index) });
    foreach (var (_, style, extended) in styles)
        foreach (int menu in new[] { 0, 1 })
        {
            WindowFrame.SetFrameError(789);
            int result = WindowFrame.Adjust(10, 20, 110, 220, style, menu, (uint)extended);
            operations.Add(new { kind = "adjust", style, menu, extendedStyle = extended, expected = new { result,
                rect = new[] { WindowFrame.AdjustedLeft(), WindowFrame.AdjustedTop(), WindowFrame.AdjustedRight(), WindowFrame.AdjustedBottom() } } });
        }
    foreach (var (name, _, _) in styles)
    {
        int result = (int)WindowFrame.CalculateClient(windows[name], 100, 50, 500, 350);
        operations.Add(new { kind = "calculate", target = name, expected = new { result,
            rect = new[] { WindowFrame.AdjustedLeft(), WindowFrame.AdjustedTop(), WindowFrame.AdjustedRight(), WindowFrame.AdjustedBottom() }, log = TakeLog() } });
    }
    // The hit-test grid: offsets from the window's top-left corner.
    var columns = Enumerable.Range(-1, 42).Concat(Enumerable.Range(5, 21).Select(i => i * 8)).Concat(Enumerable.Range(0, 81).Select(i => 200 + 2 * i))
        .Concat(Enumerable.Range(360, 41)).Distinct().OrderBy(x => x).ToArray();
    var rows = Enumerable.Range(-1, 62).Concat(Enumerable.Range(15, 50).Select(i => i * 4)).Concat(Enumerable.Range(260, 41))
        .Distinct().OrderBy(y => y).ToArray();
    foreach (var (name, _, _) in styles)
    {
        nint hwnd = windows[name];
        var grid = rows.Select(y => columns.Select(x => (int)WindowFrame.DefaultFrame(hwnd, 0x0084, 0, Pack(Off + x, Off + y))).ToArray()).ToArray();
        operations.Add(new { kind = "hit-grid", target = name, columns, rows, expected = new { grid, log = TakeLog() } });
    }
    // Where a fixed frame's side border turns into its padded form: every row of the left edge for
    // three heights.
    foreach (int height in new[] { 200, 300, 500 })
    {
        nint fixedFrame = Open(0, 0x00c80000, Off, Off, 400, height);
        var edge = Enumerable.Range(0, height).Select(y => Enumerable.Range(0, 9)
            .Select(x => (int)WindowFrame.DefaultFrame(fixedFrame, 0x0084, 0, Pack(Off + x, Off + y))).ToArray()).ToArray();
        log.Clear();
        operations.Add(new { kind = "fixed-edge", height, expected = edge });
        DestroyWindow(fixedFrame);
        log.Clear();
    }
    // SC_CLOSE: WM_CLOSE, whose default destroys the window.
    nint closing = Open(0, 0x00cf0000, Off, Off, 200, 100);
    windows["X"] = closing;
    log.Clear();
    WindowFrame.SetFrameError(789);
    int closed = (int)WindowFrame.DefaultFrame(closing, 0x0112, 0xf060, 0);
    operations.Add(new { kind = "sys-close", target = "X", expected = new { result = closed, log = TakeLog(), alive = IsWindow(closing) } });
    windows.Remove("X");

    File.WriteAllText(args[0], JsonSerializer.Serialize(new { assembly = typeof(WindowFrame).Assembly.Location,
        clr = Environment.Version.ToString(), initial, operations }));
}
finally
{
    foreach (nint hwnd in windows.Values) DestroyWindow(hwnd);
}

static int Pack(int low, int high) => (low & 0xffff) | (high << 16);
string Name(nint hwnd) => hwnd == 0 ? "zero" : windows.FirstOrDefault(entry => entry.Value == hwnd).Key ?? "other";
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

unsafe int[] Client(nint hwnd)
{
    int* rect = stackalloc int[4];
    GetClientRect(hwnd, rect);
    int* origin = stackalloc int[2];
    ClientToScreen(hwnd, origin);
    return new[] { origin[0], origin[1], origin[0] + rect[2], origin[1] + rect[3] };
}

nint Procedure(nint hwnd, uint msg, nuint wParam, nint lParam)
{
    // WM_GETOBJECT comes from accessibility clients on the recording machine, not the window manager.
    if (msg != 0x003d) log.Add(new { window = Name(hwnd), msg, detail = new[] { (int)wParam, msg == 0x0083 ? 0 : (int)lParam } });
    return WindowFrame.DefaultFrame(hwnd, msg, wParam, lParam);
}

nint Open(uint extended, uint style, int x, int y, int width, int height)
{
    unsafe
    {
        fixed (char* name = "Stage443")
        {
            nint hwnd = CreateWindowExW(extended, name, null, style, x, y, width, height, 0, 0, 0, 0);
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
    static extern int IsWindow(nint hwnd);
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
