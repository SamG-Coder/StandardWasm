using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

    // STANDARDWASM_TRACE_SCRIPT=interaction (Stage 632) goes on after the first frame, one step per idle,
    // with Stage 401's posted inputs: WM_CHAR 'A' 'd' 'a' to the TextBox, then WM_LBUTTONDOWN/UP at the
    // Apply button's centre. Each step's frame is recorded once its effect is visible to WinForms (the
    // TextBox reads "Ada"; the preview reads "Hello, Ada"). A step not confirmed within 5 s fails the run.
    private const uint WM_CHAR = 0x0102, WM_LBUTTONDOWN = 0x0201, WM_LBUTTONUP = 0x0202;
    private static readonly List<object> frames = new();
    private static object? form, name, submit, preview;
    private static int step;
    private static System.Threading.Timer? deadline;

    private static void OnIdle(object? sender, EventArgs e)
    {
        if (idleSeen == 2) return;
        try
        {
            if (idleSeen == 0)
            {
                idleSeen = 1;
                Type application = Type.GetType("System.Windows.Forms.Application, System.Windows.Forms", true)!;
                foreach (object f in (IEnumerable)application.GetProperty("OpenForms")!.GetValue(null)!) { form = f; break; }
                if (form == null) throw new InvalidOperationException("No open form at the first idle.");
                frames.Add(Frame("first"));
                string script = Environment.GetEnvironmentVariable("STANDARDWASM_TRACE_SCRIPT") ?? "";
                if (script != "interaction" && script != "close") { Finish(null); return; }
                name = Find("name"); submit = Find("submit"); preview = Find("preview");
                Advance();
                return;
            }
            if (step == 1 && Text(name!) == "Ada") { frames.Add(Frame("typed")); Advance(); }
            else if (step == 2 && Text(preview!) == "Hello, Ada")
            {
                frames.Add(Frame("clicked"));
                if (Environment.GetEnvironmentVariable("STANDARDWASM_TRACE_SCRIPT") == "interaction") Finish(null);
                else StartClose();   // "close" (Stage 633)
            }
        }
        catch (Exception exception) { Finish(exception.ToString()); }
    }

    private static void Advance()
    {
        step++;
        int expected = step;
        deadline?.Dispose();
        deadline = new System.Threading.Timer(_ => { if (step == expected && idleSeen != 2) Finish("Step " + expected + " was not confirmed within 5 s."); },
            null, 5000, System.Threading.Timeout.Infinite);
        if (step == 1) foreach (char c in "Ada") PostMessageW(Handle(name!), WM_CHAR, c, 0);
        else
        {
            int* rect = stackalloc int[4];
            GetClientRect(Handle(submit!), rect);
            nint point = (rect[3] / 2 << 16) | (rect[2] / 2 & 0xffff);
            PostMessageW(Handle(submit!), WM_LBUTTONDOWN, 1, point);
            PostMessageW(Handle(submit!), WM_LBUTTONUP, 0, point);
        }
    }

    private static void Finish(string? error)
    {
        if (System.Threading.Interlocked.Exchange(ref idleSeen, 2) == 2) return;
        deadline?.Dispose();
        nint hwnd = form != null ? Handle(form) : 0;
        File.WriteAllText(output, error != null ? JsonSerializer.Serialize(new { error }) : JsonSerializer.Serialize(new
        {
            pointerSize = IntPtr.Size,
            runtime = RuntimeInformation.FrameworkDescription,
            windows = Environment.OSVersion.VersionString,
            dpi = GetDpiForWindow(hwnd),
            frames
        }));
        Environment.Exit(error != null ? 1 : 0);
    }

    // Stage 633: STANDARDWASM_TRACE_SCRIPT=close goes on after the clicked frame with Stage 401's third step,
    // WM_CLOSE posted to the form. Thread hooks log what the form's windows receive from then on: sent
    // messages (WH_CALLWNDPROC) and messages the loop retrieves (WH_GETMESSAGE), as (window, message,
    // wParam) with windows numbered by the recorded tree (0 the form) and wParam kept only where it is a
    // flag. The trace is written when the process exits: the log, then which windows still exist.
    private delegate nint HookProcedure(int code, nint wParam, nint lParam);
    private static HookProcedure? callHook, getHook;
    private static nint callHandle, getHandle;
    private static readonly List<int[]> closeLog = new();
    private static readonly List<nint> tracked = new();

    private static void StartClose()
    {
        step = 3;
        deadline?.Dispose();
        tracked.Clear();
        Collect(Handle(form!));
        callHook = (code, wParam, lParam) =>
        {
            if (code >= 0) { var m = (CallMessage*)lParam; Log(m->hwnd, m->message, m->wParam); }
            return CallNextHookEx(0, code, wParam, lParam);
        };
        getHook = (code, wParam, lParam) =>
        {
            if (code >= 0 && wParam == 1) { var m = (int*)lParam; Log(*(nint*)m, (uint)m[1], *(nint*)(m + 2)); }
            return CallNextHookEx(0, code, wParam, lParam);
        };
        callHandle = SetWindowsHookExW(4, Marshal.GetFunctionPointerForDelegate(callHook), 0, GetCurrentThreadId());
        getHandle = SetWindowsHookExW(3, Marshal.GetFunctionPointerForDelegate(getHook), 0, GetCurrentThreadId());
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            UnhookWindowsHookEx(callHandle); UnhookWindowsHookEx(getHandle);
            var alive = tracked.Select(hwnd => IsWindow(hwnd) != 0).ToArray();
            File.WriteAllText(output, JsonSerializer.Serialize(new
            {
                pointerSize = IntPtr.Size, runtime = RuntimeInformation.FrameworkDescription,
                windows = Environment.OSVersion.VersionString, dpi = 96, frames, close = closeLog, alive
            }));
        };
        idleSeen = 2;   // the remaining idles belong to the close
        PostMessageW(Handle(form!), 0x0010, 0, 0);
    }

    private static void Collect(nint hwnd)
    {
        tracked.Add(hwnd);
        for (nint child = GetWindow(hwnd, 5); child != 0; child = GetWindow(child, 2)) Collect(child);
    }

    private static void Log(nint hwnd, uint message, nint wParam)
    {
        int index = tracked.IndexOf(hwnd);
        if (index < 0 || closeLog.Count >= 4096) return;
        closeLog.Add(new[] { index, (int)message, (int)wParam });
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CallMessage { public nint lParam, wParam; public uint message; public nint hwnd; }

    private static object Find(string controlName)
    {
        object controls = form!.GetType().GetProperty("Controls")!.GetValue(form)!;
        var found = (Array)controls.GetType().GetMethod("Find")!.Invoke(controls, new object[] { controlName, true })!;
        if (found.Length != 1) throw new InvalidOperationException("Expected one control named " + controlName + ".");
        return found.GetValue(0)!;
    }

    private static string Text(object control) => (string)control.GetType().GetProperty("Text")!.GetValue(control)!;
    private static nint Handle(object control) => (nint)control.GetType().GetProperty("Handle")!.GetValue(control)!;

    // The window tree and the form's client pixels.
    private static object Frame(string step)
    {
        nint hwnd = Handle(form!);
        var origin = new int[2];
        fixed (int* o = origin) ClientToScreen(hwnd, o);
        var windows = new List<object>();
        Describe(hwnd, 0, origin, windows);
        int* client = stackalloc int[4]; GetClientRect(hwnd, client);
        return new { step, tree = windows, client = new { width = client[2], height = client[3], runs = Capture(GetDC(hwnd), hwnd, client[2], client[3]) } };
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

    [DllImport("user32")] private static extern nint SetWindowsHookExW(int kind, nint procedure, nint module, uint thread);
    [DllImport("user32")] private static extern int UnhookWindowsHookEx(nint hook);
    [DllImport("user32")] private static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);
    [DllImport("user32")] private static extern int IsWindow(nint hwnd);
    [DllImport("kernel32")] private static extern uint GetCurrentThreadId();
    [DllImport("user32")] private static extern bool PostMessageW(nint hwnd, uint message, nint wParam, nint lParam);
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
