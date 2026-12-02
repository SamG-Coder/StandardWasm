using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 440 oracle: mouse capture, TrackMouseEvent, cursors, coordinate translation, the mouse
// metrics and DefWindowProcW's mouse messages, through the fixture, against real user32 on the x86
// CLR. Every window is hidden and sits at (-32000, -32000), so nothing is shown, nothing is under
// the real pointer and no input is synthesized. Every window procedure logs what it receives and
// passes it to the fixture's DefWindowProcW. The browser host registers windows with the recorded
// geometry and the same procedure.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

const uint Popup = 0x80000000, Child = 0x40000000, Disabled = 0x08000000, Overlapped = 0x00cf0000;
const int Off = -32000;
var log = new List<object>();
var operations = new List<object>();
var windows = new Dictionary<string, nint>();
var initial = new Dictionary<string, object>();
WindowProcedure procedure = Procedure;
// The system cursors, by IDC_* ordinal. Handles differ between sessions, so the recording names
// each handle by the first ordinal that loads it.
var cursorIds = new[] { 32512, 32513, 32514, 32515, 32516, 32640, 32641, 32642, 32643, 32644, 32645, 32646, 32648,
    32649, 32650, 32651, 32671, 32672 };
var cursorNames = new Dictionary<nint, string>();
foreach (int id in cursorIds)
{
    nint handle = MouseInput.SystemCursor(id);
    if (handle != 0) cursorNames.TryAdd(handle, "idc-" + id);
}
unsafe
{
    // Top: no class cursor. Child: the I-beam and CS_DBLCLKS, as an edit control's class has.
    Register("Stage440Top", 0, 0);
    Register("Stage440Child", 0x0008, MouseInput.SystemCursor(32513));
}
windows["A"] = Open("Stage440Top", 0, Popup, Off, Off, 200, 150, 0, 0);
windows["C"] = Open("Stage440Child", 0, Child, 20, 30, 100, 50, windows["A"], 7);
windows["D"] = Open("Stage440Child", 0, Child | Disabled, 130, 10, 50, 40, windows["A"], 8);
windows["F"] = Open("Stage440Top", 0, Overlapped, Off, Off, 300, 200, 0, 0);
foreach (string name in new[] { "A", "C", "D", "F" })
{
    MouseInput.SetMouseError(0);
    initial[name] = new { outer = Rect(name, false), client = Rect(name, true),
        style = GetWindowLongW(windows[name], -16), extendedStyle = GetWindowLongW(windows[name], -20) };
}
while (MessagePump.PeekCurrent(0, 0, 0, 1) != 0) { }
log.Clear();
try
{
    // Coordinate translation.
    foreach (string target in new[] { "A", "C", "F", "invalid", "zero" })
    {
        Point("to-screen", target, null, 5, 7);
        Point("to-client", target, null, Off + 25, Off + 40);
    }
    Point("map", "C", "A", 5, 7);
    Point("map", "A", "C", 5, 7);
    Point("map", "C", "zero", 5, 7);
    Point("map", "zero", "F", Off + 50, Off + 60);
    Point("map", "C", "invalid", 5, 7);
    Point("map", "F", "C", 0, 0);

    // Capture.
    Capture("query", null);
    Capture("set", "A");
    Capture("query", null);
    Capture("set", "C");
    Capture("set", "C");
    Capture("query", null);
    Capture("release", null);
    Capture("query", null);
    Capture("release", null);
    Capture("set", "D");
    Capture("set", "invalid");
    Capture("query", null);
    Capture("set", "zero");
    Capture("query", null);
    Capture("release", null);

    // TrackMouseEvent. The pointer is never over these windows, so a leave request posts
    // WM_MOUSELEAVE at once. The queue is drained right after each call, before any hover time.
    Track(16, 0x40000000, "zero", 0);
    Track(16, 0x2, "A", 0);
    Track(16, 0x40000000, "zero", 0);
    Track(16, 0x1, "A", 0xffffffff);
    Track(16, 0x40000000, "zero", 0);
    Track(16, 0x3, "C", 100);
    Track(16, 0x40000000, "zero", 0);
    Track(16, 0x80000001, "C", 0);
    Track(16, 0x40000000, "zero", 0);
    Track(16, 0x12, "F", 0);
    Track(16, 0x40000000, "zero", 0);
    Track(12, 0x2, "A", 0);
    Track(16, 0x2, "invalid", 0);
    Track(16, 0x2, "zero", 0);
    Track(16, 0x0, "A", 0);
    Track(16, 0x40000000, "zero", 0);

    // Cursors.
    foreach (int id in cursorIds.Concat(new[] { 0, 1, 32517, 12345 })) LoadCursor(id);
    MouseInput.ChangeCursor(MouseInput.SystemCursor(32512));
    Cursor("set", 32514);
    Cursor("query", 0);
    Cursor("set", 32513);
    Cursor("set", 0);
    Cursor("query", 0);
    Cursor("set-raw", 0x1234);
    Cursor("query", 0);
    Cursor("set", 32512);

    // Mouse metrics and parameters, as configured on the recording machine.
    foreach (int index in new[] { 13, 14, 19, 23, 36, 37, 43, 68, 69, 75, 91 })
        operations.Add(new { kind = "metric", index, expected = MouseInput.Metric(index) });
    operations.Add(new { kind = "double-click-time", expected = MouseInput.DoubleClickTime() });
    foreach (uint action in new uint[] { 0x62, 0x64, 0x66, 0x68, 0x6c, 0x201c })
        operations.Add(new { kind = "parameter", action, expected = MouseInput.MouseParameter(action) });

    // DefWindowProcW: hit testing at screen points.
    var client = (int[])initial["F"].GetType().GetProperty("client")!.GetValue(initial["F"])!;
    foreach (var (target, x, y) in new[] { ("A", Off + 1, Off + 1), ("A", Off + 199, Off + 149), ("A", Off + 200, Off + 10),
        ("A", Off - 1, Off), ("C", Off + 25, Off + 35), ("C", Off + 19, Off + 35), ("D", Off + 140, Off + 20),
        ("F", client[0] + 10, client[1] + 10), ("F", client[2] - 1, client[3] - 1), ("F", Off + 400, Off + 10) })
        Default(target, 0x0084, 0, Pack(x, y));

    // WM_SETCURSOR for each hit-test code, with the current cursor reset to the wait cursor first.
    foreach (string target in new[] { "C", "A" })
        foreach (int hit in new[] { 1, 0, 2, 3, 8, 9, 20, 10, 11, 12, 13, 14, 15, 16, 17, 18, 5, 6, 7 })
            SetCursorMessage(target, hit, 0x0200);
    SetCursorMessage("C", -2, 0x0200);
    SetCursorMessage("C", 1, 0x0201);
    SetCursorMessage("D", 1, 0x0200);

    // The mouse messages DefWindowProcW forwards to the parent or turns into other messages.
    foreach (string target in new[] { "C", "A" })
    {
        Default(target, 0x020a, (nuint)(120 << 16), Pack(Off + 25, Off + 35));
        Default(target, 0x020e, unchecked((nuint)(-120 << 16)), Pack(Off + 25, Off + 35));
        Default(target, 0x0205, 0, Pack(5, 6));
        Default(target, 0x007b, (nuint)windows[target], Pack(Off + 25, Off + 35));
        Default(target, 0x007b, (nuint)windows[target], -1);
        Default(target, 0x0021, (nuint)windows["A"], Pack(1, 0x0201));
        Default(target, 0x0021, (nuint)windows["A"], Pack(2, 0x0201));
        foreach (uint message in new uint[] { 0x0200, 0x0201, 0x0202, 0x0203, 0x0204, 0x0206, 0x0207, 0x0208, 0x0209,
            0x02a1, 0x02a3, 0x0215 })
            Default(target, message, 1, Pack(5, 6));
    }

    File.WriteAllText(args[0], JsonSerializer.Serialize(new { assembly = typeof(MouseInput).Assembly.Location,
        clr = Environment.Version.ToString(), initial, operations }));
}
finally
{
    MouseInput.Release();
    foreach (string name in new[] { "C", "D", "A", "F" }) DestroyWindow(windows[name]);
}

nint Handle(string? target) => target switch { null or "zero" => 0, "invalid" => -99, _ => windows[target] };
string Name(nint hwnd) => hwnd == 0 ? "zero" : windows.FirstOrDefault(entry => entry.Value == hwnd).Key ?? "unknown:" + hwnd;
string CursorName(nint handle) => handle == 0 ? "none" : cursorNames.TryGetValue(handle, out string? name) ? name : "other";
static int Pack(int low, int high) => (low & 0xffff) | (high << 16);
object[] TakeLog()
{
    var entries = log.ToArray();
    log.Clear();
    return entries;
}

int[] Rect(string name, bool client)
{
    unsafe
    {
        int* rect = stackalloc int[4];
        if ((client ? GetClientRect(windows[name], rect) : GetWindowRect(windows[name], rect)) == 0)
            throw new InvalidOperationException("Could not read the geometry of " + name);
        if (!client) return new[] { rect[0], rect[1], rect[2], rect[3] };
        // GetClientRect is client-relative; record the client rectangle in screen coordinates.
        MouseInput.ToScreen(windows[name], 0, 0);
        return new[] { MouseInput.PointX(), MouseInput.PointY(), MouseInput.PointX() + rect[2], MouseInput.PointY() + rect[3] };
    }
}

// The messages a call left in the queue, removed.
object[] Drain()
{
    var posted = new List<object>();
    while (MessagePump.PeekCurrent(0, 0, 0, 1) != 0)
        posted.Add(new { window = Name(MessagePump.CurrentWindow()), msg = MessagePump.CurrentMessage(),
            wParam = (int)MessagePump.CurrentWParam(), lParam = (int)MessagePump.CurrentLParam() });
    return posted.ToArray();
}

void Point(string kind, string target, string? other, int x, int y)
{
    MouseInput.SetMouseError(789);
    int result = kind switch
    {
        "to-screen" => MouseInput.ToScreen(Handle(target), x, y),
        "to-client" => MouseInput.ToClient(Handle(target), x, y),
        _ => MouseInput.MapPoint(Handle(target), Handle(other), x, y)
    };
    operations.Add(new { kind, target, other, x, y,
        expected = new { result, error = MouseInput.MouseError(), x = MouseInput.PointX(), y = MouseInput.PointY() } });
}

void Capture(string kind, string? target)
{
    MouseInput.SetMouseError(789);
    string result = kind switch
    {
        "set" => Name(MouseInput.Capture(Handle(target))),
        "release" => MouseInput.Release().ToString(),
        _ => Name(MouseInput.Captured())
    };
    operations.Add(new { kind = "capture-" + kind, target, expected = new { result, error = MouseInput.MouseError(),
        log = TakeLog(), posted = Drain() } });
}

void Track(uint size, uint flags, string target, uint hoverTime)
{
    MouseInput.SetMouseError(789);
    int result = MouseInput.Track(size, flags, Handle(target), hoverTime);
    operations.Add(new { kind = "track", size, flags, target, hoverTime, expected = new { result,
        error = MouseInput.MouseError(), size = MouseInput.TrackedSize(), flags = MouseInput.TrackedFlags(),
        window = Name(MouseInput.TrackedWindow()), hover = MouseInput.TrackedHover(), log = TakeLog(), posted = Drain() } });
}

void LoadCursor(int id)
{
    MouseInput.SetMouseError(789);
    nint handle = MouseInput.SystemCursor(id);
    operations.Add(new { kind = "load-cursor", id, expected = new { cursor = CursorName(handle),
        error = MouseInput.MouseError(), repeat = MouseInput.SystemCursor(id) == handle } });
}

void Cursor(string kind, int value)
{
    MouseInput.SetMouseError(789);
    string result = kind switch
    {
        "set" => CursorName(MouseInput.ChangeCursor(value == 0 ? 0 : MouseInput.SystemCursor(value))),
        "set-raw" => CursorName(MouseInput.ChangeCursor(value)),
        _ => CursorName(MouseInput.CurrentCursor())
    };
    operations.Add(new { kind = "cursor-" + kind, value, expected = new { result, error = MouseInput.MouseError() } });
}

void SetCursorMessage(string target, int hit, int message)
{
    MouseInput.ChangeCursor(MouseInput.SystemCursor(32514));
    Default(target, 0x0020, (nuint)windows[target], Pack(hit, message), true);
}

void Default(string target, uint msg, nuint wParam, nint lParam, bool cursor = false)
{
    MouseInput.SetMouseError(789);
    nint result = MouseInput.DefaultProcedure(windows[target], msg, wParam, lParam);
    operations.Add(new { kind = "default", target, msg, wParam = Word(msg, wParam), lParam = (int)lParam, expected = new {
        result = (int)result, error = MouseInput.MouseError(), log = TakeLog(), posted = Drain(),
        cursor = cursor ? CursorName(MouseInput.CurrentCursor()) : null } });
}

// wParam as recorded: a window name for the messages whose wParam is an HWND.
object Word(uint msg, nuint wParam) => msg is 0x0020 or 0x0021 or 0x007b ? Name((nint)wParam) : (int)wParam;

// Logs the message, naming HWND words, then defers to DefWindowProcW.
nint Procedure(nint hwnd, uint msg, nuint wParam, nint lParam)
{
    string self = Name(hwnd);
    object detail = msg switch
    {
        0x0020 or 0x0021 or 0x007b => new object[] { Name((nint)wParam), (int)lParam },
        0x0215 => new object[] { (int)wParam, Name(lParam) },
        _ => new object[] { (int)wParam, (int)lParam }
    };
    log.Add(new { window = self, msg, detail });
    return MouseInput.DefaultProcedure(hwnd, msg, wParam, lParam);
}

unsafe void Register(string className, uint style, nint cursor)
{
    fixed (char* name = className)
    {
        var type = new WindowClass { style = style, procedure = Marshal.GetFunctionPointerForDelegate(procedure),
            instance = GetModuleHandleW(0), cursor = cursor, name = name };
        if (RegisterClassW(&type) == 0) throw new InvalidOperationException("RegisterClassW failed.");
    }
}

nint Open(string className, uint extended, uint style, int x, int y, int width, int height, nint parent, int id)
{
    unsafe
    {
        fixed (char* name = className)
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

static partial class Program
{
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern unsafe ushort RegisterClassW(WindowClass* type);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern unsafe nint CreateWindowExW(uint extended, char* type, char* title, uint style, int x, int y,
        int width, int height, nint parent, nint menu, nint module, nint param);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern int DestroyWindow(nint hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern unsafe int GetWindowRect(nint hwnd, int* rect);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern unsafe int GetClientRect(nint hwnd, int* rect);
    [DllImport("KERNEL32.dll", ExactSpelling = true)]
    static extern nint GetModuleHandleW(nint name);
}
