using System;
using System.Collections.Generic;

namespace GenericTrapNames
{
    // Each kernel reaches an operation this compiler does not support (a TypedReference, `mkrefany`) inside a generic
    // method, so a trapping build traps there. The trap's message must name the instantiation that was compiled.
    public sealed class Holder<T>
    {
        public T Value;

        public int Reference()
        {
            TypedReference reference = __makeref(Value);
            return __reftype(reference) == typeof(T) ? 1 : 0;
        }
    }

    public static class Kernels
    {
        private static int Make<T>(T value)
        {
            TypedReference reference = __makeref(value);
            return __reftype(reference) == typeof(T) ? 2 : 0;
        }

        // A generic class's method: Holder<nuint>.Reference.
        public static int ClassMethod() => new Holder<nuint> { Value = 3 }.Reference();

        // A generic method: Make<int>.
        public static int GenericMethod() => Make(5);

        // Nested and array type arguments: Holder<List<string[]>>.Reference.
        public static int NestedArguments() => new Holder<List<string[]>>().Reference();
    }
}
