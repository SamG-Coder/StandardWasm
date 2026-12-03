using VariantShapes;

namespace ExplicitUnionLocations
{
    public static class Kernels
    {
        // ActiveXImpl.get_AmbientBackColor's shape: test vt, then read the union's intVal through VARIANT.data.
        private static int ReadUnion(int value)
        {
            VARIANT variant = default;
            variant.vt = 3;
            variant.data.intVal = value;
            return variant.vt == 3 || variant.vt == 22 ? variant.data.intVal : -1;
        }

        public static int SequentialAccessor()
        {
            Counter counter = default;
            counter.Count = 4;
            counter.Count += 5;
            return counter.Count;
        }

        public static int RejectUnionThroughReference() => ReadUnion(5);
        public static int RejectNegativeValue() => ReadUnion(-8);
    }
}
