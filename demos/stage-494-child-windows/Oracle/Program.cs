using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 494 oracle: child windows of a guest-registered class through the fixture against real user32
// on the x86 CLR. Every window is hidden and never shown: parents P (a popup) and F (an overlapped
// window), and children created with WinForms' styles, extended styles and control IDs. The procedure
// calls DefWindowProcW and logs every message, decoding the structures it points to.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

var operations = new List<object>();
var log = new List<object>();
var windows = new Dictionary<string, nint>();
WindowProcedure procedure = Procedure;
nint instance = GetModuleHandleW(0);
nint className = Marshal.StringToHGlobalUni("StandardWasmStage494");
nint definition = Marshal.AllocHGlobal(40);
int[] words = { 0, (int)Marshal.GetFunctionPointerForDelegate(procedure), 0, 0, (int)instance, 0, 0, 0, 0, (int)className };
Marshal.Copy(words, 0, definition, words.Length);
int atom = ChildWindows.RegisterChildClass(definition);
if (atom == 0) throw new InvalidOperationException("RegisterClassW failed.");
const int CwUseDefault = unchecked((int)0x80000000);
try
{
    Create("P", 0, unchecked((int)0x80000000), 100, 100, 200, 100, "zero", 0);
    Create("F", 0, 0x00CF0000, 200, 200, 400, 300, "zero", 0);
    Create("C1", 0, 0x40000000, 10, 20, 50, 30, "P", 101);
    Create("C2", 0, 0x50000000, 70, 20, 40, 30, "P", 102);
    Create("C3", 0x4, 0x44000000, 120, 20, 40, 30, "P", 103);
    Create("G", 0, 0x40000000, 2, 3, 10, 10, "C1", 201);
    Create("E", 0x200, 0x40000000, 0, 50, 100, 50, "P", 104);
    Create("B", 0, 0x40800000, 110, 50, 40, 20, "P", 105);
    Create("S", 0x20000, 0x40000000, 150, 50, 40, 20, "P", 106);
    Create("T", 0x10000, 0x40030000, 160, 75, 30, 20, "P", 108);
    Create("D", 0, 0x40000000, CwUseDefault, CwUseDefault, CwUseDefault, CwUseDefault, "P", 107);
    Create("FC", 0, 0x40000000, 0, 0, 10, 10, "F", 301);
    Create("noparent", 0, 0x40000000, 0, 0, 10, 10, "zero", 1);
    Create("badparent", 0, 0x40000000, 0, 0, 10, 10, "invalid", 2);
    foreach (string name in new[] { "C1", "C2", "C3", "G", "E", "B", "S", "T", "D", "FC" }) Describe(name);
    Chain("P");
    Chain("C1");
    Chain("F");
    // SetWindowPos on children: move, size, then z-order.
    Place("C1", "zero", 15, 25, 0, 0, 0x0015);
    Describe("C1");
    Describe("G");
    Place("C1", "zero", 0, 0, 60, 40, 0x0016);
    Describe("C1");
    Place("C3", "zero", 0, 0, 0, 0, 0x0013);
    Chain("P");
    Place("C3", "bottom", 0, 0, 0, 0, 0x0013);
    Chain("P");
    Place("C1", "C2", 0, 0, 0, 0, 0x0013);
    Chain("P");
    Place("E", "zero", 5, 55, 90, 40, 0x0014);
    Describe("E");
    // Destruction.
    Destroy("C1");
    Chain("P");
    Destroy("P");
    Destroy("F");
    File.WriteAllText(args[0], JsonSerializer.Serialize(new { assembly = typeof(ChildWindows).Assembly.Location,
        clr = Environment.Version.ToString(), operations }));
}
finally
{
    foreach (nint hwnd in windows.Values.Reverse()) ChildWindows.DestroyChild(hwnd);
    UnregisterClassW(className, instance);
}

nint Handle(string target) => target switch
{
    "zero" => 0, "invalid" => -99, "bottom" => 1, _ => windows.TryGetValue(target, out nint h) ? h : -98
};
string Name(nint hwnd) => hwnd == 0 ? "zero" : windows.FirstOrDefault(entry => entry.Value == hwnd).Key ?? "other";
int[] Rect() => Enumerable.Range(0, 4).Select(ChildWindows.RectWord).ToArray();

void Create(string name, int exStyle, int style, int x, int y, int width, int height, string parent, int id)
{
    ChildWindows.SetChildError(789);
    log.Clear();
    pending = name;
    nint hwnd = ChildWindows.CreateChild(exStyle, atom, style, x, y, width, height, Handle(parent), id, instance);
    pending = null;
    int error = ChildWindows.ChildError();
    if (hwnd != 0) windows[name] = hwnd;
    operations.Add(new { kind = "create", name, exStyle, style, x, y, width, height, parent, id,
        expected = new { created = hwnd != 0, error = hwnd != 0 ? 0 : error, messages = log.ToArray() } });
}

void Describe(string name)
{
    nint hwnd = windows[name];
    ChildWindows.ReadWindowRect(hwnd);
    int[] window = Rect();
    ChildWindows.ReadClientRect(hwnd);
    int[] client = Rect();
    operations.Add(new { kind = "describe", name, expected = new {
        style = (int)ChildWindows.ChildLong(hwnd, -16), exStyle = (int)ChildWindows.ChildLong(hwnd, -20),
        id = (int)ChildWindows.ChildLong(hwnd, -12), parentLong = Name(ChildWindows.ChildLong(hwnd, -8)),
        parent = Name(ChildWindows.ParentOfChild(hwnd)), visible = ChildWindows.ChildVisible(hwnd), window, client } });
}

// GW_CHILD, then GW_HWNDNEXT to the end, and GW_HWNDLAST.
void Chain(string parent)
{
    var order = new List<string>();
    for (nint child = ChildWindows.RelatedChild(windows[parent], 5); child != 0 && order.Count < 20; child = ChildWindows.RelatedChild(child, 2))
        order.Add(Name(child));
    string lastFromFirst = order.Count == 0 ? "zero" : Name(ChildWindows.RelatedChild(windows[order[0]], 1));
    operations.Add(new { kind = "chain", parent, expected = new { order, last = lastFromFirst } });
}

void Place(string name, string after, int x, int y, int width, int height, uint flags)
{
    ChildWindows.SetChildError(789);
    log.Clear();
    int result = ChildWindows.PlaceChild(windows[name], Handle(after), x, y, width, height, flags);
    operations.Add(new { kind = "place", name, after, x, y, width, height, flags,
        expected = new { result, error = ChildWindows.ChildError(), messages = log.ToArray() } });
}

void Destroy(string name)
{
    log.Clear();
    int result = ChildWindows.DestroyChild(windows[name]);
    operations.Add(new { kind = "destroy", name, expected = new { result, messages = log.ToArray() } });
    foreach (string key in windows.Keys.ToArray())
    {
        ChildWindows.SetChildError(0);
        ChildWindows.ChildLong(windows[key], -16);
        if (ChildWindows.ChildError() == 1400) windows.Remove(key);
    }
}

nint Procedure(nint hwnd, uint msg, nuint wParam, nint lParam)
{
    string self = Name(hwnd);
    if (self == "other" && pending != null) self = pending;
    if (msg == 0x3D) return DefWindowProcW(hwnd, msg, wParam, lParam); // WM_GETOBJECT: accessibility clients
    object? detail = null;
    int[]? before = null;
    switch (msg)
    {
        case 0x81: case 0x01:
            detail = new { id = Marshal.ReadInt32(lParam, 8), hwndParent = Name(Marshal.ReadIntPtr(lParam, 12)),
                cy = Marshal.ReadInt32(lParam, 16), cx = Marshal.ReadInt32(lParam, 20), y = Marshal.ReadInt32(lParam, 24),
                x = Marshal.ReadInt32(lParam, 28), style = Marshal.ReadInt32(lParam, 32), exStyle = Marshal.ReadInt32(lParam, 44) };
            break;
        case 0x83:
            if (wParam == 0) before = Enumerable.Range(0, 4).Select(i => Marshal.ReadInt32(lParam, 4 * i)).ToArray();
            else detail = "valid";
            break;
        case 0x46: case 0x47:
            detail = new { insertAfter = Name(Marshal.ReadIntPtr(lParam, 4)), x = Marshal.ReadInt32(lParam, 8), y = Marshal.ReadInt32(lParam, 12),
                cx = Marshal.ReadInt32(lParam, 16), cy = Marshal.ReadInt32(lParam, 20), flags = Marshal.ReadInt32(lParam, 24) };
            break;
        case 0x210:
            detail = new { message = (int)(wParam & 0xffff), id = (int)(wParam >> 16), child = Name(lParam) };
            break;
        case 0x05: case 0x03: case 0x18:
            detail = new { wParam = (int)wParam, lParam = (int)lParam };
            break;
    }
    nint result = DefWindowProcW(hwnd, msg, wParam, lParam);
    if (before != null)
        detail = new { before, after = Enumerable.Range(0, 4).Select(i => Marshal.ReadInt32(lParam, 4 * i)).ToArray() };
    log.Add(new { window = self, msg, detail, result = (int)result });
    return result;
}

[UnmanagedFunctionPointer(CallingConvention.StdCall)]
delegate nint WindowProcedure(nint hwnd, uint msg, nuint wParam, nint lParam);

static partial class Program
{
    static string? pending;

    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern nint DefWindowProcW(nint hwnd, uint msg, nuint wParam, nint lParam);
    [DllImport("USER32.dll", ExactSpelling = true)]
    static extern int UnregisterClassW(nint name, nint instance);
    [DllImport("KERNEL32.dll", ExactSpelling = true)]
    static extern nint GetModuleHandleW(nint name);
}
