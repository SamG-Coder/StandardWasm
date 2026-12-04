using System;
using System.Collections.Generic;

namespace ComparerObjectBridges;

// `o is T` compiles to `isinst !0`, as the non-generic bridges of CoreLib's generic comparers test their object
// arguments (EqualityComparer<T>'s IEqualityComparer.Equals and GetHashCode, Comparer<T>'s IComparer.Compare).
public sealed class Box<T>
{
    public bool Is(object value) => value is T;
}

public interface IHolder<T>
{
    T Value { get; }
}

// A generic struct implementing a generic interface over KeyValuePair<K, V>, as Dictionary<,>.Enumerator implements
// IEnumerator<KeyValuePair<TKey, TValue>>.
public struct Holder<K, V> : IHolder<KeyValuePair<K, V>>
{
    private readonly K key;
    private readonly V value;
    public Holder(K key, V value) { this.key = key; this.value = value; }
    public KeyValuePair<K, V> Value => new KeyValuePair<K, V>(key, value);
}

public sealed class Map<K, V>
{
    private readonly K key;
    private readonly V value;
    public Map(K key, V value) { this.key = key; this.value = value; }

    // Boxes the struct into the interface-typed local, as Dictionary's IEnumerable<KeyValuePair<,>>.GetEnumerator does.
    public IHolder<KeyValuePair<K, V>> Holder()
    {
        IHolder<KeyValuePair<K, V>> holder = new Holder<K, V>(key, value);
        return holder;
    }
}

// Compiler -1 traps on valid IL from the WinForms trap report (#232), now compiled.
public static class Probe
{
    // `isinst !0` with T = int?: the type parameter is bound to Nullable<int> (NullableBoxing).
    public static int NullableTypeParameter()
    {
        var box = new Box<int?>();
        return (box.Is(5) ? 1 : 0) + (box.Is("five") ? 10 : 0) + (box.Is(null) ? 100 : 0) + (box.Is(5L) ? 1000 : 0);
    }

    // `isinst !0` with T = object: the identity, null excepted.
    public static int ObjectTypeParameter()
    {
        var box = new Box<object>();
        return (box.Is(5) ? 1 : 0) + (box.Is("five") ? 10 : 0) + (box.Is(null) ? 100 : 0);
    }

    // `isinst !0` with T = string, for comparison.
    public static int StringTypeParameter()
    {
        var box = new Box<string>();
        return (box.Is("five") ? 1 : 0) + (box.Is(5) ? 10 : 0);
    }

    // A boxed generic struct stored as IHolder<KeyValuePair<K, V>>.
    public static int BoxedHolder()
    {
        var holder = new Map<int, long>(3, 40L).Holder();
        return holder.Value.Key * 1000 + (int)holder.Value.Value;
    }
}
