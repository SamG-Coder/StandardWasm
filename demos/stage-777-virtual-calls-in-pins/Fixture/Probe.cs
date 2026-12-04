using System;

namespace VirtualCallsInPins;

// A checksum over native bytes. Every override only reads and writes through the pointer it is given.
public abstract class Checksum
{
    public abstract unsafe int Sum(byte* data, int length);
}

public sealed class Additive : Checksum
{
    public override unsafe int Sum(byte* data, int length)
    {
        int sum = 0;
        for (int i = 0; i < length; i++) sum += data[i];
        return sum;
    }
}

public class Weighted : Checksum
{
    // An int[] has another storage than the pinned byte[], so reading it cannot alias the pin.
    private readonly int[] _weights = { 1, 3, 7 };

    public override unsafe int Sum(byte* data, int length)
    {
        int sum = 0;
        for (int i = 0; i < length; i++) sum += data[i] * _weights[i % _weights.Length];
        return sum;
    }
}

// Inherits Weighted.Sum; writes through the pointer after summing.
public sealed class Clearing : Weighted
{
    public unsafe int SumAndClear(byte* data, int length)
    {
        int sum = Sum(data, length);
        for (int i = 0; i < length; i++) data[i] = 0;
        return sum;
    }
}

// Another hierarchy, where one override reads a static byte[]: a pin across its virtual call could alias that array.
public abstract class Reader
{
    public abstract unsafe int Read(byte* data);
}

public sealed class PointerReader : Reader
{
    public override unsafe int Read(byte* data) => data[0];
}

public sealed class TableReader : Reader
{
    internal static readonly byte[] Table = { 9, 8, 7 };
    public override unsafe int Read(byte* data) => data[0] + Table[0];
}

// Decision 0105 amendment (#232): `fixed` over a byte[] stays exact across a virtual call when every override the
// bundle's closed world can dispatch to leaves the pinned array alone (VirtualTargets). CoreLib's DecoderNLS.GetChars
// and Encoding.GetString pin their arrays across such calls.
public static class Probe
{
    static readonly byte[] Data = { 1, 2, 3, 4, 5 };

    static unsafe int Pin(Checksum checksum, byte[] data)
    {
        fixed (byte* pointer = data) return checksum.Sum(pointer, data.Length);
    }

    public static int AdditiveSum() => Pin(new Additive(), Data);

    public static int WeightedSum() => Pin(new Weighted(), Data);

    // The base-typed receiver may be either class: both overrides are in the proof.
    public static int EitherReceiver() => Pin(Data.Length > 3 ? new Weighted() : new Additive(), Data) * 10 + Pin(new Additive(), Data);

    // Writes through the pointer reach the array after the pin.
    public static unsafe int WritesThroughPin()
    {
        var data = new byte[] { 4, 5, 6 };
        int sum;
        fixed (byte* pointer = data) sum = new Clearing().SumAndClear(pointer, data.Length);
        return sum * 100 + data[0] + data[1] + data[2];
    }

    // TableReader.Read reads a byte[], so the pin stays a located diagnostic.
    public static unsafe int AliasingOverride()
    {
        var data = new byte[] { 3 };
        Reader reader = data.Length > 0 ? new PointerReader() : new TableReader();
        fixed (byte* pointer = data) return reader.Read(pointer);
    }
}
