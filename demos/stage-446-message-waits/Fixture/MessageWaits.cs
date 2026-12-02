using System.Runtime.InteropServices;
using Windows.Win32.Foundation;

// Stage 446 (#329 lane C3): the waits WinForms' message loops use, with WinForms' CsWin32 shapes.
// ComponentManager.FPushMessageLoop calls WaitMessage once PeekMessage(PM_NOREMOVE) finds nothing;
// Control.WaitForWaitHandle calls MsgWaitForMultipleObjectsEx with one handle. GetQueueStatus is the
// observer for the queue's wake and change bits that both waits depend on.
public static unsafe class MessageWaits
{
    public static int WaitForMessage() => WaitMessage().Value;

    // At most two handles; a larger count passes only the first two entries, which Windows never reads
    // when it rejects the count.
    public static uint WaitForInput(uint count, nint first, nint second, uint timeout, uint mask, uint flags)
    {
        HANDLE* handles = stackalloc HANDLE[2];
        handles[0] = new HANDLE(first);
        handles[1] = new HANDLE(second);
        return MsgWaitForMultipleObjectsEx(count, count == 0 ? null : handles, timeout, mask, flags);
    }

    public static uint QueueStatus(uint flags) => GetQueueStatus(flags);

    // Events through the entry CoreLib uses, so the launch host's kernel32 handle table owns them.
    public static nint CreateWaitEvent(int manual, int initial) =>
        CreateEventExW(null, null, (manual != 0 ? 1u : 0u) | (initial != 0 ? 2u : 0u), 0x1F0003).Value;
    public static int SignalWaitEvent(nint handle) => SetEvent(new HANDLE(handle)).Value;
    public static int CloseWaitEvent(nint handle) => CloseHandle(new HANDLE(handle)).Value;

    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL WaitMessage();
    [DllImport("USER32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern uint MsgWaitForMultipleObjectsEx(uint count, HANDLE* handles, uint milliseconds, uint wakeMask, uint flags);
    [DllImport("USER32.dll", ExactSpelling = true)]
    private static extern uint GetQueueStatus(uint flags);
    [DllImport("KERNEL32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern HANDLE CreateEventExW(void* attributes, char* name, uint flags, uint access);
    [DllImport("KERNEL32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL SetEvent(HANDLE handle);
    [DllImport("KERNEL32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern BOOL CloseHandle(HANDLE handle);
}

namespace Windows.Win32.Foundation
{
    internal readonly struct HANDLE
    {
        internal readonly nint Value;
        internal HANDLE(nint value) => Value = value;
    }
}
