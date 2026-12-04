using System;
using System.Runtime.CompilerServices;

namespace EscapedExceptionTypes;

// A user exception two levels below System.Exception: the escaped object's exact type must be named,
// not its InvalidOperationException base.
public sealed class StartupFailedException : InvalidOperationException
{
    public StartupFailedException(string message) : base(message) { }
}

public class LayoutException : Exception
{
    public LayoutException(string message, Exception inner) : base(message, inner) { }
}

public static class Probe
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    static int Seven() => 7;

    // Each entry lets a managed exception escape; the host names its type (decision 0180 diagnostics).
    public static int ThrowsDerived()
    {
        if (Seven() == 7) throw new StartupFailedException("startup failed");
        return 0;
    }

    public static int ThrowsBase()
    {
        if (Seven() == 7) throw new InvalidOperationException("invalid");
        return 0;
    }

    public static int ThrowsWrapped()
    {
        try { return ThrowsDerived(); }
        catch (InvalidOperationException inner) { throw new LayoutException("layout", inner); }
    }

    // No exception escapes: a strict build gets no export.
    public static int Returns() => Seven();
}
