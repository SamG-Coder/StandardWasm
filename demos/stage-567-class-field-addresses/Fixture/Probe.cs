using System;
using System.Threading;

namespace ClassFieldAddresses;

// SafeHandle's constructor ends with Volatile.Write(ref _fullyInitialized, true) on a readonly field.
public abstract class Guarded
{
    private readonly bool _ready;
    private readonly int _generation;
    private readonly long _stamp;
    protected Guarded(bool ready, int generation)
    {
        Volatile.Write(ref _generation, generation);
        Bump(ref _generation);
        Interlocked.Add(ref _stamp, generation * 1000L);
        Volatile.Write(ref _ready, ready);
    }
    private static void Bump(ref int value) => value = value * 10 + 1;
    public bool Ready => _ready;
    public int Generation => _generation;
    public long Stamp => _stamp;
}

public sealed class Handle : Guarded
{
    public Handle(bool ready, int generation) : base(ready, generation) { }
}

// Ordinary (not readonly) fields keep working.
public class Flagged
{
    private bool _ready;
    private int _count;
    private long _total;
    public Flagged(bool ready) { Volatile.Write(ref _ready, ready); }
    public bool Ready => Volatile.Read(ref _ready);
    public void Add(int value)
    {
        Volatile.Write(ref _count, Volatile.Read(ref _count) + value);
        Volatile.Write(ref _total, Volatile.Read(ref _total) + value * 1000L);
    }
    public long Sum => _count + _total;
}

public static class Probe
{
    public static int ReadonlyFieldsInConstructor()
    {
        var on = new Handle(true, 4);
        var off = new Handle(false, 7);
        // 1, 0, 41, 71, 11 (thousands).
        return (on.Ready ? 1 : 0) * 100000000 + (off.Ready ? 1 : 0) * 10000000 + on.Generation * 100000 +
            off.Generation * 1000 + (int)((on.Stamp + off.Stamp) / 1000);
    }

    public static int BooleanFieldWrite() => (new Flagged(true).Ready ? 10 : 0) + (new Flagged(false).Ready ? 1 : 2);

    public static int NumericFieldWrites()
    {
        var flagged = new Flagged(true);
        flagged.Add(3);
        flagged.Add(4);
        return (int)flagged.Sum;
    }
}
