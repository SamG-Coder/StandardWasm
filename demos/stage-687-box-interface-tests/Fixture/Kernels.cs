using System;

namespace BoxInterfaceTests
{
    public struct Plain { public int X; public override string ToString() => "P" + X; }

    public struct Measured : IFormattable
    {
        public int X;
        public string ToString(string format, IFormatProvider provider) => "M" + X;
        public override string ToString() => "m" + X;
    }

    // Each kernel reaches `box !!0; isinst I` for a closed value type T, in the shape of CoreLib's
    // DefaultInterpolatedStringHandler.AppendFormatted<T> (`value is IFormattable`).
    public static class Kernels
    {
        // `box; isinst; brfalse`: the result decides a branch.
        private static int Kind<T>(T value) => value is IFormattable ? 1 : value is IComparable ? 2 : 3;

        // `box; isinst; stloc`: the result itself is kept, then tested. (An interface call on it would reach the
        // dispatcher, which is not what this stage checks.)
        private static int Kept<T>(T value)
        {
            var formattable = value as IFormattable;
            return formattable == null ? 1 : 2;
        }

        public static int Primitives() => Kind(12) * 1000 + Kind(12L) * 100 + Kind(true) * 10 + Kind('c');

        public static int Structs() => Kind(new Plain { X = 1 }) * 10 + Kind(new Measured { X = 2 });

        public static int KeptResult() => Kept(new Measured { X = 7 }) * 100 + Kept(new Plain { X = 1 }) * 10 + Kept(42);

        // A runtime type descriptor widened to Object (decision 0110): RuntimeType implements no IFormattable, so the
        // checked interface test gives false for it, beside an Object that is a boxed int (true).
        public static int DescriptorReceiver()
        {
            object type = typeof(Plain), number = 5;
            return (type is IFormattable ? 1 : 0) + Kept(type) * 10 + Kept(number) * 100;
        }
    }
}
