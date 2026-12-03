using System;
using System.Collections.Generic;

namespace DispatchReceivers
{
    public sealed class Bird
    {
        public override string ToString() => "sparrow!";
    }

    // Compiled strictly: every kernel builds and must return the x86 CLR's value.
    public static class Kernels
    {
        // Dictionary<TKey, TValue>.FindValue's shape: IEqualityComparer<TKey>.GetHashCode and Equals on a comparer
        // whose exact type is not known at the call.
        private static int Probe<T>(IEqualityComparer<T> comparer, T first, T second) =>
            (comparer.Equals(first, second) ? 10 : 0) + comparer.GetHashCode(first) % 10;

        // A comparer over arrays and one over Object are both allocated, and IEqualityComparer<in T> is
        // contravariant, so each receiver asks whether the other comparer serves it too:
        // - IEqualityComparer<object>: the array comparer cannot, since no implicit reference conversion turns
        //   Object into an array.
        // - IEqualityComparer<int[]>: the Object comparer can. Its case takes the int[] arguments as Object.
        public static int ArrayComparerBesideObjectComparer()
        {
            int[] numbers = { 1, 2 };
            var bird = new Bird();
            return Probe<int[]>(new ArrayLengthComparer(), numbers, new int[2]) * 100 +
                Probe<object>(new IdentityComparer(), bird, bird);
        }
    }

    public sealed class ArrayLengthComparer : IEqualityComparer<int[]>
    {
        public bool Equals(int[] x, int[] y) => x.Length == y.Length;
        public int GetHashCode(int[] value) => value.Length + 1;
    }

    public sealed class IdentityComparer : IEqualityComparer<object>
    {
        public new bool Equals(object x, object y) => ReferenceEquals(x, y);
        public int GetHashCode(object value) => value is Bird ? 7 : 3;
    }

    // Built in trapping mode: an enum box is in reach of both call sites. Strictly each stays a located -2.
    public static class Receivers
    {
        // AppContextConfigHelper's shape: IConvertible on a boxed Int32, a boxed Double, a boxed Int16, or an enum.
        // (A String receiver has no IConvertible arm at an interface site yet: it traps on main too.)
        public static int ConvertibleReceiver(int which)
        {
            object data = which == 0 ? 41 : which == 1 ? (object)12.5 : which == 2 ? (object)(short)-3 : DayOfWeek.Friday;
            return data is IConvertible convertible ? convertible.ToInt32(null) : -1;
        }

        // ValueStringBuilder.AppendFormatHelper's shape: the root Object.ToString on a class, a String, a boxed Boolean,
        // or an enum.
        public static int ObjectText(int which)
        {
            object value = which == 0 ? new Bird() : which == 1 ? (object)"text" : which == 2 ? (object)true : DayOfWeek.Monday;
            return value.ToString().Length;
        }
    }
}
