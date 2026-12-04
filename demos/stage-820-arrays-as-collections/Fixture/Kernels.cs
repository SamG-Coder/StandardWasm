using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace ArraysAsCollectionsFixture
{
    public sealed class Item
    {
        public readonly int Value;
        public Item(int value) { Value = value; }
    }

    // Stage 820 (#232, swarm G4). An SZ array implements IList<T>, ICollection<T>, IReadOnlyList<T>,
    // IReadOnlyCollection<T> and IEnumerable<T> through the runtime's SZArrayHelper. C# converts T[] to those interfaces
    // without a cast, and ReadOnlyCollection<T> (Array.AsReadOnly) and List<T>(IEnumerable<T>) call them on arrays.
    public static class Kernels
    {
        public static int StringListCount() { IList<string> list = new[] { "a", "b", "c" }; return list.Count; }

        public static int StringListIndexer() { IList<string> list = new[] { "a", "bc" }; return list[1].Length; }

        public static int IntListIndexer() { IList<int> list = new[] { 4, 5, 6 }; return list[2]; }

        public static int IntListStore()
        {
            var array = new[] { 4, 5, 6 };
            IList<int> list = array;
            list[0] = 9;
            return array[0];
        }

        public static int IntReadOnlyList() { IReadOnlyList<int> list = new[] { 7, 8 }; return list.Count * 10 + list[1]; }

        public static int StringIndexOf() { IList<string> list = new[] { "x", "y" }; return list.IndexOf("y"); }

        public static int StringContains() { ICollection<string> collection = new[] { "a", "b" }; return collection.Contains("b") ? 1 : 0; }

        public static int StringCopyTo()
        {
            ICollection<string> collection = new[] { "p", "qr" };
            var target = new string[3];
            collection.CopyTo(target, 1);
            return target[2].Length + (target[0] == null ? 10 : 0);
        }

        public static int AddThrows()
        {
            ICollection<int> collection = new[] { 1 };
            try { collection.Add(2); return 0; }
            catch (NotSupportedException) { return 1; }
        }

        public static int ArrayIsReadOnly() { ICollection<int> collection = new[] { 1 }; return collection.IsReadOnly ? 1 : 0; }

        public static int EnumerateInts()
        {
            IEnumerable<int> values = new[] { 1, 2, 3 };
            int result = 0;
            foreach (int value in values) result = result * 10 + value;
            return result;
        }

        public static int EnumerateStrings()
        {
            IEnumerable<string> values = new[] { "ab", "c" };
            int result = 0;
            foreach (string value in values) result = result * 10 + value.Length;
            return result;
        }

        public static int ReadOnlyItems()
        {
            var items = new ReadOnlyCollection<Item>(new[] { new Item(1), new Item(2) });
            int sum = 0;
            foreach (Item item in items) sum += item.Value;
            return sum * 10 + items.Count;
        }

        public static int AsReadOnlyStrings() { var view = Array.AsReadOnly(new[] { "a", "bcd" }); return view.Count * 10 + view[1].Length; }

        public static int AsReadOnlyInts() { var view = Array.AsReadOnly(new[] { 3, 4, 5 }); return view.Count * 100 + view[1] * 10 + view[2]; }

        public static int ListFromIntArray() { var list = new List<int>(new[] { 7, 8, 9 }); return list.Count * 10 + list[2]; }

        public static int ListFromStringArray() { var list = new List<string>(new[] { "x", "yz" }); return list.Count * 10 + list[1].Length; }

        public static int CollectionTest() { object value = new[] { "a" }; return value is ICollection<string> ? 1 : 0; }
    }
}
