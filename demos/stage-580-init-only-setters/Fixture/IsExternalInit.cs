namespace System.Runtime.CompilerServices
{
    // .NET Standard 2.0 has no IsExternalInit. C# matches the modifier type by name, so a library
    // declares its own, and init-only setters in this assembly carry modreq(this type).
    internal static class IsExternalInit { }
}
