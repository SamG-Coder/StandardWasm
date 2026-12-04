using System;

namespace SpanOutParameters
{
    // SpanReader<T>.TryRead(int count, out ReadOnlySpan<T> value)'s shape, over spans this compiler represents:
    // the callee assigns `default` or a slice through the out parameter, and the caller passes `ldloca` of its
    // span local, then reads that local.
    public static class Readers
    {
        public static bool TryTake(ReadOnlySpan<byte> source, int count, out ReadOnlySpan<byte> value)
        {
            if (count > source.Length)
            {
                value = default;
                return false;
            }
            value = source.Slice(0, count);
            return true;
        }

        public static void Skip(ref ReadOnlySpan<char> text, int count)
        {
            ReadOnlySpan<char> current = text;
            text = current.Slice(count);
        }

        public static void Open(int[] values, out Span<int> span) => span = new Span<int>(values);

        public static void TakeThenFail(byte[] data, out ReadOnlySpan<byte> value)
        {
            value = data;
            throw new InvalidOperationException("after the write");
        }
    }

    public static class Kernels
    {
        public static int OutSlice()
        {
            byte[] data = { 7, 3, 9, 4 };
            int sum = 0;
            if (Readers.TryTake(data, 3, out ReadOnlySpan<byte> head))
                for (int i = 0; i < head.Length; i++) sum = sum * 10 + head[i];
            return sum * 10 + head.Length;
        }

        // The callee's `value = default` path: the caller's span becomes empty.
        public static int OutDefault()
        {
            byte[] data = { 1, 2 };
            ReadOnlySpan<byte> head = data;
            bool taken = Readers.TryTake(data, 5, out head);
            return (taken ? 100 : 0) + head.Length * 10 + (head.IsEmpty ? 1 : 0);
        }

        public static int RefAdvance()
        {
            ReadOnlySpan<char> text = "abcdef".AsSpan();
            Readers.Skip(ref text, 2);
            Readers.Skip(ref text, 1);
            int last = text.Length - 1;
            return text.Length * 1000 + text[0] * 10 + (text[last] == 'f' ? 1 : 0);
        }

        // An out Span<int> the caller then writes through: the writes reach the array.
        public static int OutWritable()
        {
            int[] values = { 1, 2, 3 };
            Readers.Open(values, out Span<int> span);
            span[1] = 20;
            span[2] += 5;
            return values[0] * 100 + values[1] + values[2] * 1000;
        }

        // The callee assigns the out span and then throws: the caller sees the assignment, as on the CLR.
        public static int OutBeforeThrow()
        {
            byte[] data = { 5, 6 };
            ReadOnlySpan<byte> value = default;
            try
            {
                Readers.TakeThenFail(data, out value);
            }
            catch (InvalidOperationException)
            {
                return 10 + value.Length * 100 + value[1];
            }
            return 0;
        }
    }
}
