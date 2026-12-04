using PeLibrary;
using static PeLibrary.ImageBytes;

namespace PortableCompiler
{
    // Decision 0104: platform members whose result is fixed by the wasm32 word (decision 0027)
    // or a plain 64-bit computation.
    //   static int32 IntPtr::get_Size()                    -> 4
    //   static native uint UIntPtr::get_MaxValue()          -> 0xffffffff
    //   static uint64 Math::BigMul(uint64, uint64, out uint64) -> high word, low word stored
    internal static class NativeWordMembers
    {
        internal const int PointerSize = 1, NativeUnsignedMax = 2, BigMul = 3;

        internal static int Identify(byte[] image, int[] heaps, int[] layout, int row)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference) < 0 ||
                reference[AssemblyReferences.Depth] != 0) return 0;
            int blob = reference[5], parent = reference[AssemblyReferences.ParentType];
            uint name = (uint)reference[4];
            if (blob < 1 || !Fits((uint)blob, 4, (uint)heaps[1])) return 0;
            uint signature = (uint)(heaps[0] + blob);
            // Length 3: default static, no parameters, then the return type.
            if (U32(image, signature) == 0x08000003 && MatchesAscii(image, heaps, name, "get_Size") &&
                SpanMetadata.IsPlatformType(image, layout, heaps, parent, "System", "IntPtr")) return PointerSize;
            if (U32(image, signature) == 0x19000003 && MatchesAscii(image, heaps, name, "get_MaxValue") &&
                SpanMetadata.IsPlatformType(image, layout, heaps, parent, "System", "UIntPtr")) return NativeUnsignedMax;
            // Length 7: static, three parameters, uint64 (uint64, uint64, uint64&)
            if (Fits((uint)blob, 7, (uint)heaps[1]) && U32(image, signature) == 0x0b030007 &&
                U16(image, signature + 4) == 0x0b0b && image[signature + 6] == 0x10 &&
                Fits((uint)blob, 8, (uint)heaps[1]) && image[signature + 7] == 0x0b &&
                MatchesAscii(image, heaps, name, "BigMul") &&
                SpanMetadata.IsPlatformType(image, layout, heaps, parent, "System", "Math")) return BigMul;
            return 0;
        }

        // static readonly native int IntPtr::Zero / native uint UIntPtr::Zero: never assigned, so always 0, as the
        // JIT folds them. A FieldDef in CoreLib (`linked` false) or a MemberRef to the platform type.
        // Ordinal.EqualsIgnoreCase_Scalar starts its byte offset at IntPtr.Zero (CharacterOffsetProof).
        internal static bool IsZeroField(byte[] image, int[] layout, int[] heaps, int row, bool linked)
        {
            uint name;
            int blob, parent;
            if (linked)
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference) < 0 ||
                    reference[AssemblyReferences.Depth] != 0) return false;
                name = (uint)reference[4];
                blob = reference[5];
                parent = reference[AssemblyReferences.ParentType];
            }
            else
            {
                int table = AssemblyReferences.FieldTable(image, heaps, layout);
                if (table < 0) return false;
                var field = new int[3];
                AssemblyReferences.ReadField(image, layout, table, row, field);
                if ((field[0] & 0x30) != 0x30) return false; // static initonly
                name = (uint)field[1];
                blob = field[2];
                int owner = ObjectLayouts.Owner(image, heaps, layout, row, true);
                if (owner < 1) return false;
                parent = owner << 2;
            }
            if (blob < 1 || !Fits((uint)blob, 3, (uint)heaps[1]) || !MatchesAscii(image, heaps, name, "Zero")) return false;
            uint signature = (uint)(heaps[0] + blob);
            if (U16(image, signature) != 0x0602) return false; // length 2, FIELD
            int element = image[signature + 2];
            return element == 0x18 && SpanMetadata.IsPlatformType(image, layout, heaps, parent, "System", "IntPtr") ||
                element == 0x19 && SpanMetadata.IsPlatformType(image, layout, heaps, parent, "System", "UIntPtr");
        }
    }
}
