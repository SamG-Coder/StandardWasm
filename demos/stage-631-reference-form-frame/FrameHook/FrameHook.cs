using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

// Stage 631 (#329, lane C3b). A startup hook that records the unchanged Stage 72 reference app's first
// frame. The app runs on a private desktop (Stage 401's Capture launcher), never on screen. At WinForms'
// first Application.Idle, after the form's creation and first paint, the hook records:
//   * the window tree: class, styles, rectangles (relative to the form's client area), text and id;
//   * the form's client pixels, read back through GetDC/BitBlt, alpha included, as runs.
// Only the client area is read: nothing draws the non-client frame on a desktop that is never shown,
// so a whole-window read would return whatever the screen surface holds there, which is not the app's.
// then writes JSON to STANDARDWASM_TRACE_OUT and exits.
internal static unsafe class StartupHook
{
    private static string output = "";
    private static int idleSeen;

    public static void Initialize()
    {
        output = Environment.GetEnvironmentVariable("STANDARDWASM_TRACE_OUT")
            ?? throw new InvalidOperationException("STANDARDWASM_TRACE_OUT is not set.");
        AppDomain.CurrentDomain.AssemblyLoad += (_, args) =>
        {
            if (args.LoadedAssembly.GetName().Name == "System.Windows.Forms")
            {
                Type application = args.LoadedAssembly.GetType("System.Windows.Forms.Application", true)!;
                application.GetEvent("Idle")!.AddEventHandler(null, new EventHandler(OnIdle));
            }
        };
    }

    private static void OnIdle(object? sender, EventArgs e)
    {
        if (System.Threading.Interlocked.Exchange(ref idleSeen, 1) != 0) return;
        string json;
        try { json = Record(sender); }
        catch (Exception exception) { json = JsonSerializer.Serialize(new { error = exception.ToString() }); }
        File.WriteAllText(output, json);
        Environment.Exit(0);
    }

    private static string Record(object? sender)
    {
        Type application = Type.GetType("System.Windows.Forms.Application, System.Windows.Forms", true)!;
        var forms = (IEnumerable)application.GetProperty("OpenForms")!.GetValue(null)!;
        object? form = null;
        foreach (object f in forms) { form = f; break; }
        if (form == null) throw new InvalidOperationException("No open form at the first idle.");
        nint hwnd = (nint)form.GetType().GetProperty("Handle")!.GetValue(form)!;

        var origin = new int[2];
        fixed (int* o = origin) ClientToScreen(hwnd, o);
        var windows = new List<object>();
        Describe(hwnd, 0, origin, windows);
        int* client = stackalloc int[4]; GetClientRect(hwnd, client);
        return JsonSerializer.Serialize(new
        {
            pointerSize = IntPtr.Size,
            runtime = RuntimeInformation.FrameworkDescription,
            windows = Environment.OSVersion.VersionString,
            dpi = GetDpiForWindow(hwnd),
            tree = windows,
            client = new { width = client[2], height = client[3], runs = Capture(GetDC(hwnd), hwnd, client[2], client[3]) }
        });
    }

    private static void Describe(nint hwnd, int depth, int[] origin, List<object> list)
    {
        char* name = stackalloc char[256];
        int length = GetClassNameW(hwnd, name, 256);
        string kind = new string(name, 0, length);
        length = GetWindowTextW(hwnd, name, 256);
        string text = new string(name, 0, length);
        int* rect = stackalloc int[4]; GetWindowRect(hwnd, rect);
        int* client = stackalloc int[4]; GetClientRect(hwnd, client);
        list.Add(new
        {
            depth, kind, text,
            style = GetWindowLongW(hwnd, -16), exStyle = GetWindowLongW(hwnd, -20), id = GetWindowLongW(hwnd, -12),
            rect = new[] { rect[0] - origin[0], rect[1] - origin[1], rect[2] - origin[0], rect[3] - origin[1] },
            client = new[] { client[2], client[3] }
        });
        // Children in z-order, top first.
        for (nint child = GetWindow(hwnd, 5); child != 0; child = GetWindow(child, 2)) Describe(child, depth + 1, origin, list);
    }

    // The DC's pixels through BitBlt into a 32-bpp bitmap prefilled with 0x5A5A5A5A (so untouched
    // pixels show), alpha included, as [value, count] runs.
    private static int[] Capture(nint source, nint hwnd, int width, int height)
    {
        nint dc = CreateCompatibleDC(0);
        int* header = stackalloc int[10];
        for (int i = 0; i < 10; i++) header[i] = 0;
        header[0] = 40; header[1] = width; header[2] = -height; header[3] = 1 | (32 << 16);
        void* bits;
        nint bitmap = CreateDIBSection(dc, header, 0, &bits, 0, 0);
        nint previous = SelectObject(dc, bitmap);
        for (int i = 0; i < width * height; i++) ((int*)bits)[i] = 0x5a5a5a5a;
        BitBlt(dc, 0, 0, width, height, source, 0, 0, 0x00cc0020);
        GdiFlush();
        ReleaseDC(hwnd, source);
        var runs = new List<int>();
        for (int i = 0; i < width * height; i++)
        {
            int value = ((int*)bits)[i];
            if (runs.Count > 0 && runs[runs.Count - 2] == value) runs[runs.Count - 1]++;
            else { runs.Add(value); runs.Add(1); }
        }
        SelectObject(dc, previous); DeleteObject(bitmap); DeleteDC(dc);
        return runs.ToArray();
    }

    [DllImport("user32")] private static extern int ClientToScreen(nint hwnd, int* point);
    [DllImport("user32")] private static extern int GetClientRect(nint hwnd, int* rect);
    [DllImport("user32")] private static extern int GetWindowRect(nint hwnd, int* rect);
    [DllImport("user32")] private static extern nint GetWindow(nint hwnd, int command);
    [DllImport("user32")] private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32")] private static extern int GetClassNameW(nint hwnd, char* name, int count);
    [DllImport("user32")] private static extern int GetWindowTextW(nint hwnd, char* text, int count);
    [DllImport("user32")] private static extern uint GetDpiForWindow(nint hwnd);
    [DllImport("user32")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateDIBSection(nint dc, int* info, int usage, void** bits, nint section, int offset);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint value);
    [DllImport("gdi32")] private static extern int DeleteObject(nint value);
    [DllImport("gdi32")] private static extern int DeleteDC(nint dc);
    [DllImport("gdi32")] private static extern int GdiFlush();
    [DllImport("gdi32")] private static extern int BitBlt(nint dc, int x, int y, int width, int height, nint source, int sx, int sy, int rop);
}
