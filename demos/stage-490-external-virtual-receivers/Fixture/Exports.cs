using System;

namespace ExternalReceiverFixture
{
    // Decision 0143: every export below exchanges classes with the host. Make, MakeTriangle, Hold
    // and Line create receivers; the other exports take them back as parameters and dispatch.
    public static class Exports
    {
        public static Shape Make(int kind, int size)
        {
            if (kind == 0) return new Rect(size, size + 1);
            if (kind == 1) return new Square(size);
            if (kind == 2) return new Triangle(size, size + 2);
            if (kind == 3) return new Circle(size);
            return null;
        }

        public static Triangle MakeTriangle(int baseLength, int height) => new Triangle(baseLength, height);

        public static Holder Hold(Shape shape) =>
            new Holder { Item = shape, Measured = shape, Items = new Shape[] { shape, new Circle(1), new Square(2), null } };

        public static Shape[] Line(int size) => new Shape[] { new Rect(size, 2), new Triangle(size, 4), new Square(size), new Circle(size) };

        // Parameter receivers. A null receiver raises NullReferenceException, as on the CLR.
        public static int AreaOf(Shape shape)
        {
            try { return shape.Area(); }
            catch (NullReferenceException) { return -1; }
        }

        public static int SidesOf(Shape shape)
        {
            try { return shape.Sides(); }
            catch (NullReferenceException) { return -1; }
        }

        public static int NameLength(Shape shape)
        {
            try { return shape.Name().Length; }
            catch (NullReferenceException) { return -1; }
        }

        // Interface dispatch through the base class's implementation.
        public static int MeasureOf(Shape shape)
        {
            IMeasured measured = shape;
            try { return measured.Measure(); }
            catch (NullReferenceException) { return -1; }
        }

        public static int TwiceOf(Shape shape)
        {
            try { return shape.Twice(); }
            catch (NullReferenceException) { return -1; }
        }

        // A sealed receiver needs no dispatcher.
        public static int TriangleArea(Triangle triangle) => triangle.Area() + triangle.Sides();

        // Field receivers.
        public static int HeldArea(Holder holder)
        {
            try { return holder.Item.Area(); }
            catch (NullReferenceException) { return -1; }
        }

        public static int HeldMeasure(Holder holder)
        {
            try { return holder.Measured.Measure(); }
            catch (NullReferenceException) { return -1; }
        }

        // Array-element receivers, including a null element.
        public static int HeldItems(Holder holder)
        {
            int total = 0;
            foreach (Shape shape in holder.Items)
            {
                if (shape == null) { total += 1000; continue; }
                total = total * 7 + shape.Area() + shape.Sides();
            }
            return total;
        }

        public static int Total(Shape[] shapes)
        {
            int total = 0;
            for (int i = 0; i < shapes.Length; i++) total = total * 5 + shapes[i].Measure() + shapes[i].Name().Length;
            return total;
        }

        // The receiver arrives as a field of a host-held holder after the host replaced it.
        public static int Swap(Holder holder, Shape shape)
        {
            holder.Item = shape;
            return HeldArea(holder);
        }
    }

    public static class Rejected
    {
        // An interface-typed export parameter is eqref to Wasm and stays a located -2.
        public static int InterfaceParameter(IMeasured measured) => measured.Measure();
    }
}
