using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace PrimitiveArrayIndexOfFixture
{
    // Stage 821 (#232, swarm G4). Array.IndexOf<T> over a primitive T searches with
    // SpanHelpers.IndexOfValueType(..., Unsafe.BitCast<T, int>(value), ...), and its packed char path uses
    // BitCast<char, short>. Unsafe.BitCast compiled as CoreLib wrote it reads through an Unsafe.As<T, byte> placeholder
    // and threw, so every Array.IndexOf, List<T>.Contains/IndexOf and SZArrayHelper.Contains over int, uint, long, ulong
    // or char failed at run time.
    public static class Kernels
    {
        public static int Ints() => Array.IndexOf(new[] { 4, 5, 6 }, 6) * 10 + Array.IndexOf(new[] { 4, 5 }, 9) + 5;

        public static int UnsignedInts() => Array.IndexOf(new uint[] { 1, 0xFFFFFFFF }, 0xFFFFFFFFu);

        public static int Longs() => Array.IndexOf(new long[] { 1L << 40, -3 }, -3L) * 10 + Array.IndexOf(new long[] { 1L << 40 }, 0L) + 5;

        public static int UnsignedLongs() => Array.IndexOf(new ulong[] { 7, ulong.MaxValue }, ulong.MaxValue);

        public static int Chars() => Array.IndexOf(new[] { 'a', 'b', '￿' }, '￿') * 10 + Array.IndexOf(new[] { 'x' }, 'y') + 5;

        public static int IntRange() => Array.IndexOf(new[] { 1, 2, 1, 2 }, 1, 1, 3);

        public static int ListOfInts()
        {
            var list = new List<int> { 3, 4, 5 };
            return (list.Contains(5) ? 100 : 0) + list.IndexOf(4) * 10 + (list.Contains(9) ? 1 : 0);
        }

        public static int CollectionContains()
        {
            ICollection<int> collection = new[] { 1, 2, 3 };
            return (collection.Contains(2) ? 10 : 0) + (collection.Contains(7) ? 1 : 0);
        }

        public static int ReadOnlyContains()
        {
            var view = Array.AsReadOnly(new[] { 3, 4, 5 });
            return view.Count * 100 + view.IndexOf(4) * 10 + (view.Contains(5) ? 1 : 0);
        }

        public static int BitCasts() =>
            (int)Unsafe.BitCast<int, uint>(-1) + (Unsafe.BitCast<uint, int>(5) == 5 ? 10 : 0) +
            Unsafe.BitCast<char, short>('￿') * 100 + Unsafe.BitCast<short, ushort>(-2) * 1000;
    }
}
