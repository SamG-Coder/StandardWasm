using System;

namespace GenericComparerKeys;

public sealed class Token
{
    public int Id;
    public override int GetHashCode() => Id * 31;
    public override bool Equals(object obj) => obj is Token t && t.Id == Id;
    public override string ToString() => "Token" + Id;
}

// `constrained. !0 callvirt Object.Equals/GetHashCode/ToString` on a reference T, as CoreLib's
// ObjectEqualityComparer<T> and GenericEqualityComparer<T> call them (#232 startup rows 459, 862, 1024), where WinForms'
// Dictionary<Type, …> caches bind T to System.Type. A Type is a descriptor (decision 0110): RuntimeType's Equals is
// reference equality and its GetHashCode the identity hash.
public static class Probe
{
    static bool Same<T>(T left, T right) => left.Equals(right);
    static int Hash<T>(T value) => value.GetHashCode();
    static string Text<T>(T value) => value.ToString();

    public static int TypeReceivers()
    {
        Type type = typeof(Version);
        return (Same(type, typeof(Version)) ? 1 : 0) + (Same(type, typeof(object)) ? 10 : 0) +
            (Hash(type) == Hash(typeof(Version)) ? 100 : 0) + Text(type).Length * 1000;
    }

    public static int ClassReceivers()
    {
        var token = new Token { Id = 4 };
        return (Same(token, new Token { Id = 4 }) ? 1 : 0) + (Same(token, new Token { Id = 5 }) ? 10 : 0) +
            Hash(token) * 100 + Text(token).Length * 100000;
    }

    public static int ObjectReceivers()
    {
        object boxed = "abc";
        return (Same(boxed, (object)"abc") ? 1 : 0) + (Same(boxed, new object()) ? 10 : 0) + Text(boxed).Length * 100;
    }
}
