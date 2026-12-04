using System.Reflection;
using System.Runtime.InteropServices;

namespace WinFormsReference;

// Stage 852 (#232, lane C3b): the paint path of Stage 72's ReferenceForm, without Application.Run. The app builds the
// unchanged form (Form, TableLayoutPanel, two Labels, TextBox, Button), shows it, which creates every control's
// window, and pumps the queue once, which delivers WM_PAINT to the form and its children. It then reads the form's
// client pixels through GetDC, BitBlt and GetDIBits, the same way Stage 631's frame hook recorded the real app on
// Windows x86. The exit code compares the two:
//   0                       every pixel (alpha included) and every child window rectangle and text match;
//   8 * pixels + windows    the number of differing pixels, and of child windows whose rectangle or text differ;
//   -1                      the recorded frame's size differs from the form's client area.
// No console: WinForms doesn't load System.Console, so the exit code carries the result.
internal static unsafe class Program
{
    [STAThread]
    private static int Main()
    {
        ApplicationConfiguration.Initialize();
        using var form = new ReferenceForm();
        form.Show();
        Application.DoEvents();

        string recorded = ReadRecording();
        int* client = stackalloc int[4];
        GetClientRect(form.Handle, client);
        int width = client[2], height = client[3];
        int[] expected = ExpandRuns(recorded, width, height);
        if (expected.Length == 0) return -1;

        int[] actual = Capture(form.Handle, width, height);
        int pixels = 0;
        for (int i = 0; i < actual.Length; i++)
            if (actual[i] != expected[i]) pixels++;
        return 8 * pixels + WindowDifferences(form.Handle, recorded);
    }

    private static string ReadRecording()
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("reference-frame.json")
            ?? throw new InvalidOperationException("The recorded frame resource is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    // The recording's client "runs" ([value, count] pairs) as pixels, or an empty array when its size is not width x height.
    private static int[] ExpandRuns(string recorded, int width, int height)
    {
        int client = recorded.IndexOf("\"client\":{", StringComparison.Ordinal);
        if (Number(recorded, "\"width\":", client) != width || Number(recorded, "\"height\":", client) != height)
            return Array.Empty<int>();
        int at = recorded.IndexOf("\"runs\":[", client, StringComparison.Ordinal) + 8;
        var pixels = new int[width * height];
        int filled = 0;
        while (recorded[at] != ']')
        {
            int value = ParseInt(recorded, ref at);
            at++;
            int count = ParseInt(recorded, ref at);
            if (recorded[at] == ',') at++;
            if (filled + count > pixels.Length) return Array.Empty<int>();
            for (int i = 0; i < count; i++) pixels[filled++] = value;
        }
        return filled == pixels.Length ? pixels : Array.Empty<int>();
    }

    private static int Number(string text, string key, int from)
    {
        int at = text.IndexOf(key, from, StringComparison.Ordinal) + key.Length;
        return ParseInt(text, ref at);
    }

    private static int ParseInt(string text, ref int at)
    {
        bool negative = text[at] == '-';
        if (negative) at++;
        long value = 0;
        while (at < text.Length && text[at] >= '0' && text[at] <= '9') value = value * 10 + (text[at++] - '0');
        return (int)(negative ? -value : value);
    }

    // The children of the form's first child (the TableLayoutPanel), top of the z-order first, as the hook lists them:
    // each one whose rectangle (relative to the form's client area) or text differs from the recording counts once.
    private static int WindowDifferences(nint form, string recorded)
    {
        nint panel = GetWindow(form, 5);
        if (panel == 0) return 7;
        int* origin = stackalloc int[2];
        origin[0] = 0; origin[1] = 0;
        ClientToScreen(form, origin);
        int differences = 0, index = 0;
        int search = recorded.IndexOf("\"depth\":2", StringComparison.Ordinal);
        char* text = stackalloc char[256];
        int* rect = stackalloc int[4];
        for (nint child = GetWindow(panel, 5); child != 0; child = GetWindow(child, 2), index++)
        {
            if (search < 0) { differences++; continue; }
            int length = GetWindowTextW(child, text, 256);
            string name = new string(text, 0, length);
            int textAt = recorded.IndexOf("\"text\":\"", search, StringComparison.Ordinal) + 8;
            string recordedName = recorded.Substring(textAt, recorded.IndexOf('"', textAt) - textAt);
            GetWindowRect(child, rect);
            int at = recorded.IndexOf("\"rect\":[", search, StringComparison.Ordinal) + 8;
            bool same = name == recordedName;
            for (int i = 0; i < 4; i++)
            {
                int value = ParseInt(recorded, ref at);
                at++;
                same &= value == rect[i] - origin[i % 2];
            }
            if (!same) differences++;
            search = recorded.IndexOf("\"depth\":2", at, StringComparison.Ordinal);
        }
        if (search >= 0) differences++;
        return Math.Min(differences, 7);
    }

    // The window DC's pixels through BitBlt into a 32-bpp top-down DIB prefilled with 0x5A5A5A5A, alpha included.
    private static int[] Capture(nint hwnd, int width, int height)
    {
        nint source = GetDC(hwnd);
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
        var pixels = new int[width * height];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = ((int*)bits)[i];
        SelectObject(dc, previous);
        DeleteObject(bitmap);
        DeleteDC(dc);
        return pixels;
    }

    [DllImport("user32")] private static extern int ClientToScreen(nint hwnd, int* point);
    [DllImport("user32")] private static extern int GetClientRect(nint hwnd, int* rect);
    [DllImport("user32")] private static extern int GetWindowRect(nint hwnd, int* rect);
    [DllImport("user32")] private static extern nint GetWindow(nint hwnd, int command);
    [DllImport("user32")] private static extern int GetWindowTextW(nint hwnd, char* text, int count);
    [DllImport("user32")] private static extern nint GetDC(nint hwnd);
    [DllImport("user32")] private static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateDIBSection(nint dc, int* info, int usage, void** bits, nint section, int offset);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint value);
    [DllImport("gdi32")] private static extern int DeleteObject(nint value);
    [DllImport("gdi32")] private static extern int DeleteDC(nint dc);
    [DllImport("gdi32")] private static extern int BitBlt(nint dc, int x, int y, int width, int height, nint source, int sx, int sy, int rop);
    [DllImport("gdi32")] private static extern int GdiFlush();
}
