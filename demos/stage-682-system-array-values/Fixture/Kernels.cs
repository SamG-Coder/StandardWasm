using System;
using System.Collections;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace SystemArrayValuesFixture
{
    // WinForms' shape: Control implements IArrangedElement, and Control.CreateControl copies its children out of
    // ArrangedElementCollection, whose CopyTo(Array, int) forwards to List<IArrangedElement>'s ICollection.CopyTo.
    public interface IElement { int Id { get; } }
    public class Control : IElement { public int Id { get; set; } }
    public sealed class Button : Control { }
    public sealed class Marker : IElement { public int Id => 99; }
    public sealed class Unrelated { }

    public class ElementCollection : ICollection
    {
        private readonly List<IElement> items = new List<IElement>();
        public void Add(IElement item) => items.Add(item);
        public int Count => items.Count;
        public object SyncRoot => this;
        public bool IsSynchronized => false;
        public IEnumerator GetEnumerator() => items.GetEnumerator();
        public void CopyTo(Array array, int index) => ((ICollection)items).CopyTo(array, index);
    }

    // CoreLib's SharedArrayPool<T> keeps returned arrays in an Array-typed struct field
    // (SharedArrayPoolThreadLocalArray, Return at CoreLib 14890 IL 0x62) and reads them back with Unsafe.As<T[]>.
    public struct PoolSlot
    {
        public Array Array;
        public int Stamp;
        public PoolSlot(Array array) { Array = array; Stamp = 7; }
    }

    public static class Pool<T>
    {
        private static readonly PoolSlot[] Slots = new PoolSlot[4];

        public static bool Return(T[] array, int bucket)
        {
            ref PoolSlot slot = ref Slots[bucket];
            Array previous = slot.Array;
            slot = new PoolSlot(array);
            return previous == null;
        }

        public static T[] Rent(int bucket)
        {
            T[] buffer = Unsafe.As<T[]>(Slots[bucket].Array);
            if (buffer != null) Slots[bucket].Array = null;
            return buffer;
        }
    }

    public static class Kernels
    {
        private static int Length(Array array) => array.Length;
        private static int Rank(Array array) => array.Rank;
        // The source is an exact vector (T[]), the destination any array, as in List<T>'s ICollection.CopyTo.
        private static void Copy<T>(T[] source, int sourceIndex, Array destination, int destinationIndex, int length) where T : class =>
            Array.Copy(source, sourceIndex, destination, destinationIndex, length);

        private static ElementCollection Children(int count)
        {
            var children = new ElementCollection();
            for (int i = 0; i < count; i++) children.Add(i % 2 == 0 ? new Control { Id = i + 1 } : new Button { Id = i + 1 });
            return children;
        }

        public static int LengthAndRank() =>
            Length(new Control[3]) + Length(new string[0]) * 10 + Length(new IElement[7]) * 100 + Rank(new Button[2]) * 1000;

        // Array-typed locals and fields hold any vector, primitive ones included.
        public static int ArrayLocalOfInts()
        {
            Array numbers = new int[5];
            Array names = new string[2];
            return numbers.Length * 10 + names.Length;
        }

        public static int PoolReturnRent()
        {
            var controls = new Control[3];
            controls[1] = new Control { Id = 5 };
            bool first = Pool<Control>.Return(controls, 1);
            bool second = Pool<Control>.Return(new Control[2], 2);
            Control[] rented = Pool<Control>.Rent(1);
            Control[] again = Pool<Control>.Rent(1);
            int[] numbers = new int[] { 4, 9 };
            Pool<int>.Return(numbers, 0);
            int[] rentedNumbers = Pool<int>.Rent(0);
            return (first ? 1 : 0) + (second ? 10 : 0) + (rented == controls ? 100 : 0) + rented[1].Id * 1000 +
                (again == null ? 10000 : 0) + (rentedNumbers == numbers ? 100000 : 0) + rentedNumbers[1] * 1000000;
        }

        // Control.CreateControl: copy the children into a fresh Control[] through ICollection.CopyTo.
        public static int CreateControlChildren()
        {
            ElementCollection children = Children(4);
            var controls = new Control[children.Count + 1];
            children.CopyTo(controls, 1);
            int sum = controls[0] == null ? 1 : 0;
            for (int i = 1; i < controls.Length; i++) sum = sum * 10 + controls[i].Id;
            return sum + (controls[2] is Button ? 100000 : 0);
        }

        // A non-Control element stops the downcast at that element: earlier stores stay, InvalidCastException.
        public static int DowncastFailsAtElement()
        {
            var children = Children(1);
            children.Add(new Marker());
            children.Add(new Control { Id = 3 });
            var controls = new Control[3];
            try { children.CopyTo(controls, 0); return -1; }
            catch (InvalidCastException) { return (controls[0] != null ? 1 : 0) + (controls[1] == null ? 10 : 0) + (controls[2] == null ? 100 : 0); }
        }

        // Unrelated element types: List<T>.CopyTo turns Array.Copy's ArrayTypeMismatchException into ArgumentException.
        public static int MismatchThroughCollection()
        {
            var controls = new List<Control> { new Control() };
            try { ((ICollection)controls).CopyTo(new Unrelated[1], 0); return -1; }
            catch (ArgumentException) { return 7; }
        }

        public static int MismatchDirect()
        {
            try { Copy(new Control[1], 0, new Unrelated[1], 0, 1); return -1; }
            catch (ArrayTypeMismatchException) { return 8; }
        }

        public static int UpcastCopies()
        {
            var buttons = new[] { new Button { Id = 4 }, null, new Button { Id = 6 } };
            var objects = new object[3];
            var elements = new IElement[3];
            Copy(buttons, 0, objects, 0, 3);
            Copy(buttons, 1, elements, 0, 2);
            return ((Button)objects[0]).Id + (objects[1] == null ? 10 : 0) + elements[1].Id * 100 + (elements[0] == null ? 1000 : 0);
        }

        public static int OverlappingSameArray()
        {
            var items = new Control[] { new Control { Id = 1 }, new Control { Id = 2 }, new Control { Id = 3 }, new Control { Id = 4 } };
            Copy(items, 0, items, 1, 3);
            return items[0].Id * 1000 + items[1].Id * 100 + items[2].Id * 10 + items[3].Id;
        }

        public static int RangeExceptions()
        {
            var source = new Control[3];
            int result = 0;
            try { Copy(source, 0, new Control[3], 2, 3); } catch (ArgumentOutOfRangeException) { result += 1000; } catch (ArgumentException) { result += 1; }
            try { Copy(source, -1, new Control[3], 0, 1); } catch (ArgumentOutOfRangeException) { result += 10; }
            try { Copy(source, 0, new Control[3], 0, -1); } catch (ArgumentOutOfRangeException) { result += 100; }
            try { Copy(source, 0, null, 0, 1); } catch (ArgumentNullException) { result += 10000; }
            return result;
        }

        // A primitive source vector: packed heaps erase element distinctions, so this is diagnosed at the copy.
        public static int RejectPrimitiveSource()
        {
            Array destination = new int[2];
            Array.Copy(new int[] { 1, 2 }, destination, 2);
            return ((int[])destination)[1];
        }

        // A rank-2 int array shares the Ints vector (decision 0105). Since the decision 0218 amendment (Stage 792) only an
        // Array value of that vector is ambiguous, so a Control[] value's Length is exact in such a module.
        private static readonly int[,] Grid = { { 1, 2, 3 }, { 4, 5, 6 } };

        public static int WithRankTwoArray()
        {
            Array array = new Control[4];
            return array.Length + Grid[1, 2];
        }
    }
}
