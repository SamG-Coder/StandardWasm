using PeLibrary;
using static PeLibrary.ObjectLayouts;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // A selector belongs to one emission pass: its owner is a closed Wasm
    // layout ID. Only the need for each kind of helper survives a retry.
    internal sealed class ValueFieldProjections
    {
        private const int Width = 3;
        private int[] fields = new int[12];
        internal readonly int KnownKinds;
        internal readonly int[] Fixups = new int[ValueFieldProjectionWasm.HelperCount];
        internal int Count, Kinds;
        internal int ReferenceVector;

        internal ValueFieldProjections(int knownKinds, int[] objects)
        {
            KnownKinds = knownKinds;
            if ((knownKinds & Reference) != 0)
                ReferenceVector = RegisterArray(objects, ObjectReference);
        }

        internal const int Scalar = 1, Reference = 2, Aggregate = 4, ClassScalar = 8, BooleanScalar = 16,
            WideScalar = 32, ClassWideScalar = 64, ClassBooleanScalar = 128, NativeScalar = 256, ClassNativeScalar = 512,
            SingleScalar = 1024, DoubleScalar = 2048, // value-type fields only: class float fields are not projected
            // #232 (Claude, swarm G1; Stage 862): 16-bit and byte members of an explicit-layout value only (Bind).
            Packed16Scalar = 4096, ByteScalar = 8192;

        // The kinds an explicit-layout member may project as, and the member storage its helper reads and writes.
        internal static int ExplicitStorage(int kind) => kind == Scalar ? I32 : kind == WideScalar ? I64 :
            kind == Packed16Scalar ? Unsigned16 : kind == ByteScalar || kind == BooleanScalar ? Unsigned8 : 0;

        internal static int Kind(int location) => location == Int32Location ? Scalar :
            IsPacked16Location(location) ? Packed16Scalar : location == WritableByteLocation ? ByteScalar :
            location == BooleanLocation ? BooleanScalar : location == Int64Location ? WideScalar :
            location == NativeIntLocation ? NativeScalar :
            location == SingleLocation ? SingleScalar : location == DoubleLocation ? DoubleScalar :
            IsReferenceLocation(location) ? Reference : IsValueLocation(location) ? Aggregate : 0;

        internal static int DecodeLocation(int[] objects, int encoded) =>
            IsValueType(objects, encoded) ? ValueLocation(encoded) : encoded;

        internal bool Uses(int location) =>
            (KnownKinds & (Kind(location) | ClassKind(location))) != 0;

        internal bool UsesClass(int location) => (KnownKinds & ClassKind(location)) != 0;

        private static int ClassKind(int location) =>
            location == Int32Location ? ClassScalar : location == Int64Location ? ClassWideScalar :
            location == BooleanLocation ? ClassBooleanScalar : location == NativeIntLocation ? ClassNativeScalar : 0;
        internal bool Aggregates => (KnownKinds & Aggregate) != 0;

        // Decision 0238 amendment: the value types of this pass's byte views (ValueByteViews), by tag, and each one's slot byte
        // extents (two entries per slot: first byte and end byte). A view's byte locations need the byte helpers.
        private int[] viewTypes = new int[2], viewData = new int[2], viewStarts = new int[2];
        private int viewDataUsed;
        internal int ViewCount;
        internal int ViewType(int tag) => viewTypes[tag];
        internal int ViewBegin(int tag, int slot) => viewData[viewStarts[tag] + 2 * slot];
        internal int ViewEnd(int tag, int slot) => viewData[viewStarts[tag] + 2 * slot + 1];

        internal int AddView(int type, int[] slotBytes)
        {
            Kinds |= ByteScalar;
            for (int tag = 0; tag < ViewCount; tag++)
                if (viewTypes[tag] == type) return tag;
            if (ViewCount >= 0x7fff) return -2; // the tag shares a location index with the byte offset
            if (ViewCount == viewTypes.Length)
            {
                viewTypes = Grow(viewTypes, ViewCount * 2);
                viewStarts = Grow(viewStarts, ViewCount * 2);
            }
            if (viewDataUsed + slotBytes.Length > viewData.Length)
                viewData = Grow(viewData, (viewDataUsed + slotBytes.Length) * 2);
            for (int i = 0; i < slotBytes.Length; i++) viewData[viewDataUsed + i] = slotBytes[i];
            viewTypes[ViewCount] = type;
            viewStarts[ViewCount] = viewDataUsed;
            viewDataUsed += slotBytes.Length;
            return ViewCount++;
        }

        private static int[] Grow(int[] values, int length)
        {
            var grown = new int[length];
            for (int i = 0; i < values.Length; i++) grown[i] = values[i];
            return grown;
        }

        internal int Owner(int selector) => fields[selector * Width];
        internal int Ordinal(int selector) => fields[selector * Width + 1];
        internal int Location(int selector) => fields[selector * Width + 2];

        internal int BindReachable(int[] records, int[] depths, int[] states, int maximum, int[] objects, int[] diagnostic)
        {
            for (int pc = 0; pc < depths.Length; pc++)
            {
                int slot = pc * BranchIl.Width;
                if (depths[pc] == 0 || records[slot] != BranchIl.TakeProjectedFieldAddress) continue;
                if (IsNativeInteger(states[pc * maximum + depths[pc] - 2]))
                {
                    // The same metadata instruction can be a native field
                    // address. Preserve its existing offset representation.
                    records[slot] = BranchIl.FieldAddress;
                    continue;
                }
                int descriptor = records[slot + 3];
                int location = DecodeLocation(objects, FieldAccess.Storage(descriptor));
                int owner = FieldAccess.Owner(descriptor);
                int kind = IsValueType(objects, owner) ? Kind(location) : ClassKind(location);
                int selector = Add(owner, records[slot + 1], location, kind);
                if (selector < 0)
                {
                    if (diagnostic.Length != 0) diagnostic[2] = pc;
                    return selector;
                }
                records[slot + 1] = selector;
            }
            return 0;
        }

        private int Add(int owner, int ordinal, int location, int kind)
        {
            Kinds |= kind;
            int entry = 0;
            while (entry < Count)
            {
                if (Owner(entry) == owner && Ordinal(entry) == ordinal && Location(entry) == location) return entry;
                entry++;
            }
            int at = entry * Width;
            if (at == fields.Length)
            {
                if (at > int.MaxValue / 2) return -3;
                var grown = new int[at * 2];
                for (int i = 0; i < at; i++) grown[i] = fields[i];
                fields = grown;
            }
            fields[at] = owner;
            fields[at + 1] = ordinal;
            fields[at + 2] = location;
            Count++;
            return entry;
        }

        // Read the exact CLI type in its closed declaring context before
        // choosing the location ABI. Wide primitive and enum fields use i64 storage.
        // initOnlyWritable: the caller is an instance constructor of the field's own declaring
        // class, where an init-only field is still writable (ECMA-335 II.16.1.2).
        internal static int Bind(BundleImages bundle, int[] objects, int owner, int row, int classStorage,
            bool initOnlyWritable = false)
        {
            byte[] image = bundle.Get(AssemblyOf(objects, owner));
            var layout = new int[4];
            var heaps = new int[8];
            if (CompressedTables.FindWithHeaps(image, layout, heaps) < 0) return -1;
            int table = AssemblyReferences.FieldTable(image, heaps, layout);
            if (table < 0) return table;
            var field = new int[3];
            AssemblyReferences.ReadField(image, layout, table, row, field);
            // Keep static fields, and init-only fields outside their own constructor, out of this mutable path.
            if ((field[0] & 0x10) != 0 || (field[0] & 0x20) != 0 && !initOnlyWritable) return -2;
            int blob = field[2];
            if (blob < 1 || blob >= heaps[1]) return -1;
            var next = new int[1];
            int limit = heaps[0] + heaps[1];
            int size = ImageBytes.CompressedUnsigned(image, heaps[0] + blob, limit, next);
            if (size < 2 || size > limit - next[0] || image[next[0]] != 6) return -1;
            int end = next[0] + size;
            next[0]++;
            int modifier = ReadFieldModifier(image, heaps, layout, next, end);
            if (modifier < 0) return modifier;
            if (classStorage != 0)
            {
                if (modifier != 0 && classStorage != I32 && classStorage != Unsigned8) return -2;
                int type = ManagedReferenceSignatures.Read(bundle, image, layout, heaps,
                    AssemblyOf(objects, owner), next, end, owner, objects, 0);
                if (type < 0) return type;
                if (next[0] != end) return -2;
                // int and uint share the Int32 location, as long and ulong share Int64 below
                // (Lock._state passed to Interlocked.Decrement(ref uint)).
                if (classStorage == I32)
                    return (type == GenericScalar.Key(8) || type == GenericScalar.Key(9) || IsEnumKey(type)) &&
                        ManagedReferenceSignatures.ElementLocation(objects, type) == Int32Location ? Int32Location : -2;
                // Boolean and Byte share the packed Wasm field but have
                // distinct CLI signatures and byref semantics.
                if (classStorage == Unsigned8) return type == GenericScalar.Key(2) ? BooleanLocation : -2;
                // Native words retain their CLI byref kind even though wasm32 stores them as i32. nint and nuint share
                // the NativeIntLocation, as int and uint share Int32Location (UnmanagedMemoryStream's
                // `Volatile.Read(ref _length)` over a nuint field, #232).
                if (classStorage == Native)
                    return type == GenericScalar.Key(0x18) || type == GenericScalar.Key(0x19) ? NativeIntLocation : -2;
                return ManagedReferenceSignatures.ElementLocation(objects, type) == Int64Location ? Int64Location : -2;
            }
            int location = ManagedReferenceSignatures.ReadLocation(bundle, image, layout, heaps,
                AssemblyOf(objects, owner), next, end, owner, objects);
            if (location < 0) return location;
            // Taking an address does not perform a volatile load or store.
            // Reuse the owner-carrying reference projection for value fields.
            if (modifier != 0 && !IsReferenceLocation(location)) return -2;
            int kind = Kind(location);
            // A sequential value's 16-bit and byte fields keep their other lowerings (FieldValueCell, diagnosis).
            if ((kind == Packed16Scalar || kind == ByteScalar) && !HasExplicitSlots(objects, owner)) return -2;
            // An explicit-layout member projects only as a kind whose helper rewrites its slot bytes.
            if (HasExplicitSlots(objects, owner) && ExplicitStorage(kind) == 0) return -2;
            return next[0] == end && kind != 0 ? location : -2;
        }
    }
}
