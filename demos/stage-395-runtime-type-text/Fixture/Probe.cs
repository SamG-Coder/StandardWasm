using System;

namespace RuntimeTypeText;

// #288 / decision 0110: Type.FullName on runtime type descriptors, and the existing
// Name, Namespace and Assembly reads on System.Type-typed values (fields, results)
// that hold descriptors. Each entry point returns an int for direct comparison.
public static class Probe
{
    public sealed class Inner
    {
        public sealed class Deeper { }
    }

    private static Type? stored = typeof(Inner);

    private static Type? Stored() => stored;

    // FullName of a primitive, a nested type, arrays and a type from another namespace.
    public static int PrimitiveFullName() => typeof(int).FullName == "System.Int32" ? 1 : 0;

    public static int NestedFullName() => typeof(Inner.Deeper).FullName == "RuntimeTypeText.Probe+Inner+Deeper" ? 1 : 0;

    public static int ArrayFullName() =>
        (typeof(string[]).FullName == "System.String[]" ? 1 : 0) + (typeof(Inner[]).FullName == "RuntimeTypeText.Probe+Inner[]" ? 2 : 0);

    public static int FullNameLength() => typeof(Probe).FullName!.Length;

    // The same reads through a System.Type-typed value.
    public static int StoredFullName() => Stored()!.FullName == "RuntimeTypeText.Probe+Inner" ? 1 : 0;

    public static int StoredName() => Stored()!.Name == "Inner" ? 1 : 0;

    public static int StoredNamespace() => Stored()!.Namespace == "RuntimeTypeText" ? 1 : 0;

    public static int StoredAssembly() => Stored()!.Assembly == typeof(Probe).Assembly ? 1 : 0;

    // A null Type-typed receiver raises NullReferenceException, as on the CLR.
    public static int NullReceiver()
    {
        Type? before = stored;
        stored = null;
        try
        {
            return Stored()!.Name.Length;
        }
        catch (NullReferenceException)
        {
            return -7;
        }
        finally
        {
            stored = before;
        }
    }
}
