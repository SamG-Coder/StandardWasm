using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace CopyBlocks;

// Unsafe.CopyBlockUnaligned into linear memory, as CoreLib's Number.WriteTwoDigits copies digit
// pairs from static data into a native character buffer (#273).
public static unsafe class Probe
{
    private static ReadOnlySpan<byte> Digits => "0123456789"u8;

    private static int Hash(byte* p, int length)
    {
        int hash = length;
        for (int i = 0; i < length; i++) hash = hash * 31 + p[i];
        return hash;
    }

    public static int StaticToNative()
    {
        byte* p = stackalloc byte[4];
        Unsafe.CopyBlockUnaligned(ref *p, ref MemoryMarshal.GetReference(Digits), 4);
        return Hash(p, 4);
    }

    // WriteTwoDigits' shape: a byte offset into the static data, then a short copy.
    public static int StaticOffset()
    {
        byte* p = stackalloc byte[2];
        Unsafe.CopyBlockUnaligned(ref *p, ref Unsafe.Add(ref MemoryMarshal.GetReference(Digits), (nuint)7), 2);
        return Hash(p, 2);
    }

    public static int NativeToNative()
    {
        byte* source = stackalloc byte[3];
        source[0] = 7; source[1] = 8; source[2] = 9;
        byte* target = stackalloc byte[3];
        Unsafe.CopyBlockUnaligned(ref *target, ref *source, 3);
        return Hash(target, 3);
    }

    public static int ZeroLength()
    {
        byte* p = stackalloc byte[1];
        p[0] = 42;
        Unsafe.CopyBlockUnaligned(ref *p, ref MemoryMarshal.GetReference(Digits), 0);
        return p[0];
    }

    // Negative: a managed array destination is not linear memory, so the call stays -2.
    public static int ManagedDestination()
    {
        byte[] target = new byte[2];
        Unsafe.CopyBlockUnaligned(ref target[0], ref MemoryMarshal.GetReference(Digits), 2);
        return target[0] + target[1];
    }
}
