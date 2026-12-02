using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace DelegateTargetShapes
{
    // CoreLib's LowLevelLock: a static Func<object, bool> over an open static method, created by the
    // type initializer (ldnull; ldftn; newobj; stsfld) and called during a spin wait.
    internal sealed class SpinLock
    {
        private static readonly Func<object, bool> s_tryAcquire = new Func<object, bool>(TryAcquireCallback);
        private int _state;
        private int _attempts;

        private static bool TryAcquireCallback(object state)
        {
            var self = (SpinLock)state;
            self._attempts++;
            if (self._state != 0) return false;
            self._state = 1;
            return true;
        }

        internal int Spin(int limit)
        {
            for (int i = 0; i < limit; i++)
                if (s_tryAcquire(this)) return i;
            return -1;
        }

        internal void Release() => _state = 0;
        internal int Attempts => _attempts;
    }

    // System.Private.Windows.GdiPlus' PInvokeGdiPlus: off Windows its type initializer creates a
    // DllImportResolver lambda (ldsfld <>9; ldftn; newobj) for NativeLibrary.SetDllImportResolver; on
    // Windows it skips straight to initialization. The fixture keeps the resolver in a field instead of
    // registering it, because SetDllImportResolver's ConditionalWeakTable is a separate, located blocker.
    internal static class GdiPlusLike
    {
        internal static readonly int Token;
        private static DllImportResolver s_resolver;

        static GdiPlusLike()
        {
            if (!OperatingSystem.IsWindows())
                s_resolver = (name, assembly, path) => name == "gdiplus.dll" ? (IntPtr)1 : IntPtr.Zero;
            Token = Initialize() + (s_resolver is null ? 0 : 1);
        }

        private static int Initialize() => 42;
    }

    public static class Kernels
    {
        public static long LowLevelLockShape()
        {
            var first = new SpinLock();
            long acquired = first.Spin(3);
            long contended = first.Spin(4);
            first.Release();
            long again = first.Spin(2);
            return acquired * 1000 + (contended + 10) * 100 + again * 10 + first.Attempts;
        }

        // Boolean results in Func<..., bool>, from cached lambdas and static methods.
        public static long BooleanFuncs()
        {
            Func<int, bool> even = n => (n & 1) == 0;
            Func<object, bool> isText = value => value is string;
            Func<bool> always = Always;
            int count = 0;
            for (int i = 0; i < 9; i++) if (even(i)) count++;
            return count * 100 + (isText("a") ? 10 : 0) + (isText(3) ? 5 : 0) + (always() ? 1 : 0);
        }

        private static bool Always() => true;

        // DllImportResolver's (string, Assembly, DllImportSearchPath?) shape, invoked directly.
        public static long ResolverShape()
        {
            DllImportResolver resolver = (name, assembly, path) =>
                (IntPtr)(name.Length + (assembly is null ? 0 : 1000) + (path.HasValue ? (int)path.Value : 7));
            return (long)resolver("gdiplus.dll", null, DllImportSearchPath.System32) * 100000 +
                (long)resolver("x", null, null);
        }

        public static long GdiPlusInitializerShape() => GdiPlusLike.Token;
    }
}
