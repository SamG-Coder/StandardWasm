using PeLibrary;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Lane D (#232, Stage 892): MemoryMarshal's span factories over a reference,
    //   static Span<T> CreateSpan<T>(scoped ref T reference, int length)
    //   static ReadOnlySpan<T> CreateReadOnlySpan<T>(scoped ref readonly T reference, int length),
    // whose bodies are `newobj Span<T>(ref T, int)`. For the primitive spans LocationAsSpan represents (char, byte or bool,
    // and a writable int span) the call lowers to that constructor's record, so a caller's native address reaches it.
    internal static class FactorySpans
    {
        // The span types NativeCharacterViewWasm.Create builds a native view of (those of Span<T>(void*, int)).
        internal static bool HasNativeView(int type) => type == CharacterSpan || type == WritableCharacterSpan ||
            type == ReadOnlyByteSpan || type == WritableByteSpan || type == WritableInt32Span;

        // The span type the factory call `token` creates, or 0 when it is not one of them.
        internal static int LocationSpanType(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int[] counts,
            int owner, int context, int[] methodArguments, int[] objects, int token)
        {
            var element = new int[1];
            bool readOnly = false;
            if (ByteStructReads.Generic(bundle, image, layout, heaps, counts, owner, context, methodArguments, objects, token,
                    "System.Runtime.InteropServices", "MemoryMarshal", "CreateSpan", 1, element) != 1)
            {
                if (ByteStructReads.Generic(bundle, image, layout, heaps, counts, owner, context, methodArguments, objects, token,
                        "System.Runtime.InteropServices", "MemoryMarshal", "CreateReadOnlySpan", 1, element) != 1) return 0;
                readOnly = true;
            }
            // ECMA-335 element types: 2 bool, 3 char, 5 u1, 8 i4.
            if (element[0] == GenericScalar.Key(3)) return readOnly ? CharacterSpan : WritableCharacterSpan;
            if (element[0] == GenericScalar.Key(5) || element[0] == GenericScalar.Key(2))
                return readOnly ? ReadOnlyByteSpan : WritableByteSpan;
            if (element[0] == GenericScalar.Key(8) && !readOnly) return WritableInt32Span;
            return 0;
        }
    }
}
