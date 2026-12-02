using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 410 oracle: window device contexts of a hidden popup and its hidden child on the x86 CLR.
// No window is ever shown: a hidden window's DC has an empty visible region, which is what this
// records (owner direction on #329). Recorded once and checked in.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

var operations = new List<object>();
var windows = new Dictionary<string, nint>();
WindowProcedure procedure = DefWindowProcW;
unsafe
{
    fixed (char* name = "StandardWasmStage410")
    {
        var type = new WindowClass { procedure = Marshal.GetFunctionPointerForDelegate(procedure), instance = GetModuleHandleW(0),
            name = name, background = 6 };
        if (RegisterClassW(&type) == 0) throw new InvalidOperationException("RegisterClassW failed.");
        windows["A"] = CreateWindowExW(0, name, null, 0x80000000, 10, 20, 100, 50, 0, 0, 0, 0);
        windows["C"] = CreateWindowExW(0, name, null, 0x40000000, 3, 4, 20, 10, windows["A"], 7, 0, 0);
    }
}
try
{
    foreach (string target in new[] { "A", "C" })
    {
        int invalidated = DeviceContextGuest.InvalidateArea(windows[target], 5, 6, 30, 20, 1);
        nint hdc = DeviceContextGuest.PaintPass(windows[target], 10, 10, 6);
        operations.Add(new { kind = "paint", target, expected = new { invalidated, hdc = hdc != 0, box = Box(),
            erase = DeviceContextGuest.PaintErase(), rcPaint = new[] { DeviceContextGuest.PaintLeft(), DeviceContextGuest.PaintTop(),
                DeviceContextGuest.PaintRight(), DeviceContextGuest.PaintBottom() },
            fill = DeviceContextGuest.FillResult(), pixel = DeviceContextGuest.Pixel() } });
    }
    foreach (string target in new[] { "A", "C", "zero", "invalid" })
    {
        nint hwnd = target == "zero" ? 0 : target == "invalid" ? -99 : windows[target];
        nint hdc = DeviceContextGuest.Get(hwnd);
        if (hdc == 0)
        {
            operations.Add(new { kind = "dc", target, expected = new { hdc = false } });
            continue;
        }
        int clip = DeviceContextGuest.ClipBox(hdc);
        int[] box = Box();
        int released = DeviceContextGuest.Release(hwnd, hdc);
        int again = DeviceContextGuest.Release(hwnd, hdc);
        int after = DeviceContextGuest.ClipBox(hdc);
        // The screen DC's size is the machine's; only its shape is compared.
        operations.Add(new { kind = "dc", target, expected = new { hdc = true, clip,
            box = target == "zero" ? new[] { box[0], box[1], box[2] > 0 ? 1 : 0, box[3] > 0 ? 1 : 0 } : box,
            released, again, after } });
    }
    File.WriteAllText(args[0], JsonSerializer.Serialize(new { clr = Environment.Version.ToString(), operations }));
}
finally
{
    DestroyWindow(windows["A"]);
}

int[] Box() => new[] { DeviceContextGuest.BoxLeft(), DeviceContextGuest.BoxTop(), DeviceContextGuest.BoxRight(), DeviceContextGuest.BoxBottom() };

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
