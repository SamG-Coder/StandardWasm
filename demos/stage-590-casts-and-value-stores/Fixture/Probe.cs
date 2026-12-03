using System;
using System.Collections;
using System.Collections.Generic;

namespace CastsAndValueStores;

// Swarm G7 (#329): `this = value` in a struct constructor, char/ushort element addresses,
// a castclass to a closed generic class, and the diagnosed cast to System.Array.
public readonly struct Pair
{
    public readonly int Left, Right;

    public Pair(int left, int right)
    {
        Left = left;
        Right = right;
    }

    // ldarg.0; ldarg.1; call Parse; stobj Pair
    public Pair(string text) => this = Parse(text);

    private static Pair Parse(string text) => new Pair(text.Length, text[0]);

    // Replaces the receiver twice: once with a fresh value, then conditionally with default.
    public Pair(int seed, bool reset)
    {
        this = new Pair(seed, seed * 2);
        if (reset) this = default;
    }
}

public struct Counter
{
    public int Count;
    public string Label;

    // A field write after the whole-value store must see the replaced receiver.
    public Counter(Counter from, int extra)
    {
        this = from;
        Count += extra;
    }
}

public static class Probe
{
    private static object Pick(int which) => which switch
    {
        0 => new int[] { 4, 5, 6 },
        1 => new ArrayList { 1, "two" },
        2 => "text",
        3 => new List<string> { "a", "b", "c", "d" },
        4 => new string[] { "x", "y" },
        _ => new object(),
    };

    public static int WholeValueConstructorStore()
    {
        var parsed = new Pair("hello");
        var doubled = new Pair(21, false);
        var cleared = new Pair(5, true);
        return parsed.Left * 1000 + parsed.Right + doubled.Right * 10000 + cleared.Left + cleared.Right;
    }

    public static int WholeValueThenField()
    {
        var start = new Counter { Count = 7, Label = "seven" };
        var next = new Counter(start, 5);
        return next.Count * 100 + next.Label.Length + start.Count * 10000;
    }

    public static int CharElementAddress()
    {
        var values = new[] { 'a', 'b', 'c' };
        ref char slot = ref values[2];
        slot = 'q';
        char read = slot;
        return values[2] * 3 + values[0] + read;
    }

    public static int UInt16ElementAddress()
    {
        var values = new ushort[] { 1, 60000, 3 };
        ref ushort slot = ref values[1];
        slot += 5000;
        return slot + values[1] + values[0];
    }

    public static int CastToClosedGeneric()
    {
        object o = Pick(3);
        return ((List<string>)o).Count;
    }

    // Diagnosed: an Array-typed value has no array-aware representation yet (decision 0194).
    public static int ArrayClassTests()
    {
        int result = 0;
        for (int i = 0; i < 6; i++)
            result = result * 10 + (Pick(i) is Array a ? a.Length + 1 : 0);
        return result;
    }
}
