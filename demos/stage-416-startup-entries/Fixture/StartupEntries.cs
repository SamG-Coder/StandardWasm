using System;
using System.Runtime.InteropServices;
using System.Threading;

// Stage 416 (lane E of #329, decision 0142): native entries WinForms startup reaches near Program.Main.
// - Environment.ProcessorCount (QCall Environment_GetProcessorCount) and Thread.IsBackground
//   (QCalls ThreadNative_GetIsBackground and ThreadNative_SetIsBackground) through CoreLib's own bodies.
// - KERNEL32 GetCPInfo, OLE32 PropVariantClear and SHLWAPI SHAutoComplete as ordinary P/Invokes.
// Each export forwards one operation; the oracle and the Edge replay drive them in a fixed script.
public static unsafe class StartupEntries
{
    [DllImport("KERNEL32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int GetCPInfo(uint codePage, byte* info);
    [DllImport("OLE32.dll", ExactSpelling = true)]
    private static extern int PropVariantClear(byte* variant);
    [DllImport("SHLWAPI.dll", ExactSpelling = true)]
    private static extern int SHAutoComplete(nint window, uint flags);

    public static int SavedError() => Marshal.GetLastPInvokeError();
    public static void SetSavedError(int error) => Marshal.SetLastPInvokeError(error);

    public static int ProcessorCount() => Environment.ProcessorCount;

    // The current thread's IsBackground: initial value, after setting true, after setting false, as bits.
    public static int Background()
    {
        Thread thread = Thread.CurrentThread;
        int bits = thread.IsBackground ? 1 : 0;
        thread.IsBackground = true;
        bits |= thread.IsBackground ? 2 : 0;
        thread.IsBackground = false;
        return bits | (thread.IsBackground ? 4 : 0);
    }

    // GetCPInfo: the BOOL result, MaxCharSize * 0x10, DefaultChar[0] * 0x100, DefaultChar[1] * 0x10000,
    // and 0x1000000 when any lead-byte range is set. The buffer starts filled with 0xCC.
    public static int CodePage(int codePage)
    {
        byte* info = stackalloc byte[20];
        for (int i = 0; i < 20; i++) info[i] = 0xcc;
        int result = GetCPInfo((uint)codePage, info);
        if (result == 0) return 0;
        bool lead = false;
        for (int i = 6; i < 18; i++) if (info[i] != 0) lead = true;
        return 1 | info[0] << 4 | info[4] << 8 | info[5] << 16 | (lead ? 0x1000000 : 0);
    }

    // PropVariantClear on a 16-byte PROPVARIANT with type vt and payload 0x11223344_55667788. The low 16
    // bits are the HRESULT's low half, bit 16 is set when the HRESULT is negative, and bit 17 when all 16
    // bytes are zero afterwards.
    public static int ClearVariant(int vt)
    {
        byte* variant = stackalloc byte[16];
        for (int i = 0; i < 16; i++) variant[i] = (byte)(0x80 + i);
        *(ushort*)variant = (ushort)vt;
        *(uint*)(variant + 8) = 0x55667788;
        *(uint*)(variant + 12) = 0x11223344;
        int hr = PropVariantClear(variant);
        bool zero = true;
        for (int i = 0; i < 16; i++) if (variant[i] != 0) zero = false;
        return (hr & 0xffff) | (hr < 0 ? 0x10000 : 0) | (zero ? 0x20000 : 0);
    }

    public static int ClearNullVariant() => PropVariantClear(null);

    public static int AutoComplete(nint window, int flags) => SHAutoComplete(window, (uint)flags);
}
