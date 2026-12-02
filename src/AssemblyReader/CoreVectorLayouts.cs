using static PeLibrary.ImageBytes;

namespace PeLibrary
{
    // Decision 0109: sized layout, not SIMD support.
    //
    // CoreLib declares System.Runtime.Intrinsics.Vector64<T>, Vector128<T> and Vector256<T> with
    // [StructLayout(Sequential, Size = 8, 16, 32)]. That declared size is exactly the natural size of
    // their instance fields: Vector64 wraps one `ulong _00`, Vector128 two `Vector64<T>` halves and
    // Vector256 two `Vector128<T>` halves, with no padding. ClassSize therefore changes nothing a
    // managed field access can observe, and the value is admitted as an ordinary nested value struct,
    // for example as the field `IndexOfAnyAsciiSearcher.AsciiState.Bitmap` (Vector256<byte>).
    //
    // This admits the layout only. Every SIMD operation keeps its existing lowering (decision 0105,
    // Stage 323) or its located diagnostic, and Vector*.IsHardwareAccelerated folds exactly as before.
    // Any other ClassSize or Pack, and these names outside CoreLib, stay diagnosed.
    internal static class CoreVectorLayouts
    {
        private const string Space = "System.Runtime.Intrinsics";

        // The declared size to admit for TypeDef `row`, or 0 when the row is not one of the
        // proven CoreLib vector definitions.
        internal static uint ProvenSize(byte[] image, int[] streams, int[] methods, int[] counts, int row,
            int fields, uint first, uint end)
        {
            var names = new int[2];
            if (ObjectLayouts.TypeDefinitionNames(image, streams, methods, row, names) < 0 ||
                !MatchesAscii(image, streams, (uint)names[1], Space)) return 0;
            uint name = (uint)names[0];
            // Size in bytes: 8 for Vector64, 16 for Vector128, 32 for Vector256.
            uint bytes = MatchesAscii(image, streams, name, "Vector64`1") ? 8u :
                MatchesAscii(image, streams, name, "Vector128`1") ? 16u :
                MatchesAscii(image, streams, name, "Vector256`1") ? 32u : 0u;
            if (bytes == 0) return 0;
            bool word = bytes == 8;
            if (!PlatformAssemblyIdentity.IsCoreLibDefinition(image, streams, methods, counts)) return 0;

            int fieldWidth = 2 + methods[2] + methods[3];
            int halfRow = word ? 0 : ObjectLayouts.FindTypeDefinition(image, streams, methods, Space,
                bytes == 16 ? "Vector64`1" : "Vector128`1");
            if (!word && halfRow <= 0) return 0;
            int instance = 0;
            for (uint field = first; field < end; field++)
            {
                uint at = (uint)fields + (field - 1) * (uint)fieldWidth;
                if ((U16(image, at) & 0x10) != 0) continue; // static
                uint blob = methods[3] == 4 ? U32(image, at + 2 + (uint)methods[2]) : U16(image, at + 2 + (uint)methods[2]);
                if (word ? !IsUInt64Field(image, streams, blob) : !IsHalfField(image, streams, blob, halfRow)) return 0;
                instance++;
            }
            return instance == (word ? 1 : 2) ? bytes : 0u;
        }

        // FIELD U8: the Vector64 backing word.
        private static bool IsUInt64Field(byte[] image, int[] streams, uint blob) =>
            blob > 0 && blob <= (uint)streams[1] - 3 &&
            U16(image, (uint)streams[0] + blob) == 0x0602 && image[streams[0] + blob + 2] == 0x0b;

        // FIELD GENERICINST VALUETYPE half 1 VAR 0: a half of the next smaller vector over the same T.
        private static bool IsHalfField(byte[] image, int[] streams, uint blob, int halfRow)
        {
            if (blob == 0 || blob >= (uint)streams[1]) return false;
            int limit = streams[0] + streams[1];
            var cursor = new int[1];
            int size = CompressedUnsigned(image, streams[0] + (int)blob, limit, cursor);
            int start = cursor[0];
            if (size <= 0 || size > limit - start) return false;
            int stop = start + size;
            return SignatureReader.TakeElement(image, cursor, stop, 6) &&
                SignatureReader.ReadGenericValue(image, cursor, stop, 0) == halfRow << 2 && cursor[0] == stop;
        }
    }
}
