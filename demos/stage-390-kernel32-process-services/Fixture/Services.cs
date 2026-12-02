using System;
using System.Runtime.InteropServices;

namespace ProcessServicesFixture
{
    // Stage 390 (issues #274 and #329, lane E): KERNEL32 process services and OLE32 apartment
    // initialization through decision 0083 typed native imports. On the x86 CLR every call goes
    // to the real DLL. In Wasm, kernel32-host.mjs and ole-host.mjs answer them. Each case returns
    // a string of properties that hold on both, never a raw identity or clock value.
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
        private const int WaitTimeout = 0x102;

        private static string Join(params object[] values) => string.Join(",", values);
        private static ulong InterruptTime() { ulong value; Native.QueryUnbiasedInterruptTime(&value); return value; }
        private static IntPtr Event(uint flags) => Native.CreateEventExW(IntPtr.Zero, null, flags, EventAllAccess);

        // GetCurrentProcess and GetCurrentThread return the documented pseudo handles.
        public static string PseudoHandles() => Join((int)Native.GetCurrentProcess(), (int)Native.GetCurrentThread());

        // The IDs are nonzero, stable, and name different objects.
        public static string Identities()
        {
            uint process = Native.GetCurrentProcessId(), thread = Native.GetCurrentThreadId();
            return Join(process != 0, thread != 0, process != thread,
                process == Native.GetCurrentProcessId(), thread == Native.GetCurrentThreadId());
        }

        // Both clocks are monotonic, and a 20 ms Sleep advances the interrupt time by at least 10 ms.
        public static string Clocks()
        {
            ulong ticks = Native.GetTickCount64(), time = InterruptTime();
            Native.Sleep(20);
            ulong after = InterruptTime();
            return Join(Native.GetTickCount64() >= ticks, after >= time + 100000, Native.QueryUnbiasedInterruptTime(&time));
        }

        // A UTC SYSTEMTIME with fields in range and the weekday its date has.
        public static string SystemTimeFields()
        {
            SystemTime time;
            Native.GetSystemTime(&time);
            int y = time.Year, m = time.Month;
            if (m < 3) { y--; m += 12; }
            // Zeller's congruence, shifted so that 0 is Sunday as in SYSTEMTIME.
            int weekday = (time.Day + 13 * (m + 1) / 5 + y + y / 4 - y / 100 + y / 400 + 6) % 7;
            return Join(time.Year >= 2026, time.Month >= 1 && time.Month <= 12, time.Day >= 1 && time.Day <= 31,
                time.Hour < 24, time.Minute < 60, time.Second < 60, time.Milliseconds < 1000, time.DayOfWeek == weekday);
        }

        // The previous mode comes back, an undefined bit is ERROR_INVALID_PARAMETER and changes
        // nothing, and a null output pointer is allowed.
        public static string ThreadErrorMode()
        {
            uint initial, previous;
            int set = Native.SetThreadErrorMode(1, &initial);
            int invalid = Native.SetThreadErrorMode(4, &previous);
            int error = Marshal.GetLastWin32Error();
            int restore = Native.SetThreadErrorMode(initial, &previous);
            int quiet = Native.SetThreadErrorMode(initial, null);
            return Join(initial, set, invalid, error, restore, previous, quiet);
        }

        // A critical section is recursive for its owning thread.
        public static string CriticalSections()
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
            return "entered";
        }

        // Nobody else can wake the sleeper: it times out with ERROR_TIMEOUT and holds the
        // critical section again at its old depth.
        public static string ConditionVariableTimeout()
        {
            CriticalSection section;
            ConditionVariable variable;
            variable.Pointer = (IntPtr)1;
            Native.InitializeConditionVariable(&variable);
            Native.InitializeCriticalSection(&section);
            Native.EnterCriticalSection(&section);
            Native.EnterCriticalSection(&section);
            Native.WakeConditionVariable(&variable);
            ulong before = InterruptTime();
            int slept = Native.SleepConditionVariableCS(&variable, &section, 20);
            int error = Marshal.GetLastWin32Error();
            bool waited = InterruptTime() >= before + 100000;
            Native.LeaveCriticalSection(&section);
            Native.LeaveCriticalSection(&section);
            Native.DeleteCriticalSection(&section);
            return Join((long)variable.Pointer, slept, error, waited);
        }

        // An auto-reset event releases one wait and resets itself.
        public static string AutoResetEvent()
        {
            IntPtr handle = Event(0);
            int before = Native.WaitForSingleObject(handle, 0);
            int set = Native.SetEvent(handle);
            int first = Native.WaitForSingleObject(handle, 0);
            int second = Native.WaitForSingleObject(handle, 0);
            int initial = Native.WaitForSingleObject(Event(InitialSet), 0);
            return Join(handle != IntPtr.Zero, before, set, first, second, initial, Native.CloseHandle(handle));
        }

        // A manual-reset event stays signaled until ResetEvent.
        public static string ManualResetEvent()
        {
            IntPtr handle = Event(ManualReset | InitialSet);
            int first = Native.WaitForSingleObject(handle, 0), second = Native.WaitForSingleObject(handle, 0);
            int reset = Native.ResetEvent(handle);
            int after = Native.WaitForSingleObject(handle, 0);
            return Join(first, second, reset, after, Native.CloseHandle(handle));
        }

        // A finite wait on an unsignaled event lets its time pass, then times out.
        public static string TimedWait()
        {
            IntPtr handle = Event(0);
            ulong before = InterruptTime();
            int result = Native.WaitForSingleObject(handle, 20);
            bool waited = InterruptTime() >= before + 100000;
            return Join(result, waited, Native.CloseHandle(handle));
        }

        // WaitAny returns the lowest signaled index; WaitAll needs every handle signaled.
        public static string MultipleObjects()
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
            return Join(any, all, allSet, afterAll, none, error);
        }

        // Invalid handles and flags fail with the documented errors.
        public static string HandleErrors()
        {
            IntPtr handle = Event(0);
            int closed = Native.CloseHandle(handle);
            int again = Native.CloseHandle(handle);
            int againError = Marshal.GetLastWin32Error();
            int set = Native.SetEvent(handle);
            int setError = Marshal.GetLastWin32Error();
            int wait = Native.WaitForSingleObject(handle, 0);
            int waitError = Marshal.GetLastWin32Error();
            int process = Native.SetEvent(Native.GetCurrentProcess());
            int processError = Marshal.GetLastWin32Error();
            int processWait = Native.WaitForSingleObject(Native.GetCurrentProcess(), 0);
            IntPtr flags = Event(4);
            int flagsError = Marshal.GetLastWin32Error();
            int pseudo = Native.CloseHandle(Native.GetCurrentThread());
            return Join(closed, again, againError, set, setError, wait, waitError, process, processError, processWait,
                (int)flags, flagsError, pseudo);
        }

        // In the [STAThread] apartment the runtime already initialized COM, so OleInitialize
        // reports S_FALSE, nests, and refuses a reserved pointer.
        public static string OleSingleThreaded()
        {
            int first = Native.OleInitialize(IntPtr.Zero);
            int second = Native.OleInitialize(IntPtr.Zero);
            int reserved = Native.OleInitialize((IntPtr)4);
            Native.OleUninitialize();
            Native.OleUninitialize();
            int again = Native.OleInitialize(IntPtr.Zero);
            Native.OleUninitialize();
            return Join(first, second, reserved, again);
        }

        // The main thread's managed ID and the GC's oldest generation (CoreLib InternalCalls).
        public static string RuntimeIdentity() => Join(Environment.CurrentManagedThreadId, GC.MaxGeneration);

        // In the multithreaded apartment OLE cannot initialize.
        public static string OleMultithreaded() => Join(Native.OleInitialize(IntPtr.Zero));
    }
}
