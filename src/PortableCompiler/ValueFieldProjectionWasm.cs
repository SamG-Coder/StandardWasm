using static PeLibrary.ObjectLayouts;
using static PortableCompiler.BranchWasm;
using static PortableCompiler.SignatureTypes;
using static PortableCompiler.ValueFieldProjections;

namespace PortableCompiler
{
    internal static class ValueFieldProjectionWasm
    {
        internal const int FirstSnapshotHelper = 4, FirstBooleanHelper = 6, FirstWideHelper = 8, FirstNativeHelper = 10,
            FirstSingleHelper = 12, FirstDoubleHelper = 14, FirstPacked16Helper = 16, FirstByteHelper = 18, HelperCount = 20;

        internal static bool IsSnapshotHelper(int helper) => helper >= FirstSnapshotHelper && helper < FirstBooleanHelper;

        internal static int Take(byte[] code, int used, int source, int owner, int selector, int location, bool valueOwner, bool tracksRoots)
        {
            // The pair retains the containing object or the stable value cell.
            used = GuardNull(code, used, source);
            used = valueOwner ? LoadOperand(code, used, source, ValueLocation(owner), ValueLocation(owner)) :
                Local(code, used, 0x20, source);
            // Array indices and value-cell selectors are nonnegative. Direct
            // class-field selectors carry the original class as their owner.
            used = Const(code, used, valueOwner ? selector : ~selector);
            used = Gc(code, used, 0, ObjectLocation);
            // A ValueLocation normally holds a nominal snapshot. An
            // ObjectLocation payload instead describes a projected field.
            // The view group starts with a non-final native array. The nominal
            // group emits only final arrays, so its snapshots have distinct heaps.
            return IsValueLocation(location) ? ManagedValueLocationWasm.CreateCell(code, used, tracksRoots) : used;
        }

        internal static int Read(byte[] code, int used, int start, int address, int vector, int location,
            ValueFieldProjections projections)
        {
            if (projections.Uses(location))
            {
                // Decision 0238 amendment: a byte or 16-bit location whose owner is the ordinary vector skips the helper, so
                // only a projection or a byte view pays for the dispatch (one ref.test per access otherwise).
                bool fast = vector == Bytes || vector == Chars;
                if (fast) used = OwnerIsVector(code, used, address, vector, I32);
                if (fast) used = Gc(code, ManagedLocationWasm.AccessElement(code, used, address, vector), 0x0d, vector);
                if (fast) code[used++] = 0x05; // else
                used = Local(code, used, 0x20, address);
                used = Call(code, used, start, location, false, projections);
                if (fast) code[used++] = 0x0b;
                return used;
            }
            used = ManagedLocationWasm.AccessElement(code, used, address, vector);
            return Gc(code, used, vector == Bytes || vector == Chars ? 0x0d : 0x0b, vector);
        }

        // [] -> [], opening `if (location.owner is vector) (result)`.
        private static int OwnerIsVector(byte[] code, int used, int address, int vector, int result)
        {
            used = ManagedLocationWasm.LoadField(code, used, address, 0);
            used = RefType(code, used, 0x14, vector); // ref.test, non-null
            code[used++] = 0x04;
            if (result == I32) code[used++] = 0x7f;
            else code[used++] = 0x40;
            return used;
        }

        internal static int Write(byte[] code, int used, int start, int address, int source, int vector, int location,
            ValueFieldProjections projections)
        {
            bool dispatch = projections.Uses(location);
            if (dispatch && (vector == Bytes || vector == Chars))
            {
                // Decision 0238 amendment: the ordinary vector owner writes directly; a projection or byte view calls the helper.
                used = OwnerIsVector(code, used, address, vector, Void);
                used = ManagedLocationWasm.AccessElement(code, used, address, vector);
                used = source >= 0 ? Local(code, used, 0x20, source) : Const(code, used, 0);
                used = Gc(code, used, 0x0e, vector); // array.set
                code[used++] = 0x05;
                used = Local(code, used, 0x20, address);
                used = source >= 0 ? Local(code, used, 0x20, source) : Const(code, used, 0);
                used = Call(code, used, start, location, true, projections);
                code[used++] = 0x0b;
                return used;
            }
            used = dispatch ? Local(code, used, 0x20, address) :
                ManagedLocationWasm.AccessElement(code, used, address, vector);
            if (source >= 0) used = Local(code, used, 0x20, source);
            else if (vector == Bytes || vector == Ints || vector == NativeVector) used = Const(code, used, 0);
            else if (vector == Longs) used = WideConst(code, used, 0, 0);
            else if (vector == Singles)
            {
                code[used++] = 0x43; // f32.const +0
                code[used++] = 0; code[used++] = 0; code[used++] = 0; code[used++] = 0;
            }
            else if (vector == Doubles)
            {
                code[used++] = 0x44; // f64.const +0
                for (int i = 0; i < 8; i++) code[used++] = 0;
            }
            else
            {
                code[used++] = 0xd0; // ref.null eq
                code[used++] = 0x6d;
            }
            return dispatch ? Call(code, used, start, location, true, projections) : Gc(code, used, 0x0e, vector);
        }

        private static int Call(byte[] code, int used, int start, int location, bool write, ValueFieldProjections projections)
        {
            int helper = location == Int32Location ? 0 : location == BooleanLocation ? FirstBooleanHelper :
                location == Int64Location ? FirstWideHelper :
                location == NativeIntLocation ? FirstNativeHelper : location == SingleLocation ? FirstSingleHelper :
                location == DoubleLocation ? FirstDoubleHelper : IsPacked16Location(location) ? FirstPacked16Helper :
                location == WritableByteLocation ? FirstByteHelper : 2;
            if (write) helper++;
            return CallHelper(code, used, start, helper, projections);
        }

        internal static int CallSnapshot(byte[] code, int used, int start, bool write, ValueFieldProjections projections) =>
            CallHelper(code, used, start, FirstSnapshotHelper + (write ? 1 : 0), projections);

        private static int CallHelper(byte[] code, int used, int start, int helper, ValueFieldProjections projections)
        {
            code[used++] = 0x10;
            return WasmIndexFixups.WriteAt(code, used, start, projections.Fixups, helper);
        }

        internal static int ValueType(int helper) => helper >= FirstPacked16Helper ? I32 :
            helper >= FirstDoubleHelper ? F64 : helper >= FirstSingleHelper ? F32 :
            helper >= FirstNativeHelper ? Native :
            helper >= FirstWideHelper ? I64 :
            helper < 2 || helper >= FirstBooleanHelper ? I32 : ObjectReference;

        internal static int WriteHelper(byte[] code, int used, int[] objects, ValueFieldProjections projections, int helper)
        {
            bool write = (helper & 1) != 0;
            bool aggregate = IsSnapshotHelper(helper);
            int kind = aggregate ? Aggregate : helper < 2 ? Scalar :
                helper >= FirstByteHelper ? ByteScalar : helper >= FirstPacked16Helper ? Packed16Scalar :
                helper >= FirstDoubleHelper ? DoubleScalar : helper >= FirstSingleHelper ? SingleScalar :
                helper >= FirstNativeHelper ? NativeScalar : helper >= FirstWideHelper ? WideScalar : helper >= FirstBooleanHelper ? BooleanScalar : Reference;
            int value = ValueType(helper);
            int vector = kind == Scalar ? Ints : kind == BooleanScalar || kind == ByteScalar ? Bytes : kind == Packed16Scalar ? Chars :
                kind == WideScalar ? Longs : kind == NativeScalar ? NativeVector : kind == SingleScalar ? Singles :
                kind == DoubleScalar ? Doubles : projections.ReferenceVector;
            int scalarLocation = kind == Scalar ? Int32Location : kind == WideScalar ? Int64Location :
                kind == BooleanScalar ? BooleanLocation : kind == NativeScalar ? NativeIntLocation : 0;
            const int address = 0, replacement = 1;
            int parent = write ? 2 : 1;
            int descriptor = aggregate ? parent + 1 : address;
            int locals = aggregate ? 2 : 1;
            for (int i = 0; i < projections.Count; i++)
                if (ValueFieldProjections.Kind(projections.Location(i)) == kind &&
                    IsValueType(objects, projections.Owner(i))) locals++;
            // Decision 0238 amendment: byte views add one snapshot local per view type and two i32 locals (offset, shift).
            bool views = kind == ByteScalar && projections.ViewCount > 0;
            int viewBase = parent + locals;
            if (views) locals += projections.ViewCount + 2;
            if (code.Length - used < 96 || locals > 49998 || locals > (code.Length - used - 96) / 8) return -3;
            used = WasmBinary.Unsigned(code, used, locals);
            code[used++] = 1;
            used = WasmBinary.ValueType(code, used, ValueLocation(FirstClass));
            if (aggregate)
            {
                code[used++] = 1;
                used = WasmBinary.ValueType(code, used, ObjectLocation);
            }
            for (int i = 0; i < projections.Count; i++)
            {
                if (ValueFieldProjections.Kind(projections.Location(i)) != kind ||
                    !IsValueType(objects, projections.Owner(i))) continue;
                code[used++] = 1;
                used = WasmBinary.ValueType(code, used, projections.Owner(i));
            }
            if (views)
            {
                for (int tag = 0; tag < projections.ViewCount; tag++)
                {
                    code[used++] = 1;
                    used = WasmBinary.ValueType(code, used, projections.ViewType(tag));
                }
                code[used++] = 1; code[used++] = 0x7f; // i32: the byte offset
                code[used++] = 1; code[used++] = 0x7f; // i32: its bit shift in the slot
            }

            used = GuardNull(code, used, address);
            if (scalarLocation != 0 && projections.UsesClass(scalarLocation))
            {
                used = ClassScalars(code, used, objects, projections, address, replacement, write, scalarLocation);
                if (used < 0) return used;
            }
            used = ProjectionMarker(code, used, address, aggregate);
            int locationType = aggregate ? ObjectLocation : ValueLocation(FirstClass);
            used = RefType(code, used, 0x14, locationType); // ref.test, non-null
            code[used++] = 0x04; code[used++] = 0x40;
            if (aggregate)
            {
                used = ProjectionMarker(code, used, address, true);
                used = RefType(code, used, 0x16, ObjectLocation);
                used = Local(code, used, 0x21, descriptor);
            }
            used = ManagedLocationWasm.LoadField(code, used, descriptor, 0);
            used = RefType(code, used, 0x16, ValueLocation(FirstClass)); // ref.cast, non-null
            used = Local(code, used, 0x21, parent);
            if (views)
            {
                used = ValueByteViewsWasm.Dispatch(code, used, objects, projections, write, address, replacement, parent, viewBase);
                if (used < 0) return used;
            }
            int snapshot = parent + (aggregate ? 2 : 1);
            for (int i = 0; i < projections.Count; i++)
            {
                int location = projections.Location(i);
                if (ValueFieldProjections.Kind(location) != kind) continue;
                int owner = projections.Owner(i), field = projections.Ordinal(i);
                if (!IsValueType(objects, owner)) continue;
                int fields = write ? FieldCount(objects, owner) : 0;
                if (code.Length - used < 128 || fields > (code.Length - used - 128) / 16) return -3;
                used = ManagedLocationWasm.LoadField(code, used, descriptor, 1);
                used = Const(code, used, i);
                code[used++] = 0x46; // i32.eq
                code[used++] = 0x04; code[used++] = 0x40;
                if (IsExplicitValue(objects, owner))
                {
                    // Stage 862: an explicit-layout owner's selector ordinal is the member's slot projection. The helper
                    // carries the member zero-extended (a 16-bit location's ldind.i2 sign-extends after the read, as for Chars).
                    int storage = ExplicitStorage(kind);
                    if (write)
                        used = ExplicitValueWasm.UpdateAtLocation(code, used, objects, owner, parent, snapshot, field, storage,
                            replacement, value, projections, 0);
                    else
                    {
                        used = ManagedValueLocationWasm.ReadLocation(code, used, parent, owner, projections);
                        used = Local(code, used, 0x21, snapshot);
                        used = ValueFieldsWasm.Materialize(code, used, owner, snapshot);
                        used = ExplicitValueWasm.LoadSlot(code, used, objects, owner, field, storage, snapshot);
                    }
                }
                else if (write)
                    used = ValueFieldsWasm.Update(code, used, objects, owner, parent, snapshot, field,
                        replacement, value, location: true, widenedReplacement: value == ObjectReference, projections: projections);
                else
                {
                    used = ManagedValueLocationWasm.ReadLocation(code, used, parent, owner, projections);
                    used = Local(code, used, 0x21, snapshot);
                    used = ValueFieldsWasm.Materialize(code, used, owner, snapshot);
                    // The ordinal is physical. Boolean projections have already
                    // proved packed storage and require struct.get_u.
                    used = Gc(code, used, kind == BooleanScalar ? 4 : 2, owner);
                    used = WasmBinary.Unsigned(code, used, field);
                }
                code[used++] = 0x0f; // return
                code[used++] = 0x0b;
                snapshot++;
            }
            if (code.Length - used < 48) return -3;
            code[used++] = 0x00; // The owning cell always carries a selector for this location kind.
            code[used++] = 0x0b;
            if (aggregate)
            {
                used = Local(code, used, 0x20, address);
                if (write)
                {
                    used = Local(code, used, 0x20, replacement);
                    used = ManagedValueLocationWasm.WriteSnapshot(code, used);
                }
                else used = ManagedValueLocationWasm.ReadRawSnapshot(code, used);
            }
            else
            {
                used = ManagedLocationWasm.AccessElement(code, used, address, vector);
                if (write) used = Local(code, used, 0x20, replacement);
                used = Gc(code, used, write ? 0x0e : vector == Bytes ? 0x0d : 0x0b, vector);
            }
            code[used++] = 0x0b;
            return used;
        }

        private static int ClassScalars(byte[] code, int used, int[] objects, ValueFieldProjections projections,
            int address, int replacement, bool write, int location)
        {
            if (code.Length - used < 96) return -3;
            used = ManagedLocationWasm.LoadField(code, used, address, 1);
            used = Const(code, used, 0);
            code[used++] = 0x48; // i32.lt_s
            code[used++] = 0x04; code[used++] = 0x40;
            for (int i = 0; i < projections.Count; i++)
            {
                int owner = projections.Owner(i);
                if (projections.Location(i) != location || IsValueType(objects, owner)) continue;
                if (code.Length - used < 96) return -3;
                used = ManagedLocationWasm.LoadField(code, used, address, 1);
                used = Const(code, used, ~i);
                code[used++] = 0x46; // i32.eq
                code[used++] = 0x04; code[used++] = 0x40;
                used = ManagedLocationWasm.LoadField(code, used, address, 0);
                used = RefType(code, used, 0x16, owner);
                if (write) used = Local(code, used, 0x20, replacement);
                used = Gc(code, used, write ? 5 : location == BooleanLocation ? 4 : 2, owner);
                used = WasmBinary.Unsigned(code, used, projections.Ordinal(i));
                code[used++] = 0x0f;
                code[used++] = 0x0b;
            }
            if (code.Length - used < 2) return -3;
            code[used++] = 0x00; // Negative selectors belong to a registered class field.
            code[used++] = 0x0b;
            return used;
        }

        private static int ProjectionMarker(byte[] code, int used, int address, bool aggregate) =>
            aggregate ? ManagedValueLocationWasm.ReadRawSnapshot(code, Local(code, used, 0x20, address)) :
                ManagedLocationWasm.LoadField(code, used, address, 0);

        private static int RefType(byte[] code, int used, byte opcode, int type)
        {
            code[used++] = 0xfb;
            code[used++] = opcode;
            return WasmBinary.Signed(code, used, WasmBinary.HeapType(type));
        }
    }
}
