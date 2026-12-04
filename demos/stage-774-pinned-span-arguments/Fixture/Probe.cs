using System;

namespace PinnedSpanArguments;

// System.Drawing's FontFamily.GetName(Span<char>, ushort) pins its span parameter with
// `fixed (char* p = name)`: ldarga.s of the Span<char> argument, Span<char>.GetPinnableReference on that address,
// conv.u, and the pointer goes to native code (#232 startup row, JIT #2250). Its caller passes a stackalloc'd span.
public static class Probe
{
    // Writes "Face" plus the language digit and a NUL, as GdipGetFamilyName fills a LF_FACESIZE buffer.
    static unsafe void FillName(char* name, int capacity, ushort language)
    {
        const string face = "Face";
        for (int i = 0; i < face.Length && i < capacity; i++) name[i] = face[i];
        name[face.Length] = (char)('0' + language % 10);
        name[face.Length + 1] = '\0';
    }

    static unsafe void GetName(Span<char> name, ushort language)
    {
        fixed (char* pointer = name) FillName(pointer, name.Length, language);
    }

    static int Hash(ReadOnlySpan<char> text)
    {
        int hash = text.Length;
        foreach (char c in text) hash = unchecked(hash * 31 + c);
        return hash;
    }

    // The FontFamily.GetName(int) shape: a 32-character stackalloc buffer, sliced at its first NUL.
    public static int StackallocName()
    {
        Span<char> buffer = stackalloc char[32];
        GetName(buffer, 1033);
        int end = buffer.IndexOf('\0');
        return Hash(buffer.Slice(0, end)) ^ new string(buffer.Slice(0, end)).Length << 20;
    }

    // Writes through the pinned pointer land in the caller's span, past a slice's start.
    public static int SlicedName()
    {
        Span<char> buffer = stackalloc char[40];
        buffer.Fill('x');
        GetName(buffer.Slice(6), 7);
        return Hash(buffer.Slice(0, 12));
    }

    // An array-backed span: the CLR pins the array and the native writes land in it. A Wasm GC array has no
    // linear-memory address, so the Wasm pin traps rather than handing out a copy (expected trap).
    public static int ArrayName()
    {
        var buffer = new char[32];
        GetName(buffer, 3);
        return buffer[0] * 31 + buffer[4];
    }

    // An empty span pins to a null pointer.
    public static unsafe int EmptySpanPin()
    {
        return PinAddress(default) == 0 ? 11 : 13;
    }

    static unsafe int PinAddress(Span<char> name)
    {
        fixed (char* pointer = name) return pointer == null ? 0 : 1;
    }
}
