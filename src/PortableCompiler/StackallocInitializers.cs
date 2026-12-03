using PeLibrary;
using static PortableCompiler.BranchIl;

namespace PortableCompiler
{
    // #273: a stackalloc with an element initializer, `stackalloc byte[] { 1, 2, 3 }`. Roslyn allocates
    // the block (localloc), keeps its address (dup) and fills it in one of three ways:
    //
    //   distinct constants, 1-byte elements:  ldsflda <RVA field>; ldc N; [unaligned.] cpblk
    //   distinct constants, wider elements:   ldtoken <RVA field>; call RuntimeHelpers.CreateSpan<T>;
    //                                         stloc L; ldloca L; ldc.i4.0; call ReadOnlySpan<T>.get_Item;
    //                                         ldc N; [unaligned.] cpblk
    //   one repeated constant:                ldc value; ldc N; [unaligned.] initblk
    //   run-time values:                      one stind per element
    //
    // initblk and the element stores already lower on their own (InitializeBlock, StoreIndirect). The two
    // constant forms copy N bytes of the field's immutable RVA data into the block. This pass gives the
    // copy that meaning directly: the field's bytes join the static data segment, and the cpblk becomes
    // StaticDataCopy (memory.init) with the address and N still on the stack. The field address, or the
    // CreateSpan temporary and its element reference, never exist at run time.
    //
    // Every rewritten instruction must run in sequence (no branch enters the pattern), N must be within
    // the field's data, and the CreateSpan temporary L must have no other use in the method, so dropping
    // its store is unobservable. Anything else keeps the original records and their diagnostics.
    internal static class StackallocInitializers
    {
        internal static int Lower(byte[] image, int[] layout, int[] heaps, int[] records, int[] clauses,
            byte[] data, int[] used, int[] location)
        {
            int[] counts = null, spec = null, backing = null;
            for (int copy = 0; copy < records.Length; copy += Width)
            {
                if (records[copy] != CopyBlockUnaligned || records[copy + 1] != 0) continue;
                int length = Previous(records, copy);
                if (length < 0 || records[length] != Constant || records[length + 1] < 0) continue;
                int source = Previous(records, length);
                if (source < 0) continue;
                if (counts == null)
                {
                    counts = new int[45];
                    if (MetadataTableRows.ReadCounts(image, heaps[4], heaps[5], counts) < 0) return -1;
                    spec = new int[MethodSpecifications.Width];
                    backing = new int[1];
                }

                int field, alignment = 1;
                int first = source;
                if (records[source] == StaticFieldAddress && records[source + 3] == 0)
                    field = records[source + 1];
                else
                {
                    // ldtoken F; call CreateSpan<T>; stloc L; ldloca L; ldc.i4.0; call get_Item
                    int item = source, index = Previous(records, item), address = index >= 0 ? Previous(records, index) : -1;
                    int store = address >= 0 ? Previous(records, address) : -1;
                    int create = store >= 0 ? Previous(records, store) : -1;
                    int token = create >= 0 ? Previous(records, create) : -1;
                    if (token < 0 || records[item] != MemberCall || records[index] != Constant || records[index + 1] != 0 ||
                        records[address] != FrameAddress || records[store] != Store || records[store + 1] != records[address + 1] ||
                        records[create] != MethodSpecCall || records[create + 3] != 0 || records[token] != FieldToken ||
                        !IsItem(image, layout, heaps, records[item + 1])) continue;
                    int element = StaticSpanMetadata.CreateSpanElement(image, layout, heaps, counts, records[create + 1], spec);
                    alignment = ElementSize(element);
                    if (alignment == 0 || !OnlyUse(records, records[store + 1], store, address)) continue;
                    field = records[token + 1];
                    first = token;
                }
                if (Entered(records, first, copy, clauses)) continue;

                if (location.Length != 0) location[2] = copy / Width;
                int count = records[length + 1];
                int start = ArrayInitializerMetadata.FindStaticData(image, heaps, layout, field, 0, backing, alignment);
                if (start < 0) return start;
                if (count > backing[0]) return -2; // The CLR would read past the field's data.
                int offset = used[0];
                if (count > data.Length - offset) return -3;
                for (int i = 0; i < count; i++) data[offset + i] = image[start + i];
                used[0] = offset + count;

                // Everything between the dup and the count becomes a Nop; the count stays on the stack.
                for (int at = first; at != length; at = Next(records, at))
                {
                    records[at] = Nop;
                    records[at + 1] = 0;
                    records[at + 3] = 0;
                }
                records[copy] = StaticDataCopy;
                records[copy + 1] = offset;
            }
            return 0;
        }

        // ReadOnlySpan<T>.get_Item(int): the temporary holds CreateSpan's ReadOnlySpan<T>, so the name and
        // the single Int32 parameter identify the indexer.
        private static bool IsItem(byte[] image, int[] layout, int[] heaps, int member)
        {
            var reference = new int[AssemblyReferences.SymbolWidth];
            if (AssemblyReferences.ReadMember(image, heaps, layout, member, reference, allowClosedParent: true) < 0 ||
                !ImageBytes.MatchesAscii(image, heaps, (uint)reference[4], "get_Item")) return false;
            int blob = reference[5];
            if (blob < 1 || blob >= heaps[1]) return false;
            var next = new int[1];
            int end = heaps[0] + heaps[1];
            int size = ImageBytes.CompressedUnsigned(image, heaps[0] + blob, end, next);
            int at = next[0];
            // instance, one parameter, a byref (possibly with a modreq for `ref readonly`) ... int32
            return size >= 5 && size <= end - at && image[at] == 0x20 && image[at + 1] == 1 && image[at + size - 1] == 0x08;
        }

        private static int ElementSize(int element) =>
            element == 2 || element == 4 || element == 5 ? 1 :
            element == 3 || element == 6 || element == 7 ? 2 :
            element == 8 || element == 9 || element == 0x0c ? 4 :
            element == 0x0a || element == 0x0b || element == 0x0d ? 8 : 0;

        // The temporary is stored once (by CreateSpan's result) and addressed once (by get_Item).
        private static bool OnlyUse(int[] records, int local, int store, int address)
        {
            for (int at = 0; at < records.Length; at += Width)
            {
                int kind = records[at];
                if (kind != Load && kind != Store && kind != FrameAddress && kind != LoadFrameLocation) continue;
                if (records[at + 1] == local && at != store && at != address) return false;
            }
            return true;
        }

        // True if any record after first, up to and including copy, is a branch target or handler entry.
        private static bool Entered(int[] records, int first, int copy, int[] clauses)
        {
            for (int at = Next(records, first); at >= 0; at = Next(records, at))
            {
                if (ValueOperands.Entry(records, at / Width, clauses)) return true;
                if (at == copy) return false;
            }
            return true;
        }

        private static int Next(int[] records, int slot)
        {
            int next = records[slot + 2] * Width;
            return next > slot && next < records.Length ? next : -1;
        }

        private static int Previous(int[] records, int slot)
        {
            for (int at = slot - Width; at >= 0; at -= Width)
            {
                if (records[at] == 0) continue;
                return Next(records, at) == slot ? at : -1;
            }
            return -1;
        }
    }
}
