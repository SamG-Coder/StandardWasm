using System;
using System.Collections.Generic;

namespace ArrayResize;

public static class Sizes { public static readonly int Default = Environment.ProcessorCount > 0 ? 6 : 7; }

public interface IShape { int Area { get; } }
public sealed class Square : IShape { public int Side; public int Area => Side * Side; }

// The census shapes of Array.Resize<T> (decision 0191). C# passes the array by reference, so
// each call site takes the address of a static field, a local or an instance field.
public static class Probe
{
    private static int Hash(int[] values)
    {
        int hash = values.Length;
        foreach (int value in values) hash = hash * 31 + value;
        return hash;
    }

    // SystemColorTracker.GarbageCollectList: ref staticField with a generic-class element, and a
    // size expression that rereads the same static field.
    public sealed class Box<T> { public T? Value; }
    private static Box<Square>?[] s_list = new Box<Square>?[2];
    private static int s_count;

    public static int StaticReferenceField()
    {
        var kept = new Square { Side = 3 };
        s_list[0] = new Box<Square> { Value = kept };
        s_count = 1;
        Box<Square>?[] before = s_list;
        if (s_list.Length > 1) Array.Resize(ref s_list, s_list.Length * 2);
        return s_list.Length * 100 + (s_list[0]!.Value == kept ? 10 : 0) + (s_list[3] == null ? 1 : 0) +
            s_count * 1000 + (ReferenceEquals(before, s_list) ? 5000 : 0);
    }

    private static int[]? s_numbers;

    public static int StaticPrimitiveField()
    {
        Array.Resize(ref s_numbers, 3);           // null becomes new int[3]
        s_numbers[2] = 7;
        Array.Resize(ref s_numbers, 5);
        int[] same = s_numbers;
        Array.Resize(ref s_numbers, 5);           // the same length keeps the array
        return Hash(s_numbers) + (ReferenceEquals(same, s_numbers) ? 1000 : 0);
    }

    // ExecutionContext.SetLocalValue: ref local with an interface element.
    public static int LocalInterfaceArray()
    {
        IShape[] shapes = { new Square { Side = 2 }, new Square { Side = 5 } };
        int count = shapes.Length;
        Array.Resize(ref shapes, count + 1);
        shapes[count] = new Square { Side = 1 };
        int total = 0;
        foreach (IShape shape in shapes) total = total * 10 + shape.Area;
        return total * 10 + shapes.Length;
    }

    public static int LocalShrink()
    {
        string[] words = { "a", "bb", "ccc", "dddd" };
        Array.Resize(ref words, 2);
        return words.Length * 100 + words[1].Length * 10 + words[0].Length;
    }

    // Stack`1.Grow and OidCollection.Add: ref this.field.
    private sealed class Holder<T>
    {
        public T[] Items = Array.Empty<T>();
        public int Grow(int size)
        {
            int newSize = size;
            Array.Resize(ref Items, newSize);
            return Items.Length;
        }
    }

    public static int GenericInstanceField()
    {
        var names = new Holder<string>();
        int a = names.Grow(4);
        names.Items[3] = "x";
        int b = names.Grow(6);
        return a * 1000 + b * 100 + (names.Items[3] == "x" ? 1 : 0);
    }

    public static int GenericPrimitiveField()
    {
        var numbers = new Holder<long>();
        int c = numbers.Grow(2);
        numbers.Items[1] = -5L << 40;
        int d = numbers.Grow(3);
        return c * 10 + d + (int)(numbers.Items[1] >> 40) * 100;
    }

    // Exact array types: the resized array is a new T[] of T's own CLI element, as newarr makes.
    private sealed class Words { public uint[] Values = { 1, 2 }; }

    public static int ExactPrimitiveType()
    {
        var words = new Words();
        Array.Resize(ref words.Values, 4);
        object resized = words.Values;
        return (resized.GetType() == typeof(uint[]) ? 10 : 0) + (resized.GetType() == typeof(int[]) ? 1 : 0) + words.Values.Length * 100;
    }

    public static int ExactReferenceType()
    {
        IShape[] shapes = { new Square { Side = 4 } };
        Array.Resize(ref shapes, 2);
        object resized = shapes;
        return (resized.GetType() == typeof(IShape[]) ? 10 : 0) + (resized.GetType() == typeof(Square[]) ? 1 : 0) + shapes.Length * 100;
    }

    // Diagnosed: reading another class's static field could run its type initializer, which may
    // write s_list between the CLR taking the address and Resize reading through it.
    public static int OtherStaticInSize()
    {
        Array.Resize(ref s_list, Sizes.Default);
        return s_list.Length;
    }

    // Diagnosed: a value-type aggregate element is a cell that a reference copy would alias.
    public struct Pair { public int A, B; }
    public static int StructElements()
    {
        Pair[] pairs = { new Pair { A = 1, B = 2 } };
        Array.Resize(ref pairs, 3);
        return pairs[0].A + pairs.Length;
    }

    // CoreLib's own Stack<T>.Grow (System.Collections): Array.Resize(ref _array, n) with T = !0.
    public static int StackOfStrings()
    {
        string[] words = { "a", "bb", "ccc", "dddd", "eeeee", "ffffff", "ggggggg", "hhhhhhhh", "iiiiiiiii" };
        var stack = new Stack<string>();
        for (int i = 0; i < words.Length; i++) stack.Push(words[i]);
        int hash = stack.Count;
        while (stack.TryPop(out string? top)) hash = hash * 31 + top.Length;
        return hash;
    }

    public static int StackOfInts()
    {
        var stack = new Stack<int>();
        for (int i = 0; i < 20; i++) stack.Push(i * i - 7);
        int hash = stack.Count;
        while (stack.TryPop(out int top)) hash = hash * 31 + top;
        return hash;
    }

    // OidCollection.Add / List<T>-style growth: the size is a conditional expression.
    private sealed class Growing
    {
        private string[] _items = Array.Empty<string>();
        private int _count;
        public void Add(string item)
        {
            int count = _count;
            if (count == _items.Length) Array.Resize(ref _items, count == 0 ? 4 : count * 2);
            _items[count] = item;
            _count = count + 1;
        }
        public int Capacity => _items.Length;
    }

    public static int ConditionalSize()
    {
        var growing = new Growing();
        int capacities = 0;
        for (int i = 0; i < 9; i++) { growing.Add("x"); capacities = capacities * 3 + growing.Capacity; }
        int[]? numbers = null;
        Array.Resize(ref numbers, numbers == null ? 5 : numbers.Length + 1);
        return capacities + numbers.Length * 1000000;
    }

    public static int NegativeSize()
    {
        int[] values = new int[2];
        try { Array.Resize(ref values, -1); return 0; }
        catch (ArgumentOutOfRangeException) { return values.Length; }
    }
}
