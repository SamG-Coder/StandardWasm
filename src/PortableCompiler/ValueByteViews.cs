using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0238 amendment (#232, swarm G1): a writable byte view of an explicit-layout value at its managed location, as .NET 10's
    // Guid.TryParseExactD and TryParseExactN write the parsed bytes:
    //
    //   <T location>; newobj Span<T>::.ctor(ref T); call MemoryMarshal.AsBytes<T>(Span<T>); stloc V   -> ValueByteView; nop; stloc V
    //   ldloca V; <index>; call Span<byte>::get_Item                                           -> ldloc V; <index>; ValueByteAddress
    //   ldloca V; call Span<byte>::get_Length                                                  -> ldloc V; SpanLength
    //
    // The view's owner is the value cell itself, so each element access reads or rewrites the cell's current snapshot: a write
    // through another alias while the view is live is seen, as the CLR's bytes are one memory. Element locations go through the
    // byte projection helpers (ValueFieldProjectionWasm), which test the owner kind once per access. V must be a Span<byte> local
    // used only as above (stored once, never copied, never passed): Span<byte> operations other than indexing and Length do not
    // know this owner kind. T must be a value with slots whose integer slots hold each member byte exactly once; a byte no member
    // stores (padding) traps when accessed. Anything else keeps the Span<T> constructor's located -2.
    internal static class ValueByteViews
    {
        internal static void Lower(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int context,
            int[] methodArguments, int[] objects, int[] frame, int parameters, int[] records, int[] clauses,
            ValueFieldProjections projections)
        {
            int[] counts = null;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] != MemberCall || records[slot + 3] != 0x73) continue;
                if (counts == null)
                {
                    counts = new int[45];
                    if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return;
                }
                LowerView(bundle, image, layout, heaps, counts, owner, context, methodArguments, objects, frame, parameters, records,
                    clauses, slot, projections);
            }
        }

        private static void LowerView(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int[] counts, int owner,
            int context, int[] methodArguments, int[] objects, int[] frame, int parameters, int[] records, int[] clauses, int create,
            ValueFieldProjections projections)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, records[create + 1], reference, allowClosedParent: true) < 0 ||
                reference[AssemblyReferences.GenericParent] == 0 || !MatchesAscii(image, heaps, (uint)reference[4], ".ctor")) return;
            // instance void .ctor(!0&)
            uint blob = (uint)reference[5], at = (uint)heaps[0] + blob;
            if (blob == 0 || blob + 7 > (uint)heaps[1] || image[at] != 6 || U32(image, at + 1) != 0x10010120 ||
                U16(image, at + 5) != 0x0013) return;
            var arguments = new int[1];
            if (ManagedReferenceSignatures.ReadInstantiationArguments(bundle, image, layout, heaps, owner,
                reference[AssemblyReferences.GenericParent], objects, context, methodArguments, arguments) != 1) return;
            // The constructor's span is Span<T>: AsBytes<T>(Span<T>) consumes it and its Span<byte> result is stored to V below.
            int type = arguments[0];
            int asBytes = Next(records, create, clauses);
            if (asBytes < 0 || records[asBytes] != MethodSpecCall ||
                ByteStructReads.Generic(bundle, image, layout, heaps, counts, owner, context, methodArguments, objects,
                    records[asBytes + 1], "System.Runtime.InteropServices", "MemoryMarshal", "AsBytes", 1, arguments,
                    allowDefinition: true) != 1 ||
                arguments[0] != type) return;
            int store = Next(records, asBytes, clauses);
            if (store < 0 || records[store] != Store) return;
            int view = records[store + 1];
            if (view < parameters || view >= frame.Length || frame[view] != WritableByteSpan) return;
            int size = ByteLayout(bundle, objects, type, null);
            if (size <= 0) return;

            // Every other mention of V is `ldloca V` feeding get_Item or get_Length.
            int uses = 0;
            var addresses = new int[records.Length / Width];
            var calls = new int[records.Length / Width];
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot];
                if (kind != Load && kind != Store && kind != FrameAddress || records[slot + 1] != view || slot == store) continue;
                if (kind != FrameAddress) return;
                int call = IndexedCall(image, heaps, layout, records, clauses, slot, bundle, owner, context, methodArguments, objects);
                if (call < 0) return;
                addresses[uses] = slot;
                calls[uses++] = call;
            }
            var data = new int[2 * ObjectLayouts.LayoutFieldCount(objects, type)];
            ByteLayout(bundle, objects, type, data);
            int tag = projections.AddView(type, data);
            if (tag < 0) return;

            records[create] = ValueByteView;
            records[create + 1] = size;
            records[create + 3] = type;
            records[asBytes] = Nop;
            records[asBytes + 1] = 0;
            records[asBytes + 3] = 0;
            for (int i = 0; i < uses; i++)
            {
                int call = calls[i];
                records[addresses[i]] = Load;
                bool length = records[call] == MemberCall && IsLength(image, heaps, layout, records[call + 1]);
                records[call] = length ? SpanLength : ValueByteAddress;
                records[call + 1] = length ? 0 : tag;
                records[call + 3] = length ? WritableByteSpan : type;
            }
        }

        // The Span<byte>::get_Item or get_Length call whose receiver is the address at `address` (straight-line index pushes in
        // between), or -1.
        private static int IndexedCall(byte[] image, int[] heaps, int[] layout, int[] records, int[] clauses, int address,
            BundleImages bundle, int owner, int context, int[] methodArguments, int[] objects)
        {
            int call = Next(records, address, clauses), depth = 1;
            for (int steps = 0; call >= 0 && steps < 16 && records[call] != MemberCall; steps++)
            {
                int k = records[call];
                if (k == Load || k == Constant) depth++;
                else if (k == ConvertInteger || k == Nop) { if (depth < 2) return -1; }
                else if (k == Binary) { if (depth < 3) return -1; depth--; }
                else return -1;
                call = Next(records, call, clauses);
            }
            if (call < 0 || records[call] != MemberCall || records[call + 3] != 0x28) return -1;
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, records[call + 1], reference, allowClosedParent: true) < 0 ||
                reference[AssemblyReferences.GenericParent] == 0 ||
                ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps, owner,
                    reference[AssemblyReferences.GenericParent], objects, context, methodArguments) != WritableByteSpan) return -1;
            bool length = MatchesAscii(image, heaps, (uint)reference[4], "get_Length");
            bool item = MatchesAscii(image, heaps, (uint)reference[4], "get_Item");
            return length && depth == 1 || item && depth == 2 ? call : -1;
        }

        private static bool IsLength(byte[] image, int[] heaps, int[] layout, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            return AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) >= 0 &&
                MatchesAscii(image, heaps, (uint)reference[4], "get_Length");
        }

        // sizeof(T) when T's integer slots hold each byte a member stores exactly once, else 0. `data`, when given, receives each
        // slot's [first byte, end byte) (0, 0 for a slot that stores no bytes). Padding no member stores (GuidResult's bytes 17-19
        // after its one-byte _throwStyle) has no home: accessing it through a view traps (ValueByteViewsWasm), where the CLR would
        // read or write bytes this representation does not keep.
        internal static int ByteLayout(BundleImages bundle, int[] objects, int type, int[] data)
        {
            if (!ObjectLayouts.HasExplicitSlots(objects, type) || ObjectLayouts.IsByRefLikeValue(objects, type)) return 0;
            int assembly = ObjectLayouts.AssemblyOf(objects, type);
            byte[] image = bundle.Get(assembly);
            var layout = new int[4];
            var heaps = new int[8];
            if (image == null || CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return 0;
            int fields = ObjectLayouts.FieldCount(objects, type), first = ObjectLayouts.FirstRow(objects, type);
            var offsets = new int[fields];
            if (ExplicitValueLayouts.Read(image, heaps, layout, ObjectLayouts.TypeDef(objects, type), first, offsets, wide: true) < 0)
                return 0;
            int slots = ObjectLayouts.LayoutFieldCount(objects, type);
            var begins = new int[slots];
            var ends = new int[slots];
            for (int i = 0; i < slots; i++) begins[i] = -1;
            int reach = 0, align = 1;
            for (int index = 0; index < fields; index++)
            {
                int storage = ObjectLayouts.FieldTypeAt(objects, type, index);
                int projection = storage == 0 ? -1 : ObjectLayouts.FieldOrdinal(objects, type, first + index);
                if (projection < 0 || offsets[index] <= 0) continue;
                int offset = offsets[index] - 1, width = ExplicitValueLayouts.Width(storage);
                if (offset + width > reach) reach = offset + width;
                if (width > align) align = width > 8 ? 8 : width;
                int slot = projection / ObjectLayouts.ExplicitSlotWidth;
                if (slot >= slots || width == 0) return 0;
                int begin = offset - projection % ObjectLayouts.ExplicitSlotWidth;
                if (begins[slot] >= 0 && begins[slot] != begin) return 0;
                begins[slot] = begin;
                if (offset + width > ends[slot]) ends[slot] = offset + width;
            }
            // sizeof(T): the declared size, or else the members' reach rounded up to the largest member's alignment (at most the
            // declared pack), as the CLR lays out an explicit struct of primitives (GuidResult: 20).
            var counts = new int[45];
            var declared = new uint[2];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0 ||
                ExplicitValueLayouts.ReadClassLayout(image, heaps, layout, counts, ObjectLayouts.TypeDef(objects, type), declared) < 0)
                return 0;
            if (declared[0] != 0 && declared[0] < align) align = (int)declared[0];
            int size = declared[1] != 0 ? (int)declared[1] : (reach + align - 1) / align * align;
            if (size < reach || size <= 0 || size > 64) return 0;
            long covered = 0;
            for (int slot = 0; slot < slots; slot++)
            {
                if (begins[slot] < 0) { if (data != null) { data[2 * slot] = 0; data[2 * slot + 1] = 0; } continue; }
                int physical = ObjectLayouts.LayoutFieldType(objects, type, slot);
                int capacity = physical == I64 ? 8 : physical == I32 ? 4 : IsNarrow(physical) ? ExplicitValueLayouts.Width(physical) : 0;
                if (capacity == 0 || ends[slot] - begins[slot] > capacity) return 0;
                for (int at = begins[slot]; at < ends[slot]; at++)
                {
                    if (at < 0 || at >= size || (covered & 1L << at) != 0) return 0;
                    covered |= 1L << at;
                }
                if (data != null) { data[2 * slot] = begins[slot]; data[2 * slot + 1] = ends[slot]; }
            }
            return covered != 0 ? size : 0;
        }

        private static int Next(int[] records, int slot, int[] clauses)
        {
            int next = records[slot + 2] * Width;
            return next > slot && next < records.Length && !ValueOperands.Entry(records, next / Width, clauses) ? next : -1;
        }
    }
}
