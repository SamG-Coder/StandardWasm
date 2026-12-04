using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // Decision 0222 (lane C2, #329): blittable structs read straight out of a ReadOnlySpan<byte>, as System.Private.Windows.Core's
    // SpanReader<byte>.TryRead<TValue>(out TValue) reads an icon's ICONDIR:
    //
    //   ldfld _unread; call MemoryMarshal.GetReference<byte>(ReadOnlySpan<byte>); call Unsafe.As<byte, byte>(ref byte);
    //   call Unsafe.ReadUnaligned<TValue>(ref byte)
    //
    // The three calls only reinterpret the span's first byte as a TValue and copy it out, so they become one ReadByteValue:
    // [ReadOnlySpan<byte>] -> [TValue], decoding TValue's native layout (decision 0071) from the span's byte owner at its
    // start, or from linear memory for a native view. TValue must have a native aggregate plan (a blittable sequential
    // struct). A read past the owner's end traps (array.get), where the CLR would read past the array; SpanReader checks
    // the length first, so it never does.
    internal static class ByteStructReads
    {
        internal static void Lower(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int context,
            int[] methodArguments, int[] objects, int[] records, int[] clauses, NativeAggregatePlans nativePlans)
        {
            int[] counts = null;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] != MethodSpecCall || (records[slot + 3] & MethodSpecCallvirt) != 0) continue;
                if (counts == null)
                {
                    counts = new int[45];
                    if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return;
                }
                int asCall = Next(records, slot, clauses);
                if (asCall < 0 || records[asCall] != MethodSpecCall) continue;
                int read = Next(records, asCall, clauses);
                if (read < 0 || records[read] != MethodSpecCall) continue;
                var arguments = new int[2];
                if (Generic(bundle, image, layout, heaps, counts, owner, context, methodArguments, objects, records[slot + 1],
                        "System.Runtime.InteropServices", "MemoryMarshal", "GetReference", 1, arguments) != 1 ||
                    arguments[0] != GenericScalar.Key(5)) continue;
                if (Generic(bundle, image, layout, heaps, counts, owner, context, methodArguments, objects, records[asCall + 1],
                        "System.Runtime.CompilerServices", "Unsafe", "As", 2, arguments) != 2 ||
                    arguments[0] != GenericScalar.Key(5) || arguments[1] != GenericScalar.Key(5)) continue;
                // static !!0 ReadUnaligned<T>(ref byte): 10 01 01 1e 00 10 05
                if (Generic(bundle, image, layout, heaps, counts, owner, context, methodArguments, objects, records[read + 1],
                        "System.Runtime.CompilerServices", "Unsafe", "ReadUnaligned", 1, arguments, new byte[] { 0x10, 1, 1, 0x1e, 0, 0x10, 0x05 }) != 1)
                    continue;
                int type = arguments[0];
                if (!ObjectLayouts.IsValueType(objects, type)) continue;
                int plan = NativeAggregates.Plan(bundle, objects, type, nativePlans);
                if (plan <= 0 || NativeAggregates.Size(nativePlans.Plans, plan) <= 0) continue;
                Clear(records, slot);
                Clear(records, asCall);
                records[read] = ReadByteValue;
                records[read + 1] = plan;
                records[read + 3] = type;
            }
        }

        private static void Clear(int[] records, int slot)
        {
            records[slot] = Nop;
            records[slot + 1] = 0;
            records[slot + 3] = 0;
        }

        // The arity of the MethodSpec's arguments, written to `arguments`, when its target is the named member of the named
        // platform type (and, when given, its signature blob after the length byte is exactly `signature`); 0 otherwise.
        internal static int Generic(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int[] counts, int owner,
            int context, int[] methodArguments, int[] objects, int token, string space, string typeName, string name, int arity,
            int[] arguments, byte[] signature = null, bool allowDefinition = false)
        {
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, token, spec) < 0 ||
                spec[MethodSpecifications.Arity] != arity || arguments.Length < arity) return 0;
            int target = spec[MethodSpecifications.Target];
            var member = new int[AssemblyReferences.SymbolWidth];
            if ((target & 1) == 0)
            {
                // #232 (swarm G1, decision 0238 amendment): inside CoreLib the target is the MethodDef itself (Guid.TryParseExactD's
                // MemoryMarshal.AsBytes<GuidResult>). Only when the caller asks, and only for CoreLib's own definition.
                int row = target >> 1;
                int first = MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], new int[45]);
                if (!allowDefinition || first < 0 || row < 1 || row > counts[6] ||
                    !PlatformAssemblyIdentity.IsCoreLibDefinition(image, heaps, layout, counts) ||
                    !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), name)) return 0;
                int declaring = ObjectLayouts.Owner(image, heaps, layout, row, false);
                if (declaring < 1 || !ObjectLayouts.NamedDefinition(image, heaps, layout, counts, first, declaring, space, typeName))
                    return 0;
                member[5] = MethodDefinitions.ReadColumn(image, layout, row, 4);
            }
            else if (AssemblyReferences.ReadMember(image, heaps, layout, target >> 1, member) < 0 ||
                !MatchesAscii(image, heaps, (uint)member[4], name) || !MatchesAscii(image, heaps, (uint)member[2], typeName) ||
                !MatchesAscii(image, heaps, (uint)member[3], space)) return 0;
            if (signature != null)
            {
                int blob = member[5];
                if (blob < 1 || blob + 1 + signature.Length > heaps[1] || image[heaps[0] + blob] != signature.Length) return 0;
                for (int i = 0; i < signature.Length; i++)
                    if (image[heaps[0] + blob + 1 + i] != signature[i]) return 0;
            }
            var resolved = new int[arity];
            if (MethodInstantiations.ReadArguments(bundle, image, layout, heaps, owner, context, objects, methodArguments, spec,
                resolved) < 0) return 0;
            for (int i = 0; i < arity; i++) arguments[i] = resolved[i];
            return arity;
        }

        private static int Next(int[] records, int slot, int[] clauses)
        {
            int next = records[slot + 2] * Width;
            return next > slot && next < records.Length && !ValueOperands.Entry(records, next / Width, clauses) ? next : -1;
        }
    }
}
