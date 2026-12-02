using System;

namespace SiblingClassJoins;

// Sweep of #329 (the top Stage 117 census -1 site, System.Random::.ctor): a conditional that
// pushes one of two sibling classes joins two stack states with different classes. Valid IL
// merges them to the closest common base class (ECMA-335 III.1.8.1.3).
public abstract class Shape
{
    public abstract int Area();
    public virtual int Sides => 0;
}

public sealed class Square : Shape
{
    private readonly int side;
    public Square(int side) => this.side = side;
    public override int Area() => side * side;
    public override int Sides => 4;
}

public class Triangle : Shape
{
    protected readonly int b, h;
    public Triangle(int b, int h) { this.b = b; this.h = h; }
    public override int Area() => b * h / 2;
    public override int Sides => 3;
}

public sealed class RightTriangle : Triangle
{
    public RightTriangle(int a) : base(a, a) { }
    public override int Area() => base.Area() + 1;
}

public interface IWeighted { int Weight { get; } }
public class Heavy : IWeighted { public int Weight => 90; }
public sealed class Light : Heavy { }
public sealed class Feather : IWeighted { public int Weight => 1; }

public sealed class Holder
{
    private Shape shape;
    public Holder(bool square) => shape = square ? new Square(5) : new Triangle(6, 4);
    public int Area => shape.Area() * 10 + shape.Sides;
}

public static class Probe
{
    private static Shape Pick(int selection) => selection == 0 ? new Square(3) : new Triangle(4, 5);

    public static int ReturnedJoin() => Pick(0).Area() * 1000 + Pick(1).Area();

    public static int FieldJoin() => new Holder(true).Area * 1000 + new Holder(false).Area;

    // A deeper sibling: RightTriangle : Triangle : Shape and Square : Shape merge to Shape.
    private static int Deeper(bool right)
    {
        Shape shape = right ? new RightTriangle(4) : new Square(2);
        return shape.Area() * 10 + shape.Sides;
    }

    public static int DeeperJoin() => Deeper(true) * 1000 + Deeper(false);

    // The join passes the merged value straight to a call taking the base class.
    private static int Measure(Shape shape) => shape.Area();
    public static int ArgumentJoin()
    {
        int total = 0;
        for (int i = 0; i < 4; i++) total = total * 100 + Measure(i % 2 == 0 ? new Square(i + 1) : new Triangle(i, 2));
        return total;
    }

    // Classes related only through an interface merge to Object in the stack state; the C# cast
    // to the interface keeps the join typed, as Roslyn emits it.
    public static int InterfaceJoin()
    {
        int total = 0;
        for (int i = 0; i < 3; i++)
        {
            IWeighted weighted = i == 0 ? new Light() : i == 1 ? (IWeighted)new Feather() : new Heavy();
            total = total * 100 + weighted.Weight;
        }
        return total;
    }
}
