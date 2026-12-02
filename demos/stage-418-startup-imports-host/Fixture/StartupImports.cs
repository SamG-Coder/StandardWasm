using System.Runtime.InteropServices;

// Stage 418 (lane E of #329, decision 0150): native entries the unchanged WinForms reference app binds
// before its first idle (lane F's Stage 401 capture) that no launch registry answered. Each export forwards
// one probe; the oracle and the Edge replay drive them in a fixed script. GUIDs are 16-byte buffers filled
// from the hex in Guid's string order, so the fixture needs no System.Guid parsing.
public static unsafe class StartupImports
{
    [DllImport("KERNEL32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern int SetConsoleCtrlHandler(nint handler, int add);
    [DllImport("KERNEL32.dll", ExactSpelling = true)]
    private static extern void GetStartupInfoW(byte* info);
    [DllImport("OLE32.dll", ExactSpelling = true)]
    private static extern int CoCreateInstance(byte* clsid, nint outer, uint context, byte* iid, nint* result);
    [DllImport("OLEAUT32.dll", ExactSpelling = true)]
    private static extern int LoadRegTypeLib(byte* library, ushort major, ushort minor, uint lcid, nint* result);
    [DllImport("OLEACC.dll", ExactSpelling = true)]
    private static extern int CreateStdAccessibleObject(nint window, int objectId, byte* iid, nint* result);
    [DllImport("OLEACC.dll", ExactSpelling = true)]
    private static extern nint LresultFromObject(byte* iid, nint wParam, nint unknown);
    [DllImport("UIAutomationCore.dll", ExactSpelling = true)]
    private static extern int UiaClientsAreListening();
    [DllImport("UIAutomationCore.dll", ExactSpelling = true)]
    private static extern int UiaRaiseAutomationEvent(nint provider, int eventId);

    public static int SavedError() => Marshal.GetLastPInvokeError();
    public static void SetSavedError(int error) => Marshal.SetLastPInvokeError(error);

    public static int ConsoleCtrlHandler(int handler, int add) => SetConsoleCtrlHandler(handler, add);

    // STARTUPINFOW (68 bytes on x86): cb, the dwFlags show-window bit (STARTF_USESHOWWINDOW) times 0x100,
    // wShowWindow when that bit is set times 0x1000, and bits 0x100000, 0x200000 and 0x400000 when
    // lpReserved, cbReserved2 and lpReserved2 are zero. The buffer starts filled with 0xCC.
    public static int StartupInfo()
    {
        byte* info = stackalloc byte[72];
        for (int i = 0; i < 72; i++) info[i] = 0xcc;
        GetStartupInfoW(info);
        int cb = *(int*)info, flags = *(int*)(info + 44);
        int show = *(ushort*)(info + 48);
        int reserved = (*(int*)(info + 4) == 0 ? 1 : 0) | (*(ushort*)(info + 50) == 0 ? 2 : 0) | (*(int*)(info + 52) == 0 ? 4 : 0);
        return cb | (flags & 1) << 8 | ((flags & 1) != 0 ? show << 12 : 0) | reserved << 20;
    }

    // GUID bytes in memory order from its 32 hex digits as Guid prints them (Data1-Data2-Data3 little-endian).
    private static void Guid(byte* target, string hex)
    {
        for (int i = 0; i < 16; i++)
        {
            int value = Hex(hex[2 * i]) * 16 + Hex(hex[2 * i + 1]);
            int at = i < 4 ? 3 - i : i < 6 ? 9 - i : i < 8 ? 13 - i : i;
            target[at] = (byte)value;
        }
    }

    private static int Hex(char c) => c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;

    // The probed identifiers. 1: CLSID_NULL / GUID_NULL, which Windows never registers. 0: a GUID generated
    // for Stage 418, used only with a null output, which Windows rejects before any registry lookup.
    private static string Probe(int which) => which == 0 ? "7c3f0b1e5a2d4e8f9b6a1c2d3e4f5a6b" : "00000000000000000000000000000000";

    // CoCreateInstance(clsid, NULL, CLSCTX_INPROC_SERVER, IID_IUnknown, &result): the HRESULT, with bit
    // 0x1000 flipped when the output pointer was cleared; withOutput 0 passes a null output.
    public static int CreateInstance(int which, int withOutput)
    {
        byte* id = stackalloc byte[16];
        byte* iid = stackalloc byte[16];
        Guid(id, Probe(which));
        Guid(iid, "0000000000000000c000000000000046");
        nint result = 0x5555;
        int hr = CoCreateInstance(id, 0, 1, iid, withOutput != 0 ? &result : null);
        return withOutput != 0 && result == 0 ? hr ^ 0x1000 : hr;
    }

    // LoadRegTypeLib(library, 1, 0, LOCALE_NEUTRAL, &result): the HRESULT, with 0x1000 flipped when the
    // output was cleared; withOutput 0 passes a null output.
    public static int RegTypeLib(int which, int withOutput)
    {
        byte* id = stackalloc byte[16];
        Guid(id, Probe(which));
        nint result = 0x5555;
        int hr = LoadRegTypeLib(id, 1, 0, 0, withOutput != 0 ? &result : null);
        return withOutput != 0 && result == 0 ? hr ^ 0x1000 : hr;
    }

    // CreateStdAccessibleObject(window, OBJID_CLIENT, IID_IAccessible, &result).
    public static int StdAccessible(nint window, int withOutput)
    {
        byte* iid = stackalloc byte[16];
        Guid(iid, "618736e03c3d11cf810c00aa00389b71");
        nint result = 0x5555;
        int hr = CreateStdAccessibleObject(window, -4, iid, withOutput != 0 ? &result : null);
        return withOutput != 0 && result == 0 ? hr ^ 0x1000 : hr;
    }

    // LresultFromObject(IID_IAccessible, 0, NULL).
    public static int LresultOfNull()
    {
        byte* iid = stackalloc byte[16];
        Guid(iid, "618736e03c3d11cf810c00aa00389b71");
        return (int)LresultFromObject(iid, 0, 0);
    }

    public static int ClientsListening() => UiaClientsAreListening();

    // UiaRaiseAutomationEvent(NULL, UIA_AutomationFocusChangedEventId).
    public static int RaiseOnNull() => UiaRaiseAutomationEvent(0, 20005);
}
