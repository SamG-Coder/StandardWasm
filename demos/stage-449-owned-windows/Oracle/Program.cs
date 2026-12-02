using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 449 oracle: owned windows through the fixture against real user32 on the x86 CLR. Every
// window is hidden and never shown: owner O, an owned popup P1, an owned overlapped window V1, a child
// K of O, a popup P2 created with K as its parent, a popup Q owned by P1, an unowned popup X. The
// procedure calls DefWindowProcW and logs creation's hwndParent, destruction and WM_PARENTNOTIFY.
if (!OperatingSystem.IsWindows() || IntPtr.Size != 4)
    throw new InvalidOperationException("Windows x86 is required.");

var operations = new List<object>();
var log = new List<object>();
var windows = new Dictionary<string, nint>();
WindowProcedure procedure = Procedure;
nint instance = GetModuleHandleW(0);
nint className = Marshal.StringToHGlobalUni("StandardWasmStage449");
nint definition = Marshal.AllocHGlobal(40);
int[] words = { 0, (int)Marshal.GetFunctionPointerForDelegate(procedure), 0, 0, (int)instance, 0, 0, 0, 0, (int)className };
Marshal.Copy(words, 0, definition, words.Length);
int atom = OwnedWindows.RegisterOwnedClass(definition);
if (atom == 0) throw new InvalidOperationException("RegisterClassW failed.");
try
{
    Create("O", 0x80000000, 0, 0, 100, 100, "zero");
    Create("P1", 0x80000000, 10, 10, 50, 50, "O");
    Create("V1", 0x00CF0000, 20, 20, 200, 150, "O");
    Create("K", 0x40000000, 5, 5, 20, 20, "O");
    Create("P2", 0x80000000, 30, 30, 40, 40, "K");
    Create("Q", 0x80000000, 40, 40, 30, 30, "P1");
    Create("X", 0x80000000, 50, 50, 30, 30, "zero");
    Create("bad", 0x80000000, 0, 0, 10, 10, "invalid");
    Relations();
    Neighbors();
    Activate("O");
    Neighbors();
    Activate("X");
    Neighbors();
    Activate("P1");
    Neighbors();
    Activate("Q");
    Neighbors();
    Activate("V1");
    Neighbors();
    Enable("P1", 0);
    Related("O", 6);
    Related("P1", 6);
    Enable("P1", 1);
    Related("O", 6);
    // GWLP_HWNDPARENT sets a top-level window's owner.
    SetOwner("X", "O");
    Relation("X");
    Neighbors();
    SetOwner("X", "K");
    Relation("X");
    SetOwner("X", "P1");
    Relation("X");
    SetOwner("X", "zero");
    Relation("X");
    SetOwner("X", "invalid");
    Relation("X");
    SetOwner("X", "X");
    Relation("X");
    SetOwner("X", "zero");
    // Destroying an owned window, then the owner.
    Destroy("V1");
    Neighbors();
    Destroy("O");
    Alive();
    Neighbors();
    Destroy("X");
    File.WriteAllText(args[0], JsonSerializer.Serialize(new { assembly = typeof(OwnedWindows).Assembly.Location,
        clr = Environment.Version.ToString(), operations }));
}
finally
{
    foreach (nint hwnd in windows.Values.Reverse()) OwnedWindows.DestroyOwned(hwnd);
    UnregisterClassW(className, instance);
}

nint Handle(string target) => target switch { "zero" => 0, "invalid" => -99, _ => windows.TryGetValue(target, out nint h) ? h : -98 };
string Name(nint hwnd) => hwnd == 0 ? "zero" : windows.FirstOrDefault(entry => entry.Value == hwnd).Key ?? "other";
string[] Live() => windows.Keys.Where(key => key != "K").ToArray();

void Create(string name, uint style, int x, int y, int width, int height, string parent)
{
    OwnedWindows.SetOwnedError(789);
    log.Clear();
    pending = name;
    nint hwnd = OwnedWindows.CreateOwned(0, atom, (int)style, x, y, width, height, Handle(parent), instance);
    pending = null;
    int error = OwnedWindows.OwnedError();
    if (hwnd != 0) windows[name] = hwnd;
    operations.Add(new { kind = "create", name, style, x, y, width, height, parent,
        expected = new { created = hwnd != 0, error = hwnd != 0 ? 0 : error, messages = log.ToArray() } });
}

void Relation(string name)
{
    nint hwnd = Handle(name);
    OwnedWindows.SetOwnedError(789);
    string owner = Name(OwnedWindows.RelatedOwned(hwnd, 4));
    string parent = Name(OwnedWindows.ParentOf(hwnd));
    OwnedWindows.SetOwnedError(789);
    nint parentLong = OwnedWindows.OwnerLong(hwnd, -8);
    int parentLongError = OwnedWindows.OwnedError();
    string popup = Name(OwnedWindows.RelatedOwned(hwnd, 6));
    operations.Add(new { kind = "relation", name, expected = new { owner, parent, parentLong = Name(parentLong), parentLongError, popup } });
}

void Relations()
{
    foreach (string name in new[] { "O", "P1", "V1", "K", "P2", "Q", "X" }) Relation(name);
}

void Related(string name, uint command)
{
    OwnedWindows.SetOwnedError(789);
    string result = Name(OwnedWindows.RelatedOwned(Handle(name), command));
    operations.Add(new { kind = "related", name, command, expected = new { result, error = OwnedWindows.OwnedError() } });
}

// Each live top-level window's GW_HWNDNEXT, the z-order as adjacency.
void Neighbors()
{
    var next = new SortedDictionary<string, string>();
    foreach (string name in Live()) next[name] = Name(OwnedWindows.RelatedOwned(windows[name], 2));
    operations.Add(new { kind = "neighbors", expected = new { next } });
}

void Activate(string name)
{
    log.Clear();
    string previous = Name(OwnedWindows.ActivateOwned(Handle(name)));
    operations.Add(new { kind = "activate", name, expected = new { previous, messages = log.ToArray() } });
}

void Enable(string name, int enable) =>
    operations.Add(new { kind = "enable", name, enable, expected = new { result = OwnedWindows.EnableOwned(Handle(name), enable) } });

void SetOwner(string name, string owner)
{
    OwnedWindows.SetOwnedError(789);
    log.Clear();
    string previous = Name(OwnedWindows.SetOwnerLong(Handle(name), -8, Handle(owner)));
    operations.Add(new { kind = "set-owner", name, owner, expected = new { previous, error = OwnedWindows.OwnedError(), messages = log.ToArray() } });
}

void Destroy(string name)
{
    log.Clear();
    int result = OwnedWindows.DestroyOwned(Handle(name));
    operations.Add(new { kind = "destroy", name, expected = new { result, messages = log.ToArray() } });
    foreach (string key in windows.Keys.ToArray())
    {
        OwnedWindows.SetOwnedError(0);
        OwnedWindows.RelatedOwned(windows[key], 4);
        if (OwnedWindows.OwnedError() == 1400) windows.Remove(key);
    }
}

void Alive() => operations.Add(new { kind = "alive", expected = new { windows = windows.Keys.OrderBy(key => key).ToArray() } });

nint Procedure(nint hwnd, uint msg, nuint wParam, nint lParam)
{
    string self = Name(hwnd);
    if (self == "other" && pending != null) self = pending;
    if (msg == 0x81 || msg == 0x01)
        log.Add(new { window = self, msg, hwndParent = Name(Marshal.ReadIntPtr(lParam, 12)) });
    else if (msg == 0x02 || msg == 0x82)
        log.Add(new { window = self, msg });
    else if (msg == 0x46 || msg == 0x47)
        log.Add(new { window = self, msg, insertAfter = Name(Marshal.ReadIntPtr(lParam, 4)), flags = Marshal.ReadInt32(lParam, 24) });
    else if (msg == 0x210)
        log.Add(new { window = self, msg, wParam = (int)wParam, child = Name(lParam) });
    return DefWindowProcW(hwnd, msg, wParam, lParam);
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
