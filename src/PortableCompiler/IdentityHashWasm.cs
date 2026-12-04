using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // Decision 0162: CoreLib's RuntimeHelpers.GetHashCode(object) becomes one call to the host's
    // identity table, `standardwasm:runtime` / `identityHash` (eqref) -> i32. A Wasm GC object has
    // no address or undeclared header to hash, so the host assigns a stable nonzero 26-bit value on
    // first request (WeakMap keyed by the reference) and returns 0 for null. Object.GetHashCode keeps
    // its CoreLib body, which calls this method.
    internal static class IdentityHashWasm
    {
        private const string Module = "standardwasm:runtime", Member = "identityHash";
        // Lane A (Stage 799): CoreLib's `static int RuntimeHelpers.TryGetHashCode(object)` returns the object's hash code
        // only if one was already assigned, else 0, and never assigns one (ConditionalWeakTable's lookups use it). Here it
        // reads the same host table without assigning: `identityHashPeek` (eqref) -> i32, 0 for null or no entry.
        internal const string PeekMember = "identityHashPeek";
        internal const int BodyCapacity = 24, TypeBytes = 5;

        // Whether row is CoreLib's `public static int RuntimeHelpers.GetHashCode(object)`.
        internal static bool IsIdentityHash(byte[] image, int[] layout, int[] heaps, int row) =>
            IsRuntimeHelpersHash(image, layout, heaps, row, "GetHashCode");

        // Whether row is CoreLib's `internal static int RuntimeHelpers.TryGetHashCode(object)`.
        internal static bool IsTryGetHashCode(byte[] image, int[] layout, int[] heaps, int row) =>
            IsRuntimeHelpersHash(image, layout, heaps, row, "TryGetHashCode");

        private static bool IsRuntimeHelpersHash(byte[] image, int[] layout, int[] heaps, int row, string name)
        {
            if ((MethodDefinitions.ReadColumn(image, layout, row, 2) & 0x10) == 0 ||
                !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), name))
                return false;
            int blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            // MethodDefSig: default convention, one parameter, returns int32, takes object.
            if (blob <= 0 || blob > heaps[1] - 5 || U32(image, (uint)(heaps[0] + blob)) != 0x08010004 ||
                image[heaps[0] + blob + 4] != 0x1c) return false;
            var counts = new int[45];
            int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts);
            if (first < 0 || !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts)) return false;
            int owner = ObjectLayouts.Owner(image, heaps, layout, row, false);
            return ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, owner,
                "System.Runtime.CompilerServices", "RuntimeHelpers");
        }

        internal static int EntryBytes(int type, string member = Member) =>
            Module.Length + member.Length + 3 + WasmBinary.UnsignedSize(type);

        internal static int WriteType(byte[] output, int used)
        {
            output[used++] = 0x60;
            output[used++] = 1;
            output[used++] = 0x6d; // eqref: any managed reference, null included
            output[used++] = 1;
            output[used++] = 0x7f;
            return used;
        }

        internal static int WriteEntry(byte[] output, int used, int type, string member = Member)
        {
            used = Win32ErrorWasm.WriteName(output, used, Module);
            used = Win32ErrorWasm.WriteName(output, used, member);
            output[used++] = 0;
            return WasmBinary.Unsigned(output, used, type);
        }

        internal static int WriteBody(byte[] code, int used, int import, int hostImports, int initializer)
        {
            code[used++] = 0; // no declared locals
            if (initializer >= 0)
            {
                code[used++] = 0x10;
                used = WasmBinary.Unsigned(code, used, hostImports + initializer);
            }
            code[used++] = 0x20; // local.get 0: the object, a subtype of eqref
            code[used++] = 0;
            code[used++] = 0x10;
            used = WasmBinary.Unsigned(code, used, import);
            code[used++] = 0x0b;
            return used;
        }
    }
}
