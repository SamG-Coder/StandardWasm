using System;
using System.Runtime.CompilerServices;

namespace UnsafeMemberRefs
{
    // An ordinary library's calls to System.Runtime.CompilerServices.Unsafe are MemberRefs into the platform
    // assembly, not CoreLib's own MethodDefs (#616). WinForms, System.Private.Windows.Core and
    // System.Drawing.Common call AsRef, As, Add and the address comparisons this way. Their CoreLib bodies are
    // PlatformNotSupportedException placeholders the JIT replaces, so each must be lowered at the call site.
    public static class Probe
    {
        private static int s_counter = 3;

        // AsRef<T>(ref readonly T): the same location, now writable.
        public static int AsRefWrites()
        {
            int value = 5;
            ref readonly int view = ref value;
            Unsafe.AsRef(in view) = 9;
            int[] array = { 1, 2 };
            Unsafe.AsRef(in array[1]) += 40;
            Unsafe.AsRef(in s_counter)++;
            return value * 1000 + array[1] * 10 + s_counter;
        }

        // As<TFrom, TTo>(ref TFrom) between one managed location: int and uint, long and ulong.
        public static int AsSameLocation()
        {
            int signed = -1;
            uint unsigned = Unsafe.As<int, uint>(ref signed);
            Unsafe.As<int, uint>(ref signed) = 7u;
            long wide = 1;
            Unsafe.As<long, ulong>(ref wide) += 2;
            return (int)(unsigned >> 28) * 1000 + signed * 10 + (int)wide;
        }

        // Generic code: As<T, T> and AsRef over a resolved T.
        private static T Same<T>(ref T value) => Unsafe.As<T, T>(ref value);
        private static ref T Writable<T>(in T value) => ref Unsafe.AsRef(in value);

        public static int GenericCalls()
        {
            int number = 4;
            Writable(in number) = 6;
            char letter = 'q';
            return Same(ref number) * 1000 + Same(ref letter);
        }

        // Add and Subtract over int, long and char elements, with int and nint offsets.
        public static int Offsets()
        {
            int[] ints = { 10, 20, 30, 40 };
            long[] longs = { 100, 200, 300 };
            char[] chars = { 'a', 'b', 'c' };
            ref int third = ref Unsafe.Add(ref ints[0], 2);
            ref int second = ref Unsafe.Subtract(ref third, 1);
            ref long last = ref Unsafe.Add(ref longs[0], (nint)2);
            ref char middle = ref Unsafe.Add(ref chars[0], 1);
            third = 33;
            return ints[2] * 100000 + second * 1000 + (int)last + middle;
        }

        // AsPointer turns a managed reference into a native address, which has no representation here; CoreLib's body
        // is a PlatformNotSupportedException placeholder. The call is a located -2 (a trap in a trapping build), not a
        // run-time throw.
        public static unsafe int AsPointerRejected()
        {
            int[] values = { 5 };
            int* pointer = (int*)Unsafe.AsPointer(ref values[0]);
            return *pointer;
        }

        // As<long, int> reinterprets an 8-byte location as 4 bytes, which isn't one managed location. CoreLib's As body
        // (MethodDef 33647) is a PlatformNotSupportedException placeholder: it is now a located -2 (a trap in a trapping
        // build) instead of a run-time throw.
        public static int AsWiderRejected()
        {
            long wide = 7;
            return Unsafe.As<long, int>(ref wide);
        }

        // Add/Subtract<T>(ref T, nuint) over ushort elements: the packed 16-bit cells String.Replace's value-type search
        // moves over (CoreLib 33651 on G1b's run); writes reach the array. (The short form shares the lowering; `ldelema
        // short` itself is a separate gap, so CoreLib reaches it through Unsafe.As<char, short> instead.)
        public static int SixteenBitOffsets()
        {
            ushort[] units = { 1, 2, 3, 65535 };
            ref ushort last = ref Unsafe.Add(ref units[0], (nuint)3);
            ref ushort second = ref Unsafe.Subtract(ref last, (nuint)2);
            second = 222;
            ref ushort first = ref Unsafe.Subtract(ref second, (nuint)1);
            return last + units[1] * 100000 + first * 10;
        }

        // IsAddressLessThan / IsAddressGreaterThan within one array.
        public static int AddressOrder()
        {
            int[] ints = { 1, 2, 3 };
            ref int first = ref ints[0];
            ref int last = ref ints[2];
            return (Unsafe.IsAddressLessThan(ref first, ref last) ? 1 : 0) + (Unsafe.IsAddressGreaterThan(ref first, ref last) ? 10 : 0) +
                (Unsafe.IsAddressGreaterThan(ref last, ref first) ? 100 : 0);
        }
    }
}
