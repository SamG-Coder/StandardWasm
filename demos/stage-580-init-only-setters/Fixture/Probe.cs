using System;


namespace InitOnlySetters
{

// Decision 0190: an init-only setter returns `void modreq(IsExternalInit)`. The CLR calls it like
// any void method; the compiler used to reject the call because of the return modifier.
public sealed class Settings
{
    public int Width { get; init; }
    public long Ticks { get; init; }
    public string Name { get; init; } = "none";
    public bool Derived { get; private init; }

    public Settings() { }
    public Settings(bool derived) { Derived = derived; }
}

public class Strategy
{
    // The shape of CoreLib's FileStreamStrategy.IsDerived: an init-only setter called from a
    // derived class's constructor.
    internal bool IsDerived { get; init; }
}

public sealed class DerivedStrategy : Strategy
{
    public DerivedStrategy() { IsDerived = true; }
}

public static class Probe
{
    public static int ObjectInitializer()
    {
        var s = new Settings { Width = 41, Ticks = 1L << 40 | 3 };
        return s.Width * 1000 + (int)(s.Ticks >> 40) * 10 + (int)(s.Ticks & 0xff);
    }

    public static int ConstructorInit()
    {
        var s = new Settings(true) { Width = 7 };
        var t = new Settings(false);
        return (s.Derived ? 100 : 0) + (t.Derived ? 10 : 0) + s.Width;
    }

    public static int StringInit()
    {
        var s = new Settings { Name = "init" };
        var t = new Settings();
        return s.Name.Length * 100 + t.Name.Length * 10 + (s.Name[0] == 'i' ? 1 : 0);
    }

    public static int BaseInitFromDerived()
    {
        Strategy plain = new Strategy(), derived = new DerivedStrategy();
        return (plain.IsDerived ? 2 : 0) + (derived.IsDerived ? 1 : 0);
    }
}
}
