using System.Drawing;

namespace ConstructorVirtualArguments
{
    public abstract class Shape
    {
        public abstract int Width { get; }
        public virtual int Height => 3;
        public int Calls;
    }

    public sealed class Box : Shape
    {
        public override int Width { get { Calls++; return 8; } }
        public override int Height { get { Calls++; return 6; } }
    }

    public struct Pair
    {
        public int A, B;
        public Pair(int a, int b) { A = a; B = b; }
    }

    public sealed class Holder
    {
        public Pair Value;
    }

    // Stage 693 (#329 lane C3b): a value constructor called in place on an address (`ldloca p; <args>; call .ctor`)
    // whose arguments call virtual members, as WinForms' Form.OnVisibleChanged builds `new Point(x + size.Width / 2,
    // ...)` and LayoutUtils.Stretch builds a Size. The pending address survives callvirts that consume only operands above
    // it, as it already survived ordinary calls.
    public static class Kernels
    {
        static Shape Make() => new Box();

        public static int LocalWithVirtualArguments()
        {
            Shape shape = Make();
            Pair p;
            p = new Pair(shape.Width / 2 + 1, shape.Height);
            return p.A * 10 + p.B;
        }

        public static int DrawingPoint()
        {
            Shape shape = Make();
            Point p = new Point(shape.Width + 1, shape.Height * 2);
            return p.X * 100 + p.Y;
        }

        public static int FieldWithVirtualArguments()
        {
            Shape shape = Make();
            var holder = new Holder();
            holder.Value = new Pair(shape.Height, shape.Width);
            return holder.Value.A * 10 + holder.Value.B;
        }

        // Argument evaluation order and side effects: both getters run once, left to right, before the constructor.
        public static int EvaluationOrder()
        {
            Shape shape = Make();
            Pair p = new Pair(shape.Calls * 100 + shape.Width, shape.Calls * 100 + shape.Height);
            return p.A * 1000 + p.B;
        }
    }
}
