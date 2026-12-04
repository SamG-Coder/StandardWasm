using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // Decision 0222 (lane C2, #329): ReadOnlySpan<T> of a blittable struct T over bytes, as System.Drawing's Icon.Initialize reads its
    // ICONDIRENTRY array through SpanReader<byte>.TryRead<T>(count, out ReadOnlySpan<T>). Such a span is a StructByteSpan: a
    // read-only byte view (the byte[] owner or a native address, the byte start, count * sizeof(T) bytes). Only these shapes use it:
    //
    //   GetReference<byte>(ReadOnlySpan<byte>); As<byte, T>; <count>; CreateReadOnlySpan<T>(ref T, int)  -> CreateStructByteSpan
    //   ldloca S; call ReadOnlySpan<T>::get_Length                     -> ldloc S; SpanLength; ldc sizeof(T); div
    //   ldloca S; <index>; call ReadOnlySpan<T>::get_Item; ldobj T      -> ldloc S; <index>; ReadByteElement
    //   ldloca S; <index>; call ReadOnlySpan<T>::get_Item; ldfld F      -> ldloc S; <index>; ReadByteElement; ldfld F
    //
    // Each element read decodes T's native layout (decision 0071) from the owner at start + index * sizeof(T), with no copy, after
    // the CLR's bounds check. Any other use of the span reaches SpanMetadata.Accessor, which refuses StructByteSpan: a located -2.
    internal static class StructByteSpans
    {
        internal static void Lower(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int context,
            int[] methodArguments, int[] objects, int[] frame, int[] records, int[] clauses, NativeAggregatePlans nativePlans)
        {
            int[] counts = null;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                int kind = records[slot];
                if (kind != MethodSpecCall && kind != FrameAddress && kind != MemberCall) continue;
                if (counts == null)
                {
                    counts = new int[45];
                    if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return;
                }
                if (kind == MethodSpecCall)
                    LowerProducer(bundle, image, layout, heaps, counts, owner, context, methodArguments, objects, records, clauses, slot,
                        nativePlans);
                else if (kind == MemberCall)
                    LowerCellView(bundle, image, layout, heaps, owner, context, methodArguments, objects, records, slot, nativePlans);
                else if (frame[records[slot + 1]] == StructByteSpan)
                    LowerUse(bundle, image, layout, heaps, owner, context, methodArguments, objects, records, clauses, slot, nativePlans);
            }
        }

        private static void LowerProducer(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int[] counts, int owner,
            int context, int[] methodArguments, int[] objects, int[] records, int[] clauses, int slot, NativeAggregatePlans nativePlans)
        {
            var arguments = new int[2];
            if (ByteStructReads.Generic(bundle, image, layout, heaps, counts, owner, context, methodArguments, objects, records[slot + 1],
                    "System.Runtime.InteropServices", "MemoryMarshal", "GetReference", 1, arguments) != 1 ||
                arguments[0] != GenericScalar.Key(5)) return;
            int asCall = Next(records, slot, clauses);
            if (asCall < 0 || records[asCall] != MethodSpecCall ||
                ByteStructReads.Generic(bundle, image, layout, heaps, counts, owner, context, methodArguments, objects, records[asCall + 1],
                    "System.Runtime.CompilerServices", "Unsafe", "As", 2, arguments) != 2 || arguments[0] != GenericScalar.Key(5)) return;
            int type = arguments[1];
            // The count: straight-line pushes (one value) up to CreateReadOnlySpan<T>(ref T, int).
            int create = Next(records, asCall, clauses), depth = 0;
            for (int steps = 0; create >= 0 && steps < 16 && records[create] != MethodSpecCall; steps++)
            {
                int k = records[create];
                if (k == Load || k == Constant || k == SizeOf) depth++;
                else if (k == GetField || k == ConvertInteger || k == Nop) { if (depth < 1) return; }
                else if (k == Binary) { if (depth < 2) return; depth--; }
                else return;
                create = Next(records, create, clauses);
            }
            if (create < 0 || depth != 1 || records[create] != MethodSpecCall ||
                ByteStructReads.Generic(bundle, image, layout, heaps, counts, owner, context, methodArguments, objects, records[create + 1],
                    "System.Runtime.InteropServices", "MemoryMarshal", "CreateReadOnlySpan", 1, arguments) != 1 ||
                arguments[0] != type) return;
            int size = StructSize(bundle, objects, type, nativePlans);
            if (size <= 0) return;
            Clear(records, slot);
            Clear(records, asCall);
            records[create] = CreateStructByteSpan;
            records[create + 1] = size;
            records[create + 3] = 0;
        }

        private static void LowerUse(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int context,
            int[] methodArguments, int[] objects, int[] records, int[] clauses, int address, NativeAggregatePlans nativePlans)
        {
            // The member call that takes the address as its receiver: straight-line index pushes in between.
            int call = Next(records, address, clauses), depth = 1;
            for (int steps = 0; call >= 0 && steps < 16 && records[call] != MemberCall; steps++)
            {
                int k = records[call];
                if (k == Load || k == Constant) depth++;
                else if (k == ConvertInteger || k == Nop) { if (depth < 2) return; }
                else if (k == Binary) { if (depth < 3) return; depth--; }
                else return;
                call = Next(records, call, clauses);
            }
            if (call < 0 || records[call] != MemberCall || records[call + 3] != 0x28) return;
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, records[call + 1], reference, allowClosedParent: true) < 0) return;
            int parent = reference[AssemblyReferences.GenericParent];
            if (parent == 0) return;
            bool length = MatchesAscii(image, heaps, (uint)reference[4], "get_Length");
            bool item = MatchesAscii(image, heaps, (uint)reference[4], "get_Item");
            if (length ? depth != 1 : !item || depth != 2) return;
            // The element type, from the call's own ReadOnlySpan<T> TypeSpec.
            int type = SpanElementOf(bundle, image, layout, heaps, owner, context, methodArguments, objects, parent);
            int size = StructSize(bundle, objects, type, nativePlans);
            if (size <= 0) return;
            if (length)
            {
                // get_Length is 5 bytes: its next two operand records hold `ldc sizeof(T); div`.
                if (call + 2 * Width >= records.Length || records[call + Width] != 0 || records[call + 2 * Width] != 0) return;
                int after = records[call + 2];
                records[address] = Load;
                records[call] = SpanLength;
                records[call + 1] = 0;
                records[call + 2] = call / Width + 1;
                records[call + 3] = StructByteSpan;
                Set(records, call + Width, Constant, size, call / Width + 2, 0);
                Set(records, call + 2 * Width, Binary, 0x6e, after, 0); // i32.div_u: the byte length is count * size
                return;
            }
            int use = Next(records, call, clauses);
            if (use < 0 || records[use] != LoadObject && records[use] != GetField) return;
            int plan = NativeAggregates.Plan(bundle, objects, type, nativePlans);
            if (plan <= 0) return;
            records[address] = Load;
            records[call] = ReadByteElement;
            records[call + 1] = plan;
            records[call + 3] = type;
            if (records[use] == LoadObject) Clear(records, use);
        }

        // Decision 0222 amendment (#232, swarm G1, Graphics.DrawLines/FillRectangles' array overloads): `call Span<T>::op_Implicit(Span<T>)`
        // returning ReadOnlySpan<T> of a blittable struct T. Span<T> is decision 0211's value span over T[]'s struct cells; the result
        // keeps that cell vector as a third StructByteSpan owner kind, so it aliases the array as the CLR's view does.
        private static void LowerCellView(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int context,
            int[] methodArguments, int[] objects, int[] records, int slot, NativeAggregatePlans nativePlans)
        {
            if (records[slot + 3] != 0x28) return;
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, records[slot + 1], reference, allowClosedParent: true) < 0) return;
            int parent = reference[AssemblyReferences.GenericParent];
            if (parent == 0 || !MatchesAscii(image, heaps, (uint)reference[4], "op_Implicit")) return;
            int spanType = ManagedReferenceSignatures.ReadInstantiation(bundle, image, layout, heaps, owner, parent, objects, context,
                methodArguments);
            if (!IsValueSpan(spanType)) return;
            // static ReadOnlySpan<!0> op_Implicit(Span<!0>): the return type is the read-only definition, the parameter the writable one.
            int blob = reference[5];
            if (blob < 1 || blob >= heaps[1]) return;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, limit, next);
            int start = next[0], end = start + size;
            if (size < 3 || size > limit - start || image[start] != 0 || image[start + 1] != 1) return;
            int parameter = SpanMetadata.OpenSpan(image, layout, heaps, start + 2, end, next, false);
            if (parameter < 0 || SpanMetadata.OpenSpan(image, layout, heaps, parameter, end, next, true) != end) return;
            int type = SpanElement(spanType);
            int bytes = StructSize(bundle, objects, type, nativePlans);
            if (bytes <= 0) return;
            records[slot] = CellStructByteSpan;
            records[slot + 1] = bytes;
            records[slot + 3] = type;
        }

        // Decision 0222 amendment: `ldarga/ldloca S; call ReadOnlySpan<T>::GetPinnableReference(); stloc P` over a StructByteSpan S, with
        // P a pinned `T&` whose pointer ReadOnlyStringPins.ProveReadOnly proves is only read: read through, or passed to an allowlisted
        // native input (NativeInputPins: GDI+'s GdipDrawLinesI/GdipFillRectangles point and rect arrays). The address becomes
        // `ldarg/ldloc S` and the call PinStructByteSpan: a native view pins at its address, and a byte or struct-cell owner is copied to
        // a shadow-stack block, exact because nothing writes through the pointer and the copy is made where the CLR pins. A writable
        // pin (Span<T>, or any write through the pointer) keeps its located -2.
        internal static void LowerPins(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int context,
            int[] methodArguments, int[] objects, int[] frame, int[] records, int[] pinned, int parameters, int locals, int[] clauses,
            NativeAggregatePlans nativePlans, PointerWordWraps.Scope scope)
        {
            if (clauses.Length != 0) return;
            var counts = new int[45];
            if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return;
            for (int i = 0; i < locals; i++)
            {
                if (pinned[i] != PinnedLocals.Value) continue;
                int local = parameters + i;
                var pins = new int[records.Length / Width];
                var types = new int[records.Length / Width];
                int count = 0;
                for (int address = 0; address < records.Length; address += Width)
                {
                    if (records[address] != FrameAddress || frame[records[address + 1]] != StructByteSpan) continue;
                    int call = RecordWalk.Successor(records, address);
                    if (call < 0 || records[call] != MemberCall || records[call + 3] != 0x28) continue;
                    var reference = new int[AssemblyReferences.SymbolWidth];
                    if (AssemblyReferences.ReadMember(image, heaps, layout, records[call + 1], reference, allowClosedParent: true) < 0 ||
                        reference[AssemblyReferences.GenericParent] == 0 ||
                        !MatchesAscii(image, heaps, (uint)reference[4], "GetPinnableReference")) continue;
                    int store = RecordWalk.Successor(records, call);
                    if (store < 0 || records[store] != Store || records[store + 1] != local) continue;
                    int type = SpanElementOf(bundle, image, layout, heaps, owner, context, methodArguments, objects,
                        reference[AssemblyReferences.GenericParent]);
                    if (StructSize(bundle, objects, type, nativePlans) <= 0) continue;
                    types[count] = type;
                    pins[count++] = call;
                }
                if (count == 0) continue;
                if (scope != null) scope.Guard = 0;
                if (!ReadOnlyStringPins.ProveReadOnly(image, heaps, layout, counts, records, local, pins, count, scope) ||
                    scope != null && scope.Guard != 0) continue;
                for (int k = 0; k < count; k++)
                {
                    int call = pins[k];
                    records[RecordWalk.Predecessor(records, call)] = Load;
                    records[call] = PinStructByteSpan;
                    records[call + 1] = NativeAggregates.Plan(bundle, objects, types[k], nativePlans);
                    records[call + 3] = types[k];
                }
                pinned[i] = 0;
            }
        }

        // T of a ReadOnlySpan<T> TypeSpec (GENERICINST valuetype ReadOnlySpan`1 <T>), or 0.
        private static int SpanElementOf(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int context,
            int[] methodArguments, int[] objects, int parent)
        {
            var arguments = new int[1];
            return ManagedReferenceSignatures.ReadInstantiationArguments(bundle, image, layout, heaps, owner, parent, objects, context,
                methodArguments, arguments) == 1 ? arguments[0] : 0;
        }

        private static int StructSize(BundleImages bundle, int[] objects, int type, NativeAggregatePlans nativePlans)
        {
            if (type < ObjectLayouts.FirstClass || !ObjectLayouts.IsValueType(objects, type)) return 0;
            int plan = NativeAggregates.Plan(bundle, objects, type, nativePlans);
            return plan > 0 ? NativeAggregates.Size(nativePlans.Plans, plan) : 0;
        }

        private static void Clear(int[] records, int slot)
        {
            records[slot] = Nop;
            records[slot + 1] = 0;
            records[slot + 3] = 0;
        }

        private static void Set(int[] records, int slot, int kind, int operand, int next, int extra)
        {
            records[slot] = kind;
            records[slot + 1] = operand;
            records[slot + 2] = next;
            records[slot + 3] = extra;
        }

        private static int Next(int[] records, int slot, int[] clauses)
        {
            int next = records[slot + 2] * Width;
            return next > slot && next < records.Length && !ValueOperands.Entry(records, next / Width, clauses) ? next : -1;
        }
    }
}
