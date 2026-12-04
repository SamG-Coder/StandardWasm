using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.Marshalling;

namespace NullLocationReturns
{
    // Utf16StringMarshaller.GetPinnableReference(string) is `str is null ? ref Unsafe.NullRef<char>() :
    // ref str.GetPinnableReference()`; its null branch compiles to `ldc.i4.0; conv.i; ret` with a `char&` result
    // (Stage 675). LibraryImport stubs call it for every string argument.
    public static class Probe
    {
        public static int NullString()
        {
            ref readonly char first = ref Utf16StringMarshaller.GetPinnableReference(null);
            return Unsafe.IsNullRef(in first) ? 1 : 0;
        }

        public static int Text()
        {
            ref readonly char first = ref Utf16StringMarshaller.GetPinnableReference("Qx");
            return Unsafe.IsNullRef(in first) ? -1 : first;
        }

        public static int Empty()
        {
            ref readonly char first = ref Utf16StringMarshaller.GetPinnableReference("");
            return Unsafe.IsNullRef(in first) ? -1 : 2;
        }
    }
}
