using System;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

// Stage 757: SystemEvents' hidden broadcast window, as WinForms uses it at startup.
internal static class Program
{
    private static int s_preferenceChanges; // stays 0: no broadcast reaches the window in either run
    private static int s_callbacks;

    [STAThread]
    private static int Main()
    {
        // InvokeOnEventsThread runs SystemEvents.EnsureSystemEvents(requireHandle: true), which creates the hidden
        // broadcast window (or throws ExternalException when it cannot), then posts a callback to that window. SystemEvents runs it from the window's procedure: on the CLR the window
        // belongs to the ".NET SystemEvents" thread; in the browser it belongs to this thread, so pumping this thread's
        // queue delivers it. A bounded loop waits for either (no Sleep, no wait handle).
        SystemEvents.InvokeOnEventsThread(new Action(() => Interlocked.Increment(ref s_callbacks)));
        for (int spin = 0; spin < 50_000_000 && Volatile.Read(ref s_callbacks) == 0; spin++)
        {
            while (PeekMessageW(out Msg message, IntPtr.Zero, 0, 0, 1))
            {
                TranslateMessage(ref message);
                DispatchMessageW(ref message);
            }
        }

        // A second callback reuses the same window (EnsureSystemEvents returns early) and is delivered the same way.
        SystemEvents.InvokeOnEventsThread(new Action(() => Interlocked.Add(ref s_callbacks, 100)));
        for (int spin = 0; spin < 50_000_000 && Volatile.Read(ref s_callbacks) < 100; spin++)
        {
            while (PeekMessageW(out Msg message, IntPtr.Zero, 0, 0, 1))
            {
                TranslateMessage(ref message);
                DispatchMessageW(ref message);
            }
        }
        return 1000 + Volatile.Read(ref s_callbacks) + s_preferenceChanges;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public IntPtr Hwnd;
        public uint Message;
        public UIntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int X, Y;
        public uint Private;
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessageW(out Msg message, IntPtr window, uint first, uint last, uint remove);

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TranslateMessage(ref Msg message);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr DispatchMessageW(ref Msg message);
}
