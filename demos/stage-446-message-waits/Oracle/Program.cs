using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 446 oracle: WaitMessage, MsgWaitForMultipleObjectsEx and GetQueueStatus through the fixture
// against real user32 on the x86 CLR, with two hidden popups that are never shown. Every wait is
// bounded: it either has input that is already new, a finite timeout, or a 100 ms timer that wakes
// it. "waited" records whether a call blocked for at least 50 ms, which separates an immediate
// return from one that waited for its timer or timeout.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

const uint App = 0x8000, AllInput = 0x4ff, PostMessage = 0x8, Timer = 0x10, AllPost = 0x100;
const uint InputAvailable = 4, WaitAll = 1, Alertable = 2, NoRemove = 0, Remove = 1;
var operations = new List<object>();
var windows = new Dictionary<string, nint>();
var events = new Dictionary<string, nint>();
WindowProcedure procedure = Procedure;
unsafe
{
    fixed (char* name = "StandardWasmStage446")
    {
        var type = new WindowClass { procedure = Marshal.GetFunctionPointerForDelegate(procedure), instance = GetModuleHandleW(0), name = name };
        if (RegisterClassW(&type) == 0) throw new InvalidOperationException("RegisterClassW failed.");
        foreach (string window in new[] { "A", "B" })
            windows[window] = CreateWindowExW(0, name, null, 0x80000000, 0, 0, 0, 0, 0, 0, 0, 0);
    }
}
try
{
    Drain();
    MessageWaits.QueueStatus(AllInput);
    // Nothing queued.
    Status(AllInput);
    WaitInput(0, 0, AllInput, 0);
    // A post is new until a call checks the queue. GetQueueStatus reports change bits (high word)
    // and clears them; the wake bits (low word) stay while the message is queued.
    Post("A", App + 1);
    Status(AllInput);
    Status(AllInput);
    WaitInput(0, 0, AllInput, 0);
    WaitInput(0, 0, AllInput, InputAvailable);
    // A masked check.
    Post("A", App + 2);
    Status(Timer);
    WaitInput(0, 0, Timer, 0);
    WaitInput(0, 0, PostMessage, 0);
    WaitInput(0, 0, AllInput, 0);
    // PeekMessage checks the queue, whether or not it returns the message.
    Post("A", App + 3);
    Peek("zero", 0, 0, NoRemove);
    WaitInput(0, 0, AllInput, 0);
    Post("A", App + 4);
    Peek("zero", App + 0x100, App + 0x200, NoRemove);
    WaitInput(0, 0, AllInput, 0);
    Post("A", App + 5);
    Peek("B", 0, 0, NoRemove);
    WaitInput(0, 0, AllInput, 0);
    Post("A", App + 6);
    Peek("zero", 0, 0, NoRemove | 0x00800000);
    WaitInput(0, 0, AllInput, 0);
    WaitInput(0, 0, AllInput, InputAvailable);
    ThreadPost(App + 7);
    Status(AllInput);
    Drain();
    Status(AllInput);
    WaitInput(0, 0, AllInput, InputAvailable);
    // Timers become new when they come due.
    SetTimer("A", 1, 100);
    Status(AllInput);
    WaitInput(0, 0, AllInput, 0);
    WaitInput(0, 1000, AllInput, 0);
    WaitInput(0, 0, AllInput, 0);
    WaitInput(0, 0, AllInput, InputAvailable);
    Status(AllInput);
    // A PM_QS_HOTKEY filter admits the posted group, timers included.
    Peek("zero", 0, 0, NoRemove | 0x00800000);
    Peek("zero", 0, 0, Remove);
    WaitInput(0, 1000, Timer, 0);
    Peek("zero", 0, 0, Remove);
    WaitInput(0, 300, PostMessage, 0);
    WaitInput(0, 0, Timer, InputAvailable);
    KillTimer("A", 1);
    Drain();
    // WaitMessage returns at once for new input, and otherwise waits for the next new input, here
    // a timer.
    Post("A", App + 8);
    WaitForMessage();
    SetTimer("A", 2, 100);
    WaitForMessage();
    KillTimer("A", 2);
    Drain();
    // WinForms' idle wait: PeekMessage(PM_NOREMOVE) sees the post, so WaitMessage waits for the timer.
    Post("A", App + 11);
    Peek("zero", 0, 0, NoRemove);
    SetTimer("A", 3, 100);
    WaitForMessage();
    KillTimer("A", 3);
    Drain();
    // QS_ALLPOSTMESSAGE.
    Post("A", App + 12);
    WaitInput(0, 0, AllPost, 0);
    Peek("zero", App + 0x100, App + 0x200, NoRemove);
    WaitInput(0, 0, AllPost, 0);
    WaitInput(0, 0, PostMessage, 0);
    WaitInput(0, 0, AllPost, InputAvailable);
    Status(AllPost);
    Status(AllInput);
    Drain();
    WaitInput(0, 150, AllInput, 0);
    WaitInput(0, 0, AllInput, Alertable);
    // Kernel event handles.
    CreateEvent("auto", 0, 0);
    CreateEvent("manual", 1, 1);
    WaitInput(1, 0, AllInput, 0, "manual");
    WaitInput(1, 0, AllInput, 0, "auto");
    Post("A", App + 9);
    WaitInput(1, 0, AllInput, 0, "auto");
    WaitInput(2, 0, AllInput, InputAvailable, "auto", "manual");
    WaitInput(2, 0, AllInput, InputAvailable, "manual", "auto");
    WaitInput(1, 0, AllInput, InputAvailable, "auto");
    Signal("auto");
    WaitInput(1, 0, AllInput, InputAvailable, "auto");
    WaitInput(1, 0, AllInput, InputAvailable, "auto");
    WaitInput(2, 0, AllInput, WaitAll | InputAvailable, "auto", "manual");
    Signal("auto");
    WaitInput(2, 0, AllInput, WaitAll, "auto", "manual");
    WaitInput(2, 0, AllInput, WaitAll | InputAvailable, "auto", "manual");
    Signal("auto");
    WaitInput(2, 0, AllInput, WaitAll | InputAvailable, "auto", "manual");
    WaitInput(1, 0, AllInput, 0, "invalid");
    WaitInput(64, 0, AllInput, 0, "manual", "manual");
    // Without new input: handle validation, and MWMO_WAITALL with every handle signaled.
    Drain();
    WaitInput(1, 0, AllInput, 0, "invalid");
    WaitInput(64, 0, AllInput, 0, "manual", "manual");
    Signal("auto");
    WaitInput(2, 0, AllInput, WaitAll, "auto", "manual");
    WaitInput(1, 0, AllInput, 0, "auto");
    Signal("auto");
    WaitInput(2, 0, AllInput, WaitAll | InputAvailable, "auto", "manual");
    Post("A", App + 10);
    WaitInput(2, 0, AllInput, WaitAll, "auto", "manual");
    WaitInput(1, 0, AllInput, 0, "auto");
    WaitInput(0, 0, 0x8000, 0);
    WaitInput(0, 0, AllInput, 0x10);
    WaitInput(1, 0, 0, 0, "manual");
    Close("auto");
    Close("manual");
    Drain();
    Status(AllInput);
    File.WriteAllText(args[0], JsonSerializer.Serialize(new { assembly = typeof(MessageWaits).Assembly.Location,
        clr = Environment.Version.ToString(), operations }));
}
finally
{
    foreach (nint hwnd in windows.Values) DestroyWindow(hwnd);
    foreach (nint handle in events.Values) MessageWaits.CloseWaitEvent(handle);
}

nint Handle(string target) => target == "zero" ? 0 : windows[target];
nint EventHandle(string name) => name == "invalid" ? 0x7fff0000 : events[name];
string Name(nint hwnd) => hwnd == 0 ? "zero" : windows.FirstOrDefault(entry => entry.Value == hwnd).Key ?? "unknown";

void Drain()
{
    while (MessagePump.PeekCurrent(0, 0, 0, Remove) != 0) { }
    operations.Add(new { kind = "drain" });
}

void Post(string target, uint msg) =>
    operations.Add(new { kind = "post", target, msg, expected = new { result = WindowPoster.PostWindow(Handle(target), msg, 0, 0, 1) } });

void ThreadPost(uint msg) =>
    operations.Add(new { kind = "thread-post", msg, expected = new { result = Guest.Post(Guest.ThreadId(), msg, 0, 0, 1) } });

void Peek(string filter, uint minimum, uint maximum, uint flags)
{
    MessagePump.SetCurrent(-1, 0xffff, 0xffff, -1);
    int result = MessagePump.PeekCurrent(Handle(filter), minimum, maximum, flags);
    operations.Add(new { kind = "peek", filter, minimum, maximum, flags, expected = new { result,
        message = new { target = Name(MessagePump.CurrentWindow()), msg = MessagePump.CurrentMessage() } } });
}

void Status(uint flags) =>
    operations.Add(new { kind = "status", flags, expected = new { result = MessageWaits.QueueStatus(flags) } });

void WaitInput(uint count, uint timeout, uint mask, uint flags, params string[] handles)
{
    nint first = handles.Length > 0 ? EventHandle(handles[0]) : 0, second = handles.Length > 1 ? EventHandle(handles[1]) : 0;
    Guest.SetSavedError(789);
    var clock = Stopwatch.StartNew();
    uint result = MessageWaits.WaitForInput(count, first, second, timeout, mask, flags);
    bool waited = clock.ElapsedMilliseconds >= 50;
    operations.Add(new { kind = "wait-input", count, handles, timeout, mask, flags,
        expected = new { result, error = Guest.SavedError(), waited } });
}

void WaitForMessage()
{
    Guest.SetSavedError(789);
    var clock = Stopwatch.StartNew();
    int result = MessageWaits.WaitForMessage();
    bool waited = clock.ElapsedMilliseconds >= 50;
    operations.Add(new { kind = "wait-message", expected = new { result, error = Guest.SavedError(), waited } });
}

void SetTimer(string target, uint id, uint elapse) =>
    operations.Add(new { kind = "set", target, id, elapse, expected = new { result = (uint)WindowTimers.Set(Handle(target), id, elapse) } });

void KillTimer(string target, uint id) =>
    operations.Add(new { kind = "kill", target, id, expected = new { result = WindowTimers.Kill(Handle(target), id) } });

void CreateEvent(string name, int manual, int initial)
{
    events[name] = MessageWaits.CreateWaitEvent(manual, initial);
    operations.Add(new { kind = "event", name, manual, initial, expected = new { created = events[name] != 0 } });
}

void Signal(string name) =>
    operations.Add(new { kind = "signal", name, expected = new { result = MessageWaits.SignalWaitEvent(events[name]) } });

void Close(string name)
{
    int result = MessageWaits.CloseWaitEvent(events[name]);
    events.Remove(name);
    operations.Add(new { kind = "close", name, expected = new { result } });
}

nint Procedure(nint hwnd, uint msg, nuint wParam, nint lParam) => DefWindowProcW(hwnd, msg, wParam, lParam);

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
