using System;
using System.Runtime.InteropServices;

namespace ProcessServicesFixture
{
    // Stage 390 (issues #274 and #329, lane E, decision 0113): KERNEL32 process services and OLE32
    // apartment initialization through decision 0083 typed native imports. On the x86 CLR every
    // call goes to the real DLL. In Wasm, kernel32-host.mjs and ole-host.mjs answer them. Each
    // case returns observations that hold on both systems, never a raw identity or clock value,
    // packed into one long: up to six fields of -100..899 (see Pack), booleans as bit masks.
    [StructLayout(LayoutKind.Sequential)]
    public struct SystemTime
    {
        public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
    }

    // Opaque to the caller: 24 bytes on x86.
    [StructLayout(LayoutKind.Sequential)]
    public struct CriticalSection
    {
        public IntPtr DebugInfo;
        public int LockCount, RecursionCount;
        public IntPtr OwningThread, LockSemaphore, SpinCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ConditionVariable { public IntPtr Pointer; }

    // CsWin32-style one-word wrappers (decision 0107): each crosses as its single field.
    public struct BOOL { public int Value; }
    public struct HANDLE { public IntPtr Value; }
    public struct HRESULT { public int Value; }

    static unsafe class Wrapped
    {
        [DllImport("kernel32", EntryPoint = "GetCurrentProcess")] public static extern HANDLE GetCurrentProcess();
        [DllImport("kernel32", EntryPoint = "CloseHandle")] public static extern BOOL CloseHandle(HANDLE handle);
        [DllImport("ole32", EntryPoint = "OleInitialize")] public static extern HRESULT OleInitialize(void* reserved);
    }

    static unsafe class Native
    {
        [DllImport("kernel32")] public static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32")] public static extern IntPtr GetCurrentThread();
        [DllImport("kernel32")] public static extern uint GetCurrentProcessId();
        [DllImport("kernel32")] public static extern uint GetCurrentThreadId();
        [DllImport("kernel32")] public static extern ulong GetTickCount64();
        [DllImport("kernel32")] public static extern int QueryUnbiasedInterruptTime(ulong* time);
        [DllImport("kernel32")] public static extern void GetSystemTime(SystemTime* time);
        [DllImport("kernel32", SetLastError = true)] public static extern int SetThreadErrorMode(uint mode, uint* previous);
        [DllImport("kernel32")] public static extern void InitializeCriticalSection(CriticalSection* section);
        [DllImport("kernel32")] public static extern void EnterCriticalSection(CriticalSection* section);
        [DllImport("kernel32")] public static extern void LeaveCriticalSection(CriticalSection* section);
        [DllImport("kernel32")] public static extern void DeleteCriticalSection(CriticalSection* section);
        [DllImport("kernel32")] public static extern void InitializeConditionVariable(ConditionVariable* variable);
        [DllImport("kernel32")] public static extern void WakeConditionVariable(ConditionVariable* variable);
        [DllImport("kernel32", SetLastError = true)]
        public static extern int SleepConditionVariableCS(ConditionVariable* variable, CriticalSection* section, int milliseconds);
        [DllImport("kernel32", SetLastError = true)]
        public static extern IntPtr CreateEventExW(IntPtr attributes, ushort* name, uint flags, uint access);
        [DllImport("kernel32", SetLastError = true)] public static extern int SetEvent(IntPtr handle);
        [DllImport("kernel32", SetLastError = true)] public static extern int ResetEvent(IntPtr handle);
        [DllImport("kernel32", SetLastError = true)] public static extern int CloseHandle(IntPtr handle);
        [DllImport("kernel32", SetLastError = true)] public static extern int WaitForSingleObject(IntPtr handle, int milliseconds);
        [DllImport("kernel32", SetLastError = true)]
        public static extern int WaitForMultipleObjects(int count, IntPtr* handles, int all, int milliseconds);
        [DllImport("kernel32")] public static extern void Sleep(uint milliseconds);
        [DllImport("ole32")] public static extern int OleInitialize(IntPtr reserved);
        [DllImport("ole32")] public static extern void OleUninitialize();
    }

    public static unsafe class Services
    {
        private const uint EventAllAccess = 0x1F0003, ManualReset = 1, InitialSet = 2;

        // Appends one field of -100..899 as three decimal digits.
        private static long Pack(long packed, int value) => packed * 1000 + value + 100;
        private static int Bit(bool value, int position) => value ? 1 << position : 0;
        // The 64-bit outputs live in stackalloc memory: the compiler does not yet take the native
        // address of a ulong local (status -1 at the conv.u, reported on #329).
        private static ulong InterruptTime() { ulong* value = stackalloc ulong[1]; Native.QueryUnbiasedInterruptTime(value); return *value; }
        private static IntPtr Event(uint flags) => Native.CreateEventExW(IntPtr.Zero, null, flags, EventAllAccess);

        // GetCurrentProcess and GetCurrentThread return the documented pseudo handles.
        public static long PseudoHandles() => Pack(Pack(0, (int)Native.GetCurrentProcess()), (int)Native.GetCurrentThread());

        // The IDs are nonzero, stable, and name different objects.
        public static long Identities()
        {
            uint process = Native.GetCurrentProcessId(), thread = Native.GetCurrentThreadId();
            return Bit(process != 0, 0) | Bit(thread != 0, 1) | Bit(process != thread, 2) |
                Bit(process == Native.GetCurrentProcessId(), 3) | Bit(thread == Native.GetCurrentThreadId(), 4);
        }

        // Both clocks are monotonic, and a 20 ms Sleep advances the interrupt time by at least 10 ms.
        public static long Clocks()
        {
            ulong ticks = Native.GetTickCount64(), time = InterruptTime();
            Native.Sleep(20);
            ulong after = InterruptTime();
            return Pack(Bit(Native.GetTickCount64() >= ticks, 0) | Bit(after >= time + 100000, 1) | Bit(InterruptTime() >= after, 2),
                QueryResult());
        }

        // The BOOL QueryUnbiasedInterruptTime returns.
        private static int QueryResult() { ulong* value = stackalloc ulong[1]; return Native.QueryUnbiasedInterruptTime(value); }

        // A UTC SYSTEMTIME with fields in range and the weekday its date has.
        public static long SystemTimeFields()
        {
            SystemTime time;
            Native.GetSystemTime(&time);
            int y = time.Year, m = time.Month;
            if (m < 3) { y--; m += 12; }
            // Zeller's congruence, shifted so that 0 is Sunday as in SYSTEMTIME.
            int weekday = (time.Day + 13 * (m + 1) / 5 + y + y / 4 - y / 100 + y / 400 + 6) % 7;
            return Bit(time.Year >= 2026, 0) | Bit(time.Month >= 1 && time.Month <= 12, 1) | Bit(time.Day >= 1 && time.Day <= 31, 2) |
                Bit(time.Hour < 24, 3) | Bit(time.Minute < 60, 4) | Bit(time.Second < 60, 5) | Bit(time.Milliseconds < 1000, 6) |
                Bit(time.DayOfWeek == weekday, 7);
        }

        // The previous mode comes back, an undefined bit is ERROR_INVALID_PARAMETER and changes
        // nothing, and a null output pointer is allowed.
        public static long ThreadErrorMode()
        {
            uint initial, previous;
            int set = Native.SetThreadErrorMode(1, &initial);
            int invalid = Native.SetThreadErrorMode(4, &previous);
            int error = Marshal.GetLastWin32Error();
            int restore = Native.SetThreadErrorMode(initial, &previous);
            int quiet = Native.SetThreadErrorMode(initial, null);
            return Pack(Pack(Pack(Pack(0, (int)initial), set | invalid << 1 | restore << 2 | quiet << 3), error), (int)previous);
        }

        // A critical section is recursive for its owning thread.
        public static long CriticalSections()
        {
            CriticalSection section;
            Native.InitializeCriticalSection(&section);
            Native.EnterCriticalSection(&section);
            Native.EnterCriticalSection(&section);
            Native.LeaveCriticalSection(&section);
            Native.LeaveCriticalSection(&section);
            Native.EnterCriticalSection(&section);
            Native.LeaveCriticalSection(&section);
            Native.DeleteCriticalSection(&section);
            return 1;
        }

        // Nobody else can wake the sleeper: it times out with ERROR_TIMEOUT (1460) and holds the
        // critical section again at its old depth.
        public static long ConditionVariableTimeout()
        {
            // Both live in stackalloc memory: a method with both as address-taken struct locals is
            // a method-level -2 in the compiler today (reported on #329).
            CriticalSection* section = stackalloc CriticalSection[1];
            ConditionVariable* variable = stackalloc ConditionVariable[1];
            variable->Pointer = (IntPtr)1;
            Native.InitializeConditionVariable(variable);
            Native.InitializeCriticalSection(section);
            Native.EnterCriticalSection(section);
            Native.EnterCriticalSection(section);
            Native.WakeConditionVariable(variable);
            ulong before = InterruptTime();
            int slept = Native.SleepConditionVariableCS(variable, section, 20);
            int error = Marshal.GetLastWin32Error();
            bool waited = InterruptTime() >= before + 100000;
            Native.LeaveCriticalSection(section);
            Native.LeaveCriticalSection(section);
            Native.DeleteCriticalSection(section);
            return Pack(Pack(Pack(Pack(Pack(0, (int)variable->Pointer), slept), error / 10), error % 10), waited ? 1 : 0);
        }

        // An auto-reset event releases one wait and resets itself.
        public static long AutoResetEvent()
        {
            IntPtr handle = Event(0);
            int before = Native.WaitForSingleObject(handle, 0);
            int set = Native.SetEvent(handle);
            int first = Native.WaitForSingleObject(handle, 0);
            int second = Native.WaitForSingleObject(handle, 0);
            int initial = Native.WaitForSingleObject(Event(InitialSet), 0);
            int closed = Native.CloseHandle(handle);
            return Pack(Pack(Pack(Pack(Pack(0, Bit(handle != IntPtr.Zero, 0) | set << 1 | closed << 2), before), first), second), initial);
        }

        // A manual-reset event stays signaled until ResetEvent.
        public static long ManualResetEvent()
        {
            IntPtr handle = Event(ManualReset | InitialSet);
            int first = Native.WaitForSingleObject(handle, 0), second = Native.WaitForSingleObject(handle, 0);
            int reset = Native.ResetEvent(handle);
            int after = Native.WaitForSingleObject(handle, 0);
            return Pack(Pack(Pack(Pack(Pack(0, first), second), reset), after), Native.CloseHandle(handle));
        }

        // A finite wait on an unsignaled event lets its time pass, then times out.
        public static long TimedWait()
        {
            IntPtr handle = Event(0);
            ulong before = InterruptTime();
            int result = Native.WaitForSingleObject(handle, 20);
            bool waited = InterruptTime() >= before + 100000;
            return Pack(Pack(Pack(0, result), waited ? 1 : 0), Native.CloseHandle(handle));
        }

        // WaitAny returns the lowest signaled index; WaitAll needs every handle signaled.
        public static long MultipleObjects()
        {
            IntPtr* handles = stackalloc IntPtr[3];
            handles[0] = Event(0);
            handles[1] = Event(ManualReset | InitialSet);
            handles[2] = Event(InitialSet);
            int any = Native.WaitForMultipleObjects(3, handles, 0, 0);
            int all = Native.WaitForMultipleObjects(3, handles, 1, 0);
            Native.SetEvent(handles[0]);
            int allSet = Native.WaitForMultipleObjects(3, handles, 1, 0);
            // WaitAll consumed both auto-reset events; the manual one stays signaled.
            int afterAll = Native.WaitForMultipleObjects(3, handles, 0, 0);
            int none = Native.WaitForMultipleObjects(0, handles, 0, 0);
            int error = Marshal.GetLastWin32Error();
            for (int i = 0; i < 3; i++) Native.CloseHandle(handles[i]);
            return Pack(Pack(Pack(Pack(Pack(Pack(0, any), all), allSet), afterAll), none), error);
        }

        // A closed handle fails CloseHandle, SetEvent and waits with ERROR_INVALID_HANDLE.
        public static long ClosedHandle()
        {
            IntPtr handle = Event(0);
            int closed = Native.CloseHandle(handle);
            int again = Native.CloseHandle(handle);
            int againError = Marshal.GetLastWin32Error();
            int set = Native.SetEvent(handle);
            int setError = Marshal.GetLastWin32Error();
            int wait = Native.WaitForSingleObject(handle, 0);
            int waitError = Marshal.GetLastWin32Error();
            return Pack(Pack(Pack(Pack(Pack(0, closed | again << 1 | set << 2), againError), setError), wait), waitError);
        }

        // A handle of the wrong type, undefined flags, and closing a pseudo handle.
        public static long WrongHandles()
        {
            int process = Native.SetEvent(Native.GetCurrentProcess());
            int processError = Marshal.GetLastWin32Error();
            int processWait = Native.WaitForSingleObject(Native.GetCurrentProcess(), 0);
            IntPtr flags = Event(4);
            int flagsError = Marshal.GetLastWin32Error();
            int pseudo = Native.CloseHandle(Native.GetCurrentThread());
            return Pack(Pack(Pack(Pack(Pack(0, process | pseudo << 1), processError), processWait), (int)flags), flagsError);
        }

        // In the [STAThread] apartment the runtime already initialized COM. OleInitialize nests,
        // and balanced uninitialization starts over.
        public static long OleSingleThreaded()
        {
            int first = Native.OleInitialize(IntPtr.Zero);
            int second = Native.OleInitialize(IntPtr.Zero);
            Native.OleUninitialize();
            Native.OleUninitialize();
            int again = Native.OleInitialize(IntPtr.Zero);
            Native.OleUninitialize();
            return Pack(Pack(Pack(0, first), second), again);
        }

        // A reserved pointer is E_INVALIDARG.
        public static int OleReserved() => Native.OleInitialize((IntPtr)4);

        // In the multithreaded apartment OLE cannot initialize.
        public static int OleMultithreaded() => Native.OleInitialize(IntPtr.Zero);

        // The same registry entries serve wrapper-typed declarations (decision 0107).
        public static long WrapperDeclarations()
        {
            HANDLE process = Wrapped.GetCurrentProcess();
            HANDLE handle;
            handle.Value = Event(0);
            int closed = Wrapped.CloseHandle(handle).Value;
            int again = Wrapped.CloseHandle(handle).Value;
            int first = Wrapped.OleInitialize(null).Value;
            int second = Wrapped.OleInitialize(null).Value;
            Native.OleUninitialize();
            Native.OleUninitialize();
            return Pack(Pack(Pack(Pack(Pack(0, (int)process.Value), closed), again), first), second);
        }

        // The main thread's managed ID and the GC's oldest generation (CoreLib InternalCalls).
        public static long RuntimeIdentity() => Pack(Pack(0, Environment.CurrentManagedThreadId), GC.MaxGeneration);
    }
}
