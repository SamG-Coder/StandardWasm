using System;

namespace ExternalReceiverFixture
{
    public interface IMeasured
    {
        int Measure();
    }

    // Abstract slot, a virtual slot with a default body, and an interface implemented by the base.
    public abstract class Shape : IMeasured
    {
        public abstract int Area();
        public virtual int Sides() => 0;
        public virtual string Name() => "shape";
        public virtual int Measure() => Area() * 10 + Sides();
        // A non-virtual method whose own `this` receiver is not exact.
        public int Twice() => Area() * 2;
    }

    public class Rect : Shape
    {
        protected readonly int Width, Height;
        public Rect(int width, int height) { Width = width; Height = height; }
        public override int Area() => Width * Height;
        public override int Sides() => 4;
        public override string Name() => "rect";
    }

    // An override chain: Square overrides Rect's override and calls it through `base`.
    public class Square : Rect
    {
        public Square(int side) : base(side, side) { }
        public override int Area() => base.Area() + 1;
        public override string Name() => "square";
        public override int Measure() => -base.Measure();
    }

    public sealed class Triangle : Shape
    {
        private readonly int baseLength, height;
        public Triangle(int baseLength, int height) { this.baseLength = baseLength; this.height = height; }
        public override int Area() => baseLength * height / 2;
        public override int Sides() => 3;
    }

    // Inherits Sides, Name and Measure from Shape.
    public class Circle : Shape
    {
        private readonly int radius;
        public Circle(int radius) { this.radius = radius; }
        public override int Area() => 3 * radius * radius;
    }

    // Never allocated by reached code, so its overrides are never selected or compiled.
    public class Unreached : Shape
    {
        public override int Area() => throw new InvalidOperationException();
    }

    public class Holder
    {
        public Shape Item;
        public IMeasured Measured;
        public Shape[] Items;
    }
}
