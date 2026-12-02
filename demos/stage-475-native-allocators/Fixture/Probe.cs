using System;
using System.Runtime.InteropServices;

namespace NativeAllocators;

// Decision 0138: the native allocator entries are served by the module's own heap. The fixture
// declares the same P/Invokes CoreLib uses and also reaches them through Marshal and NativeMemory.
// Every case returns facts the CLR and Wasm must agree on: sizes, zeroing, alignment, the BSTR
// layout, NULL handling and round-tripped contents. It never returns raw addresses.
public static unsafe class Probe
{
    [DllImport("ucrtbase.dll", ExactSpelling = true)] private static extern void* malloc(nuint size);
    [DllImport("ucrtbase.dll", ExactSpelling = true)] private static extern void* calloc(nuint count, nuint size);
    [DllImport("ucrtbase.dll", ExactSpelling = true)] private static extern void free(void* block);
    [DllImport("ucrtbase.dll", ExactSpelling = true)] private static extern void* _aligned_malloc(nuint size, nuint alignment);
    [DllImport("ucrtbase.dll", ExactSpelling = true)] private static extern void _aligned_free(void* block);
    [DllImport("ole32.dll", ExactSpelling = true)] private static extern IntPtr CoTaskMemAlloc(nuint size);
    [DllImport("ole32.dll", ExactSpelling = true)] private static extern void CoTaskMemFree(IntPtr block);
    [DllImport("kernel32.dll", ExactSpelling = true)] private static extern IntPtr LocalAlloc(uint flags, nuint size);
    [DllImport("kernel32.dll", ExactSpelling = true)] private static extern IntPtr LocalFree(IntPtr handle);
    [DllImport("oleaut32.dll", ExactSpelling = true)] private static extern IntPtr SysAllocStringLen(IntPtr source, uint length);
    [DllImport("oleaut32.dll", ExactSpelling = true)] private static extern void SysFreeString(IntPtr bstr);

    private const uint LMEM_FIXED = 0, LPTR = 0x40;

    // malloc(0) returns a unique, non-null block; two of them differ.
    public static int MallocZero()
    {
        void* a = malloc(0), b = malloc(0);
        int result = (a != null ? 1 : 0) + (b != null ? 2 : 0) + (a != b ? 4 : 0);
        free(a);
        free(b);
        return result;
    }

    public static int MallocWriteRead()
    {
        byte* p = (byte*)malloc(64);
        for (int i = 0; i < 64; i++) p[i] = (byte)(i * 7 + 3);
        int sum = 0;
        for (int i = 0; i < 64; i++) sum = sum * 31 + p[i];
        free(p);
        return sum;
    }

    // calloc zeroes; a reused block from an earlier write must still read zero.
    public static int CallocZeroed()
    {
        byte* dirty = (byte*)malloc(64);
        for (int i = 0; i < 64; i++) dirty[i] = 0xAB;
        free(dirty);
        int* p = (int*)calloc(16, 4);
        int nonZero = 0;
        for (int i = 0; i < 16; i++) if (p[i] != 0) nonZero++;
        p[15] = 42;
        int result = nonZero * 1000 + p[15] + (calloc(0, 8) != null ? 100 : 0);
        free(p);
        return result;
    }

    // Every free variant accepts NULL; LocalFree returns NULL.
    public static int FreeNull()
    {
        free(null);
        _aligned_free(null);
        CoTaskMemFree(IntPtr.Zero);
        SysFreeString(IntPtr.Zero);
        return LocalFree(IntPtr.Zero) == IntPtr.Zero ? 1 : 0;
    }

    public static int AlignedMalloc()
    {
        int aligned = 0;
        for (int shift = 3; shift <= 12; shift++)
        {
            nuint alignment = (nuint)1 << shift;
            byte* p = (byte*)_aligned_malloc((nuint)(shift * 5), alignment);
            if (p != null && ((nuint)p & (alignment - 1)) == 0) aligned++;
            p[0] = (byte)shift;
            aligned += p[0] == shift ? 100 : 0;
            _aligned_free(p);
        }
        void* zero = _aligned_malloc(0, 16);
        aligned += zero != null ? 10000 : 0;
        _aligned_free(zero);
        return aligned;
    }

    public static int CoTaskMem()
    {
        IntPtr empty = CoTaskMemAlloc(0);
        IntPtr block = CoTaskMemAlloc(12);
        Marshal.WriteInt32(block, 8, 0x1234567);
        int result = (empty != IntPtr.Zero ? 1 : 0) + Marshal.ReadInt32(block, 8);
        CoTaskMemFree(empty);
        CoTaskMemFree(block);
        return result;
    }

    public static int LocalMemory()
    {
        IntPtr fixedBlock = LocalAlloc(LMEM_FIXED, 32);
        Marshal.WriteInt16(fixedBlock, 30, 0x5150);
        IntPtr zeroed = LocalAlloc(LPTR, 40);
        int nonZero = 0;
        for (int i = 0; i < 40; i++) if (Marshal.ReadByte(zeroed, i) != 0) nonZero++;
        int result = Marshal.ReadInt16(fixedBlock, 30) + nonZero * 100000;
        result += LocalFree(fixedBlock) == IntPtr.Zero ? 1000000 : 0;
        result += LocalFree(zeroed) == IntPtr.Zero ? 2000000 : 0;
        return result;
    }

    // LMEM_MOVEABLE (0x2) as a constant asks for a moveable handle: a located -2 at the call.
    public static int MoveableFlags()
    {
        IntPtr handle = LocalAlloc(0x2, 16);
        int result = handle != IntPtr.Zero ? 1 : 0;
        LocalFree(handle);
        return result;
    }

    // [uint32 byte length][characters][NUL], with the BSTR pointing at the first character.
    public static int BstrLayout()
    {
        fixed (char* text = "Hello")
        {
            IntPtr bstr = SysAllocStringLen((IntPtr)text, 5);
            char* chars = (char*)bstr;
            int hash = *((int*)bstr - 1);
            for (int i = 0; i <= 5; i++) hash = hash * 31 + chars[i];
            SysFreeString(bstr);
            IntPtr empty = SysAllocStringLen(IntPtr.Zero, 0);
            hash = hash * 31 + *((int*)empty - 1) + *(char*)empty + (empty != IntPtr.Zero ? 7 : 0);
            SysFreeString(empty);
            IntPtr blank = SysAllocStringLen(IntPtr.Zero, 3);
            hash = hash * 31 + *((int*)blank - 1) + ((char*)blank)[3];
            SysFreeString(blank);
            return hash;
        }
    }

    // CoreLib's own wrappers over the same entries.
    public static int MarshalHGlobal()
    {
        IntPtr p = Marshal.AllocHGlobal(100);
        for (int i = 0; i < 100; i++) Marshal.WriteByte(p, i, (byte)(255 - i));
        int sum = 0;
        for (int i = 0; i < 100; i++) sum += Marshal.ReadByte(p, i) * (i + 1);
        Marshal.FreeHGlobal(p);
        Marshal.FreeHGlobal(IntPtr.Zero);
        return sum;
    }

    public static int MarshalCoTaskMem()
    {
        IntPtr p = Marshal.AllocCoTaskMem(24);
        Marshal.WriteInt64(p, 16, 0x0102030405060708L);
        long value = Marshal.ReadInt64(p, 16);
        Marshal.FreeCoTaskMem(p);
        return (int)(value ^ (value >> 32));
    }

    public static int MarshalBstr()
    {
        IntPtr bstr = Marshal.StringToBSTR("WinForms on Wasm");
        string back = Marshal.PtrToStringBSTR(bstr);
        int hash = back.Length * 1000 + Marshal.ReadInt32(bstr, -4);
        foreach (char c in back) hash = hash * 31 + c;
        Marshal.FreeBSTR(bstr);
        return hash;
    }

    // malloc and NativeMemory share one heap on both sides.
    public static int SharedHeap()
    {
        byte* p = (byte*)malloc(40);
        p[39] = 9;
        p = (byte*)NativeMemory.Realloc(p, 80);
        int result = p[39];
        NativeMemory.Free(p);
        void* q = NativeMemory.Alloc(16);
        free(q);
        return result;
    }
}
