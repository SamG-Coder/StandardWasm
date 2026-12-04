using System;
using System.Drawing;

namespace PrimitiveFieldReceivers
{
    // System.Drawing.Color's shape: a readonly struct whose own members call primitive instance methods on its init-only
    // fields (`value.GetHashCode()`, `state.GetHashCode()`), which C# compiles as `ldarg.0; ldflda F; call Prim::M`.
    public readonly struct Shade
    {
        private readonly long value;
        private readonly short state;
        private readonly ushort known;
        private readonly char mark;

        public Shade(long value, short state, ushort known, char mark)
        {
            this.value = value;
            this.state = state;
            this.known = known;
            this.mark = mark;
        }

        public int ValueHash => value.GetHashCode();
        public int StateHash => state.GetHashCode();
        public int KnownHash => known.GetHashCode();
        public int MarkHash => mark.GetHashCode();
        public int StateOrder(short other) => state.CompareTo(other);
        public bool KnownEquals(ushort other) => known.Equals(other);
    }

    public static class Probe
    {
        public static int LongHash() => new Shade(0x1234_5678_9abcL, -2, 3, 'x').ValueHash;

        // Int16's hash mixes the sign-extended value; a negative state shows it.
        public static int ShortHash() => new Shade(1, -2, 3, 'x').StateHash;

        public static int UnsignedHashes() => new Shade(1, 2, 0xfffe, 'x').KnownHash * 3 + new Shade(1, 2, 3, 'x').MarkHash;

        public static int ShortCompare() => new Shade(1, -2, 3, 'x').StateOrder(5) * 10 + new Shade(1, 9, 3, 'x').StateOrder(5);

        public static int UnsignedEquals() => (new Shade(1, 2, 7, 'x').KnownEquals(7) ? 10 : 0) + (new Shade(1, 2, 7, 'x').KnownEquals(8) ? 1 : 0);

        // Color.GetHashCode combines value, state and knownColor with HashCode.Combine, which is seeded per process, so
        // only its consistency is compared: equal colors hash equally.
        public static int ColorHashes()
        {
            Color first = Color.FromArgb(10, 20, 30, 40), second = Color.FromArgb(10, 20, 30, 40);
            return (first.GetHashCode() == second.GetHashCode() ? 100 : 0) +
                (Color.Red.GetHashCode() == Color.FromKnownColor(KnownColor.Red).GetHashCode() ? 10 : 0) +
                (first.Equals(second) ? 1 : 0);
        }

        // Known and named colors take Color.Name's knownColor and name paths.
        public static int RedName() => Color.Red.Name.Length;
        public static int NamedBlue() => Color.FromName("Blue").Name.Length;
        public static int TransparentName() => Color.Transparent.Name == "Transparent" ? 1 : 0;

        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { LongHash(), ShortHash(), UnsignedHashes(), ShortCompare(), UnsignedEquals(), ColorHashes(),
                RedName(), TransparentName() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
