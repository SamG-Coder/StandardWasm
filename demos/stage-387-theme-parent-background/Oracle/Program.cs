using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.Json;

// Stage 387's Windows oracle (lane D of #329): what uxtheme!DrawThemeParentBackground does. A
// hidden overlapped parent (never shown, per the owner's no-desktop-UI direction) holds a child at
// (20, 30) 80x40 in its client area. Each scenario draws into a 32-bpp memory DC and records the
// messages the parent receives, with the DC's viewport origin and clip box during each, then the
// HRESULT and the DC state afterwards. Prints JSON to stdout.
unsafe static class Oracle
{
    delegate IntPtr WndProc(IntPtr h, int m, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct WindowClass { public int style; public IntPtr proc; public int cls, wnd; public IntPtr inst, icon, cursor, bg; public string? menu, name; }
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern ushort RegisterClassW(ref WindowClass c);
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(int ex, string cls, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32")] static extern IntPtr DefWindowProcW(IntPtr h, int m, IntPtr w, IntPtr l);
    [DllImport("user32")] static extern int DestroyWindow(IntPtr h);
    [DllImport("user32")] static extern int IsWindowVisible(IntPtr h);
    [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr h);
    [DllImport("gdi32")] static extern IntPtr CreateBitmap(int w, int h, int p, int b, void* bits);
    [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr d, IntPtr o);
    [DllImport("gdi32")] static extern int GetViewportOrgEx(IntPtr d, int* p);
    [DllImport("gdi32")] static extern int SetViewportOrgEx(IntPtr d, int x, int y, int* p);
    [DllImport("gdi32")] static extern int GetClipBox(IntPtr d, int* r);
    [DllImport("gdi32")] static extern int IntersectClipRect(IntPtr d, int l, int t, int r, int b);
    [DllImport("gdi32")] static extern int SelectClipRgn(IntPtr d, IntPtr rgn);
    [DllImport("uxtheme")] static extern int DrawThemeParentBackground(IntPtr hwnd, IntPtr dc, int* rect);

    static readonly List<object> messages = new();
    static int eraseReturn = 1;
    static IntPtr parent, child, dc;
    static readonly WndProc keep = Procedure;

    static int[] State(IntPtr hdc)
    {
        int* origin = stackalloc int[2];
        int* box = stackalloc int[4];
        GetViewportOrgEx(hdc, origin);
        int kind = GetClipBox(hdc, box);
        return new[] { origin[0], origin[1], kind, box[0], box[1], box[2], box[3] };
    }

    static IntPtr Procedure(IntPtr h, int m, IntPtr w, IntPtr l)
    {
        if (m == 0x14 || m == 0x318)
        {
            messages.Add(new { message = m, target = h == parent ? "parent" : h == child ? "child" : "other",
                wParamIsDc = w == dc, lParam = (int)l, state = State(w) });
            return m == 0x14 ? (IntPtr)eraseReturn : IntPtr.Zero;
        }
        return DefWindowProcW(h, m, w, l);
    }

    static object Run(string name, IntPtr target, int[]? rect, Action? setup)
    {
        messages.Clear();
        SetViewportOrgEx(dc, 0, 0, null);
        SelectClipRgn(dc, IntPtr.Zero);
        setup?.Invoke();
        int result;
        if (rect == null) result = DrawThemeParentBackground(target, dc, null);
        else fixed (int* r = rect) result = DrawThemeParentBackground(target, dc, r);
        return new { name, result, after = State(dc), messages = messages.ToArray() };
    }

    static void Main()
    {
        var windowClass = new WindowClass { proc = Marshal.GetFunctionPointerForDelegate(keep), name = "Stage387Parent" };
        RegisterClassW(ref windowClass);
        parent = CreateWindowExW(0, "Stage387Parent", "parent", 0x00CF0000, 100, 100, 300, 200, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        child = CreateWindowExW(0, "Stage387Parent", "child", 0x50000000, 20, 30, 80, 40, parent, (IntPtr)7, IntPtr.Zero, IntPtr.Zero);
        if (IsWindowVisible(parent) != 0) throw new InvalidOperationException("The oracle's parent must stay hidden.");
        dc = CreateCompatibleDC(IntPtr.Zero);
        SelectObject(dc, CreateBitmap(120, 80, 1, 32, null));
        int[] rect = { 5, 6, 50, 30 };
        var scenarios = new List<object>
        {
            Run("no rectangle", child, null, null),
            Run("rectangle", child, rect, null),
            Run("existing viewport origin", child, null, () => SetViewportOrgEx(dc, 3, 4, null)),
            Run("rectangle within an existing clip", child, rect, () => IntersectClipRect(dc, 0, 0, 20, 20)),
            Run("parent's WM_ERASEBKGND returns 0", child, null, () => eraseReturn = 0),
            Run("top-level window", parent, null, () => eraseReturn = 1),
            Run("null window", IntPtr.Zero, null, null)
        };
        DestroyWindow(child);
        DestroyWindow(parent);
        Console.WriteLine(JsonSerializer.Serialize(new { childOffset = new[] { 20, 30 }, scenarios }));
    }
}
