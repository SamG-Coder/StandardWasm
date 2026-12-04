using System.Runtime.InteropServices;

namespace PinnedStructs
{
    public struct FileTime { public uint Low, High; }

    public struct SystemTime
    {
        public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
    }

    public struct Counter { public long Value; }

    // A LibraryImport stub with SetLastError = true over one `ref` struct: the generator pushes the pinned pointer,
    // then calls Marshal.SetLastSystemError(0), then __PInvoke (Microsoft.Win32.SystemEvents' User32.RegisterClassW).
    public static partial class Generated
    {
        [LibraryImport("kernel32", EntryPoint = "QueryPerformanceCounter", SetLastError = true)]
        internal static partial int QueryCounter(ref Counter counter);
    }

    public sealed class Holder
    {
        public int Before = 7;
        public SystemTime Time;
        public int After = 9;
    }

    // The stub shapes of LibraryImport and CsWin32 friendly overloads: a `ref`, `in` or `out` struct
    // parameter is pinned (`fixed (T* p = &value)`) and its pointer passed to the P/Invoke.
    public static unsafe class Stubs
    {
        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern int FileTimeToSystemTime(FileTime* fileTime, SystemTime* systemTime);

        [DllImport("kernel32.dll", ExactSpelling = true)]
        private static extern int SystemTimeToFileTime(SystemTime* systemTime, FileTime* fileTime);

        [DllImport("ucrtbase", EntryPoint = "memcpy", ExactSpelling = true)]
        private static extern void* CopyTime(SystemTime* destination, SystemTime* source, nuint count);

        internal static SystemTime* Saved;

        // `out T`, returned from inside the fixed block (no unpin store).
        public static bool ToSystemTime(FileTime* fileTime, out SystemTime systemTime)
        {
            fixed (SystemTime* pointer = &systemTime) return FileTimeToSystemTime(fileTime, pointer) != 0;
        }

        // `in T` read by the callee, with the unpin store after the call (LibraryImport's shape).
        public static bool ToFileTime(in SystemTime systemTime, FileTime* fileTime)
        {
            int result;
            fixed (SystemTime* pointer = &systemTime) result = SystemTimeToFileTime(pointer, fileTime);
            return result != 0;
        }

        // Managed writes through the location between the pin and the call are lent with it
        // (CsWin32's SystemParametersInfo(ref HIGHCONTRASTW) sets cbSize this way).
        public static bool CopyAfterWrites(ref SystemTime systemTime, SystemTime* destination)
        {
            fixed (SystemTime* pointer = &systemTime)
            {
                systemTime.DayOfWeek = 6;
                systemTime.Milliseconds = 250;
                return CopyTime(destination, pointer, (nuint)sizeof(SystemTime)) == destination;
            }
        }

        // CsWin32's `SetLastError = true` shape: the friendly overload pins and calls a wrapper that
        // clears the last error, calls its local extern function and records the error.
        public static bool ToSystemTimeChecked(FileTime* fileTime, out SystemTime systemTime)
        {
            fixed (SystemTime* pointer = &systemTime) return FileTimeToSystemTimeChecked(fileTime, pointer) != 0;
        }

        internal static int FileTimeToSystemTimeChecked(FileTime* fileTime, SystemTime* systemTime)
        {
            Marshal.SetLastSystemError(0);
            int result = LocalExternFunction(fileTime, systemTime);
            Marshal.SetLastPInvokeError(Marshal.GetLastSystemError());
            return result;

            [DllImport("kernel32.dll", ExactSpelling = true, EntryPoint = "FileTimeToSystemTime")]
            static extern int LocalExternFunction(FileTime* fileTime, SystemTime* systemTime);
        }

        // A second frame address after the pinned pointer, as Font.FromLogFont passes `&gpFont` beside its
        // pinned LOGFONT to GdipCreateFontFromLogfont.
        public static uint ToFileTimeLow(in SystemTime systemTime)
        {
            FileTime fileTime;
            fileTime.Low = 3;
            int status;
            fixed (SystemTime* pointer = &systemTime) status = SystemTimeToFileTime(pointer, &fileTime);
            return status == 0 ? 0 : fileTime.Low;
        }

        // The pointer escapes into a static: it must stay diagnosed.
        public static bool Escape(FileTime* fileTime, out SystemTime systemTime)
        {
            fixed (SystemTime* pointer = &systemTime)
            {
                Saved = pointer;
                return FileTimeToSystemTime(fileTime, pointer) != 0;
            }
        }
    }

    public static unsafe class Kernels
    {
        // 2024-02-29 13:45:30.125 UTC.
        private static FileTime Sample() => new FileTime { Low = 0x9B7D4A12, High = 0x01DA6B1E };

        private static int Digest(SystemTime t) =>
            ((((t.Year * 13 + t.Month) * 32 + t.Day) * 24 + t.Hour) * 60 + t.Minute) * 61 + t.Second + t.Milliseconds * 7 + t.DayOfWeek;

        public static int OutLocal()
        {
            FileTime fileTime = Sample();
            SystemTime systemTime;
            bool ok = Stubs.ToSystemTime(&fileTime, out systemTime);
            return (ok ? 1 : 0) + Digest(systemTime) * 2;
        }

        public static int InRoundTrip()
        {
            FileTime fileTime = Sample(), back;
            Stubs.ToSystemTime(&fileTime, out SystemTime systemTime);
            bool ok = Stubs.ToFileTime(systemTime, &back);
            return (ok ? 1 : 0) + (back.Low == fileTime.Low - fileTime.Low % 10000 ? 2 : 0) + (back.High == fileTime.High ? 4 : 0);
        }

        public static int WritesBeforeCall()
        {
            FileTime fileTime = Sample();
            Stubs.ToSystemTime(&fileTime, out SystemTime systemTime);
            SystemTime copy;
            bool copied = Stubs.CopyAfterWrites(ref systemTime, &copy);
            // The copy holds the managed writes made after the pin, and so does the location.
            return (copied ? 1 : 0) + Digest(copy) * 2 +
                (systemTime.Milliseconds == 250 && systemTime.DayOfWeek == 6 ? 1 << 30 : 0);
        }

        public static int ClassField()
        {
            var holder = new Holder();
            FileTime fileTime = Sample();
            bool ok = Stubs.ToSystemTime(&fileTime, out holder.Time);
            return (ok ? 1 : 0) + Digest(holder.Time) * 2 + (holder.Before == 7 && holder.After == 9 ? 1 << 30 : 0);
        }

        public static int ArrayElement()
        {
            var times = new SystemTime[3];
            times[2].Year = 1999;
            FileTime fileTime = Sample();
            bool ok = Stubs.ToSystemTime(&fileTime, out times[1]);
            return (ok ? 1 : 0) + Digest(times[1]) * 2 + (times[0].Year == 0 && times[2].Year == 1999 ? 1 << 30 : 0);
        }

        public static int FailurePublishes()
        {
            // An invalid month fails, and the callee writes nothing: the out value is the caller's.
            var systemTime = new SystemTime { Year = 2024, Month = 13, Day = 1 };
            FileTime fileTime = new FileTime { Low = 5, High = 6 };
            bool ok = Stubs.ToFileTime(systemTime, &fileTime);
            return (ok ? 1 : 0) + (int)fileTime.Low * 2 + (int)fileTime.High * 32 + systemTime.Month * 1024;
        }

        public static int WrapperOutLocal()
        {
            FileTime fileTime = Sample();
            bool ok = Stubs.ToSystemTimeChecked(&fileTime, out SystemTime systemTime);
            return (ok ? 1 : 0) + Digest(systemTime) * 2;
        }

        public static int WrapperFailure()
        {
            // The top bit set fails with ERROR_INVALID_PARAMETER, leaving the output untouched.
            FileTime fileTime = new FileTime { Low = 0, High = 0x80000000 };
            var systemTime = new SystemTime { Year = 1234, Month = 5 };
            bool ok = Stubs.ToSystemTimeChecked(&fileTime, out systemTime);
            return (ok ? 1 : 0) + Marshal.GetLastPInvokeError() * 2 + systemTime.Year * 1000 + systemTime.Month;
        }

        public static int FrameAddressBesidePin()
        {
            FileTime fileTime = Sample();
            Stubs.ToSystemTime(&fileTime, out SystemTime systemTime);
            return (int)(Stubs.ToFileTimeLow(systemTime) % 1000003);
        }

        public static int SetLastErrorStub()
        {
            Counter first = default, second = default;
            int ok = Generated.QueryCounter(ref first) & Generated.QueryCounter(ref second);
            return ok + (second.Value >= first.Value && first.Value > 0 ? 2 : 0) + Marshal.GetLastPInvokeError() * 4;
        }

        public static int RejectEscapedPointer()
        {
            FileTime fileTime = Sample();
            bool ok = Stubs.Escape(&fileTime, out SystemTime systemTime);
            return (ok ? 1 : 0) + systemTime.Year;
        }
    }
}
