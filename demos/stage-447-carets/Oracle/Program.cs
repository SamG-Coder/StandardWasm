using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 447 oracle: the caret entries through the fixture against real user32 on the x86 CLR, with
// three hidden popups that are never shown. A caret in a hidden window draws nothing, so these
// results are the API's state: ownership, the hide count, positions, last errors and destruction.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

var operations = new List<object>();
var windows = new Dictionary<string, nint>();
WindowProcedure procedure = Procedure;
unsafe
{
    fixed (char* name = "StandardWasmStage447")
    {
        var type = new WindowClass { procedure = Marshal.GetFunctionPointerForDelegate(procedure), instance = GetModuleHandleW(0), name = name };
        if (RegisterClassW(&type) == 0) throw new InvalidOperationException("RegisterClassW failed.");
        foreach (string window in new[] { "A", "B", "C" })
            windows[window] = CreateWindowExW(0, name, null, 0x80000000, 0, 0, 100, 50, 0, 0, 0, 0);
    }
}
try
{
    // No caret yet.
    Position();
    Show("zero");
    Hide("zero");
    Show("invalid");
    Hide("B");
    Move(1, 2);
    Destroy();
    Blink();
    // A caret is created hidden at (0, 0).
    Create("invalid", 0, 3, 10);
    Create("zero", 0, 3, 10);
    Create("A", 0, 3, 10);
    Position();
    Move(5, 6);
    Position();
    // The hide count: ShowCaret never takes it below zero.
    Show("B");
    Show("invalid");
    Show("zero");
    Show("A");
    Show("A");
    Hide("A");
    Hide("zero");
    Show("A");
    Show("A");
    Show("A");
    Hide("B");
    Hide("invalid");
    Hide("A");
    Move(-5, 70000);
    Position();
    // A thread has one caret; creating another replaces it, hidden and at (0, 0).
    Create("B", 0, 0, 0);
    Position();
    Show("A");
    Hide("A");
    Show("B");
    Move(7, 8);
    Create("B", 0, 4, 4);
    Position();
    Show("B");
    // Destroying the owner destroys the caret.
    Create("C", 0, 2, 12);
    Move(9, 9);
    Show("C");
    DestroyOwner("C");
    Position();
    Show("zero");
    Move(3, 3);
    Destroy();
    // DestroyCaret.
    Create("A", 0, 1, 16);
    Move(11, 12);
    Destroy();
    Destroy();
    Position();
    Show("A");
    File.WriteAllText(args[0], JsonSerializer.Serialize(new { assembly = typeof(Carets).Assembly.Location,
        clr = Environment.Version.ToString(), operations }));
}
finally
{
    foreach (nint hwnd in windows.Values) DestroyWindow(hwnd);
}

nint Handle(string target) => target switch { "zero" => 0, "invalid" => -99, _ => windows[target] };

void Record(string kind, object args, Func<int> call)
{
    Carets.SetCaretError(789);
    int result = call();
    operations.Add(new { kind, args, expected = new { result, error = Carets.CaretError() } });
}

void Create(string target, nint bitmap, int width, int height) =>
    Record("create", new { target, bitmap = (int)bitmap, width, height }, () => Carets.CreateWindowCaret(Handle(target), bitmap, width, height));
void Move(int x, int y) => Record("move", new { x, y }, () => Carets.MoveCaret(x, y));
void Show(string target) => Record("show", new { target }, () => Carets.ShowWindowCaret(Handle(target)));
void Hide(string target) => Record("hide", new { target }, () => Carets.HideWindowCaret(Handle(target)));
void Destroy() => Record("destroy", new { }, Carets.DestroyThreadCaret);
void Blink() => Record("blink", new { }, () => (int)Carets.CaretBlinkTime());
void DestroyOwner(string target)
{
    Record("destroy-owner", new { target }, () => Carets.DestroyCaretOwner(Handle(target)));
    windows.Remove(target);
}
void Position()
{
    Carets.SetCaretError(789);
    int result = Carets.ReadCaretPosition(-77, -88);
    operations.Add(new { kind = "position", args = new { }, expected = new { result, error = Carets.CaretError(), x = Carets.CaretX(), y = Carets.CaretY() } });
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
