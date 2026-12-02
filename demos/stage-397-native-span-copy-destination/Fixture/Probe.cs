using System;
using System.Reflection;
using System.Resources;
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

    // #288: a user subclass of the abstract Assembly. Allocating it matches the CLR. Passing it
    // where CoreLib expects an Assembly (ResourceManager, whose constructor tests
    // `as RuntimeAssembly`) needs a conversion to the runtime assembly descriptor, which is a
    // located -2 at the call. The CLR raises ArgumentException there.
    public static int SubclassAllocated()
    {
        Assembly assembly = new UserAssembly();
        return assembly is UserAssembly ? 1 : 0;
    }

    public static int SubclassResourceManager()
    {
        try { _ = new ResourceManager("Missing", new UserAssembly()); return 0; }
        catch (ArgumentException) { return -3; }
    }
}

public sealed class UserAssembly : Assembly { }
