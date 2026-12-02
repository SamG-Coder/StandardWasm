using System;

namespace ReturnedRuntimeTypes;

// #315: methods whose declared result is System.Type and whose returned value was
// read from a field, an argument or a local. Each entry point returns an int so
// the CLR, Node and Edge results compare directly. Identity is checked with
// ReferenceEquals, so only the returned reference itself is under test.
public static class Probe
{
    private static Type? stored = typeof(int);

    private sealed class Holder
    {
        public Type? Value;
    }

    // ldsfld; ret
    internal static Type? Stored() => stored;

    // ldarg.0; ret
    internal static Type? Pass(Type? type) => type;

    // ldloc; ret
    internal static Type? ThroughLocal(Type? type)
    {
        Type? local = type;
        return local;
    }

    // ldfld; ret
    private static Type? Field(Holder holder) => holder.Value;

    public static int StoredField() => ReferenceEquals(Stored(), typeof(int)) ? 1 : 0;

    public static int PassedArgument() => ReferenceEquals(Pass(typeof(string)), typeof(string)) ? 1 : 0;

    public static int PassedNull() => Pass(null) is null ? 1 : 0;

    public static int DistinctTypes() => ReferenceEquals(Pass(typeof(int)), typeof(long)) ? 1 : 0;

    public static int Local() => ReferenceEquals(ThroughLocal(typeof(byte)), typeof(byte)) ? 1 : 0;

    public static int InstanceField() =>
        ReferenceEquals(Field(new Holder { Value = typeof(Probe) }), typeof(Probe)) ? 1 : 0;

    // The returned value is the stored field's current value, not a cached copy.
    public static int UpdatedField()
    {
        Type? before = stored;
        stored = typeof(char);
        int result = ReferenceEquals(Stored(), typeof(char)) ? 2 : 0;
        stored = null;
        result += Stored() is null ? 1 : 0;
        stored = before;
        return result;
    }

    // A chain of Type-returning calls keeps the same reference.
    public static int Chained() => ReferenceEquals(Pass(ThroughLocal(Stored())), typeof(int)) ? 1 : 0;
}
