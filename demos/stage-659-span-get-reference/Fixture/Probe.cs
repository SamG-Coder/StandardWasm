using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace SpanReferences
{
    // MemoryMarshal.GetReference(span) is `ref span._reference`: a reference to the span's first element.
    // CoreLib uses it throughout its span helpers, and TaiwanCalendar's initialization reaches it (Stage 658).
    // The cases read and write through it, and through Unsafe.Add from it, over arrays, strings, slices and
    // stackalloc'd (native) spans of char, byte and int.
    public static class Probe
    {
        public static int CharArray()
        {
            char[] array = { 'a', 'b', 'c', 'd' };
            Span<char> span = new Span<char>(array).Slice(1);
            ref char first = ref MemoryMarshal.GetReference(span);
            first = 'x';
            return array[1] * 1000 + Unsafe.Add(ref first, 2);
        }

        public static int StringChars()
        {
            ReadOnlySpan<char> text = "hello".AsSpan(2);
            ref char first = ref MemoryMarshal.GetReference(text);
            return first * 1000 + Unsafe.Add(ref first, 2);
        }

        public static int StackChars()
        {
            Span<char> span = stackalloc char[3];
            span[2] = 'q';
            ref char first = ref MemoryMarshal.GetReference(span);
            first = 'p';
            return span[0] * 1000 + Unsafe.Add(ref first, 2);
        }

        public static int Bytes()
        {
            byte[] array = { 1, 2, 3 };
            ref byte first = ref MemoryMarshal.GetReference(new Span<byte>(array).Slice(1));
            return first * 10 + Unsafe.Add(ref first, 1);
        }

        public static int Ints()
        {
            Span<int> span = stackalloc int[4];
            span[3] = -7;
            ref int first = ref MemoryMarshal.GetReference(span.Slice(1));
            first = 11;
            return span[1] * 100 + Unsafe.Add(ref first, 2);
        }

        public static int ReadOnlyInts()
        {
            ReadOnlySpan<int> span = new[] { 4, 5, 6 };
            return MemoryMarshal.GetReference(span) * 10 + Unsafe.Add(ref MemoryMarshal.GetReference(span), 1);
        }

        // MemoryExtensions.AsSpan<T>(T[], int start): the tail of the array; writes reach it; null admits only 0;
        // a start past the end throws ArgumentOutOfRangeException.
        public static int ArrayTails()
        {
            byte[] bytes = { 1, 2, 3, 4 };
            Span<byte> byteTail = bytes.AsSpan(1);
            byteTail[0] = 9;
            char[] chars = { 'a', 'b', 'c' };
            Span<char> charTail = chars.AsSpan(3);
            int[] ints = { 7, 8 };
            Span<int> intTail = ints.AsSpan(0);
            bool[] flags = { false, true };
            Span<bool> flagTail = flags.AsSpan(1);
            int[]? none = null;
            int result = bytes[1] * 1000 + byteTail.Length * 100 + charTail.Length * 10 + intTail[1] + (flagTail[0] ? 5 : 0);
            result += none.AsSpan(0).IsEmpty ? 10000 : 0;
            try { _ = none.AsSpan(1); } catch (ArgumentOutOfRangeException) { result += 100000; }
            try { _ = ints.AsSpan(3); } catch (ArgumentOutOfRangeException) { result += 1000000; }
            return result;
        }

        // Span<T>(ref T, int) through MemoryMarshal.CreateSpan / CreateReadOnlySpan (CoreLib 31681/31682, startup traps):
        // spans over array elements, string data and a stackalloc'd (native) view; writes reach the original storage.
        // (A `ref byte` argument is typed as read-only static byte data in this compiler, a separate gap, so byte spans
        // from references are left out.)
        public static int SpansFromReferences()
        {
            char[] chars = { 'a', 'b', 'c', 'd' };
            Span<char> middle = MemoryMarshal.CreateSpan(ref chars[1], 2);
            middle[1] = 'z';
            ReadOnlySpan<char> text = MemoryMarshal.CreateReadOnlySpan(ref MemoryMarshal.GetReference("hello".AsSpan()), 4);
            int[] ints = { 1, 2, 3 };
            Span<int> tail = MemoryMarshal.CreateSpan(ref ints[1], 2);
            tail[0] = 20;
            Span<int> stack = stackalloc int[3];
            Span<int> stackTail = MemoryMarshal.CreateSpan(ref stack[1], 2);
            stackTail[1] = 9;
            return chars[2] * 100000 + text[3] * 1000 + text.Length * 100 + ints[1] + stack[2] * 10 + middle.Length;
        }

        // FormattingHelpers.CountDigits(ulong) (a startup trap): a ReadOnlySpan<byte> table indexed by (int)Log2(value),
        // then GetReference + Unsafe.Add over a static ReadOnlySpan<ulong>. Reached through ulong.TryFormat.
        public static int CountedDigits()
        {
            Span<char> buffer = stackalloc char[24];
            ulong big = 12345678901234UL, small = 7;
            int total = 0;
            if (big.TryFormat(buffer, out int written)) total += written * 100 + buffer[written - 1];
            if (small.TryFormat(buffer, out written)) total += written * 10000;
            return total;
        }

        // Span<T>.ToArray(): UTF8EncodingSealed.GetBytesForSmallInput copies its stackalloc'd byte buffer this way.
        // Native (stackalloc) and managed owners, a slice, and the default span (an empty array).
        private static char[] Copy(ReadOnlySpan<char> text) => text.ToArray();

        public static int SpansToArrays()
        {
            Span<byte> stack = stackalloc byte[4];
            stack[1] = 7;
            stack[3] = 250;
            byte[] bytes = stack.Slice(1).ToArray();
            char[] chars = "hello".AsSpan(1, 3).ToArray();
            int[] ints = new Span<int>(new[] { 5, 6, 7 }).Slice(1).ToArray();
            char[] none = Copy(default);
            ints[0] = 60;
            return bytes.Length * 1000000 + bytes[0] * 10000 + bytes[2] + chars[2] * 1000 + ints[0] * 10 + ints[1] + none.Length;
        }

        // Buffer.Memmove<char> into storage other than a fresh string (SpanHelpers.Memmove, the first startup trap on
        // G4's list): string.ToCharArray, ToCharArray(start, length) and string.CopyTo into a char[].
        public static int CharacterMoves()
        {
            char[] all = "hello world".ToCharArray();
            char[] part = "hello world".ToCharArray(6, 5);
            char[] target = { '-', '-', '-', '-', '-', '-' };
            "abcdef".CopyTo(2, target, 1, 3);
            return all.Length * 100000 + all[4] * 100 + part[0] + target[1] * 1000 + target[3] + target[5];
        }

        // GetReference<bool>: Span<bool> shares the byte span representation; `ref bool` reads and writes the array.
        public static int Bools()
        {
            bool[] flags = { false, true };
            ref bool first = ref MemoryMarshal.GetReference(new Span<bool>(flags));
            bool before = first;
            first = true;
            ref bool second = ref MemoryMarshal.GetReference(new ReadOnlySpan<bool>(flags).Slice(1));
            return (before ? 1 : 0) + (flags[0] ? 10 : 0) + (second ? 100 : 0);
        }

        // Span<char>(char[], int, int) through MemoryExtensions.AsSpan(T[], int, int), and directly; writes reach the array.
        public static int CharArrayRanges()
        {
            char[] array = { 'a', 'b', 'c', 'd', 'e' };
            Span<char> middle = array.AsSpan(1, 3);
            middle[0] = 'x';
            var tail = new Span<char>(array, 3, 2);
            return array[1] * 10000 + middle.Length * 1000 + tail[1] + middle[2];
        }

        // ReadOnlySpan<int>(int[], int, int) and the CLR's range checks (ArgumentOutOfRangeException; null admits only (0, 0)).
        public static int IntArrayRanges()
        {
            int[] array = { 5, 6, 7, 8 };
            var view = new ReadOnlySpan<int>(array, 2, 2);
            int result = view[0] * 100 + view[1] + view.Length * 1000;
            try { _ = new ReadOnlySpan<int>(array, 3, 2); } catch (ArgumentOutOfRangeException) { result += 10000; }
            int[]? none = null;
            result += new ReadOnlySpan<int>(none, 0, 0).IsEmpty ? 100000 : 0;
            return result;
        }

        // An empty slice's reference (one past the end) can be formed; moving back one element reads the last.
        public static int EmptySlice()
        {
            char[] array = { 'a', 'b' };
            ref char end = ref MemoryMarshal.GetReference(new Span<char>(array).Slice(2));
            return Unsafe.Add(ref end, -1);
        }
    }
}
