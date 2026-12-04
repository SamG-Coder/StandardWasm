using System;
using System.Collections.Generic;

namespace TypeIsInterface
{
    public interface IShape { int Sides { get; } }
    public interface IContainer<T> { T Item { get; } }
    public sealed class Square : IShape { public int Sides => 4; }
    public class Box<T> : IContainer<T> { public T Item => default; }
    public struct Point : IShape { public int Sides => 0; }

    // Type.IsInterface on Type values (#232 row #520: TypeDescriptor.GetNodeForBaseType and
    // ReflectTypeDescriptionProvider.GetIntrinsicTypeConverter test it on the component type). Each kernel returns one bit per
    // type, compared with the x86 CLR.
    public static class Kernels
    {
        // Each kernel loops over its own Type[] local (a Type[] argument to a Type[] parameter is a separate gap).
        public static int Definitions()
        {
            Type[] types = { typeof(IShape), typeof(Square), typeof(Point), typeof(object), typeof(string), typeof(IDisposable),
                typeof(Enum), typeof(DayOfWeek), typeof(ValueType) };
            int bits = 0;
            for (int i = 0; i < types.Length; i++) if (types[i].IsInterface) bits |= 1 << i;
            return bits;
        }

        public static int Generics()
        {
            Type[] types = { typeof(IContainer<int>), typeof(IContainer<string>), typeof(Box<int>), typeof(List<string>),
                typeof(IList<string>), typeof(IEnumerable<int>), typeof(IContainer<>), typeof(Box<>), typeof(Dictionary<int, string>) };
            int bits = 0;
            for (int i = 0; i < types.Length; i++) if (types[i].IsInterface) bits |= 1 << i;
            return bits;
        }

        public static int ArraysAndPrimitives()
        {
            Type[] types = { typeof(int[]), typeof(string[]), typeof(IShape[]), typeof(int), typeof(bool), typeof(double), typeof(char) };
            int bits = 0;
            for (int i = 0; i < types.Length; i++) if (types[i].IsInterface) bits |= 1 << i;
            return bits;
        }

        public static int RuntimeTypes()
        {
            object[] values = { new Square(), new Point(), "text", 3, new List<int>(), new Box<string>(), new int[2] };
            int bits = 0;
            for (int i = 0; i < values.Length; i++)
                if (values[i].GetType().IsInterface) bits |= 1 << i;
            return bits;
        }

        // A Type parameter, as TypeDescriptor's callers pass it.
        private static bool Check(Type type) => type.IsInterface;

        public static int ThroughParameter() =>
            (Check(typeof(IShape)) ? 1 : 0) + (Check(typeof(Square)) ? 2 : 0) + (Check(typeof(IComparable<int>)) ? 4 : 0);
    }
}
