using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 372 oracle: window and thread timers through the fixture against real user32 on the x86
// CLR. Periods are 100 ms and sleeps 250 ms. Every retrieval is decided by order and coalescing,
// and the operations between two sleeps have a full period of headroom before a re-armed timer is
// ready again, so a slow browser replay doesn't change the result.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

const uint App = 0x8000, Timer = 0x0113;
var log = new List<object>();
var operations = new List<object>();
var windows = new Dictionary<string, nint>();
nint threadTimer = 0;
WindowProcedure procedure = Procedure;
unsafe
{
    fixed (char* name = "StandardWasmStage372")
    {
        var type = new WindowClass { procedure = Marshal.GetFunctionPointerForDelegate(procedure), instance = GetModuleHandleW(0), name = name };
        if (RegisterClassW(&type) == 0) throw new InvalidOperationException("RegisterClassW failed.");
        foreach (string window in new[] { "A", "B" })
            windows[window] = CreateWindowExW(0, name, null, 0x80000000, 0, 0, 0, 0, 0, 0, 0, 0);
    }
}
while (MessagePump.PeekCurrent(0, 0, 0, 1) != 0) { }
try
{
    Set("A", 5, 100);
    Set("A", 6, 100);
    Set("zero", 0, 100);
    Set("invalid", 1, 100);
    Set("B", 0, 100);
    Kill("B", 0);
    Peek("zero", 0, 0, 1);
    Sleep(250);
    Post("A", App + 1, 1);
    for (int i = 0; i < 5; i++) Peek("zero", 0, 0, 1);
    Sleep(250);
    Peek("B", 0, 0, 1);
    Peek("zero", App, App + 10, 1);
    Peek("thread", 0, 0, 1);
    Peek("zero", Timer, Timer, 0);
    Peek("zero", Timer, Timer, 0);
    Peek("zero", 0, 0, 0x00080001);
    Peek("zero", 0, 0, 0x00100001);
    Peek("A", 0, 0, 1);
    Dispatch();
    Peek("zero", 0, 0, 1);
    Kill("A", 5);
    Kill("A", 5);
    Kill("thread", 0);
    Kill("invalid", 5);
    Sleep(250);
    Peek("zero", 0, 0, 1);
    Peek("zero", 0, 0, 1);
    Set("A", 6, 100000);
    Sleep(250);
    Peek("zero", 0, 0, 1);
    Set("A", 7, 100);
    Get();
    Dispatch();
    Get();
    Kill("A", 7);
    Kill("A", 6);
    Peek("zero", 0, 0, 1);
    Log();
    File.WriteAllText(args[0], JsonSerializer.Serialize(new { assembly = typeof(WindowTimers).Assembly.Location,
        clr = Environment.Version.ToString(), operations }));
}
finally
{
    foreach (nint hwnd in windows.Values) DestroyWindow(hwnd);
}

nint Handle(string target) => target switch
{
    "zero" => 0, "thread" => threadTimer == 0 ? -1 : 0, "invalid" => -99, _ => windows[target]
};
string Name(nint hwnd) => hwnd == 0 ? "zero" : windows.FirstOrDefault(entry => entry.Value == hwnd).Key ?? "unknown";
// A thread timer's ID is chosen by the system; it is compared by identity, not value.
object Id(nuint id) => threadTimer != 0 && (nint)id == threadTimer ? "thread-timer" : (object)(uint)id;
object Current() => new { target = Name(MessagePump.CurrentWindow()), msg = MessagePump.CurrentMessage(),
    wParam = MessagePump.CurrentMessage() == Timer ? Id(MessagePump.CurrentWParam()) : (uint)MessagePump.CurrentWParam(),
    lParam = (int)MessagePump.CurrentLParam() };

void Set(string target, uint id, uint elapse)
{
    Guest.SetSavedError(789);
    nuint result = WindowTimers.Set(Handle(target), id, elapse);
    int error = Guest.SavedError();
    if (target == "zero") threadTimer = (nint)result;
    operations.Add(new { kind = "set", target, id, elapse, expected = new { result = target == "zero" ? (result == 0 ? (object)0 : "thread-timer") : (uint)result, error } });
}

void Kill(string target, uint id)
{
    Guest.SetSavedError(789);
    nint hwnd = target == "thread" ? 0 : Handle(target);
    nuint timer = target == "thread" ? (nuint)threadTimer : id;
    int result = WindowTimers.Kill(hwnd, timer);
    operations.Add(new { kind = "kill", target, id, expected = new { result, error = Guest.SavedError() } });
}

void Sleep(int milliseconds)
{
    Thread.Sleep(milliseconds);
    operations.Add(new { kind = "sleep", milliseconds });
}

void Post(string target, uint msg, uint wParam) =>
    operations.Add(new { kind = "post", target, msg, wParam, expected = new { result = WindowPoster.PostWindow(Handle(target), msg, wParam, 0, 1) } });

void Peek(string filter, uint minimum, uint maximum, uint flags)
{
    MessagePump.SetCurrent(-1, 0xffff, 0xffff, -1);
    int result = MessagePump.PeekCurrent(filter == "thread" ? -1 : Handle(filter), minimum, maximum, flags);
    operations.Add(new { kind = "peek", filter, minimum, maximum, flags, expected = new { result, message = Current() } });
}

void Get()
{
    MessagePump.SetCurrent(-1, 0xffff, 0xffff, -1);
    int result = MessagePump.Get(0, 0, 0);
    operations.Add(new { kind = "get", expected = new { result, message = Current() } });
}

void Dispatch() => operations.Add(new { kind = "dispatch", expected = new { result = (int)MessagePump.Dispatch() } });

void Log()
{
    operations.Add(new { kind = "log", expected = log.ToArray() });
    log.Clear();
}

nint Procedure(nint hwnd, uint msg, nuint wParam, nint lParam)
{
    if (msg == Timer || msg >= App)
    {
        log.Add(new { window = Name(hwnd), msg, wParam = (uint)wParam, lParam = (int)lParam });
        return msg == Timer ? 3 : 0;
    }
    return DefWindowProcW(hwnd, msg, wParam, lParam);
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
    [DllImport("KERNEL32.dll", ExactSpelling = true)]
    static extern nint GetModuleHandleW(nint name);
}
