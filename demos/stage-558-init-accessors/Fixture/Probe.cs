namespace InitAccessors
{
    // C# 9 init accessors return `modreq(System.Runtime.CompilerServices.IsExternalInit) void`.
    // WinForms' CsWin32 interop (Windows.Win32.Foundation.HandleRef<T>.Wrapper) uses them.
    public sealed class Named
    {
        public int Count { get; init; }
        public string Label { get; init; }
    }

    public struct Handle<T>
    {
        public Handle(int value) { Value = value; }
        public int Value { get; init; }
    }

    public static class Probe
    {
        // An object initializer calls the init setters through MethodDefs.
        public static int ObjectInitializer()
        {
            var named = new Named { Count = 6, Label = "traps" };
            return named.Count * 10 + named.Label.Length;
        }

        // A generic struct's constructor calls its init setter through a MemberRef on the generic
        // instance. The signatures match now; the struct setter writing through its receiver stays
        // a located diagnostic (decision 0049).
        public static int GenericStructSetter() => new Handle<string>(41).Value + 1;
    }
}
