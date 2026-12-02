using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 373 oracle: library B's user32 calls with library A's one-word values, against real
// user32 on the x86 CLR. One hidden popup and one hidden child; no window is ever shown.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

var operations = new List<object>();
var windows = new Dictionary<string, nint>();
WindowProcedure procedure = (hwnd, msg, wParam, lParam) =>
    msg == 0x8001 ? (nint)(wParam * 2 + 1) : DefWindowProcW(hwnd, msg, wParam, lParam);
unsafe
{
    fixed (char* name = "StandardWasmStage373")
    {
        var type = new WindowClass { procedure = Marshal.GetFunctionPointerForDelegate(procedure), instance = GetModuleHandleW(0), name = name };
        if (RegisterClassW(&type) == 0) throw new InvalidOperationException("RegisterClassW failed.");
        windows["A"] = CreateWindowExW(0, name, null, 0x80000000, 0, 0, 10, 10, 0, 0, 0, 0);
        windows["C"] = CreateWindowExW(0, name, null, 0x40000000, 0, 0, 5, 5, windows["A"], 7, 0, 0);
    }
}
try
{
    foreach (string target in new[] { "A", "C", "invalid" })
    {
        operations.Add(new { kind = "exists", target, expected = new { result = CrossAssemblyWords.Exists(Handle(target)) } });
        CrossAssemblyWords.SetSavedError(789);
        string parent = Name(CrossAssemblyWords.Parent(Handle(target)));
        operations.Add(new { kind = "parent", target, expected = new { parent, error = CrossAssemblyWords.SavedError() } });
        CrossAssemblyWords.SetSavedError(789);
        int result = (int)CrossAssemblyWords.Send(Handle(target), 0x8001, 20, 0);
        operations.Add(new { kind = "send", target, expected = new { result, error = CrossAssemblyWords.SavedError() } });
    }
    foreach (int length in new[] { 2, 0 })
        operations.Add(new { kind = "next", target = length == 0 ? "terminator" : "text", expected = new { result = CrossAssemblyWords.NextOffset(length) } });
    operations.Add(new { kind = "upper-wide", target = "text", expected = new { result = CrossAssemblyWords.UpperWide() } });
    operations.Add(new { kind = "upper-narrow", target = "text", expected = new { result = CrossAssemblyWords.UpperNarrow() } });
    File.WriteAllText(args[0], JsonSerializer.Serialize(new { clr = Environment.Version.ToString(), operations }));
}
finally
{
    DestroyWindow(windows["A"]);
}

nint Handle(string target) => target == "invalid" ? -99 : windows[target];
string Name(nint hwnd) => hwnd == 0 ? "zero" : windows.FirstOrDefault(entry => entry.Value == hwnd).Key ?? "unknown";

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
