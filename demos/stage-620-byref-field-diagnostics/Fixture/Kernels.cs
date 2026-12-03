using System;

namespace ByRefFieldDiagnostics
{
    // A C# 11 ref field: its signature is `ref T` (ELEMENT_TYPE_BYREF), as ReadOnlySpan<T>._reference in CoreLib.
    public ref struct RefBox<T>
    {
        public ref T Item;
        public RefBox(ref T item) { Item = ref item; }
    }

    public struct ValueBox<T>
    {
        public T Item;
        public ValueBox(T item) { Item = item; }
    }

    public static class Kernels
    {
        // An ordinary generic struct field still binds through the same TypeSpec MemberRef path.
        public static int GenericValueField()
        {
            var box = new ValueBox<int>(40);
            box.Item += 2;
            return box.Item;
        }

        // ReadOnlySpan<T>(T[])'s shape: the constructor stores a byref into a `ref T` field.
        public static int RejectRefFieldStore()
        {
            int value = 5;
            var box = new RefBox<int>(ref value);
            return box.Item;
        }

        public static int RejectRefFieldOverArray()
        {
            var values = new long[3];
            var box = new RefBox<long>(ref values[1]);
            box.Item = 7;
            return (int)values[1];
        }
    }
}
