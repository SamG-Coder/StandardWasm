using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // Decision 0131: the native allocator entries a P/Invoke can name are served by the module's
    // own NativeMemory heap (decision 0104), not by a host import. Their memory is then used
    // through raw pointers by the module itself, so it must come from memory 0's heap, which no
    // JS host can allocate from. Blocks from malloc and NativeMemory.Alloc are interchangeable, as
    // on Windows, where both are the ucrt heap.
    //
    // A P/Invoke binds here only when its DLL, entry name and exact signature match a row below
    // and it does not request SetLastError (none of CoreLib's do). Anything else keeps the
    // ordinary decision 0083 thunk.
    //
    // CLR-to-Wasm (beyond decision 0104's heap rules):
    // - Exhaustion traps, where Windows returns NULL and CoreLib throws OutOfMemoryException.
    // - _aligned_malloc with a non-power-of-two alignment traps: the default ucrt invalid-parameter
    //   handler fast-fails the process (NativeMemory.AlignedAlloc throws ArgumentException first).
    // - LocalAlloc serves LMEM_FIXED (0) and LPTR/LMEM_ZEROINIT (0x40); other flags ask for
    //   moveable handles, which are not modelled, and trap. Fixed memory is returned zeroed, one
    //   of the contents Windows allows.
    internal static class NativeHeapImports
    {
        private const int SupportsLastError = 0x40;

        // The NativeMemoryMembers operation that implements row's P/Invoke, or 0.
        internal static int Identify(byte[] image, int[] heaps, int[] layout, int row)
        {
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            if (blob <= 0 || blob >= heaps[1]) return 0;
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return 0;
            var map = new int[3];
            if (NativeImports.ForMethod(image, heaps, layout, counts, row, map) <= 0 ||
                (map[0] & SupportsLastError) != 0) return 0;
            uint module = (uint)map[2], name = (uint)map[1];
            int at = heaps[0] + blob;
            if (Library(image, heaps, module, "ucrtbase"))
            {
                // void* malloc(nuint)
                if (Named(image, heaps, name, "malloc") && Signature(image, at, 0x05, 0x00, 0x01, 0x0f, 0x01, 0x19))
                    return NativeMemoryMembers.Alloc;
                // void* calloc(nuint, nuint)
                if (Named(image, heaps, name, "calloc") && Signature(image, at, 0x06, 0x00, 0x02, 0x0f, 0x01, 0x19, 0x19))
                    return NativeMemoryMembers.AllocZeroedCount;
                // void* _aligned_malloc(nuint size, nuint alignment)
                if (Named(image, heaps, name, "_aligned_malloc") && Signature(image, at, 0x06, 0x00, 0x02, 0x0f, 0x01, 0x19, 0x19))
                    return NativeMemoryMembers.AlignedAllocStrict;
                // void free(void*), void _aligned_free(void*)
                if (Signature(image, at, 0x05, 0x00, 0x01, 0x01, 0x0f, 0x01))
                    return Named(image, heaps, name, "free") ? NativeMemoryMembers.Free :
                        Named(image, heaps, name, "_aligned_free") ? NativeMemoryMembers.AlignedFree : 0;
                return 0;
            }
            if (Library(image, heaps, module, "ole32"))
            {
                // IntPtr CoTaskMemAlloc(nuint)
                if (Named(image, heaps, name, "CoTaskMemAlloc") && Signature(image, at, 0x04, 0x00, 0x01, 0x18, 0x19))
                    return NativeMemoryMembers.Alloc;
                // void CoTaskMemFree(IntPtr)
                if (Named(image, heaps, name, "CoTaskMemFree") && Signature(image, at, 0x04, 0x00, 0x01, 0x01, 0x18))
                    return NativeMemoryMembers.Free;
                return 0;
            }
            if (Library(image, heaps, module, "kernel32"))
            {
                // IntPtr LocalAlloc(uint flags, nuint bytes)
                if (Named(image, heaps, name, "LocalAlloc") && Signature(image, at, 0x05, 0x00, 0x02, 0x18, 0x09, 0x19))
                    return NativeMemoryMembers.LocalAllocFlags;
                // IntPtr LocalFree(IntPtr)
                if (Named(image, heaps, name, "LocalFree") && Signature(image, at, 0x04, 0x00, 0x01, 0x18, 0x18))
                    return NativeMemoryMembers.LocalFreeHandle;
                return 0;
            }
            if (Library(image, heaps, module, "oleaut32"))
            {
                // IntPtr SysAllocStringLen(IntPtr source, uint length)
                if (Named(image, heaps, name, "SysAllocStringLen") && Signature(image, at, 0x05, 0x00, 0x02, 0x18, 0x18, 0x09))
                    return NativeMemoryMembers.BstrAllocLength;
                // void SysFreeString(IntPtr)
                if (Named(image, heaps, name, "SysFreeString") && Signature(image, at, 0x04, 0x00, 0x01, 0x01, 0x18))
                    return NativeMemoryMembers.BstrFree;
            }
            return 0;
        }

        // "name" or "name.dll", compared without case as Windows resolves module names.
        private static bool Library(byte[] image, int[] heaps, uint index, string library)
        {
            int at = heaps[2] + (int)index, limit = heaps[2] + heaps[3];
            for (int i = 0; i < library.Length; i++, at++)
                if (at >= limit || Lower(image[at]) != library[i]) return false;
            if (at < limit && image[at] == 0) return true;
            const string suffix = ".dll";
            for (int i = 0; i < suffix.Length; i++, at++)
                if (at >= limit || Lower(image[at]) != suffix[i]) return false;
            return at < limit && image[at] == 0;
        }

        private static int Lower(byte value) => value >= (byte)'A' && value <= (byte)'Z' ? value + 32 : value;

        // Entry names are exact (ExactSpelling): no A/W suffix probing.
        private static bool Named(byte[] image, int[] heaps, uint index, string name) => MatchesAscii(image, heaps, index, name);

        // The compressed blob length, then the signature bytes.
        private static bool Signature(byte[] image, int at, params int[] bytes)
        {
            for (int i = 0; i < bytes.Length; i++)
                if (at + i >= image.Length || image[at + i] != bytes[i]) return false;
            return true;
        }
    }
}
