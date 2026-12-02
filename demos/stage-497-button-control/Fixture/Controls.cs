using System;
using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

// Stage 497 (lane D2 of #329, decision 0170): Windows' BUTTON and STATIC system classes, as WinForms
// creates and drives them. Generic exports run an operation list (operations.json): create hidden
// child controls under a hidden parent, send them messages, read their window longs and text, print
// them into a memory DC (WM_PRINTCLIENT), and log what the parent receives (WM_COMMAND
// notifications, WM_CTLCOLOR*). No window is ever shown: the parent is created without WS_VISIBLE.
public static unsafe class Controls
{
    private static WNDPROC parentProcedure;
    private static nint module, parent;
    private static readonly nint[] slots = new nint[64];
    private static int slotCount;

    // Messages the parent receives: (message, wParam, lParam), with HWNDs replaced by -slot and HDCs by 1.
    private static readonly int[] log = new int[3 * 4096];
    private static int logCount;

    // The last WM_PRINTCLIENT pixels, top-down 32-bpp.
    private static readonly int[] pixels = new int[256 * 64];
    private static int pixelCount;

    private static readonly string[] texts = { "", "OK", "Cancel", "&Apply", "Check me", "A label", "Two\nlines", "Sample text that is too long to fit" };

    private static int Slot(nint hwnd)
    {
        if (hwnd == parent && hwnd != 0) return 0;
        for (int i = 1; i <= slotCount; i++) if (slots[i] == hwnd) return i;
        return -1;
    }

    private static int Normalize(nint value)
    {
        if (value == 0) return 0;
        int slot = Slot(value);
        return slot >= 0 ? -1000 - slot : (int)value;
    }

    private static void Append(int a, int b, int c)
    {
        if (logCount >= log.Length / 3) return;
        log[3 * logCount] = a;
        log[3 * logCount + 1] = b;
        log[3 * logCount + 2] = c;
        logCount++;
    }

    // Whether a log entry's field (1: wParam, 2: lParam) holds an HWND.
    private static bool HwndField(int message, int field) => field == 1
        ? message == 0x7 || message == 0x8 || message == 0x55 || message == 0x1004e
        : message == 0x111 || message == 0x210 || message == 0x6 || (message >= 0x132 && message <= 0x138) || message == 0x3002b;

    private static LRESULT ParentProcedure(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        nint hwnd = window.Value, wparam = (nint)wParam.Value, lparam = lParam.Value;
        // Values are logged as given, except: HWNDs become -1000 - slot (only in the fields that
        // carry one), and HDCs, pointers and thread IDs, which differ between runs, become 1 when
        // non-zero. WM_DRAWITEM's and WM_NOTIFY's structures follow as extra entries
        // (0x10000 * n + message).
        bool hwndWParam = message == 0x7 || message == 0x8 || message == 0x55;                 // SETFOCUS, KILLFOCUS, NOTIFYFORMAT
        bool hwndLParam = message == 0x111 || message == 0x210 || message == 0x6 || (message >= 0x132 && message <= 0x138);
        bool opaqueWParam = message == 0x14 || message == 0x318 || (message >= 0x132 && message <= 0x138); // HDCs
        bool opaqueLParam = message == 0x2b || message == 0x4e || message == 0x46 || message == 0x47 || message == 0x1c;
        nint w = hwndWParam ? Normalize(wparam) : opaqueWParam ? (wparam != 0 ? 1 : 0) : wparam;
        nint l = hwndLParam ? Normalize(lparam) : opaqueLParam ? (lparam != 0 ? 1 : 0) : lparam;
        Append((int)message, (int)w, (int)l);
        int* fields = (int*)lparam;
        if (message == 0x2b && lparam != 0)
        {
            // DRAWITEMSTRUCT: CtlType, CtlID, itemID, itemAction, itemState, hwndItem, hDC, rcItem, itemData.
            Append(0x1002b, fields[0], fields[1]);
            Append(0x2002b, fields[2], fields[3]);
            Append(0x3002b, fields[4], Normalize(fields[5]));
            Append(0x4002b, fields[6] != 0 ? 1 : 0, fields[7]);
            Append(0x5002b, fields[8], fields[9]);
            Append(0x6002b, fields[10], fields[11]);
        }
        if (message == 0x4e && lparam != 0)
        {
            // NMHDR (hwndFrom, idFrom, code); for NM_CUSTOMDRAW (-12) the NMCUSTOMDRAW fields:
            // dwDrawStage, hdc, rc, dwItemSpec, uItemState, lItemlParam.
            Append(0x1004e, Normalize(fields[0]), fields[1]);
            // dwDrawStage for NM_CUSTOMDRAW, dwFlags for BCN_HOTITEMCHANGE (-1249).
            Append(0x2004e, fields[2], fields[3]);
            if (fields[2] == -12)
            {
                Append(0x3004e, fields[4] != 0 ? 1 : 0, fields[5]);
                Append(0x4004e, fields[6], fields[7]);
                Append(0x5004e, fields[8], fields[9]);
                Append(0x6004e, fields[10], fields[11]);
            }
        }
        return DefWindowProcW(window, message, wParam, lParam);
    }

    private const string Manifest =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n" +
        "<assembly xmlns=\"urn:schemas-microsoft-com:asm.v1\" manifestVersion=\"1.0\">\n" +
        "  <dependency>\n" +
        "    <dependentAssembly>\n" +
        "      <assemblyIdentity type=\"win32\" name=\"Microsoft.Windows.Common-Controls\" version=\"6.0.0.0\" processorArchitecture=\"*\" publicKeyToken=\"6595b64144ccf1df\" language=\"*\" />\n" +
        "    </dependentAssembly>\n" +
        "  </dependency>\n" +
        "</assembly>\n";

    // Activates the Common Controls 6 context, as WinForms' EnableVisualStyles (ThemingScope) does,
    // and keeps it active: controls created inside it are comctl32 v6's themed classes (Stage 410).
    private static int ActivateCommonControls6()
    {
        byte* bytes = stackalloc byte[Manifest.Length];
        for (int i = 0; i < Manifest.Length; i++) bytes[i] = (byte)Manifest[i];
        int* written = stackalloc int[1];
        ACTCTXW* request = stackalloc ACTCTXW[1];
        byte* raw = (byte*)request;
        for (int i = 0; i < sizeof(ACTCTXW); i++) raw[i] = 0;
        nuint* cookie = stackalloc nuint[1];
        HANDLE context;
        fixed (char* path = "cc6.manifest")
        {
            step = 11;
            nint file = CreateFileW((ushort*)path, unchecked((int)0xC0000000), 7, null, 1, 0x80, 0);
            step = 12;
            WriteFile(file, bytes, Manifest.Length, written, null);
            CloseHandle(file);
            step = 13;
            request->Size = (uint)sizeof(ACTCTXW);
            request->Source = (nint)path;
            context = CreateActCtx(request);
            step = 14;
            DeleteFileW((ushort*)path);
            step = 15;
        }
        return (nint)context.Value != -1 && ActivateActCtx(context, cookie).Value != 0 ? 1 : 0;
    }

    private static int step;
    public static int InitStep() => step;

    public static int Init(int themed)
    {
        step = 1;
        if (themed != 0 && ActivateCommonControls6() == 0) return -2;
        step = 2;
        parentProcedure = ParentProcedure;
        step = 3;
        module = GetModuleHandleW(null);
        step = 4;
        nint* type = stackalloc nint[10];
        for (int i = 0; i < 10; i++) type[i] = 0;
        fixed (char* name = "StandardWasmStage497Parent")
        {
            type[1] = Marshal.GetFunctionPointerForDelegate(parentProcedure);
            step = 5;
            type[4] = module;
            type[9] = (nint)name;
            if (RegisterClassW((nint)type) == 0) return -1;
            step = 6;
            // A hidden framed top-level window: WS_OVERLAPPEDWINDOW without WS_VISIBLE.
            parent = CreateWindowExW(0, (nint)name, 0, 0x00cf0000, 0, 0, 320, 240, 0, 0, module, 0);
        }
        logCount = 0;
        return parent != 0 ? 1 : 0;
    }

    // kind 0: BUTTON, 1: STATIC. Returns the new slot, or 0 with the last error in LastError().
    public static int Create(int kind, int style, int exStyle, int id, int x, int y, int width, int height, int text)
    {
        nint hwnd;
        int start = logCount;
        fixed (char* className = kind == 0 ? "BUTTON" : "STATIC")
        fixed (char* caption = texts[text])
            hwnd = CreateWindowExW(exStyle, (nint)className, (nint)caption, (uint)style, x, y, width, height, parent, id, module, 0);
        if (hwnd == 0) return 0;
        slots[++slotCount] = hwnd;
        // Messages the parent got during creation carry the new HWND before it had a slot.
        for (int i = start; i < logCount; i++)
            for (int field = 1; field <= 2; field++)
                if (log[3 * i + field] == (int)hwnd && HwndField(log[3 * i], field)) log[3 * i + field] = -1000 - slotCount;
        return slotCount;
    }

    private static nint Handle(int slot) => slot == 0 ? parent : slots[slot];

    private static int SendRaw(nint hwnd, uint message, nint wparam, nint lparam) =>
        (int)SendMessageW(new HWND(hwnd), message, new WPARAM((nuint)wparam), new LPARAM(lparam)).Value;

    public static int Send(int slot, int message, int wparam, int lparam) => SendRaw(Handle(slot), (uint)message, wparam, lparam);

    // A message whose lParam is one of the texts (WM_SETTEXT).
    public static int SendText(int slot, int message, int wparam, int text)
    {
        fixed (char* value = texts[text]) return SendRaw(Handle(slot), (uint)message, wparam, (nint)value);
    }

    // WM_GETTEXT into a 64-unit buffer: the result, then the text hashed with its length.
    public static int GetText(int slot, int capacity)
    {
        char* buffer = stackalloc char[64];
        for (int i = 0; i < 64; i++) buffer[i] = (char)0xffff;
        int result = SendRaw(Handle(slot), 0x000d, capacity, (nint)buffer);
        int hash = result;
        for (int i = 0; i < 64; i++) hash = hash * 31 + buffer[i];
        return hash;
    }

    public static int Long(int slot, int index) => (int)GetWindowLongW(Handle(slot), index);

    // GetClassNameW, hashed, and the class atom from GetClassLongW(GCW_ATOM) compared with the one
    // GetClassInfoExW reports for "BUTTON"/"STATIC" (1 when equal).
    public static int ClassName(int slot)
    {
        char* buffer = stackalloc char[32];
        for (int i = 0; i < 32; i++) buffer[i] = (char)0;
        int length = GetClassNameW(Handle(slot), buffer, 32);
        int hash = length;
        for (int i = 0; i < 32; i++) hash = hash * 31 + buffer[i];
        return hash;
    }

    // GetClassLongW: GCL_STYLE (-26), GCL_CBWNDEXTRA (-18), GCL_CBCLSEXTRA (-20), GCL_HCURSOR (-12)
    // (compared with LoadCursorW(NULL, IDC_ARROW): 1 when equal), GCL_HBRBACKGROUND (-10).
    public static int ClassLong(int slot, int index)
    {
        int value = GetClassLongW(Handle(slot), index);
        if (index == -12) return value == (int)LoadCursorW(0, 32512) ? 1 : value == 0 ? 0 : 2;
        return value;
    }

    // The parent's DefWindowProcW for a WM_CTLCOLOR* message (0x132-0x138) on a memory DC whose colours
    // were set first: field 0 the returned brush (n + 1 when it is GetSysColorBrush(n) for n 0..30,
    // else -1 for another non-null brush, 0 for null), 1 the text colour, 2 the background colour,
    // 3 the background mode left on the DC.
    public static int CtlColor(int message, int field)
    {
        nint dc = CreateCompatibleDC(0);
        SetTextColor(dc, 0x123456);
        SetBkColor(dc, 0x654321);
        SetBkMode(dc, 1);
        nint brush = (nint)SendRaw(parent, (uint)message, dc, slotCount > 0 ? slots[1] : 0);
        int result;
        if (field == 0)
        {
            result = brush == 0 ? 0 : -1;
            for (int i = 0; i <= 30; i++) if (brush != 0 && brush == GetSysColorBrush(i)) { result = i + 1; break; }
        }
        else result = field == 1 ? GetTextColor(dc) : field == 2 ? GetBkColor(dc) : GetBkMode(dc);
        DeleteDC(dc);
        return result;
    }

    public static int Focus(int slot) => Slot(SetFocus(Handle(slot)));

    public static int Enable(int slot, int enable) => EnableWindow(new HWND(Handle(slot)), new BOOL(enable)).Value;

    public static int Destroy(int slot) => DestroyWindow(new HWND(Handle(slot))).Value;

    public static int LastError() => GetLastError();

    public static int SetLastErrorZero() { SetLastError(0); return 0; }

    // A Segoe UI font of the given em height (lfHeight -height), set with WM_SETFONT.
    public static int SetFont(int slot, int height, int redraw)
    {
        int* logfont = stackalloc int[23];
        for (int i = 0; i < 23; i++) logfont[i] = 0;
        logfont[0] = -height;
        logfont[4] = 400;
        ((byte*)logfont)[23] = 1;
        char* face = (char*)(logfont + 7);
        string name = "Segoe UI";
        for (int i = 0; i < name.Length; i++) face[i] = name[i];
        nint font = CreateFontIndirectW((nint)logfont);
        SendRaw(Handle(slot), 0x0030, font, redraw);
        return SendRaw(Handle(slot), 0x0031, 0, 0) == (int)font ? 1 : 0;
    }

    // WM_PRINTCLIENT into a width x height 32-bpp memory DC prefilled with 0x00FF00FF, then the pixels'
    // hash. The pixels stay for PixelCount/PixelAt.
    public static int Paint(int slot, int flags, int width, int height)
    {
        nint dc = CreateCompatibleDC(0);
        nint bitmap = CreateBitmap(width, height, 1, 32, null);
        nint previous = SelectObject(dc, bitmap);
        nint brush = CreateSolidBrush(0x00ff00ff);
        int* rect = stackalloc int[4];
        rect[0] = 0; rect[1] = 0; rect[2] = width; rect[3] = height;
        FillRect(dc, (nint)rect, brush);
        DeleteObject(brush);
        int result = SendRaw(Handle(slot), 0x0318, dc, flags);
        SelectObject(dc, previous);
        int* header = stackalloc int[10];
        for (int i = 0; i < 10; i++) header[i] = 0;
        header[0] = 40; header[1] = width; header[2] = -height; header[3] = 1 | (32 << 16);
        pixelCount = width * height;
        int hash = result;
        // Read into the stack, then copy: the compiler does not pin array elements yet (#275).
        int* target = stackalloc int[pixelCount];
        GetDIBits(dc, bitmap, 0, height, target, header, 0);
        for (int i = 0; i < pixelCount; i++)
        {
            pixels[i] = target[i];
            hash = hash * 31 + target[i];
        }
        DeleteObject(bitmap);
        DeleteDC(dc);
        return hash;
    }

    public static int PixelCount() => pixelCount;
    public static int PixelAt(int index) => pixels[index];
    public static int LogCount() => logCount;
    public static int LogField(int index, int field) => log[3 * index + field];
    public static int ClearLog() { logCount = 0; return 0; }

    [DllImport("KERNEL32.dll", ExactSpelling = true)] private static extern nint GetModuleHandleW(char* name);
    [DllImport("KERNEL32.dll", EntryPoint = "CreateActCtxW", ExactSpelling = true)] private static extern HANDLE CreateActCtx(ACTCTXW* request);
    [DllImport("KERNEL32.dll", ExactSpelling = true)] private static extern BOOL ActivateActCtx(HANDLE handle, nuint* cookie);
    [DllImport("kernel32")] private static extern nint CreateFileW(ushort* name, int access, int share, void* attributes, int disposition, int flags, nint template);
    [DllImport("kernel32")] private static extern int WriteFile(nint file, byte* buffer, int count, int* written, void* overlapped);
    [DllImport("kernel32")] private static extern int CloseHandle(nint handle);
    [DllImport("kernel32")] private static extern int DeleteFileW(ushort* name);
    [DllImport("kernel32")] private static extern int GetLastError();
    [DllImport("kernel32")] private static extern void SetLastError(int error);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern ushort RegisterClassW(nint definition);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern nint CreateWindowExW(int extended, nint kind, nint name, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint module, nint value);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern LRESULT DefWindowProcW(HWND window, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)] private static extern LRESULT SendMessageW(HWND window, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)] private static extern nint GetWindowLongW(nint window, int index);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)] private static extern nint SetFocus(nint handle);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern BOOL EnableWindow(HWND hwnd, BOOL enable);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)] private static extern BOOL DestroyWindow(HWND hwnd);
    [DllImport("user32")] private static extern int GetClassNameW(nint hwnd, char* name, int capacity);
    [DllImport("user32")] private static extern int GetClassLongW(nint hwnd, int index);
    [DllImport("user32")] private static extern nint LoadCursorW(nint instance, nint name);
    [DllImport("user32")] private static extern int FillRect(nint dc, nint rect, nint brush);
    [DllImport("gdi32")] private static extern nint CreateFontIndirectW(nint logfont);
    [DllImport("gdi32")] private static extern int SetTextColor(nint dc, int color);
    [DllImport("gdi32")] private static extern int SetBkColor(nint dc, int color);
    [DllImport("gdi32")] private static extern int SetBkMode(nint dc, int mode);
    [DllImport("gdi32")] private static extern int GetTextColor(nint dc);
    [DllImport("gdi32")] private static extern int GetBkColor(nint dc);
    [DllImport("gdi32")] private static extern int GetBkMode(nint dc);
    [DllImport("user32")] private static extern nint GetSysColorBrush(int index);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateBitmap(int width, int height, int planes, int bits, void* data);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint value);
    [DllImport("gdi32")] private static extern nint CreateSolidBrush(int color);
    [DllImport("gdi32")] private static extern int DeleteObject(nint value);
    [DllImport("gdi32")] private static extern int DeleteDC(nint dc);
    [DllImport("gdi32")] private static extern int GetDIBits(nint dc, nint bitmap, int start, int lines, int* bits, int* info, int usage);
}

[StructLayout(LayoutKind.Sequential)]
internal struct ACTCTXW
{
    internal uint Size, Flags;
    internal nint Source;
    internal ushort ProcessorArchitecture, Language;
    internal nint AssemblyDirectory, Resource, ApplicationName, Module;
}

namespace Windows.Win32.Foundation
{
    internal readonly unsafe struct HWND
    {
        private readonly void* value;
        internal HWND(nint value) => this.value = (void*)value;
        internal nint Value => (nint)value;
    }

    internal readonly struct BOOL
    {
        private readonly int value;
        internal BOOL(int value) => this.value = value;
        internal int Value => value;
    }

    internal readonly unsafe struct HANDLE
    {
        private readonly void* value;
        internal void* Value => value;
    }

    internal readonly struct WPARAM
    {
        private readonly nuint value;
        internal WPARAM(nuint value) => this.value = value;
        internal nuint Value => value;
    }

    internal readonly struct LPARAM
    {
        private readonly nint value;
        internal LPARAM(nint value) => this.value = value;
        internal nint Value => value;
    }

    internal readonly struct LRESULT
    {
        private readonly nint value;
        internal LRESULT(nint value) => this.value = value;
        internal nint Value => value;
    }
}

namespace Windows.Win32.UI.WindowsAndMessaging
{
    // CsWin32 declares WNDPROC this way; Winapi is stdcall on Windows x86.
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate LRESULT WNDPROC(HWND hWnd, uint msg, WPARAM wParam, LPARAM lParam);
}
