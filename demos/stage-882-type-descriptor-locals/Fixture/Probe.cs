using System;
using System.Collections.Generic;

namespace TypeLocals;

// Stage 882 (decision 0110 amendment, #232 rows 459/862/1024): ObjectEqualityComparer<Type> copies its Type argument into a
// T local; T slots keep the descriptor-capable Type class, so descriptors flow through them as plain moves.

public sealed class Marker { }

public static class Probe
{
    public static int ComparerEquals()
    {
        var comparer = EqualityComparer<Type>.Default;
        return (comparer.Equals(typeof(int), typeof(int)) ? 100 : 0) + (comparer.Equals(typeof(int), typeof(string)) ? 10 : 0) +
            (comparer.Equals(null, typeof(Marker)) ? 1 : 0);
    }

    public static int ComparerHash()
    {
        var comparer = EqualityComparer<Type>.Default;
        return (comparer.GetHashCode(typeof(Marker)) == typeof(Marker).GetHashCode() ? 10 : 0) + (comparer.GetHashCode(null) == 0 ? 1 : 0);
    }

    public static int DictionaryLookup()
    {
        var map = new Dictionary<Type, int> { [typeof(int)] = 1, [typeof(string)] = 2, [typeof(Marker)] = 3 };
        map[typeof(string)] += 5;
        return map.Count * 1000 + map[typeof(string)] * 100 + map[typeof(Marker)] * 10 + (map.ContainsKey(typeof(long)) ? 1 : 0);
    }

    public static int TypeLocal()
    {
        Type t = typeof(string);
        object text = "x";
        Type other = text.GetType();
        return (t == typeof(string) ? 100 : 0) + (other == t ? 10 : 0) + (ReferenceEquals(t, other) ? 1 : 0);
    }

    public static int GenericLocal() => Same(typeof(Marker), typeof(Marker)) * 10 + Same(typeof(Marker), typeof(int));

    // The cases whose strict builds stop at a recorded unrelated site, in one trapping build (verify.mjs).
    public static int All() => ComparerEquals() * 100000 + DictionaryLookup() * 10 + GenericLocal();

    static int Same<T>(T left, T right)
    {
        T copy = left;
        return EqualityComparer<T>.Default.Equals(copy, right) ? 1 : 0;
    }
}
