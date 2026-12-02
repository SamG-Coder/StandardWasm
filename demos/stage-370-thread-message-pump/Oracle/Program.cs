using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 370 oracle: the fixture's message-pump entries against real user32 on the x86 CLR.
// Two hidden popups of one registered class run the scripted window procedure below. The
// browser host registers windows with the same script, so the operations, their results and
// the procedure log are compared one to one.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

const uint App = 0x8000, KeyDown = 0x100, KeyUp = 0x101, SysKeyDown = 0x104;
var log = new List<object>();
var operations = new List<object>();
var windows = new Dictionary<string, nint>();
WindowProcedure procedure = Procedure;
nint instance = GetModuleHandleW(0);
unsafe
{
    fixed (char* name = "StandardWasmStage370")
    {
    var type = new WindowClass { procedure = Marshal.GetFunctionPointerForDelegate(procedure), instance = instance, name = name };
    if (RegisterClassW(&type) == 0) throw new InvalidOperationException("RegisterClassW failed.");
    windows["A"] = Open(name);
    windows["B"] = Open(name);
    }
}
Drain();
try
{
    // Posted, thread and key messages retrieved in order, translated and dispatched.
    Post("A", App + 1, 5, 50);
    PostThread(App + 1, 6);
    Post("B", App + 2, 10, 0);
    Post("A", KeyDown, 0x41, 0x001e0001);
    Post("A", App + 3, 9, 0);
    for (int i = 0; i < 7; i++)
    {
        Get("zero", 0, 0);
        Translate();
        Dispatch();
    }
    Peek("zero", 0, 0, 1);
    Log();

    // TranslateMessage on each key class. The characters it posts are drained in order.
    Translate("A", KeyUp, 0x41, unchecked((int)0xc01e0001));
    Translate("A", KeyDown, 0x70, 0x003b0001);
    Translate("A", SysKeyDown, 0x41, 0x201e0001);
    Translate("A", KeyDown, 0x0d, 0x001c0001);
    Translate("A", KeyDown, 0x37, 0x00080001);
    Translate("A", KeyDown, 0x20, 0x00390001);
    Translate("A", KeyDown, 0x08, 0x000e0001);
    Translate("A", KeyDown, 0x1b, 0x00010001);
    Translate("A", KeyDown, 0x09, 0x000f0001);
    Translate("A", App + 1, 0x41, 0);
    Translate("zero", KeyDown, 0x5a, 0x002c0001);
    for (int i = 0; i < 12; i++) Peek("zero", 0, 0, 1);

    // Synchronous sends, nested sends and invalid targets.
    Send("A", App + 1, 20, 0, false);
    Send("B", App + 2, 30, 0, false);
    Send("A", App + 6, 3, 4, true);
    Send("invalid", App + 1, 1, 0, false);
    Send("zero", App + 1, 1, 0, false);
    Dispatch("invalid", App + 1, 1, 0);
    Dispatch("zero", App + 1, 1, 0);
    Log();

    // A nested loop in a window procedure dispatches the message queued behind it.
    Post("A", App + 1, 1, 0);
    Post("B", App + 5, 0, 0);
    Post("A", App + 1, 2, 0);
    for (int i = 0; i < 2; i++)
    {
        Get("zero", 0, 0);
        Dispatch();
    }
    Peek("zero", 0, 0, 1);
    Log();

    // HWND, thread and range filters.
    Post("A", App + 1, 1, 0);
    Post("B", App + 1, 2, 0);
    PostThread(App + 1, 3);
    Get("B", 0, 0);
    Get("thread", 0, 0);
    Get("zero", App + 1, App + 1);
    Get("invalid", 0, 0);

    // WM_QUIT from PostQuitMessage: its priority after posts and how the filters treat it.
    Post("A", App + 1, 4, 0);
    Quit(3);
    Peek("zero", 0, 0, 0);
    Peek("B", 0, 0, 0);
    Peek("zero", App + 7, App + 7, 0);
    Peek("zero", 0, 0, 0x00200001);
    Peek("zero", 0, 0, 1);
    Peek("B", 0, 0, 0);
    Peek("thread", 0, 0, 0);
    Peek("zero", App + 7, App + 7, 0);
    Peek("zero", 0, 0, 0x00200001);
    Peek("zero", 0, 0, 1);
    Peek("zero", 0, 0, 1);
    Quit(5);
    Quit(6);
    Get("zero", 0, 0);
    Peek("zero", 0, 0, 1);

    // The managed GetMessage loop runs until a window procedure quits. Posts queued behind the
    // quit request are still dispatched first.
    Post("A", App + 1, 1, 0);
    Post("A", KeyDown, 0x42, 0x00300001);
    Post("B", App + 3, 2, 0);
    Post("A", App + 4, 42, 0);
    Post("B", App + 1, 99, 0);
    Pump();
    Peek("zero", 0, 0, 1);
    Log();

    // GetMessage waits until another source posts.
    Wait("A", App + 1, 77);
    Dispatch();
    Log();

    // SetActiveWindow through the typed table: the previous active window, or an invalid handle.
    Activate("A");
    Activate("B");
    Activate("B");
    Activate("invalid");

    File.WriteAllText(args[0], JsonSerializer.Serialize(new { assembly = typeof(MessagePump).Assembly.Location,
        clr = Environment.Version.ToString(), operations }));
}
finally
{
    foreach (nint hwnd in windows.Values) DestroyWindow(hwnd);
}

nint Handle(string target) => target switch { "zero" => 0, "thread" => -1, "invalid" => -99, _ => windows[target] };
string Name(nint hwnd) => hwnd == 0 ? "zero" : windows.FirstOrDefault(entry => entry.Value == hwnd).Key ?? "unknown";
object Current() => new { target = Name(MessagePump.CurrentWindow()), msg = MessagePump.CurrentMessage(),
    wParam = (uint)MessagePump.CurrentWParam(), lParam = (int)MessagePump.CurrentLParam() };

void Post(string target, uint msg, uint wParam, int lParam) =>
    operations.Add(new { kind = "post", target, msg, wParam, lParam,
        expected = new { result = WindowPoster.PostWindow(Handle(target), msg, wParam, lParam, 1) } });
void PostThread(uint msg, uint wParam) =>
    operations.Add(new { kind = "post-thread", msg, wParam, expected = new { result = Guest.Post(Guest.ThreadId(), msg, wParam, -100, 1) } });
void Quit(int code)
{
    MessagePump.Quit(code);
    operations.Add(new { kind = "quit", code });
}

void Get(string filter, uint minimum, uint maximum)
{
    Guest.SetSavedError(789);
    MessagePump.SetCurrent(-1, 0xffff, 0xffff, -1);
    int result = MessagePump.Get(Handle(filter), minimum, maximum);
    operations.Add(new { kind = "get", filter, minimum, maximum,
        expected = new { result, error = Guest.SavedError(), message = Current() } });
}

void Peek(string filter, uint minimum, uint maximum, uint flags)
{
    MessagePump.SetCurrent(-1, 0xffff, 0xffff, -1);
    int result = MessagePump.PeekCurrent(Handle(filter), minimum, maximum, flags);
    operations.Add(new { kind = "peek", filter, minimum, maximum, flags, expected = new { result, message = Current() } });
}

void Translate(string? target = null, uint msg = 0, uint wParam = 0, int lParam = 0)
{
    if (target != null) MessagePump.SetCurrent(Handle(target), msg, wParam, lParam);
    operations.Add(new { kind = "translate", target, msg, wParam, lParam, expected = new { result = MessagePump.Translate() } });
}

void Dispatch(string? target = null, uint msg = 0, uint wParam = 0, int lParam = 0)
{
    if (target != null) MessagePump.SetCurrent(Handle(target), msg, wParam, lParam);
    MessagePump.SetSystemError(789);
    int result = (int)MessagePump.Dispatch();
    operations.Add(new { kind = "dispatch", target, msg, wParam, lParam, expected = new { result, error = MessagePump.SystemError() } });
}

void Send(string target, uint msg, uint wParam, int lParam, bool words)
{
    Guest.SetSavedError(789);
    MessagePump.SetSystemError(789);
    int result = (int)(words ? MessagePump.SendWords(Handle(target), msg, wParam, lParam) : MessagePump.Send(Handle(target), msg, wParam, lParam));
    operations.Add(new { kind = "send", target, msg, wParam, lParam, words,
        expected = new { result, error = words ? MessagePump.SystemError() : Guest.SavedError() } });
}

void Activate(string target)
{
    MessagePump.SetSystemError(789);
    string previous = Name(MessagePump.Activate(Handle(target)));
    operations.Add(new { kind = "activate", target, expected = new { previous, error = MessagePump.SystemError() } });
}

void Pump()
{
    int result = MessagePump.Pump();
    operations.Add(new { kind = "pump", expected = new { result, message = Current() } });
}

void Wait(string target, uint msg, uint wParam)
{
    // A second thread posts after GetMessage has started waiting on an empty queue.
    nint hwnd = Handle(target);
    var poster = new Thread(() =>
    {
        Thread.Sleep(30);
        if (PostMessageW(hwnd, msg, wParam, 0) == 0) throw new InvalidOperationException("PostMessageW failed.");
    });
    poster.Start();
    MessagePump.SetCurrent(-1, 0xffff, 0xffff, -1);
    int result = MessagePump.Get(0, 0, 0);
    poster.Join();
    operations.Add(new { kind = "wait", target, msg, wParam, expected = new { result, message = Current() } });
}

void Log()
{
    operations.Add(new { kind = "log", expected = log.ToArray() });
    log.Clear();
}

// Removes what window creation queued before the operations start.
void Drain()
{
    while (MessagePump.PeekCurrent(0, 0, 0, 1) != 0) { }
}

nint Procedure(nint hwnd, uint msg, nuint wParam, nint lParam)
{
    string self = Name(hwnd), other = self == "A" ? "B" : "A";
    bool key = msg >= KeyDown && msg <= 0x106;
    if (key || msg >= App) log.Add(new { window = self, msg, wParam = (uint)wParam, lParam = (int)lParam });
    switch (msg)
    {
        case App + 1: return (nint)(wParam * 2 + 1);
        case App + 2: return MessagePump.Send(windows[other], App + 1, wParam + 1, 0) + 100;
        case App + 3:
            WindowPoster.PostWindow(hwnd, App + 1, wParam, 0, 1);
            return 7;
        case App + 4:
            MessagePump.Quit((int)wParam);
            return 0;
        case App + 5: return MessagePump.PeekDispatch();
        case App + 6: return MessagePump.SendWords(hwnd, App + 1, wParam, lParam);
    }
    return key ? 0 : DefWindowProcW(hwnd, msg, wParam, lParam);
}

static unsafe nint Open(char* name)
{
    nint hwnd = CreateWindowExW(0, name, null, 0x80000000, 0, 0, 0, 0, 0, 0, 0, 0);
    if (hwnd == 0) throw new InvalidOperationException("Could not open the test window.");
    return hwnd;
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
    static extern nint DefWindowProcW(nint hwnd, uint msg, nuint wParam, nint lParam);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern int PostMessageW(nint hwnd, uint msg, nuint wParam, nint lParam);
    [DllImport("KERNEL32.dll", ExactSpelling = true)]
    static extern nint GetModuleHandleW(nint name);
}
