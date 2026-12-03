using System;
using System.Collections.Generic;

namespace ConstrainedNativeIntReceivers
{
    // Compiled strictly: every kernel builds and must return the x86 CLR's value. Each one reaches
    // `constrained. T callvirt M` with T = IntPtr or UIntPtr, which passes the receiver address as the
    // NativeIntLocation cell to CoreLib's own override, without boxing (ECMA-335 III.2.1). On wasm32 and on
    // the x86 CLR a native integer is 4 bytes.
    public static class Kernels
    {
        private static int HashOf<T>(T value) => value.GetHashCode();
        private static bool EqualsObject<T>(T value, object other) => value.Equals(other);

        // Object::GetHashCode: the low 32 bits.
        public static int Hash() => HashOf(new IntPtr(-5)) * 100 + HashOf(new UIntPtr(0xfffffff0u)) + HashOf(IntPtr.Zero);

        // Object::Equals(object): an equal box of the same type matches; a uint box with the same bits does not.
        public static int EqualsBoxed() =>
            (EqualsObject(new IntPtr(3), new IntPtr(3)) ? 1000 : 0) + (EqualsObject(new UIntPtr(3), 3u) ? 100 : 0) +
            (EqualsObject(new UIntPtr(9), (object)new UIntPtr(9)) ? 10 : 0) + (EqualsObject(IntPtr.Zero, null) ? 1 : 0);

        // CoreLib's GenericEqualityComparer<nint>/<nuint>.Equals (IL_0013) calls IEquatable<T>.Equals.
        public static int DefaultComparer() =>
            (EqualityComparer<IntPtr>.Default.Equals(new IntPtr(4), new IntPtr(4)) ? 10 : 0) +
            (EqualityComparer<UIntPtr>.Default.Equals(new UIntPtr(2), new UIntPtr(3)) ? 1 : 0);
    }
}
