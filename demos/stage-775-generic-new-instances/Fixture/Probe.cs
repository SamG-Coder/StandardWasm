using System;
using System.Reflection;

namespace GenericNewInstances;

public class Counter
{
    public int Value;
    public Counter() { Value = 41; }
}

public sealed class Pair<T>
{
    public T First;
    public int Count;
    public Pair() { Count = 2; }
}

public class Failing
{
    public Failing() { throw new InvalidOperationException("ctor"); }
}

// A finalizable class, as SafeRegistryHandle (a SafeHandle) is for the startup caller.
public class Finalizable
{
    public int Value = 9;
    ~Finalizable() { }
}

// C# `new T()` compiles to Activator.CreateInstance<T>(). SafeHandleMarshaller<SafeRegistryHandle>.ManagedToUnmanagedOut's
// constructor calls it for the registry handle (#232 startup row, first JIT #253). A constructor's exception reaches the
// caller wrapped in TargetInvocationException.
public static class Probe
{
    static T Make<T>() where T : new() => new T();

    public static int PlainClass() => Make<Counter>().Value;

    public static int ClosedGenericClass() => Make<Pair<string>>().Count * 10 + (Make<Pair<string>>().First == null ? 1 : 0);

    public static int DirectCall() => Activator.CreateInstance<Counter>().Value + 1;

    public static int FinalizableClass() => Make<Finalizable>().Value;

    public static int DistinctInstances() => ReferenceEquals(Make<Counter>(), Make<Counter>()) ? 0 : 7;

    public static int WrappedException()
    {
        try { Make<Failing>(); return 0; }
        catch (TargetInvocationException e) { return e.InnerException is InvalidOperationException ? 23 : 24; }
        catch (InvalidOperationException) { return 25; }
    }
}
