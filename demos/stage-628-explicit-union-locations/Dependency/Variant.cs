using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace VariantShapes
{
    // CsWin32's VARIANT shape (System.Private.Windows.Core): an explicit union holding a struct with vt and an inner
    // explicit union, reached through ref-returning accessors.
    public struct VARIANT
    {
        public _Anonymous_e__Union Anonymous;
        [UnscopedRef] public ref ushort vt => ref Anonymous.Anonymous.vt;
        [UnscopedRef] public ref _Anonymous_e__Struct._Anonymous_e__Union data => ref Anonymous.Anonymous.Anonymous;

        [StructLayout(LayoutKind.Explicit)]
        public struct _Anonymous_e__Union
        {
            [FieldOffset(0)] public _Anonymous_e__Struct Anonymous;
            [FieldOffset(0)] public decimal decVal;
        }

        public struct _Anonymous_e__Struct
        {
            public ushort vt;
            public ushort wReserved1, wReserved2, wReserved3;
            public _Anonymous_e__Union Anonymous;

            [StructLayout(LayoutKind.Explicit)]
            public struct _Anonymous_e__Union
            {
                [FieldOffset(0)] public int intVal;
                [FieldOffset(0)] public long llVal;
            }
        }
    }

    // A sequential struct behind the same kind of accessor, which compiles.
    public struct Counter
    {
        private int _count;
        [UnscopedRef] public ref int Count => ref _count;
    }
}
