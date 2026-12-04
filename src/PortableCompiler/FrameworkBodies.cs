using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // Decision 0219: exact replacements for individual framework method bodies, written into the compiler's own copy of
    // each bundle image before compilation (BundleImages.Unpack). An entry names a method by its MethodDef row and name,
    // and replaces it only when the original body (fat header, code and exception sections) hashes to the expected FNV-1a
    // value over exactly the replacement's length. The replacement must fit in the same bytes. Any other version of the
    // method is left as it is and compiles from its own IL, located traps included, so it is never silently replaced.
    internal static class FrameworkBodies
    {
        // Microsoft.Win32.SystemEvents.EnsureSystemEvents(bool), MethodDef 0x06000051 in the .NET 10.0.10 desktop
        // runtime (identical IL in the x86 and x64 packs: 208 bytes, FNV-1a 0xE226BF54). The original starts a
        // ".NET SystemEvents" background thread whose WindowThreadProc creates the hidden broadcast window, pumps it, and
        // signals a ManualResetEvent the caller waits on. Single-threaded Wasm can neither start that thread nor wait.
        // The replacement does WindowThreadProc's setup half on the calling (UI) thread, inside the same lock:
        //
        //     if (s_systemEvents != null) return;
        //     lock (s_procLockObject) {
        //         if (s_systemEvents == null) {
        //             object events = new SystemEvents();
        //             try { ((SystemEvents)events).Initialize(); }       // creates the window (RegisterClassW, CreateWindowExW)
        //             catch (Exception) { ((SystemEvents)events).Dispose(); }   // as WindowThreadProc's handler and exit
        //             s_systemEvents = (SystemEvents)events;
        //             if (requireHandle && s_systemEvents._windowHandle == IntPtr.Zero)
        //                 throw new ExternalException(SR.ErrorCreateSystemEvents);
        //         }
        //     }
        //
        // s_eventWindowReadyEvent is read only by EnsureSystemEvents and WindowThreadProc, which no longer runs, so the
        // replacement neither creates nor signals it. The one browser message loop then dispatches the window's messages.
        // The only observable difference: a handler that subscribed without a SynchronizationContext runs on the UI thread
        // instead of the ".NET SystemEvents" thread, so Thread.CurrentThread differs inside it; no other thread exists in
        // single-threaded Wasm to observe it.
        // It reuses the original locals signature (object, bool) and every token from the original method.
        private const int SystemEventsEnsureRow = 0x51;
        private const uint SystemEventsEnsureHash = 0xE226BF54;
        private const int SystemEventsEnsureLength = 208;
        private static readonly byte[] SystemEventsEnsure =
        {
            0x1B, 0x30, 0x04, 0x00, 0x8B, 0x00, 0x00, 0x00, 0x09, 0x00, 0x00, 0x11, 0xFE, 0x13, 0x7E, 0x97,
            0x00, 0x00, 0x04, 0x2C, 0x01, 0x2A, 0x16, 0x0B, 0x7E, 0x96, 0x00, 0x00, 0x04, 0x12, 0x01, 0x28,
            0x38, 0x00, 0x00, 0x0A, 0xFE, 0x13, 0x7E, 0x97, 0x00, 0x00, 0x04, 0x2C, 0x05, 0xDD, 0x64, 0x00,
            0x00, 0x00, 0x73, 0x2E, 0x00, 0x00, 0x06, 0x0A, 0x06, 0x74, 0x11, 0x00, 0x00, 0x02, 0x28, 0x54,
            0x00, 0x00, 0x06, 0xDE, 0x0E, 0x26, 0x06, 0x74, 0x11, 0x00, 0x00, 0x02, 0x28, 0x50, 0x00, 0x00,
            0x06, 0xDE, 0x00, 0x06, 0x74, 0x11, 0x00, 0x00, 0x02, 0xFE, 0x13, 0x80, 0x97, 0x00, 0x00, 0x04,
            0x02, 0x2C, 0x20, 0xFE, 0x13, 0x7E, 0x97, 0x00, 0x00, 0x04, 0xFE, 0x13, 0x7B, 0xA0, 0x00, 0x00,
            0x04, 0x7E, 0x37, 0x00, 0x00, 0x0A, 0x33, 0x0B, 0x28, 0x0E, 0x00, 0x00, 0x06, 0x73, 0x45, 0x00,
            0x00, 0x0A, 0x7A, 0xDD, 0x0E, 0x00, 0x00, 0x00, 0x07, 0x2C, 0x0A, 0x7E, 0x96, 0x00, 0x00, 0x04,
            0x28, 0x3F, 0x00, 0x00, 0x0A, 0xDC, 0x2A, 0x00, 0x01, 0x1C, 0x00, 0x00, 0x00, 0x00, 0x2C, 0x00,
            0x0D, 0x39, 0x00, 0x0E, 0x40, 0x00, 0x00, 0x01, 0x02, 0x00, 0x0C, 0x00, 0x70, 0x7C, 0x00, 0x0E,
            0x00, 0x00, 0x00, 0x00,
        };

        // System.GC.<AllocateUninitializedArray>g__AllocateNewArrayWorker|77_0<T>(int length, bool pinned), MethodDef
        // 0x06000618 in the .NET 10.0.10 x86 CoreLib (61 bytes, FNV-1a 0x916FDFE8). GC.AllocateUninitializedArray<T> calls
        // it for large or pinned arrays; it allocates through the GC.AllocateNewArray QCall into an ObjectHandleOnStack
        // local (its ldloca was #232's startup row). The replacement is `new T[length]`:
        //
        //     ldarg.0; newarr !!0 (TypeSpec 0x2B, MVAR 0); ret
        //
        // Exact: "uninitialized" contents are unspecified, and zeroed elements are a valid value; a Wasm GC array never
        // moves, so the pinned heap's stable address needs nothing more. A negative length still throws
        // OverflowException from newarr, as the QCall's own check does.
        private const int AllocateNewArrayWorkerRow = 0x618;
        private const uint AllocateNewArrayWorkerHash = 0x916FDFE8;
        private const int AllocateNewArrayWorkerLength = 61;
        private static readonly byte[] AllocateNewArrayWorker = { 0x1E, 0x02, 0x8D, 0x2B, 0x00, 0x00, 0x1B, 0x2A };

        // System.Activator.CreateInstance<T>(), MethodDef 0x06000C04 in the .NET 10.0.10 x86 CoreLib (79 bytes, FNV-1a
        // 0x0892AA7E). A #232 startup row (first JIT #253): SafeHandleMarshaller<SafeRegistryHandle>.ManagedToUnmanagedOut's
        // constructor calls it. For a reference T the original runs RuntimeType.CreateInstanceOfT, which allocates through
        // the ActivatorCache and wraps the constructor's exception: `catch (Exception e) { throw new
        // TargetInvocationException(e); }`. The replacement keeps that wrap around the one call DefaultActivation lowers
        // to `newobj T::.ctor()`:
        //
        //     .try { ldtoken !!0; call Type.GetTypeFromHandle; castclass RuntimeType;
        //            callvirt RuntimeType::CreateInstanceOfT; stloc.1; leave.s end }
        //     catch Exception { newobj TargetInvocationException(Exception); throw }
        //     end: ldloc.1; unbox.any !!0; ret
        //
        // Nothing else in the try can throw, so only the constructor's exception is wrapped, as in the CLR. The original's
        // IsValueType branch is gone: a value T reaches CreateInstanceOfT here, which DefaultActivation leaves as the
        // located -2 (it was one before, at the same call). For a reference T, unbox.any is the cast the original's
        // Unsafe.As skipped and always succeeds. It reuses the original locals signature (RuntimeType, object, T).
        private const int ActivatorCreateInstanceRow = 0xC04;
        private const uint ActivatorCreateInstanceHash = 0x0892AA7E;
        private const int ActivatorCreateInstanceLength = 79;
        private static readonly byte[] ActivatorCreateInstance =
        {
            0x0B, 0x30, 0x02, 0x00, 0x24, 0x00, 0x00, 0x00, 0x31, 0x02, 0x00, 0x11, // fat header: MoreSects, maxstack 2, 36 bytes
            0xD0, 0x2B, 0x00, 0x00, 0x1B, // ldtoken !!0 (TypeSpec 0x2B)
            0x28, 0x97, 0x0A, 0x00, 0x06, // call Type.GetTypeFromHandle
            0x74, 0xB5, 0x00, 0x00, 0x02, // castclass RuntimeType
            0x6F, 0xC0, 0x08, 0x00, 0x06, // callvirt RuntimeType::CreateInstanceOfT
            0x0B, 0xDE, 0x06,             // stloc.1; leave.s end
            0x73, 0xAA, 0x8A, 0x00, 0x06, // newobj TargetInvocationException::.ctor(Exception)
            0x7A,                         // throw
            0x07, 0xA5, 0x2B, 0x00, 0x00, 0x1B, 0x2A, // end: ldloc.1; unbox.any !!0; ret
            0x01, 0x10, 0x00, 0x00,       // small exception section, one clause
            0x00, 0x00, 0x00, 0x00, 0x17, 0x17, 0x00, 0x06, 0x93, 0x00, 0x00, 0x02, // catch [0, 23) -> [23, 29) System.Exception
        };

        internal static void Apply(byte[] image)
        {
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return;
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return;
            Substitute(image, layout, heaps, counts, SystemEventsEnsureRow, "EnsureSystemEvents", SystemEventsEnsureLength,
                SystemEventsEnsureHash, SystemEventsEnsure);
            Substitute(image, layout, heaps, counts, AllocateNewArrayWorkerRow, "<AllocateUninitializedArray>g__AllocateNewArrayWorker|77_0",
                AllocateNewArrayWorkerLength, AllocateNewArrayWorkerHash, AllocateNewArrayWorker);
            Substitute(image, layout, heaps, counts, ActivatorCreateInstanceRow, "CreateInstance", ActivatorCreateInstanceLength,
                ActivatorCreateInstanceHash, ActivatorCreateInstance);
        }

        // Replaces MethodDef `row` when its name and its original body's hash match; otherwise leaves the image unchanged.
        private static void Substitute(byte[] image, int[] layout, int[] heaps, int[] counts, int row, string name, int length,
            uint hash, byte[] replacement)
        {
            if (row < 1 || row > counts[6]) return;
            if (!MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), name)) return;
            uint rva = (uint)MethodDefinitions.ReadColumn(image, layout, row, 0);
            if (rva == 0) return;
            // The original body's whole extent (header, code and exception sections) is hashed; the replacement, with its
            // own sections, must fit inside it. Bytes after the replacement are left in place and are never read.
            if (replacement.Length > length) return;
            int start = PeLocator.MapImageRange(image, rva, (uint)length);
            if (start < 0) return;
            uint value = 2166136261;
            for (int i = 0; i < length; i++)
            {
                value ^= image[start + i];
                value *= 16777619;
            }
            if (value != hash) return;
            for (int i = 0; i < replacement.Length; i++) image[start + i] = replacement[i];
        }
    }
}
