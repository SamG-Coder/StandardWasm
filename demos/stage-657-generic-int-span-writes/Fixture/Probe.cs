using System;

namespace GenericIntWrites
{
    // Generic code reads and writes T through managed references with ldobj !!0 / stobj !!0. CoreLib's
    // ValueListBuilder<int>.Append does `span[pos] = item` on a Span<int> that String.SplitInternal made
    // over `stackalloc int[128]`, a native view. The cases write Int32 and UInt32 elements through generic
    // helpers over native and managed backing, and through generic refs to locals, fields and elements.
    public static class Probe
    {
        private sealed class Box
        {
            public int Value;
        }

        private static int s_static;

        private static void Put<T>(Span<T> span, int index, T value) => span[index] = value;

        private static T Get<T>(Span<T> span, int index) => span[index];

        private static void Assign<T>(ref T target, T value) => target = value;

        private static T Read<T>(ref T source) => source;

        // A stackalloc'd Span<int> (native view) written and read by generic code.
        public static int StackInts()
        {
            Span<int> span = stackalloc int[4];
            Put(span, 1, 7);
            Put(span, 3, -2);
            return Get(span, 1) * 100 + Get(span, 3) + span[0];
        }

        // The same over uint.
        public static int StackUInts()
        {
            Span<uint> span = stackalloc uint[3];
            Put(span, 2, 0xffffffffu);
            return (int)(Get(span, 2) >> 28) + (int)span[0];
        }

        // A span over an int[] (managed owner): generic writes are seen in the array.
        public static int ArrayInts()
        {
            int[] array = new int[3];
            Span<int> span = array;
            Put(span, 0, 5);
            Put(span.Slice(1), 1, 9);
            return array[0] * 10 + array[2] + Get(span, 2) * 100;
        }

        // Generic refs to an int local, a class field, an array element and a static field.
        public static int RefTargets()
        {
            int local = 1;
            var box = new Box();
            int[] array = { 0, 0 };
            Assign(ref local, 4);
            Assign(ref box.Value, 6);
            Assign(ref array[1], 8);
            Assign(ref s_static, 3);
            return local * 1000 + box.Value * 100 + Read(ref array[1]) * 10 + Read(ref s_static);
        }

        // An out-of-range generic write throws IndexOutOfRangeException.
        public static int OutOfRange()
        {
            Span<int> span = stackalloc int[2];
            try
            {
                Put(span, 2, 1);
                return 0;
            }
            catch (IndexOutOfRangeException)
            {
                return 77;
            }
        }
    }
}
