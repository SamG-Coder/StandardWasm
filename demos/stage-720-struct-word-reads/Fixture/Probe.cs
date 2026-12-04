using System;
using System.Runtime.CompilerServices;

namespace StructWords
{
    // A blittable struct read as Int32 words through a `ref int` alias (#232: Guid.GetHashCode @0x1 and Guid.EqualsCore
    // @0x24 read their 16 bytes as four ints with Unsafe.AsRef(in _a) and Unsafe.Add; Stage 720).
    public readonly struct Packet
    {
        private readonly int _id;
        private readonly short _left, _right;
        private readonly byte _a, _b, _c, _d;

        public Packet(int id, short left, short right, byte a, byte b, byte c, byte d)
        {
            _id = id; _left = left; _right = right; _a = a; _b = b; _c = c; _d = d;
        }

        // The same reads as Guid.GetHashCode: word 0, then words 1 and 2 through Unsafe.Add.
        public int Words()
        {
            ref int words = ref Unsafe.AsRef(in _id);
            return words ^ Unsafe.Add(ref words, 1) * 31 ^ Unsafe.Add(ref words, 2) * 961;
        }

        // The same reads as Guid.EqualsCore, through two `ref Packet` parameters.
        public static bool Same(ref Packet left, ref Packet right)
        {
            ref int a = ref Unsafe.AsRef(in left._id);
            ref int b = ref Unsafe.AsRef(in right._id);
            return a == b && Unsafe.Add(ref a, 1) == Unsafe.Add(ref b, 1) && Unsafe.Add(ref a, 2) == Unsafe.Add(ref b, 2);
        }
    }

    public static class Probe
    {
        private static Guid Sample() => new Guid(unchecked((int)0xf4030201), -7, 0x0807, 9, 10, 11, 12, 13, 14, 15, 0xf6);

        public static int GuidHash() => Sample().GetHashCode();

        public static int GuidEquality()
        {
            var first = Sample();
            var copy = Sample();
            var other = new Guid(0x01020304, 5, 6, 7, 8, 9, 10, 11, 12, 13, 99);
            return (first == copy ? 1 : 0) + (first != other ? 2 : 0) + (first.Equals(copy) ? 4 : 0) + (first.Equals(other) ? 8 : 0);
        }

        public static int EmptyGuid() => Guid.Empty.GetHashCode() + (default(Guid) == Guid.Empty ? 7 : 0);

        // Negative shorts and high bytes check that each field contributes only its own bytes.
        public static int LibraryWords() => new Packet(-2, -3, 0x7123, 0x80, 0xff, 1, 0xfe).Words() + default(Packet).Words();

        public static int LibraryEquality()
        {
            var left = new Packet(5, -1, 2, 3, 4, 5, 6);
            var same = new Packet(5, -1, 2, 3, 4, 5, 6);
            var different = new Packet(5, -1, 2, 3, 4, 5, 7);
            return (Packet.Same(ref left, ref same) ? 1 : 0) + (Packet.Same(ref left, ref different) ? 2 : 0);
        }

        // Through a class field's address.
        private sealed class Holder { public Packet Value = new Packet(9, 8, 7, 6, 5, 4, 3); }

        public static int LibraryThroughReference()
        {
            var holder = new Holder();
            var local = new Packet(9, 8, 7, 6, 5, 4, 3);
            return Packet.Same(ref holder.Value, ref local) ? 11 : 13;
        }

        public static int All()
        {
            int hash = 17;
            foreach (int value in new[] { GuidHash(), GuidEquality(), EmptyGuid(), LibraryWords(), LibraryEquality(),
                LibraryThroughReference() })
                hash = unchecked(hash * 31 + value);
            return hash;
        }
    }
}
