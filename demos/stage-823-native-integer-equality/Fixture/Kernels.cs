using System;
using System.Collections.Generic;

namespace NativeIntegerEqualityFixture
{
    // Stage 823 (#232, swarm G4; GenericEqualityComparer<nuint>.Equals on the Stage 852 paint path, reached through
    // Dictionary.TryGetValue from WinForms' PropertyStore). IntPtr and UIntPtr instance members are called two ways:
    // directly on a native-word cell (EqualityComparer<T>.Default, Dictionary<TKey, ...> keys, `a.Equals(b)`), and on
    // the boxed struct (`object.Equals`, which calls Equals(nint) or Equals(nuint) on its own `this`). Each kernel
    // that mixes both forms compiles both receivers of the same method in one module.
    public static class Kernels
    {
        public static int UIntPtrComparer()
        {
            var comparer = EqualityComparer<UIntPtr>.Default;
            return (comparer.Equals((UIntPtr)5, (UIntPtr)5) ? 1 : 0) + (comparer.Equals((UIntPtr)5, (UIntPtr)6) ? 10 : 0);
        }

        public static int IntPtrComparer()
        {
            var comparer = EqualityComparer<IntPtr>.Default;
            return (comparer.Equals((IntPtr)(-3), (IntPtr)(-3)) ? 1 : 0) + (comparer.Equals((IntPtr)3, (IntPtr)(-3)) ? 10 : 0);
        }

        public static int UIntPtrDictionary()
        {
            var map = new Dictionary<UIntPtr, int> { [(UIntPtr)7] = 70, [(UIntPtr)0x80000000u] = 80 };
            int found;
            int total = map.TryGetValue((UIntPtr)7, out found) ? found : -1;
            total += map.TryGetValue((UIntPtr)0x80000000u, out found) ? found : -1000;
            return total + (map.TryGetValue((UIntPtr)8, out found) ? 1000 : 0);
        }

        public static int IntPtrDictionary()
        {
            var map = new Dictionary<IntPtr, int> { [(IntPtr)(-1)] = 4, [(IntPtr)12] = 5 };
            int found;
            return (map.TryGetValue((IntPtr)(-1), out found) ? found : -1) * 10 + (map.TryGetValue((IntPtr)12, out found) ? found : -1)
                + (map.ContainsKey((IntPtr)13) ? 1000 : 0);
        }

        public static int DirectEquals()
        {
            UIntPtr a = (UIntPtr)9, b = (UIntPtr)9;
            IntPtr c = (IntPtr)(-9), d = (IntPtr)9;
            return (a.Equals(b) ? 1 : 0) + (c.Equals(d) ? 10 : 0) + (c.Equals(c) ? 100 : 0);
        }

        public static int BoxedEquals()
        {
            object a = (UIntPtr)9, c = (IntPtr)(-9);
            return (a.Equals((UIntPtr)9) ? 1 : 0) + (a.Equals((IntPtr)9) ? 10 : 0) + (c.Equals((IntPtr)(-9)) ? 100 : 0)
                + (c.Equals(9) ? 1000 : 0);
        }

        // Both receivers of UIntPtr.Equals(nuint) and IntPtr.Equals(nint) in one module: the box arm's body and the
        // comparer's constrained call.
        public static int MixedReceivers()
        {
            object boxed = (UIntPtr)3, boxedSigned = (IntPtr)4;
            var map = new Dictionary<UIntPtr, int> { [(UIntPtr)3] = 30 };
            var signed = new Dictionary<IntPtr, int> { [(IntPtr)4] = 40 };
            int found, total = 0;
            if (boxed.Equals((UIntPtr)3)) total += 1;
            if (boxedSigned.Equals((IntPtr)4)) total += 2;
            if (map.TryGetValue((UIntPtr)3, out found)) total += found;
            if (signed.TryGetValue((IntPtr)4, out found)) total += found;
            if (EqualityComparer<UIntPtr>.Default.Equals((UIntPtr)3, (UIntPtr)3)) total += 100;
            if (EqualityComparer<IntPtr>.Default.Equals((IntPtr)4, (IntPtr)5)) total += 1000;
            return total;
        }

        public static int HashCodes()
        {
            object boxed = (UIntPtr)0x12345u;
            return ((UIntPtr)0x12345u).GetHashCode() - boxed.GetHashCode()
                + EqualityComparer<IntPtr>.Default.GetHashCode((IntPtr)(-2)) - ((IntPtr)(-2)).GetHashCode() + 1;
        }
    }
}
