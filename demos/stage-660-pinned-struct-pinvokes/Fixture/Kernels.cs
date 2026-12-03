using System.Runtime.InteropServices;

namespace PinnedStructs
{
    public struct FileTime { public uint Low, High; }

    public struct SystemTime
    {
        public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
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
            FileTime fileTime = Sample(), result;
            Stubs.ToSystemTime(&fileTime, out SystemTime systemTime);
            SystemTime copy;
            bool copied = Stubs.CopyAfterWrites(ref systemTime, &copy);
            bool ok = Stubs.ToFileTime(copy, &result);
            // The copy holds the managed writes made after the pin.
            return (copied ? 1 : 0) + (ok ? 2 : 0) + Digest(copy) * 4 + (int)(result.Low % 1000) * 8 +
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

        public static int RejectEscapedPointer()
        {
            FileTime fileTime = Sample();
            bool ok = Stubs.Escape(&fileTime, out SystemTime systemTime);
            return (ok ? 1 : 0) + systemTime.Year;
        }
    }
}
