using System;
using System.Collections;

namespace ArrayReferenceArguments
{
    // #401 sweep: an array passed where System.Array or an interface it implements is expected is
    // valid IL. StandardWasm keeps arrays as Wasm array vectors (or object-array layouts), not
    // System.Array instances, so these calls are unsupported (-2), not malformed (-1). WinForms'
    // Control.CreateControl passes a Control[] to ArrangedElementCollection.CopyTo(Array, int).
    public class Bag
    {
        private readonly object[] items = { "a", "b", "c" };
        public virtual void CopyTo(Array array, int index) { items.CopyTo(array, index); }
        public int Count => items.Length;
    }

    public static class Probe
    {
        private static int Length(Array array) => array.Length;

        // Supported: the same arrays used directly.
        public static int DirectArrays()
        {
            int[] numbers = new int[7];
            string[] names = new string[3];
            return numbers.Length * 10 + names.Length;
        }

        public static int PrimitiveArrayAsArray() => Length(new int[7]);

        public static int ObjectArrayAsArray() => Length(new string[3]);

        public static int VirtualCopyToArray()
        {
            var bag = new Bag();
            var target = new object[bag.Count];
            bag.CopyTo(target, 0);
            return target.Length;
        }

        public static int CollectionCopyTo()
        {
            ICollection list = new ArrayList { 1, 2 };
            var target = new object[2];
            list.CopyTo(target, 0);
            return target.Length;
        }
    }
}
