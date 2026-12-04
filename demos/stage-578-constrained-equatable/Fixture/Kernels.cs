using System;

namespace ConstrainedEquatable
{
    // CoreLib's GenericEqualityComparer<T>.Equals, the next stop on Exception.Message in a trapping WinForms
    // build (#329, lane G report): `ldarga.s 1; ldarg.2; constrained. !T; callvirt IEquatable<T>::Equals`.
    // The same IL in an ordinary generic class, closed over reference and value type arguments.
    public sealed class Comparer<T> where T : IEquatable<T>
    {
        public bool Same(T x, T y)
        {
            if (x != null)
            {
                if (y != null) return x.Equals(y);
                return false;
            }
            return y == null;
        }
    }

    public struct Point : IEquatable<Point>
    {
        public int X, Y;
        public Point(int x, int y) { X = x; Y = y; }
        public bool Equals(Point other) => X == other.X && Y == other.Y;
    }

    public sealed class Name : IEquatable<Name>
    {
        public readonly string Text;
        public Name(string text) { Text = text; }
        public bool Equals(Name other) => other != null && other.Text.Length == Text.Length && other.Text[0] == Text[0];
    }

    // A reference type that a derived class overrides through a virtual Equals(T).
    public class Shape : IEquatable<Shape>
    {
        public readonly int Sides;
        public Shape(int sides) { Sides = sides; }
        public virtual bool Equals(Shape other) => other != null && other.Sides == Sides;
    }

    public sealed class AnyShape : Shape
    {
        public AnyShape() : base(0) { }
        public override bool Equals(Shape other) => other != null;
    }

    public static class Kernels
    {
        private static int Bits(params bool[] values)
        {
            int result = 0;
            for (int i = 0; i < values.Length; i++) if (values[i]) result |= 1 << i;
            return result;
        }

        private static string Suffix() => "pha";

        // T = string: the constrained call becomes an interface call on a String receiver, which dispatches on
        // String's own Equals(string) through the interface's String arm (Stage 784; before it, a located -2).
        public static int Strings()
        {
            var comparer = new Comparer<string>();
            string a = "alpha", b = "al" + Suffix();
            return Bits(comparer.Same(a, b), comparer.Same(a, "beta"), comparer.Same(null, null), comparer.Same(a, null),
                comparer.Same(null, a));
        }

        // T = int and T = uint: the 32-bit scalar receiver calls Int32.Equals(int) / UInt32.Equals(uint) in place.
        public static int Integers()
        {
            var comparer = new Comparer<int>();
            var unsigned = new Comparer<uint>();
            return Bits(comparer.Same(3, 3), comparer.Same(3, 4), unsigned.Same(7u, 7u), unsigned.Same(7u, 0xffffffffu));
        }

        // T = char has no constrained scalar ABI yet (only 32-bit scalars share it): a located diagnostic.
        public static int RejectCharacters()
        {
            var chars = new Comparer<char>();
            return Bits(chars.Same('x', 'x'), chars.Same('x', 'y'));
        }

        public static int Structs()
        {
            var comparer = new Comparer<Point>();
            return Bits(comparer.Same(new Point(1, 2), new Point(1, 2)), comparer.Same(new Point(1, 2), new Point(2, 1)));
        }

        public static int Classes()
        {
            var comparer = new Comparer<Name>();
            var a = new Name("ab");
            return Bits(comparer.Same(a, new Name("ax")), comparer.Same(a, new Name("b")), comparer.Same(a, null),
                comparer.Same(null, null));
        }

        public static int VirtualEquals()
        {
            var comparer = new Comparer<Shape>();
            Shape any = new AnyShape();
            return Bits(comparer.Same(any, new Shape(4)), comparer.Same(new Shape(4), new Shape(4)),
                comparer.Same(new Shape(3), any));
        }
    }
}
