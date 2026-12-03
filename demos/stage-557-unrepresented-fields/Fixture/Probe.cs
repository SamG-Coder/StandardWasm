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

    public class Cell<T>
    {
        public int Plain;
    }

    public struct Plain
    {
        public int Value;
    }

    public static class Probe
    {
        // Supported: an ordinary struct and a generic class field.
        public static int Supported()
        {
            var plain = new Plain { Value = 4 };
            var cell = new Cell<int> { Plain = 5 };
            return plain.Value * 10 + cell.Plain;
        }

        // Unsupported: the Holder field of a generic instance (MemberRef on a TypeSpec).
        public static int GenericInstanceField() => new Box<int>().State.Value + 7;
    }
}
