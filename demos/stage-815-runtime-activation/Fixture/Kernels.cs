using System;
using System.Reflection;

namespace RuntimeActivation
{
    public class Widget { public int Value = 3; public Widget() { Value += 4; } }
    public sealed class Converter : Widget { public Converter() { Value *= 10; } }
    public sealed class Hidden { public int Value; private Hidden() { Value = 9; } }
    public sealed class Faulty { public Faulty() { throw new InvalidOperationException("ctor failed"); } }
    public class Box<T> { public T Item; public int Made = 5; }
    public abstract class Shape { }
    public interface IShape { }
    public class Outer { public abstract class Inner { } }
    public sealed class NeedsArgument { public NeedsArgument(int value) { } }
    public struct Point { public int X; }
    public sealed class OnlyAllocated { public int Value = 11; }

    // Activator.CreateInstance(Type) (#232 row #253: TypeDescriptor and ReflectTypeDescriptionProvider create converters and
    // editors from Type values). MissingMethodException kernels compare the exception and its message with the CLR. Trap*
    // kernels reach a case the CLR answers with a boxed default or creates from GetType() alone; the Wasm build must trap.
    public static class Kernels
    {
        private static object Create(Type type) => Activator.CreateInstance(type);

        public static int PublicConstructor() => ((Widget)Create(typeof(Widget))).Value;

        // A class whose descriptor is published by typeof; the instance's GetType() is the same descriptor.
        public static int DerivedThroughGetType()
        {
            Type published = typeof(Converter);
            object sample = new Converter();
            var made = (Converter)Create(sample.GetType());
            return made.Value + (ReferenceEquals(made, sample) ? 1000 : 0) + (published == sample.GetType() ? 0 : 5000);
        }

        // Decision 0228: a class only GetType() names (no typeof anywhere) has no activation case: the CLR creates it, the
        // Wasm build traps.
        public static int TrapGetTypeOnly()
        {
            object sample = new OnlyAllocated();
            return ((OnlyAllocated)Create(sample.GetType())).Value;
        }

        public static int NonPublicConstructor() => ((Hidden)Activator.CreateInstance(typeof(Hidden), nonPublic: true)).Value;

        public static int ClosedGeneric() => ((Box<int>)Create(typeof(Box<int>))).Made;

        public static int ResultIsTheType() => Create(typeof(Widget)).GetType() == typeof(Widget) ? 1 : 0;

        public static int ConstructorExceptionIsWrapped()
        {
            try { Create(typeof(Faulty)); return 0; }
            catch (TargetInvocationException e)
            {
                return (e.InnerException is InvalidOperationException ? 10 : 20) + (e.InnerException.Message == "ctor failed" ? 1 : 2);
            }
        }

        // MissingMethodException as on the CLR: its type, and a hash of its message compared with the CLR's.
        private static int Missing(Type type, bool nonPublic)
        {
            try { return Activator.CreateInstance(type, nonPublic) == null ? 1 : 2; }
            catch (MissingMethodException e)
            {
                int hash = e.Message.Length;
                foreach (char c in e.Message) hash = hash * 31 + c;
                return hash;
            }
        }

        public static int AbstractClass() => Missing(typeof(Shape), false);

        public static int NestedAbstractClass() => Missing(typeof(Outer.Inner), false);

        public static int Interface() => Missing(typeof(IShape), false);

        public static int NoParameterlessConstructor() => Missing(typeof(NeedsArgument), false);

        public static int NonPublicWithoutFlag() => Missing(typeof(Hidden), false);

        public static int CaughtAsMissingMember()
        {
            try { Create(typeof(Shape)); return 0; }
            catch (MissingMemberException) { return 1; }
        }

        public static int TrapValueType() => ((Point)Create(typeof(Point))).X + 1;
    }
}
