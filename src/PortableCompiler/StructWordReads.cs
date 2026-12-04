using PeLibrary;
using static PeLibrary.ImageBytes;
using static PortableCompiler.BranchIl;
using static PortableCompiler.SignatureTypes;

namespace PortableCompiler
{
    // #232 (G1b): a blittable struct read as Int32 words through a `ref int` alias, as CoreLib's Guid.GetHashCode and
    // Guid.EqualsCore do:
    //
    //   ldarg X; ldflda F; call Unsafe.AsRef<int>(ref readonly int); stloc R          (ref int r = ref AsRef(in s.F))
    //   ldloc R; ldind.i4                                                              (r)
    //   ldloc R; ldc.i4 k; call Unsafe.Add<int>(ref int, int); ldind.i4                (Unsafe.Add(ref r, k))
    //
    // Each use reads the four bytes at F's native offset + 4k of argument X's struct (decision 0071's native layout: the
    // struct's own value for a value-type receiver, or the current value through a `ref S` parameter, which is what
    // the CLR's alias reads at that moment). The setup becomes Nop and each use one LoadStructWord: [] -> [I32],
    // operand X, extra plan << 8 | byte offset. The word is the little-endian OR of the integer fields that exactly
    // cover those bytes; a word that straddles a field, includes padding or a non-integer field keeps the -2, as does
    // any other use of R (a store, its address, or a second assignment).
    internal static class StructWordReads
    {
        private const string Space = "System.Runtime.CompilerServices";

        internal static void Lower(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int owner, int context,
            int[] methodArguments, int[] objects, int[] frame, int[] records, int[] clauses, NativeAggregatePlans nativePlans)
        {
            int[] counts = null;
            for (int slot = 0; slot < records.Length; slot += Width)
            {
                if (records[slot] != FieldAddress) continue;
                int load = RecordWalk.Predecessor(records, slot);
                if (load < 0 || records[load] != Load) continue;
                int argument = records[load + 1];
                if (argument < 0 || argument >= frame.Length) continue;
                int type = IsValueLocation(frame[argument]) ? frame[argument] - ValueLocation(0) : frame[argument];
                if (!ObjectLayouts.IsValueType(objects, type) || records[slot + 3] != 0) continue;
                int asRef = Next(records, slot, clauses);
                if (asRef < 0 || records[asRef] != MethodSpecCall) continue;
                if (counts == null)
                {
                    counts = new int[45];
                    if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return;
                }
                if (!IsInt32Unsafe(bundle, image, layout, heaps, counts, owner, context, methodArguments, objects,
                    records[asRef + 1], "AsRef", 1)) continue;
                int store = Next(records, asRef, clauses);
                if (store < 0 || records[store] != Store) continue;
                int alias = records[store + 1];
                if (alias < 0 || alias >= frame.Length || alias == argument) continue;

                int plan = NativeAggregates.Plan(bundle, objects, type, nativePlans);
                if (plan < 0) continue;
                int field = FieldOffset(image, layout, heaps, objects, type, records[slot + 1], nativePlans.Plans, plan);
                if (field < 0 || !Dominates(records, store) || !Bind(bundle, image, layout, heaps, counts, owner, context,
                    methodArguments, objects, records, clauses, alias, store, argument, field, nativePlans.Plans, plan, true)) continue;
                Bind(bundle, image, layout, heaps, counts, owner, context, methodArguments, objects, records, clauses, alias, store,
                    argument, field, nativePlans.Plans, plan, false);
                records[load] = Nop;
                records[slot] = Nop;
                records[asRef] = Nop;
                records[store] = Nop;
            }
        }

        // Every use of `alias` is a word read; with check false, rewrites them.
        private static bool Bind(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int[] counts, int owner, int context,
            int[] methodArguments, int[] objects, int[] records, int[] clauses, int alias, int store, int argument, int field,
            int[] plans, int plan, bool check)
        {
            for (int at = 0; at < records.Length; at += Width)
            {
                int kind = records[at];
                if (at == store) continue;
                if ((kind == Store || kind == FrameAddress || kind == LoadFrameLocation) && records[at + 1] == alias ||
                    (kind == Store || kind == FrameAddress) && records[at + 1] == argument) return false;
                if (kind != Load || records[at + 1] != alias) continue;
                int read = Next(records, at, clauses), words = 0, add = -1, constant = -1;
                if (read >= 0 && records[read] == Constant)
                {
                    constant = read;
                    words = records[read + 1];
                    add = Next(records, read, clauses);
                    if (add < 0 || records[add] != MethodSpecCall || !IsInt32Unsafe(bundle, image, layout, heaps, counts, owner,
                        context, methodArguments, objects, records[add + 1], "Add", 2)) return false;
                    read = Next(records, add, clauses);
                }
                if (read < 0 || records[read] != LoadIndirect || records[read + 1] != 0x4a && records[read + 1] != 0x4b) return false;
                int offset = field + 4 * words;
                if (words < 0 || !Covers(plans, plan, offset)) return false;
                if (check) continue;
                records[at] = LoadStructWord;
                records[at + 1] = argument;
                records[at + 3] = plan << 8 | offset;
                if (constant >= 0) Clear(records, constant);
                if (add >= 0) Clear(records, add);
                Clear(records, read);
            }
            return true;
        }

        // The four bytes at `offset` are exactly covered by whole Int32-class fields of the plan (no nesting or padding).
        private static bool Covers(int[] plans, int plan, int offset)
        {
            if (offset < 0 || offset + 4 > NativeAggregates.Size(plans, plan)) return false;
            int covered = 0;
            for (int i = 0; i < plans[plan + 2]; i++)
            {
                int at = plan + 3 + i * 3, start = plans[at], size = IntegerSize(plans[at + 1]);
                if (start + size <= offset || start >= offset + 4) continue;
                if (plans[at + 2] != 0 || size == 0 || start < offset || start + size > offset + 4) return false;
                covered += size;
            }
            return covered == 4;
        }

        // A plan entry's integer width from its ldind opcode (ldind.i1 to ldind.u4), or 0 for any other field.
        internal static int IntegerSize(int load) => load == 0x46 || load == 0x47 ? 1 : load == 0x48 || load == 0x49 ? 2 :
            load == 0x4a || load == 0x4b ? 4 : 0;

        // The native offset of `token` (a field of `type`), or -1.
        private static int FieldOffset(byte[] image, int[] layout, int[] heaps, int[] objects, int type, int token,
            int[] plans, int plan)
        {
            int ordinal = ObjectLayouts.FieldOrdinal(objects, type, token);
            return ordinal < 0 || ordinal >= plans[plan + 2] || plans[plan + 3 + ordinal * 3 + 2] != 0 ? -1 : plans[plan + 3 + ordinal * 3];
        }

        // Every path to a record after `store` passes through it: no branch from before it targets past it.
        private static bool Dominates(int[] records, int store)
        {
            int length = records.Length / Width;
            for (int at = 0; at < store; at += Width)
            {
                int kind = records[at];
                if ((kind == Branch || kind == Conditional) && records[at + 1] > store / Width && records[at + 1] < length) return false;
                if (kind == Switch || kind == Leave) return false;
            }
            return true;
        }

        // Unsafe.AsRef<int>(ref readonly int) (parameters 1) or Unsafe.Add<int>(ref int, int) (parameters 2).
        private static bool IsInt32Unsafe(BundleImages bundle, byte[] image, int[] layout, int[] heaps, int[] counts, int owner,
            int context, int[] methodArguments, int[] objects, int token, string name, int parameters)
        {
            var spec = new int[MethodSpecifications.Width];
            if (MethodSpecifications.Read(image, heaps, layout, counts, token, spec) < 0 || spec[MethodSpecifications.Arity] != 1)
                return false;
            var resolved = new int[1];
            if (MethodInstantiations.ReadArguments(bundle, image, layout, heaps, owner, context, objects, methodArguments, spec,
                resolved) < 0 || resolved[0] != GenericScalar.Key(8)) return false;
            int target = spec[MethodSpecifications.Target], blob;
            if ((target & 1) == 0)
            {
                int row = target >> 1;
                int declaring = ObjectLayouts.Owner(image, heaps, layout, row, false);
                if (declaring < 1 || !MatchesAscii(image, heaps, (uint)MethodDefinitions.ReadColumn(image, layout, row, 3), name) ||
                    !ObjectLayouts.NamedDefinition(image, heaps, layout, counts,
                        MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], new int[45]), declaring, Space, "Unsafe")) return false;
                blob = MethodDefinitions.ReadColumn(image, layout, row, 4);
            }
            else
            {
                var member = new int[AssemblyReferences.SymbolWidth];
                if (AssemblyReferences.ReadMember(image, heaps, layout, target >> 1, member) < 0 ||
                    !MatchesAscii(image, heaps, (uint)member[4], name) || !MatchesAscii(image, heaps, (uint)member[2], "Unsafe") ||
                    !MatchesAscii(image, heaps, (uint)member[3], Space)) return false;
                blob = member[5];
            }
            // generic, one type parameter, `parameters` parameters, returning ref !!0; the first parameter is a byref (after
            // any custom modifiers: `ref readonly`), and Add's second is int32.
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            int size = CompressedUnsigned(image, heaps[0] + blob, end, next);
            int at = next[0], stop = at + size;
            if (size < 6 || stop > end || image[at] != 0x10 || image[at + 1] != 1 || image[at + 2] != parameters ||
                image[at + 3] != 0x10 || image[at + 4] != 0x1e || image[at + 5] != 0) return false;
            at += 6;
            while (at < stop && (image[at] == 0x1f || image[at] == 0x20))
            {
                CompressedUnsigned(image, at + 1, stop, next);
                at = next[0];
            }
            if (at + 3 > stop || image[at] != 0x10 || image[at + 1] != 0x1e || image[at + 2] != 0) return false;
            at += 3;
            return parameters == 1 ? at == stop : at + 1 == stop && image[at] == 0x08;
        }

        private static void Clear(int[] records, int slot)
        {
            records[slot] = BranchIl.Nop;
            records[slot + 1] = 0;
            records[slot + 3] = 0;
        }

        private static int Next(int[] records, int slot, int[] clauses)
        {
            int next = records[slot + 2] * Width;
            return next > slot && next < records.Length && !ValueOperands.Entry(records, next / Width, clauses) ? next : -1;
        }
    }
}
