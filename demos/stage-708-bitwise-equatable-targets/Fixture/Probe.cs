using System;
using System.Collections.Generic;

namespace BitwiseEquatableTargets
{
    // An ordinary class from this assembly, like WinForms' Form.
    public class Item
    {
        public Item(int weight) { Weight = weight; }
        public int Weight { get; }
    }

    // Array.IndexOf<T>(T[], T, int, int) [CoreLib MethodDef 721] checks its arguments, and each check branches to
    // `call RuntimeHelpers.IsBitwiseEquatable<T>()` (IL 0x21). The JIT folds that intrinsic; its IL body only throws.
    // The cases reach it from List<T> and Array.IndexOf over reference and value elements.
    public static class Probe
    {
        private static int Code(Exception e)
        {
            if (e is ArgumentOutOfRangeException) return -1;
            if (e is ArgumentNullException) return -2;
            if (e is ArgumentException) return -3;
            if (e is NullReferenceException) return -4;
            if (e is InvalidOperationException) return -8;
            if (e is PlatformNotSupportedException) return -9;
            if (e is NotSupportedException) return -10;
            return -99;
        }

        // A control: List<T> of a class from this assembly, without a search.
        public static int ListOfItems()
        {
            var items = new List<Item> { new Item(4), new Item(5) };
            items.Add(new Item(6));
            return items.Count * 100 + items[2].Weight * 10 + items[0].Weight;
        }

        // string isn't bitwise-equatable: GenericEqualityComparer<string>.IndexOf compares with String.Equals, so an
        // equal string from another instance is found, and null is found by reference.
        public static int StringSearch()
        {
            try
            {
                string[] names = { "alpha", null!, "beta", "alpha" };
                var list = new List<string> { "x", "yy" };
                string other = "xbeta".Substring(1);
                return Array.IndexOf(names, other) * 1000 + Array.IndexOf(names, "alpha", 1) * 100 +
                    Array.IndexOf(names, (string)null!) * 10 + list.IndexOf("yy") + (list.Contains("z") ? 50000 : 0);
            }
            catch (Exception e) { return Code(e); }
        }

        // Argument checks before the fold: their throws are the CLR's.
        public static int SearchChecks()
        {
            string[] names = { "a", "b" };
            int result = 0;
            try { Array.IndexOf(names, "a", 3); } catch (ArgumentOutOfRangeException) { result += 1; }
            try { Array.IndexOf(names, "a", 1, 2); } catch (ArgumentOutOfRangeException) { result += 10; }
            try { Array.IndexOf((string[])null!, "a"); } catch (ArgumentNullException) { result += 100; }
            return result + Array.IndexOf(names, "b", 2, 0) + 1000;
        }

        // Reference elements of this assembly's class: the fold is false, so the search goes to
        // ObjectEqualityComparer<Item>.IndexOf (Stage 795), and the GetArrayDataReference<Item> path is removed.
        public static int ItemSearch()
        {
            Item a = new Item(1), b = new Item(2);
            var items = new List<Item> { a, b };
            return items.IndexOf(b) * 10 + Array.IndexOf(new[] { b, a }, a);
        }

        // int is bitwise-equatable: the fold is true and the search takes the value-type path, whose
        // Unsafe.As<T, int> placeholder is the next stop.
        public static int IntSearch() => Array.IndexOf(new[] { 4, 5, 6 }, 6);
    }
}
