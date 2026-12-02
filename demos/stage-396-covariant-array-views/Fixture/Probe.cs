using System;

namespace CovariantArrayViews;

public sealed class Item
{
    public int Value;
}

// #334: a reference array viewed through a covariant array type (T[] as object[]).
// The CLR checks every store through the view (ArrayTypeMismatchException). Wasm GC
// reference arrays are invariant types, so these views are unsupported and must be
// a located -2 at the conversion, never -1. Each view starts with
// `ldc.i4.1; newarr; stloc`, so the conversion is at IL offset 6.
public static class Probe
{
    public static int TypeArrayMismatch()
    {
        object[] array = new Type[1];
        try { array[0] = "text"; return 0; } catch (ArrayTypeMismatchException) { return -4; }
    }

    public static int ClassArrayMatch()
    {
        object[] array = new Item[1];
        array[0] = new Item { Value = 5 };
        return ((Item)array[0]).Value;
    }

    public static int StringArrayMismatch()
    {
        object[] array = new string[1];
        try { array[0] = new Item(); return 0; } catch (ArrayTypeMismatchException) { return -6; }
    }

    // Controls through each array's own type still compile and match.
    public static int TypeArrayOwnView()
    {
        Type[] array = new Type[1];
        array[0] = typeof(int);
        return ReferenceEquals(array[0], typeof(int)) ? 1 : 0;
    }

    public static int ClassArrayOwnView()
    {
        Item[] array = new Item[1];
        array[0] = new Item { Value = 7 };
        return array[0].Value + (array.Length == 1 ? 10 : 0);
    }
}
