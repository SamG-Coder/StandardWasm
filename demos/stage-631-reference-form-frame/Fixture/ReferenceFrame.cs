using System;
using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;

// Stage 631 (#329, lane C3b): the Stage 72 reference app's first frame, rebuilt on raw Win32 the way
// WinForms builds it. ReferenceForm is a Form holding a TableLayoutPanel with two Labels, a TextBox and a
// Button (recorded/reference-frame.win-x86.json has the real app's window tree and client pixels). The
// fixture creates the same tree with the same geometry and styles:
//   * the form and the panel are guest classes that fill their background with SystemColors.Control
//     (GDI FillRect, as WinForms' PaintBackColor does);
//   * the labels are owner-drawn statics that paint through a 32-bpp buffer (OptimizedDoubleBuffer):
//     background fill, then TextRenderer's DrawTextExW with its glyph-overhang margins;
//   * the TextBox is comctl32 v6's EDIT with WS_EX_CLIENTEDGE and WinForms' font;
//   * the button is an owner-drawn BUTTON painted through a buffer: the parent's background
//     (DrawThemeParentBackground), the themed push button in its defaulted state, then the text.
// Show() shows the form; its activation focuses the TextBox, as WinForms' Form does. Capture() reads the
// form's client pixels back. The log records the show's activation, focus, update rectangles, erases and
// paints (the edit is subclassed until Show returns). EditValue repaints the focused TextBox with text,
// and EditText draws DT_EDITCONTROL cases on a memory DC. InitStep names the last step reached, for a trap.
public static unsafe class ReferenceFrame
{
    private static WNDPROC formProcedure, panelProcedure, labelProcedure, buttonProcedure, editProcedure;
    private static nint editOriginal;
    // (window, message, wParam) entries: 1 the form, 2 the edit (subclassed), for the messages that order
    // the first frame's painting.
    private static readonly int[] log = new int[3 * 256];
    private static int logCount;
    private static void Append(int window, uint message, nint wParam)
    {
        if (logCount >= 256) return;
        log[3 * logCount] = window; log[3 * logCount + 1] = (int)message; log[3 * logCount + 2] = (int)wParam;
        logCount++;
    }
    private static bool Logged(uint message) => message == 0x0006 || message == 0x0007 || message == 0x0008 || message == 0x000f ||
        message == 0x0014 || message == 0x0085 || message == 0x0018 || message == 0x0318;
    private static nint module, font, controlBrush;
    private static nint form, panel, prompt, edit, button, preview;
    private static readonly int[] runs = new int[2 * 32768];
    private static int runCount;
    private static int step;
    // TextRenderer's glyph-overhang padding for Segoe UI 9 pt: DRAWTEXTPARAMS left and right margins of 3.
    private const int TextMargin = 3;
    // The labels' TextFormatFlags: TextBoxControl | WordBreak (DT_EDITCONTROL | DT_WORDBREAK), top left.
    private const int LabelFlags = 0x2010;
    // The button's: TextBoxControl | WordBreak | HorizontalCenter, drawn into the text rectangle WinForms'
    // button layout computes for "Apply" in a 75 x 25 button, (3, 5)-(71, 25). These were matched to the
    // recorded frame, which the oracle checks pixel for pixel.
    private const int ButtonFlags = 0x2011, ButtonTextLeft = 3, ButtonTextTop = 5, ButtonTextRight = 71, ButtonTextBottom = 25;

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


    private static int Register(string name, nint procedure)
    {
        nint* type = stackalloc nint[10];
        for (int i = 0; i < 10; i++) type[i] = 0;
        type[0] = 8;                        // CS_DBLCLKS
        type[1] = procedure;
        type[4] = module;
        type[6] = LoadCursorW(0, 32512);
        fixed (char* chars = name)
        {
            type[9] = (nint)chars;
            return RegisterClassW((nint)type);
        }
    }

    public static int Init()
    {
        step = 1;
        if (ActivateCommonControls6() == 0) return -2;
        step = 2;
        module = GetModuleHandleW(null);
        formProcedure = FormProcedure;
        panelProcedure = PanelProcedure;
        labelProcedure = LabelProcedure;
        buttonProcedure = ButtonProcedure;
        if (Register("StandardWasmStage631Form", Marshal.GetFunctionPointerForDelegate(formProcedure)) == 0) return 0;
        if (Register("StandardWasmStage631Panel", Marshal.GetFunctionPointerForDelegate(panelProcedure)) == 0) return 0;
        if (Register("StandardWasmStage631Label", Marshal.GetFunctionPointerForDelegate(labelProcedure)) == 0) return 0;
        if (Register("StandardWasmStage631Button", Marshal.GetFunctionPointerForDelegate(buttonProcedure)) == 0) return 0;
        step = 3;
        controlBrush = CreateSolidBrush(0xf0f0f0);
        // WinForms' default font, Segoe UI 9 pt at 96 dpi: lfHeight -12, DEFAULT_CHARSET.
        int* logfont = stackalloc int[23];
        for (int i = 0; i < 23; i++) logfont[i] = 0;
        logfont[0] = -12;
        logfont[4] = 400;
        ((byte*)logfont)[23] = 1;
        char* face = (char*)(logfont + 7);
        string name = "Segoe UI";
        for (int i = 0; i < name.Length; i++) face[i] = name[i];
        font = CreateFontIndirectW((nint)logfont);
        return 1;
    }

    private static nint Create(int exStyle, string kind, string text, int style, int x, int y, int width, int height, nint parent)
    {
        fixed (char* className = kind)
        fixed (char* caption = text)
            return CreateWindowExW(exStyle, (nint)className, (nint)caption, (uint)style, x, y, width, height, parent, 0, module, 0);
    }

    // The recorded tree (styles without WS_VISIBLE until shown; rectangles relative to the form's client).
    public static int Build()
    {
        step = 4;
        form = Create(0x50100, "StandardWasmStage631Form", "StandardWasm WinForms Reference", 0x06CF0000, 100, 100, 376, 183, 0);
        if (form == 0) return 0;
        step = 5;
        panel = Create(0x10000, "StandardWasmStage631Panel", "", 0x56010000, 0, 0, 360, 144, form);
        prompt = Create(0, "StandardWasmStage631Label", "Name", 0x5600000D, 15, 12, 39, 15, panel);
        edit = Create(0x200, "EDIT", "", 0x560100C0, 15, 30, 249, 23, panel);
        button = Create(0, "StandardWasmStage631Button", "Apply", 0x5601000B, 270, 30, 75, 25, panel);
        preview = Create(0, "StandardWasmStage631Label", "Ready", 0x5600000D, 15, 58, 39, 15, panel);
        if (panel == 0 || prompt == 0 || edit == 0 || button == 0 || preview == 0) return 0;
        step = 6;
        editProcedure = EditProcedure;
        editOriginal = SetWindowLongW(edit, -4, Marshal.GetFunctionPointerForDelegate(editProcedure));
        SendMessageW(new HWND(edit), 0x0030, new WPARAM((nuint)font), new LPARAM(0));
        // WinForms' TextBoxBase sets both margins to 0 (EM_SETMARGINS, EC_LEFTMARGIN | EC_RIGHTMARGIN).
        SendMessageW(new HWND(edit), 0x00d3, new WPARAM(3), new LPARAM(0));
        return 1;
    }

    // ShowWindow(SW_SHOW), then the queue is pumped empty. The form's activation focuses the TextBox.
    public static int Show()
    {
        step = 7;
        int result = ShowWindow(form, 5);
        step = 8;
        Pump();
        // The subclass logs only the first frame: an error inside a guest window procedure cannot carry its
        // message out, so later operations run on the plain EDIT.
        SetWindowLongW(edit, -4, editOriginal);
        return result;
    }

    public static int Pump()
    {
        int* message = stackalloc int[7];
        int count = 0;
        while (count < 500 && PeekMessageW(message, 0, 0, 0, 1) != 0)
        {
            count++;
            TranslateMessage(message);
            DispatchMessageW(message);
        }
        return count;
    }

    private static void FillBackground(nint hwnd, nint dc)
    {
        RECT* client = stackalloc RECT[1];
        GetClientRect(new HWND(hwnd), client);
        FillRect(dc, (nint)client, controlBrush);
    }

    // WM_ERASEBKGND and WM_PRINTCLIENT (DrawThemeParentBackground) fill the background; WM_PAINT validates.
    private static LRESULT Container(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        if (message == 0x0014) { FillBackground(hwnd.Value, (nint)wParam.Value); return new LRESULT(1); }
        if (message == 0x0318) { FillBackground(hwnd.Value, (nint)wParam.Value); return new LRESULT(0); }
        if (message == 0x000f)
        {
            PAINTSTRUCT* paint = stackalloc PAINTSTRUCT[1];
            BeginPaint(hwnd, paint);
            EndPaint(hwnd, paint);
            return new LRESULT(0);
        }
        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    // The update rectangles of the edit (tag 3) and the form (tag 5).
    private static void LogUpdate()
    {
        RECT* rect = stackalloc RECT[1];
        int any = GetUpdateRect(new HWND(edit), rect, new BOOL(0)).Value;
        Append(3, (uint)(any != 0 ? rect->left | rect->top << 16 : -1), any != 0 ? (nint)(rect->right | rect->bottom << 16) : 0);
        any = GetUpdateRect(new HWND(form), rect, new BOOL(0)).Value;
        Append(5, (uint)(any != 0 ? rect->left | rect->top << 16 : -1), any != 0 ? (nint)(rect->right | rect->bottom << 16) : 0);
    }

    // Stage 633: while closing, the window-lifetime messages each of the six windows receives, as (window,
    // message, wParam) with windows numbered as the recorded tree (0 the form, 1 the panel, 2 "Name", 3 the
    // TextBox, 4 Apply, 5 the preview) and wParam kept for flags only (0 for the focus messages' HWNDs).
    // Messages the app sends itself (WinForms' TextBox asks EM_GETMODIFY and EM_GETSEL on WM_DESTROY) are
    // outside the set.
    private static bool closing;
    private static bool Lifetime(uint message) => message == 0x0010 || message == 0x0090 || message == 0x0046 || message == 0x0047 ||
        message == 0x0281 || message == 0x0282 || message == 0x0002 || message == 0x0082 || message == 0x0006 || message == 0x0086 ||
        message == 0x0007 || message == 0x0008 || message == 0x001c || message == 0x0018;
    private static void LogClosing(nint hwnd, uint message, WPARAM wParam)
    {
        if (!closing || !Lifetime(message)) return;
        int index = hwnd == form ? 0 : hwnd == panel ? 1 : hwnd == prompt ? 2 : hwnd == edit ? 3 : hwnd == button ? 4 : hwnd == preview ? 5 : -1;
        Append(index, message, message == 0x0007 || message == 0x0008 ? 0 : (nint)wParam.Value);
    }

    private static LRESULT EditProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        LogClosing(hwnd.Value, message, wParam);
        if (Logged(message) && !closing) Append(2, message, message == 0x0018 ? (nint)wParam.Value : 0);
        return CallWindowProcW(editOriginal, hwnd, message, wParam, lParam);
    }

    private static LRESULT FormProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        LogClosing(hwnd.Value, message, wParam);
        if (Logged(message) && !closing) Append(1, message, message == 0x0006 || message == 0x0018 ? (nint)(wParam.Value & 0xffff) : 0);
        // WinForms' application context ends the message loop when the main form's handle is destroyed.
        if (message == 0x0002) PostQuitMessage(0);
        // WM_ACTIVATE: WinForms' Form focuses its active control, the TextBox.
        if (message == 0x0006 && (wParam.Value & 0xffff) != 0)
        {
            // The edit's update rectangle before and after it takes the focus (entries tagged 3).
            step = 10;
            LogUpdate();
            SetFocus(edit);
            LogUpdate();
            step = 11;
            return new LRESULT(0);
        }
        return Container(hwnd, message, wParam, lParam);
    }

    private static LRESULT PanelProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        LogClosing(hwnd.Value, message, wParam);
        return Container(hwnd, message, wParam, lParam);
    }

    // Paints through a 32-bpp top-down DIB section the size of the client area, as WinForms'
    // BufferedGraphics does, then copies it onto the paint DC.
    private static void Buffered(HWND hwnd, int kind)
    {
        step = 20 + kind;
        PAINTSTRUCT* paint = stackalloc PAINTSTRUCT[1];
        HDC target = BeginPaint(hwnd, paint);
        RECT* client = stackalloc RECT[1];
        GetClientRect(hwnd, client);
        int width = client->right, height = client->bottom;
        int* header = stackalloc int[10];
        for (int i = 0; i < 10; i++) header[i] = 0;
        header[0] = 40; header[1] = width; header[2] = -height; header[3] = 1 | (32 << 16);
        void* bits;
        nint dc = CreateCompatibleDC(target.Value);
        nint section = CreateDIBSection(target.Value, header, 0, &bits, 0, 0);
        nint previous = SelectObject(dc, section);
        step = 30 + kind;
        if (kind == 0) PaintLabel(hwnd.Value, dc, client);
        else PaintButton(hwnd.Value, dc, client);
        step = 40 + kind;
        BitBlt(target.Value, 0, 0, width, height, dc, 0, 0, 0x00cc0020);
        SelectObject(dc, previous);
        DeleteObject(section);
        DeleteDC(dc);
        EndPaint(hwnd, paint);
    }

    private static void DrawText(nint hwnd, nint dc, RECT* rect, int flags)
    {
        char* text = stackalloc char[64];
        step = 50;
        int length = GetWindowTextW(hwnd, text, 64);
        step = 51;
        nint old = SelectObject(dc, font);
        SetTextColor(dc, 0);
        SetBkMode(dc, 1);
        int* parameters = stackalloc int[5];
        parameters[0] = 20; parameters[1] = 0; parameters[2] = TextMargin; parameters[3] = TextMargin; parameters[4] = 0;
        step = 52;
        DrawTextExW(dc, text, length, rect, flags, parameters);
        step = 53;
        SelectObject(dc, old);
    }

    private static void PaintLabel(nint hwnd, nint dc, RECT* client)
    {
        FillRect(dc, (nint)client, controlBrush);
        DrawText(hwnd, dc, client, LabelFlags);
    }

    private static void PaintButton(nint hwnd, nint dc, RECT* client)
    {
        step = 60;
        DrawThemeParentBackground(hwnd, dc, client);
        step = 61;
        nint theme;
        fixed (char* name = "Button") theme = OpenThemeData(hwnd, name);
        step = 62;
        DrawThemeBackground(theme, dc, 1, 5, client, null);
        step = 63;
        CloseThemeData(theme);
        RECT* text = stackalloc RECT[1];
        text->left = ButtonTextLeft; text->top = ButtonTextTop; text->right = ButtonTextRight; text->bottom = ButtonTextBottom;
        DrawText(hwnd, dc, text, ButtonFlags);
    }

    private static LRESULT LabelProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        LogClosing(hwnd.Value, message, wParam);
        if (message == 0x0014) return new LRESULT(1);
        if (message == 0x000f) { Buffered(hwnd, 0); return new LRESULT(0); }
        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    // WinForms' Button on a click (Stage 632): WM_LBUTTONDOWN focuses it and captures the mouse, WM_LBUTTONUP
    // releases the capture and raises Click, whose handler sets the preview label's text; the AutoSize label
    // then takes the width WinForms measured for "Hello, Ada" (recorded: 62 pixels) and repaints. The
    // button keeps its defaulted look (no mouse-move was posted, and focus cues stay hidden after a click).
    private static LRESULT ButtonProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        LogClosing(hwnd.Value, message, wParam);
        if (message == 0x0014) return new LRESULT(1);
        if (message == 0x000f) { Buffered(hwnd, 1); return new LRESULT(0); }
        if (message == 0x0201)
        {
            step = 70;
            SetFocus(hwnd.Value);
            step = 71;
            SetCapture(hwnd.Value);
            step = 72;
            InvalidateRect(hwnd, null, new BOOL(1));
            return new LRESULT(0);
        }
        if (message == 0x0202)
        {
            step = 73;
            ReleaseCapture();
            step = 74;
            InvalidateRect(hwnd, null, new BOOL(1));
            step = 75;
            fixed (char* text = "Hello, Ada") SendMessageW(new HWND(preview), 0x000c, new WPARAM(0), new LPARAM((nint)text));
            step = 76;
            SetWindowPos(preview, 0, 0, 0, 62, 15, 0x0016); // SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE
            step = 77;
            InvalidateRect(new HWND(preview), null, new BOOL(1));
            step = 78;
            return new LRESULT(0);
        }
        return DefWindowProcW(hwnd, message, wParam, lParam);
    }

    // Stage 401's interaction inputs, posted to the app's own windows and then pumped: WM_CHAR 'A' 'd' 'a'
    // to the TextBox, and WM_LBUTTONDOWN/UP at the Apply button's centre.
    public static int Type()
    {
        foreach (char c in "Ada") PostMessageW(edit, 0x0102, c, 0);
        return Pump();
    }

    // Stage 401's third step (Stage 633): WM_CLOSE posted to the form; DefWindowProc destroys it, and the
    // loop runs until the WM_QUIT the form's WM_DESTROY posts. Returns WM_QUIT's exit code, or -1 if the
    // loop never saw it.
    public static int Close()
    {
        editOriginal = SetWindowLongW(edit, -4, Marshal.GetFunctionPointerForDelegate(editProcedure));
        logCount = 0;
        closing = true;
        PostMessageW(form, 0x0010, 0, 0);
        int* message = stackalloc int[7];
        int result = -1;
        for (int count = 0; count < 500 && PeekMessageW(message, 0, 0, 0, 1) != 0; count++)
        {
            if (message[1] == 0x0012) { result = message[2]; break; }   // WM_QUIT
            TranslateMessage(message);
            DispatchMessageW(message);
        }
        closing = false;
        return result;
    }

    // Which of the six windows still exist: bit i for window i (numbered as the close log).
    public static int Alive()
    {
        nint[] all = { form, panel, prompt, edit, button, preview };
        int mask = 0;
        for (int i = 0; i < all.Length; i++) if (IsWindow(all[i]) != 0) mask |= 1 << i;
        return mask;
    }

    public static int Click()
    {
        nint point = (25 / 2 << 16) | (75 / 2);
        PostMessageW(button, 0x0201, 1, point);
        PostMessageW(button, 0x0202, 0, point);
        return Pump();
    }

    // The form's client pixels through GetDC and BitBlt into a 32-bpp bitmap prefilled with 0x5A5A5A5A,
    // as the recording hook reads them. Returns their hash; the pixels stay, as runs, for PixelCount/PixelAt.
    public static int Capture()
    {
        step = 9;
        RECT* client = stackalloc RECT[1];
        GetClientRect(new HWND(form), client);
        int width = client->right, height = client->bottom;
        HDC source = GetDC(new HWND(form));
        nint dc = CreateCompatibleDC(0);
        int* header = stackalloc int[10];
        for (int i = 0; i < 10; i++) header[i] = 0;
        header[0] = 40; header[1] = width; header[2] = -height; header[3] = 1 | (32 << 16);
        void* bits;
        nint bitmap = CreateDIBSection(dc, header, 0, &bits, 0, 0);
        nint previous = SelectObject(dc, bitmap);
        for (int i = 0; i < width * height; i++) ((int*)bits)[i] = 0x5a5a5a5a;
        int hash = BitBlt(dc, 0, 0, width, height, source.Value, 0, 0, 0x00cc0020);
        ReleaseDC(new HWND(form), source);
        GdiFlush();
        runCount = 0;
        for (int i = 0; i < width * height; i++)
        {
            int value = ((int*)bits)[i];
            hash = hash * 31 + value;
            if (runCount > 0 && runs[2 * runCount - 2] == value) runs[2 * runCount - 1]++;
            else if (runCount < runs.Length / 2) { runs[2 * runCount] = value; runs[2 * runCount + 1] = 1; runCount++; }
        }
        SelectObject(dc, previous);
        DeleteObject(bitmap);
        DeleteDC(dc);
        return hash;
    }

    // DT_EDITCONTROL cases (TextRenderer's TextBoxControl), drawn with DrawTextExW in WinForms' font on a
    // 140 x 80 32-bpp memory DC filled with 0xFFF0F0F0, the rectangle's top left at (5, 5).
    private static readonly string[] editTexts = { "Name", "Hello world again", "Supercalifragilistic", "Supercalifragilistic word",
        "ab Supercalifragilistic x", "WWWWW", "iiii mmmm", "abc  defghijklmnop", "Line one\nLine two\nLine three", "Hello world", "", "x yyyyyyyyyyyyyyy z" };
    // Returns the result * 1000 + uiLengthDrawn; with calc, a hash of the DT_CALCRECT rectangle instead.
    // The pixels stay, as runs, for PixelCount/PixelAt.
    public static int EditText(int text, int width, int height, int flags, int margin, int calc)
    {
        int* header = stackalloc int[10];
        for (int i = 0; i < 10; i++) header[i] = 0;
        header[0] = 40; header[1] = 140; header[2] = -80; header[3] = 1 | (32 << 16);
        void* bits;
        nint dc = CreateCompatibleDC(0);
        nint section = CreateDIBSection(dc, header, 0, &bits, 0, 0);
        nint previous = SelectObject(dc, section);
        for (int i = 0; i < 140 * 80; i++) ((int*)bits)[i] = unchecked((int)0xfff0f0f0);
        nint old = SelectObject(dc, font);
        SetBkMode(dc, 1);
        RECT* rect = stackalloc RECT[1];
        rect->left = 5; rect->top = 5; rect->right = 5 + width; rect->bottom = 5 + height;
        int* parameters = stackalloc int[5];
        parameters[0] = 20; parameters[1] = 0; parameters[2] = margin; parameters[3] = margin; parameters[4] = -1;
        int result;
        fixed (char* chars = editTexts[text])
            result = DrawTextExW(dc, chars, editTexts[text].Length, rect, flags | 0x2000 | (calc != 0 ? 0x400 : 0), parameters);
        if (calc != 0) result = ((result * 31 + rect->left) * 31 + rect->top) * 31 + rect->right * 7 + rect->bottom;
        else result = result * 1000 + parameters[4];
        SelectObject(dc, old);
        GdiFlush();
        runCount = 0;
        for (int i = 0; i < 140 * 80; i++)
        {
            int value = ((int*)bits)[i];
            if (runCount > 0 && runs[2 * runCount - 2] == value) runs[2 * runCount - 1]++;
            else if (runCount < runs.Length / 2) { runs[2 * runCount] = value; runs[2 * runCount + 1] = 1; runCount++; }
        }
        SelectObject(dc, previous);
        DeleteObject(section);
        DeleteDC(dc);
        return result;
    }

    // Sets the focused TextBox's text, then repaints it (InvalidateRect and UpdateWindow), so
    // its WM_PAINT runs with the focus.
    private static readonly string[] editValues = { "Ada", "Hello, world" };
    public static int EditValue(int text)
    {
        int result;
        fixed (char* value = editValues[text])
            result = (int)SendMessageW(new HWND(edit), 0x000c, new WPARAM(0), new LPARAM((nint)value)).Value;
        InvalidateRect(new HWND(edit), null, new BOOL(1));
        UpdateWindow(edit);
        return result;
    }

    public static int Destroy() => DestroyWindow(new HWND(form)).Value;
    public static int InitStep() => step;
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
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern ushort RegisterClassW(nint definition);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern nint CreateWindowExW(int extended, nint kind, nint name, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint module, nint value);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern LRESULT DefWindowProcW(HWND window, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)] private static extern LRESULT SendMessageW(HWND window, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)] private static extern BOOL DestroyWindow(HWND hwnd);
    [DllImport("user32")] private static extern int ShowWindow(nint hwnd, int command);
    [DllImport("user32")] private static extern nint SetFocus(nint hwnd);
    [DllImport("user32")] private static extern nint SetCapture(nint hwnd);
    [DllImport("user32")] private static extern void PostQuitMessage(int code);
    [DllImport("user32")] private static extern int IsWindow(nint hwnd);
    [DllImport("user32")] private static extern int ReleaseCapture();
    // The compiler's named PostMessageW import takes CsWin32's shape (Stage 326).
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern int PostMessageW(nint hwnd, uint message, nuint wParam, nint lParam);
    [DllImport("user32")] private static extern int SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)] private static extern nint SetWindowLongW(nint window, int index, nint value);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern LRESULT CallWindowProcW(nint procedure, HWND window, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("user32")] private static extern int GetWindowTextW(nint hwnd, char* text, int count);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern BOOL GetClientRect(HWND hwnd, RECT* rect);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern BOOL GetUpdateRect(HWND hwnd, RECT* rect, BOOL erase);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern BOOL InvalidateRect(HWND hwnd, RECT* rect, BOOL erase);
    [DllImport("user32")] private static extern int UpdateWindow(nint hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern HDC BeginPaint(HWND hwnd, PAINTSTRUCT* paint);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern BOOL EndPaint(HWND hwnd, PAINTSTRUCT* paint);
    [DllImport("user32")] private static extern int PeekMessageW(int* message, nint hwnd, int first, int last, int remove);
    [DllImport("user32")] private static extern int TranslateMessage(int* message);
    [DllImport("user32")] private static extern nint DispatchMessageW(int* message);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern HDC GetDC(HWND hwnd);
    [DllImport("USER32.dll", ExactSpelling = true)] private static extern int ReleaseDC(HWND hwnd, HDC dc);
    [DllImport("user32")] private static extern nint LoadCursorW(nint instance, nint name);
    [DllImport("user32")] private static extern int FillRect(nint dc, nint rect, nint brush);
    [DllImport("user32")] private static extern int DrawTextExW(nint dc, char* text, int count, RECT* rect, int format, int* parameters);
    [DllImport("uxtheme")] private static extern nint OpenThemeData(nint window, char* classList);
    [DllImport("uxtheme")] private static extern int CloseThemeData(nint theme);
    [DllImport("uxtheme")] private static extern int DrawThemeBackground(nint theme, nint dc, int part, int state, RECT* rect, RECT* clip);
    [DllImport("uxtheme")] private static extern int DrawThemeParentBackground(nint window, nint dc, RECT* rect);
    [DllImport("gdi32")] private static extern nint CreateFontIndirectW(nint logfont);
    [DllImport("gdi32")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32")] private static extern nint CreateDIBSection(nint dc, int* info, int usage, void** bits, nint section, int offset);
    [DllImport("gdi32")] private static extern nint SelectObject(nint dc, nint value);
    [DllImport("gdi32")] private static extern nint CreateSolidBrush(int color);
    [DllImport("gdi32")] private static extern int DeleteObject(nint value);
    [DllImport("gdi32")] private static extern int DeleteDC(nint dc);
    [DllImport("gdi32")] private static extern int GdiFlush();
    [DllImport("gdi32")] private static extern int SetTextColor(nint dc, int color);
    [DllImport("gdi32")] private static extern int SetBkMode(nint dc, int mode);
    [DllImport("gdi32")] private static extern int BitBlt(nint dc, int x, int y, int width, int height, nint source, int sx, int sy, int rop);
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
