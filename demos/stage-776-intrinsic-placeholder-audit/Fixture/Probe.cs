using System;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Threading;

namespace IntrinsicPlaceholders;

class Holder { public int Value = 6; }

// #232 audit: every public CoreLib [Intrinsic] method whose IL body is a placeholder the JIT always replaces (it only
// throws, or calls itself). Each case reaches one through its public API. The Wasm module must either return the CLR's
// value (the call is lowered) or fail with a located diagnostic at the placeholder; never throw or recurse silently.
public static class Probe
{
    static int Round(double value) => (int)Math.Round(value * 1000);

    public static int MathReciprocalEstimate() => Round(Math.ReciprocalEstimate(4.0));
    public static int MathReciprocalSqrtEstimate() => Round(Math.ReciprocalSqrtEstimate(16.0));
    public static int MathFReciprocalEstimate() => Round(MathF.ReciprocalEstimate(8f));
    public static int MathFReciprocalSqrtEstimate() => Round(MathF.ReciprocalSqrtEstimate(4f));
    public static int DoubleMultiplyAddEstimate() => Round(double.MultiplyAddEstimate(2.0, 3.0, 4.0));
    public static int SingleMultiplyAddEstimate() => Round(float.MultiplyAddEstimate(2f, 3f, 4f));
    public static int DoubleConvertToIntegerNative() => double.ConvertToIntegerNative<int>(41.7);
    public static int SingleConvertToIntegerNative() => (int)float.ConvertToIntegerNative<long>(-5.5f);

    // The value is the hardware's; each case only proves the query returns.
    public static int VectorAccelerated() { bool _ = Vector.IsHardwareAccelerated; return 1; }
    public static int Vector128Accelerated() { bool _ = Vector128.IsHardwareAccelerated; return 2; }
    public static int Vector256Accelerated() { bool _ = Vector256.IsHardwareAccelerated; return 3; }
    public static int Vector512Accelerated() { bool _ = Vector512.IsHardwareAccelerated; return 4; }

    static int s32; static long s64; static byte s8; static ushort s16;

    public static int InterlockedExchangeInt32() { s32 = 5; int old = Interlocked.Exchange(ref s32, 9); return old * 10 + s32; }
    public static int InterlockedExchangeInt64() { s64 = 5; long old = Interlocked.Exchange(ref s64, 1L << 40); return (int)(old + (s64 >> 38)); }
    public static int InterlockedCompareExchangeInt32() { s32 = 5; int a = Interlocked.CompareExchange(ref s32, 7, 5); int b = Interlocked.CompareExchange(ref s32, 8, 5); return a * 100 + b * 10 + s32; }
    public static int InterlockedCompareExchangeInt64() { s64 = 5; long a = Interlocked.CompareExchange(ref s64, 7, 5); return (int)(a * 10 + s64); }
    public static int InterlockedAddInt32() { s32 = 5; return Interlocked.Add(ref s32, 4) * 10 + s32; }
    public static int InterlockedAddInt64() { s64 = 5; return (int)(Interlocked.Add(ref s64, 4) * 10 + s64); }
    public static int InterlockedExchangeByte() { s8 = 5; byte old = Interlocked.Exchange(ref s8, 200); return old * 1000 + s8; }
    public static int InterlockedExchangeUInt16() { s16 = 5; ushort old = Interlocked.Exchange(ref s16, 60000); return old * 100000 + s16; }
    public static int InterlockedCompareExchangeByte() { s8 = 5; byte a = Interlocked.CompareExchange(ref s8, 9, 5); return a * 10 + s8; }
    public static int InterlockedCompareExchangeUInt16() { s16 = 5; ushort a = Interlocked.CompareExchange(ref s16, 9, 4); return a * 10 + s16; }
    public static int InterlockedMemoryBarrier() { Interlocked.MemoryBarrier(); return 11; }
    public static int VolatileBarriers() { Volatile.ReadBarrier(); Volatile.WriteBarrier(); return 12; }

    public static int ArrayDataReference() { var array = new int[3]; MemoryMarshal.GetArrayDataReference(array) = 5; return array[0]; }
    public static int ReferenceOrContainsReferences() =>
        (RuntimeHelpers.IsReferenceOrContainsReferences<string>() ? 1 : 0) + (RuntimeHelpers.IsReferenceOrContainsReferences<int>() ? 10 : 0) +
        (RuntimeHelpers.IsReferenceOrContainsReferences<ValueTuple<int, string>>() ? 100 : 0);

    public static int UnsafeAreSame() { var a = new int[2]; return (Unsafe.AreSame(ref a[0], ref a[0]) ? 1 : 0) + (Unsafe.AreSame(ref a[0], ref a[1]) ? 10 : 0); }
    public static int UnsafeAddressOrder() { var a = new int[2]; return (Unsafe.IsAddressLessThan(ref a[0], ref a[1]) ? 1 : 0) + (Unsafe.IsAddressGreaterThan(ref a[0], ref a[1]) ? 10 : 0); }
    public static int UnsafeByteOffset() { var a = new long[4]; return (int)Unsafe.ByteOffset(ref a[0], ref a[3]); }
    public static int UnsafeAddSubtract() { var a = new int[] { 1, 2, 3, 4 }; ref int x = ref Unsafe.Add(ref a[0], 3); return x * 10 + Unsafe.Subtract(ref x, 2); }
    public static int UnsafeByteOffsets() { var a = new int[] { 1, 2, 3, 4 }; ref int x = ref Unsafe.AddByteOffset(ref a[0], (nint)8); return x * 10 + Unsafe.SubtractByteOffset(ref x, (nint)4); }
    public static int UnsafeAsRef() { int x = 3; ref int y = ref Unsafe.AsRef(in x); y = 8; return x; }
    public static int UnsafeSkipInit() { Unsafe.SkipInit(out int x); x = 13; return x; }
    public static int UnsafeUnbox() { object box = 21; Unsafe.Unbox<int>(box) = 22; return (int)box; }
    public static int UnsafeAsObject() { object o = new Holder(); return Unsafe.As<Holder>(o).Value; }
    public static int UnsafeBlocks()
    {
        var a = new byte[8];
        Unsafe.InitBlock(ref a[0], 7, 4);
        Unsafe.CopyBlock(ref a[4], ref a[0], 3);
        Unsafe.InitBlockUnaligned(ref a[7], 1, 1);
        return a[0] + a[3] * 10 + a[6] * 100 + a[7] * 1000;
    }
    public static int UnsafeUnaligned()
    {
        var a = new byte[8];
        Unsafe.WriteUnaligned(ref a[1], 0x01020304);
        return Unsafe.ReadUnaligned<int>(ref a[1]) + a[1];
    }
}
