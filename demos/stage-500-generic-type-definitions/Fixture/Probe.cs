using System;
using System.Collections.Generic;

namespace GenericTypeDefinitions;

// Type.IsGenericTypeDefinition on runtime type descriptors (#315), as CoreLib's
// Nullable.GetUnderlyingType tests it before reading the generic definition and arguments.
public static class Probe
{
    private static int Bit(bool value, int weight) => value ? weight : 0;

    public static int Definitions() =>
        Bit(typeof(List<>).IsGenericTypeDefinition, 1) + Bit(typeof(List<int>).IsGenericTypeDefinition, 10) +
        Bit(typeof(string).IsGenericTypeDefinition, 100) + Bit(typeof(Nullable<>).IsGenericTypeDefinition, 1000) +
        Bit(typeof(int[]).IsGenericTypeDefinition, 10000);

    public static int Underlying() =>
        Bit(Nullable.GetUnderlyingType(typeof(int?)) == typeof(int), 1) +
        Bit(Nullable.GetUnderlyingType(typeof(int)) == null, 10) +
        Bit(Nullable.GetUnderlyingType(typeof(Nullable<>)) == null, 100) +
        Bit(Nullable.GetUnderlyingType(typeof(List<int>)) == null, 1000) +
        Bit(Nullable.GetUnderlyingType(typeof(DateTime?)) == typeof(DateTime), 10000);

    // Types passed as a parameter and read from a static Type field (a Type-class receiver, decision 0110),
    // as callers hand Nullable.GetUnderlyingType a Type value.
    private static readonly Type Stored = typeof(Dictionary<string, int>);

    private static int Classify(Type type) =>
        Bit(type.IsGenericTypeDefinition, 1) + Bit(Nullable.GetUnderlyingType(type) != null, 2);

    public static int ThroughVariable() =>
        Classify(typeof(long?)) * 100 + Classify(typeof(List<>)) * 10 + Classify(Stored);
}
