using System;

namespace SealedArrayCasts;

public sealed class Brush
{
    public readonly int Weight;
    public Brush(int weight) => Weight = weight;
}

public class Shape
{
    public virtual int Sides => 0;
}

public sealed class Square : Shape
{
    public override int Sides => 4;
}

// Swarm G7 (#329): castclass/isinst T[] for a sealed reference class T, as System.Drawing's
// SystemPens.FromSystemColor does with `cache as Pen[]`.
public static class Probe
{
    private static object Pick(int which) => which switch
    {
        0 => new Brush[] { new Brush(3), new Brush(5) },
        1 => new string[] { "ab", "cde", "f" },
        2 => new Square[] { new Square() },
        3 => new object[] { "x", new Brush(1) },
        4 => "text",
        5 => new Shape[] { new Square(), new Shape() },
        _ => new int[] { 1, 2 },
    };

    public static int SealedClassArrayTests()
    {
        int result = 0;
        for (int i = 0; i < 7; i++)
            result = result * 3 + (Pick(i) is Brush[] brushes ? brushes.Length : 0);
        return result;
    }

    public static int StringArrayTests()
    {
        int result = 0;
        for (int i = 0; i < 7; i++)
            result = result * 4 + (Pick(i) is string[] strings ? strings[strings.Length - 1].Length + strings.Length : 0);
        return result;
    }

    private static object? s_cache;

    public static int SealedArrayCast()
    {
        object boxed = new Brush[] { new Brush(7), new Brush(11), new Brush(13) };
        var brushes = (Brush[])boxed;
        int sum = 0;
        foreach (Brush brush in brushes) sum = sum * 100 + brush.Weight;
        return sum;
    }

    // The shape of SystemPens.FromSystemColor: reuse a cached Pen[] or create and cache one.
    private static Brush[] CachedBrushes(out bool created)
    {
        created = false;
        if (s_cache is not Brush[] brushes)
        {
            brushes = new Brush[4];
            s_cache = brushes;
            created = true;
        }
        return brushes;
    }

    public static int CacheOrCreate()
    {
        s_cache = "not brushes";
        int total = 0;
        for (int round = 0; round < 3; round++)
        {
            Brush[] brushes = CachedBrushes(out bool created);
            if (brushes[round] == null) brushes[round] = new Brush(round + 2);
            total = total * 10 + brushes[round].Weight + (created ? 5 : 0);
        }
        return total;
    }

    // DateTimeFormatInfo.get_MonthNames: `(string[])InternalGetMonthNames().Clone()`.
    public static int ClonedStringArray()
    {
        string[] names = { "January", "February", "March" };
        string[] copy = (string[])names.Clone();
        copy[0] = "Jan";
        return copy.Length * 100 + copy[0].Length * 10 + names[0].Length;
    }

    public static int FailedSealedArrayCast()
    {
        object value = Pick(3);
        try
        {
            return ((string[])value).Length;
        }
        catch (InvalidCastException)
        {
            return -7;
        }
    }

    // Diagnosed: Shape is not sealed, so a Square[] is also a Shape[] (array covariance).
    public static int UnsealedArrayTests()
    {
        int result = 0;
        for (int i = 0; i < 7; i++)
            result = result * 3 + (Pick(i) is Shape[] shapes ? shapes.Length : 0);
        return result;
    }
}
