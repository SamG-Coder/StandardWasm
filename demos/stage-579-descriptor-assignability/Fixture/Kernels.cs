using System;

namespace DescriptorAssignability
{
    // Decision 0188 (#329 swarm G4): Type.IsAssignableFrom with a receiver that is not a typeof literal, as in
    // WinForms' and TypeConverter's `componentType.IsAssignableFrom(type)`. Stage 231 covers literal receivers.
    public interface IShape { }
    public interface IPolygon : IShape { }
    public class Shape : IShape { }
    public class Polygon : Shape, IPolygon { }
    public sealed class Square : Polygon { }
    public sealed class Unrelated { }
    public class Box<T> : Shape { }

    public static class Kernels
    {
        private static Type s_target;
        private static Type s_source;

        // The receiver is a parameter: only known at run time.
        private static bool Check(Type target, Type source) => target.IsAssignableFrom(source);

        private static int Bit(Type target, Type source, int bit) => Check(target, source) ? 1 << bit : 0;

        public static int ClassBases() =>
            Bit(typeof(Shape), typeof(Shape), 0) | Bit(typeof(Shape), typeof(Polygon), 1) | Bit(typeof(Shape), typeof(Square), 2) |
            Bit(typeof(Shape), typeof(Unrelated), 3) | Bit(typeof(Shape), typeof(object), 4) |
            Bit(typeof(Square), typeof(Polygon), 5) | Bit(typeof(Square), typeof(Square), 6) | Bit(typeof(Square), typeof(Shape), 7);

        public static int Interfaces() =>
            Bit(typeof(IShape), typeof(Shape), 0) | Bit(typeof(IShape), typeof(Square), 1) | Bit(typeof(IShape), typeof(IPolygon), 2) |
            Bit(typeof(IShape), typeof(Unrelated), 3) | Bit(typeof(IShape), typeof(IShape), 4) |
            Bit(typeof(IPolygon), typeof(Polygon), 5) | Bit(typeof(IPolygon), typeof(Shape), 6) | Bit(typeof(IPolygon), typeof(IShape), 7);

        public static int ObjectTarget() =>
            Bit(typeof(object), typeof(Shape), 0) | Bit(typeof(object), typeof(IShape), 1) |
            Bit(typeof(object), typeof(Unrelated), 2) | Bit(typeof(object), typeof(object), 3);

        public static int ClosedGenericSource() =>
            Bit(typeof(Shape), typeof(Box<int>), 0) | Bit(typeof(Shape), typeof(Box<string>), 1) |
            Bit(typeof(IShape), typeof(Box<Unrelated>), 2) | Bit(typeof(Unrelated), typeof(Box<int>), 3);

        // Type.IsSubclassOf (decision 0188): a strict base-class walk; Object is a superclass of everything but itself,
        // interfaces included; a null argument throws ArgumentNullException("type").
        private static bool Sub(Type type, Type candidate) => type.IsSubclassOf(candidate);

        private static int SubBit(Type type, Type candidate, int bit) => Sub(type, candidate) ? 1 << bit : 0;

        public static int SubclassChains() =>
            SubBit(typeof(Square), typeof(Shape), 0) | SubBit(typeof(Shape), typeof(Shape), 1) | SubBit(typeof(Polygon), typeof(Square), 2) |
            SubBit(typeof(IShape), typeof(object), 3) | SubBit(typeof(object), typeof(object), 4) | SubBit(typeof(IPolygon), typeof(IShape), 5) |
            SubBit(typeof(Square), typeof(IShape), 6) | SubBit(typeof(Box<int>), typeof(Shape), 7) | SubBit(typeof(Square), typeof(object), 8) |
            SubBit(typeof(Unrelated), typeof(Shape), 9);

        public static int SubclassNull()
        {
            try { return Sub(typeof(Shape), null) ? 1 : 2; }
            catch (ArgumentNullException error) { return error.ParamName == "type" ? 3 : 4; }
        }

        // IsAssignableFrom(null) is false.
        public static int NullSource() => (Check(typeof(Shape), null) ? 1 : 0) + (Check(typeof(object), null) ? 2 : 0) + 4;

        // WinForms' Form.FindClosestStockType: a Type[] of typeof values, the first element assignable from the
        // argument is returned, and Form.UpdateToolStrip compares two results with Type.op_Equality. That comparison
        // demands a descriptor from the return, but the returned value is a Type[] element (a Type-class value),
        // which decision 0110 never narrows. It must stay a located diagnostic (-2), not a malformed verdict.
        private static Type ClosestStockType(Type type)
        {
            Type[] stock = { typeof(IPolygon), typeof(Shape) };
            for (int i = 0; i < stock.Length; i++)
            {
                Type candidate = stock[i];
                if (candidate.IsAssignableFrom(type)) return candidate;
            }
            return null;
        }

        public static int RejectStockTypeComparison()
        {
            object first = new Square(), second = new Box<int>();
            Type a = ClosestStockType(first.GetType());
            Type b = ClosestStockType(second.GetType());
            return a != null && b != null && a == b ? 1 : 2;
        }

        // Receivers and sources from fields and GetType().
        public static int FieldsAndGetType()
        {
            s_target = new Polygon().GetType();
            s_source = new Square().GetType();
            int result = s_target.IsAssignableFrom(s_source) ? 1 : 0;
            result |= s_source.IsAssignableFrom(s_target) ? 2 : 0;
            object shape = new Shape();
            result |= Check(s_target, shape.GetType()) ? 4 : 0;
            result |= Check(shape.GetType(), s_source) ? 8 : 0;
            return result;
        }
    }
}
