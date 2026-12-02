using System;
using System.Runtime.InteropServices;

namespace Base64Strings;

// Issue #372: Convert.ToBase64String's CoreLib body was reported as malformed (-1). It pins its
// input with `fixed (byte* p = &MemoryMarshal.GetReference(span))`, pins its fresh
// FastAllocateString result, and calls ConvertToBase64Array, which pins a `u8` table span over
// module data. These kernels exercise the same three shapes from ordinary code.
public static unsafe class Probe
{
    private static byte[] Bytes(int count, int seed)
    {
        var bytes = new byte[count];
        for (int i = 0; i < count; i++) bytes[i] = (byte)(seed + i * 37);
        return bytes;
    }

    // The GetReference pin form over an array-backed span (CoreLib's shape at IL 0x7B..0x84).
    private static int SumThroughReference(ReadOnlySpan<byte> span)
    {
        fixed (byte* p = &MemoryMarshal.GetReference(span))
        {
            int sum = 0;
            for (int i = 0; i < span.Length; i++) sum = sum * 31 + p[i];
            return sum;
        }
    }

    public static int ReferencePin() => SumThroughReference(Bytes(40, 9));

    public static int ReferencePinSlice() => SumThroughReference(new ReadOnlySpan<byte>(Bytes(40, 2), 5, 17));

    // GetReference of an empty span over an array is a valid non-null address on the CLR, unlike
    // GetPinnableReference (the `fixed (byte* p = span)` form), which returns null for it.
    private static int IsNull(ReadOnlySpan<byte> span)
    {
        fixed (byte* p = &MemoryMarshal.GetReference(span)) return p == null ? 1 : 0;
    }

    public static int EmptyArraySpan() => IsNull(new byte[0]);

    public static int DefaultSpan() => IsNull(default);

    // A callee that pins a `u8` literal (a ReadOnlySpan<byte> over module data) while the caller
    // holds a span pin: the alias proof must see that span as native memory, not an array.
    private static int Encode(byte* source, int count, byte* destination)
    {
        fixed (byte* table = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdef"u8)
        {
            for (int i = 0; i < count; i++) destination[i] = table[source[i] & 31];
        }
        return count;
    }

    public static int StaticTableInCallee()
    {
        ReadOnlySpan<byte> input = Bytes(24, 7);
        byte* output = stackalloc byte[24];
        fixed (byte* p = &MemoryMarshal.GetReference(input)) Encode(p, input.Length, output);
        int hash = 0;
        for (int i = 0; i < 24; i++) hash = hash * 31 + output[i];
        return hash;
    }

    private static int Hash(string s)
    {
        int hash = s.Length;
        foreach (char c in s) hash = hash * 31 + c;
        return hash;
    }

    // The real CoreLib paths. The body now compiles; its fresh FastAllocateString call still needs
    // TypeHandle.TypeHandleOf<string>() (RuntimeTypeHandle, lane B of #329), a located -2.
    public static int Padded() => Hash(Convert.ToBase64String(new byte[] { 1, 2, 3, 250 }));
    public static int Long() => Hash(Convert.ToBase64String(Bytes(200, 11)));
    public static int LineBreaks() =>
        Hash(Convert.ToBase64String(Bytes(120, 5), Base64FormattingOptions.InsertLineBreaks));
}
