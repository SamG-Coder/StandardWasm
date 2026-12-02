using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// Stage 423 (#401 row 2): the shape of System.Private.Windows.Core's CsWin32 COM structs. ITypeInfo is
// a blittable struct whose instance methods use `this` as its native address, as the generated
// AddRef/Release do with Unsafe.AsPointer(ref this). It is internal to this assembly and reached
// from the fixture library through InternalsVisibleTo, so every call is a MemberRef.
namespace Windows.Win32.System.Com
{
    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct ITypeInfo
    {
        internal void** lpVtbl;
        internal int references;

        internal uint AddRef()
        {
            ITypeInfo* self = (ITypeInfo*)Unsafe.AsPointer(ref this);
            return (uint)++self->references;
        }

        internal uint Release() => (uint)--references;

        internal static ITypeInfo* Create(int references)
        {
            var info = (ITypeInfo*)NativeMemory.AllocZeroed((nuint)sizeof(ITypeInfo));
            info->references = references;
            return info;
        }

        internal static int References(ITypeInfo* info) => info->references;
    }
}
