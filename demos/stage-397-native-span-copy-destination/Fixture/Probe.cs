using System;
namespace NativeSpanCopy;

// #288: source.CopyTo(new Span<char>(pointer, length)), the shape CoreLib's
// TextInfo.ToLowerAsciiInvariant uses. The destination is native memory (stackalloc);
// the copy checks its length and raises ArgumentException before writing anything.
public static unsafe class Probe
{
    public static int ConstantLength()
    {
        char* p = stackalloc char[5];
        "hello world".AsSpan(0, 5).CopyTo(new Span<char>(p, 5));
        return p[0] * 3 + p[4];
    }
    public static int LocalLength()
    {
        char* p = stackalloc char[8];
        p[0] = 'z';
        int count = 4;
        "abcdefgh".AsSpan(2, count).CopyTo(new Span<char>(p + 1, count));
        return p[0] + p[1] * 7 + p[4] * 11 + p[5];
    }
    public static int TooShort()
    {
        char* p = stackalloc char[4];
        p[0] = 'q';
        try { "hello".AsSpan().CopyTo(new Span<char>(p, 3)); return 0; }
        catch (ArgumentException) { return -500 + p[0]; }
    }
    public static int Empty()
    {
        char* p = stackalloc char[1];
        p[0] = 'k';
        "".AsSpan().CopyTo(new Span<char>(p, 0));
        return p[0];
    }
}
