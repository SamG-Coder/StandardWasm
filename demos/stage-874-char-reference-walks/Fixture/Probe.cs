using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace CharReferenceWalks;

// #232 (G1b): CoreLib's BitmapCharSearchValues.IndexOfAny<TNegator>(ref char, int) walks a read-only `ref char` that
// GetReference(ReadOnlySpan<char>) returned, through two ref locals:
//   ref char end = ref Unsafe.Add(ref start, length); ref char cur = ref start;
//   while (!Unsafe.AreSame(ref cur, ref end)) { char c = cur; ...; cur = ref Unsafe.Add(ref cur, 1); }
//   return (int)((nuint)Unsafe.ByteOffset(ref start, ref cur) / sizeof(char));
public static class Probe
{
    // The same walk in ordinary library code.
    private static int IndexOfVowel(ref char start, int length)
    {
        ref char end = ref Unsafe.Add(ref start, length);
        ref char current = ref start;
        while (!Unsafe.AreSame(ref current, ref end))
        {
            char c = current;
            if (c == 'a' || c == 'e' || c == 'i' || c == 'o' || c == 'u')
                return (int)((nuint)Unsafe.ByteOffset(ref start, ref current) / sizeof(char));
            current = ref Unsafe.Add(ref current, 1);
        }
        return -1;
    }

    // The reverse walk (BitmapCharSearchValues.LastIndexOfAny).
    private static int LastIndexOfVowel(ref char start, int length)
    {
        ref char current = ref Unsafe.Add(ref start, length);
        while (!Unsafe.AreSame(ref current, ref start))
        {
            current = ref Unsafe.Add(ref current, -1);
            char c = current;
            if (c == 'a' || c == 'e' || c == 'i' || c == 'o' || c == 'u')
                return (int)((nuint)Unsafe.ByteOffset(ref start, ref current) / sizeof(char));
        }
        return -1;
    }

    private static int First(ReadOnlySpan<char> text) => IndexOfVowel(ref MemoryMarshal.GetReference(text), text.Length);
    private static int Last(ReadOnlySpan<char> text) => LastIndexOfVowel(ref MemoryMarshal.GetReference(text), text.Length);

    public static int LibraryWalks() =>
        First("xyzzy-bcd-o") * 1000000 + Last("strength and") * 10000 + (First("rhythm") + 2) * 100 + First("".AsSpan()) + 50;

    public static int SliceWalks()
    {
        string text = "abcdefghij";
        return First(text.AsSpan(1)) * 100 + Last(text.AsSpan(0, 7)) * 10 + First(text.AsSpan(5, 3));
    }

    // BitmapCharSearchValues' own shape: an instance generic over a static-abstract negator, testing a uint[] bitmap.
    public interface INegator { static abstract bool NegateIfNeeded(bool result); }
    public struct DontNegate : INegator { public static bool NegateIfNeeded(bool result) => result; }
    public struct Negate : INegator { public static bool NegateIfNeeded(bool result) => !result; }

    public sealed class CharBitmap
    {
        private readonly uint[] _bitmap;

        public CharBitmap(string values, int maxInclusive)
        {
            _bitmap = new uint[(maxInclusive + 32) / 32];
            foreach (char c in values) _bitmap[c >> 5] |= 1u << c;
        }

        private static bool Contains(uint[] bitmap, int value)
        {
            uint offset = (uint)(value >> 5);
            return offset < (uint)bitmap.Length && (bitmap[offset] & (1u << value)) != 0;
        }

        public int IndexOfAny(ReadOnlySpan<char> span) => IndexOfAny<DontNegate>(ref MemoryMarshal.GetReference(span), span.Length);
        public int IndexOfAnyExcept(ReadOnlySpan<char> span) => IndexOfAny<Negate>(ref MemoryMarshal.GetReference(span), span.Length);
        public int LastIndexOfAny(ReadOnlySpan<char> span) => LastIndexOfAny<DontNegate>(ref MemoryMarshal.GetReference(span), span.Length);

        private int IndexOfAny<TNegator>(ref char searchSpace, int searchSpaceLength) where TNegator : struct, INegator
        {
            ref char searchSpaceEnd = ref Unsafe.Add(ref searchSpace, searchSpaceLength);
            ref char cur = ref searchSpace;
            uint[] bitmap = _bitmap;
            while (!Unsafe.AreSame(ref cur, ref searchSpaceEnd))
            {
                char c = cur;
                if (TNegator.NegateIfNeeded(Contains(bitmap, c)))
                    return (int)((nuint)Unsafe.ByteOffset(ref searchSpace, ref cur) / sizeof(char));
                cur = ref Unsafe.Add(ref cur, 1);
            }
            return -1;
        }

        private int LastIndexOfAny<TNegator>(ref char searchSpace, int searchSpaceLength) where TNegator : struct, INegator
        {
            uint[] bitmap = _bitmap;
            while (--searchSpaceLength >= 0)
            {
                char c = Unsafe.Add(ref searchSpace, searchSpaceLength);
                if (TNegator.NegateIfNeeded(Contains(bitmap, c))) break;
            }
            return searchSpaceLength;
        }
    }

    public static int BitmapSearches()
    {
        var bitmap = new CharBitmap("éā–;", 0x2013);
        ReadOnlySpan<char> text = "café – a;b";
        return bitmap.IndexOfAny(text) * 10000 + bitmap.LastIndexOfAny(text) * 100 + bitmap.IndexOfAnyExcept("é;x") * 10 +
            (bitmap.IndexOfAny("plain") + 2);
    }

    // CoreLib's own BitmapCharSearchValues. Without SSE4.1 (as in Wasm) SearchValues.Create picks it over the
    // probabilistic map once the set has many values; 300 non-contiguous ones (U+0100, U+0102, ..., U+0356) are enough,
    // and on x86 the cost estimate picks it too.
    private static readonly SearchValues<char> Alternate = SearchValues.Create(AlternateValues());

    private static char[] AlternateValues()
    {
        var values = new char[300];
        for (int i = 0; i < values.Length; i++) values[i] = (char)(0x100 + 2 * i);
        return values;
    }

    public static int AlternateSearchValues()
    {
        ReadOnlySpan<char> text = "abācĄd͖͗e";
        return text.IndexOfAny(Alternate) * 1000 + text.LastIndexOfAny(Alternate) * 10 + text.IndexOfAnyExcept(Alternate) +
            ("plain".AsSpan().IndexOfAny(Alternate) + 2) * 100000 + (Alternate.Contains('Ȁ') ? 7 : 0) +
            (Alternate.Contains('ȁ') ? 70 : 0);
    }

    public static int All() =>
        LibraryWalks() % 9973 + SliceWalks() * 3 + BitmapSearches() + AlternateSearchValues() % 99991;
}
