using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 448 oracle: the reference app's unanswered startup user32 entries (Stage 401) through the
// fixture against real user32 on the x86 CLR. Every window is hidden and never shown: popup A, a
// hidden overlapped window F with a system menu, and popup P with three hidden children. The
// process stays DPI unaware, as a .NET console host is.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

const uint SetText = 0x000C, GetText = 0x000D, GetTextLength = 0x000E;
var operations = new List<object>();
var log = new List<object>();
var windows = new Dictionary<string, nint>();
var menus = new Dictionary<string, nint>();
WindowProcedure procedure = Procedure;
unsafe
{
    fixed (char* name = "StandardWasmStage448")
    fixed (char* initial = "Initial")
    fixed (char* frame = "Frame")
    {
        var type = new WindowClass { procedure = Marshal.GetFunctionPointerForDelegate(procedure), instance = GetModuleHandleW(0), name = name };
        if (RegisterClassW(&type) == 0) throw new InvalidOperationException("RegisterClassW failed.");
        windows["A"] = CreateWindowExW(0, name, initial, 0x80000000, 10, 20, 100, 50, 0, 0, 0, 0);
        windows["F"] = CreateWindowExW(0, name, frame, 0x00CF0000, 30, 40, 300, 200, 0, 0, 0, 0);
        windows["P"] = CreateWindowExW(0, name, null, 0x80000000, 50, 60, 200, 100, 0, 0, 0, 0);
        foreach (string child in new[] { "C1", "C2", "C3" })
            windows[child] = CreateWindowExW(0, name, null, 0x40000000, 5, 6, 20, 10, windows["P"], 0, 0, 0);
    }
}
try
{
    // DPI.
    Record("system-dpi", new { }, () => (int)StartupUser32.SystemDpi());
    Record("hosting", new { }, StartupUser32.HostingBehavior);
    foreach (int value in new[] { 1, 0, 2, -1, -2, 1 })
    {
        int set = value;
        Record("set-hosting", new { value }, () => StartupUser32.SetHostingBehavior(set));
        Record("hosting", new { }, StartupUser32.HostingBehavior);
    }
    StartupUser32.SetHostingBehavior(0);
    var indices = Enumerable.Range(0, 100).Except(machineMetrics).ToArray();
    foreach (uint dpi in new uint[] { 96, 120, 144, 168, 192, 240, 288, 72, 0 })
        foreach (int index in dpi == 96 ? indices.Concat(new[] { -1, 100, 1000, 0x1000 }).ToArray() : indices)
        {
            int i = index;
            uint d = dpi;
            Record("metric", new { index, dpi }, () => StartupUser32.MetricForDpi(i, d));
        }

    // Window text.
    TextLength("A");
    ReadText("A", 100);
    ReadText("A", 0);
    ReadText("A", 3);
    ReadText("A", 1);
    ReadText("A", -1);
    foreach (int which in new[] { 1, 2, 3, -1, 4, 0 })
    {
        WriteText("A", which);
        TextLength("A");
        ReadText("A", 400);
    }
    WriteText("A", 3);
    ReadText("A", 10);
    WriteText("F", 1);
    ReadText("F", 100);
    WriteText("invalid", 1);
    TextLength("invalid");
    ReadText("invalid", 100);

    // GetWindow.
    foreach (string target in new[] { "P", "C1", "C2", "C3", "A", "F" })
        foreach (uint command in new uint[] { 2, 3, 4, 5, 6 })
            Related(target, command);
    foreach (string target in new[] { "C1", "C2", "C3" })
        foreach (uint command in new uint[] { 0, 1 })
            Related(target, command);
    Related("A", 7);
    Related("A", 99);
    Related("invalid", 5);
    Related("zero", 5);

    // GetWindowPlacement.
    Placement("A", 44);
    Placement("A", 0);
    Placement("F", 44);
    Placement("C1", 44);
    Placement("invalid", 44);

    // The system menu.
    Menu("A", 0, "none");
    Menu("C1", 0, "none");
    Menu("invalid", 0, "none");
    Menu("F", 0, "M1");
    Menu("F", 0, "M1");
    foreach (uint item in new uint[] { 0xF120, 0xF010, 0xF000, 0xF020, 0xF030, 0xF060, 0xF100, 0 })
        Enable("M1", item, 0);
    foreach (uint position in new uint[] { 0, 1, 2, 3, 4, 5, 6, 7 })
        Enable("M1", position, 0x400);
    foreach (uint flags in new uint[] { 1, 1, 2, 3, 0, 0 })
        Enable("M1", 0xF060, flags);
    Enable("M1", 6, 0x400 | 1);
    Enable("M1", 0xF060, 0);
    Enable("bad", 0xF060, 0);
    Enable("zero", 0xF060, 0);
    Menu("F", 1, "none");
    Menu("F", 0, "M2");
    Enable("M2", 0xF060, 0);

    // Keyboard layout.
    Record("layout", new { thread = "zero" }, () => (int)StartupUser32.KeyboardLayout(0));
    Record("layout", new { thread = "current" }, () => (int)StartupUser32.KeyboardLayout(StartupUser32.CurrentThread()));
    Record("layout", new { thread = "invalid" }, () => (int)StartupUser32.KeyboardLayout(0x7ffffff0));

    File.WriteAllText(args[0], JsonSerializer.Serialize(new { assembly = typeof(StartupUser32).Assembly.Location,
        clr = Environment.Version.ToString(), operations }));
}
finally
{
    foreach (nint hwnd in windows.Values.Reverse()) DestroyWindow(hwnd);
}

nint Handle(string target) => target switch { "zero" => 0, "invalid" => -99, _ => windows[target] };
string Name(nint hwnd) => hwnd == 0 ? "zero" : windows.FirstOrDefault(entry => entry.Value == hwnd).Key ?? "other";

void Record(string kind, object args, Func<int> call)
{
    StartupUser32.SetStartupError(789);
    log.Clear();
    int result = call();
    operations.Add(new { kind, args, expected = new { result, error = StartupUser32.StartupError(), messages = log.ToArray() } });
}

void WriteText(string target, int which) => Record("set-text", new { target, which }, () => StartupUser32.SetText(Handle(target), which));
void TextLength(string target) => Record("text-length", new { target }, () => StartupUser32.TextLength(Handle(target)));
void ReadText(string target, int maximum)
{
    StartupUser32.SetStartupError(789);
    log.Clear();
    int result = StartupUser32.ReadText(Handle(target), maximum);
    int error = StartupUser32.StartupError();
    // The units written, plus two beyond, so a write past the end shows.
    var units = Enumerable.Range(0, Math.Min(400, Math.Max(result + 3, Math.Min(Math.Max(maximum, 0), 400)))).Select(StartupUser32.BufferUnit).ToArray();
    operations.Add(new { kind = "read-text", args = new { target, maximum }, expected = new { result, error, messages = log.ToArray(), units } });
}

void Related(string target, uint command)
{
    StartupUser32.SetStartupError(789);
    nint result = StartupUser32.RelatedWindow(Handle(target), command);
    operations.Add(new { kind = "get-window", args = new { target, command }, expected = new { result = Name(result), error = StartupUser32.StartupError() } });
}

void Placement(string target, int length)
{
    StartupUser32.SetStartupError(789);
    int result = StartupUser32.ReadPlacement(Handle(target), length);
    operations.Add(new { kind = "placement", args = new { target, length }, expected = new { result, error = StartupUser32.StartupError(),
        words = Enumerable.Range(0, 12).Select(StartupUser32.PlacementWord).ToArray() } });
}

void Menu(string target, int revert, string name)
{
    StartupUser32.SetStartupError(789);
    nint menu = StartupUser32.SystemMenu(Handle(target), revert);
    int error = StartupUser32.StartupError();
    string result;
    if (menu == 0) result = "zero";
    else
    {
        var known = menus.FirstOrDefault(entry => entry.Value == menu).Key;
        result = known ?? name;
        menus[result] = menu;
    }
    operations.Add(new { kind = "system-menu", args = new { target, revert, name }, expected = new { result, error } });
}

void Enable(string menu, uint item, uint flags)
{
    nint handle = menu switch { "zero" => 0, "bad" => 0x1234, _ => menus[menu] };
    Record("enable-item", new { menu, item, flags }, () => StartupUser32.EnableItem(handle, item, flags));
}

nint Procedure(nint hwnd, uint msg, nuint wParam, nint lParam)
{
    bool text = msg == SetText || msg == GetText || msg == GetTextLength;
    string? sent = msg == SetText && lParam != 0 ? Marshal.PtrToStringUni(lParam) : null;
    nint result = DefWindowProcW(hwnd, msg, wParam, lParam);
    if (text) log.Add(new { window = Name(hwnd), msg, wParam = (int)wParam, text = sent, nullText = msg == SetText && lParam == 0, result = (int)result });
    return result;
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
    // Metrics that describe the machine rather than the DPI: the screen and work area, the
    // monitors and virtual screen, boot and session state, and installed features.
    static readonly int[] machineMetrics = { 0, 1, 16, 17, 22, 24, 25, 26, 27, 40, 41, 42, 44, 59, 60, 61, 62, 63, 67, 73, 74,
        76, 77, 78, 79, 80, 81, 82, 86, 87, 88, 89, 94, 95 };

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
