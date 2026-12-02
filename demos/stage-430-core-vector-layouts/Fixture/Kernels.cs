using System.Runtime.Intrinsics;

namespace CoreVectorFields
{
    // The shape of IndexOfAnyAsciiSearcher.AsciiState, which SearchValues<char> stores in a field.
    public struct ByteState
    {
        public Vector256<byte> Bitmap;
        public int Tag;
    }

    public struct WideState
    {
        public Vector128<byte> Low;
        public Vector64<ushort> Word;
        public ByteState Inner;
        public int Tag;
    }

    public sealed class Holder
    {
        public ByteState State;
        public Vector128<byte> Extra;
        public int Count;
    }

    // The shape of SearchValues<T>: a generic base class with a `private protected` constructor.
    public abstract class Searcher<T>
    {
        private protected Searcher() { }
        public abstract int Probe();
    }

    public sealed class LetterSearcher : Searcher<char>
    {
        private readonly ByteState _state;
        private readonly int _tag;

        public LetterSearcher(int tag) : base() { _tag = tag; }

        public override int Probe() => _tag + _state.Tag;
    }

    public sealed class IntHolder { public Vector128<int> V; }

    public static class Kernels
    {
        public static int StructWithVectorField()
        {
            ByteState s = default;
            s.Tag = 7;
            ByteState copy = s;
            copy.Tag += 1;
            return s.Tag * 10 + copy.Tag; // 78
        }

        public static int NestedVectorFields()
        {
            WideState w = default;
            w.Inner.Tag = 3;
            w.Tag = 4;
            WideState c = w;
            return c.Inner.Tag * 10 + c.Tag; // 34
        }

        public static int ClassVectorFields()
        {
            var h = new Holder();
            h.State.Tag = 5;
            h.Count = 2;
            ByteState s = h.State;
            return s.Tag * 10 + h.Count; // 52
        }

        public static int DefaultVectorFieldsCopy()
        {
            var a = new Holder();
            var b = new Holder();
            b.Extra = a.Extra;
            b.State = a.State;
            return b.State.Tag + 11; // 11
        }

        public static int PrivateProtectedGenericBase()
        {
            Searcher<char> s = new LetterSearcher(9);
            return s.Probe(); // 9
        }

        // Decision 0109 admits the layout, not SIMD support: byte-lane arithmetic stays diagnosed.
        public static int RejectByteLaneArithmetic()
        {
            ByteState s = default;
            Vector256<byte> v = s.Bitmap + s.Bitmap;
            return v[0];
        }

        // A supported SIMD value (decision 0105) does not flow into or out of a vector field.
        public static int RejectIntVectorFieldToSimd()
        {
            var h = new IntHolder();
            h.V = Vector128.Create(3);
            return Vector128.Sum(h.V + h.V);
        }
    }
}
