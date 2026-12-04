using PeLibrary;
using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    internal static class ConstrainedReferenceCalls
    {
        internal static int Lower(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int context, int[] objects, int[] methodArguments, int[] records, int address, int type,
            int[] clauses, int methodCount)
        {
            int next = records[address + 2] * Width, arguments = 0;
            while (next < records.Length)
            {
                // A constrained reference call dereferences the receiver after argument
                // evaluation. Moving the load earlier is valid only across instructions
                // that cannot modify the addressed slot or change control flow.
                if (ValueOperands.Entry(records, next / Width, clauses)) return 0;
                int kind = records[next];
                if (kind == ConstrainedInstance)
                {
                    int token = records[next + 1];
                    if (token >> 24 != 0x1b) return 0;
                    int exact = ManagedReferenceSignatures.TypeSpecIdentity(bundle, image, layout, heaps,
                        owner, token & 0xffffff, context, objects, methodArguments);
                    if (exact < 0) return exact;
                    int method = records[next + 3];
                    if (exact != type || MemberArity(image, layout, heaps, method, methodCount) != arguments) return 0;
                    bool local = method >> 24 == 6;
                    records[address] = Load;
                    records[next] = local ? Call : MemberCall;
                    records[next + 1] = method & 0xffffff;
                    records[next + 3] = local ? 1 : 0x6f;
                    return 1;
                }
                if (kind == BoxValue)
                {
                    int token = records[next + 1];
                    if (arguments == 0 || token >> 24 != 0x1b) return 0;
                    int boxed = ManagedReferenceSignatures.TypeSpecIdentity(bundle, image, layout, heaps,
                        owner, token & 0xffffff, context, objects, methodArguments);
                    if (!IsObjectReference(boxed) || ObjectLayouts.IsValueType(objects, boxed)) return 0;
                }
                else if (kind == Load || kind == NullLiteral || kind == Constant || kind == LoadString)
                    arguments++;
                else if (kind != Nop)
                    return 0;
                next = records[next + 2] * Width;
            }
            return 0;
        }

        // ECMA-335 III.2.1: `constrained. T callvirt M` with a reference type T dereferences the receiver
        // address and makes an ordinary callvirt. Lower folds the straight-line `ldarga; args; constrained.`
        // form at its address load. This handles any other receiver when M takes no arguments, so the address
        // is the top of the stack wherever it came from: an address kept across a branch, as in
        // ObjectEqualityComparer<T>.GetHashCode, or a `ref T` parameter, as in WinForms' IsOwnerHandleCreated.
        // The fused record at `slot` becomes ldind.ref, and the call moves to the callvirt's own offset, which
        // no IL record uses (the prefix's record covered it). Returns 1 when lowered, 0 to keep the value path's
        // handling or diagnostic (a value T, arguments, or a non-TypeSpec token), or a negative status.
        internal static int LowerDereference(BundleImages bundle, byte[] image, int[] layout, int[] heaps,
            int owner, int context, int[] objects, int[] methodArguments, int[] records, int slot, int methodCount,
            int[] clauses = null)
        {
            int token = records[slot + 1];
            if (token >> 24 != 0x1b) return 0;
            int exact = ManagedReferenceSignatures.TypeSpecIdentity(bundle, image, layout, heaps,
                owner, token & 0xffffff, context, objects, methodArguments);
            if (exact < 0) return exact;
            if (!IsObjectReference(exact) || ObjectLayouts.IsValueType(objects, exact)) return 0;
            int method = records[slot + 3];
            int arity = MemberArity(image, layout, heaps, method, methodCount);
            if (clauses != null && arity >= 0 && arity <= 1 && IsObjectSlot(image, layout, heaps, method, methodCount) &&
                LowerLocalReceiver(records, slot, arity, method, clauses)) return 1;
            if (arity != 0) return 0;
            // constrained. (6 bytes: FE 16 and the token) precedes the callvirt.
            int call = slot + 6 * Width;
            if (call >= records.Length || records[call] != 0) return 0;
            int array = ObjectLayouts.RegisterArray(objects, ObjectLayouts.ObjectReference);
            if (array < 0) return array;
            bool local = method >> 24 == 6;
            records[call] = local ? Call : MemberCall;
            records[call + 1] = method & 0xffffff;
            records[call + 2] = records[slot + 2];
            records[call + 3] = local ? 1 : 0x6f;
            // ldind.ref through the object cell vector, as MethodCompiler links an IL ldind.ref.
            records[slot] = LoadObjectIndirect;
            records[slot + 1] = array;
            records[slot + 2] = call / Width;
            records[slot + 3] = 0;
            return 1;
        }

        // #232 (Stage 830): `ldarga/ldloca L; [one argument, possibly boxed]; constrained. T; callvirt Object::M` for a reference T,
        // as ObjectEqualityComparer<T>.Equals and GetHashCode call T's Equals and GetHashCode. constrained. on a reference
        // type dereferences the address, which here is local L's own address, so the receiver is simply L's value: the
        // address becomes `ldloc/ldarg L`, the prefix a nop, and the call an ordinary callvirt (virtual dispatch binds it,
        // a Type descriptor's root slots included). Only a straight run with no branch target inside qualifies.
        private static bool LowerLocalReceiver(int[] records, int slot, int arity, int method, int[] clauses)
        {
            int call = slot + 6 * Width;
            if (call >= records.Length || records[call] != 0) return false;
            int at = Back(records, slot, clauses);
            if (arity == 1)
            {
                // `box T` of a reference T, already linked as a widening when it precedes the prefix.
                if (at >= 0 && (records[at] == BoxValue || records[at] == WidenReference)) at = Back(records, at, clauses);
                if (at < 0 || records[at] != Load && records[at] != LoadString && records[at] != NullLiteral) return false;
                at = Back(records, at, clauses);
            }
            // Linking may already have made a reference-typed slot's address a frame cell (LoadFrameLocation), where every
            // access of the slot reads the same cell, so loading the slot is still its value.
            if (at < 0 || records[at] != FrameAddress && !(records[at] == LoadFrameLocation && IsReferenceLocation(records[at + 3])))
                return false;
            records[at] = Load;
            records[at + 3] = 0;
            bool local = method >> 24 == 6;
            records[call] = local ? Call : MemberCall;
            records[call + 1] = method & 0xffffff;
            records[call + 2] = records[slot + 2];
            records[call + 3] = local ? 1 : 0x6f;
            records[slot] = Nop;
            records[slot + 2] = call / Width;
            return true;
        }

        // System.Object's own Equals(object), GetHashCode() or ToString(): by MethodDef (CoreLib, RootObjectSlots) or by a
        // MemberRef on the TypeRef System.Object. Other constrained calls (interface members) keep their existing lowering.
        private static bool IsObjectSlot(byte[] image, int[] layout, int[] heaps, int method, int methodCount)
        {
            int row = method & 0xffffff;
            if (method >> 24 == 6)
                return row >= 1 && row <= methodCount && RootObjectSlots.Identify(image, heaps, layout, row) != RootObjectSlots.None;
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (method >> 24 != 0x0a || AssemblyReferences.ReadMember(image, heaps, layout, row, reference) < 0 ||
                reference[AssemblyReferences.Depth] != 0 || !ImageBytes.MatchesAscii(image, heaps, (uint)reference[2], "Object") ||
                !ImageBytes.MatchesAscii(image, heaps, (uint)reference[3], "System")) return false;
            uint name = (uint)reference[4];
            return ImageBytes.MatchesAscii(image, heaps, name, "Equals") || ImageBytes.MatchesAscii(image, heaps, name, "GetHashCode") ||
                ImageBytes.MatchesAscii(image, heaps, name, "ToString");
        }

        // The record whose only successor is `slot`, on a straight run (`slot` is no branch or handler target), or -1.
        private static int Back(int[] records, int slot, int[] clauses)
        {
            if (ValueOperands.Entry(records, slot / Width, clauses)) return -1;
            for (int previous = slot - Width; previous >= 0; previous -= Width)
            {
                if (records[previous] == 0) continue;
                return records[previous + 2] * Width == slot ? previous : -1;
            }
            return -1;
        }

        internal static int MemberArity(byte[] image, int[] layout, int[] heaps, int method, int methodCount)
        {
            int row = method & 0xffffff;
            int signature;
            if (method >> 24 == 6)
            {
                if (row < 1 || row > methodCount) return -1;
                signature = MethodDefinitions.ReadColumn(image, layout, row, 4);
            }
            else
            {
                var reference = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, row, reference, allowClosedParent: true) < 0)
                    return -1;
                signature = reference[5];
            }
            var cursor = new int[1];
            int end = GenericMethodSignatures.Start(image, heaps, signature, cursor, 0, instance: true);
            return end > 0 ? ImageBytes.CompressedUnsigned(image, cursor[0], end, cursor) : -1;
        }
    }
}
