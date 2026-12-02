using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 374 oracle: keyboard state, MapVirtualKeyW and TranslateMessage on the US layout, on the
// x86 CLR. SetKeyboardState changes only this thread's state; the one hidden popup only receives
// the characters TranslateMessage posts. No window is shown and no input is synthesized.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");
nint layout = GetKeyboardLayout(0);
if ((layout & 0xffff) != 0x0409 || ((layout >> 16) & 0xffff) != 0x0409)
    throw new InvalidOperationException($"Record this oracle with the US keyboard layout (have {layout:x8}).");

const int Shift = 0x10, Control = 0x11, Alt = 0x12, Caps = 0x14, NumLock = 0x90;
int[] keys = { 0x41, 0x5a, 0x30, 0x31, 0x32, 0x36, 0x39, 0x20, 0x0d, 0x08, 0x1b, 0x09,
    0xba, 0xbb, 0xbc, 0xbd, 0xbe, 0xbf, 0xc0, 0xdb, 0xdc, 0xdd, 0xde,
    0x60, 0x65, 0x69, 0x6a, 0x6b, 0x6d, 0x6e, 0x6f, 0x70, 0x25, 0x2e, 0x10, 0x11 };
// Every key the browser host's US table maps, for the MapVirtualKeyW comparison.
int[] mapped = Enumerable.Range(0x41, 26).Concat(Enumerable.Range(0x30, 10)).Concat(Enumerable.Range(0x60, 16))
    .Concat(Enumerable.Range(0x70, 12)).Concat(new[] { 0x08, 0x09, 0x0c, 0x0d, 0x10, 0x11, 0x12, 0x14, 0x1b, 0x20,
        0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2d, 0x2e, 0x90, 0x91, 0xa0, 0xa1, 0xa2, 0xa3, 0xa4, 0xa5,
        0xba, 0xbb, 0xbc, 0xbd, 0xbe, 0xbf, 0xc0, 0xdb, 0xdc, 0xdd, 0xde, 0xe2 }).Distinct().ToArray();
var states = new (string name, int down, int alsoDown, int toggled)[]
{
    ("none", 0, 0, 0), ("shift", Shift, 0, 0), ("caps", 0, 0, Caps), ("caps-shift", Shift, 0, Caps),
    ("control", Control, 0, 0), ("control-shift", Control, Shift, 0), ("numlock", 0, 0, NumLock), ("alt", Alt, 0, 0)
};
var operations = new List<object>();
WindowProcedure procedure = DefWindowProcW;
nint window;
unsafe
{
    fixed (char* name = "StandardWasmStage374")
    {
        var type = new WindowClass { procedure = Marshal.GetFunctionPointerForDelegate(procedure), instance = GetModuleHandleW(0), name = name };
        if (RegisterClassW(&type) == 0) throw new InvalidOperationException("RegisterClassW failed.");
        window = CreateWindowExW(0, name, null, 0x80000000, 0, 0, 0, 0, 0, 0, 0, 0);
    }
}
while (MessagePump.PeekCurrent(0, 0, 0, 1) != 0) { }
try
{
    // Layout lookups: scan code, the virtual key back from it, and the unshifted character.
    foreach (int key in mapped)
    {
        uint scan = KeyboardInput.MapKey((uint)key, 0);
        operations.Add(new { kind = "map", key, expected = new { scan, back = KeyboardInput.MapKey(scan, 1),
            character = KeyboardInput.MapKey((uint)key, 2) } });
    }
    foreach (var (name, down, alsoDown, toggled) in states)
    {
        Guest.SetSavedError(789);
        int result = KeyboardInput.SetKeys(down, alsoDown, toggled);
        operations.Add(new { kind = "set-keys", state = name, down, alsoDown, toggled,
            expected = new { result, error = Guest.SavedError() } });
        operations.Add(new { kind = "key-state", state = name, expected = new[] { Shift, Control, Alt, Caps, NumLock }
            .Select(key => new { key, state = KeyboardInput.KeyState(key), snapshot = KeyboardInput.SnapshotKey(key) }).ToArray() });
        foreach (int key in keys)
        {
            // WM_SYSKEYDOWN with the context bit while Alt is down, WM_KEYDOWN otherwise.
            uint message = name == "alt" ? 0x104u : 0x100u;
            int lParam = (int)(KeyboardInput.MapKey((uint)key, 0) << 16) | 1 | (name == "alt" ? 1 << 29 : 0);
            MessagePump.SetCurrent(window, message, (nuint)key, lParam);
            int translated = MessagePump.Translate();
            var posted = new List<object>();
            while (MessagePump.PeekCurrent(0, 0, 0, 1) != 0)
                posted.Add(new { msg = MessagePump.CurrentMessage(), wParam = (uint)MessagePump.CurrentWParam(),
                    lParam = (int)MessagePump.CurrentLParam() });
            operations.Add(new { kind = "translate", state = name, key, message, lParam,
                expected = new { translated, posted } });
        }
    }
    KeyboardInput.SetKeys(0, 0, 0);
    File.WriteAllText(args[0], JsonSerializer.Serialize(new { clr = Environment.Version.ToString(), layout = $"{layout:x8}", operations }));
}
finally
{
    DestroyWindow(window);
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
    static extern nint GetKeyboardLayout(uint thread);
    [DllImport("KERNEL32.dll", ExactSpelling = true)]
    static extern nint GetModuleHandleW(nint name);
}
