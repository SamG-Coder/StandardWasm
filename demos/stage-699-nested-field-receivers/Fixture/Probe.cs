using System.Runtime.InteropServices;

namespace NestedReceivers
{
    // A method of a readonly struct calling a method on a field of one of its fields (#232: System.Value.TryGetValue
    // @676 calls `_union.PackedColor.Extract()`, ldarg.0; ldflda _union; ldflda PackedColor; call Extract; Stage 699).
    public readonly struct Packed
    {
        private readonly uint _bits;
        public Packed(uint bits) { _bits = bits; }
        public static Packed Create(int red, int green, int blue) => new Packed((uint)(red << 16 | green << 8 | blue));
        public int Extract() => (int)(_bits >> 16) * 1000000 + (int)(_bits >> 8 & 0xff) * 1000 + (int)(_bits & 0xff);
    }

    // An overlay like System.Value's Union: an integer and the packed struct share offset 0.
    [StructLayout(LayoutKind.Explicit)]
    public struct Union
    {
        [FieldOffset(0)] public long Integer;
        [FieldOffset(0)] public Packed Packed;
    }

    public readonly struct Holder
    {
        private readonly Union _union;
        private readonly int _kind;

        public Holder(Packed packed)
        {
            _kind = 1;
            _union = default;
            _union.Packed = packed;
        }

        public Holder(long integer)
        {
            _kind = 2;
            _union = default;
            _union.Integer = integer;
        }

        public int Read() => _kind * 100000000 + _union.Packed.Extract();
    }

    public readonly struct Inner
    {
        private readonly int _left, _right;
        public Inner(int left, int right) { _left = left; _right = right; }
        public int Sum() => _left * 10 + _right;
    }

    public readonly struct Middle
    {
        public readonly Inner Inner;
        public Middle(Inner inner) { Inner = inner; }
    }

    public readonly struct Outer
    {
        private readonly Middle _middle;
        public Outer(Middle middle) { _middle = middle; }
        public int Total() => _middle.Inner.Sum();
    }

    public static class Probe
    {
        public static int PackedValue() => new Holder(Packed.Create(12, 34, 56)).Read();
        // The integer's low bytes are the packed struct's bits.
        public static int PackedAfterInteger() => new Holder(0x0a0b0cL).Read();
        public static int SequentialChain() => new Outer(new Middle(new Inner(4, 7))).Total();
        public static int DefaultValue() => default(Holder).Read() + default(Outer).Total();

        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { PackedValue(), PackedAfterInteger(), SequentialChain(), DefaultValue() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
