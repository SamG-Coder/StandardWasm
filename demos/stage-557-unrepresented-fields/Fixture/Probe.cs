using System;

namespace UnrepresentedFields
{
    // #401 sweep: CoreLib's ProbabilisticMapState holds a `ReadOnlySpan<char>*` field, which no
    // StandardWasm layout represents. A field access through a generic instance of a type that
    // embeds it (ProbabilisticWithAsciiCharSearchValues<T>._map) resolved to "no such field" and
    // was reported as malformed (-1). The field exists, so the IL is valid: it is unsupported (-2).
    public unsafe struct Holder
    {
        public ReadOnlySpan<char>* Pointer;
        public int Value;
    }

    public class Box<T>
    {
        public Holder State;
    }

    // CoreLib's ProbabilisticMapState shape: scalar, array and ReadOnlySpan<char>* fields. A pointer to a
    // generic instantiation has the null-only representation of an opaque pointee (Stage 557).
    public readonly unsafe struct MapState
    {
        public readonly uint Multiplier;
        public readonly char[] Entries;
        public readonly ReadOnlySpan<char>* Slow;

        public MapState(uint multiplier, char[] entries) { Multiplier = multiplier; Entries = entries; Slow = null; }
        public MapState(ReadOnlySpan<char>* slow) { Multiplier = 0; Entries = null; Slow = slow; }
    }

    // ProbabilisticWithAsciiCharSearchValues<T>'s shape: a generic class stores a new MapState in a
    // readonly field (`newobj; stfld _map`) and reads it back through `ldflda _map`.
    public sealed unsafe class Searcher<T> where T : struct
    {
        private readonly MapState _map;
        public Searcher(uint multiplier, char[] entries) { _map = new MapState(multiplier, entries); }
        public int Read() => (int)_map.Multiplier * 100 + _map.Entries.Length * 10 + (_map.Slow == null ? 1 : 0);
    }

    public class Cell<T>
    {
        public int Plain;
    }

    public struct Plain
    {
        public int Value;
    }

    public static unsafe class Probe
    {
        // Supported: an ordinary struct and a generic class field.
        public static int Supported()
        {
            var plain = new Plain { Value = 4 };
            var cell = new Cell<int> { Plain = 5 };
            return plain.Value * 10 + cell.Plain;
        }

        // The Holder field of a generic instance (MemberRef on a TypeSpec). It was -1, then a located
        // -2; the pointer field now has a layout, so it matches the CLR.
        public static int GenericInstanceField() => new Box<int>().State.Value + 7;

        // CoreLib's SearchValues constructor shape: a null ReadOnlySpan<char>* in a generic class field.
        public static int NullPointerField() => new Searcher<int>(3, new char[2]).Read();

        // A non-null address to a ReadOnlySpan<char> is not representable: a located -2.
        public static int SpanAddressDiagnostic()
        {
            ReadOnlySpan<char> values = "ab";
            var state = new MapState(&values);
            return state.Slow == null ? 0 : 1;
        }
    }
}
