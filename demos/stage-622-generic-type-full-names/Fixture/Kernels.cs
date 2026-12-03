using System;
using System.Collections.Generic;

namespace TypeFullNames
{
    public sealed class Item { public int Value; }

    public sealed class Box<T> { public T Value; }

    public static class Outer<T>
    {
        public sealed class Inner { public T Value; }
    }

    public static class Kernels
    {
        // The exact text, as a hash and its length, so any character difference shows.
        private static int Hash(string text)
        {
            if (text == null) return -1;
            int hash = 17;
            foreach (char c in text) hash = hash * 31 + c;
            return hash ^ text.Length << 20;
        }

        public static int CoreLibGeneric() => Hash(typeof(List<int>).FullName);
        public static int TwoArguments() => Hash(typeof(Dictionary<string, int>).FullName);
        public static int FixtureGenericOverCoreLib() => Hash(typeof(Box<int>).FullName);
        public static int FixtureArgument() => Hash(typeof(Box<Item>).FullName);
        public static int ArrayArgument() => Hash(typeof(List<int[]>).FullName);
        public static int ArrayOfGeneric() => Hash(typeof(Box<string>[]).FullName);
        public static int NestedGenericArgument() => Hash(typeof(Box<List<Item>>).FullName);
        public static int NestedTypeOfGeneric() => Hash(typeof(Outer<int>.Inner).FullName);
        public static int OpenDefinition() => Hash(typeof(Dictionary<,>).FullName);
        public static int PlainArray() => Hash(typeof(int[]).FullName);
        public static int RuntimeInstance() { object value = new Box<string>(); return Hash(value.GetType().FullName); }
        public static int NonGeneric() => Hash(typeof(Item).FullName);
    }
}
