using System;
using System.Runtime.InteropServices;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

// Stage 421 (#360, decision 0127): managed window procedures, as WinForms' NativeWindow and
// NativeWindow.WindowClass install them. A WNDPROC delegate is kept in a static field, converted with
// Marshal.GetFunctionPointerForDelegate, registered with RegisterClassW and installed with
// SetWindowLongW(GWL_WNDPROC). The procedures chain with CallWindowProcW and DefWindowProcW. The
// windows are message-only (parent HWND_MESSAGE), so no run ever shows one.
public static unsafe class WindowProcedures
{
    private const uint App = 0x8000;
    private const int WindowProcedureIndex = -4; // GWL_WNDPROC
    private const string ClassName = "StandardWasmStage421";
    private const int ClassWords = 10, ProcedureWord = 1;

    // The CLR requires the caller to keep a delegate alive while native code holds its pointer.
    // WinForms keeps its WNDPROC delegates in fields, and so does this fixture.
    private static WNDPROC classProcedure, subclassProcedure;
    private static Subclasser subclasser;
    private static nint classPointer, subclassPointer, priorPointer, module;
    private static nint first, second;

    // Every message a procedure sees: (procedure, window, message, wParam, lParam).
    private static readonly int[] log = new int[5 * 256];
    private static int logCount;

    public static int Register()
    {
        classProcedure = ClassProcedure;
        classPointer = Marshal.GetFunctionPointerForDelegate(classProcedure);
        module = GetModuleHandleW(null);
        // WNDCLASSW on x86 is ten words: style, lpfnWndProc, cbClsExtra, cbWndExtra, hInstance,
        // hIcon, hCursor, hbrBackground, lpszMenuName, lpszClassName.
        nint* type = stackalloc nint[ClassWords];
        for (int i = 0; i < ClassWords; i++) type[i] = 0;
        fixed (char* name = ClassName)
        {
            type[ProcedureWord] = classPointer;
            type[4] = module;
            type[9] = (nint)name;
            return RegisterClassW((nint)type) != 0 ? 1 : 0;
        }
    }

    // The same delegate converts to the same pointer. (C# caches a static method group's delegate,
    // so ClassProcedure converted again is the same instance too.)
    public static int SamePointer()
    {
        WNDPROC again = ClassProcedure;
        return (Marshal.GetFunctionPointerForDelegate(classProcedure) == classPointer ? 1 : 0) |
            (Marshal.GetFunctionPointerForDelegate(again) == classPointer ? 2 : 0);
    }

    // Delegates over instance methods, as NativeWindow's: two delegates get two pointers, and one
    // delegate converted twice gets one.
    public static int DistinctPointer()
    {
        WNDPROC a = new Subclasser().Procedure, b = new Subclasser().Procedure;
        nint first = Marshal.GetFunctionPointerForDelegate(a), second = Marshal.GetFunctionPointerForDelegate(b);
        int result = (first != second ? 1 : 0) | (Marshal.GetFunctionPointerForDelegate(a) == first ? 2 : 0) |
            (first != classPointer && first != 0 ? 4 : 0);
        GC.KeepAlive(a);
        GC.KeepAlive(b);
        return result;
    }

    public static int NullDelegate()
    {
        try
        {
            Marshal.GetFunctionPointerForDelegate<WNDPROC>(null);
            return 0;
        }
        catch (ArgumentNullException exception)
        {
            return exception.ParamName == "d" ? 1 : 2;
        }
    }

    // GetClassInfoW returns the registered pointer unchanged.
    public static int ClassInfoProcedure()
    {
        nint* type = stackalloc nint[ClassWords];
        fixed (char* name = ClassName)
            if (GetClassInfoW(module, (nint)name, (nint)type) == 0) return -1;
        return type[ProcedureWord] == classPointer ? 1 : 0;
    }

    // A message-only window of the registered class. Its creation messages reach ClassProcedure.
    public static int Create(int which)
    {
        nint window;
        fixed (char* name = ClassName) window = CreateWindowExW(0, (nint)name, 0, 0, 0, 0, 0, 0, -3, 0, module, 0);
        if (which == 1) first = window;
        else second = window;
        return window != 0 ? 1 : 0;
    }

    public static nint Send(int which, uint message, nint wParam, nint lParam) =>
        SendMessageW(new HWND(Window(which)), message, new WPARAM((nuint)wParam), new LPARAM(lParam)).Value;

    public static int Post(int which, uint message, nint wParam, nint lParam) =>
        PostMessageW(Window(which), message, (nuint)wParam, lParam);

    // One iteration of Application.Run's loop: remove a posted message and dispatch it.
    public static nint PumpOne()
    {
        MSG message = default;
        if (PeekMessageW(&message, 0, 0, 0, 1) == 0) return -1;
        TranslateMessage(&message);
        return DispatchMessageW(&message).Value;
    }

    // NativeWindow.AssignHandle: replace the window procedure, keeping the prior one to chain to.
    // Bit 0: the prior pointer is the class procedure; bit 1: GetWindowLongW reads the new one back.
    public static int Subclass(int which)
    {
        // An instance-method delegate, as NativeWindow's _windowProc.
        subclasser = new Subclasser();
        subclassProcedure = subclasser.Procedure;
        subclassPointer = Marshal.GetFunctionPointerForDelegate(subclassProcedure);
        priorPointer = SetWindowLongW(Window(which), WindowProcedureIndex, subclassPointer);
        return (priorPointer == classPointer ? 1 : 0) | (GetWindowLongW(Window(which), WindowProcedureIndex) == subclassPointer ? 2 : 0);
    }

    // NativeWindow.ReleaseHandle restores the prior procedure and gets its own back.
    public static int Unsubclass(int which) =>
        SetWindowLongW(Window(which), WindowProcedureIndex, priorPointer) == subclassPointer ? 1 : 0;

    // Browser-only checks (the CLR accepts both). A string parameter is not an ABI word, so the
    // generic overload is a located -2; the untyped overload has no compile-time delegate type.
    public static nint RejectTextDelegate() => Marshal.GetFunctionPointerForDelegate<TextProcedure>(Length);
    public static nint RejectUntyped() => Marshal.GetFunctionPointerForDelegate((Delegate)classProcedure);
    private static int Length(string text) => text.Length;
    private delegate int TextProcedure(string text);

    public static int LogCount() => logCount;
    public static int LogField(int entry, int field) => log[5 * entry + field];
    public static void ClearLog() => logCount = 0;

    private static nint Window(int which) => which == 1 ? first : which == 2 ? second : which;

    private static int Identify(HWND window) =>
        window.Value == first ? 1 : window.Value == second ? 2 : 0; // 0: still being created

    private static void Record(int procedure, HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        if (logCount == log.Length / 5) return;
        int at = 5 * logCount++;
        log[at] = procedure;
        log[at + 1] = Identify(window);
        log[at + 2] = (int)message;
        log[at + 3] = (int)wParam.Value;
        // A system message's lParam is often an address, which differs between hosts: record whether it is set.
        log[at + 4] = message >= App ? (int)lParam.Value : lParam.Value != 0 ? 1 : 0;
    }

    private static LRESULT ClassProcedure(HWND window, uint message, WPARAM wParam, LPARAM lParam)
    {
        Record(1, window, message, wParam, lParam);
        switch (message)
        {
            case App + 1:
                return new LRESULT((nint)wParam.Value * 2 + 1);
            case App + 2:
            {
                // A nested send from inside a procedure returns through both levels.
                nint other = Identify(window) == 1 ? second : first;
                return new LRESULT(SendMessageW(new HWND(other), App + 1, new WPARAM(wParam.Value + 1), default).Value + 100);
            }
            case App + 3:
                // Posted during a dispatch; the next PumpOne retrieves it.
                PostMessageW(window.Value, App + 1, wParam.Value + 5, 0);
                return new LRESULT(7);
            case App + 9:
                // An exception escaping a window procedure fail-fasts the CLR process. Edge traps.
                throw new InvalidOperationException("escaped window procedure");
        }
        return DefWindowProcW(window, message, wParam, lParam);
    }

    // NativeWindow-style subclass procedure: handles some messages and chains the rest to the prior one.
    private sealed class Subclasser
    {
        private int handled;

        internal LRESULT Procedure(HWND window, uint message, WPARAM wParam, LPARAM lParam)
        {
            Record(2, window, message, wParam, lParam);
            if (message == App + 4) return new LRESULT(77 + handled++);
            if (message == App + 1)
                return new LRESULT(CallWindowProcW(priorPointer, window, message, new WPARAM(wParam.Value + 10), lParam).Value + 1000);
            return CallWindowProcW(priorPointer, window, message, wParam, lParam);
        }
    }

    [DllImport("KERNEL32.dll", ExactSpelling = true)]
    private static extern nint GetModuleHandleW(char* name);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern ushort RegisterClassW(nint definition);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern int GetClassInfoW(nint module, nint name, nint output);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern nint CreateWindowExW(int extended, nint kind, nint name, uint style, int x, int y, int width,
        int height, nint parent, nint menu, nint module, nint value);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern nint SetWindowLongW(nint window, int index, nint procedure);
    [DllImport("user32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern nint GetWindowLongW(nint window, int index);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern LRESULT CallWindowProcW(nint procedure, HWND window, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern LRESULT DefWindowProcW(HWND window, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern LRESULT SendMessageW(HWND window, uint message, WPARAM wParam, LPARAM lParam);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int PostMessageW(nint window, uint message, nuint wParam, nint lParam);
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int PeekMessageW(MSG* message, nint window, uint minimum, uint maximum, uint flags);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern BOOL TranslateMessage(MSG* message);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern LRESULT DispatchMessageW(MSG* message);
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
        internal int Value => value;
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

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT
    {
        internal int x, y;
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

    [StructLayout(LayoutKind.Sequential)]
    internal struct MSG
    {
        internal nint hwnd;
        internal uint message;
        internal nuint wParam;
        internal nint lParam;
        internal uint time;
        internal POINT pt;
    }
}
