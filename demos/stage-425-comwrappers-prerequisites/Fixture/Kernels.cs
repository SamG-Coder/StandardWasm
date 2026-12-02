using System;
using System.Runtime.InteropServices;

namespace ComWrappersPrerequisites
{
    // CoreLib's ComWrappers.ManagedObjectWrapper: a blittable struct with a volatile field (C# emits
    // modreq(IsVolatile) in its field signature), reached through a pointer field of a class and called
    // as `_wrapper->AddRef()`. The volatile modifier made the struct look non-blittable, so the pointer
    // fell back to null-only storage and the call was malformed (-1, #401 row 48).
    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct Wrapper
    {
        public IntPtr HolderHandle;
        public ulong RefCount;
        internal volatile int Flags;
        public int UserDefinedCount;
        public Wrapper* Self;

        public uint AddRef() => (uint)++RefCount;
        public void Mark(int flag) => Flags |= flag;
    }

    [StructLayout(LayoutKind.Explicit, Size = 8)]
    internal struct Overlay
    {
        [FieldOffset(0)] public int Word;
        [FieldOffset(0)] public short Low;
        [FieldOffset(2)] public short High;
        [FieldOffset(4)] internal volatile int State;
    }

    internal sealed unsafe class Holder
    {
        private readonly Wrapper* _wrapper;
        internal Holder(Wrapper* wrapper) => _wrapper = wrapper;
        internal uint AddRef() => _wrapper->AddRef();
        internal void Mark(int flag) => _wrapper->Mark(flag);
        internal int Flags => _wrapper->Flags;
    }

    public static unsafe class Kernels
    {
        public static long VolatileFieldThroughPointer()
        {
            var wrapper = (Wrapper*)NativeMemory.AllocZeroed((nuint)sizeof(Wrapper));
            wrapper->Self = wrapper;
            var holder = new Holder(wrapper);
            holder.AddRef();
            uint count = holder.AddRef();
            holder.Mark(4);
            holder.Mark(1);
            return count * 1000 + holder.Flags * 10 + (wrapper->Self == wrapper ? 1 : 0) + sizeof(Wrapper) * 100000;
        }

        // The explicit-layout measurement path skips custom modifiers too.
        public static long ExplicitVolatileThroughPointer()
        {
            var block = (Overlay*)NativeMemory.AllocZeroed((nuint)sizeof(Overlay));
            block->Low = 0x1234;
            block->High = 0x56;
            block->State = 3;
            return block->Word * 10 + block->State + sizeof(Overlay) * 100000000L;
        }
    }
}
