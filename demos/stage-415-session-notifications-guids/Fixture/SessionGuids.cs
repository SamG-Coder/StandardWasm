using System.Runtime.InteropServices;

// Stage 415 (#274, lane E of #329, decision 0129): WTSAPI32 session-notification registration, which
// WinForms (SystemEvents) unregisters on its windows, and OLE32 CoCreateGuid, which Guid.NewGuid uses on
// Windows. Each export forwards one call; the saved P/Invoke error carries the call's last error. The
// oracle and the Edge replay drive them on hidden windows.
public static unsafe class SessionGuids
{
    [DllImport("WTSAPI32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int WTSRegisterSessionNotification(nint window, int flags);
    [DllImport("WTSAPI32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int WTSUnRegisterSessionNotification(nint window);
    [DllImport("OLE32.dll", ExactSpelling = true)]
    private static extern int CoCreateGuid(GuidBytes* guid);

    [StructLayout(LayoutKind.Sequential)]
    private struct GuidBytes
    {
        public uint A;
        public ushort B, C;
        public byte D0, D1, D2, D3, D4, D5, D6, D7;
    }

    public static int SavedError() => Marshal.GetLastPInvokeError();
    public static void SetSavedError(int error) => Marshal.SetLastPInvokeError(error);
    public static int Register(nint window, int flags) => WTSRegisterSessionNotification(window, flags);
    public static int Unregister(nint window) => WTSUnRegisterSessionNotification(window);

    // A fresh GUID's shape: the HRESULT in the low byte, the version nibble (Data3's top 4 bits) times
    // 0x100 and the variant (Data4[0]'s top 2 bits) times 0x1000. Values themselves are random.
    public static int NewGuidShape()
    {
        GuidBytes guid;
        int result = CoCreateGuid(&guid);
        return (result & 0xff) | (guid.C >> 12) << 8 | (guid.D0 >> 6) << 12;
    }

    // Two GUIDs differ, and a null output is E_INVALIDARG.
    public static int DistinctAndNull()
    {
        GuidBytes first, second;
        CoCreateGuid(&first);
        CoCreateGuid(&second);
        bool same = first.A == second.A && first.B == second.B && first.C == second.C && first.D0 == second.D0 &&
            first.D7 == second.D7 && first.D3 == second.D3;
        return (same ? 0 : 1) | (CoCreateGuid(null) == unchecked((int)0x80070057) ? 2 : 0);
    }
}
