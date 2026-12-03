using PeLibrary;

namespace PortableCompiler
{
    internal static class ReadOnlyReferenceReturns
    {
        // C# emits modreq(InAttribute) before the byref on a readonly
        // interface return. Recognize the real CoreLib modifier before
        // mapping that return onto the existing managed location ABI.
        // An init accessor's return type, `modreq(System.Runtime.CompilerServices.IsExternalInit) void`
        // (C# 9). The modifier only stops C# from calling the setter outside object initialization; the
        // CLR runs it as an ordinary void setter. On success cursor[0] is the void element.
        internal static bool ReadInitModifier(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int[] cursor, int end)
        {
            if (!SignatureReader.TakeElement(image, cursor, end, 0x1f)) return false;
            int token = ImageBytes.CompressedUnsigned(image, cursor[0], end, cursor);
            if (token < 1 || cursor[0] >= end || image[cursor[0]] != 0x01) return false;
            var identity = new int[2];
            if (AssemblyBundle.ClassIdentity(bundle, image, layout, heaps, owner, token, identity) < 0) return false;
            byte[] definition = bundle.Get(identity[0]);
            var definitionLayout = new int[4];
            var definitionHeaps = new int[8];
            var names = new int[2];
            var counts = new int[45];
            return CompressedTables.FindWithHeaps(definition, definitionLayout, definitionHeaps) >= 0 &&
                MetadataTableRows.ReadCounts(definition, definitionHeaps[4], definitionHeaps[5], counts) >= 0 &&
                PlatformAssemblyIdentity.IsCoreLibDefinition(definition, definitionHeaps, definitionLayout, counts) &&
                ObjectLayouts.TypeDefinitionNames(definition, definitionHeaps, definitionLayout, identity[1], names) >= 0 &&
                ImageBytes.MatchesAscii(definition, definitionHeaps, (uint)names[0], "IsExternalInit") &&
                ImageBytes.MatchesAscii(definition, definitionHeaps, (uint)names[1], "System.Runtime.CompilerServices");
        }

        internal static bool ReadModifier(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int[] cursor, int end) =>
            ReadNamedModifier(bundle, image, layout, heaps, owner, cursor, end, 0x10, true,
                "InAttribute", "System.Runtime.InteropServices");

        // Decision 0190: C# emits `void modreq(IsExternalInit)` as the return type of an init-only
        // setter (`{ init; }`). The modifier only restricts where C# may call the setter; the CLR
        // calls it like any `void` method, so the return stays VOID. A library compiled for
        // .NET Standard declares its own internal IsExternalInit, and C# matches it by name, so the
        // modifier type may come from any assembly. On success the cursor is at the VOID element.
        internal static bool ReadInitOnly(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int[] cursor, int end) =>
            ReadNamedModifier(bundle, image, layout, heaps, owner, cursor, end, 0x01, false,
                "IsExternalInit", "System.Runtime.CompilerServices");

        // CMOD_REQD <TypeDefOrRef> followed by `next`, where the modifier names `name` in `space`.
        private static bool ReadNamedModifier(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int[] cursor, int end, int next, bool coreLibOnly, string name, string space)
        {
            if (!SignatureReader.TakeElement(image, cursor, end, 0x1f)) return false;
            int token = ImageBytes.CompressedUnsigned(image, cursor[0], end, cursor);
            if (token < 1 || cursor[0] >= end || image[cursor[0]] != next) return false;
            var identity = new int[2];
            if (AssemblyBundle.ClassIdentity(bundle, image, layout, heaps, owner, token, identity) < 0) return false;
            byte[] definition = bundle.Get(identity[0]);
            var definitionLayout = new int[4];
            var definitionHeaps = new int[8];
            var names = new int[2];
            var counts = new int[45];
            return CompressedTables.FindWithHeaps(definition, definitionLayout, definitionHeaps) >= 0 &&
                MetadataTableRows.ReadCounts(definition, definitionHeaps[4], definitionHeaps[5], counts) >= 0 &&
                (!coreLibOnly || PlatformAssemblyIdentity.IsCoreLibDefinition(definition, definitionHeaps, definitionLayout, counts)) &&
                ObjectLayouts.TypeDefinitionNames(definition, definitionHeaps, definitionLayout, identity[1], names) >= 0 &&
                ImageBytes.MatchesAscii(definition, definitionHeaps, (uint)names[0], name) &&
                ImageBytes.MatchesAscii(definition, definitionHeaps, (uint)names[1], space);
        }
    }
}
