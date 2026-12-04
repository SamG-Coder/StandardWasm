using System;
using System.Runtime.InteropServices;

namespace ArrayPinProvenance;

public interface IChecksum
{
    unsafe int Sum(byte* data, int length);
}

public sealed class XorChecksum : IChecksum
{
    public unsafe int Sum(byte* data, int length)
    {
        int sum = 0;
        for (int i = 0; i < length; i++) sum = sum * 3 ^ data[i];
        return sum;
    }
}

public sealed class CopyChecksum : IChecksum
{
    // Copies into an array of its own: a fresh byte[] is never the pinned one.
    public unsafe int Sum(byte* data, int length)
    {
        var copy = new byte[length];
        for (int i = 0; i < length; i++) copy[i] = data[i];
        int sum = 0;
        foreach (byte b in copy) sum += b;
        return sum;
    }
}

// Decision 0105 amendment (#232): array provenance and the GetArrayDataReference pin form, as CoreLib's
// DecoderNLS.GetChars and Encoding.GetChars use them.
public static class Probe
{
    static readonly byte[] Data = { 2, 4, 6, 8 };

    // A callee that allocates, fills and reads its own byte[] and char[] while the caller's pin is live.
    static unsafe int Hex(byte* data, int length)
    {
        var digits = new char[length * 2];
        var scratch = new byte[1];
        for (int i = 0; i < length; i++)
        {
            scratch[0] = data[i];
            digits[2 * i] = "0123456789ABCDEF"[scratch[0] >> 4];
            digits[2 * i + 1] = "0123456789ABCDEF"[scratch[0] & 15];
        }
        return digits.Length + digits[1];
    }

    // fixed (byte* p = &MemoryMarshal.GetArrayDataReference(array)), CoreLib's pin form; writes reach the array.
    public static unsafe int ArrayDataReferencePin()
    {
        var data = new byte[] { 1, 2, 3 };
        int sum = 0;
        fixed (byte* p = &MemoryMarshal.GetArrayDataReference(data))
        {
            for (int i = 0; i < data.Length; i++) { sum += p[i]; p[i] = (byte)(p[i] * 10); }
        }
        return sum * 1000 + data[0] + data[1] + data[2];
    }

    // An empty array still pins to a non-null address with this form.
    public static unsafe int EmptyArrayReference()
    {
        var data = new byte[0];
        fixed (byte* p = &MemoryMarshal.GetArrayDataReference(data)) return p != null ? 5 : 6;
    }

    // GetArrayDataReference of a null array raises NullReferenceException.
    public static unsafe int NullArrayReference()
    {
        byte[] data = Data.Length > 100 ? Data : null;
        try
        {
            fixed (byte* p = &MemoryMarshal.GetArrayDataReference(data)) return p[0];
        }
        catch (NullReferenceException) { return 7; }
    }

    // A char[] pin of this form across a callee that uses fresh arrays.
    public static unsafe int CharacterPin()
    {
        var chars = new char[] { 'a', 'b' };
        var bytes = new byte[] { 0x1F, 0xA0 };
        int hex;
        fixed (char* c = &MemoryMarshal.GetArrayDataReference(chars))
        {
            c[1] = 'z';
            fixed (byte* b = bytes) hex = Hex(b, bytes.Length);
        }
        return hex * 1000 + chars[1];
    }

    public static unsafe int CharacterReferencePin()
    {
        var chars = new char[] { 'a', 'b' };
        fixed (char* c = &MemoryMarshal.GetArrayDataReference(chars)) c[1] = 'x';
        return chars[0] * 1000 + chars[1];
    }

    // The classic `fixed (char* p = array)` form: writes reach the char[].
    public static unsafe int ClassicCharacterPin()
    {
        var chars = new char[] { 'a', 'b' };
        fixed (char* c = chars) c[1] = 'y';
        return chars[0] * 1000 + chars[1];
    }

    // A pin across an interface call: both implementations leave the pinned array alone.
    public static unsafe int InterfaceCallInPin()
    {
        IChecksum xor = new XorChecksum(), copy = new CopyChecksum();
        fixed (byte* p = Data) return xor.Sum(p, Data.Length) * 100 + copy.Sum(p, Data.Length);
    }

    static int Peek(byte[] array) => array[0];

    // Passing the pinned array itself to a callee keeps the located diagnostic: the callee could read it.
    public static unsafe int PinnedArrayPassed()
    {
        var data = new byte[] { 9 };
        fixed (byte* p = data) return p[0] + Peek(data);
    }
}
