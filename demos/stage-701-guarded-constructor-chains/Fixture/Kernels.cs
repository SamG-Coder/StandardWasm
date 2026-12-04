using System;

namespace GuardedConstructorChains
{
    // The shape of System.Guid's Guid(byte[] b) : this(new ReadOnlySpan<byte>(b ?? throw new ArgumentNullException(...))):
    // a struct constructor chained on its own receiver, whose argument tests a value for null and throws.
    public struct Id
    {
        public readonly int Sum, Count;

        public Id(int[] values) : this(values ?? throw new ArgumentNullException(nameof(values)), 0) { }

        public Id(string text) : this((text ?? throw new ArgumentNullException(nameof(text))).Length, 1) { }

        private Id(int[] values, int start)
        {
            int sum = 0;
            for (int i = start; i < values.Length; i++) sum += values[i];
            Sum = sum;
            Count = values.Length - start;
        }

        private Id(int length, int marker)
        {
            Sum = length * 10 + marker;
            Count = length;
        }
    }

    // Compiled strictly: every kernel builds and must return the x86 CLR's value.
    public static class Kernels
    {
        public static int ChainedWithArray()
        {
            var values = new int[3];
            values[0] = 3; values[1] = 4; values[2] = 5;
            var id = new Id(values);
            return id.Sum * 100 + id.Count;
        }

        public static int ChainedWithString() { var id = new Id("guard"); return id.Sum * 100 + id.Count; }

        // The null path throws ArgumentNullException before the chained constructor runs.
        public static int NullThrows()
        {
            try { return new Id((int[])null).Sum; }
            catch (ArgumentNullException e) { return e.ParamName == "values" ? -1 : -2; }
        }

        public static int NullStringThrows()
        {
            try { return new Id((string)null).Sum; }
            catch (ArgumentNullException) { return -3; }
        }
    }
}
