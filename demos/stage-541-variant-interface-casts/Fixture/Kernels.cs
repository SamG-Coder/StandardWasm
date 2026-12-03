using System;
using System.Collections.Generic;

namespace VariantInterfaceCasts
{
    // Decision 0159: casts to a closed generic interface whose variant (in or out) slot holds a reference type.
    // Every kernel converts through object, so the compiler cannot prove the cast from the stack type and must
    // test the object's own interfaces with variance at run time, as the CLR does.
    public interface IProducer<out T> { T Make(); }
    public interface IConsumer<in T> { int Take(T value); }
    public interface IShape { int Sides { get; } }

    public class Animal { public virtual int Legs => 0; }
    public sealed class Dog : Animal { public override int Legs => 4; }
    public sealed class Circle : IShape { public int Sides => 1; }

    public sealed class Key
    {
        public readonly int Value;
        public Key(int value) { Value = value; }
    }

    // ConcurrentDictionary.GrowTable's shape: castclass IEqualityComparer<TKey> over a comparer of a wider type.
    public sealed class ObjectComparer : IEqualityComparer<object>
    {
        public new bool Equals(object x, object y) => x is Key a && y is Key b && a.Value % 10 == b.Value % 10;
        public int GetHashCode(object value) => value is Key key ? key.Value % 10 : 0;
    }

    public sealed class StringComparer : IEqualityComparer<string>
    {
        public bool Equals(string x, string y) => x == y;
        public int GetHashCode(string value) => value.Length;
    }

    public sealed class DogProducer : IProducer<Dog> { public Dog Make() => new Dog(); }
    public sealed class CircleProducer : IProducer<Circle> { public Circle Make() => new Circle(); }
    public sealed class StringProducer : IProducer<string> { public string Make() => "variance"; }
    public sealed class AnimalConsumer : IConsumer<Animal> { public int Take(Animal value) => value.Legs + 10; }
    public sealed class ShapeConsumer : IConsumer<IShape> { public int Take(IShape value) => value.Sides + 20; }
    public sealed class ArrayProducer : IProducer<string[]> { public string[] Make() => new[] { "a" }; }

    public static class Kernels
    {
        private static object Box(object value) => value;

        private static IEqualityComparer<T> ComparerFor<T>(object comparer) => (IEqualityComparer<T>)comparer;

        public static int ContravariantComparer()
        {
            IEqualityComparer<Key> comparer = ComparerFor<Key>(Box(new ObjectComparer()));
            return (comparer.Equals(new Key(3), new Key(13)) ? 100 : 0) + comparer.GetHashCode(new Key(27));
        }

        public static int WrongComparerIsNull() => Box(new StringComparer()) is IEqualityComparer<Key> ? 1 : 2;

        public static int WrongComparerThrows()
        {
            try { return ComparerFor<Key>(Box(new StringComparer())).GetHashCode(new Key(1)); }
            catch (InvalidCastException) { return 3; }
        }

        public static int CovariantBaseClass() => ((IProducer<Animal>)Box(new DogProducer())).Make().Legs;

        public static int CovariantInterface() => ((IProducer<IShape>)Box(new CircleProducer())).Make().Sides;

        public static int CovariantObject() => ((IProducer<object>)Box(new DogProducer())).Make() is Dog ? 5 : 6;

        public static int CovariantNarrowingFails() => Box(new DogProducer()) is IProducer<Circle> ? 1 : 7;

        public static int ContravariantBaseClass() => ((IConsumer<Dog>)Box(new AnimalConsumer())).Take(new Dog());

        public static int ContravariantInterface() => ((IConsumer<Circle>)Box(new ShapeConsumer())).Take(new Circle());

        public static int ContravariantWideningFails() => Box(new ShapeConsumer()) is IConsumer<object> ? 1 : 8;

        // String implements IComparable<string>, so IProducer<string> converts to IProducer<IComparable<string>>.
        public static int StringToInterface() =>
            Box(new StringProducer()) is IProducer<IComparable<string>> producer && (string)(object)producer.Make() == "variance"
                ? 40 : 1;

        public static int ExactStillMatches() => Box(new StringComparer()) is IEqualityComparer<string> ? 9 : 1;

        // Array covariance is not modelled for variant arguments, so this stays a located -2.
        public static int RejectArrayArgument() => Box(new ArrayProducer()) is IProducer<object[]> ? 1 : 0;
    }
}
