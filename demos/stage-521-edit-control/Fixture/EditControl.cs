using System;
using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

// Stage 521 (lane C3 of #329): the EDIT system class as WinForms' TextBox creates and drives it. Generic
// exports run an operation list (operations.json): create a form (a top-level popup, hidden or shown)
// and EDIT children, send them messages, read their text and window longs, print them with
// WM_PRINTCLIENT, and capture a shown form's client pixels. The log records every message the form
// receives (WM_COMMAND notifications, WM_CTLCOLOR*) and every message the pump retrieves. Stage 520's
// fixture is the base; the classes are renamed so the two stages stay independent.
public static unsafe class EditControl
{
    private static WNDPROC formProcedure, panelProcedure;
    private static nint module;
    private static readonly nint[] slots = new nint[64];
    private static int slotCount;

    // Entries (slot * 0x10000 + message, wParam, lParam) for a message a guest window received, and
    // (-(slot * 0x10000 + message), wParam, lParam) for one the pump retrieved. HWNDs become
    // -1000 - slot, and HDCs and pointers become 1 when non-zero. Extra entries follow some messages,
    // tagged n * 0x1000000 + message.
    private static readonly int[] log = new int[3 * 4096];
    private static int logCount;

    // The last capture as runs: (pixel, count) pairs, top-down 32-bpp.
    private static readonly int[] runs = new int[2 * 32768];
    private static int runCount;

    private static readonly string[] texts = { "", "OK", "Cancel", "A label", "Hello", "XY", "Text", "abc", "Hello, world" };

    private static int Slot(nint hwnd)
    {
        for (int i = 1; i <= slotCount; i++) if (slots[i] == hwnd && hwnd != 0) return i;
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

    // Whether a message's wParam (field 1) or lParam (field 2) holds an HWND.
    private static bool HwndField(uint message, int field) => field == 1
        ? message == 0x7 || message == 0x8 || message == 0x55
        : message == 0x111 || message == 0x210 || message == 0x6 || (message >= 0x132 && message <= 0x138);

    private static bool OpaqueField(uint message, int field) => field == 1
        ? message == 0x14 || message == 0x318 || (message >= 0x132 && message <= 0x138) || message == 0x30 // HDCs, WM_SETFONT's HFONT
        : message == 0x2b || message == 0x4e || message == 0x46 || message == 0x47 || message == 0x1 || message == 0x81 ||
          message == 0x83 || message == 0x24 || message == 0xc || message == 0xd || message == 0x7b ||
          message == 0x7c || message == 0x7d || message == 0xc2; // STYLESTRUCT, EM_REPLACESEL's text

    private static int Field(uint message, int field, nint value)
    {
        if (HwndField(message, field)) return Normalize(value);
        if (OpaqueField(message, field)) return value != 0 ? 1 : 0;
        // WM_NCPAINT's region: 1 (the whole window) or a region handle.
        if (message == 0x85 && field == 1 && value != 1) return value != 0 ? 2 : 0;
        return (int)value;
    }

    private static void Record(int slot, uint message, nint wparam, nint lparam)
    {
        if (slot < 0) slot = 0;
        Append(slot * 0x10000 + (int)message, Field(message, 1, wparam), Field(message, 2, lparam));
        int* fields = (int*)lparam;
        // WINDOWPOS: hwndInsertAfter, x, y, cx, cy, flags.
        if ((message == 0x46 || message == 0x47) && lparam != 0)
        {
            Append(0x1000000 + (int)message, Normalize(fields[1]), fields[6]);
            Append(0x2000000 + (int)message, fields[2], fields[3]);
            Append(0x3000000 + (int)message, fields[4], fields[5]);
        }
        // NMHDR: hwndFrom, code.
        if (message == 0x4e && lparam != 0) Append(0x100004e, Normalize(fields[0]), fields[2]);
    }

    // A guest window's PAINTSTRUCT after BeginPaint: whether hdc is set and fErase, then rcPaint.
    private static void RecordPaint(int* paint)
    {
        Append(0x100000f, paint[0] != 0 ? 1 : 0, paint[1]);
        Append(0x200000f, paint[2], paint[3]);
        Append(0x300000f, paint[4], paint[5]);
    }

    private static int Colour(int id) =>
        id == 201 ? 0x0000c0 : id == 202 ? 0x00c000 : id == 203 ? 0xc00000 : id == 204 ? 0x00c0c0 : 0x808080;

    private static void Fill(nint dc, int left, int top, int right, int bottom, int colour)
    {
        int* rect = stackalloc int[4];
        rect[0] = left; rect[1] = top; rect[2] = right; rect[3] = bottom;
        nint brush = CreateSolidBrush(colour);
        FillRect(dc, (nint)rect, brush);
        DeleteObject(brush);
    }

    // A form erases with its class brush (COLOR_BTNFACE) and paints a band across its client area,
    // over where the children are: a WS_CLIPCHILDREN form's paint DC leaves them out.
    private static LRESULT FormProcedure(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        int slot = Slot(window.Value);
        Record(slot, message, (nint)wParam.Value, lParam.Value);
        // A parent that answers WM_CTLCOLOREDIT and WM_CTLCOLORSTATIC with its own brush, as WinForms does.
        if ((message == 0x133 || message == 0x138) && customBrush != 0) return new LRESULT(customBrush);
        if (message != 0x000f) return DefWindowProcW(window, message, wParam, lParam);
        PAINTSTRUCT* paint = stackalloc PAINTSTRUCT[1];
        nint dc = BeginPaint(window, paint).Value;
        RecordPaint((int*)paint);
        RECT* client = stackalloc RECT[1];
        GetClientRect(window, client);
        Fill(dc, 0, 40, client->right, 50, 0x808000);
        EndPaint(window, paint);
        return new LRESULT(0);
    }

    // A panel fills its whole client rectangle, not just rcPaint, with a colour chosen by its ID, so
    // its DC's clipping (siblings, the parent's client area) decides what reaches the screen.
    private static LRESULT PanelProcedure(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        int slot = Slot(window.Value);
        Record(slot, message, (nint)wParam.Value, lParam.Value);
        if (message != 0x000f) return DefWindowProcW(window, message, wParam, lParam);
        PAINTSTRUCT* paint = stackalloc PAINTSTRUCT[1];
        nint dc = BeginPaint(window, paint).Value;
        RecordPaint((int*)paint);
        RECT* client = stackalloc RECT[1];
        GetClientRect(window, client);
        Fill(dc, 0, 0, client->right, client->bottom, Colour((int)GetWindowLongW(window.Value, -12)));
        EndPaint(window, paint);
        return new LRESULT(0);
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

    // Activates the Common Controls 6 context, as WinForms' EnableVisualStyles does (Stage 497).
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
            nint file = CreateFileW((ushort*)path, unchecked((int)0xC0000000), 7, null, 1, 0x80, 0);
            WriteFile(file, bytes, Manifest.Length, written, null);
            CloseHandle(file);
            request->Size = (uint)sizeof(ACTCTXW);
            request->Source = (nint)path;
            context = CreateActCtx(request);
            DeleteFileW((ushort*)path);
        }
        return (nint)context.Value != -1 && ActivateActCtx(context, cookie).Value != 0 ? 1 : 0;
    }

    private static int Register(char* name, nint procedure, int background)
    {
        nint* type = stackalloc nint[10];
        for (int i = 0; i < 10; i++) type[i] = 0;
        type[1] = procedure;
        type[4] = module;
        type[6] = LoadCursorW(0, 32512);
        type[7] = background;
        type[9] = (nint)name;
        return RegisterClassW((nint)type);
    }

    public static int Init(int themed)
    {
        if (themed != 0 && ActivateCommonControls6() == 0) return -2;
        formProcedure = FormProcedure;
        panelProcedure = PanelProcedure;
        module = GetModuleHandleW(null);
        int registered;
        // Backgrounds: COLOR_BTNFACE + 1 for forms, COLOR_WINDOW + 1 for panels.
        fixed (char* form = "StandardWasmStage521Form")
            registered = Register(form, Marshal.GetFunctionPointerForDelegate(formProcedure), 16);
        fixed (char* panel = "StandardWasmStage521Panel")
            registered = registered != 0 ? Register(panel, Marshal.GetFunctionPointerForDelegate(panelProcedure), 6) : 0;
        logCount = 0;
        return registered != 0 ? 1 : 0;
    }

    private static int Adopt(nint hwnd, int start)
    {
        if (hwnd == 0) return 0;
        slots[++slotCount] = hwnd;
        // Messages logged during creation carry the new HWND before it had a slot.
        for (int i = start; i < logCount; i++)
        {
            int tag = log[3 * i];
            if (tag >= 0 && tag < 0x10000) log[3 * i] += slotCount * 0x10000;
            for (int field = 1; field <= 2; field++)
            {
                bool hwndField = tag >= 0x1000000 ? field == 1 : HwndField((uint)(Math.Abs(tag) & 0xffff), field);
                if (hwndField && log[3 * i + field] == (int)hwnd) log[3 * i + field] = -1000 - slotCount;
            }
        }
        return slotCount;
    }

    // A top-level form window (hidden until shown). Returns its slot, or 0.
    public static int Form(int style, int exStyle, int x, int y, int width, int height)
    {
        int start = logCount;
        nint hwnd;
        fixed (char* name = "StandardWasmStage521Form")
            hwnd = CreateWindowExW(exStyle, (nint)name, 0, (uint)style, x, y, width, height, 0, 0, module, 0);
        return Adopt(hwnd, start);
    }

    // kind 0: BUTTON, 1: STATIC, 2: the guest panel class, 3: EDIT. Returns the new slot, or 0.
    public static int Child(int kind, int parentSlot, int style, int exStyle, int id, int x, int y, int width, int height, int text)
    {
        int start = logCount;
        nint hwnd;
        fixed (char* className = kind == 0 ? "BUTTON" : kind == 1 ? "STATIC" : kind == 3 ? "EDIT" : "StandardWasmStage521Panel")
        fixed (char* caption = texts[text])
            hwnd = CreateWindowExW(exStyle, (nint)className, (nint)caption, (uint)style, x, y, width, height, slots[parentSlot], id, module, 0);
        return Adopt(hwnd, start);
    }

    private static int SendRaw(nint hwnd, uint message, nint wparam, nint lparam) =>
        (int)SendMessageW(new HWND(hwnd), message, new WPARAM((nuint)wparam), new LPARAM(lparam)).Value;

    // A Segoe UI font of the given em height (lfHeight -height), set with WM_SETFONT without redraw.
    public static int SetFont(int slot, int height)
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
        SendRaw(slots[slot], 0x0030, font, 0);
        return SendRaw(slots[slot], 0x0031, 0, 0) == (int)font ? 1 : 0;
    }

    public static int Show(int slot, int command) => ShowWindow(slots[slot], command);

    public static int Send(int slot, int message, int wparam, int lparam) => SendRaw(slots[slot], (uint)message, wparam, lparam);

    // A message whose lParam is one of the texts (WM_SETTEXT, EM_REPLACESEL).
    public static int SendText(int slot, int message, int wparam, int text)
    {
        fixed (char* value = texts[text]) return SendRaw(slots[slot], (uint)message, wparam, (nint)value);
    }

    // WM_GETTEXT into a 64-unit buffer filled with 0xFFFF first: the result. The units stay for TextUnit.
    private static readonly int[] textUnits = new int[64];
    public static int ReadText(int slot, int capacity)
    {
        char* buffer = stackalloc char[64];
        for (int i = 0; i < 64; i++) buffer[i] = (char)0xffff;
        int result = SendRaw(slots[slot], 0x000d, capacity, (nint)buffer);
        for (int i = 0; i < 64; i++) textUnits[i] = buffer[i];
        return result;
    }

    public static int TextUnit(int index) => textUnits[index];

    public static int Long(int slot, int index) => (int)GetWindowLongW(slots[slot], index);

    // The brush the forms answer WM_CTLCOLOREDIT and WM_CTLCOLORSTATIC with: a solid brush of the colour,
    // or -1 for DefWindowProc's answer.
    private static nint customBrush;
    public static int CustomBrush(int color)
    {
        if (customBrush != 0) DeleteObject(customBrush);
        customBrush = color == -1 ? 0 : CreateSolidBrush(color);
        return 1;
    }

    // GetClassLongW: GCL_STYLE (-26), GCL_CBWNDEXTRA (-18), GCL_HBRBACKGROUND (-10), and GCL_HCURSOR
    // (-12) compared with LoadCursorW(NULL, IDC_IBEAM) and IDC_ARROW: 1 for the I-beam, 2 for the arrow.
    public static int ClassLong(int slot, int index)
    {
        int value = GetClassLongW(slots[slot], index);
        if (index == -12) return value == (int)LoadCursorW(0, 32513) ? 1 : value == (int)LoadCursorW(0, 32512) ? 2 : value == 0 ? 0 : 3;
        return value;
    }

    // Subclasses a window so the log records every message it receives (tagged with its slot), before
    // its own procedure runs and with the procedure's result after it as an extra entry.
    private static WNDPROC subclassProcedure;
    private static readonly nint[] originals = new nint[64];
    public static int Subclass(int slot)
    {
        if (subclassProcedure == null) subclassProcedure = SubclassProcedure;
        originals[slot] = SetWindowLongW(slots[slot], -4, Marshal.GetFunctionPointerForDelegate(subclassProcedure));
        return originals[slot] != 0 ? 1 : 0;
    }

    private static LRESULT SubclassProcedure(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        int slot = Slot(window.Value);
        Record(slot, message, (nint)wParam.Value, lParam.Value);
        LRESULT result = CallWindowProcW(originals[slot < 0 ? 0 : slot], window, message, wParam, lParam);
        // HDCs, brushes and pointers vary between runs: results become 1 when non-zero for those.
        bool opaque = message == 0x0031 || (message >= 0x0132 && message <= 0x0138) || message == 0x007f;
        Append(0x4000000 + (int)message, slot, opaque ? (result.Value != 0 ? 1 : 0) : (int)result.Value);
        return result;
    }

    // GetCaretPos packed as MAKELONG(x, y), or -1 when it fails.
    public static int CaretPos()
    {
        int* point = stackalloc int[2];
        return GetCaretPos(point) != 0 ? (point[0] & 0xffff) | (point[1] << 16) : -1;
    }

    public static int Enable(int slot, int enable) => EnableWindow(new HWND(slots[slot]), new BOOL(enable)).Value;

    // WM_PRINTCLIENT into a width x height 32-bpp memory DC prefilled with 0x00FF00FF (Stage 497's
    // print). Returns the result and the pixels' hash; the pixels stay, as runs, for PixelCount/PixelAt.
    public static int Print(int slot, int flags, int width, int height)
    {
        nint dc = CreateCompatibleDC(0);
        nint bitmap = CreateBitmap(width, height, 1, 32, null);
        nint previous = SelectObject(dc, bitmap);
        Fill(dc, 0, 0, width, height, 0x00ff00ff);
        int result = SendRaw(slots[slot], 0x0318, dc, flags);
        SelectObject(dc, previous);
        return Pixels(dc, bitmap, width, height, result);
    }

    public static int Visible(int slot) => IsWindowVisible(slots[slot]);

    // InvalidateRect with a rectangle, or NULL when left is -1.
    public static int Invalidate(int slot, int left, int top, int right, int bottom, int erase)
    {
        RECT* rect = stackalloc RECT[1];
        rect->left = left; rect->top = top; rect->right = right; rect->bottom = bottom;
        return InvalidateRect(new HWND(slots[slot]), left == -1 ? null : rect, new BOOL(erase)).Value;
    }

    // GetUpdateRect without erasing: the result, then the rectangle, hashed.
    public static int UpdateRect(int slot)
    {
        RECT* rect = stackalloc RECT[1];
        int result = GetUpdateRect(new HWND(slots[slot]), rect, new BOOL(0)).Value;
        return ((((result * 31 + rect->left) * 31 + rect->top) * 31 + rect->right) * 31) + rect->bottom;
    }

    // Retrieves and dispatches every message in the queue (WM_PAINT included), logging each one the
    // pump retrieves. Returns how many it retrieved.
    public static int Pump()
    {
        int* message = stackalloc int[7];
        int count = 0;
        while (count < 500 && PeekMessageW(message, 0, 0, 0, 1) != 0)
        {
            count++;
            uint id = (uint)message[1];
            int slot = Math.Max(0, Slot(message[0]));
            Append(-(slot * 0x10000 + (int)id), Field(id, 1, message[2]), Field(id, 2, message[3]));
            TranslateMessage(message);
            DispatchMessageW(message);
        }
        return count;
    }

    // The window's client pixels through GetDC and BitBlt into a 32-bpp bitmap prefilled with
    // 0x00FF00FF; a zero width takes the client rectangle's size. Returns their hash; the pixels
    // stay, as runs, for PixelCount/PixelAt.
    public static int Capture(int slot, int width, int height)
    {
        nint window = slots[slot];
        if (width == 0)
        {
            RECT* client = stackalloc RECT[1];
            GetClientRect(new HWND(window), client);
            width = client->right;
            height = client->bottom;
        }
        HDC source = GetDC(new HWND(window));
        nint dc = CreateCompatibleDC(0);
        nint bitmap = CreateBitmap(width, height, 1, 32, null);
        nint previous = SelectObject(dc, bitmap);
        Fill(dc, 0, 0, width, height, 0x00ff00ff);
        int blit = BitBlt(dc, 0, 0, width, height, source.Value, 0, 0, 0x00cc0020);
        ReleaseDC(new HWND(window), source);
        SelectObject(dc, previous);
        return Pixels(dc, bitmap, width, height, blit);
    }

    // The bitmap's pixels as runs, and their hash seeded with seed. Deletes the bitmap and the DC.
    private static int Pixels(nint dc, nint bitmap, int width, int height, int seed)
    {
        int* header = stackalloc int[10];
        for (int i = 0; i < 10; i++) header[i] = 0;
        header[0] = 40; header[1] = width; header[2] = -height; header[3] = 1 | (32 << 16);
        int count = width * height;
        int* target = stackalloc int[count];
        GetDIBits(dc, bitmap, 0, height, target, header, 0);
        int hash = seed;
        runCount = 0;
        for (int i = 0; i < count; i++)
        {
            hash = hash * 31 + target[i];
            if (runCount > 0 && runs[2 * runCount - 2] == target[i]) runs[2 * runCount - 1]++;
            else if (runCount < runs.Length / 2)
            {
                runs[2 * runCount] = target[i];
                runs[2 * runCount + 1] = 1;
                runCount++;
            }
        }
        DeleteObject(bitmap);
        DeleteDC(dc);
        return hash;
    }

    public static int Destroy(int slot) => DestroyWindow(new HWND(slots[slot])).Value;

    public static int LastError() => GetLastError();

    // The shared control-stage runner (Stage 497) reports this when an operation throws.
    public static int InitStep() => 0;

    public static int PixelCount() => 2 * runCount;
    public static int PixelAt(int index) => runs[index];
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
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern ushort RegisterClassW(nint definition);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern nint CreateWindowExW(int extended, nint kind, nint name, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint module, nint value);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern LRESULT DefWindowProcW(HWND window, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)] private static extern LRESULT SendMessageW(HWND window, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)] private static extern nint GetWindowLongW(nint window, int index);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)] private static extern BOOL DestroyWindow(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern BOOL EnableWindow(HWND hwnd, BOOL enable);
    [DllImport("user32")] private static extern int GetClassLongW(nint hwnd, int index);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)] private static extern nint SetWindowLongW(nint window, int index, nint value);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern LRESULT CallWindowProcW(nint procedure, HWND window, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("user32")] private static extern int GetCaretPos(int* point);
    [DllImport("user32")] private static extern int ShowWindow(nint hwnd, int command);
    [DllImport("user32")] private static extern int IsWindowVisible(nint hwnd);
    // CsWin32's shapes, as WinForms declares them (the host binds these by shape).
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern BOOL InvalidateRect(HWND hwnd, RECT* rect, BOOL erase);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern BOOL GetUpdateRect(HWND hwnd, RECT* rect, BOOL erase);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern BOOL GetClientRect(HWND hwnd, RECT* rect);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern HDC BeginPaint(HWND hwnd, PAINTSTRUCT* paint);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern BOOL EndPaint(HWND hwnd, PAINTSTRUCT* paint);
    [DllImport("user32")] private static extern int PeekMessageW(int* message, nint hwnd, int first, int last, int remove);
    [DllImport("user32")] private static extern int TranslateMessage(int* message);
    [DllImport("user32")] private static extern nint DispatchMessageW(int* message);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern HDC GetDC(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern int ReleaseDC(HWND hwnd, HDC dc);
    [DllImport("user32")] private static extern nint LoadCursorW(nint instance, nint name);
    [DllImport("user32")] private static extern int FillRect(nint dc, nint rect, nint brush);
    [DllImport("gdi32")] private static extern nint CreateFontIndirectW(nint logfont);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateBitmap(int width, int height, int planes, int bits, void* data);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint value);
    [DllImport("gdi32")] private static extern nint CreateSolidBrush(int color);
    [DllImport("gdi32")] private static extern int DeleteObject(nint value);
    [DllImport("gdi32")] private static extern int DeleteDC(nint dc);
    [DllImport("gdi32")] private static extern int BitBlt(nint dc, int x, int y, int width, int height, nint source, int sx, int sy, int rop);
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

    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        internal int left, top, right, bottom;
    }
}

namespace Windows.Win32.Graphics.Gdi
{
    internal readonly struct HDC
    {
        private readonly nint value;
        internal nint Value => value;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct PAINTSTRUCT
    {
        internal HDC hdc;
        internal Windows.Win32.Foundation.BOOL fErase;
        internal Windows.Win32.Foundation.RECT rcPaint;
        internal Windows.Win32.Foundation.BOOL fRestore;
        internal Windows.Win32.Foundation.BOOL fIncUpdate;
        internal fixed byte rgbReserved[32];
    }
}

namespace Windows.Win32.UI.WindowsAndMessaging
{
    // CsWin32 declares WNDPROC this way; Winapi is stdcall on Windows x86.
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate LRESULT WNDPROC(HWND hWnd, uint msg, WPARAM wParam, LPARAM lParam);
}
