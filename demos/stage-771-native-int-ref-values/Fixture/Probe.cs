using System;
using System.Runtime.CompilerServices;

namespace NativeIntRefValues;

// Dictionary<TKey, TValue>.TryGetValue's shape: FindValue returns a ref into an entry's value (or a null
// ref), and TryGetValue copies it into the out parameter with ldobj/stobj !TValue, or clears it with
// initobj !TValue. With TValue = nint or nuint the location is a native-int cell (#232).
public sealed class Map<TValue>
{
    private struct Entry { public uint hashCode; public int next; public string key; public TValue value; }
    private readonly Entry[] _entries;

    public Map(string[] keys, TValue[] values)
    {
        _entries = new Entry[keys.Length];
        for (int i = 0; i < keys.Length; i++) { _entries[i].key = keys[i]; _entries[i].value = values[i]; }
    }

    internal ref TValue FindValue(string key)
    {
        Entry[] entries = _entries;
        for (int i = 0; i < entries.Length; i++)
        {
            ref Entry entry = ref entries[i];
            if ((object)entry.key == (object)key) return ref entry.value;
        }
        return ref Unsafe.NullRef<TValue>();
    }

    public bool TryGetValue(string key, out TValue value)
    {
        ref TValue valRef = ref FindValue(key);
        if (!Unsafe.IsNullRef(ref valRef))
        {
            value = valRef;
            return true;
        }
        value = default;
        return false;
    }

    // A store through the returned ref (stobj !TValue).
    public bool Replace(string key, TValue value)
    {
        ref TValue valRef = ref FindValue(key);
        if (Unsafe.IsNullRef(ref valRef)) return false;
        valRef = value;
        return true;
    }
}

public static class Probe
{
    static readonly string A = "a", B = "b", Z = "z";

    public static int NativeIntFound()
    {
        var map = new Map<nint>(new[] { A, B }, new nint[] { 40, -9 });
        return map.TryGetValue(B, out nint v) ? (int)v : 1000;
    }

    // The not-found path clears the out value (initobj !TValue).
    public static int NativeIntMissing()
    {
        var map = new Map<nint>(new[] { A }, new nint[] { 7 });
        nint v = 55;
        return (map.TryGetValue(Z, out v) ? 1000 : 0) + (int)v;
    }

    public static int NativeUIntFound()
    {
        var map = new Map<nuint>(new[] { A }, new nuint[] { 0xFFFF_FFF0 });
        return map.TryGetValue(A, out nuint v) ? (int)(v >> 4) : -1;
    }

    public static int NativeIntReplace()
    {
        var map = new Map<nint>(new[] { A, B }, new nint[] { 1, 2 });
        bool replaced = map.Replace(A, 300);
        return (replaced ? 1 : 0) * 10000 + (map.TryGetValue(A, out nint v) ? (int)v : -1);
    }

    public static int Int32Control()
    {
        var map = new Map<int>(new[] { A, B }, new[] { 4, 9 });
        return (map.TryGetValue(B, out int v) ? v : -1) * 10 + (map.TryGetValue(Z, out int w) ? 1 : w);
    }
}
